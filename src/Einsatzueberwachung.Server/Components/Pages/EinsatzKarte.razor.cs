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
    [Inject] IEinsatzService EinsatzService { get; set; } = default!;
    [Inject] ICollarTrackingService CollarTrackingService { get; set; } = default!;
    [Inject] ISettingsService SettingsService { get; set; } = default!;
    [Inject] IJSRuntime JSRuntime { get; set; } = default!;
    [Inject] NavigationManager Navigation { get; set; } = default!;
    [Inject] ILogger<EinsatzKarte> Logger { get; set; } = default!;
    [Inject] MissionTopbarService MissionTopbar { get; set; } = default!;
    [Inject] ILiveTrackingTransferService LiveTrackingTransferService { get; set; } = default!;

    [SupplyParameterFromQuery(Name = "embed")]
    private bool _embedMode { get; set; }

    [SupplyParameterFromQuery(Name = "controls")]
    private string? _embedControlsRaw { get; set; }

    private HashSet<string> _embedControls = new(StringComparer.OrdinalIgnoreCase);

    [SupplyParameterFromQuery(Name = "focusCollarId")]
    private string? _focusCollarId { get; set; }

    [SupplyParameterFromQuery(Name = "focusAreaId")]
    private string? _focusAreaId { get; set; }

    private const double CoordinateEpsilon = 0.0000001;

    private List<SearchArea> _searchAreas = new();
    private List<Team> _teams = new();
    private bool _showDialog = false;
    private bool _showKarteDialog = false;
    private string _karteZoomMode = "all";
    private double? _liveMapCenterLat;
    private double? _liveMapCenterLng;
    private int? _liveMapZoom;
    private string _karteTileType = "streets";
    private string _esriSchluessel = string.Empty;
    private bool EsriVorhanden => Einsatzueberwachung.Server.Services.EsriKacheln.Vorhanden(_esriSchluessel);
    private string _karteGridType = "none";
    private string _mapBaseLayerType = "streets";
    private string _gridLayerType = "none";
    private string _karteTeamFilter = "";
    private bool _karteShowSearchAreas = true;
    private bool _karteShowPoints = true;
    private bool _karteShowGps = false;
    private bool _karteShowPhone = false;
    private SearchArea _currentArea = new();
    private SearchArea? _editingArea = null;
    private string _selectedTeamId = "";
    private SearchArea? _deleteCandidate;
    private string _addressSearch = "";
    private string _searchMessage = "";
    private CancellationTokenSource? _searchMessageCts;

    /// <summary>Setzt die Statusmeldung und lässt sie nach 5 s automatisch verschwinden.</summary>
    private void SetSearchMessage(string msg)
    {
        _searchMessageCts?.Cancel();
        _searchMessageCts = new CancellationTokenSource();
        _searchMessage = msg;
        var token = _searchMessageCts.Token;
        _ = Task.Delay(5000, token).ContinueWith(t =>
        {
            if (!t.IsCanceled)
                InvokeAsync(() => { _searchMessage = string.Empty; StateHasChanged(); });
        }, TaskScheduler.Default);
    }
    private string _lastDrawnGeoJson = "";
    private bool _drawingSaved = false; // Flag: wurde die aktuelle Zeichnung gespeichert?
    private DotNetObjectReference<EinsatzKarte>? _dotNetReference;

    // Polygon-Bearbeitungsmodus
    private bool _polygonEditMode = false;
    private SearchArea? _editingAreaForPolygon = null;

    // Standardposition (Speyer, Deutschland)
    private double _mapCenterLat = 49.3188;
    private double _mapCenterLng = 8.4312;
    private int _mapZoom = 13;

    // ELW-Position
    private bool _hasElwPosition = false;
    private bool _sidebarMinimized = false;
    private bool _mobileMapOptionsOpen;
    private bool _isDisposed;
    private IReadOnlyList<LiveTrackingTransferDevice> _onlineTransferDevices = Array.Empty<LiveTrackingTransferDevice>();
    private Guid? _lastTransferJobId;
    private LiveTrackingTransferJobStatus? _transferStatus;

    // Collar-Tracking
    private List<Collar> _collars = new();
    private bool _trackingVisible = false;
    private bool _phoneLayerVisible = false;
    private bool _searchAreasVisible = true;
    private bool _pointMarkersVisible = true;
    private Dictionary<string, string> _oobWarnings = new();
    private Dictionary<string, CollarLocation> _collarLastLocations = new();

    // Abgeschlossene Tracks (Snapshots)
    private Dictionary<string, bool> _completedTrackVisibility = new();

    // Sidebar Tab-Navigation
    private string _activeSidebarTab = "areas";
    private string? _expandedSnapshotId;
    private bool _mapInitialized;
    private bool _collarFocusApplyRunning;
    private string? _pendingFocusCollarId;
    private string? _lastAppliedFocusCollarId;
    private bool _areaFocusApplyRunning;
    private string? _pendingFocusAreaId;
    private string? _lastAppliedFocusAreaId;

    // Koordinaten-Marker
    private List<MapMarker> _mapMarkers = new();

    // Karten-Marker Konfiguration (aus AppSettings geladen)
    private string _collarMarkerIcon = "paw";
    private string _humanMarkerIcon = "phone";
    private string _collarTrackColorMode = "area";
    private string _collarMarkerColorMode = "area";

    private string _coordInputMode = "click"; // "click", "latlong", "utm" — auch von KartePunkteTab über @bind synchronisiert
    private bool _clickToPlaceActive = false;

    // Zeichenmodus (Suchgebiete)
    private bool _drawingActive = false;
    private bool _mapTileMenuExpanded;
    private bool _mapGridMenuExpanded;
    private bool _mapContentMenuExpanded = true;
    private bool _desktopMapOptionsVisible;

    // Referenz auf KartePunkteTab für JSInvokable-Callbacks
    private KartePunkteTab? _punkteTab;

}
