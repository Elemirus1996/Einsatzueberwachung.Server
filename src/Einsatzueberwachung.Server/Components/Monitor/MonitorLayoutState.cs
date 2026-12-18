using Einsatzueberwachung.Domain.Models;

namespace Einsatzueberwachung.Server.Components.Monitor;

public sealed record MonitorLayoutState
{
    private MonitorLayoutState(
        IReadOnlyList<DashboardPanelConfig> summaryPanels,
        IReadOnlyList<DashboardPanelConfig> workPanels,
        IReadOnlyList<DashboardPanelConfig> tabletPanels,
        string? activeTabletPanelId,
        bool mobileSummaryActive,
        bool showTabletTabs,
        string desktopColumnLayout)
    {
        SummaryPanels = summaryPanels;
        WorkPanels = workPanels;
        TabletPanels = tabletPanels;
        ActiveTabletPanelId = activeTabletPanelId;
        MobileSummaryActive = mobileSummaryActive;
        ShowTabletTabs = showTabletTabs;
        DesktopColumnLayout = desktopColumnLayout;
        HasSummary = summaryPanels.Count > 0;
        HasTeams = workPanels.Any(panel => panel.PanelId == KnownPanels.Teams);
        HasSearchAreas = workPanels.Any(panel => panel.PanelId == KnownPanels.Suchgebiete);
        HasResources = workPanels.Any(panel => panel.PanelId == KnownPanels.Ressourcen);
        HasNotes = workPanels.Any(panel => panel.PanelId == KnownPanels.Notizen);
    }

    public IReadOnlyList<DashboardPanelConfig> SummaryPanels { get; }
    public IReadOnlyList<DashboardPanelConfig> WorkPanels { get; }
    public IReadOnlyList<DashboardPanelConfig> TabletPanels { get; }
    public bool HasSummary { get; }
    public bool ShowTabletTabs { get; }
    public string? ActiveTabletPanelId { get; }
    public bool MobileSummaryActive { get; }
    public bool HasTeams { get; }
    public bool HasSearchAreas { get; }
    public bool HasResources { get; }
    public bool HasNotes { get; }
    public bool HasMiddleColumn => HasSearchAreas || HasResources;
    public string DesktopColumnLayout { get; }

    public static MonitorLayoutState Create(
        IReadOnlyList<DashboardPanelConfig> layout,
        bool ressourcenAktiv,
        string? selectedTabletPanelId,
        bool mobileSummaryRequested)
    {
        ArgumentNullException.ThrowIfNull(layout);

        var summaryPanels = layout
            .Where(panel => panel.IsVisible && IsSummaryPanel(panel.PanelId))
            .ToArray();
        var workPanels = layout
            .Where(panel => panel.IsVisible && !IsSummaryPanel(panel.PanelId))
            .Where(panel => panel.PanelId != KnownPanels.Ressourcen || ressourcenAktiv)
            .ToArray();
        var tabletPanels = workPanels
            .OrderBy(panel => TabletPanelOrder(panel.PanelId))
            .ToArray();
        var activeTabletPanelId = tabletPanels
            .FirstOrDefault(panel => panel.PanelId == selectedTabletPanelId)?.PanelId
            ?? tabletPanels.FirstOrDefault(panel => panel.PanelId == KnownPanels.Teams)?.PanelId
            ?? tabletPanels.FirstOrDefault()?.PanelId;
        var hasTeams = workPanels.Any(panel => panel.PanelId == KnownPanels.Teams);
        var hasMiddleColumn = workPanels.Any(panel =>
            panel.PanelId is KnownPanels.Suchgebiete or KnownPanels.Ressourcen);
        var hasNotes = workPanels.Any(panel => panel.PanelId == KnownPanels.Notizen);

        var desktopColumnLayout = (hasTeams, hasMiddleColumn, hasNotes) switch
        {
            (true, true, true) => "teams-middle-notes",
            (true, true, false) => "teams-middle",
            (true, false, true) => "teams-notes",
            (false, true, true) => "middle-notes",
            (false, false, false) => "empty",
            _ => "single"
        };

        return new MonitorLayoutState(
            summaryPanels,
            workPanels,
            tabletPanels,
            activeTabletPanelId,
            summaryPanels.Length > 0 && (mobileSummaryRequested || tabletPanels.Length == 0),
            tabletPanels.Length > 1 || (summaryPanels.Length > 0 && tabletPanels.Length > 0),
            desktopColumnLayout);
    }

    public static bool IsSummaryPanel(string panelId) =>
        panelId is KnownPanels.EinsatzInfo or KnownPanels.Vermissten or KnownPanels.Wetter;

    private static int TabletPanelOrder(string panelId) => panelId switch
    {
        KnownPanels.Teams => 0,
        KnownPanels.Notizen => 1,
        KnownPanels.Suchgebiete => 2,
        _ => 3
    };
}
