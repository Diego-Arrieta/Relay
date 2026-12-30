namespace Stream.Core.Ui.AutodeskTheme;

public interface IAutodeskThemeService : IDisposable
{
    bool IsDarkTheme { get; }
    event EventHandler<bool>? ThemeChanged;
    void Initialize();
}
