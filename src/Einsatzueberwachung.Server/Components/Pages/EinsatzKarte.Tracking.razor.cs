using Einsatzueberwachung.Domain.Interfaces;
using Einsatzueberwachung.Domain.Models;
using Einsatzueberwachung.Domain.Models.Enums;
using Einsatzueberwachung.Domain.Services;
using Einsatzueberwachung.Server.Components.Pages.KarteComponents;
using Einsatzueberwachung.Server.Services;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.JSInterop;

namespace Einsatzueberwachung.Server.Components.Pages;

public partial class EinsatzKarte
{
    // --- Collar-Tracking Methoden ---

    private async Task ToggleTrackingLayer()
    {
        _trackingVisible = !_trackingVisible;
        _collars = CollarTrackingService.Collars.ToList();
        await JSRuntime.InvokeVoidAsync("CollarTracking.toggleVisibility", "einsatzMap", _trackingVisible);

        // Bestehende Pfade laden fuer alle Halsbaender
        if (_trackingVisible)
        {
            foreach (var collar in _collars)
            {
                var history = CollarTrackingService.GetLocationHistory(collar.Id);
                if (history.Count > 0)
                {
                    var color = GetCollarColor(collar.Id);
                    var dogLabel = GetDogLabelForCollar(collar.Id);
                    await JSRuntime.InvokeVoidAsync("CollarTracking.loadHistory",
                        "einsatzMap", collar.Id, history, color, dogLabel);
                }
            }

            // Abgeschlossene Tracks einblenden/synchronisieren
            var snapshots = GetAllTrackSnapshotsForMap();
            if (snapshots != null)
            {
                foreach (var snap in snapshots)
                {
                    if (!_completedTrackVisibility.ContainsKey(snap.Id))
                        _completedTrackVisibility[snap.Id] = true;

                    if (_completedTrackVisibility[snap.Id])
                    {
                        await JSRuntime.InvokeVoidAsync("CollarTracking.addCompletedTrack",
                            "einsatzMap", snap.Id, snap.Points, snap.Color,
                            snap.TeamName, snap.DisplayLabel, snap.TrackType.ToString());
                    }
                }
            }
        }
    }

    private List<TeamTrackSnapshot> GetAllTrackSnapshotsForMap()
    {
        var result = new List<TeamTrackSnapshot>();
        var seenIds = new HashSet<string>(StringComparer.Ordinal);

        foreach (var search in EinsatzService.CurrentEinsatz.CompletedSearches ?? Enumerable.Empty<CompletedSearch>())
        {
            foreach (var track in search.Tracks)
            {
                if (string.IsNullOrWhiteSpace(track.Id))
                {
                    result.Add(track);
                    continue;
                }

                if (seenIds.Add(track.Id))
                    result.Add(track);
            }
        }

        foreach (var track in EinsatzService.CurrentEinsatz.TrackSnapshots ?? Enumerable.Empty<TeamTrackSnapshot>())
        {
            if (string.IsNullOrWhiteSpace(track.Id))
            {
                result.Add(track);
                continue;
            }

            if (seenIds.Add(track.Id))
                result.Add(track);
        }

        return result;
    }

    // Legacy alias (called from ToggleTracking keyboard shortcut etc.)
    private async Task ToggleTracking() => await SetSidebarTabAsync("gps");

    private async Task TogglePhoneLayer()
    {
        _phoneLayerVisible = !_phoneLayerVisible;
        await JSRuntime.InvokeVoidAsync("PhoneTracking.toggleVisibility", "einsatzMap", _phoneLayerVisible);

        if (_phoneLayerVisible)
        {
            foreach (var (teamId, loc) in EinsatzService.PhoneLocations)
            {
                var team = _teams.FirstOrDefault(t => t.TeamId == teamId);
                if (team == null) continue;
                await JSRuntime.InvokeVoidAsync("PhoneTracking.updateMarker",
                    "einsatzMap", teamId, team.TeamName, loc.Latitude, loc.Longitude, loc.Timestamp);
            }

            await LoadRunningTeamPhoneTracksAsync("einsatzMap");
        }
    }

    private async Task LoadRunningTeamPhoneTracksAsync(string mapId)
    {
        foreach (var runningTeam in _teams.Where(t => t.IsRunning))
        {
            var phoneHistory = EinsatzService.GetPhoneTrackHistory(runningTeam.TeamId);
            if (phoneHistory.Count >= 2)
            {
                var teamColor = GetTeamPhoneTrackColor(runningTeam);
                var pts = phoneHistory.Select(p => new { lat = p.Latitude, lng = p.Longitude }).ToArray();
                await JSRuntime.InvokeVoidAsync("PhoneTracking.loadTrack", mapId, runningTeam.TeamId, pts, teamColor);
            }
        }
    }

    private void OnTeamPhoneLocationChanged(string teamId, string teamName, TeamPhoneLocation location)
    {
        // Immer aktualisieren: Daten werden auch während Layer inaktiv ist gepuffert
        _ = InvokeAsync(async () =>
        {
            try
            {
                // Falls die PhoneLayer noch nicht initialisiert ist, initialisieren
                if (!_mapInitialized) return;
                await JSRuntime.InvokeVoidAsync("PhoneTracking.updateMarker",
                    "einsatzMap", teamId, teamName, location.Latitude, location.Longitude, location.Timestamp);
                StateHasChanged(); // Handy-Tab-Anzeige (letzte Position, Alter) aktualisieren
            }
            catch (ObjectDisposedException) { }
        });
    }

    // ── Einsatzleitung auf der Karte (Tracking-App, #110) ─────────────────
    [Inject] private ElPositionService ElPositionen { get; set; } = default!;

    private Task ZeigeElAsync(ElPosition el) =>
        JSRuntime.InvokeVoidAsync("PhoneTracking.setElPosition", "einsatzMap", el.Geraet, el.Latitude, el.Longitude, el.Zeit, el.BatteryPercent).AsTask();

    private void OnElPositionGeaendert(ElPosition el) => _ = InvokeAsync(async () =>
    {
        try { if (_mapInitialized) await ZeigeElAsync(el); }
        catch (ObjectDisposedException) { }
        catch (JSDisconnectedException) { }
    });

    private void OnElPositionenGeleert() => _ = InvokeAsync(async () =>
    {
        try { if (_mapInitialized) await JSRuntime.InvokeVoidAsync("PhoneTracking.clearElPositions", "einsatzMap"); }
        catch (ObjectDisposedException) { }
        catch (JSDisconnectedException) { }
    });

    // Suche beendet: Handy nicht mehr als live zeigen (Traccar sendet evtl. weiter)
    // Kartenpunkte live: von einem Team per App gesetzt (Variante C) oder an einem anderen Leitungsplatz geaendert
    private void OnMapMarkerChanged(MapMarker marker, string aenderung)
    {
        _ = InvokeAsync(async () =>
        {
            try
            {
                _mapMarkers = EinsatzService.CurrentEinsatz.MapMarkers.ToList();
                if (_mapInitialized)
                {
                    if (aenderung == KartenpunktAenderung.Geloescht)
                        await JSRuntime.InvokeVoidAsync("LeafletMap.removeCoordinateMarker", "einsatzMap", marker.Id);
                    else
                    {
                        await JSRuntime.InvokeVoidAsync("LeafletMap.setCoordinateMarker",
                            "einsatzMap", marker.Id, marker.Latitude, marker.Longitude,
                            marker.Label, marker.Description, marker.Color);
                        if (!_pointMarkersVisible)
                            await JSRuntime.InvokeVoidAsync("LeafletMap.toggleCoordinateMarkers", "einsatzMap", false);
                    }
                }
                StateHasChanged();
            }
            catch (ObjectDisposedException) { }
            catch (JSDisconnectedException) { }
        });
    }

    private void OnTeamPhoneLocationRemoved(string teamId)
    {
        _ = InvokeAsync(async () =>
        {
            try
            {
                if (!_mapInitialized) return;
                await JSRuntime.InvokeVoidAsync("PhoneTracking.removeMarker", "einsatzMap", teamId);
                StateHasChanged();
            }
            catch (ObjectDisposedException) { }
            catch (JSDisconnectedException) { }
        });
    }

    private void OnTeamPhoneTrackPointAdded(string teamId, string teamName, TeamPhoneLocation location)
    {
        // Immer aktualisieren: Live-Track sollte auch angezeigt werden wenn bereits sichtbar
        _ = InvokeAsync(async () =>
        {
            try
            {
                // Falls die PhoneLayer noch nicht initialisiert ist, initialisieren
                if (!_mapInitialized) return;
                await JSRuntime.InvokeVoidAsync("PhoneTracking.appendTrackPoint", "einsatzMap", teamId, location.Latitude, location.Longitude);
            }
            catch (ObjectDisposedException) { }
        });
    }

    private string GetTeamPhoneTrackColor(Team team)
    {
        var area = _searchAreas.FirstOrDefault(a => a.AssignedTeamId == team.TeamId);
        return area?.Color ?? "#1976D2";
    }

    private string GetCollarColor(string collarId)
    {
        // Halsband → Team → Suchgebiet → Suchgebiet-Farbe
        var collar = _collars.FirstOrDefault(c => c.Id == collarId);
        if (collar is { IsAssigned: true, AssignedTeamId: not null })
        {
            var area = _searchAreas.FirstOrDefault(a => a.AssignedTeamId == collar.AssignedTeamId);
            if (area != null)
                return area.Color;
        }

        // Ersten 10: feste Farbe nach Listenposition (deterministisch, keine Kollisionen)
        var idx = _collars.FindIndex(c => c.Id == collarId);
        if (idx >= 0 && idx < ColorPalette.Length)
            return ColorPalette[idx];

        return ColorPalette[Math.Abs(collarId.GetHashCode()) % ColorPalette.Length];
    }

    private async Task ZoomToCollarAsync(Collar collar)
    {
        // Passt die Kartenansicht so an, dass der gesamte aufgezeichnete Live-Track sichtbar ist
        await JSRuntime.InvokeVoidAsync("CollarTracking.zoomToCollar", "einsatzMap", collar.Id);
    }

    private async Task UnassignCollarAsync(string collarId)
    {
        await CollarTrackingService.UnassignCollarAsync(collarId);
        _collars = CollarTrackingService.Collars.ToList();

        // Nach Freigabe kann das Halsband nicht mehr OOB sein → Warnung sofort entfernen
        if (_oobWarnings.Remove(collarId) && _mapInitialized)
        {
            try
            {
                await JSRuntime.InvokeVoidAsync("CollarTracking.clearOobWarning", "einsatzMap", collarId);
            }
            catch (ObjectDisposedException) { }
        }

        // Marker/Popup-Farbe & Label sofort aktualisieren (ohne auf den nächsten GPS-Punkt zu warten)
        if (_mapInitialized && _collarLastLocations.TryGetValue(collarId, out var lastLoc))
        {
            try
            {
                var color = GetCollarColor(collarId);
                var dogLabel = GetDogLabelForCollar(collarId);
                await JSRuntime.InvokeVoidAsync(
                    "CollarTracking.updatePosition",
                    "einsatzMap",
                    collarId,
                    lastLoc.Latitude,
                    lastLoc.Longitude,
                    lastLoc.Timestamp,
                    color,
                    dogLabel);
            }
            catch (ObjectDisposedException) { }
        }

        await InvokeAsync(StateHasChanged);
    }

    // ── Einzelne Handys aus-/einblenden und entfernen (Handy-Tab) ────────
    private readonly HashSet<string> _ausgeblendeteHandys = new();

    private async Task HandyUmschaltenAsync(string teamId)
    {
        var einblenden = _ausgeblendeteHandys.Remove(teamId);
        if (!einblenden) _ausgeblendeteHandys.Add(teamId);
        await JSRuntime.InvokeVoidAsync("PhoneTracking.setTeamVisible", "einsatzMap", teamId, einblenden);
    }

    private async Task HandyDatenEntfernenAsync(string teamId)
    {
        if (!EinsatzService.EntferneHandyDaten(teamId))
        {
            SetSearchMessage("Während der Suche lassen sich die Handy-Daten nicht entfernen.");
            return;
        }
        _ausgeblendeteHandys.Remove(teamId);
        await JSRuntime.InvokeVoidAsync("PhoneTracking.removeMarker", "einsatzMap", teamId);
        await JSRuntime.InvokeVoidAsync("PhoneTracking.clearTrack", "einsatzMap", teamId);
    }

    private async Task ZoomToPhoneTeamAsync(string teamId)
    {
        // Layer einblenden falls noch nicht aktiv
        if (!_phoneLayerVisible)
        {
            _phoneLayerVisible = true;
            await JSRuntime.InvokeVoidAsync("PhoneTracking.toggleVisibility", "einsatzMap", true);
            var teamLookup = _teams.ToDictionary(t => t.TeamId);
            foreach (var (tid, loc) in EinsatzService.PhoneLocations)
            {
                if (!teamLookup.TryGetValue(tid, out var team)) continue;
                await JSRuntime.InvokeVoidAsync("PhoneTracking.updateMarker",
                    "einsatzMap", tid, team.TeamName, loc.Latitude, loc.Longitude, loc.Timestamp);
            }
            await LoadRunningTeamPhoneTracksAsync("einsatzMap");
        }
        await JSRuntime.InvokeVoidAsync("PhoneTracking.zoomToTeam", "einsatzMap", teamId);
    }

    private async Task ZoomToCompletedTrackAsync(string snapshotId)
    {
        try
        {
            await JSRuntime.InvokeVoidAsync("CollarTracking.zoomToCompletedTrack", "einsatzMap", snapshotId);
        }
        catch (Exception) { }
    }

    private async Task ApplyCollarFocusFromQueryAsync()
    {
        if (!_mapInitialized || _collarFocusApplyRunning || string.IsNullOrWhiteSpace(_pendingFocusCollarId))
        {
            return;
        }

        var focusCollarId = _pendingFocusCollarId;

        _collarFocusApplyRunning = true;
        await SetSidebarTabAsync("gps");

        try
        {
            for (var attempt = 0; attempt < 5; attempt++)
            {
                await Task.Delay(120 + (attempt * 80));

                var focused = await JSRuntime.InvokeAsync<bool>("CollarTracking.zoomToCollar", "einsatzMap", focusCollarId);
                if (focused)
                {
                    _lastAppliedFocusCollarId = focusCollarId;
                    _pendingFocusCollarId = null;
                    return;
                }
            }
        }
        finally
        {
            _collarFocusApplyRunning = false;
        }
    }

    private async Task ApplyAreaFocusFromQueryAsync()
    {
        if (!_mapInitialized || _areaFocusApplyRunning || string.IsNullOrWhiteSpace(_pendingFocusAreaId))
            return;

        var focusAreaId = _pendingFocusAreaId;

        _areaFocusApplyRunning = true;
        try
        {
            var area = _searchAreas.FirstOrDefault(a => a.Id == focusAreaId);
            if (area != null)
            {
                await SetSidebarTabAsync("areas");
                await ZoomToArea(area);
                _lastAppliedFocusAreaId = focusAreaId;
                _pendingFocusAreaId = null;
            }
        }
        finally
        {
            _areaFocusApplyRunning = false;
        }
    }

    /// <summary>Gibt "Hundename (Teamname)" für einen Collar zurück, oder collarId als Fallback.</summary>
    private string GetDogLabelForCollar(string collarId)
    {
        var collar = _collars.FirstOrDefault(c => c.Id == collarId);
        if (collar is { IsAssigned: true, AssignedTeamId: not null })
        {
            var team = _teams.FirstOrDefault(t => t.TeamId == collar.AssignedTeamId);
            if (team != null)
            {
                var dog = string.IsNullOrWhiteSpace(team.DogName) ? null : team.DogName;
                return dog != null ? $"{dog} ({team.TeamName})" : team.TeamName;
            }
        }
        return collarId;
    }

    // Domain-Event Handler für GPS-Positionen
    private void OnCollarLocationReceived(string collarId, CollarLocation location)
    {
        _ = InvokeAsync(async () =>
        {
            try
            {
                _collars = CollarTrackingService.Collars.ToList();
                var color = GetCollarColor(collarId);
                var dogLabel = GetDogLabelForCollar(collarId);
                await JSRuntime.InvokeVoidAsync("CollarTracking.updatePosition",
                    "einsatzMap", collarId, location.Latitude, location.Longitude, location.Timestamp, color, dogLabel);
                _collarLastLocations[collarId] = location;

                // Direkte Geometrie-Prüfung: ist der Hund (wieder) im Suchgebiet?
                if (_oobWarnings.ContainsKey(collarId) &&
                    IsCollarInsideAssignedArea(collarId, location.Latitude, location.Longitude))
                {
                    _oobWarnings.Remove(collarId);
                    await JSRuntime.InvokeVoidAsync("CollarTracking.clearOobWarning",
                        "einsatzMap", collarId);
                }

                StateHasChanged();
            }
            catch (ObjectDisposedException) { }
        });
    }

    private void OnOutOfBoundsDetected(string teamId, string collarId, CollarLocation location)
    {
        _ = InvokeAsync(async () =>
        {
            try
            {
                var team = _teams.FirstOrDefault(t => t.TeamId == teamId);
                _oobWarnings[collarId] = $"⚠ {team?.TeamName ?? teamId}: Hund hat Suchgebiet verlassen!";

                if (_trackingVisible)
                {
                    await JSRuntime.InvokeVoidAsync("CollarTracking.showOutOfBoundsWarning",
                        "einsatzMap", collarId, teamId, location.Latitude, location.Longitude);
                }

                StateHasChanged();
            }
            catch (ObjectDisposedException) { }
        });
    }

    private void OnCollarHistoryCleared(string collarId)
    {
        _ = InvokeAsync(async () =>
        {
            try
            {
                await JSRuntime.InvokeVoidAsync("CollarTracking.clearTrack", "einsatzMap", collarId);
            }
            catch (ObjectDisposedException) { }
        });
    }

    private void OnTrackSnapshotSaved(TeamTrackSnapshot snapshot)
    {
        _ = InvokeAsync(async () =>
        {
            try
            {
                _completedTrackVisibility[snapshot.Id] = true;
                if (_trackingVisible)
                {
                    await JSRuntime.InvokeVoidAsync("CollarTracking.addCompletedTrack",
                        "einsatzMap", snapshot.Id, snapshot.Points, snapshot.Color,
                        snapshot.TeamName, snapshot.DisplayLabel, snapshot.TrackType.ToString());
                }
                StateHasChanged();
            }
            catch (ObjectDisposedException) { }
        });
    }

    private async Task ToggleCompletedTrackAsync(string snapshotId, bool visible)
    {
        _completedTrackVisibility[snapshotId] = visible;
        await JSRuntime.InvokeVoidAsync("CollarTracking.toggleCompletedTrack", "einsatzMap", snapshotId, visible);
    }

    [Microsoft.JSInterop.JSInvokable]
    public async Task OnCompletedTrackClicked(string snapshotId)
    {
        // GPS-Tab öffnen (aktiviert Tracking-Layer falls noch aus) und Snapshot ausklappen
        await SetSidebarTabAsync("gps");
        _expandedSnapshotId = snapshotId;
        // Karte auf den Track zoomen
        try
        {
            await JSRuntime.InvokeVoidAsync("CollarTracking.zoomToCompletedTrack", "einsatzMap", snapshotId);
        }
        catch (Exception) { }
        await InvokeAsync(StateHasChanged);
    }

    // ── Abdeckung live (Prozent je Suchgebiet + abgesuchte Flaechen) ──
    [Inject] private LiveAbdeckungService LiveAbdeckung { get; set; } = default!;
    private System.Threading.Timer? _abdeckungTimer;

    private async Task SendeAbdeckungAsync()
    {
        if (!_mapInitialized) return;
        try
        {
            var abdeckung = await Task.Run(() => LiveAbdeckung.Aktuell());
            await JSRuntime.InvokeVoidAsync("LeafletMap.setCoverage", "einsatzMap", abdeckung);
        }
        catch (JSDisconnectedException) { }
        catch (ObjectDisposedException) { }
        catch (Exception ex)
        {
            Logger.LogDebug(ex, "Abdeckung konnte nicht aktualisiert werden");
        }
    }


}
