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
    private string BuildKarteUrl()
    {
        var teamParam = string.IsNullOrWhiteSpace(_karteTeamFilter) ? "" : $"&teamId={Uri.EscapeDataString(_karteTeamFilter)}";
        var showAreas = _karteShowSearchAreas ? "" : "&showSearchAreas=false";
        var showPoints = _karteShowPoints ? "" : "&showPoints=false";
        var showGps = _karteShowGps ? "&showGps=true" : "";
        var showPhone = _karteShowPhone ? "&showPhone=true" : "";
        var gridType = _karteGridType != "none" ? $"&gridType={_karteGridType}" : "";
        var zoomMode = $"&zoomMode={_karteZoomMode}";
        var viewportParams = "";
        if (_karteZoomMode == "viewport" && _liveMapCenterLat.HasValue && _liveMapCenterLng.HasValue && _liveMapZoom.HasValue)
        {
            viewportParams = $"&centerLat={_liveMapCenterLat.Value.ToString(System.Globalization.CultureInfo.InvariantCulture)}&centerLng={_liveMapCenterLng.Value.ToString(System.Globalization.CultureInfo.InvariantCulture)}&zoom={_liveMapZoom.Value}";
        }
        return $"/downloads/einsatz-karte.pdf?mapType={_karteTileType}{teamParam}{showAreas}{showPoints}{showGps}{showPhone}{gridType}{zoomMode}{viewportParams}";
    }

    private async Task OpenPrintDialogAsync()
    {
        try
        {
            var viewport = await JSRuntime.InvokeAsync<MapViewport>("LeafletMap.getMapViewport", "einsatzMap");
            _liveMapCenterLat = viewport.Lat;
            _liveMapCenterLng = viewport.Lng;
            _liveMapZoom = viewport.Zoom;
        }
        catch (Exception ex)
        {
            Logger.LogWarning(ex, "Fehler beim Abrufen des Viewports");
        }
        _showKarteDialog = true;
    }

    private void SyncPrintDialogFromMap()
    {
        _karteTileType = _mapBaseLayerType;
        _karteGridType = _gridLayerType;
        _karteShowSearchAreas = _searchAreasVisible;
        _karteShowPoints = _pointMarkersVisible;
        _karteShowGps = _trackingVisible;
        _karteShowPhone = _phoneLayerVisible;
        _karteZoomMode = "viewport";
    }

    private void HandleTeamFilterChanged(ChangeEventArgs e)
    {
        _karteTeamFilter = e.Value?.ToString() ?? string.Empty;
        if (string.IsNullOrWhiteSpace(_karteTeamFilter) && _karteZoomMode == "team")
        {
            _karteZoomMode = "all";
        }
    }

    // --- Koordinaten-Marker Methoden ---

    private async Task ToggleMarkerPanel()
    {
        await SetSidebarTabAsync("points");
    }

    private async Task SetSidebarTabAsync(string tab)
    {
        _mobileMapOptionsOpen = false;

        // Aktiven Tab erneut klicken → Sidebar ein-/ausklappen
        if (tab == _activeSidebarTab && !_sidebarMinimized)
        {
            _sidebarMinimized = true;
            await Task.Delay(300);
            await JSRuntime.InvokeVoidAsync("LeafletMap.invalidateSize", "einsatzMap");
            return;
        }

        _activeSidebarTab = tab;
        if (_sidebarMinimized)
        {
            _sidebarMinimized = false;
            await Task.Delay(300);
            await JSRuntime.InvokeVoidAsync("LeafletMap.invalidateSize", "einsatzMap");
        }
        await ApplySidebarTabSelectionAsync(tab);
    }

    private void ToggleMobileMapOptions()
    {
        if (!_mobileMapOptionsOpen)
        {
            _mapContentMenuExpanded = false;
            _mapTileMenuExpanded = false;
            _mapGridMenuExpanded = false;
        }

        _mobileMapOptionsOpen = !_mobileMapOptionsOpen;
        _sidebarMinimized = true;
    }

    private void ToggleDesktopMapOptions()
    {
        _desktopMapOptionsVisible = !_desktopMapOptionsVisible;
    }

    private async Task ApplySidebarTabSelectionAsync(string tab)
    {
        if (tab == "gps" && !_trackingVisible)
        {
            await ToggleTrackingLayer();
        }
        if (tab != "points" && _clickToPlaceActive)
        {
            await DeactivateClickToPlaceMode();
        }
    }

    // --- Callbacks für KartePunkteTab ---

    private void OnCoordInputModeChanged(string mode)
    {
        _coordInputMode = mode;
    }

    private void OnPunkteMarkersChanged()
    {
        _mapMarkers = EinsatzService.CurrentEinsatz.MapMarkers.ToList();
        StateHasChanged();
    }

    // --- Callbacks für KarteGpsTab ---

    private async Task HandleToggleTrackVisibility((string Id, bool Visible) args)
    {
        await ToggleCompletedTrackAsync(args.Id, args.Visible);
    }

    private async Task HandleGpxImportedAsync(KarteGpsTab.GpxImportRequest request)
    {
        if (request.CompletedSearchId != null)
        {
            // Track in bestehende Suche importieren
            await EinsatzService.AddTrackToCompletedSearchAsync(request.CompletedSearchId, request.Snapshot);
        }
        else
        {
            // Neue Suche anlegen und Track hinzufügen
            var newSearch = await EinsatzService.CreateCompletedSearchAsync(
                request.Snapshot.TeamId,
                request.SearchStart!.Value,
                request.SearchEnd!.Value,
                request.SearchAreaId);
            await EinsatzService.AddTrackToCompletedSearchAsync(newSearch.Id, request.Snapshot);
        }
        // Das TrackSnapshotAdded-Event löst OnTrackSnapshotSaved aus, welches die Karte aktualisiert.
        // Sidebar-Tab GPS aktivieren damit der neue Track sichtbar wird.
        await SetSidebarTabAsync("gps");
    }

    private async Task ActivateClickToPlaceMode()
    {
        _coordInputMode = "click";
        _clickToPlaceActive = true;

        try
        {
            await JSRuntime.InvokeVoidAsync("LeafletMap.enableCoordinateClickMode", "einsatzMap");
            StateHasChanged();
        }
        catch (Exception ex)
        {
            Console.WriteLine($"Fehler beim Aktivieren des Klick-Modus: {ex.Message}");
            _clickToPlaceActive = false;
        }
    }

    private async Task DeactivateClickToPlaceMode()
    {
        _clickToPlaceActive = false;
        try
        {
            await JSRuntime.InvokeVoidAsync("LeafletMap.disableCoordinateClickMode", "einsatzMap");
        }
        catch { /* ignore */ }
    }

    [JSInvokable]
    public async Task OnCoordinateMarkerDragCompleted(string markerId, double lat, double lng)
    {
        await InvokeAsync(() =>
        {
            _punkteTab?.OpenEditDialogFromDrag(markerId, lat, lng);
            StateHasChanged();
        });
    }

    [JSInvokable]
    public async Task OnCoordinateMarkerClicked(double lat, double lng)
    {
        _clickToPlaceActive = false;
        if (_punkteTab != null)
        {
            var label = _punkteTab.InputLabel;
            _punkteTab.ClearInputLabel();
            await InvokeAsync(async () =>
            {
                await _punkteTab.PlaceMarkerAtPositionAsync(lat, lng, label);
                _mapMarkers = EinsatzService.CurrentEinsatz.MapMarkers.ToList();
                StateHasChanged();
            });
        }
        else
        {
            await InvokeAsync(StateHasChanged);
        }
    }

    // --- Embed-Control-Handler (für /el-Karte-Tab) ---

    private async Task SetEmbedTileType(string type)
    {
        _mapBaseLayerType = type;
        try { await JSRuntime.InvokeVoidAsync("LeafletMap.changeBaseLayer", "einsatzMap", type); }
        catch (Exception ex) { Logger.LogWarning(ex, "changeBaseLayer fehlgeschlagen"); }
    }

    private Task OnTopbarSearchTextChanged(string value)
    {
        _addressSearch = value;
        return Task.CompletedTask;
    }

    private void ConfigureMissionTopbarContent()
    {
        MissionTopbar.SetContent(this, builder =>
        {
            builder.OpenComponent<KarteTopbarSearch>(0);
            builder.AddAttribute(1, nameof(KarteTopbarSearch.SearchText), _addressSearch);
            builder.AddAttribute(2, nameof(KarteTopbarSearch.SearchTextChanged), EventCallback.Factory.Create<string>(this, OnTopbarSearchTextChanged));
            builder.AddAttribute(3, nameof(KarteTopbarSearch.OnSearch), EventCallback.Factory.Create(this, SearchAddress));
            builder.CloseComponent();
        });
    }

    private async Task ChangeMapBaseLayerAsync(string type)
    {
        await SetEmbedTileType(type);
    }

    private async Task ChangeGridLayerAsync(string type)
    {
        _gridLayerType = type;
        try
        {
            await JSRuntime.InvokeVoidAsync("LeafletMap.changeGridLayer", "einsatzMap", type);
        }
        catch (Exception ex)
        {
            Logger.LogWarning(ex, "changeGridLayer fehlgeschlagen");
        }
    }

    private async Task ToggleSearchAreasVisibility()
    {
        _searchAreasVisible = !_searchAreasVisible;
        try
        {
            await JSRuntime.InvokeVoidAsync("LeafletMap.toggleSearchAreas", "einsatzMap", _searchAreasVisible);
        }
        catch (Exception ex)
        {
            Logger.LogWarning(ex, "toggleSearchAreas fehlgeschlagen");
        }
    }

    private async Task TogglePointMarkersVisibility()
    {
        _pointMarkersVisible = !_pointMarkersVisible;
        try
        {
            await JSRuntime.InvokeVoidAsync("LeafletMap.toggleCoordinateMarkers", "einsatzMap", _pointMarkersVisible);
        }
        catch (Exception ex)
        {
            Logger.LogWarning(ex, "toggleCoordinateMarkers fehlgeschlagen");
        }
    }

    private void ToggleTileMenu()
    {
        _mapTileMenuExpanded = !_mapTileMenuExpanded;
        if (_mapTileMenuExpanded)
        {
            _mapGridMenuExpanded = false;
            _mapContentMenuExpanded = false;
        }
    }

    private void ToggleGridMenu()
    {
        _mapGridMenuExpanded = !_mapGridMenuExpanded;
        if (_mapGridMenuExpanded)
        {
            _mapTileMenuExpanded = false;
            _mapContentMenuExpanded = false;
        }
    }

    private void ToggleMapContentMenu()
    {
        _mapContentMenuExpanded = !_mapContentMenuExpanded;
        if (_mapContentMenuExpanded)
        {
            _mapTileMenuExpanded = false;
            _mapGridMenuExpanded = false;
        }
    }

    private async Task RecenterMap()
    {
        try { await JSRuntime.InvokeVoidAsync("LeafletMap.fitAllElements", "einsatzMap", 40); }
        catch (Exception ex) { Logger.LogWarning(ex, "fitAllElements fehlgeschlagen"); }
    }



    private string SelectedMapLayerLabel => _mapBaseLayerType switch
    {
        "satellite" => "Satellit (Esri)",
        "luftbild" => "Luftbild (Länder)",
        "topo" => "Topografisch",
        _ => "Straßenkarte"
    };

    private string SelectedGridLayerLabel => _gridLayerType switch
    {
        "utm" => "UTM",
        "latlon" => "Lat/Lon",
        _ => "Ohne"
    };

    private string MapContentSummary => $"{(_searchAreasVisible ? 1 : 0) + (_pointMarkersVisible ? 1 : 0) + (_trackingVisible ? 1 : 0) + (_phoneLayerVisible ? 1 : 0)}/4 aktiv";

    private async Task SetElwPosition()
    {
        try
        {
            // Hole aktuelle Karten-Mitte
            var center = await JSRuntime.InvokeAsync<MapCenter>("LeafletMap.getMapCenter", "einsatzMap");

            // Verwende aktuelle Karten-Mitte
            var result = await JSRuntime.InvokeAsync<bool>("confirm",
                $"ELW-Position auf aktuelle Karten-Mitte setzen?\n(Lat: {center.Lat:F5}, Lng: {center.Lng:F5})");

            if (result)
            {
                // Setze ELW-Marker (draggable)
                var success = await JSRuntime.InvokeAsync<bool>("LeafletMap.setMarker",
                    "einsatzMap", "elw", center.Lat, center.Lng, "ELW (Einsatzleitwagen)", "#FF0000");

                if (success)
                {
                    // Speichere Position im Einsatz (löst EinsatzChanged aus)
                    await EinsatzService.SetElwPositionAsync(center.Lat, center.Lng);
                    _hasElwPosition = true;
                    SetSearchMessage($"? ELW-Position wurde gesetzt und gespeichert (Lat: {center.Lat:F5}, Lng: {center.Lng:F5})");
                    StateHasChanged();
                }
                else
                {
                    SetSearchMessage("? Fehler beim Setzen der ELW-Position");
                }
            }
        }
        catch (Exception ex)
        {
            _searchMessage = $"Fehler: {ex.Message}";
            Logger.LogWarning(ex, "ELW-Marker Fehler");
        }
    }

    // Helper-Klasse für Map-Center
    private class MapCenter
    {
        public double Lat { get; set; }
        public double Lng { get; set; }
    }

    // Helper-Klasse für Map-Viewport
    private class MapViewport
    {
        public double Lat { get; set; }
        public double Lng { get; set; }
        public int Zoom { get; set; }
    }

}
