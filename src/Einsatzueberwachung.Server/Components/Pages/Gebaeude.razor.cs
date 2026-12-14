using Einsatzueberwachung.Domain.Interfaces;
using Einsatzueberwachung.Domain.Models;
using Einsatzueberwachung.Domain.Models.Enums;
using Einsatzueberwachung.Server.Services;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Forms;
using Microsoft.JSInterop;

namespace Einsatzueberwachung.Server.Components.Pages;

public partial class Gebaeude : IAsyncDisposable
{
    private const string MapElementId = "gebaeude-map-host";
    private const double MinMarkerScalePercent = 1;
    private const double MaxMarkerScalePercent = 1000;

    [Inject] private IEinsatzService EinsatzService { get; set; } = default!;
    [Inject] private GebaeudeMedienSpeicher MedienSpeicher { get; set; } = default!;
    [Inject] private IJSRuntime JS { get; set; } = default!;

    [CascadingParameter(Name = "LeitungsGeraet")]
    public string? LeitungsGeraet { get; set; }

    private string CurrentBediener =>
        LeitungsGeraetNamen.Absender(LeitungsGeraet);

    private DotNetObjectReference<Gebaeude>? _selfRef;
    private bool _mapInitialized;
    private bool _disposed;

    private List<GebaeudeObjekt> _objekte = new();
    private List<GebaeudeEtage> _alleEtagen = new();
    private List<GebaeudeMarker> _alleMarker = new();
    private GebaeudeLageStatistik _gesamtStatistik = GebaeudeStatistik.BerechneGesamt(null);

    private Guid? _selectedObjektId;
    private Guid? _selectedEtageId;
    private GebaeudeMarkerTyp? _activeStamp;
    private GebaeudeLayerFilter _activeFilter = GebaeudeLayerFilter.Alle;
    private bool _dragEnabled = true;
    private double _markerScalePercent = 100;
    private string _defaultTeamName = string.Empty;
    private int _markerPhotoInputVersion;

    private Guid? _selectedMarkerId;

    // Schnellmenü / Kontextmenü auf der Karte
    private GebaeudeMarker? _floatingMenuMarker;
    private int _floatingMenuX;
    private int _floatingMenuY;
    private bool _floatingIsContextMenu;

    // Modale Dialoge
    private GebaeudeEtage? _planDialogEtage;
    private bool _planDialogAdjustOnly;

    private bool _showObjektModal;
    private Guid? _editingObjektId;
    private string _objektNameDraft = string.Empty;

    private bool _showEtageModal;
    private Guid? _editingEtageId;
    private string _etageNameDraft = string.Empty;
    private int _etageSortDraft;

    private PendingStampPrompt? _pendingPrompt;
    private string? _pendingPromptError;

    private GebaeudeMarker? _deletingMarker;
    private string _deleteReason = string.Empty;

    private string? _statusMessage;
    private bool _statusIsError;

    private sealed class PendingStampPrompt
    {
        public bool IsConversion { get; init; }
        public Guid? ExistingMarkerId { get; init; }
        public GebaeudeMarkerTyp Typ { get; init; }
        public double XPercent { get; init; }
        public double YPercent { get; init; }
        public string? Sperrgrund { get; set; }
        public int PersonenAnzahl { get; set; } = 1;
        public GebaeudePersonenZustand PersonenZustand { get; set; } = GebaeudePersonenZustand.Ansprechbar;
        public string? PersonenBeschreibung { get; set; }
        public List<Guid> VermissteIds { get; set; } = new();
        public string? RaumBezeichnung { get; set; }
        public string? TeamName { get; set; }
        public string? Bemerkung { get; set; }
    }

    private GebaeudeEtage? SelectedEtage =>
        _selectedEtageId.HasValue
            ? _alleEtagen.FirstOrDefault(e => e.Id == _selectedEtageId.Value)
            : null;

    /// <summary>
    /// Etagen des aktiven Objekts physisch von oben (höchster SortIndex) nach unten (niedrigster SortIndex) für die Seitenleiste.
    /// </summary>
    private IReadOnlyList<GebaeudeEtage> EtagenSelectedObjektTopDown =>
        _selectedObjektId.HasValue
            ? _alleEtagen
                .Where(e => e.ObjektId == _selectedObjektId.Value)
                .OrderByDescending(e => e.SortIndex)
                .ThenBy(e => e.CreatedAt)
                .ToList()
            : Array.Empty<GebaeudeEtage>();

    protected override async Task OnInitializedAsync()
    {
        EinsatzService.GebaeudeChanged += OnExternalChanged;
        EinsatzService.SzenarioChanged += OnExternalChanged;
        EinsatzService.EinsatzChanged += OnExternalChanged;

        if (EinsatzService.CurrentEinsatz.Szenario.AllowsGebaeudeKarte())
        {
            await EinsatzService.EnsureDefaultGebaeudeObjektAsync(CurrentBediener);
        }

        ReloadSnapshot();
    }

    protected override async Task OnAfterRenderAsync(bool firstRender)
    {
        if (_disposed) return;

        if (!EinsatzService.CurrentEinsatz.Szenario.AllowsGebaeudeKarte() && _objekte.Count == 0)
            return;

        var hasSavedMarkerScale = false;
        if (!_mapInitialized)
        {
            try
            {
                var savedMarkerScale = await JS.InvokeAsync<double?>("gebaeudeMap.loadMarkerScalePreference");
                if (savedMarkerScale is double value
                    && double.IsFinite(value)
                    && value is >= MinMarkerScalePercent and <= MaxMarkerScalePercent)
                {
                    _markerScalePercent = value;
                    hasSavedMarkerScale = true;
                }

                _selfRef ??= DotNetObjectReference.Create(this);
                var ok = await JS.InvokeAsync<bool>("gebaeudeMap.init", MapElementId, _selfRef);
                if (!ok) return;
                _mapInitialized = true;
            }
            catch
            {
                return;
            }

            // Separater toleranter try-catch für setOptions & initiales Rendering (Regel 2026-05-09)
            await SyncMapAsync();
            if (hasSavedMarkerScale)
                StateHasChanged();
        }
    }

    private void ReloadSnapshot()
    {
        var e = EinsatzService.CurrentEinsatz;
        _objekte = (e.GebaeudeObjekte ?? new())
            .OrderBy(o => o.SortOrder)
            .ThenBy(o => o.CreatedAt)
            .ToList();
        _alleEtagen = (e.GebaeudeEtagen ?? new()).ToList();
        _alleMarker = (e.GebaeudeMarker ?? new()).Select(m => m.Clone()).ToList();
        _gesamtStatistik = GebaeudeStatistik.BerechneGesamt(_alleMarker);

        if (_selectedObjektId is null || _objekte.All(o => o.Id != _selectedObjektId.Value))
        {
            _selectedObjektId = _objekte.FirstOrDefault()?.Id;
        }

        var etagenImObjekt = _selectedObjektId.HasValue
            ? _alleEtagen
                .Where(et => et.ObjektId == _selectedObjektId.Value)
                .OrderBy(et => et.SortIndex)
                .ThenBy(et => et.CreatedAt)
                .ToList()
            : new List<GebaeudeEtage>();

        if (_selectedEtageId is null || etagenImObjekt.All(et => et.Id != _selectedEtageId.Value))
        {
            // Standardmäßig Erdgeschoss (SortIndex == 0) bevorzugen, sonst unterste Ebene
            _selectedEtageId = etagenImObjekt.FirstOrDefault(et => et.SortIndex == 0)?.Id
                ?? etagenImObjekt.FirstOrDefault()?.Id;
        }

        if (_selectedMarkerId.HasValue)
        {
            var latest = _alleMarker.FirstOrDefault(m => m.Id == _selectedMarkerId.Value);
            if (latest is null || latest.EtageId != _selectedEtageId)
            {
                _selectedMarkerId = null;
                _floatingMenuMarker = null;
            }
        }
    }

    private async Task SyncMapAsync()
    {
        if (!_mapInitialized || _disposed) return;

        try
        {
            await JS.InvokeVoidAsync("gebaeudeMap.setOptions", MapElementId, new
            {
                placementActive = _activeStamp.HasValue && SelectedEtage?.HatPlan == true,
                dragEnabled = _dragEnabled,
                markerScale = _markerScalePercent / 100d,
                selectedMarkerId = _selectedMarkerId?.ToString()
            });
        }

        catch
        {
            // Optionen-Fehler soll die geladene Karte nicht abbrechen
        }

        try
        {
            var etage = SelectedEtage;
            if (etage is null || !etage.HatPlan)
            {
                await JS.InvokeVoidAsync("gebaeudeMap.loadPlan", MapElementId, null);
                return;
            }

            var planUrl = $"/api/gebaeude/etagen/{etage.Id}/plan?v={etage.PlanUploadedAt?.Ticks ?? 0}";
            await JS.InvokeVoidAsync("gebaeudeMap.loadPlan", MapElementId, new
            {
                etageId = etage.Id,
                imageUrl = planUrl,
                width = etage.PlanWidthPx,
                height = etage.PlanHeightPx
            });

            var visibleMarkers = _alleMarker
                .Where(m => m.EtageId == etage.Id && m.Typ.MatchesFilter(_activeFilter))
                .Select(m => new
                {
                    id = m.Id,
                    displayId = m.DisplayId,
                    typ = m.Typ.ToString(),
                    typDisplay = m.Typ.GetDisplayName(),
                    xPercent = m.XPercent,
                    yPercent = m.YPercent,
                    raumBezeichnung = m.RaumBezeichnung,
                    assignedTeamName = m.AssignedTeamName,
                    sperrgrund = m.Sperrgrund,
                    bemerkung = m.Bemerkung,
                    personenAnzahl = m.PersonenAnzahl,
                    personenInfo = BuildPersonenKurzInfo(m),
                    istGefahrGeloest = m.IstGefahrGeloest,
                    fotoCount = m.Fotos?.Count ?? 0
                })
                .ToList();

            await JS.InvokeVoidAsync("gebaeudeMap.renderMarkers", MapElementId, visibleMarkers, _selectedMarkerId?.ToString());
        }
        catch
        {
            // Circuit evtl. gerade getrennt
        }
    }

    private async Task SetMarkerScaleAsync(double scalePercent)
    {
        if (!double.IsFinite(scalePercent)
            || scalePercent is < MinMarkerScalePercent or > MaxMarkerScalePercent)
            return;

        _markerScalePercent = scalePercent;
        await JS.InvokeVoidAsync("gebaeudeMap.saveMarkerScalePreference", scalePercent);
        await SyncMapAsync();
    }

    private static string? BuildPersonenKurzInfo(GebaeudeMarker m)
    {
        if (m.Typ is not (GebaeudeMarkerTyp.Lebendfund or GebaeudeMarkerTyp.Totfund))
            return null;

        var parts = new List<string> { $"Personen: {Math.Max(1, m.PersonenAnzahl)}" };
        if (m.PersonenZustand.HasValue) parts.Add(m.PersonenZustand.Value.GetDisplayName());
        if (!string.IsNullOrWhiteSpace(m.PersonenBeschreibung)) parts.Add(m.PersonenBeschreibung!);
        return string.Join(" · ", parts);
    }

    private async void OnExternalChanged()
    {
        if (_disposed) return;
        await InvokeAsync(async () =>
        {
            ReloadSnapshot();
            StateHasChanged();
            await SyncMapAsync();
        });
    }

    private async Task SwitchToGebaeudeSzenarioAsync()
    {
        await EinsatzService.UpdateSzenarioAsync(EinsatzSzenarioType.Gebaeude);
        await EinsatzService.EnsureDefaultGebaeudeObjektAsync(CurrentBediener);
        ReloadSnapshot();
        StateHasChanged();
        await Task.Yield();
        await OnAfterRenderAsync(firstRender: false);
    }

    private async Task SelectObjektAsync(Guid objektId)
    {
        _selectedObjektId = objektId;
        _selectedEtageId = null;
        _selectedMarkerId = null;
        _floatingMenuMarker = null;
        ReloadSnapshot();
        await SyncMapAsync();
    }

    private Task OnObjektSelectChanged(ChangeEventArgs args)
    {
        if (!Guid.TryParse(args.Value?.ToString(), out var objektId))
            throw new InvalidOperationException("Die Gebäudeauswahl enthält keine gültige ID.");

        return SelectObjektAsync(objektId);
    }

    private async Task SelectEtageAsync(Guid etageId)
    {
        _selectedEtageId = etageId;
        _selectedMarkerId = null;
        _floatingMenuMarker = null;
        ReloadSnapshot();
        StateHasChanged();
        await Task.Yield();
        await SyncMapAsync();
    }

    private async Task SetActiveStampAsync(GebaeudeMarkerTyp? stamp)
    {
        _activeStamp = stamp;
        _floatingMenuMarker = null;
        await SyncMapAfterLayoutAsync();
    }

    private async Task SyncMapAfterLayoutAsync()
    {
        await InvokeAsync(StateHasChanged);
        await Task.Yield();

        if (_mapInitialized)
            await JS.InvokeVoidAsync("gebaeudeMap.refreshSize", MapElementId);

        await SyncMapAsync();
    }

    private async Task SetActiveFilterAsync(GebaeudeLayerFilter filter)
    {
        _activeFilter = filter;
        _floatingMenuMarker = null;
        await SyncMapAsync();
    }

    private async Task ToggleDragAsync()
    {
        _dragEnabled = !_dragEnabled;
        await SyncMapAsync();
    }

    private async Task FitCurrentPlanAsync()
    {
        if (!_mapInitialized) return;
        await JS.InvokeVoidAsync("gebaeudeMap.fitPlan", MapElementId);
    }

    // === JS-Interop Callbacks aus gebaeude-map.js ===

    [JSInvokable]
    public async Task OnMapStampClicked(double xPercent, double yPercent)
    {
        if (!_activeStamp.HasValue || SelectedEtage is null || !SelectedEtage.HatPlan)
            return;

        _floatingMenuMarker = null;
        var typ = _activeStamp.Value;

        if (typ is GebaeudeMarkerTyp.Gesperrt or GebaeudeMarkerTyp.Lebendfund or GebaeudeMarkerTyp.Totfund)
        {
            _pendingPromptError = null;
            _pendingPrompt = new PendingStampPrompt
            {
                IsConversion = false,
                Typ = typ,
                XPercent = xPercent,
                YPercent = yPercent,
                PersonenAnzahl = 1,
                PersonenZustand = GebaeudePersonenZustand.Ansprechbar,
                TeamName = string.IsNullOrWhiteSpace(_defaultTeamName) ? null : _defaultTeamName.Trim()
            };
            await InvokeAsync(StateHasChanged);
            return;
        }

        try
        {
            var placed = await EinsatzService.PlaceGebaeudeMarkerAsync(new GebaeudeMarker
            {
                EtageId = SelectedEtage.Id,
                ObjektId = SelectedEtage.ObjektId,
                Typ = typ,
                XPercent = xPercent,
                YPercent = yPercent,
                AssignedTeamName = string.IsNullOrWhiteSpace(_defaultTeamName) ? null : _defaultTeamName.Trim()
            }, CurrentBediener);

            _selectedMarkerId = placed.Id;
            ReloadSnapshot();
            await InvokeAsync(StateHasChanged);
            await SyncMapAsync();
        }
        catch (Exception ex)
        {
            ShowStatus(ex.Message, isError: true);
            await InvokeAsync(StateHasChanged);
        }
    }

    [JSInvokable]
    public async Task OnMapBackgroundClicked()
    {
        if (_floatingMenuMarker is not null)
        {
            _floatingMenuMarker = null;
            await InvokeAsync(StateHasChanged);
        }
    }

    [JSInvokable]
    public async Task OnMarkerClicked(Guid markerId, int relX, int relY)
    {
        var marker = _alleMarker.FirstOrDefault(m => m.Id == markerId);
        if (marker is null) return;

        _selectedMarkerId = marker.Id;

        // 4.2: Einfacher Klick auf vorhandenen Schrägstrich (/) öffnet sofort die Schnellauswahl zur Konvertierung
        if (marker.Typ == GebaeudeMarkerTyp.InAbsuche)
        {
            _floatingMenuMarker = marker;
            _floatingMenuX = Math.Max(12, relX + 14);
            _floatingMenuY = Math.Max(12, relY - 12);
            _floatingIsContextMenu = false;
        }
        else
        {
            _floatingMenuMarker = null;
        }

        await InvokeAsync(StateHasChanged);
        await SyncMapAsync();
    }

    [JSInvokable]
    public Task OnMarkerContextMenu(Guid markerId, int relX, int relY)
    {
        var marker = _alleMarker.FirstOrDefault(m => m.Id == markerId);
        if (marker is null) return Task.CompletedTask;

        _selectedMarkerId = marker.Id;
        _floatingMenuMarker = marker;
        _floatingMenuX = Math.Max(12, relX + 10);
        _floatingMenuY = Math.Max(12, relY + 6);
        _floatingIsContextMenu = true;
        return InvokeAsync(StateHasChanged);
    }

    [JSInvokable]
    public async Task OnMarkerMoved(Guid markerId, double xPercent, double yPercent)
    {
        _floatingMenuMarker = null;
        await EinsatzService.MoveGebaeudeMarkerAsync(markerId, xPercent, yPercent, CurrentBediener);
        ReloadSnapshot();
        await InvokeAsync(StateHasChanged);
        await SyncMapAsync();
    }

    [JSInvokable]
    public async Task OnEscapePressed()
    {
        _activeStamp = null;
        _floatingMenuMarker = null;
        await SyncMapAfterLayoutAsync();
    }

    [JSInvokable]
    public Task OnDeleteSelectedKey()
    {
        if (_selectedMarkerId.HasValue)
        {
            ConfirmDeleteMarker(_selectedMarkerId.Value);
            return InvokeAsync(StateHasChanged);
        }
        return Task.CompletedTask;
    }

    // === Marker-Aktionen ===

    private async Task OnMarkerPhotoSelectedAsync(InputFileChangeEventArgs args)
    {
        if (_floatingMenuMarker is null)
        {
            ShowStatus("Kein Marker für den Foto-Upload ausgewählt.", isError: true);
            return;
        }

        var markerId = _floatingMenuMarker.Id;
        var file = args.File;
        try
        {
            await using var stream = file.OpenReadStream(GebaeudeMedienSpeicher.MaxFotoBytes);
            using var buffer = new MemoryStream();
            await stream.CopyToAsync(buffer);

            var (_, error) = await MedienSpeicher.SpeichereMarkerFotoAsync(
                markerId,
                buffer.ToArray(),
                file.Name,
                bediener: CurrentBediener);

            if (error is not null)
            {
                ShowStatus(error, isError: true);
                return;
            }

            ReloadSnapshot();
            _floatingMenuMarker = _alleMarker.FirstOrDefault(marker => marker.Id == markerId);
            await SyncMapAsync();
            ShowStatus("Foto zum Marker hinzugefügt.", isError: false);
        }
        catch (IOException)
        {
            ShowStatus(
                $"Foto konnte nicht gelesen werden oder ist größer als {GebaeudeMedienSpeicher.MaxFotoBytes / (1024 * 1024)} MB.",
                isError: true);
        }
        finally
        {
            _markerPhotoInputVersion++;
        }
    }

    private async Task QuickConvertAsync(Guid markerId, GebaeudeMarkerTyp zielTyp)
    {
        _floatingMenuMarker = null;
        try
        {
            await EinsatzService.ConvertGebaeudeMarkerStatusAsync(
                markerId,
                zielTyp,
                assignedTeamName: string.IsNullOrWhiteSpace(_defaultTeamName) ? null : _defaultTeamName.Trim(),
                bediener: CurrentBediener);

            ReloadSnapshot();
            await SyncMapAsync();
        }
        catch (Exception ex)
        {
            ShowStatus(ex.Message, isError: true);
        }
    }

    private void OpenConvertBlockedModal(Guid markerId)
    {
        var existing = _alleMarker.FirstOrDefault(m => m.Id == markerId);
        if (existing is null) return;

        _floatingMenuMarker = null;
        _pendingPromptError = null;
        _pendingPrompt = new PendingStampPrompt
        {
            IsConversion = true,
            ExistingMarkerId = markerId,
            Typ = GebaeudeMarkerTyp.Gesperrt,
            Sperrgrund = existing.Sperrgrund,
            RaumBezeichnung = existing.RaumBezeichnung,
            TeamName = existing.AssignedTeamName ?? (string.IsNullOrWhiteSpace(_defaultTeamName) ? null : _defaultTeamName.Trim()),
            Bemerkung = existing.Bemerkung
        };
    }

    private async Task ToggleHazardResolvedAsync(GebaeudeMarker marker)
    {
        _floatingMenuMarker = null;
        var clone = marker.Clone();
        clone.IstGefahrGeloest = !clone.IstGefahrGeloest;
        await EinsatzService.UpdateGebaeudeMarkerDetailsAsync(clone, CurrentBediener);
        ReloadSnapshot();
        await SyncMapAsync();
    }

    private async Task ConfirmPendingPromptAsync()
    {
        if (_pendingPrompt is null) return;

        if (_pendingPrompt.Typ == GebaeudeMarkerTyp.Gesperrt && string.IsNullOrWhiteSpace(_pendingPrompt.Sperrgrund))
        {
            _pendingPromptError = "Bitte einen kurzen Sperrgrund eingeben.";
            return;
        }

        try
        {
            if (_pendingPrompt.IsConversion && _pendingPrompt.ExistingMarkerId.HasValue)
            {
                var converted = await EinsatzService.ConvertGebaeudeMarkerStatusAsync(
                    _pendingPrompt.ExistingMarkerId.Value,
                    GebaeudeMarkerTyp.Gesperrt,
                    sperrgrund: _pendingPrompt.Sperrgrund,
                    bemerkung: _pendingPrompt.Bemerkung,
                    assignedTeamName: _pendingPrompt.TeamName,
                    bediener: CurrentBediener);

                if (converted is not null && !string.IsNullOrWhiteSpace(_pendingPrompt.RaumBezeichnung))
                {
                    converted.RaumBezeichnung = _pendingPrompt.RaumBezeichnung;
                    converted = await EinsatzService.UpdateGebaeudeMarkerDetailsAsync(converted, CurrentBediener);
                }

                if (converted is not null)
                {
                    _selectedMarkerId = converted.Id;
                }
            }
            else if (SelectedEtage is not null)
            {
                var placed = await EinsatzService.PlaceGebaeudeMarkerAsync(new GebaeudeMarker
                {
                    EtageId = SelectedEtage.Id,
                    ObjektId = SelectedEtage.ObjektId,
                    Typ = _pendingPrompt.Typ,
                    XPercent = _pendingPrompt.XPercent,
                    YPercent = _pendingPrompt.YPercent,
                    Sperrgrund = _pendingPrompt.Sperrgrund,
                    PersonenAnzahl = Math.Max(1, _pendingPrompt.PersonenAnzahl),
                    PersonenZustand = _pendingPrompt.Typ == GebaeudeMarkerTyp.Lebendfund ? _pendingPrompt.PersonenZustand : null,
                    PersonenBeschreibung = _pendingPrompt.PersonenBeschreibung,
                    VermissteIds = _pendingPrompt.VermissteIds.ToList(),
                    RaumBezeichnung = _pendingPrompt.RaumBezeichnung,
                    AssignedTeamName = _pendingPrompt.TeamName,
                    Bemerkung = _pendingPrompt.Bemerkung
                }, CurrentBediener);

                _selectedMarkerId = placed.Id;
            }

            _pendingPrompt = null;
            _pendingPromptError = null;
            ReloadSnapshot();
            await SyncMapAsync();
        }
        catch (Exception ex)
        {
            _pendingPromptError = ex.Message;
        }
    }

    private void SetVermisstenLink(Guid vermissteId, ChangeEventArgs args)
    {
        if (_pendingPrompt is null)
            return;

        var isChecked = args.Value is bool value && value;
        if (isChecked)
        {
            if (!_pendingPrompt.VermissteIds.Contains(vermissteId))
                _pendingPrompt.VermissteIds.Add(vermissteId);
        }
        else
        {
            _pendingPrompt.VermissteIds.RemoveAll(id => id == vermissteId);
        }
    }

    private void ConfirmDeleteMarker(Guid markerId)
    {
        _floatingMenuMarker = null;
        _deletingMarker = _alleMarker.FirstOrDefault(m => m.Id == markerId);
        _deleteReason = string.Empty;
    }

    private async Task ExecuteDeleteMarkerAsync()
    {
        if (_deletingMarker is null) return;
        var target = _deletingMarker;
        _deletingMarker = null;

        // Zugehörige Fotodateien bereinigen
        if (target.Fotos is { Count: > 0 })
        {
            foreach (var foto in target.Fotos)
                GebaeudeMedienSpeicher.TryDeleteRelativeFile(foto.ImageRelativePath);
        }

        await EinsatzService.RemoveGebaeudeMarkerAsync(target.Id, _deleteReason, CurrentBediener);
        if (_selectedMarkerId == target.Id)
        {
            _selectedMarkerId = null;
        }

        ReloadSnapshot();
        await SyncMapAsync();
    }

    // === Objekte & Etagen verwalten ===

    private void OpenCreateObjektModal()
    {
        _editingObjektId = null;
        _objektNameDraft = $"Gebäude {_objekte.Count + 1}";
        _showObjektModal = true;
    }

    private void OpenEditObjektModal(GebaeudeObjekt obj)
    {
        _editingObjektId = obj.Id;
        _objektNameDraft = obj.Name;
        _showObjektModal = true;
    }

    private async Task SaveObjektModalAsync()
    {
        if (string.IsNullOrWhiteSpace(_objektNameDraft)) return;

        if (_editingObjektId.HasValue)
        {
            await EinsatzService.UpdateGebaeudeObjektAsync(_editingObjektId.Value, _objektNameDraft, CurrentBediener);
        }
        else
        {
            var created = await EinsatzService.AddGebaeudeObjektAsync(_objektNameDraft, CurrentBediener);
            _selectedObjektId = created.Id;
            _selectedEtageId = null;
        }

        _showObjektModal = false;
        ReloadSnapshot();
        await SyncMapAsync();
    }

    private async Task DeleteCurrentObjektAsync()
    {
        if (!_editingObjektId.HasValue) return;
        var objId = _editingObjektId.Value;

        foreach (var et in _alleEtagen.Where(e => e.ObjektId == objId))
            GebaeudeMedienSpeicher.TryDeleteRelativeFile(et.PlanImageRelativePath);
        foreach (var foto in _alleMarker.Where(m => m.ObjektId == objId).SelectMany(m => m.Fotos ?? []))
            GebaeudeMedienSpeicher.TryDeleteRelativeFile(foto.ImageRelativePath);

        await EinsatzService.RemoveGebaeudeObjektAsync(objId, CurrentBediener);
        _showObjektModal = false;
        _selectedObjektId = null;
        _selectedEtageId = null;
        ReloadSnapshot();
        await SyncMapAsync();
    }

    private void OpenCreateEtageModal()
    {
        _editingEtageId = null;
        var existing = EtagenSelectedObjektTopDown;
        if (existing.Count == 0)
        {
            _etageNameDraft = "Erdgeschoss";
            _etageSortDraft = 0;
        }
        else
        {
            var nextIdx = existing.Max(e => e.SortIndex) + 1;
            _etageSortDraft = nextIdx;
            _etageNameDraft = nextIdx > 0 ? $"{nextIdx}. Obergeschoss" : "Neue Etage";
        }
        _showEtageModal = true;
    }

    private void OpenEditEtageModal(GebaeudeEtage etage)
    {
        _editingEtageId = etage.Id;
        _etageNameDraft = etage.Name;
        _etageSortDraft = etage.SortIndex;
        _showEtageModal = true;
    }

    private void ApplyEtagePreset(string name, int sortIdx)
    {
        _etageNameDraft = name;
        _etageSortDraft = sortIdx;
    }

    private async Task SaveEtageModalAsync()
    {
        if (string.IsNullOrWhiteSpace(_etageNameDraft)) return;

        if (!_selectedObjektId.HasValue)
        {
            var obj = await EinsatzService.EnsureDefaultGebaeudeObjektAsync(CurrentBediener);
            _selectedObjektId = obj.Id;
        }

        if (_editingEtageId.HasValue)
        {
            await EinsatzService.UpdateGebaeudeEtageAsync(_editingEtageId.Value, _etageNameDraft, _etageSortDraft, CurrentBediener);
            _showEtageModal = false;
            ReloadSnapshot();
            await SyncMapAsync();
        }
        else
        {
            var created = await EinsatzService.AddGebaeudeEtageAsync(
                _selectedObjektId!.Value,
                _etageNameDraft,
                _etageSortDraft,
                CurrentBediener);

            _selectedEtageId = created.Id;
            _showEtageModal = false;
            ReloadSnapshot();
            OpenUploadPlanDialog(created.Id);
        }
    }

    private async Task DeleteEditingEtageAsync()
    {
        if (!_editingEtageId.HasValue) return;
        var etageId = _editingEtageId.Value;

        var et = _alleEtagen.FirstOrDefault(e => e.Id == etageId);
        if (et is not null)
            GebaeudeMedienSpeicher.TryDeleteRelativeFile(et.PlanImageRelativePath);
        foreach (var foto in _alleMarker.Where(m => m.EtageId == etageId).SelectMany(m => m.Fotos ?? []))
            GebaeudeMedienSpeicher.TryDeleteRelativeFile(foto.ImageRelativePath);

        await EinsatzService.RemoveGebaeudeEtageAsync(etageId, CurrentBediener);
        _showEtageModal = false;
        if (_selectedEtageId == etageId)
            _selectedEtageId = null;

        ReloadSnapshot();
        await SyncMapAsync();
    }

    // === Plan-Upload & Bildanpassung ===

    private void OpenUploadPlanDialog(Guid etageId)
    {
        var etage = _alleEtagen.FirstOrDefault(e => e.Id == etageId);
        if (etage is null) return;
        _selectedEtageId = etage.Id;
        _planDialogAdjustOnly = false;
        _planDialogEtage = etage;
    }

    private void OpenAdjustPlanDialog(Guid etageId)
    {
        var etage = _alleEtagen.FirstOrDefault(e => e.Id == etageId);
        if (etage is null || !etage.HatPlan) return;
        _selectedEtageId = etage.Id;
        _planDialogAdjustOnly = true;
        _planDialogEtage = etage;
    }

    private void ClosePlanDialog()
    {
        _planDialogEtage = null;
    }

    private async Task OnPlanDialogCompletedAsync()
    {
        _planDialogEtage = null;
        ReloadSnapshot();
        ShowStatus("Lageplan übernommen.", isError: false);
        StateHasChanged();
        await Task.Yield();
        await SyncMapAsync();
    }

    private async Task OnSaveExistingPlanAdjustmentAsync((int QuarterTurns, double CropLeft, double CropTop, double CropWidth, double CropHeight, bool TransformMarkers) adj)
    {
        if (_planDialogEtage is null) return;
        var etageId = _planDialogEtage.Id;

        var (_, fehler) = await MedienSpeicher.BearbeiteVorhandenenPlanAsync(
            etageId,
            adj.QuarterTurns,
            adj.CropLeft,
            adj.CropTop,
            adj.CropWidth,
            adj.CropHeight,
            adj.TransformMarkers,
            CurrentBediener);

        if (fehler is not null)
        {
            ShowStatus(fehler, isError: true);
            return;
        }

        _planDialogEtage = null;
        ReloadSnapshot();
        ShowStatus("Lageplan gedreht / zugeschnitten.", isError: false);
        StateHasChanged();
        await Task.Yield();
        await SyncMapAsync();
    }

    private void ShowStatus(string message, bool isError)
    {
        _statusMessage = message;
        _statusIsError = isError;
    }

    public async ValueTask DisposeAsync()
    {
        if (_disposed) return;
        _disposed = true;

        EinsatzService.GebaeudeChanged -= OnExternalChanged;
        EinsatzService.SzenarioChanged -= OnExternalChanged;
        EinsatzService.EinsatzChanged -= OnExternalChanged;

        if (_mapInitialized)
        {
            try { await JS.InvokeVoidAsync("gebaeudeMap.dispose", MapElementId); } catch { /* ignore */ }
        }
        _selfRef?.Dispose();
    }
}
