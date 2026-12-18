using Einsatzueberwachung.Domain.Models;
using Einsatzueberwachung.Server.Components.Monitor;
using Einsatzueberwachung.Server.Components.Shared;

namespace Einsatzueberwachung.Server.Components.Pages;

public partial class EinsatzMonitor
{
    private readonly MonitorResourcePanelState _resourcePanelState = new();

    private void OnResourcesChanged() => _ = InvokeAsync(StateHasChanged);

    private int GetActiveResourceFilterCount() =>
        ResourceRosterFilter.CountActiveFilters(
            _resourcePanelState.ResourceStateFilter,
            _resourcePanelState.HandlerAssignmentFilter,
            _resourcePanelState.HideDogs);

    private void ToggleResourceFilters() =>
        _resourcePanelState.ResourceFiltersExpanded = !_resourcePanelState.ResourceFiltersExpanded;

    private IReadOnlyList<ResourceRosterGroup> GetMonitorResourceGroups() =>
        ResourceRosterBuilder.Build(EinsatzService.GetEinsatzResources(), _personalList, _dogList);
}
