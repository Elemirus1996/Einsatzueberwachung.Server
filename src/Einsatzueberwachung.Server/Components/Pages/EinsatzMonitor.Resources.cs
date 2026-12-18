using Einsatzueberwachung.Domain.Models;
using Einsatzueberwachung.Server.Components.Monitor;
using Einsatzueberwachung.Server.Components.Shared;

namespace Einsatzueberwachung.Server.Components.Pages;

public partial class EinsatzMonitor
{
    private readonly MonitorResourcePanelState _resourcePanelState = new();

    private void OnResourcesChanged() => _ = InvokeAsync(StateHasChanged);

    private IReadOnlyList<ResourceRosterGroup> GetMonitorResourceGroups() =>
        ResourceRosterBuilder.Build(EinsatzService.GetEinsatzResources(), _personalList, _dogList);
}
