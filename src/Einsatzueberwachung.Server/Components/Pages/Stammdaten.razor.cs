using Einsatzueberwachung.Domain.Interfaces;
using Einsatzueberwachung.Domain.Models;
using Einsatzueberwachung.Domain.Models.Enums;
using Microsoft.AspNetCore.Components;
using Microsoft.JSInterop;

namespace Einsatzueberwachung.Server.Components.Pages;

public partial class Stammdaten
{
    [Inject] private IMasterDataService MasterDataService { get; set; } = default!;
    [Inject] private IJSRuntime JS { get; set; } = default!;

    [SupplyParameterFromQuery(Name = "tab")]
    public string? InitialTab { get; set; }

    [SupplyParameterFromQuery(Name = "highlight")]
    public string? HighlightId { get; set; }

    private static readonly PersonalSkills[] _personalSkillOptions = Enum.GetValues<PersonalSkills>()
        .Where(value => value != PersonalSkills.None)
        .OrderBy(value => value.GetDisplayName(), StringComparer.CurrentCultureIgnoreCase)
        .ToArray();
    private static readonly DogSpecialization[] _dogSpecializationOptions =
        SelectionListOrdering.OrderDogSpecializations(Enum.GetValues<DogSpecialization>()).ToArray();

    private int _personalCount;
    private int _dogCount;
    private int _droneCount;
    internal IMasterDataService MasterDataServiceInternal
    {
        get => MasterDataService;
        set => MasterDataService = value;
    }

    internal string _status = string.Empty;
    internal string _modalError = string.Empty;
    internal string _activeTab = "personal";
    internal List<PersonalEntry> _personal = new();
    internal List<DogEntry> _dogs = new();
    internal List<DroneEntry> _drones = new();
    internal PersonalEntry _personalDraft = new();
    internal DogEntry _dogDraft = new();
    internal DroneEntry _droneDraft = new();
    internal string? _editingPersonalId;
    internal string? _editingDogId;
    internal string? _editingDroneId;
    internal bool _showPersonalModal;
    internal bool _showDogModal;
    internal bool _showDroneModal;
    private string? _pendingHighlightScrollId;
    private string? _lastScrolledHighlightId;

    protected override void OnParametersSet()
    {
        if (!string.IsNullOrWhiteSpace(InitialTab))
            _activeTab = InitialTab;

        if (!string.IsNullOrWhiteSpace(HighlightId)
            && IsValidEntityId(HighlightId)
            && !string.Equals(HighlightId, _lastScrolledHighlightId, StringComparison.Ordinal))
        {
            _pendingHighlightScrollId = HighlightId;
        }
    }

    protected override async Task OnInitializedAsync()
    {
        await RefreshAsync();
    }

    protected override async Task OnAfterRenderAsync(bool firstRender)
    {
        if (!string.IsNullOrWhiteSpace(_pendingHighlightScrollId))
        {
            await JS.InvokeVoidAsync("layoutTools.scrollToElement", $"entry-{_pendingHighlightScrollId}");
            _lastScrolledHighlightId = _pendingHighlightScrollId;
            _pendingHighlightScrollId = null;
        }
    }

    /// <summary>
    /// Sanity-checks that an ID coming from a URL query parameter only contains characters
    /// that appear in GUIDs (hex digits and hyphens) before it is forwarded to JavaScript.
    /// </summary>
    private static bool IsValidEntityId(string id) =>
        id.Length <= 64 && id.AsSpan().IndexOfAnyExcept("0123456789abcdefABCDEF-".AsSpan()) == -1;

    internal async Task RefreshAsync()
    {
        _personal = await MasterDataService.GetPersonalListAsync();
        _dogs = await MasterDataService.GetDogListAsync();
        _drones = await MasterDataService.GetDroneListAsync();
        await RefreshChecklistTemplatesAsync();

        _personalCount = _personal.Count;
        _dogCount = _dogs.Count;
        _droneCount = _drones.Count;
    }

    private string GetPersonalName(string personalId)
    {
        if (string.IsNullOrWhiteSpace(personalId))
        {
            return "-";
        }

        return _personal.FirstOrDefault(entry => entry.Id == personalId)?.FullName ?? "-";
    }

    private string GetHundefuehrerNames(List<string> ids)
    {
        if (ids == null || ids.Count == 0)
            return "-";

        var handlers = ids
            .Select(id => _personal.FirstOrDefault(person => person.Id == id))
            .Where(person => person is not null)
            .Cast<PersonalEntry>();
        var names = SelectionListOrdering.OrderPersonnelByFirstName(handlers).Select(person => person.FullName);
        var result = string.Join(", ", names);
        return string.IsNullOrWhiteSpace(result) ? "-" : result;
    }

    internal void SetActiveTab(string tab)
    {
        _activeTab = tab;
    }

    private string GetTabButtonClass(string tab)
    {
        return _activeTab == tab ? "btn-primary is-active" : "btn-outline-secondary";
    }

    private string GetTabPaneClass(string tab)
    {
        return _activeTab == tab ? string.Empty : "d-none";
    }

    internal string GetCreateButtonLabel() => _activeTab switch
    {
        "dogs" => "Hund anlegen",
        "drones" => "Drohne anlegen",
        "checklists" => "Checkliste anlegen",
        _ => "Personal anlegen"
    };

    internal void OpenActiveTabCreateModal()
    {
        switch (_activeTab)
        {
            case "dogs":
                OpenCreateDogModal();
                break;
            case "drones":
                OpenCreateDroneModal();
                break;
            case "checklists":
                OpenCreateChecklistTemplateModal();
                break;
            default:
                OpenCreatePersonalModal();
                break;
        }
    }
}
