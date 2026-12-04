using CommunityToolkit.Mvvm.ComponentModel;

namespace MixonTweaks.ViewModels;

/// <summary>A page of the main window.</summary>
public abstract partial class PageViewModel : ObservableObject
{
    private bool _loaded;

    protected PageViewModel(IShellHost host, string key, string title, string glyph, string subtitle, string section)
    {
        Host = host;
        Key = key;
        Title = title;
        Glyph = glyph;
        Subtitle = subtitle;
        Section = section;
    }

    public IShellHost Host { get; }

    public string Key { get; }

    public string Title { get; }

    public string Glyph { get; }

    public string Subtitle { get; }

    /// <summary>Sidebar section header.</summary>
    public string Section { get; }

    /// <summary>Hidden pages are not listed in the sidebar (e.g. Laptop on a desktop PC).</summary>
    public bool IsVisible { get; init; } = true;

    /// <summary>Called every time the page is shown. The first call runs <see cref="LoadAsync"/>.</summary>
    public async Task OnNavigatedToAsync()
    {
        if (_loaded)
        {
            return;
        }

        _loaded = true;
        await LoadAsync().ConfigureAwait(true);
    }

    protected virtual Task LoadAsync() => Task.CompletedTask;
}
