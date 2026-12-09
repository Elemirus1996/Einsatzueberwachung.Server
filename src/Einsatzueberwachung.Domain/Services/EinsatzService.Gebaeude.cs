using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading.Tasks;
using Einsatzueberwachung.Domain.Models;
using Einsatzueberwachung.Domain.Models.Enums;

namespace Einsatzueberwachung.Domain.Services;

public partial class EinsatzService
{
    private readonly object _gebaeudeSync = new();

    private void EnsureGebaeudeCollectionsInitialized()
    {
        if (_currentEinsatz.GebaeudeStorageId == Guid.Empty)
            _currentEinsatz.GebaeudeStorageId = Guid.NewGuid();
        _currentEinsatz.GebaeudeObjekte ??= new List<GebaeudeObjekt>();
        _currentEinsatz.GebaeudeEtagen ??= new List<GebaeudeEtage>();
        _currentEinsatz.GebaeudeMarker ??= new List<GebaeudeMarker>();
        _currentEinsatz.GebaeudeMarkerZaehler ??= new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
    }

    public Task<GebaeudeObjekt> EnsureDefaultGebaeudeObjektAsync(string bediener = "Einsatzleitung")
    {
        GebaeudeObjekt objekt;
        GebaeudeAuditEntry? audit = null;

        lock (_gebaeudeSync)
        {
            EnsureGebaeudeCollectionsInitialized();
            var existing = _currentEinsatz.GebaeudeObjekte
                .OrderBy(o => o.SortOrder)
                .ThenBy(o => o.CreatedAt)
                .FirstOrDefault();

            if (existing is not null)
                return Task.FromResult(existing);

            objekt = new GebaeudeObjekt
            {
                Id = Guid.NewGuid(),
                Name = "Hauptgebäude",
                SortOrder = 0,
                CreatedAt = GetServerNowLocal()
            };
            _currentEinsatz.GebaeudeObjekte.Add(objekt);
            audit = AppendGebaeudeAuditUnsafe(
                bediener,
                objekt.Id,
                objekt.Name,
                null,
                string.Empty,
                null,
                "Einsatzobjekt angelegt",
                null,
                objekt.Name);
        }

        RaiseGebaeudeEvents(audit);
        return Task.FromResult(objekt);
    }

    public Task<GebaeudeObjekt> AddGebaeudeObjektAsync(string name, string bediener = "Einsatzleitung")
    {
        var trimmed = string.IsNullOrWhiteSpace(name) ? "Neues Gebäude" : name.Trim();
        GebaeudeObjekt objekt;
        GebaeudeAuditEntry audit;

        lock (_gebaeudeSync)
        {
            EnsureGebaeudeCollectionsInitialized();
            var nextSort = _currentEinsatz.GebaeudeObjekte.Count == 0
                ? 0
                : _currentEinsatz.GebaeudeObjekte.Max(o => o.SortOrder) + 1;

            objekt = new GebaeudeObjekt
            {
                Id = Guid.NewGuid(),
                Name = trimmed,
                SortOrder = nextSort,
                CreatedAt = GetServerNowLocal()
            };
            _currentEinsatz.GebaeudeObjekte.Add(objekt);
            audit = AppendGebaeudeAuditUnsafe(
                bediener,
                objekt.Id,
                objekt.Name,
                null,
                string.Empty,
                null,
                "Einsatzobjekt angelegt",
                null,
                objekt.Name);
        }

        RaiseGebaeudeEvents(audit);
        return Task.FromResult(objekt);
    }

    public Task<GebaeudeObjekt?> UpdateGebaeudeObjektAsync(Guid objektId, string name, string bediener = "Einsatzleitung")
    {
        if (string.IsNullOrWhiteSpace(name))
            throw new ArgumentException("Der Gebäudename darf nicht leer sein.", nameof(name));

        GebaeudeObjekt? objekt;
        GebaeudeAuditEntry? audit = null;

        lock (_gebaeudeSync)
        {
            EnsureGebaeudeCollectionsInitialized();
            objekt = _currentEinsatz.GebaeudeObjekte.FirstOrDefault(o => o.Id == objektId);
            if (objekt is null)
                return Task.FromResult<GebaeudeObjekt?>(null);

            var alterName = objekt.Name;
            var neuerName = name.Trim();
            if (!string.Equals(alterName, neuerName, StringComparison.Ordinal))
            {
                objekt.Name = neuerName;
                audit = AppendGebaeudeAuditUnsafe(
                    bediener,
                    objekt.Id,
                    objekt.Name,
                    null,
                    string.Empty,
                    null,
                    "Einsatzobjekt umbenannt",
                    alterName,
                    neuerName);
            }
        }

        if (audit is not null)
            RaiseGebaeudeEvents(audit);

        return Task.FromResult<GebaeudeObjekt?>(objekt);
    }

    public Task<bool> RemoveGebaeudeObjektAsync(Guid objektId, string bediener = "Einsatzleitung")
    {
        GebaeudeAuditEntry? audit = null;
        lock (_gebaeudeSync)
        {
            EnsureGebaeudeCollectionsInitialized();
            var objekt = _currentEinsatz.GebaeudeObjekte.FirstOrDefault(o => o.Id == objektId);
            if (objekt is null)
                return Task.FromResult(false);

            var etagenCount = _currentEinsatz.GebaeudeEtagen.RemoveAll(e => e.ObjektId == objektId);
            var markerCount = _currentEinsatz.GebaeudeMarker.RemoveAll(m => m.ObjektId == objektId);
            _currentEinsatz.GebaeudeObjekte.Remove(objekt);

            audit = AppendGebaeudeAuditUnsafe(
                bediener,
                objekt.Id,
                objekt.Name,
                null,
                string.Empty,
                null,
                "Einsatzobjekt entfernt",
                $"{objekt.Name} ({etagenCount} Etagen, {markerCount} Marker)",
                "Gelöscht");
        }

        RaiseGebaeudeEvents(audit);
        return Task.FromResult(true);
    }

    public Task<GebaeudeEtage> AddGebaeudeEtageAsync(Guid objektId, string name, int? sortIndex = null, string bediener = "Einsatzleitung")
    {
        var trimmed = string.IsNullOrWhiteSpace(name) ? "Neue Etage" : name.Trim();
        GebaeudeEtage etage;
        GebaeudeAuditEntry audit;

        lock (_gebaeudeSync)
        {
            EnsureGebaeudeCollectionsInitialized();
            var objekt = _currentEinsatz.GebaeudeObjekte.FirstOrDefault(o => o.Id == objektId)
                ?? throw new InvalidOperationException("Das ausgewählte Einsatzobjekt existiert nicht.");

            var existingEtagen = _currentEinsatz.GebaeudeEtagen.Where(e => e.ObjektId == objektId).ToList();
            var resolvedSort = sortIndex ?? InferDefaultSortIndex(trimmed, existingEtagen);

            etage = new GebaeudeEtage
            {
                Id = Guid.NewGuid(),
                ObjektId = objektId,
                Name = trimmed,
                SortIndex = resolvedSort,
                CreatedAt = GetServerNowLocal()
            };
            _currentEinsatz.GebaeudeEtagen.Add(etage);

            audit = AppendGebaeudeAuditUnsafe(
                bediener,
                objekt.Id,
                objekt.Name,
                etage.Id,
                etage.Name,
                null,
                "Etage angelegt",
                null,
                $"{etage.Name} (Ebene {etage.SortIndex})");
        }

        RaiseGebaeudeEvents(audit);
        return Task.FromResult(etage);
    }

    public Task<GebaeudeEtage?> UpdateGebaeudeEtageAsync(Guid etageId, string name, int sortIndex, string bediener = "Einsatzleitung")
    {
        if (string.IsNullOrWhiteSpace(name))
            throw new ArgumentException("Der Etagenname darf nicht leer sein.", nameof(name));

        GebaeudeEtage? etage;
        GebaeudeAuditEntry? audit = null;

        lock (_gebaeudeSync)
        {
            EnsureGebaeudeCollectionsInitialized();
            etage = _currentEinsatz.GebaeudeEtagen.FirstOrDefault(e => e.Id == etageId);
            if (etage is null)
                return Task.FromResult<GebaeudeEtage?>(null);

            var objekt = _currentEinsatz.GebaeudeObjekte.FirstOrDefault(o => o.Id == etage.ObjektId);
            var vorher = $"{etage.Name} (Ebene {etage.SortIndex})";
            var neuerName = name.Trim();

            if (!string.Equals(etage.Name, neuerName, StringComparison.Ordinal) || etage.SortIndex != sortIndex)
            {
                etage.Name = neuerName;
                etage.SortIndex = sortIndex;
                var nachher = $"{etage.Name} (Ebene {etage.SortIndex})";
                audit = AppendGebaeudeAuditUnsafe(
                    bediener,
                    etage.ObjektId,
                    objekt?.Name ?? string.Empty,
                    etage.Id,
                    etage.Name,
                    null,
                    "Etage bearbeitet",
                    vorher,
                    nachher);
            }
        }

        if (audit is not null)
            RaiseGebaeudeEvents(audit);

        return Task.FromResult<GebaeudeEtage?>(etage);
    }

    public Task<GebaeudeEtage?> SetGebaeudeEtagePlanAsync(
        Guid etageId,
        string relativePath,
        int widthPx,
        int heightPx,
        string? originalFileName,
        string bediener = "Einsatzleitung")
    {
        GebaeudeEtage? etage;
        GebaeudeAuditEntry audit;

        lock (_gebaeudeSync)
        {
            EnsureGebaeudeCollectionsInitialized();
            etage = _currentEinsatz.GebaeudeEtagen.FirstOrDefault(e => e.Id == etageId);
            if (etage is null)
                return Task.FromResult<GebaeudeEtage?>(null);

            var objekt = _currentEinsatz.GebaeudeObjekte.FirstOrDefault(o => o.Id == etage.ObjektId);
            var vorher = etage.HatPlan
                ? $"{etage.OriginalFileName ?? "Lageplan"} ({etage.PlanWidthPx}×{etage.PlanHeightPx} px)"
                : "Kein Plan";

            etage.PlanImageRelativePath = relativePath;
            etage.PlanWidthPx = widthPx;
            etage.PlanHeightPx = heightPx;
            if (!string.IsNullOrWhiteSpace(originalFileName))
                etage.OriginalFileName = originalFileName;
            etage.PlanUploadedAt = GetServerNowLocal();

            var nachher = $"{etage.OriginalFileName ?? "Lageplan"} ({widthPx}×{heightPx} px)";
            audit = AppendGebaeudeAuditUnsafe(
                bediener,
                etage.ObjektId,
                objekt?.Name ?? string.Empty,
                etage.Id,
                etage.Name,
                null,
                "Lageplan aktualisiert",
                vorher,
                nachher);
        }

        RaiseGebaeudeEvents(audit);
        return Task.FromResult<GebaeudeEtage?>(etage);
    }

    public Task<bool> TransformGebaeudeEtageMarkerAsync(
        Guid etageId,
        int quarterTurnsClockwise,
        double cropLeftPercent,
        double cropTopPercent,
        double cropWidthPercent,
        double cropHeightPercent,
        string bediener = "Einsatzleitung")
    {
        GebaeudeAuditEntry? audit = null;

        lock (_gebaeudeSync)
        {
            EnsureGebaeudeCollectionsInitialized();
            var etage = _currentEinsatz.GebaeudeEtagen.FirstOrDefault(e => e.Id == etageId);
            if (etage is null)
                return Task.FromResult(false);

            var markerAufEtage = _currentEinsatz.GebaeudeMarker.Where(m => m.EtageId == etageId).ToList();
            if (markerAufEtage.Count == 0)
                return Task.FromResult(true);

            var turns = ((quarterTurnsClockwise % 4) + 4) % 4;
            var hasCrop = cropLeftPercent > 0.01 || cropTopPercent > 0.01
                || cropWidthPercent < 99.99 || cropHeightPercent < 99.99;

            if (turns == 0 && !hasCrop)
                return Task.FromResult(true);

            var now = GetServerNowLocal();
            foreach (var marker in markerAufEtage)
            {
                var (x, y) = (marker.XPercent, marker.YPercent);
                if (turns != 0)
                    (x, y) = GebaeudeStatistik.RotatePercentCoordinates(x, y, turns);
                if (hasCrop)
                    (x, y) = GebaeudeStatistik.CropPercentCoordinates(x, y, cropLeftPercent, cropTopPercent, cropWidthPercent, cropHeightPercent);

                marker.XPercent = x;
                marker.YPercent = y;
                marker.UpdatedAt = now;
                marker.UpdatedBy = bediener;
            }

            var objekt = _currentEinsatz.GebaeudeObjekte.FirstOrDefault(o => o.Id == etage.ObjektId);
            audit = AppendGebaeudeAuditUnsafe(
                bediener,
                etage.ObjektId,
                objekt?.Name ?? string.Empty,
                etage.Id,
                etage.Name,
                null,
                "Marker an Planbearbeitung angepasst",
                $"{markerAufEtage.Count} Marker vor Anpassung",
                $"Drehung: {turns * 90}°, Zuschnitt angewendet");
        }

        RaiseGebaeudeEvents(audit);
        return Task.FromResult(true);
    }

    public Task<bool> RemoveGebaeudeEtageAsync(Guid etageId, string bediener = "Einsatzleitung")
    {
        GebaeudeAuditEntry? audit;

        lock (_gebaeudeSync)
        {
            EnsureGebaeudeCollectionsInitialized();
            var etage = _currentEinsatz.GebaeudeEtagen.FirstOrDefault(e => e.Id == etageId);
            if (etage is null)
                return Task.FromResult(false);

            var objekt = _currentEinsatz.GebaeudeObjekte.FirstOrDefault(o => o.Id == etage.ObjektId);
            var markerCount = _currentEinsatz.GebaeudeMarker.RemoveAll(m => m.EtageId == etageId);
            _currentEinsatz.GebaeudeEtagen.Remove(etage);

            audit = AppendGebaeudeAuditUnsafe(
                bediener,
                etage.ObjektId,
                objekt?.Name ?? string.Empty,
                etage.Id,
                etage.Name,
                null,
                "Etage entfernt",
                $"{etage.Name} ({markerCount} Marker)",
                "Gelöscht");
        }

        RaiseGebaeudeEvents(audit);
        return Task.FromResult(true);
    }

    public async Task<GebaeudeMarker> PlaceGebaeudeMarkerAsync(GebaeudeMarker entwurf, string bediener = "Einsatzleitung")
    {
        ArgumentNullException.ThrowIfNull(entwurf);
        ValidateMarkerBusinessRules(entwurf.Typ, entwurf.Sperrgrund);

        GebaeudeMarker marker;
        GebaeudeAuditEntry audit;
        string objektName;
        string etageName;

        lock (_gebaeudeSync)
        {
            EnsureGebaeudeCollectionsInitialized();
            var etage = _currentEinsatz.GebaeudeEtagen.FirstOrDefault(e => e.Id == entwurf.EtageId)
                ?? throw new InvalidOperationException("Die ausgewählte Etage existiert nicht.");
            var objekt = _currentEinsatz.GebaeudeObjekte.FirstOrDefault(o => o.Id == etage.ObjektId);
            objektName = objekt?.Name ?? string.Empty;
            etageName = etage.Name;

            var now = GetServerNowLocal();
            var (teamId, teamName) = ResolveMarkerTeam(entwurf.AssignedTeamId, entwurf.AssignedTeamName);

            marker = entwurf.Clone();
            marker.Id = entwurf.Id == Guid.Empty ? Guid.NewGuid() : entwurf.Id;
            marker.ObjektId = etage.ObjektId;
            marker.EtageId = etage.Id;
            marker.DisplayId = NextMarkerDisplayIdUnsafe(entwurf.Typ);
            marker.XPercent = GebaeudeStatistik.ClampPercent(entwurf.XPercent);
            marker.YPercent = GebaeudeStatistik.ClampPercent(entwurf.YPercent);
            marker.AssignedTeamId = teamId;
            marker.AssignedTeamName = teamName;
            marker.RaumBezeichnung = TrimOrNull(entwurf.RaumBezeichnung);
            marker.Bemerkung = TrimOrNull(entwurf.Bemerkung);
            marker.Sperrgrund = TrimOrNull(entwurf.Sperrgrund);
            marker.PersonenAnzahl = entwurf.Typ is GebaeudeMarkerTyp.Lebendfund or GebaeudeMarkerTyp.Totfund
                ? Math.Max(1, entwurf.PersonenAnzahl)
                : 0;
            marker.PersonenBeschreibung = TrimOrNull(entwurf.PersonenBeschreibung);
            marker.VermissteIds = GetValidVermisstenIdsUnsafe(entwurf.VermissteIds, marker.Typ);
            marker.AnzeigeVerhalten = TrimOrNull(entwurf.AnzeigeVerhalten);
            if (entwurf.Typ == GebaeudeMarkerTyp.Totfund && !marker.SichtungsZeitpunkt.HasValue)
                marker.SichtungsZeitpunkt = now;
            marker.CreatedAt = now;
            marker.CreatedBy = NormalizeBediener(bediener);

            _currentEinsatz.GebaeudeMarker.Add(marker);

            audit = AppendGebaeudeAuditUnsafe(
                bediener,
                marker.ObjektId,
                objektName,
                marker.EtageId,
                etageName,
                marker.DisplayId,
                $"Stempel {marker.Typ.GetKurzSymbol()} ({marker.Typ.GetDisplayName()}) platziert",
                null,
                DescribeMarkerState(marker));
        }

        RaiseGebaeudeEvents(audit);

        if (marker.Typ.IstMonitorSchluesselereignis())
        {
            await AppendMonitorKeyNoteAsync(marker, objektName, etageName, bediener, istNeu: true);
        }

        return marker.Clone();
    }

    public async Task<GebaeudeMarker?> ConvertGebaeudeMarkerStatusAsync(
        Guid markerId,
        GebaeudeMarkerTyp zielTyp,
        string? sperrgrund = null,
        string? bemerkung = null,
        string? assignedTeamId = null,
        string? assignedTeamName = null,
        string bediener = "Einsatzleitung")
    {
        ValidateMarkerBusinessRules(zielTyp, sperrgrund);

        GebaeudeMarker? result;
        GebaeudeAuditEntry? audit = null;
        string objektName = string.Empty;
        string etageName = string.Empty;
        bool typGeaendert = false;

        lock (_gebaeudeSync)
        {
            EnsureGebaeudeCollectionsInitialized();
            var marker = _currentEinsatz.GebaeudeMarker.FirstOrDefault(m => m.Id == markerId);
            if (marker is null)
                return null;

            var etage = _currentEinsatz.GebaeudeEtagen.FirstOrDefault(e => e.Id == marker.EtageId);
            var objekt = _currentEinsatz.GebaeudeObjekte.FirstOrDefault(o => o.Id == marker.ObjektId);
            objektName = objekt?.Name ?? string.Empty;
            etageName = etage?.Name ?? string.Empty;

            var alterZustand = DescribeMarkerState(marker);
            var alteId = marker.DisplayId;
            var alterTyp = marker.Typ;
            typGeaendert = alterTyp != zielTyp;

            if (typGeaendert)
            {
                marker.Typ = zielTyp;
                marker.DisplayId = NextMarkerDisplayIdUnsafe(zielTyp);
            }

            if (zielTyp == GebaeudeMarkerTyp.Gesperrt)
                marker.Sperrgrund = TrimOrNull(sperrgrund);
            else if (sperrgrund is not null)
                marker.Sperrgrund = TrimOrNull(sperrgrund);

            if (!string.IsNullOrWhiteSpace(bemerkung))
            {
                marker.Bemerkung = string.IsNullOrWhiteSpace(marker.Bemerkung)
                    ? bemerkung.Trim()
                    : $"{marker.Bemerkung} | {bemerkung.Trim()}";
            }

            if (assignedTeamId is not null || assignedTeamName is not null)
            {
                var (resolvedId, resolvedName) = ResolveMarkerTeam(assignedTeamId, assignedTeamName);
                marker.AssignedTeamId = resolvedId;
                marker.AssignedTeamName = resolvedName;
            }

            marker.UpdatedAt = GetServerNowLocal();
            marker.UpdatedBy = NormalizeBediener(bediener);

            audit = AppendGebaeudeAuditUnsafe(
                bediener,
                marker.ObjektId,
                objektName,
                marker.EtageId,
                etageName,
                marker.DisplayId,
                $"Raumstatus von {alterTyp.GetKurzSymbol()} ({alteId}) auf {zielTyp.GetKurzSymbol()} ({marker.DisplayId}) geändert",
                alterZustand,
                DescribeMarkerState(marker));

            result = marker.Clone();
        }

        RaiseGebaeudeEvents(audit);

        if (typGeaendert && result.Typ.IstMonitorSchluesselereignis())
        {
            await AppendMonitorKeyNoteAsync(result, objektName, etageName, bediener, istNeu: false);
        }

        return result;
    }

    public Task<GebaeudeMarker?> MoveGebaeudeMarkerAsync(
        Guid markerId,
        double xPercent,
        double yPercent,
        string bediener = "Einsatzleitung")
    {
        GebaeudeMarker? result;
        GebaeudeAuditEntry? audit = null;

        lock (_gebaeudeSync)
        {
            EnsureGebaeudeCollectionsInitialized();
            var marker = _currentEinsatz.GebaeudeMarker.FirstOrDefault(m => m.Id == markerId);
            if (marker is null)
                return Task.FromResult<GebaeudeMarker?>(null);

            var nx = GebaeudeStatistik.ClampPercent(xPercent);
            var ny = GebaeudeStatistik.ClampPercent(yPercent);
            if (Math.Abs(marker.XPercent - nx) < 0.001 && Math.Abs(marker.YPercent - ny) < 0.001)
                return Task.FromResult<GebaeudeMarker?>(marker.Clone());

            var vorher = string.Format(CultureInfo.InvariantCulture, "Position ({0:F1}%, {1:F1}%)", marker.XPercent, marker.YPercent);
            marker.XPercent = nx;
            marker.YPercent = ny;
            marker.UpdatedAt = GetServerNowLocal();
            marker.UpdatedBy = NormalizeBediener(bediener);
            var nachher = string.Format(CultureInfo.InvariantCulture, "Position ({0:F1}%, {1:F1}%)", marker.XPercent, marker.YPercent);

            var etage = _currentEinsatz.GebaeudeEtagen.FirstOrDefault(e => e.Id == marker.EtageId);
            var objekt = _currentEinsatz.GebaeudeObjekte.FirstOrDefault(o => o.Id == marker.ObjektId);

            audit = AppendGebaeudeAuditUnsafe(
                bediener,
                marker.ObjektId,
                objekt?.Name ?? string.Empty,
                marker.EtageId,
                etage?.Name ?? string.Empty,
                marker.DisplayId,
                $"Marker {marker.DisplayId} ({marker.Typ.GetDisplayName()}) verschoben",
                vorher,
                nachher);

            result = marker.Clone();
        }

        RaiseGebaeudeEvents(audit);
        return Task.FromResult<GebaeudeMarker?>(result);
    }

    public async Task<GebaeudeMarker?> UpdateGebaeudeMarkerDetailsAsync(
        GebaeudeMarker aktualisiert,
        string bediener = "Einsatzleitung")
    {
        ArgumentNullException.ThrowIfNull(aktualisiert);
        ValidateMarkerBusinessRules(aktualisiert.Typ, aktualisiert.Sperrgrund);

        GebaeudeMarker? result;
        GebaeudeAuditEntry? audit = null;
        string objektName = string.Empty;
        string etageName = string.Empty;
        bool gefahrStatusGeaendert = false;
        bool typAufSchluesselGeaendert = false;

        lock (_gebaeudeSync)
        {
            EnsureGebaeudeCollectionsInitialized();
            var marker = _currentEinsatz.GebaeudeMarker.FirstOrDefault(m => m.Id == aktualisiert.Id);
            if (marker is null)
                return null;

            var etage = _currentEinsatz.GebaeudeEtagen.FirstOrDefault(e => e.Id == marker.EtageId);
            var objekt = _currentEinsatz.GebaeudeObjekte.FirstOrDefault(o => o.Id == marker.ObjektId);
            objektName = objekt?.Name ?? string.Empty;
            etageName = etage?.Name ?? string.Empty;

            var vorher = DescribeMarkerState(marker);
            var teamNameChanged = !string.Equals(
                aktualisiert.AssignedTeamName,
                marker.AssignedTeamName,
                StringComparison.OrdinalIgnoreCase);
            var (teamId, teamName) = ResolveMarkerTeam(
                teamNameChanged ? null : aktualisiert.AssignedTeamId,
                aktualisiert.AssignedTeamName);

            if (marker.Typ != aktualisiert.Typ)
            {
                marker.Typ = aktualisiert.Typ;
                marker.DisplayId = NextMarkerDisplayIdUnsafe(aktualisiert.Typ);
                typAufSchluesselGeaendert = marker.Typ.IstMonitorSchluesselereignis();
            }

            if (marker.Typ == GebaeudeMarkerTyp.AkuteGefahr && marker.IstGefahrGeloest != aktualisiert.IstGefahrGeloest)
            {
                gefahrStatusGeaendert = true;
            }

            marker.AssignedTeamId = teamId;
            marker.AssignedTeamName = teamName;
            marker.RaumBezeichnung = TrimOrNull(aktualisiert.RaumBezeichnung);
            marker.Bemerkung = TrimOrNull(aktualisiert.Bemerkung);
            marker.Sperrgrund = TrimOrNull(aktualisiert.Sperrgrund);
            marker.PersonenAnzahl = marker.Typ is GebaeudeMarkerTyp.Lebendfund or GebaeudeMarkerTyp.Totfund
                ? Math.Max(1, aktualisiert.PersonenAnzahl)
                : 0;
            marker.PersonenZustand = aktualisiert.PersonenZustand;
            marker.PersonenBeschreibung = TrimOrNull(aktualisiert.PersonenBeschreibung);
            marker.VermissteIds = GetValidVermisstenIdsUnsafe(aktualisiert.VermissteIds, marker.Typ);
            marker.SichtungsZeitpunkt = aktualisiert.SichtungsZeitpunkt;
            marker.AnzeigeVerhalten = TrimOrNull(aktualisiert.AnzeigeVerhalten);
            marker.IstGefahrGeloest = aktualisiert.IstGefahrGeloest;
            marker.UpdatedAt = GetServerNowLocal();
            marker.UpdatedBy = NormalizeBediener(bediener);

            var nachher = DescribeMarkerState(marker);
            if (!string.Equals(vorher, nachher, StringComparison.Ordinal))
            {
                audit = AppendGebaeudeAuditUnsafe(
                    bediener,
                    marker.ObjektId,
                    objektName,
                    marker.EtageId,
                    etageName,
                    marker.DisplayId,
                    $"Marker {marker.DisplayId} bearbeitet",
                    vorher,
                    nachher);
            }

            result = marker.Clone();
        }

        if (audit is not null)
            RaiseGebaeudeEvents(audit);

        if (typAufSchluesselGeaendert)
        {
            await AppendMonitorKeyNoteAsync(result, objektName, etageName, bediener, istNeu: false);
        }
        else if (gefahrStatusGeaendert)
        {
            var statusText = result.IstGefahrGeloest ? "Gefahrenstelle gesichert/behoben" : "Gefahrenstelle wieder aktiv";
            var standort = FormatGebaeudeStandort(objektName, etageName, result.RaumBezeichnung);
            await AddGlobalNoteWithSourceAsync(
                $"[Gebäude · {standort}] {result.DisplayId}: {statusText}",
                result.AssignedTeamId ?? string.Empty,
                result.AssignedTeamName ?? "Einsatzleitung",
                "Einsatzleitung",
                result.IstGefahrGeloest ? GlobalNotesEntryType.EinsatzUpdate : GlobalNotesEntryType.TeamWarning,
                NormalizeBediener(bediener));
        }

        return result;
    }

    public Task<GebaeudeMarkerFoto?> AddGebaeudeMarkerFotoAsync(
        Guid markerId,
        GebaeudeMarkerFoto foto,
        string bediener = "Einsatzleitung")
    {
        ArgumentNullException.ThrowIfNull(foto);
        GebaeudeMarkerFoto? stored;
        GebaeudeAuditEntry? audit;

        lock (_gebaeudeSync)
        {
            EnsureGebaeudeCollectionsInitialized();
            var marker = _currentEinsatz.GebaeudeMarker.FirstOrDefault(m => m.Id == markerId);
            if (marker is null)
                return Task.FromResult<GebaeudeMarkerFoto?>(null);

            stored = foto.Clone();
            if (stored.Id == Guid.Empty) stored.Id = Guid.NewGuid();
            stored.UploadedAt = GetServerNowLocal();
            stored.UploadedBy = NormalizeBediener(bediener);
            marker.Fotos ??= new List<GebaeudeMarkerFoto>();
            marker.Fotos.Add(stored);
            marker.UpdatedAt = stored.UploadedAt;
            marker.UpdatedBy = stored.UploadedBy;

            var etage = _currentEinsatz.GebaeudeEtagen.FirstOrDefault(e => e.Id == marker.EtageId);
            var objekt = _currentEinsatz.GebaeudeObjekte.FirstOrDefault(o => o.Id == marker.ObjektId);

            audit = AppendGebaeudeAuditUnsafe(
                bediener,
                marker.ObjektId,
                objekt?.Name ?? string.Empty,
                marker.EtageId,
                etage?.Name ?? string.Empty,
                marker.DisplayId,
                $"Foto zu Marker {marker.DisplayId} hinzugefügt",
                $"{marker.Fotos.Count - 1} Foto(s)",
                $"{marker.Fotos.Count} Foto(s): {stored.FileName}");
        }

        RaiseGebaeudeEvents(audit);
        return Task.FromResult<GebaeudeMarkerFoto?>(stored.Clone());
    }

    public Task<GebaeudeMarkerFoto?> RemoveGebaeudeMarkerFotoAsync(
        Guid markerId,
        Guid fotoId,
        string bediener = "Einsatzleitung")
    {
        GebaeudeMarkerFoto? removed;
        GebaeudeAuditEntry? audit;

        lock (_gebaeudeSync)
        {
            EnsureGebaeudeCollectionsInitialized();
            var marker = _currentEinsatz.GebaeudeMarker.FirstOrDefault(m => m.Id == markerId);
            removed = marker?.Fotos?.FirstOrDefault(f => f.Id == fotoId);
            if (marker is null || removed is null)
                return Task.FromResult<GebaeudeMarkerFoto?>(null);

            marker.Fotos!.Remove(removed);
            marker.UpdatedAt = GetServerNowLocal();
            marker.UpdatedBy = NormalizeBediener(bediener);

            var etage = _currentEinsatz.GebaeudeEtagen.FirstOrDefault(e => e.Id == marker.EtageId);
            var objekt = _currentEinsatz.GebaeudeObjekte.FirstOrDefault(o => o.Id == marker.ObjektId);

            audit = AppendGebaeudeAuditUnsafe(
                bediener,
                marker.ObjektId,
                objekt?.Name ?? string.Empty,
                marker.EtageId,
                etage?.Name ?? string.Empty,
                marker.DisplayId,
                $"Foto von Marker {marker.DisplayId} entfernt",
                removed.FileName,
                $"{marker.Fotos.Count} Foto(s) verbleibend");
        }

        RaiseGebaeudeEvents(audit);
        return Task.FromResult<GebaeudeMarkerFoto?>(removed);
    }

    public Task<bool> RemoveGebaeudeMarkerAsync(
        Guid markerId,
        string? stornoGrund = null,
        string bediener = "Einsatzleitung")
    {
        GebaeudeAuditEntry? audit;

        lock (_gebaeudeSync)
        {
            EnsureGebaeudeCollectionsInitialized();
            var marker = _currentEinsatz.GebaeudeMarker.FirstOrDefault(m => m.Id == markerId);
            if (marker is null)
                return Task.FromResult(false);

            var vorher = DescribeMarkerState(marker);
            var etage = _currentEinsatz.GebaeudeEtagen.FirstOrDefault(e => e.Id == marker.EtageId);
            var objekt = _currentEinsatz.GebaeudeObjekte.FirstOrDefault(o => o.Id == marker.ObjektId);

            _currentEinsatz.GebaeudeMarker.Remove(marker);

            var nachher = string.IsNullOrWhiteSpace(stornoGrund)
                ? "Storniert / Gelöscht"
                : $"Storniert / Gelöscht ({stornoGrund.Trim()})";

            audit = AppendGebaeudeAuditUnsafe(
                bediener,
                marker.ObjektId,
                objekt?.Name ?? string.Empty,
                marker.EtageId,
                etage?.Name ?? string.Empty,
                marker.DisplayId,
                $"Marker {marker.DisplayId} ({marker.Typ.GetDisplayName()}) gelöscht",
                vorher,
                nachher);
        }

        RaiseGebaeudeEvents(audit);
        return Task.FromResult(true);
    }

    public Task MergeGebaeudePacketAsync(
        Models.Merge.EinsatzExportPacket packet,
        IReadOnlyDictionary<string, string>? teamIdRemapping,
        Models.Merge.MergeHistoryEntry historyEntry)
    {
        ArgumentNullException.ThrowIfNull(packet);
        ArgumentNullException.ThrowIfNull(historyEntry);

        var changed = false;

        lock (_gebaeudeSync)
        {
            EnsureGebaeudeCollectionsInitialized();
            var prevObjCount = _currentEinsatz.GebaeudeObjekte.Count;
            var prevEtCount = _currentEinsatz.GebaeudeEtagen.Count;
            var prevMkCount = _currentEinsatz.GebaeudeMarker.Count;

            Dictionary<string, string> teamNames;
            lock (_teamOrderSync)
            {
                teamNames = _teams
                    .Where(t => !string.IsNullOrWhiteSpace(t.TeamId))
                    .GroupBy(t => t.TeamId, StringComparer.OrdinalIgnoreCase)
                    .ToDictionary(g => g.Key, g => g.First().TeamName, StringComparer.OrdinalIgnoreCase);
            }

            GebaeudePortableMedia.MergeIntoCollections(
                packet,
                _currentEinsatz.GebaeudeStorageId,
                _currentEinsatz.GebaeudeObjekte,
                _currentEinsatz.GebaeudeEtagen,
                _currentEinsatz.GebaeudeMarker,
                _currentEinsatz.GebaeudeMarkerZaehler,
                teamIdRemapping,
                teamNames,
                historyEntry);

            changed = _currentEinsatz.GebaeudeObjekte.Count != prevObjCount
                || _currentEinsatz.GebaeudeEtagen.Count != prevEtCount
                || _currentEinsatz.GebaeudeMarker.Count != prevMkCount;
        }

        if (changed)
            RaiseGebaeudeEvents(null);

        return Task.CompletedTask;
    }

    public Task RevertGebaeudeMergeAsync(Models.Merge.MergeHistoryEntry historyEntry)
    {
        ArgumentNullException.ThrowIfNull(historyEntry);

        bool hadGebaeudeEntries =
            (historyEntry.AddedGebaeudeObjektIds?.Count ?? 0) > 0 ||
            (historyEntry.AddedGebaeudeEtageIds?.Count ?? 0) > 0 ||
            (historyEntry.AddedGebaeudeMarkerIds?.Count ?? 0) > 0 ||
            (historyEntry.AddedAuditLogEntryIds?.Count ?? 0) > 0 ||
            (historyEntry.AddedGebaeudeAuditIds?.Count ?? 0) > 0 ||
            (historyEntry.AddedGebaeudeMediaPaths?.Count ?? 0) > 0;

        if (!hadGebaeudeEntries)
            return Task.CompletedTask;

        lock (_gebaeudeSync)
        {
            EnsureGebaeudeCollectionsInitialized();
            GebaeudePortableMedia.RevertFromCollections(
                historyEntry,
                _currentEinsatz.GebaeudeObjekte,
                _currentEinsatz.GebaeudeEtagen,
                _currentEinsatz.GebaeudeMarker);

            var importedAuditIds = new HashSet<string>(
                (historyEntry.AddedAuditLogEntryIds ?? new()).Concat(historyEntry.AddedGebaeudeAuditIds ?? new()),
                StringComparer.Ordinal);
            _currentEinsatz.AuditLogEntries.RemoveAll(entry => importedAuditIds.Contains(entry.Id));
        }

        RaiseGebaeudeEvents(null);
        return Task.CompletedTask;
    }

    private static void ValidateMarkerBusinessRules(GebaeudeMarkerTyp typ, string? sperrgrund)
    {
        if (typ == GebaeudeMarkerTyp.Gesperrt && string.IsNullOrWhiteSpace(sperrgrund))
        {
            throw new ArgumentException("Für gesperrte / nicht begehbare Bereiche muss ein kurzer Sperrgrund angegeben werden.", nameof(sperrgrund));
        }
    }

    private string NextMarkerDisplayIdUnsafe(GebaeudeMarkerTyp typ)
    {
        var prefix = typ.GetIdPraefix();
        var current = _currentEinsatz.GebaeudeMarkerZaehler.GetValueOrDefault(prefix, 0);

        // Falls aus älteren/importierten Beständen höhere Nummern existieren, nie kollidieren
        foreach (var existing in _currentEinsatz.GebaeudeMarker)
        {
            if (existing.DisplayId.StartsWith(prefix + "-", StringComparison.OrdinalIgnoreCase)
                && int.TryParse(existing.DisplayId[(prefix.Length + 1)..], out var parsed)
                && parsed > current)
            {
                current = parsed;
            }
        }

        var next = current + 1;
        _currentEinsatz.GebaeudeMarkerZaehler[prefix] = next;
        return $"{prefix}-{next}";
    }

    private (string? TeamId, string? TeamName) ResolveMarkerTeam(string? teamId, string? teamName)
    {
        var cleanedName = TrimOrNull(teamName);
        lock (_teamOrderSync)
        {
            if (!string.IsNullOrWhiteSpace(teamId))
            {
                var team = _teams.FirstOrDefault(t => string.Equals(t.TeamId, teamId.Trim(), StringComparison.OrdinalIgnoreCase));
                if (team is not null)
                    return (team.TeamId, team.TeamName);
            }

            if (!string.IsNullOrWhiteSpace(cleanedName))
            {
                var byName = _teams.FirstOrDefault(t => string.Equals(t.TeamName, cleanedName, StringComparison.OrdinalIgnoreCase));
                if (byName is not null)
                    return (byName.TeamId, byName.TeamName);
            }
        }

        return (TrimOrNull(teamId), cleanedName);
    }

    private static int InferDefaultSortIndex(string name, IReadOnlyCollection<GebaeudeEtage> existing)
    {
        foreach (var (vorlageName, sortIndex) in GebaeudeEtage.StandardVorlagen)
        {
            if (string.Equals(name, vorlageName, StringComparison.OrdinalIgnoreCase))
                return sortIndex;
        }

        var lower = name.ToLowerInvariant();
        if (lower.Contains("2. ug") || lower.Contains("2. unter")) return -2;
        if (lower.Contains("ug") || lower.Contains("keller") || lower.Contains("untergeschoss")) return -1;
        if (lower == "eg" || lower.Contains("erdgeschoss")) return 0;
        if (lower.Contains("dach")) return existing.Count == 0 ? 4 : Math.Max(4, existing.Max(e => e.SortIndex) + 1);

        return existing.Count == 0 ? 0 : existing.Max(e => e.SortIndex) + 1;
    }

    private GebaeudeAuditEntry AppendGebaeudeAuditUnsafe(
        string? bediener,
        Guid? objektId,
        string objektName,
        Guid? etageId,
        string etageName,
        string? markerDisplayId,
        string aktion,
        string? alterZustand,
        string? neuerZustand)
    {
        var entry = new GebaeudeAuditEntry
        {
            Id = Guid.NewGuid(),
            Timestamp = GetServerNowLocal(),
            Bediener = NormalizeBediener(bediener),
            ObjektId = objektId,
            ObjektName = objektName ?? string.Empty,
            EtageId = etageId,
            EtageName = etageName ?? string.Empty,
            MarkerDisplayId = markerDisplayId,
            Aktion = aktion,
            AlterZustand = alterZustand,
            NeuerZustand = neuerZustand
        };

        return entry;
    }

    private void RaiseGebaeudeEvents(GebaeudeAuditEntry? audit)
    {
        if (audit is not null)
            GebaeudeAuditAdded?.Invoke(audit);
        GebaeudeChanged?.Invoke();
        EinsatzChanged?.Invoke();
    }

    private async Task AppendMonitorKeyNoteAsync(
        GebaeudeMarker marker,
        string objektName,
        string etageName,
        string bediener,
        bool istNeu)
    {
        var standort = FormatGebaeudeStandort(objektName, etageName, marker.RaumBezeichnung);
        var details = marker.Typ switch
        {
            GebaeudeMarkerTyp.Lebendfund =>
                $"LEBENDFUND ({marker.PersonenAnzahl} Pers." +
                (marker.PersonenZustand.HasValue ? $", {marker.PersonenZustand.Value.GetDisplayName()})" : ")") +
                (string.IsNullOrWhiteSpace(marker.PersonenBeschreibung) ? string.Empty : $" · Personen-Info: {marker.PersonenBeschreibung}"),
            GebaeudeMarkerTyp.Totfund =>
                $"TOTFUND ({marker.PersonenAnzahl} Pers.)" +
                (string.IsNullOrWhiteSpace(marker.PersonenBeschreibung) ? string.Empty : $" · Personen-Info: {marker.PersonenBeschreibung}"),
            GebaeudeMarkerTyp.AkuteGefahr =>
                $"AKUTE GEFAHR" + (string.IsNullOrWhiteSpace(marker.Bemerkung) ? string.Empty : $": {marker.Bemerkung}"),
            GebaeudeMarkerTyp.Gesperrt =>
                $"Bereich gesperrt — Grund: {marker.Sperrgrund}",
            GebaeudeMarkerTyp.K9Anzeige =>
                $"K9-Anzeige" +
                (string.IsNullOrWhiteSpace(marker.AnzeigeVerhalten) ? string.Empty : $" ({marker.AnzeigeVerhalten})") +
                (string.IsNullOrWhiteSpace(marker.Bemerkung) ? string.Empty : $" — {marker.Bemerkung}"),
            _ => marker.Typ.GetDisplayName()
        };

        var noteType = marker.Typ is GebaeudeMarkerTyp.Lebendfund or GebaeudeMarkerTyp.Totfund or GebaeudeMarkerTyp.AkuteGefahr
            ? GlobalNotesEntryType.TeamWarning
            : GlobalNotesEntryType.EinsatzUpdate;

        var prefix = istNeu ? string.Empty : "Statusänderung · ";
        var text = $"[Gebäude · {standort}] {marker.DisplayId}: {prefix}{details}";

        await AddGlobalNoteWithSourceAsync(
            text,
            marker.AssignedTeamId ?? string.Empty,
            marker.AssignedTeamName ?? "Einsatzleitung",
            string.IsNullOrWhiteSpace(marker.AssignedTeamName) ? "Einsatzleitung" : "HundeTeam",
            noteType,
            NormalizeBediener(bediener));
    }

    private static string FormatGebaeudeStandort(string objektName, string etageName, string? raum)
    {
        var parts = new List<string>(3);
        if (!string.IsNullOrWhiteSpace(objektName)) parts.Add(objektName);
        if (!string.IsNullOrWhiteSpace(etageName)) parts.Add(etageName);
        if (!string.IsNullOrWhiteSpace(raum)) parts.Add(raum!);
        return parts.Count > 0 ? string.Join(" / ", parts) : "Gebäude";
    }

    private static string DescribeMarkerState(GebaeudeMarker m)
    {
        var parts = new List<string>
        {
            $"{m.DisplayId} ({m.Typ.GetDisplayName()})"
        };

        if (!string.IsNullOrWhiteSpace(m.RaumBezeichnung))
            parts.Add($"Raum: {m.RaumBezeichnung}");
        if (!string.IsNullOrWhiteSpace(m.AssignedTeamName))
            parts.Add($"Team: {m.AssignedTeamName}");
        if (!string.IsNullOrWhiteSpace(m.Sperrgrund))
            parts.Add($"Sperrgrund: {m.Sperrgrund}");
        if (m.Typ is GebaeudeMarkerTyp.Lebendfund or GebaeudeMarkerTyp.Totfund)
        {
            parts.Add($"Personen: {Math.Max(1, m.PersonenAnzahl)}");
            if (m.PersonenZustand.HasValue)
                parts.Add($"Zustand: {m.PersonenZustand.Value.GetDisplayName()}");
            if (m.VermissteIds is { Count: > 0 })
                parts.Add($"Vermissten-Datensätze: {m.VermissteIds.Count}");
            if (!string.IsNullOrWhiteSpace(m.PersonenBeschreibung))
                parts.Add($"Personen-Info: {m.PersonenBeschreibung}");
        }
        if (m.Typ == GebaeudeMarkerTyp.K9Anzeige && !string.IsNullOrWhiteSpace(m.AnzeigeVerhalten))
            parts.Add($"Verhalten: {m.AnzeigeVerhalten}");
        if (m.Typ == GebaeudeMarkerTyp.AkuteGefahr)
            parts.Add(m.IstGefahrGeloest ? "Status: behoben" : "Status: aktiv");
        if (!string.IsNullOrWhiteSpace(m.Bemerkung))
            parts.Add($"Notiz: {m.Bemerkung}");

        parts.Add(string.Format(CultureInfo.InvariantCulture, "Pos ({0:F1}%, {1:F1}%)", m.XPercent, m.YPercent));
        return string.Join(" · ", parts);
    }

    private List<Guid> GetValidVermisstenIdsUnsafe(IEnumerable<Guid>? vermissteIds, GebaeudeMarkerTyp typ)
    {
        if (typ is not (GebaeudeMarkerTyp.Lebendfund or GebaeudeMarkerTyp.Totfund)
            || vermissteIds is null
            || _currentEinsatz.Vermisste is null)
            return new List<Guid>();

        var existingIds = _currentEinsatz.Vermisste.Select(person => person.Id).ToHashSet();
        return vermissteIds.Where(existingIds.Contains).Distinct().ToList();
    }

    private string NormalizeBediener(string? bediener)
    {
        if (!string.IsNullOrWhiteSpace(bediener))
            return bediener.Trim();
        if (!string.IsNullOrWhiteSpace(_currentEinsatz.Einsatzleiter))
            return _currentEinsatz.Einsatzleiter.Trim();
        return "Einsatzleitung";
    }

    private static string? TrimOrNull(string? value) =>
        string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}
