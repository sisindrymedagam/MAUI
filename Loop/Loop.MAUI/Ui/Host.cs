using Loop.MAUI.Screens;
using Loop.MAUI.Services;
using Loop.Core;

namespace Loop.MAUI.Ui;

public enum AppTab { Home, Loop, Learn, Settings }

public static class Ioc
{
    public static IServiceProvider Services { get; set; } = null!;
    public static T Get<T>() where T : notnull => Services.GetRequiredService<T>();
}

/// <summary>One screen. Child screens are dark, parent screens are light. The Host swaps them and draws the tab bar.</summary>
public abstract class Screen : ContentView
{
    public Host Host { get; set; } = null!;
    public virtual bool ShowTabs => true;
    public virtual bool ParentTheme => false;
    public virtual AppTab? Tab => null;
    public virtual Task OnShownAsync() => Task.CompletedTask;
    public virtual void OnHidden() { }
    /// <summary>Return true if the screen handled the Back button itself.</summary>
    public virtual bool OnBack() => false;
}

public class Host : ContentPage
{
    private readonly Grid _root = new() { RowDefinitions = { new RowDefinition(GridLength.Star), new RowDefinition(GridLength.Auto) } };
    private readonly ContentView _body = new();
    private readonly Grid _tabBar = new() { ColumnSpacing = 0, HeightRequest = 64 };
    private readonly Border _tabBorder;
    private readonly List<Screen> _stack = [];
    private AppTab _tab = AppTab.Home;

    public Screen? Current => _stack.Count > 0 ? _stack[^1] : null;

    public Host()
    {
        NavigationPage.SetHasNavigationBar(this, false);
        Shell.SetNavBarIsVisible(this, false);
        _tabBorder = new Border { Content = _tabBar, StrokeThickness = 0, Padding = 0 };
        _root.Add(_body, 0, 0);
        _root.Add(_tabBorder, 0, 1);
        Content = _root;
    }

    // ---- navigation ----

    /// <summary>Show a screen as the new root. Nothing stays on the back stack.</summary>
    public async Task ReplaceAsync(Screen screen)
    {
        foreach (Screen s in _stack) s.OnHidden();
        _stack.Clear();
        await ShowAsync(screen);
    }

    public async Task PushAsync(Screen screen)
    {
        Current?.OnHidden();
        await ShowAsync(screen);
    }

    public async Task<bool> PopAsync()
    {
        if (_stack.Count <= 1) return false;
        Current!.OnHidden();
        _stack.RemoveAt(_stack.Count - 1);
        Screen back = _stack[^1];
        Display(back);
        await back.OnShownAsync();
        return true;
    }

    private async Task ShowAsync(Screen screen)
    {
        screen.Host = this;
        _stack.Add(screen);
        Display(screen);
        await screen.OnShownAsync();
    }

    private void Display(Screen s)
    {
        _body.Content = s;
        _root.BackgroundColor = s.ParentTheme ? Theme.ParentBg : Theme.ChildBg;
        _tabBorder.IsVisible = s.ShowTabs;
        if (s.Tab != null) _tab = s.Tab.Value;
        if (s.ShowTabs) BuildTabs(s.ParentTheme);
    }

    public Task ShowTabAsync(AppTab tab) => ShowTabAsync(tab, true);

    private async Task ShowTabAsync(AppTab tab, bool leaving)
    {
        Session session = Ioc.Get<Session>();
        PinService pin = Ioc.Get<PinService>();
        ScreenTimeService time = Ioc.Get<ScreenTimeService>();
        time.StopAll();
        if (tab != AppTab.Settings) pin.Lock_();   // Settings locks again when the child leaves it

        switch (tab)
        {
            case AppTab.Home: await ReplaceAsync(new HomeScreen()); break;
            case AppTab.Loop:
                if (!session.LoopEnabled) { await ReplaceAsync(new HomeScreen()); break; }
                await ReplaceAsync(await LoopEntry.ChooseAsync()); break;
            case AppTab.Learn:
                await ReplaceAsync(time.LearnOut ? new LearnTimeOverScreen() : new LearnScreen()); break;
            case AppTab.Settings: await ReplaceAsync(new PinCheckScreen()); break;
        }
    }

    /// <summary>The Settings tab always opens the PIN check, and locks again whenever the app leaves the screen.</summary>
    public async Task LockSettingsIfOpenAsync()
    {
        PinService pin = Ioc.Get<PinService>();
        bool wasOpen = pin.Unlocked;
        pin.Lock_();
        if (wasOpen && Current?.Tab == AppTab.Settings) await ReplaceAsync(new PinCheckScreen());
    }

    private void BuildTabs(bool parent)
    {
        Session session = Ioc.Get<Session>();
        _tabBorder.BackgroundColor = parent ? Colors.White : Theme.ChildBg;
        _tabBorder.Stroke = new SolidColorBrush(parent ? Theme.ParentLine : Theme.ChildCard);
        _tabBorder.StrokeThickness = 1;
        _tabBar.Children.Clear();
        _tabBar.ColumnDefinitions.Clear();

        List<(AppTab Tab, string Icon, string Label, Color Active)> items =
        [
            (AppTab.Home, Icons.Home, "Home", parent ? Theme.ParentButton : Theme.ChildText),
            (AppTab.Loop, Icons.Loop, "Loop", Theme.LoopAmber),
            (AppTab.Learn, Icons.Book, "Learn", parent ? Theme.ParentButton : Theme.LearnMint),
            (AppTab.Settings, Icons.Sliders, "Settings", parent ? Theme.ParentButton : Theme.ChildText),
        ];
        // Loop Off hides its tab
        if (!session.LoopEnabled) items.RemoveAll(i => i.Tab == AppTab.Loop);

        for (int i = 0; i < items.Count; i++)
        {
            var item = items[i];
            bool active = item.Tab == _tab;
            Color color = active ? item.Active : (parent ? Theme.ParentQuiet : Theme.ChildQuiet);
            VerticalStackLayout cell = new()
            {
                Spacing = 2, VerticalOptions = LayoutOptions.Center, HorizontalOptions = LayoutOptions.Center,
                Children = { UI.Icon(item.Icon, color, 26), UI.Text(item.Label, 14, color, bold: active, align: TextAlignment.Center) },
                MinimumHeightRequest = 48,
            };
            AppTab target = item.Tab;
            Grid wrapper = new() { Children = { cell } };
            wrapper.GestureRecognizers.Add(new TapGestureRecognizer { Command = new Command(async () => await ShowTabAsync(target)) });
            _tabBar.ColumnDefinitions.Add(new ColumnDefinition(GridLength.Star));
            _tabBar.Add(wrapper, i, 0);
        }
    }

    public void RefreshTabs() { if (Current is { ShowTabs: true } c) BuildTabs(c.ParentTheme); }

    protected override bool OnBackButtonPressed()
    {
        Screen? cur = Current;
        if (cur != null && cur.OnBack()) return true;
        if (_stack.Count > 1)
        {
            MainThread.BeginInvokeOnMainThread(async () => await PopAsync());
            return true;
        }
        if (_tab != AppTab.Home)
        {
            MainThread.BeginInvokeOnMainThread(async () => await ShowTabAsync(AppTab.Home));
            return true;
        }
        return false;   // on Home, Back leaves the app as usual
    }
}
