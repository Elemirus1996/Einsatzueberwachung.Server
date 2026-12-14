using System.Text.RegularExpressions;
using System.Xml;
using System.Xml.Linq;
using Einsatzueberwachung.Domain.Interfaces;
using Einsatzueberwachung.Domain.Models;
using Einsatzueberwachung.Domain.Services;
using SkiaSharp;

namespace Einsatzueberwachung.Server.Services;

/// <summary>
/// Speichert, dreht, beschneidet und bereinigt Gebäude-Lagepläne (PNG, JPEG, WEBP, SVG sowie im Browser
/// gerasterte PDF-Seiten) und Vor-Ort-Fotos an Gebäude-Markern (#108).
/// </summary>
public sealed class GebaeudeMedienSpeicher
{
    public const long MaxPlanBytes = 30 * 1024 * 1024;
    public const long MaxFotoBytes = 20 * 1024 * 1024;
    public const int MaxPlanEdgePx = 4096;
    public const int MaxFotoEdgePx = 2048;
    public const int MaxDecodeDimensionPx = 12000;
    public const long MaxDecodePixels = 64_000_000L;

    private static readonly string[] AllowedPlanExtensions = [".png", ".jpg", ".jpeg", ".webp", ".svg"];
    private static readonly string[] AllowedFotoExtensions = [".jpg", ".jpeg", ".png", ".webp"];

    private readonly IEinsatzService _einsatzService;

    public GebaeudeMedienSpeicher(IEinsatzService einsatzService)
    {
        _einsatzService = einsatzService;
    }

    public async Task<(GebaeudeEtage? Etage, string? Fehler)> SpeicherePlanAsync(
        Guid etageId,
        byte[] bytes,
        string fileName,
        int quarterTurnsClockwise = 0,
        double cropLeftPercent = 0,
        double cropTopPercent = 0,
        double cropWidthPercent = 100,
        double cropHeightPercent = 100,
        string? originalDisplayName = null,
        string bediener = "Einsatzleitung")
    {
        if (bytes is null || bytes.Length == 0)
            return (null, "Keine Datei übermittelt.");

        if (bytes.Length > MaxPlanBytes)
            return (null, $"Datei zu groß (max. {MaxPlanBytes / (1024 * 1024)} MB).");

        var etage = _einsatzService.CurrentEinsatz.GebaeudeEtagen?.FirstOrDefault(e => e.Id == etageId);
        if (etage is null)
            return (null, "Die ausgewählte Etage existiert nicht mehr.");

        var ext = Path.GetExtension(fileName ?? string.Empty).ToLowerInvariant();
        if (!AllowedPlanExtensions.Contains(ext))
            return (null, "Unterstützte Planformate: PDF, PNG, JPEG, SVG oder WEBP.");

        using var sourceBitmap = DecodePlanToBitmap(bytes, ext, out var decodeError);
        if (sourceBitmap is null)
            return (null, decodeError ?? "Plan konnte nicht gelesen werden.");

        using var processed = RotateAndCrop(
            sourceBitmap,
            quarterTurnsClockwise,
            cropLeftPercent,
            cropTopPercent,
            cropWidthPercent,
            cropHeightPercent,
            MaxPlanEdgePx);

        if (processed is null)
            return (null, "Plan konnte nicht verarbeitet werden.");

        var pngBytes = EncodePng(processed);
        if (pngBytes is null)
            return (null, "Plan konnte nicht als Bild kodiert werden.");

        var storageId = EnsureStorageId();
        var plansDir = Path.Combine(AppPathResolver.GetGebaeudeDirectory(), storageId.ToString("N"), "plans");
        Directory.CreateDirectory(plansDir);

        var previousRelPath = etage.PlanImageRelativePath;
        var rev = Guid.NewGuid().ToString("N")[..8];
        var storedFileName = $"{etageId:N}-{rev}.png";
        var fullPath = Path.Combine(plansDir, storedFileName);
        await File.WriteAllBytesAsync(fullPath, pngBytes);

        var relativePath = Path.Combine("gebaeude", storageId.ToString("N"), "plans", storedFileName).Replace('\\', '/');
        var displayName = !string.IsNullOrWhiteSpace(originalDisplayName)
            ? originalDisplayName.Trim()
            : Path.GetFileName(fileName);

        var updated = await _einsatzService.SetGebaeudeEtagePlanAsync(
            etageId,
            relativePath,
            processed.Width,
            processed.Height,
            displayName,
            bediener);

        if (!string.IsNullOrWhiteSpace(previousRelPath) && !string.Equals(previousRelPath, relativePath, StringComparison.OrdinalIgnoreCase))
        {
            TryDeleteRelativeFile(previousRelPath);
        }

        return (updated, null);
    }

    public async Task<(GebaeudeEtage? Etage, string? Fehler)> BearbeiteVorhandenenPlanAsync(
        Guid etageId,
        int quarterTurnsClockwise,
        double cropLeftPercent,
        double cropTopPercent,
        double cropWidthPercent,
        double cropHeightPercent,
        bool markerMittransformieren,
        string bediener = "Einsatzleitung")
    {
        var etage = _einsatzService.CurrentEinsatz.GebaeudeEtagen?.FirstOrDefault(e => e.Id == etageId);
        if (etage is null || !etage.HatPlan)
            return (null, "Für diese Etage ist noch kein Lageplan hinterlegt.");

        if (!TryResolveFullPath(etage.PlanImageRelativePath, out var existingFullPath) || !File.Exists(existingFullPath))
            return (null, "Die gespeicherte Plandatei wurde nicht gefunden.");

        var rawBytes = await File.ReadAllBytesAsync(existingFullPath);
        using var sourceBitmap = DecodeRasterBitmap(rawBytes, flattenOnWhite: true, MaxPlanEdgePx, out var readErr);
        if (sourceBitmap is null)
            return (null, readErr ?? "Vorhandener Lageplan konnte nicht gelesen werden.");

        using var processed = RotateAndCrop(
            sourceBitmap,
            quarterTurnsClockwise,
            cropLeftPercent,
            cropTopPercent,
            cropWidthPercent,
            cropHeightPercent,
            MaxPlanEdgePx);

        if (processed is null)
            return (null, "Planbearbeitung fehlgeschlagen.");

        var pngBytes = EncodePng(processed);
        if (pngBytes is null)
            return (null, "Bearbeiteter Plan konnte nicht gespeichert werden.");

        var storageId = EnsureStorageId();
        var plansDir = Path.Combine(AppPathResolver.GetGebaeudeDirectory(), storageId.ToString("N"), "plans");
        Directory.CreateDirectory(plansDir);

        var previousRelPath = etage.PlanImageRelativePath;
        var rev = Guid.NewGuid().ToString("N")[..8];
        var storedFileName = $"{etageId:N}-{rev}.png";
        var fullPath = Path.Combine(plansDir, storedFileName);
        await File.WriteAllBytesAsync(fullPath, pngBytes);

        var relativePath = Path.Combine("gebaeude", storageId.ToString("N"), "plans", storedFileName).Replace('\\', '/');
        var updated = await _einsatzService.SetGebaeudeEtagePlanAsync(
            etageId,
            relativePath,
            processed.Width,
            processed.Height,
            etage.OriginalFileName,
            bediener);

        if (markerMittransformieren)
        {
            await _einsatzService.TransformGebaeudeEtageMarkerAsync(
                etageId,
                quarterTurnsClockwise,
                cropLeftPercent,
                cropTopPercent,
                cropWidthPercent,
                cropHeightPercent,
                bediener);
        }

        if (!string.IsNullOrWhiteSpace(previousRelPath) && !string.Equals(previousRelPath, relativePath, StringComparison.OrdinalIgnoreCase))
        {
            TryDeleteRelativeFile(previousRelPath);
        }

        return (updated, null);
    }

    public async Task<(GebaeudeMarkerFoto? Foto, string? Fehler)> SpeichereMarkerFotoAsync(
        Guid markerId,
        byte[] bytes,
        string fileName,
        string? caption = null,
        string bediener = "Einsatzleitung")
    {
        if (bytes is null || bytes.Length == 0)
            return (null, "Keine Bilddatei übermittelt.");

        if (bytes.Length > MaxFotoBytes)
            return (null, $"Foto zu groß (max. {MaxFotoBytes / (1024 * 1024)} MB).");

        var marker = _einsatzService.CurrentEinsatz.GebaeudeMarker?.FirstOrDefault(m => m.Id == markerId);
        if (marker is null)
            return (null, "Der ausgewählte Marker existiert nicht mehr.");

        var ext = Path.GetExtension(fileName ?? string.Empty).ToLowerInvariant();
        if (!AllowedFotoExtensions.Contains(ext))
            return (null, "Nur JPG, PNG oder WEBP als Foto erlaubt.");

        if (!HasValidRasterMagicBytes(bytes, ext))
            return (null, " Dateiinhalt passt nicht zum Bildformat.");

        using var decoded = DecodeRasterBitmap(bytes, flattenOnWhite: true, MaxFotoEdgePx, out var decodeErr);
        if (decoded is null)
            return (null, decodeErr ?? "Foto konnte nicht dekodiert werden.");

        using var scaled = DownscaleIfNeeded(decoded, MaxFotoEdgePx);
        if (scaled is null)
            return (null, "Foto konnte nicht skaliert werden.");

        using var image = SKImage.FromBitmap(scaled);
        using var jpeg = image.Encode(SKEncodedImageFormat.Jpeg, 85);
        if (jpeg is null)
            return (null, "Foto konnte nicht kodiert werden.");

        var storageId = EnsureStorageId();
        var fotosDir = Path.Combine(AppPathResolver.GetGebaeudeDirectory(), storageId.ToString("N"), "fotos");
        Directory.CreateDirectory(fotosDir);

        var fotoId = Guid.NewGuid();
        var storedFileName = $"{fotoId:N}.jpg";
        var fullPath = Path.Combine(fotosDir, storedFileName);
        await File.WriteAllBytesAsync(fullPath, jpeg.ToArray());

        var relativePath = Path.Combine("gebaeude", storageId.ToString("N"), "fotos", storedFileName).Replace('\\', '/');
        var foto = new GebaeudeMarkerFoto
        {
            Id = fotoId,
            ImageRelativePath = relativePath,
            FileName = string.IsNullOrWhiteSpace(fileName) ? "foto.jpg" : Path.GetFileName(fileName),
            Caption = string.IsNullOrWhiteSpace(caption) ? null : caption.Trim(),
            WidthPx = scaled.Width,
            HeightPx = scaled.Height
        };

        var saved = await _einsatzService.AddGebaeudeMarkerFotoAsync(markerId, foto, bediener);
        if (saved is null)
        {
            TryDeleteRelativeFile(relativePath);
            return (null, "Marker nicht mehr vorhanden.");
        }

        return (saved, null);
    }

    public async Task<bool> LoescheMarkerFotoAsync(Guid markerId, Guid fotoId, string bediener = "Einsatzleitung")
    {
        var removed = await _einsatzService.RemoveGebaeudeMarkerFotoAsync(markerId, fotoId, bediener);
        if (removed is null)
            return false;

        TryDeleteRelativeFile(removed.ImageRelativePath);
        return true;
    }

    public static bool TryResolveFullPath(string? relativePath, out string fullPath)
    {
        fullPath = string.Empty;
        if (string.IsNullOrWhiteSpace(relativePath))
            return false;

        var dataDir = Path.GetFullPath(AppPathResolver.GetDataDirectory());
        var gebaeudeRoot = Path.GetFullPath(AppPathResolver.GetGebaeudeDirectory());
        if (!gebaeudeRoot.EndsWith(Path.DirectorySeparatorChar))
            gebaeudeRoot += Path.DirectorySeparatorChar;

        var normalized = relativePath.Replace('/', Path.DirectorySeparatorChar).Replace('\\', Path.DirectorySeparatorChar);
        var candidate = Path.GetFullPath(Path.Combine(dataDir, normalized));

        if (!candidate.StartsWith(gebaeudeRoot, StringComparison.Ordinal))
            return false;

        fullPath = candidate;
        return true;
    }

    public static void TryDeleteRelativeFile(string? relativePath)
    {
        if (!TryResolveFullPath(relativePath, out var fullPath))
            return;

        try
        {
            if (File.Exists(fullPath))
                File.Delete(fullPath);
        }
        catch
        {
            // Dateifehler darf den laufenden Einsatz nicht unterbrechen
        }
    }

    private Guid EnsureStorageId()
    {
        if (_einsatzService.CurrentEinsatz.GebaeudeStorageId == Guid.Empty)
            _einsatzService.CurrentEinsatz.GebaeudeStorageId = Guid.NewGuid();
        return _einsatzService.CurrentEinsatz.GebaeudeStorageId;
    }

    private static SKBitmap? DecodePlanToBitmap(byte[] bytes, string ext, out string? error)
    {
        error = null;
        if (ext == ".svg")
        {
            var bmp = RasterizeSvg(bytes);
            if (bmp is null)
                error = "SVG-Lageplan konnte nicht sicher gelesen werden.";
            return bmp;
        }

        if (!HasValidRasterMagicBytes(bytes, ext))
        {
            error = "Dateiinhalt passt nicht zur Dateiendung.";
            return null;
        }

        var raster = DecodeRasterBitmap(bytes, flattenOnWhite: true, MaxPlanEdgePx, out var rasterErr);
        if (raster is null)
            error = rasterErr ?? "Bilddatei konnte nicht gelesen werden.";
        return raster;
    }

    /// <summary>
    /// Bereinigt ein SVG (keine Skripte, kein XXE, keine externen Nachladungen) und rastert es auf weißem Hintergrund,
    /// damit schwarze Grundrisslinien auch im Dark Mode und im PDF-Druck klar sichtbar bleiben.
    /// </summary>
    public static SKBitmap? RasterizeSvg(byte[] svgBytes)
    {
        var sanitized = SanitizeFloorplanSvg(svgBytes);
        if (sanitized is null)
            return null;

        try
        {
            using var svg = new Svg.Skia.SKSvg();
            using var picture = svg.FromSvg(sanitized);
            if (picture is null)
                return null;

            var rect = picture.CullRect;
            if (!float.IsFinite(rect.Width) || !float.IsFinite(rect.Height) || rect.Width <= 0 || rect.Height <= 0)
                return null;

            // Zielgröße mindestens ~2000 px auf der längeren Seite für scharfe Raumnummern, maximal MaxPlanEdgePx
            var maxSide = Math.Max(rect.Width, rect.Height);
            var targetSide = Math.Clamp(maxSide * 2.0f, 1800f, MaxPlanEdgePx);
            var scale = targetSide / maxSide;

            var width = Math.Clamp((int)Math.Round(rect.Width * scale), 1, MaxPlanEdgePx);
            var height = Math.Clamp((int)Math.Round(rect.Height * scale), 1, MaxPlanEdgePx);

            var bitmap = new SKBitmap(new SKImageInfo(width, height, SKColorType.Rgba8888, SKAlphaType.Premul));
            using var canvas = new SKCanvas(bitmap);
            canvas.Clear(SKColors.White);
            canvas.Scale(scale);
            canvas.Translate(-rect.Left, -rect.Top);
            canvas.DrawPicture(picture);
            canvas.Flush();
            return bitmap;
        }
        catch
        {
            return null;
        }
    }

    public static string? SanitizeFloorplanSvg(byte[] svgBytes)
    {
        XDocument doc;
        try
        {
            var settings = new XmlReaderSettings
            {
                DtdProcessing = DtdProcessing.Prohibit,
                XmlResolver = null,
                MaxCharactersInDocument = 20_000_000
            };
            using var reader = XmlReader.Create(new MemoryStream(svgBytes), settings);
            doc = XDocument.Load(reader);
        }
        catch (XmlException)
        {
            return null;
        }

        if (doc.Root is null || !string.Equals(doc.Root.Name.LocalName, "svg", StringComparison.OrdinalIgnoreCase))
            return null;

        static bool IsInternalRef(string value) =>
            value.TrimStart().StartsWith('#') || value.TrimStart().StartsWith("data:image/", StringComparison.OrdinalIgnoreCase);

        static bool HasExternalUrl(string value) =>
            value.Contains("@import", StringComparison.OrdinalIgnoreCase)
            || Regex.IsMatch(value, @"url\(\s*['""]?(?!#)", RegexOptions.IgnoreCase);

        foreach (var el in doc.Descendants().Where(e => e.Name.LocalName is "script" or "foreignObject").ToList())
            el.Remove();
        foreach (var style in doc.Descendants().Where(e => e.Name.LocalName == "style" && HasExternalUrl(e.Value)).ToList())
            style.Remove();
        foreach (var attr in doc.Descendants().SelectMany(e => e.Attributes()).ToList())
        {
            var name = attr.Name.LocalName;
            if (name.StartsWith("on", StringComparison.OrdinalIgnoreCase)
                || (name.Equals("href", StringComparison.OrdinalIgnoreCase) && !IsInternalRef(attr.Value))
                || HasExternalUrl(attr.Value))
            {
                attr.Remove();
            }
        }

        return doc.ToString(SaveOptions.DisableFormatting);
    }

    public static SKBitmap? DecodeRasterBitmap(byte[] bytes, bool flattenOnWhite) =>
        DecodeRasterBitmap(bytes, flattenOnWhite, MaxPlanEdgePx, out _);

    public static SKBitmap? DecodeRasterBitmap(byte[] bytes, bool flattenOnWhite, int preferredMaxEdgePx, out string? error)
    {
        error = null;
        try
        {
            using var stream = new SKMemoryStream(bytes);
            using var codec = SKCodec.Create(stream);
            if (codec is null)
            {
                error = "Bilddatei konnte nicht gelesen werden.";
                return null;
            }

            var srcW = codec.Info.Width;
            var srcH = codec.Info.Height;
            if (srcW <= 0 || srcH <= 0)
            {
                error = "Ungültige Bildabmessungen.";
                return null;
            }

            var totalPixels = (long)srcW * srcH;
            if (srcW > MaxDecodeDimensionPx || srcH > MaxDecodeDimensionPx || totalPixels > MaxDecodePixels)
            {
                error = $"Bildauflösung zu groß ({srcW}×{srcH} px; maximal {MaxDecodeDimensionPx} px Kantenlänge bzw. 64 Megapixel erlaubt).";
                return null;
            }

            var origin = codec.EncodedOrigin;

            // Wenn der Codec skaliertes Dekodieren unterstützt (z. B. JPEG), Speicher bereits beim Decode begrenzen
            var decodeInfo = new SKImageInfo(srcW, srcH, SKColorType.Rgba8888, SKAlphaType.Premul);
            var maxSrcEdge = Math.Max(srcW, srcH);
            var desiredDecodeEdge = Math.Max(preferredMaxEdgePx, MaxPlanEdgePx);
            if (maxSrcEdge > desiredDecodeEdge)
            {
                var scale = (float)desiredDecodeEdge / maxSrcEdge;
                var scaledSize = codec.GetScaledDimensions(scale);
                if (scaledSize.Width >= 1 && scaledSize.Height >= 1 && (scaledSize.Width < srcW || scaledSize.Height < srcH))
                {
                    decodeInfo = new SKImageInfo(scaledSize.Width, scaledSize.Height, SKColorType.Rgba8888, SKAlphaType.Premul);
                }
            }

            using var raw = SKBitmap.Decode(codec, decodeInfo);
            if (raw is null || raw.Width <= 0 || raw.Height <= 0)
            {
                error = "Bilddatei konnte nicht dekodiert werden.";
                return null;
            }

            using var oriented = ApplyExifOrigin(raw, origin);
            if (!flattenOnWhite)
                return oriented.Copy();

            var flat = new SKBitmap(new SKImageInfo(oriented.Width, oriented.Height, SKColorType.Rgba8888, SKAlphaType.Opaque));
            using var canvas = new SKCanvas(flat);
            canvas.Clear(SKColors.White);
            canvas.DrawBitmap(oriented, 0, 0);
            canvas.Flush();
            return flat;
        }
        catch
        {
            return null;
        }
    }

    private static SKBitmap ApplyExifOrigin(SKBitmap bitmap, SKEncodedOrigin origin)
    {
        if (origin is SKEncodedOrigin.TopLeft or SKEncodedOrigin.Default)
            return bitmap.Copy();

        var swap = origin is SKEncodedOrigin.LeftTop or SKEncodedOrigin.RightTop
            or SKEncodedOrigin.RightBottom or SKEncodedOrigin.LeftBottom;
        var w = swap ? bitmap.Height : bitmap.Width;
        var h = swap ? bitmap.Width : bitmap.Height;

        var dest = new SKBitmap(new SKImageInfo(w, h, SKColorType.Rgba8888, SKAlphaType.Premul));
        using var canvas = new SKCanvas(dest);
        canvas.Clear(SKColors.Transparent);

        switch (origin)
        {
            case SKEncodedOrigin.TopRight:
                canvas.Scale(-1, 1, w / 2f, 0);
                break;
            case SKEncodedOrigin.BottomRight:
                canvas.RotateDegrees(180, w / 2f, h / 2f);
                break;
            case SKEncodedOrigin.BottomLeft:
                canvas.Scale(1, -1, 0, h / 2f);
                break;
            case SKEncodedOrigin.LeftTop:
                canvas.Translate(h, 0);
                canvas.RotateDegrees(90);
                canvas.Scale(-1, 1, bitmap.Width / 2f, 0);
                break;
            case SKEncodedOrigin.RightTop:
                canvas.Translate(w, 0);
                canvas.RotateDegrees(90);
                break;
            case SKEncodedOrigin.RightBottom:
                canvas.Translate(0, h);
                canvas.RotateDegrees(270);
                canvas.Scale(-1, 1, bitmap.Width / 2f, 0);
                break;
            case SKEncodedOrigin.LeftBottom:
                canvas.Translate(0, h);
                canvas.RotateDegrees(270);
                break;
        }

        canvas.DrawBitmap(bitmap, 0, 0);
        canvas.Flush();
        return dest;
    }

    /// <summary>
    /// Dreht ein Bild in 90°-Schritten im Uhrzeigersinn und schneidet anschließend den gewünschten Prozentbereich aus.
    /// </summary>
    public static SKBitmap? RotateAndCrop(
        SKBitmap source,
        int quarterTurnsClockwise,
        double cropLeftPercent,
        double cropTopPercent,
        double cropWidthPercent,
        double cropHeightPercent,
        int maxEdgePx)
    {
        var turns = ((quarterTurnsClockwise % 4) + 4) % 4;
        using var rotated = RotateQuarterTurns(source, turns);
        if (rotated is null)
            return null;

        var leftPct = Math.Clamp(cropLeftPercent, 0.0, 99.0);
        var topPct = Math.Clamp(cropTopPercent, 0.0, 99.0);
        var widthPct = Math.Clamp(cropWidthPercent, 1.0, 100.0 - leftPct);
        var heightPct = Math.Clamp(cropHeightPercent, 1.0, 100.0 - topPct);

        var cropX = Math.Clamp((int)Math.Round(rotated.Width * (leftPct / 100.0)), 0, rotated.Width - 1);
        var cropY = Math.Clamp((int)Math.Round(rotated.Height * (topPct / 100.0)), 0, rotated.Height - 1);
        var cropW = Math.Clamp((int)Math.Round(rotated.Width * (widthPct / 100.0)), 1, rotated.Width - cropX);
        var cropH = Math.Clamp((int)Math.Round(rotated.Height * (heightPct / 100.0)), 1, rotated.Height - cropY);

        using var cropped = new SKBitmap(new SKImageInfo(cropW, cropH, SKColorType.Rgba8888, SKAlphaType.Opaque));
        using (var canvas = new SKCanvas(cropped))
        {
            canvas.Clear(SKColors.White);
            canvas.DrawBitmap(
                rotated,
                new SKRectI(cropX, cropY, cropX + cropW, cropY + cropH),
                new SKRect(0, 0, cropW, cropH));
            canvas.Flush();
        }

        return DownscaleIfNeeded(cropped, maxEdgePx);
    }

    private static SKBitmap RotateQuarterTurns(SKBitmap source, int turns)
    {
        if (turns == 0)
            return source.Copy();

        var swap = turns is 1 or 3;
        var w = swap ? source.Height : source.Width;
        var h = swap ? source.Width : source.Height;

        var dest = new SKBitmap(new SKImageInfo(w, h, SKColorType.Rgba8888, SKAlphaType.Opaque));
        using var canvas = new SKCanvas(dest);
        canvas.Clear(SKColors.White);

        switch (turns)
        {
            case 1:
                canvas.Translate(w, 0);
                canvas.RotateDegrees(90);
                break;
            case 2:
                canvas.Translate(w, h);
                canvas.RotateDegrees(180);
                break;
            case 3:
                canvas.Translate(0, h);
                canvas.RotateDegrees(270);
                break;
        }

        canvas.DrawBitmap(source, 0, 0);
        canvas.Flush();
        return dest;
    }

    private static SKBitmap? DownscaleIfNeeded(SKBitmap bitmap, int maxEdgePx)
    {
        var maxCurrent = Math.Max(bitmap.Width, bitmap.Height);
        if (maxCurrent <= maxEdgePx)
            return bitmap.Copy();

        var factor = (double)maxEdgePx / maxCurrent;
        var targetW = Math.Max(1, (int)Math.Round(bitmap.Width * factor));
        var targetH = Math.Max(1, (int)Math.Round(bitmap.Height * factor));
        return bitmap.Resize(
            new SKImageInfo(targetW, targetH, SKColorType.Rgba8888, bitmap.AlphaType),
            new SKSamplingOptions(SKCubicResampler.Mitchell));
    }

    private static byte[]? EncodePng(SKBitmap bitmap)
    {
        using var image = SKImage.FromBitmap(bitmap);
        using var encoded = image.Encode(SKEncodedImageFormat.Png, 100);
        return encoded?.ToArray();
    }

    public static bool HasValidRasterMagicBytes(byte[] bytes, string extension)
    {
        if (bytes.Length < 12) return false;

        bool isJpeg = bytes[0] == 0xFF && bytes[1] == 0xD8 && bytes[2] == 0xFF;
        bool isPng = bytes[0] == 0x89 && bytes[1] == 0x50 && bytes[2] == 0x4E && bytes[3] == 0x47
                  && bytes[4] == 0x0D && bytes[5] == 0x0A && bytes[6] == 0x1A && bytes[7] == 0x0A;
        bool isWebp = bytes[0] == 0x52 && bytes[1] == 0x49 && bytes[2] == 0x46 && bytes[3] == 0x46
                   && bytes[8] == 0x57 && bytes[9] == 0x45 && bytes[10] == 0x42 && bytes[11] == 0x50;

        return extension switch
        {
            ".jpg" or ".jpeg" => isJpeg,
            ".png" => isPng,
            ".webp" => isWebp,
            _ => false
        };
    }
}
