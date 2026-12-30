using Stream.Core.Models;
using Stream.Ribbon;
using Xunit;

namespace Stream.Core.Tests;

public sealed class RibbonLayoutPlannerTests
{
    [Theory]
    [InlineData(0, new int[] { })]
    [InlineData(1, new[] { 1 })]
    [InlineData(2, new[] { 2 })]
    [InlineData(3, new[] { 3 })]
    [InlineData(4, new[] { 2, 2 })]
    [InlineData(5, new[] { 3, 2 })]
    [InlineData(6, new[] { 3, 3 })]
    [InlineData(7, new[] { 3, 2, 2 })]
    public void ComputeStackSizes_BalancesWithoutOrphans(int count, int[] expected)
    {
        IReadOnlyList<int> actual = RibbonLayoutPlanner.ComputeStackSizes(count);
        Assert.Equal(expected, actual);
    }

    [Fact]
    public void FormatSingleLineText_CollapsesNewlinesAndSpaces()
    {
        string result = RibbonLayoutPlanner.FormatSingleLineText("Export  Corridor\r\n  Report\nData");
        Assert.Equal("Export Corridor Report Data", result);
    }

    [Fact]
    public void PlanProfile_GroupsConsecutiveStandardButtonsAndFiltersHidden()
    {
        var profile = new StreamProfile
        {
            Name = "Test",
            Panels =
            [
                new StreamPanel
                {
                    Title = "Visible",
                    Order = 0,
                    IsVisible = true,
                    Buttons =
                    [
                        new StreamButton { Title = "Big", Size = StreamButtonSize.Large },
                        new StreamButton { Title = "S1", Size = StreamButtonSize.Standard },
                        new StreamButton { Title = "S2", Size = StreamButtonSize.Standard },
                        new StreamButton { Title = "S3", Size = StreamButtonSize.Standard },
                        new StreamButton { Title = "S4", Size = StreamButtonSize.Standard },
                        new StreamButton { Title = "Hidden", Size = StreamButtonSize.Large, IsEnabled = false },
                    ],
                },
                new StreamPanel
                {
                    Title = "HiddenPanel",
                    Order = 1,
                    IsVisible = false,
                    Buttons = [new StreamButton { Title = "X", Size = StreamButtonSize.Large }],
                },
            ],
        };

        IReadOnlyList<PlannedUserPanel> planned = RibbonLayoutPlanner.PlanProfile(profile);
        Assert.Single(planned);
        Assert.Equal("Visible", planned[0].Title);
        Assert.Equal(3, planned[0].Items.Count);
        Assert.IsType<PlannedLargeButton>(planned[0].Items[0]);
        Assert.Equal(2, Assert.IsType<PlannedButtonStack>(planned[0].Items[1]).Buttons.Count);
        Assert.Equal(2, Assert.IsType<PlannedButtonStack>(planned[0].Items[2]).Buttons.Count);
    }
}
