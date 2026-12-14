using Einsatzueberwachung.Domain.Interfaces;
using Einsatzueberwachung.Server.Services;
using Microsoft.AspNetCore.Mvc;

namespace Einsatzueberwachung.Server.Controllers;

/// <summary>
/// Liefert und speichert Etagen-Lagepläne sowie Vor-Ort-Fotos für die Gebäude-Lagekarte (#108).
/// Unterliegt der Fallback-Autorisierung der Einsatzleitung (nicht öffentlich über PublicAccess erreichbar).
/// </summary>
[ApiController]
[Route("api/gebaeude")]
public sealed class GebaeudeController : ControllerBase
{
    private readonly IEinsatzService _einsatzService;
    private readonly IArchivService _archivService;
    private readonly GebaeudeMedienSpeicher _speicher;
    private readonly LeitungsGeraetNamen _geraeteNamen;

    public GebaeudeController(
        IEinsatzService einsatzService,
        IArchivService archivService,
        GebaeudeMedienSpeicher speicher,
        LeitungsGeraetNamen geraeteNamen)
    {
        _einsatzService = einsatzService;
        _archivService = archivService;
        _speicher = speicher;
        _geraeteNamen = geraeteNamen;
    }

    private string CurrentBediener =>
        LeitungsGeraetNamen.Absender(_geraeteNamen.NameFuer(HttpContext.Connection.RemoteIpAddress));

    [HttpGet("etagen/{etageId:guid}/plan")]
    public async Task<IActionResult> GetEtagenPlan(Guid etageId, [FromQuery] string? archivId = null)
    {
        string? relPath;
        if (!string.IsNullOrWhiteSpace(archivId))
        {
            var archived = await _archivService.GetByIdAsync(archivId);
            relPath = archived?.GebaeudeEtagen?.FirstOrDefault(e => e.Id == etageId)?.PlanImageRelativePath;
        }
        else
        {
            relPath = _einsatzService.CurrentEinsatz.GebaeudeEtagen?.FirstOrDefault(e => e.Id == etageId)?.PlanImageRelativePath;
        }

        if (!GebaeudeMedienSpeicher.TryResolveFullPath(relPath, out var fullPath) || !System.IO.File.Exists(fullPath))
            return NotFound();

        var mime = Path.GetExtension(fullPath).ToLowerInvariant() switch
        {
            ".png" => "image/png",
            ".webp" => "image/webp",
            _ => "image/jpeg"
        };
        return PhysicalFile(fullPath, mime);
    }

    [HttpPost("etagen/{etageId:guid}/plan")]
    [RequestSizeLimit(GebaeudeMedienSpeicher.MaxPlanBytes + 1024 * 64)]
    public async Task<IActionResult> UploadEtagenPlan(
        Guid etageId,
        [FromForm] IFormFile? file,
        [FromForm] int quarterTurns = 0,
        [FromForm] double cropLeft = 0,
        [FromForm] double cropTop = 0,
        [FromForm] double cropWidth = 100,
        [FromForm] double cropHeight = 100,
        [FromForm] string? displayName = null)
    {
        if (file is null || file.Length == 0)
            return BadRequest(new { error = "Keine Datei übermittelt." });

        if (file.Length > GebaeudeMedienSpeicher.MaxPlanBytes)
            return BadRequest(new { error = $"Datei zu groß (max. {GebaeudeMedienSpeicher.MaxPlanBytes / (1024 * 1024)} MB)." });

        using var ms = new MemoryStream();
        await file.CopyToAsync(ms);

        var (etage, fehler) = await _speicher.SpeicherePlanAsync(
            etageId,
            ms.ToArray(),
            file.FileName,
            quarterTurns,
            cropLeft,
            cropTop,
            cropWidth,
            cropHeight,
            displayName,
            CurrentBediener);

        return etage is null ? BadRequest(new { error = fehler }) : Ok(etage);
    }

    public sealed record PlanAnpassenAnfrage(
        int QuarterTurns = 0,
        double CropLeft = 0,
        double CropTop = 0,
        double CropWidth = 100,
        double CropHeight = 100,
        bool MarkerMittransformieren = true);

    [HttpPost("etagen/{etageId:guid}/plan/anpassen")]
    public async Task<IActionResult> PassePlanAn(Guid etageId, [FromBody] PlanAnpassenAnfrage? anfrage)
    {
        var req = anfrage ?? new PlanAnpassenAnfrage();
        var (etage, fehler) = await _speicher.BearbeiteVorhandenenPlanAsync(
            etageId,
            req.QuarterTurns,
            req.CropLeft,
            req.CropTop,
            req.CropWidth,
            req.CropHeight,
            req.MarkerMittransformieren,
            CurrentBediener);

        return etage is null ? BadRequest(new { error = fehler }) : Ok(etage);
    }

    [HttpGet("fotos/{fotoId:guid}")]
    public async Task<IActionResult> GetMarkerFoto(Guid fotoId, [FromQuery] string? archivId = null)
    {
        string? relPath;
        if (!string.IsNullOrWhiteSpace(archivId))
        {
            var archived = await _archivService.GetByIdAsync(archivId);
            relPath = archived?.GebaeudeMarker?
                .SelectMany(m => m.Fotos ?? [])
                .FirstOrDefault(f => f.Id == fotoId)?.ImageRelativePath;
        }
        else
        {
            relPath = _einsatzService.CurrentEinsatz.GebaeudeMarker?
                .SelectMany(m => m.Fotos ?? [])
                .FirstOrDefault(f => f.Id == fotoId)?.ImageRelativePath;
        }

        if (!GebaeudeMedienSpeicher.TryResolveFullPath(relPath, out var fullPath) || !System.IO.File.Exists(fullPath))
            return NotFound();

        return PhysicalFile(fullPath, "image/jpeg");
    }

    [HttpPost("marker/{markerId:guid}/fotos")]
    [RequestSizeLimit(GebaeudeMedienSpeicher.MaxFotoBytes + 1024 * 64)]
    public async Task<IActionResult> UploadMarkerFoto(
        Guid markerId,
        [FromForm] IFormFile? file,
        [FromForm] string? caption = null)
    {
        if (file is null || file.Length == 0)
            return BadRequest(new { error = "Keine Bilddatei übermittelt." });

        if (file.Length > GebaeudeMedienSpeicher.MaxFotoBytes)
            return BadRequest(new { error = $"Foto zu groß (max. {GebaeudeMedienSpeicher.MaxFotoBytes / (1024 * 1024)} MB)." });

        using var ms = new MemoryStream();
        await file.CopyToAsync(ms);

        var (foto, fehler) = await _speicher.SpeichereMarkerFotoAsync(
            markerId,
            ms.ToArray(),
            file.FileName,
            caption,
            CurrentBediener);

        return foto is null ? BadRequest(new { error = fehler }) : Ok(foto);
    }

    [HttpDelete("marker/{markerId:guid}/fotos/{fotoId:guid}")]
    public async Task<IActionResult> DeleteMarkerFoto(Guid markerId, Guid fotoId) =>
        await _speicher.LoescheMarkerFotoAsync(markerId, fotoId, CurrentBediener) ? NoContent() : NotFound();
}
