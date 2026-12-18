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
    protected override async Task OnInitializedAsync()
    {
        EinsatzService.ResourcesChanged += OnResourcesChanged;
        LiveTrackingTransferService.Changed += OnTransferServiceChanged;
        RefreshTransferState();
        _searchAreas = EinsatzService.CurrentEinsatz.SearchAreas.ToList();
        foreach (var area in _searchAreas)
        {
            if ((area.Coordinates == null || area.Coordinates.Count == 0) && !string.IsNullOrWhiteSpace(area.GeoJsonData))
            {
                ExtractCoordinatesFromGeoJson(area);
            }
        }
        _teams = EinsatzService.Teams;
        _collars = CollarTrackingService.Collars.ToList();
        _mapMarkers = EinsatzService.CurrentEinsatz.MapMarkers.ToList();

        // DotNetObjectReference für Callbacks erstellen
        _dotNetReference = DotNetObjectReference.Create(this);

        // Standardposition aus Einstellungen laden
        var settings = await SettingsService.GetAppSettingsAsync();
        _mapCenterLat = settings.MapDefaultLat;
        _mapCenterLng = settings.MapDefaultLng;
        _mapZoom = settings.MapDefaultZoom;
        _esriSchluessel = settings.EsriApiKey;
        _collarMarkerIcon = settings.CollarMarkerIconOrDefault;
        _humanMarkerIcon = settings.HumanMarkerIconOrDefault;
        _collarTrackColorMode = settings.CollarTrackColorModeOrDefault;
        _collarMarkerColorMode = settings.CollarMarkerColorModeOrDefault;

        // Wenn Einsatzort-Adresse vorhanden, versuche zu geocoden
        if (!string.IsNullOrWhiteSpace(EinsatzService.CurrentEinsatz.MapAddress))
        {
            _addressSearch = EinsatzService.CurrentEinsatz.MapAddress;
        }

        // ELW-Position hat Vorrang vor Standardposition
        _hasElwPosition = EinsatzService.CurrentEinsatz.ElwPosition.HasValue;
        if (_hasElwPosition && EinsatzService.CurrentEinsatz.ElwPosition.HasValue)
        {
            var elw = EinsatzService.CurrentEinsatz.ElwPosition.Value;
            _mapCenterLat = elw.Latitude;
            _mapCenterLng = elw.Longitude;
        }

        ConfigureMissionTopbarContent();
    }

    protected override void OnParametersSet()
    {
        if (!string.IsNullOrWhiteSpace(_focusCollarId)
            && !string.Equals(_focusCollarId, _lastAppliedFocusCollarId, StringComparison.Ordinal))
        {
            _pendingFocusCollarId = _focusCollarId;
        }

        if (!string.IsNullOrWhiteSpace(_focusAreaId)
            && !string.Equals(_focusAreaId, _lastAppliedFocusAreaId, StringComparison.Ordinal))
        {
            _pendingFocusAreaId = _focusAreaId;
        }
    }

    protected override async Task OnAfterRenderAsync(bool firstRender)
    {
        if (firstRender)
        {
            try
            {
                // Karte initialisieren und Callback-Referenz setzen (Esri-Schluessel vorher, sonst keine Esri-Ebene)
                await JSRuntime.InvokeVoidAsync("EsriKacheln.setze", _esriSchluessel);
                await JSRuntime.InvokeVoidAsync("LeafletMap.initialize",
                    "einsatzMap", _mapCenterLat, _mapCenterLng, _mapZoom, _dotNetReference);

                // Bestehende Suchgebiete zur Karte HinzuFügen
                foreach (var area in _searchAreas.Where(a => !string.IsNullOrWhiteSpace(a.GeoJsonData)))
                {
                    await JSRuntime.InvokeVoidAsync("LeafletMap.addSearchArea",
                        "einsatzMap", area.Id, area.GeoJsonData, area.Color, area.Name);
                }

                // ELW-Position wiederherstellen falls vorhanden
                if (_hasElwPosition && EinsatzService.CurrentEinsatz.ElwPosition.HasValue)
                {
                    var elw = EinsatzService.CurrentEinsatz.ElwPosition.Value;
                    await JSRuntime.InvokeVoidAsync("LeafletMap.setMarker",
                        "einsatzMap", "elw", elw.Latitude, elw.Longitude, "ELW (Einsatzleitwagen)", "#FF0000");
                }

                // Einsatzort-Marker setzen falls vorhanden
                if (!string.IsNullOrWhiteSpace(_addressSearch))
                {
                    await SearchAddress();
                }

                // Collar-Tracking initialisieren
                await JSRuntime.InvokeVoidAsync("CollarTracking.initialize", "einsatzMap", _dotNetReference);
                await JSRuntime.InvokeVoidAsync("CollarTracking.setOptions", new
                {
                    collarIcon = _collarMarkerIcon,
                    trackColorMode = _collarTrackColorMode,
                    markerColorMode = _collarMarkerColorMode
                });

                // Handy-GPS Layer initialisieren
                await JSRuntime.InvokeVoidAsync("PhoneTracking.initialize", "einsatzMap");
                await JSRuntime.InvokeVoidAsync("PhoneTracking.setOptions", new { humanIcon = _humanMarkerIcon });

                // Bestehende Telefon-Tracks laufender Teams laden
                await LoadRunningTeamPhoneTracksAsync("einsatzMap");

                // Domain-Events für Live-Tracking abonnieren
                CollarTrackingService.CollarLocationReceived += OnCollarLocationReceived;
                CollarTrackingService.OutOfBoundsDetected += OnOutOfBoundsDetected;
                CollarTrackingService.CollarHistoryCleared += OnCollarHistoryCleared;
                CollarTrackingService.TrackSnapshotSaved += OnTrackSnapshotSaved;
                EinsatzService.TeamPhoneLocationChanged += OnTeamPhoneLocationChanged;
                EinsatzService.TeamPhoneLocationRemoved += OnTeamPhoneLocationRemoved;

                // Einsatzleitung aus der Tracking-App (#110)
                foreach (var el in ElPositionen.Aktuell) await ZeigeElAsync(el);
                ElPositionen.Geaendert += OnElPositionGeaendert;
                ElPositionen.Geleert += OnElPositionenGeleert;
                EinsatzService.TeamPhoneTrackPointAdded += OnTeamPhoneTrackPointAdded;
                EinsatzService.TrackSnapshotAdded += OnTrackSnapshotSaved;
                EinsatzService.MapMarkerChanged += OnMapMarkerChanged;

                // Bestehende Tracking-Daten automatisch laden (falls Daten vor Seitenbesuch gesendet wurden)
                _collars = CollarTrackingService.Collars.ToList();
                if (_collars.Count > 0)
                {
                    _trackingVisible = true;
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
                    StateHasChanged();
                                    foreach (var collar in _collars)
                                    {
                                        var history = CollarTrackingService.GetLocationHistory(collar.Id);
                                        if (history.Count > 0)
                                            _collarLastLocations[collar.Id] = history[history.Count - 1];
                                    }
                }

                // Abgeschlossene Tracks (Snapshots) aus diesem Einsatz laden
                var existingSnapshots = GetAllTrackSnapshotsForMap();
                if (existingSnapshots?.Count > 0)
                {
                    _trackingVisible = true;
                    foreach (var snap in existingSnapshots)
                    {
                        _completedTrackVisibility[snap.Id] = true;
                        await JSRuntime.InvokeVoidAsync("CollarTracking.addCompletedTrack",
                            "einsatzMap", snap.Id, snap.Points, snap.Color,
                            snap.TeamName, snap.DisplayLabel, snap.TrackType.ToString());
                    }
                    StateHasChanged();
                }

                // Bestehende Koordinaten-Marker auf der Karte wiederherstellen
                foreach (var marker in _mapMarkers)
                {
                    await JSRuntime.InvokeVoidAsync("LeafletMap.setCoordinateMarker",
                        "einsatzMap", marker.Id, marker.Latitude, marker.Longitude,
                        marker.Label, marker.Description, marker.Color);
                }

                // Embed-Modus: Sidebar und Topbar ausblenden, danach Karte neu messen
                if (_embedMode)
                {
                    await JSRuntime.InvokeVoidAsync("layoutTools.setEmbedMode", true);

                    // Embed-Controls aus Query parsen und als Body-Klassen setzen
                    _embedControls = (_embedControlsRaw ?? string.Empty)
                        .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                        .ToHashSet(StringComparer.OrdinalIgnoreCase);
                    foreach (var token in _embedControls)
                    {
                        await JSRuntime.InvokeVoidAsync(
                            "eval",
                            $"document.body.classList.add('embed-controls-{token.ToLowerInvariant()}')");
                    }

                    await Task.Delay(50); // CSS-Transition abwarten
                    await JSRuntime.InvokeVoidAsync("LeafletMap.invalidateSize", "einsatzMap");
                }

                _mapInitialized = true;
                _abdeckungTimer = new System.Threading.Timer(_ => _ = InvokeAsync(SendeAbdeckungAsync), null,
                    TimeSpan.FromSeconds(2), TimeSpan.FromSeconds(20));
            }
            catch (Exception ex)
            {
                Logger.LogWarning(ex, "Fehler beim Initialisieren der Karte");
            }
        }

        await ApplyCollarFocusFromQueryAsync();
        await ApplyAreaFocusFromQueryAsync();
    }

    public async ValueTask DisposeAsync()
    {
        _isDisposed = true;
        _abdeckungTimer?.Dispose();
        try
        {
            MissionTopbar.ClearContent(this);
            EinsatzService.ResourcesChanged -= OnResourcesChanged;
            LiveTrackingTransferService.Changed -= OnTransferServiceChanged;
            CollarTrackingService.CollarLocationReceived -= OnCollarLocationReceived;
            CollarTrackingService.OutOfBoundsDetected -= OnOutOfBoundsDetected;
            CollarTrackingService.CollarHistoryCleared -= OnCollarHistoryCleared;
            CollarTrackingService.TrackSnapshotSaved -= OnTrackSnapshotSaved;
            EinsatzService.TeamPhoneLocationChanged -= OnTeamPhoneLocationChanged;
            ElPositionen.Geaendert -= OnElPositionGeaendert;
            ElPositionen.Geleert -= OnElPositionenGeleert;
            EinsatzService.TeamPhoneLocationRemoved -= OnTeamPhoneLocationRemoved;
            EinsatzService.TeamPhoneTrackPointAdded -= OnTeamPhoneTrackPointAdded;
            EinsatzService.TrackSnapshotAdded -= OnTrackSnapshotSaved;
            EinsatzService.MapMarkerChanged -= OnMapMarkerChanged;
            await JSRuntime.InvokeVoidAsync("LeafletMap.dispose", "einsatzMap");
            _dotNetReference?.Dispose();
        }
        catch
        {
            // Ignoriere Fehler beim Dispose
        }
    }

}
