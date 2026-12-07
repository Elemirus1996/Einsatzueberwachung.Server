using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Einsatzueberwachung.Domain.Models;
using Einsatzueberwachung.Domain.Models.Enums;
using Einsatzueberwachung.Domain.Models.Merge;

namespace Einsatzueberwachung.Domain.Services;

/// <summary>
/// Portabler Export, Import, Konfliktauflösung und Revert für Gebäude-Lagepläne, Marker-Fotos und Sammlungen (#108).
/// </summary>
public static class GebaeudePortableMedia
{
    public const long MaxMediaBytes = 30 * 1024 * 1024;
    private static readonly string[] AllowedRasterExtensions = [".png", ".jpg", ".jpeg", ".webp"];

    public static List<GebaeudeExportMedium> CollectMedien(
        IEnumerable<GebaeudeEtage>? etagen,
        IEnumerable<GebaeudeMarker>? marker)
    {
        var result = new List<GebaeudeExportMedium>();
        var seenPaths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        var referencedPaths = new List<string>();
        foreach (var e in etagen ?? [])
        {
            if (!string.IsNullOrWhiteSpace(e.PlanImageRelativePath))
                referencedPaths.Add(e.PlanImageRelativePath!);
        }

        foreach (var foto in (marker ?? []).SelectMany(m => m.Fotos ?? []))
        {
            if (!string.IsNullOrWhiteSpace(foto.ImageRelativePath))
                referencedPaths.Add(foto.ImageRelativePath);
        }

        foreach (var relPath in referencedPaths)
        {
            if (!seenPaths.Add(relPath))
                continue;

            if (!TryResolveSafePath(relPath, out var fullPath) || !File.Exists(fullPath))
                throw new InvalidDataException(
                    $"Das referenzierte Gebäude-Medium '{Path.GetFileName(relPath)}' fehlt und kann nicht exportiert werden.");

            var info = new FileInfo(fullPath);
            if (info.Length <= 0 || info.Length > MaxMediaBytes)
                throw new InvalidDataException(
                    $"Das Gebäude-Medium '{Path.GetFileName(fullPath)}' ist leer oder überschreitet die maximale Exportgröße von {MaxMediaBytes / (1024 * 1024)} MB.");

            var bytes = File.ReadAllBytes(fullPath);
            if (bytes.Length == 0 || bytes.LongLength > MaxMediaBytes)
                throw new InvalidDataException(
                    $"Das Gebäude-Medium '{Path.GetFileName(fullPath)}' ist leer oder überschreitet die maximale Exportgröße von {MaxMediaBytes / (1024 * 1024)} MB.");

            result.Add(new GebaeudeExportMedium
            {
                RelativePath = relPath,
                FileName = Path.GetFileName(fullPath),
                ContentBase64 = Convert.ToBase64String(bytes)
            });
        }

        return result;
    }

    public static void MergeIntoCollections(
        EinsatzExportPacket packet,
        Guid targetStorageId,
        List<GebaeudeObjekt> targetObjekte,
        List<GebaeudeEtage> targetEtagen,
        List<GebaeudeMarker> targetMarker,
        List<GebaeudeAuditEntry> targetProtokoll,
        Dictionary<string, int>? targetZaehler = null,
        IReadOnlyDictionary<string, string>? teamIdRemapping = null,
        IReadOnlyDictionary<string, string>? targetTeamNamesById = null,
        MergeHistoryEntry? historyEntry = null)
    {
        var hasImportedGebaeude =
            (packet.GebaeudeObjekte?.Count ?? 0) > 0 ||
            (packet.GebaeudeEtagen?.Count ?? 0) > 0 ||
            (packet.GebaeudeMarker?.Count ?? 0) > 0 ||
            (packet.GebaeudeProtokoll?.Count ?? 0) > 0;

        if (!hasImportedGebaeude)
            return;

        if (targetStorageId == Guid.Empty)
            throw new ArgumentException("targetStorageId darf nicht leer sein.", nameof(targetStorageId));

        var mediaLookup = (packet.GebaeudeMedien ?? [])
            .Where(m => !string.IsNullOrWhiteSpace(m.RelativePath) && !string.IsNullOrWhiteSpace(m.ContentBase64))
            .GroupBy(m => m.RelativePath, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(g => g.Key, g => g.First(), StringComparer.OrdinalIgnoreCase);

        var importSuffix = string.IsNullOrWhiteSpace(packet.Label) ? "Import" : packet.Label.Trim();
        var objektIdMap = new Dictionary<Guid, Guid>();
        var etageIdMap = new Dictionary<Guid, Guid>();
        var displayIdRemap = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        // 1. Objekte zusammenführen
        var nextObjSort = targetObjekte.Count == 0 ? 0 : targetObjekte.Max(o => o.SortOrder) + 1;
        foreach (var srcObj in (packet.GebaeudeObjekte ?? []).OrderBy(o => o.SortOrder).ThenBy(o => o.CreatedAt))
        {
            var existingById = targetObjekte.FirstOrDefault(o => o.Id == srcObj.Id);
            if (existingById is not null)
            {
                objektIdMap[srcObj.Id] = existingById.Id;
                continue;
            }

            var existingByName = targetObjekte.FirstOrDefault(o =>
                string.Equals(o.Name?.Trim(), srcObj.Name?.Trim(), StringComparison.OrdinalIgnoreCase));
            if (existingByName is not null)
            {
                objektIdMap[srcObj.Id] = existingByName.Id;
                continue;
            }

            var newObj = new GebaeudeObjekt
            {
                Id = srcObj.Id == Guid.Empty ? Guid.NewGuid() : srcObj.Id,
                Name = string.IsNullOrWhiteSpace(srcObj.Name) ? "Importiertes Gebäude" : srcObj.Name.Trim(),
                SortOrder = nextObjSort++,
                CreatedAt = srcObj.CreatedAt
            };
            targetObjekte.Add(newObj);
            objektIdMap[srcObj.Id] = newObj.Id;
            historyEntry?.AddedGebaeudeObjektIds.Add(newObj.Id.ToString());
        }

        Guid EnsureMappedObjekt(Guid importedObjektId)
        {
            if (objektIdMap.TryGetValue(importedObjektId, out var mapped))
                return mapped;

            var fallback = targetObjekte.FirstOrDefault();
            if (fallback is null)
            {
                fallback = new GebaeudeObjekt
                {
                    Id = importedObjektId == Guid.Empty ? Guid.NewGuid() : importedObjektId,
                    Name = "Hauptgebäude",
                    SortOrder = nextObjSort++
                };
                targetObjekte.Add(fallback);
                historyEntry?.AddedGebaeudeObjektIds.Add(fallback.Id.ToString());
            }

            objektIdMap[importedObjektId] = fallback.Id;
            return fallback.Id;
        }

        // 2. Etagen zusammenführen & Lageplan-Medien wiederherstellen
        foreach (var srcEtage in (packet.GebaeudeEtagen ?? []).OrderBy(e => e.SortIndex).ThenBy(e => e.CreatedAt))
        {
            var mappedObjektId = EnsureMappedObjekt(srcEtage.ObjektId);
            var existingById = targetEtagen.FirstOrDefault(e => e.Id == srcEtage.Id);
            if (existingById is not null)
            {
                etageIdMap[srcEtage.Id] = existingById.Id;
                continue;
            }

            var sameNameFloor = targetEtagen.FirstOrDefault(e =>
                e.ObjektId == mappedObjektId &&
                string.Equals(e.Name?.Trim(), srcEtage.Name?.Trim(), StringComparison.OrdinalIgnoreCase));

            // Wenn beide keinen eigenen Lageplan haben, auf bestehende Etage mappen;
            // wenn ein Plan beteiligt ist, eigene Etage mit Suffix anlegen, damit Prozent-Koordinaten exakt bleiben
            if (sameNameFloor is not null && !srcEtage.HatPlan && !sameNameFloor.HatPlan)
            {
                etageIdMap[srcEtage.Id] = sameNameFloor.Id;
                continue;
            }

            var newEtageId = srcEtage.Id == Guid.Empty || targetEtagen.Any(e => e.Id == srcEtage.Id)
                ? Guid.NewGuid()
                : srcEtage.Id;

            var baseName = string.IsNullOrWhiteSpace(srcEtage.Name) ? "Etage" : srcEtage.Name.Trim();
            var finalName = sameNameFloor is not null
                ? MakeUniqueFloorName(targetEtagen, mappedObjektId, $"{baseName} ({importSuffix})")
                : baseName;

            string? restoredPlanRel = null;
            int planW = 0, planH = 0;
            if (!string.IsNullOrWhiteSpace(srcEtage.PlanImageRelativePath)
                && TryRestoreMediumToStorage(srcEtage.PlanImageRelativePath, mediaLookup, targetStorageId, "plans", newEtageId, out restoredPlanRel))
            {
                planW = srcEtage.PlanWidthPx;
                planH = srcEtage.PlanHeightPx;
                if (historyEntry is not null && restoredPlanRel is not null)
                    historyEntry.AddedGebaeudeMediaPaths.Add(restoredPlanRel);
            }

            var newEtage = new GebaeudeEtage
            {
                Id = newEtageId,
                ObjektId = mappedObjektId,
                Name = finalName,
                SortIndex = srcEtage.SortIndex,
                PlanImageRelativePath = restoredPlanRel,
                PlanWidthPx = planW,
                PlanHeightPx = planH,
                OriginalFileName = srcEtage.OriginalFileName,
                PlanUploadedAt = restoredPlanRel is not null ? srcEtage.PlanUploadedAt : null,
                CreatedAt = srcEtage.CreatedAt
            };

            targetEtagen.Add(newEtage);
            etageIdMap[srcEtage.Id] = newEtage.Id;
            if (historyEntry is not null)
            {
                historyEntry.AddedGebaeudeEtageIds.Add(newEtage.Id.ToString());
                historyEntry.GebaeudeEtagenAdded++;
            }
        }

        // 3. Marker zusammenführen, Team-Remapping, DisplayId-Kollisionsschutz & Foto-Medien wiederherstellen
        var existingMarkerIds = new HashSet<Guid>(targetMarker.Select(m => m.Id));
        var usedDisplayIds = new HashSet<string>(
            targetMarker.Select(m => m.DisplayId).Where(d => !string.IsNullOrWhiteSpace(d)),
            StringComparer.OrdinalIgnoreCase);
        var usedFotoIds = new HashSet<Guid>(
            targetMarker.SelectMany(m => m.Fotos ?? []).Select(f => f.Id));

        foreach (var srcMarker in packet.GebaeudeMarker ?? [])
        {
            if (existingMarkerIds.Contains(srcMarker.Id))
                continue;

            Guid mappedEtageId;
            if (!etageIdMap.TryGetValue(srcMarker.EtageId, out mappedEtageId))
            {
                var existingTargetFloor = targetEtagen.FirstOrDefault(e => e.Id == srcMarker.EtageId);
                if (existingTargetFloor is not null)
                {
                    mappedEtageId = existingTargetFloor.Id;
                }
                else
                {
                    var fallbackObjId = EnsureMappedObjekt(srcMarker.ObjektId);
                    var fallbackEtage = new GebaeudeEtage
                    {
                        Id = srcMarker.EtageId == Guid.Empty ? Guid.NewGuid() : srcMarker.EtageId,
                        ObjektId = fallbackObjId,
                        Name = "Importierte Etage",
                        SortIndex = 0
                    };
                    targetEtagen.Add(fallbackEtage);
                    etageIdMap[srcMarker.EtageId] = fallbackEtage.Id;
                    mappedEtageId = fallbackEtage.Id;
                    if (historyEntry is not null)
                    {
                        historyEntry.AddedGebaeudeEtageIds.Add(fallbackEtage.Id.ToString());
                        historyEntry.GebaeudeEtagenAdded++;
                    }
                }
            }

            var owningFloor = targetEtagen.First(e => e.Id == mappedEtageId);
            var clone = srcMarker.Clone();
            clone.Id = srcMarker.Id == Guid.Empty ? Guid.NewGuid() : srcMarker.Id;
            clone.EtageId = mappedEtageId;
            clone.ObjektId = owningFloor.ObjektId;
            clone.XPercent = GebaeudeStatistik.ClampPercent(clone.XPercent);
            clone.YPercent = GebaeudeStatistik.ClampPercent(clone.YPercent);

            if (!string.IsNullOrWhiteSpace(clone.AssignedTeamId)
                && teamIdRemapping is not null
                && teamIdRemapping.TryGetValue(clone.AssignedTeamId, out var remappedTeamId))
            {
                clone.AssignedTeamId = string.IsNullOrWhiteSpace(remappedTeamId) ? null : remappedTeamId;
                if (clone.AssignedTeamId is not null
                    && targetTeamNamesById is not null
                    && targetTeamNamesById.TryGetValue(clone.AssignedTeamId, out var resolvedTeamName))
                {
                    clone.AssignedTeamName = resolvedTeamName;
                }
            }

            var originalDisplayId = clone.DisplayId;
            if (string.IsNullOrWhiteSpace(clone.DisplayId) || usedDisplayIds.Contains(clone.DisplayId))
            {
                clone.DisplayId = AllocateNextDisplayId(clone.Typ, usedDisplayIds, targetZaehler);
                if (!string.IsNullOrWhiteSpace(originalDisplayId))
                    displayIdRemap[originalDisplayId] = clone.DisplayId;
            }
            else
            {
                usedDisplayIds.Add(clone.DisplayId);
                UpdateZaehlerFloor(clone.DisplayId, clone.Typ, targetZaehler);
            }

            // Fotos wiederherstellen
            var restoredFotos = new List<GebaeudeMarkerFoto>();
            foreach (var srcFoto in srcMarker.Fotos ?? [])
            {
                var fotoId = srcFoto.Id == Guid.Empty || usedFotoIds.Contains(srcFoto.Id)
                    ? Guid.NewGuid()
                    : srcFoto.Id;

                if (TryRestoreMediumToStorage(srcFoto.ImageRelativePath, mediaLookup, targetStorageId, "fotos", fotoId, out var newFotoRel)
                    && newFotoRel is not null)
                {
                    var fotoCopy = srcFoto.Clone();
                    fotoCopy.Id = fotoId;
                    fotoCopy.ImageRelativePath = newFotoRel;
                    restoredFotos.Add(fotoCopy);
                    usedFotoIds.Add(fotoId);
                    historyEntry?.AddedGebaeudeMediaPaths.Add(newFotoRel);
                }
            }
            clone.Fotos = restoredFotos;

            targetMarker.Add(clone);
            existingMarkerIds.Add(clone.Id);
            if (historyEntry is not null)
            {
                historyEntry.AddedGebaeudeMarkerIds.Add(clone.Id.ToString());
                historyEntry.GebaeudeMarkerAdded++;
            }
        }

        // 4. Audit-Protokoll zusammenführen
        var existingAuditIds = new HashSet<Guid>(targetProtokoll.Select(a => a.Id));
        foreach (var srcAudit in (packet.GebaeudeProtokoll ?? []).OrderBy(a => a.Timestamp))
        {
            if (existingAuditIds.Contains(srcAudit.Id))
                continue;

            var mappedObjId = srcAudit.ObjektId.HasValue && objektIdMap.TryGetValue(srcAudit.ObjektId.Value, out var mo)
                ? mo
                : srcAudit.ObjektId;
            var mappedEtId = srcAudit.EtageId.HasValue && etageIdMap.TryGetValue(srcAudit.EtageId.Value, out var me)
                ? me
                : srcAudit.EtageId;

            var markerDisp = srcAudit.MarkerDisplayId;
            if (!string.IsNullOrWhiteSpace(markerDisp) && displayIdRemap.TryGetValue(markerDisp, out var remappedDisp))
                markerDisp = remappedDisp;

            var copy = new GebaeudeAuditEntry
            {
                Id = srcAudit.Id == Guid.Empty ? Guid.NewGuid() : srcAudit.Id,
                Timestamp = srcAudit.Timestamp,
                Bediener = srcAudit.Bediener,
                ObjektId = mappedObjId,
                ObjektName = srcAudit.ObjektName,
                EtageId = mappedEtId,
                EtageName = srcAudit.EtageName,
                MarkerDisplayId = markerDisp,
                Aktion = srcAudit.Aktion,
                AlterZustand = srcAudit.AlterZustand,
                NeuerZustand = srcAudit.NeuerZustand
            };

            targetProtokoll.Add(copy);
            existingAuditIds.Add(copy.Id);
            historyEntry?.AddedGebaeudeAuditIds.Add(copy.Id.ToString());
        }
    }

    public static void RevertFromCollections(
        MergeHistoryEntry entry,
        List<GebaeudeObjekt>? objekte,
        List<GebaeudeEtage>? etagen,
        List<GebaeudeMarker>? marker,
        List<GebaeudeAuditEntry>? protokoll)
    {
        var markerSet = ParseGuidSet(entry.AddedGebaeudeMarkerIds);
        var etageSet = ParseGuidSet(entry.AddedGebaeudeEtageIds);
        var objektSet = ParseGuidSet(entry.AddedGebaeudeObjektIds);
        var auditSet = ParseGuidSet(entry.AddedGebaeudeAuditIds);

        if (markerSet.Count > 0)
            marker?.RemoveAll(m => markerSet.Contains(m.Id));
        if (etageSet.Count > 0)
            etagen?.RemoveAll(e => etageSet.Contains(e.Id));
        if (objektSet.Count > 0)
            objekte?.RemoveAll(o => objektSet.Contains(o.Id));
        if (auditSet.Count > 0)
            protokoll?.RemoveAll(a => auditSet.Contains(a.Id));

        foreach (var relPath in entry.AddedGebaeudeMediaPaths ?? [])
        {
            if (TryResolveSafePath(relPath, out var fullPath))
            {
                try
                {
                    if (File.Exists(fullPath))
                        File.Delete(fullPath);
                }
                catch
                {
                    // Ignorieren
                }
            }
        }
    }

    private static HashSet<Guid> ParseGuidSet(IEnumerable<string>? raw) =>
        (raw ?? [])
            .Select(s => Guid.TryParse(s, out var g) ? g : Guid.Empty)
            .Where(g => g != Guid.Empty)
            .ToHashSet();

    private static string MakeUniqueFloorName(List<GebaeudeEtage> existing, Guid objektId, string desired)
    {
        var candidate = desired;
        var n = 2;
        while (existing.Any(e => e.ObjektId == objektId && string.Equals(e.Name, candidate, StringComparison.OrdinalIgnoreCase)))
        {
            candidate = $"{desired} {n++}";
        }
        return candidate;
    }

    private static string AllocateNextDisplayId(
        GebaeudeMarkerTyp typ,
        HashSet<string> usedDisplayIds,
        Dictionary<string, int>? targetZaehler)
    {
        var prefix = typ.GetIdPraefix();
        var n = (targetZaehler?.GetValueOrDefault(prefix, 0) ?? 0) + 1;
        string candidate;
        do
        {
            candidate = $"{prefix}-{n}";
            n++;
        }
        while (!usedDisplayIds.Add(candidate));

        if (targetZaehler is not null)
            targetZaehler[prefix] = n - 1;

        return candidate;
    }

    private static void UpdateZaehlerFloor(string displayId, GebaeudeMarkerTyp typ, Dictionary<string, int>? targetZaehler)
    {
        if (targetZaehler is null) return;
        var prefix = typ.GetIdPraefix();
        if (displayId.StartsWith(prefix + "-", StringComparison.OrdinalIgnoreCase)
            && int.TryParse(displayId[(prefix.Length + 1)..], out var num)
            && num > targetZaehler.GetValueOrDefault(prefix, 0))
        {
            targetZaehler[prefix] = num;
        }
    }

    private static bool TryRestoreMediumToStorage(
        string? exportedRelPath,
        IReadOnlyDictionary<string, GebaeudeExportMedium> mediaLookup,
        Guid targetStorageId,
        string subFolder,
        Guid entityId,
        out string? newRelativePath)
    {
        newRelativePath = null;
        if (string.IsNullOrWhiteSpace(exportedRelPath))
            return false;

        byte[]? bytes = null;
        string ext = Path.GetExtension(exportedRelPath).ToLowerInvariant();

        if (mediaLookup.TryGetValue(exportedRelPath, out var embedded))
        {
            var embeddedExt = Path.GetExtension(embedded.FileName ?? string.Empty).ToLowerInvariant();
            if (!string.IsNullOrEmpty(embeddedExt))
                ext = embeddedExt;

            try
            {
                bytes = Convert.FromBase64String(embedded.ContentBase64);
            }
            catch
            {
                bytes = null;
            }
        }
        else if (TryResolveSafePath(exportedRelPath, out var localExisting) && File.Exists(localExisting))
        {
            // Fallback für ältere Pakete auf demselben Server
            try
            {
                var info = new FileInfo(localExisting);
                if (info.Length > 0 && info.Length <= MaxMediaBytes)
                    bytes = File.ReadAllBytes(localExisting);
            }
            catch
            {
                bytes = null;
            }
        }

        if (bytes is null || bytes.Length == 0 || bytes.Length > MaxMediaBytes)
            return false;

        if (!AllowedRasterExtensions.Contains(ext) || !HasValidRasterHeader(bytes, ext))
            return false;

        try
        {
            var gebaeudeDir = AppPathResolver.GetGebaeudeDirectory();
            var targetDir = Path.Combine(gebaeudeDir, targetStorageId.ToString("N"), subFolder);
            Directory.CreateDirectory(targetDir);

            var rev = Guid.NewGuid().ToString("N")[..8];
            var fileName = subFolder == "plans" ? $"{entityId:N}-{rev}{ext}" : $"{entityId:N}{ext}";
            var fullPath = Path.Combine(targetDir, fileName);
            File.WriteAllBytes(fullPath, bytes);

            newRelativePath = Path.Combine("gebaeude", targetStorageId.ToString("N"), subFolder, fileName).Replace('\\', '/');
            return true;
        }
        catch
        {
            newRelativePath = null;
            return false;
        }
    }

    private static bool TryResolveSafePath(string relativePath, out string fullPath)
    {
        fullPath = string.Empty;
        if (string.IsNullOrWhiteSpace(relativePath))
            return false;

        var dataDir = Path.GetFullPath(AppPathResolver.GetDataDirectory());
        var gebaeudeRoot = Path.GetFullPath(AppPathResolver.GetGebaeudeDirectory());
        if (!gebaeudeRoot.EndsWith(Path.DirectorySeparatorChar))
            gebaeudeRoot += Path.DirectorySeparatorChar;

        var norm = relativePath.Replace('/', Path.DirectorySeparatorChar).Replace('\\', Path.DirectorySeparatorChar);
        var candidate = Path.GetFullPath(Path.Combine(dataDir, norm));
        if (!candidate.StartsWith(gebaeudeRoot, StringComparison.Ordinal))
            return false;

        fullPath = candidate;
        return true;
    }

    private static bool HasValidRasterHeader(byte[] bytes, string ext)
    {
        if (bytes.Length < 12) return false;
        bool isJpeg = bytes[0] == 0xFF && bytes[1] == 0xD8 && bytes[2] == 0xFF;
        bool isPng = bytes[0] == 0x89 && bytes[1] == 0x50 && bytes[2] == 0x4E && bytes[3] == 0x47
                  && bytes[4] == 0x0D && bytes[5] == 0x0A && bytes[6] == 0x1A && bytes[7] == 0x0A;
        bool isWebp = bytes[0] == 0x52 && bytes[1] == 0x49 && bytes[2] == 0x46 && bytes[3] == 0x46
                   && bytes[8] == 0x57 && bytes[9] == 0x45 && bytes[10] == 0x42 && bytes[11] == 0x50;

        return ext switch
        {
            ".jpg" or ".jpeg" => isJpeg,
            ".png" => isPng,
            ".webp" => isWebp,
            _ => false
        };
    }
}
