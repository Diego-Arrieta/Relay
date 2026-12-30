using Stream.Core.Models;

namespace Stream.Ribbon;

public abstract record PlannedRibbonItem;

public sealed record PlannedLargeButton(StreamButton Button) : PlannedRibbonItem;

public sealed record PlannedButtonStack(IReadOnlyList<StreamButton> Buttons) : PlannedRibbonItem;

public sealed record PlannedUserPanel(string Id, string Title, IReadOnlyList<PlannedRibbonItem> Items);

/// <summary>
/// Pure ribbon layout planner.
/// Packs consecutive Standard buttons into balanced 2- or 3-row stacks without leaving
/// orphan 1-button stacks when 2 or more consecutive Standard buttons exist.
/// </summary>
public static class RibbonLayoutPlanner
{
    public static IReadOnlyList<int> ComputeStackSizes(int count)
    {
        if (count < 0)
            throw new ArgumentOutOfRangeException(nameof(count), count, "Count cannot be negative.");

        var sizes = new List<int>();
        int remaining = count;
        while (remaining > 0)
        {
            if (remaining == 4)
            {
                sizes.Add(2);
                remaining -= 2;
            }
            else
            {
                int take = Math.Min(3, remaining);
                sizes.Add(take);
                remaining -= take;
            }
        }

        return sizes;
    }

    public static string FormatSingleLineText(string text)
    {
        if (string.IsNullOrWhiteSpace(text))
            return string.Empty;

        string normalized = text.Replace("\r\n", " ").Replace('\n', ' ').Replace('\r', ' ');
        return string.Join(" ", normalized.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
    }

    public static IReadOnlyList<PlannedUserPanel> PlanProfile(StreamProfile profile)
    {
        ArgumentNullException.ThrowIfNull(profile);

        var result = new List<PlannedUserPanel>();

        foreach (StreamPanel panel in profile.Panels.Where(p => p.IsVisible).OrderBy(p => p.Order))
        {
            var items = new List<PlannedRibbonItem>();
            var smallBuffer = new List<StreamButton>();

            void FlushBuffer()
            {
                if (smallBuffer.Count == 0)
                    return;

                int index = 0;
                foreach (int size in ComputeStackSizes(smallBuffer.Count))
                {
                    var chunk = new StreamButton[size];
                    for (int i = 0; i < size; i++)
                        chunk[i] = smallBuffer[index++];

                    items.Add(new PlannedButtonStack(chunk));
                }

                smallBuffer.Clear();
            }

            foreach (StreamButton button in panel.Buttons.Where(b => b.IsEnabled))
            {
                if (button.Size == StreamButtonSize.Standard)
                {
                    smallBuffer.Add(button);
                }
                else
                {
                    FlushBuffer();
                    items.Add(new PlannedLargeButton(button));
                }
            }

            FlushBuffer();

            if (items.Count > 0)
                result.Add(new PlannedUserPanel(panel.Id, panel.Title, items));
        }

        return result;
    }
}
