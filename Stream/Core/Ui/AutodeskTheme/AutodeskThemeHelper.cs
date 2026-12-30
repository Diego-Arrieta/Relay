using System.Windows;

namespace Stream.Core.Ui.AutodeskTheme;

public static class AutodeskThemeHelper
{
    private static readonly object s_loadLock = new();

    public static void ApplyTheme(ResourceDictionary targetResources, bool isDarkTheme)
    {
        ArgumentNullException.ThrowIfNull(targetResources);

        ResourceDictionary palette;
        ResourceDictionary icons;
        ResourceDictionary styles;
        lock (s_loadLock)
        {
            palette = isDarkTheme ? new DarkTheme() : new LightTheme();
            icons = new Icons();
            styles = new SharedStyles();
        }

        targetResources.MergedDictionaries.Clear();
        targetResources.MergedDictionaries.Add(palette);
        targetResources.MergedDictionaries.Add(icons);
        targetResources.MergedDictionaries.Add(styles);
    }
}
