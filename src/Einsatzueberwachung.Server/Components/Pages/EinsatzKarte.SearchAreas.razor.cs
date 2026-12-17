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
    private async Task SearchAddress()
    {
        if (string.IsNullOrWhiteSpace(_addressSearch)) return;

        try
        {
            SetSearchMessage("Suche...");
            StateHasChanged();

            var result = await JSRuntime.InvokeAsync<GeocodeResult>("LeafletMap.geocodeAddress", _addressSearch);

            if (result.Success)
            {
                _mapCenterLat = result.Lat;
                _mapCenterLng = result.Lng;
                SetSearchMessage($"Gefunden: {result.DisplayName}");

                await JSRuntime.InvokeVoidAsync("LeafletMap.centerMap",
                    "einsatzMap", result.Lat, result.Lng, 15);

                await JSRuntime.InvokeVoidAsync("LeafletMap.setMarker",
                    "einsatzMap", "einsatzort", result.Lat, result.Lng, "Einsatzort", "#FF0000");

                // Adresse im Einsatz speichern
                EinsatzService.CurrentEinsatz.MapAddress = _addressSearch;
            }
            else
            {
                SetSearchMessage("Adresse nicht gefunden");
            }

            StateHasChanged();
        }
        catch (Exception ex)
        {
            _searchMessage = $"Fehler: {ex.Message}";
            Logger.LogWarning(ex, "Fehler beim Geocoding");
        }
    }

    // ── Suchgebiet aus Koordinatenliste / als Liste ausgeben (#96) ─────────
    private bool _koordDialogOffen;
    private SearchArea? _koordDialogGebiet;
    private bool _zoomNachSpeichern;

    private void KoordinatenImportOeffnen()
    {
        _koordDialogGebiet = null;
        _koordDialogOffen = true;
    }

    private void KoordinatenAnzeigen(SearchArea area)
    {
        _koordDialogGebiet = area;
        _koordDialogOffen = true;
    }

    /// <summary>Wie nach dem Zeichnen: GeoJSON uebernehmen und den normalen Dialog fuer Name, Team und Farbe oeffnen</summary>
    private void KoordinatenUebernehmen(string geoJson)
    {
        _koordDialogOffen = false;
        _lastDrawnGeoJson = geoJson;
        _drawingSaved = false;
        _zoomNachSpeichern = true;
        ShowAddAreaDialog();
    }

    private void ShowAddAreaDialog()
    {
        _editingArea = null;
        _currentArea = new SearchArea
        {
            Name = $"Suchgebiet {_searchAreas.Count + 1}",
            Color = GetRandomColor(),
            GeoJsonData = _lastDrawnGeoJson // Verwende das zuletzt gezeichnete Shape
        };

        // Extrahiere Koordinaten aus GeoJSON wenn vorhanden
        if (!string.IsNullOrWhiteSpace(_lastDrawnGeoJson))
        {
            ExtractCoordinatesFromGeoJson(_currentArea);
        }

        _selectedTeamId = "";
        _areaDialogError = string.Empty;
        _showDialog = true;
    }

    private string _areaDialogError = string.Empty;

    private void EditSearchArea(SearchArea area)
    {
        _editingArea = area;
        _currentArea = new SearchArea
        {
            Id = area.Id,
            Name = area.Name,
            Color = area.Color,
            Notes = area.Notes,
            IsCompleted = area.IsCompleted,
            AssignedTeamId = area.AssignedTeamId,
            AssignedTeamName = area.AssignedTeamName,
            GeoJsonData = area.GeoJsonData,
            Coordinates = new List<(double, double)>(area.Coordinates)
        };
        _selectedTeamId = area.AssignedTeamId;
        _areaDialogError = string.Empty;
        _showDialog = true;
    }

    private async Task StartPolygonEditMode()
    {
        if (_editingArea == null) return;

        _editingAreaForPolygon = _editingArea;
        _showDialog = false;
        _polygonEditMode = true;
        StateHasChanged();

        await JSRuntime.InvokeVoidAsync("LeafletMap.startPolygonEdit", "einsatzMap", _editingArea.Id);
    }

    private async Task SavePolygonEdit()
    {
        await JSRuntime.InvokeVoidAsync("LeafletMap.savePolygonEdit", "einsatzMap");
        _polygonEditMode = false;
        _showDialog = false;
        _editingArea = null;
        _editingAreaForPolygon = null;
        StateHasChanged();
    }

    private async Task CancelPolygonEdit()
    {
        await JSRuntime.InvokeVoidAsync("LeafletMap.cancelPolygonEdit", "einsatzMap");
        _polygonEditMode = false;

        // Dialog erneut öffnen, damit der Nutzer weiterarbeiten kann
        if (_editingAreaForPolygon != null)
        {
            EditSearchArea(_editingAreaForPolygon);
        }

        _editingAreaForPolygon = null;
        StateHasChanged();
    }

    private async Task SaveArea()
    {
        var selectedTeamId = _selectedTeamId?.Trim() ?? string.Empty;
        _areaDialogError = string.Empty;

        if (!string.IsNullOrWhiteSpace(selectedTeamId))
        {
            var selectedTeam = _teams.FirstOrDefault(t => t.TeamId == selectedTeamId);
            if (selectedTeam is null)
            {
                _areaDialogError = "Das ausgewählte Team existiert nicht mehr.";
                return;
            }

            if (!IsTeamSearchSelectable(selectedTeam))
            {
                var issues = EinsatzService.GetTeamStartResourceIssues(selectedTeamId);
                _areaDialogError = issues.Count > 0
                    ? new Einsatzueberwachung.Domain.Services.TeamResourceAvailabilityException(issues, selectedTeam).Message
                    : "Das ausgewählte Team ist für diesen Suchsektor nicht verfügbar.";
                return;
            }
        }

        // Hält beide Geometriedarstellungen konsistent (GeoJsonData <-> Coordinates).
        if (!string.IsNullOrWhiteSpace(_currentArea.GeoJsonData))
        {
            ExtractCoordinatesFromGeoJson(_currentArea);
        }

        // Bestehende Zuweisung bis AssignTeamToSearchAreaAsync beibehalten, damit das alte Team sauber abgelöst wird.
        _currentArea.AssignedTeamId = _editingArea?.AssignedTeamId ?? string.Empty;
        _currentArea.AssignedTeamName = _editingArea?.AssignedTeamName ?? string.Empty;

        if (_editingArea != null)
        {
            // Aktualisieren
            await EinsatzService.UpdateSearchAreaAsync(_currentArea);

            // Auf Karte aktualisieren
            await JSRuntime.InvokeVoidAsync("LeafletMap.removeSearchArea", "einsatzMap", _currentArea.Id);
            if (!string.IsNullOrWhiteSpace(_currentArea.GeoJsonData))
            {
                await JSRuntime.InvokeVoidAsync("LeafletMap.addSearchArea",
                    "einsatzMap", _currentArea.Id, _currentArea.GeoJsonData, _currentArea.Color, _currentArea.Name);
            }
        }
        else
        {
            // Neu erstellen
            await EinsatzService.AddSearchAreaAsync(_currentArea);

            if (!string.IsNullOrWhiteSpace(_currentArea.GeoJsonData))
            {
                await JSRuntime.InvokeVoidAsync("LeafletMap.addSearchArea",
                    "einsatzMap", _currentArea.Id, _currentArea.GeoJsonData, _currentArea.Color, _currentArea.Name);
            }
        }

        // Persistiert die Team<->Suchgebiet-Relation beidseitig (SearchArea + Team).
        try
        {
            await EinsatzService.AssignTeamToSearchAreaAsync(_currentArea.Id, selectedTeamId);
        }
        catch (InvalidOperationException ex)
        {
            _editingArea = _currentArea;
            _areaDialogError = ex.Message;
            _searchAreas = EinsatzService.CurrentEinsatz.SearchAreas.ToList();
            return;
        }

        _searchAreas = EinsatzService.CurrentEinsatz.SearchAreas.ToList();

        // Alte, ungespeicherte Zeichnung löschen
        await JSRuntime.InvokeVoidAsync("LeafletMap.clearAllDrawings", "einsatzMap");

        _lastDrawnGeoJson = "";
        _drawingSaved = true; // Flag setzen, damit CloseDialog nicht erneut löscht
        var zoomen = _zoomNachSpeichern;
        var gespeichert = _currentArea;
        await CloseDialog();

        // Aus Koordinaten angelegt: Gebiet liegt evtl. ausserhalb des Kartenausschnitts
        if (zoomen) await ZoomToArea(gespeichert);
    }

    private void DeleteSearchArea(SearchArea area)
    {
        _deleteCandidate = area;
    }

    private async Task ConfirmDeleteSearchAreaAsync()
    {
        if (_deleteCandidate == null) return;
        var area = _deleteCandidate;
        _deleteCandidate = null;
        await EinsatzService.DeleteSearchAreaAsync(area.Id);
        await JSRuntime.InvokeVoidAsync("LeafletMap.removeSearchArea", "einsatzMap", area.Id);
        _searchAreas = EinsatzService.CurrentEinsatz.SearchAreas.ToList();
    }

    private async Task DownloadGpx(SearchArea area)
    {
        if (area.Coordinates == null || area.Coordinates.Count < 2)
        {
            SetSearchMessage("Suchgebiet hat nicht genügend Koordinaten für einen GPX-Track.");
            StateHasChanged();
            return;
        }

        try
        {
            await JSRuntime.InvokeVoidAsync("downloadFile",
                GpxBuilder.SearchAreaFileName(area),
                GpxBuilder.BuildSearchAreaGpx(area),
                "application/gpx+xml");
        }
        catch (Exception ex)
        {
            _searchMessage = $"Fehler beim GPX-Export: {ex.Message}";
            Logger.LogWarning(ex, "GPX-Export Fehler");
            StateHasChanged();
        }
    }

    private async Task ZoomToArea(SearchArea area)
    {
        if (!string.IsNullOrWhiteSpace(area.Id))
        {
            var zoomed = await JSRuntime.InvokeAsync<bool>("LeafletMap.zoomToSearchArea", "einsatzMap", area.Id);
            if (zoomed)
            {
                return;
            }
        }

        if (area.Coordinates.Any())
        {
            var avgLat = area.Coordinates.Average(c => c.Latitude);
            var avgLng = area.Coordinates.Average(c => c.Longitude);
            await JSRuntime.InvokeVoidAsync("LeafletMap.centerMap",
                "einsatzMap", avgLat, avgLng, 15);
        }
    }

    private async Task ToggleSidebar()
    {
        _mobileMapOptionsOpen = false;
        _sidebarMinimized = !_sidebarMinimized;
        // CSS-Transition dauert 250ms – danach Kartengröße aktualisieren
        await Task.Delay(300);
        await JSRuntime.InvokeVoidAsync("LeafletMap.invalidateSize", "einsatzMap");
    }

    private async Task ExpandAndZoom(SearchArea area)
    {
        _sidebarMinimized = false;
        await Task.Delay(300);
        await JSRuntime.InvokeVoidAsync("LeafletMap.invalidateSize", "einsatzMap");
        await ZoomToArea(area);
    }

    private async Task CloseDialog()
    {
        _showDialog = false;
        _zoomNachSpeichern = false;
        _editingArea = null;

        // Wenn Dialog geschlossen wird UND die Zeichnung wurde NICHT gespeichert:
        // Ungespeicherte Zeichnung entfernen (damit nicht mehrere Zeichnungen auf der Karte bleiben)
        if (!_drawingSaved && !string.IsNullOrWhiteSpace(_lastDrawnGeoJson))
        {
            await JSRuntime.InvokeVoidAsync("LeafletMap.clearAllDrawings", "einsatzMap");
            _lastDrawnGeoJson = "";
            SetSearchMessage("Zeichnung verworfen. Sie können ein neues Suchgebiet zeichnen.");
            StateHasChanged();
        }

        // Flag zurücksetzen für nächste Zeichnung
        _drawingSaved = false;
    }

    private void GoBack()
    {
        Navigation.NavigateTo("/einsatz-monitor");
    }

    private void NavigateToTeamInMonitor(string teamId)
    {
        Navigation.NavigateTo($"/einsatz-monitor?scrollToTeam={teamId}");
    }

    // Draw-Modi aktivieren
    private async Task ActivateDrawPolygon()
    {
        try
        {
            await JSRuntime.InvokeVoidAsync("LeafletMap.activateDrawMode", "einsatzMap", "polygon");
            SetSearchMessage("Zeichenmodus aktiviert: Klicken Sie auf die Karte, um Punkte zu setzen. Doppelklick zum Beenden.");
            _drawingActive = true;
            StateHasChanged();
        }
        catch (Exception ex)
        {
            _searchMessage = $"Fehler: {ex.Message}";
            Logger.LogWarning(ex, "Unbekannter Kartenfehler");
        }
    }

    private async Task CancelDrawPolygon()
    {
        _drawingActive = false;
        try { await JSRuntime.InvokeVoidAsync("LeafletMap.cancelDrawMode", "einsatzMap"); }
        catch { }
        StateHasChanged();
    }

    [JSInvokable]
    public Task OnDrawCanceled()
    {
        _drawingActive = false;
        return InvokeAsync(StateHasChanged);
    }

    private static readonly string[] ColorPalette = [
        "#FF6B6B", "#4ECDC4", "#45B7D1", "#FFA07A", "#98D8C8",
        "#F7DC6F", "#BB8FCE", "#85C1E2", "#FF8800", "#44FF88"
    ];

    private static string GetRandomColor() => ColorPalette[Random.Shared.Next(ColorPalette.Length)];

    private void ExtractCoordinatesFromGeoJson(SearchArea area)
    {
        try
        {
            // Einfache Extraktion der Koordinaten aus GeoJSON
            // Format: {"type":"Feature","geometry":{"type":"Polygon","coordinates":[[[lng,lat],[lng,lat],...]]}}
            var geoJson = System.Text.Json.JsonDocument.Parse(area.GeoJsonData);

            if (geoJson.RootElement.TryGetProperty("geometry", out var geometry))
            {
                if (geometry.TryGetProperty("coordinates", out var coordinates))
                {
                    area.Coordinates = new List<(double, double)>();

                    // Bei Polygonen: erste Array-Ebene sind die Ringe, zweite Ebene die Koordinaten
                    var firstRing = coordinates[0];
                    foreach (var coord in firstRing.EnumerateArray())
                    {
                        var lng = coord[0].GetDouble();
                        var lat = coord[1].GetDouble();
                        area.Coordinates.Add((lat, lng));
                    }
                }
            }
        }
        catch (Exception ex)
        {
            Logger.LogWarning(ex, "Fehler beim Extrahieren der Koordinaten");
        }
    }

    // Prüft ob das Halsband innerhalb seines zugewiesenen Suchgebiets ist
    private bool IsCollarInsideAssignedArea(string collarId, double lat, double lng)
    {
        var collar = _collars.FirstOrDefault(c => c.Id == collarId);
        if (collar is not { IsAssigned: true, AssignedTeamId: not null })
            return true; // kein Team = kann nicht OOB sein

        var team = _teams.FirstOrDefault(t => t.TeamId == collar.AssignedTeamId);
        if (team == null || string.IsNullOrWhiteSpace(team.SearchAreaId))
            return true; // kein Suchgebiet zugewiesen

        var area = _searchAreas.FirstOrDefault(a => a.Id == team.SearchAreaId);
        if (area?.Coordinates == null || area.Coordinates.Count < 3)
            return true; // kein gültiges Polygon

        return IsPointInPolygon(lat, lng, area.Coordinates);
    }

    // Ray-Casting Algorithmus (identisch mit CollarTrackingService)
    private static bool IsPointInPolygon(double lat, double lng, List<(double Latitude, double Longitude)> polygon)
    {
        bool inside = false;
        for (int i = 0, j = polygon.Count - 1; i < polygon.Count; j = i++)
        {
            var pi = polygon[i];
            var pj = polygon[j];
            if ((pi.Longitude > lng) != (pj.Longitude > lng) &&
                lat < (pj.Latitude - pi.Latitude) * (lng - pi.Longitude) / (pj.Longitude - pi.Longitude) + pi.Latitude)
            {
                inside = !inside;
            }
        }
        return inside;
    }

    // Callbacks von JavaScript (jetzt als Instanz-Methoden)
    [JSInvokable]
    public async Task OnShapeCreated(string geoJson)
    {
        _drawingActive = false;
        Logger.LogDebug("Shape created: {GeoJson}", geoJson);
        _lastDrawnGeoJson = geoJson;
        _drawingSaved = false; // Neue Zeichnung wurde noch nicht gespeichert

        // Dialog automatisch öffnen mit Erfolgsbestätigung
        await InvokeAsync(() =>
        {
            SetSearchMessage("✓ Suchgebiet erfolgreich gezeichnet! Bitte geben Sie die Details ein.");
            ShowAddAreaDialog();
            StateHasChanged();
        });
    }

    [JSInvokable]
    public async Task OnElwMarkerMoved(double lat, double lng)
    {
        Logger.LogDebug("ELW moved to: {Lat}, {Lng}", lat, lng);

        // Speichere neue Position (löst EinsatzChanged aus → Persistierung)
        await EinsatzService.SetElwPositionAsync(lat, lng);
        await InvokeAsync(() =>
        {
            SetSearchMessage($"? ELW verschoben zu (Lat: {lat:F5}, Lng: {lng:F5})");
            StateHasChanged();
        });
    }

    [JSInvokable]
    public async Task OnShapeEdited(string areaId, string geoJson)
    {
        if (string.IsNullOrWhiteSpace(areaId))
        {
            return;
        }

        var area = EinsatzService.CurrentEinsatz.SearchAreas.FirstOrDefault(a => a.Id == areaId);
        if (area is null)
        {
            return;
        }

        area.GeoJsonData = geoJson;
        ExtractCoordinatesFromGeoJson(area);
        await EinsatzService.UpdateSearchAreaAsync(area);
        _searchAreas = EinsatzService.CurrentEinsatz.SearchAreas.ToList();

        // Polygon auf der Karte mit neuem GeoJSON und Originalfarbe/-name neu rendern
        await JSRuntime.InvokeVoidAsync("LeafletMap.removeSearchArea", "einsatzMap", areaId);
        await JSRuntime.InvokeVoidAsync("LeafletMap.addSearchArea",
            "einsatzMap", areaId, geoJson, area.Color, area.Name);

        await InvokeAsync(StateHasChanged);
    }

    [JSInvokable]
    public async Task OnShapeDeleted(string areaId, string geoJson)
    {
        if (string.IsNullOrWhiteSpace(areaId))
        {
            return;
        }

        await EinsatzService.DeleteSearchAreaAsync(areaId);
        _searchAreas = EinsatzService.CurrentEinsatz.SearchAreas.ToList();

        await InvokeAsync(StateHasChanged);
    }



    private void OnResourcesChanged() => _ = InvokeAsync(StateHasChanged);

    private bool IsTeamSearchSelectable(Team team)
    {
        var alreadyAssignedHere = _editingArea?.AssignedTeamId == team.TeamId;

        var personIds = new[] { team.HundefuehrerId }
            .Concat(team.HelferIds ?? new List<string>())
            .Where(id => !string.IsNullOrWhiteSpace(id))
            .Distinct(StringComparer.Ordinal)
            .ToList();
        if (personIds.Count == 0 && string.IsNullOrWhiteSpace(team.DogId))
            return false;

        var resourceStatuses = EinsatzService.GetEinsatzResources()
            .ToDictionary(resource => $"{resource.EntityType}:{resource.EntityId}", resource => resource.Status, StringComparer.Ordinal);
        bool IsSelectable(ResourceEntityType type, string id) =>
            EinsatzService.CanAssignResourceToSearch(type, id)
            || (alreadyAssignedHere
                && resourceStatuses.TryGetValue($"{type}:{id}", out var status)
                && status == ResourceStatus.InSuche);

        return personIds.All(id => IsSelectable(ResourceEntityType.Person, id))
            && (string.IsNullOrWhiteSpace(team.DogId)
                || IsSelectable(ResourceEntityType.Dog, team.DogId));
    }

    // Helper-Klasse für Geocoding-Result
    private class GeocodeResult
    {
        public bool Success { get; set; }
        public double Lat { get; set; }
        public double Lng { get; set; }
        public string DisplayName { get; set; } = "";
        public string Message { get; set; } = "";
    }

}
