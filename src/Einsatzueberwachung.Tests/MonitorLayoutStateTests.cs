using Einsatzueberwachung.Domain.Models;
using Einsatzueberwachung.Server.Components.Monitor;

namespace Einsatzueberwachung.Tests;

public class MonitorLayoutStateTests
{
    private static readonly string[] WorkPanelIds =
    [
        KnownPanels.Teams,
        KnownPanels.Suchgebiete,
        KnownPanels.Notizen,
        KnownPanels.Ressourcen
    ];

    public static IEnumerable<object[]> WorkPanelCombinations()
    {
        for (var mask = 1; mask < 1 << WorkPanelIds.Length; mask++)
        {
            foreach (var resourcesEnabled in new[] { false, true })
            foreach (var hasSummary in new[] { false, true })
            foreach (var mobileSummaryRequested in new[] { false, true })
            {
                yield return [mask, resourcesEnabled, hasSummary, mobileSummaryRequested];
            }
        }
    }

    [Theory]
    [MemberData(nameof(WorkPanelCombinations))]
    public void Create_ResolvesEveryWorkPanelCombination(
        int mask,
        bool resourcesEnabled,
        bool hasSummary,
        bool mobileSummaryRequested)
    {
        var layout = CreateLayout(mask, hasSummary);
        var state = MonitorLayoutState.Create(
            layout,
            resourcesEnabled,
            KnownPanels.Notizen,
            mobileSummaryRequested);
        var expectedWorkIds = WorkPanelIds
            .Where((_, index) => (mask & (1 << index)) != 0)
            .Where(id => id != KnownPanels.Ressourcen || resourcesEnabled)
            .ToArray();
        var hasTeams = expectedWorkIds.Contains(KnownPanels.Teams);
        var hasSearchAreas = expectedWorkIds.Contains(KnownPanels.Suchgebiete);
        var hasNotes = expectedWorkIds.Contains(KnownPanels.Notizen);
        var hasResources = expectedWorkIds.Contains(KnownPanels.Ressourcen);
        var hasMiddleColumn = hasSearchAreas || hasResources;

        Assert.Equal(hasSummary, state.HasSummary);
        Assert.Equal(hasSummary ? 1 : 0, state.SummaryPanels.Count);
        Assert.Equal(expectedWorkIds.OrderBy(TabletOrder), state.WorkPanels.Select(panel => panel.PanelId).OrderBy(TabletOrder));
        Assert.Equal(expectedWorkIds.OrderBy(TabletOrder), state.TabletPanels.Select(panel => panel.PanelId));
        Assert.Equal(hasTeams, state.HasTeams);
        Assert.Equal(hasSearchAreas, state.HasSearchAreas);
        Assert.Equal(hasResources, state.HasResources);
        Assert.Equal(hasNotes, state.HasNotes);
        Assert.Equal(hasMiddleColumn, state.HasMiddleColumn);
        Assert.Equal(expectedWorkIds.Length > 1 || (hasSummary && expectedWorkIds.Length > 0), state.ShowTabletTabs);
        Assert.Equal(hasSummary && (mobileSummaryRequested || expectedWorkIds.Length == 0), state.MobileSummaryActive);
        Assert.Equal(
            ExpectedDesktopLayout(hasTeams, hasMiddleColumn, hasNotes),
            state.DesktopColumnLayout);
        Assert.Equal(
            expectedWorkIds.Contains(KnownPanels.Notizen)
                ? KnownPanels.Notizen
                : expectedWorkIds.FirstOrDefault(id => id == KnownPanels.Teams)
                    ?? expectedWorkIds.OrderBy(TabletOrder).FirstOrDefault(),
            state.ActiveTabletPanelId);
    }

    [Fact]
    public void Create_EmptyLayoutHasNoActivePanelOrTabs()
    {
        var state = MonitorLayoutState.Create([], true, "stale-panel", false);

        Assert.Empty(state.SummaryPanels);
        Assert.Empty(state.WorkPanels);
        Assert.Empty(state.TabletPanels);
        Assert.Null(state.ActiveTabletPanelId);
        Assert.False(state.HasSummary);
        Assert.False(state.ShowTabletTabs);
        Assert.False(state.MobileSummaryActive);
        Assert.Equal("empty", state.DesktopColumnLayout);
    }

    [Fact]
    public void Create_UsesTeamsThenFirstAvailablePanelWhenSelectionIsStale()
    {
        var layout = CreateLayout(
            mask: (1 << 0) | (1 << 1) | (1 << 2),
            hasSummary: false);

        var state = MonitorLayoutState.Create(layout, true, "hidden-panel", false);

        Assert.Equal(KnownPanels.Teams, state.ActiveTabletPanelId);
    }

    private static List<DashboardPanelConfig> CreateLayout(int mask, bool hasSummary)
    {
        var layout = new List<DashboardPanelConfig>
        {
            new() { PanelId = KnownPanels.EinsatzInfo, IsVisible = hasSummary },
            new() { PanelId = KnownPanels.Vermissten, IsVisible = false },
            new() { PanelId = KnownPanels.Wetter, IsVisible = false }
        };

        layout.AddRange(WorkPanelIds.Select((panelId, index) => new DashboardPanelConfig
        {
            PanelId = panelId,
            IsVisible = (mask & (1 << index)) != 0
        }));

        return layout;
    }

    private static int TabletOrder(string panelId) => panelId switch
    {
        KnownPanels.Teams => 0,
        KnownPanels.Notizen => 1,
        KnownPanels.Suchgebiete => 2,
        _ => 3
    };

    private static string ExpectedDesktopLayout(bool hasTeams, bool hasMiddle, bool hasNotes) =>
        (hasTeams, hasMiddle, hasNotes) switch
        {
            (true, true, true) => "teams-middle-notes",
            (true, true, false) => "teams-middle",
            (true, false, true) => "teams-notes",
            (false, true, true) => "middle-notes",
            (false, false, false) => "empty",
            _ => "single"
        };
}
