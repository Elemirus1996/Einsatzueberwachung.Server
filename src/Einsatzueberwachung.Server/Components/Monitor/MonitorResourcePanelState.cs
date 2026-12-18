using Einsatzueberwachung.Domain.Models.Enums;
using Einsatzueberwachung.Server.Components.Shared;

namespace Einsatzueberwachung.Server.Components.Monitor;

public sealed class MonitorResourcePanelState
{
    public string StatusError { get; set; } = string.Empty;
    public string? PendingSpecialResourceKey { get; set; }
    public string PendingSpecialResourceNote { get; set; } = string.Empty;
    public string ResourceStateFilter { get; set; } = ResourceRosterFilter.AllResourceStates;
    public string HandlerAssignmentFilter { get; set; } = ResourceRosterFilter.AllHandlerAssignments;
    public bool IsUpdatingResourceStatus { get; set; }
    public bool ResourceFiltersExpanded { get; set; }
    public bool HideDogs { get; set; }
}
