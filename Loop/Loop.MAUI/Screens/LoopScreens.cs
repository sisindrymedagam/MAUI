using Loop.Core;
using Loop.MAUI.Services;
using Loop.MAUI.Ui;

namespace Loop.MAUI.Screens;

public static class LoopEntry
{
    /// <summary>Loop that has ended stays closed until tomorrow, even after a restart. Otherwise play, or explain there is nothing yet.</summary>
    public static async Task<Screen> ChooseAsync()
    {
        Session session = Ioc.Get<Session>();
        if (session.LoopClosed) return new LoopTimeOverScreen();
        var items = await Playable();
        return items.Count == 0 ? new NoLoopVideosScreen() : new LoopScreen(items);
    }

    public static async Task<List<(LoopRow Item, VideoRow Video)>> Playable()
    {
        Session session = Ioc.Get<Session>();
        return (await Ioc.Get<Store>().LoopFor(session.ChildId)).Where(x => Downloads.IsSaved(x.Video.Id, x.Video.Version)).ToList();
    }
}

// ---- 6 Loop (9 is the same screen while paused) ----

public class LoopScreen : Screen
{
    private readonly PlayerView _player = new(loop: true);
    private readonly Label _title = UI.Text("", 24, Colors.White, bold: true);
    private readonly Label _by = UI.Text("", 16, Colors.White);
    private readonly ContentView _pillHost = new() { HorizontalOptions = LayoutOptions.End, VerticalOptions = LayoutOptions.Start, Margin = new Thickness(0, 24, 16, 0) };
    private List<(LoopRow Item, VideoRow Video)> _items;
    private readonly LoopShuffle _shuffle = new();
    private bool _closing;

    public override AppTab? Tab => AppTab.Loop;

    public LoopScreen(List<(LoopRow Item, VideoRow Video)> items)
    {
        _items = items;
        BackgroundColor = Theme.ChildBg;
        _player.Swiped += async up => await MoveAsync(up);
        _player.Tapped += () => _player.TogglePause();   // tap pauses or plays; paused = screen 9
        _player.PlayingChanged += playing => Ioc.Get<ScreenTimeService>().SetPlaying(Mode.Loop, playing);
        _player.PlayingChanged += _ => RefreshPill();

        VerticalStackLayout text = new() { Spacing = 2, Padding = new Thickness(20, 50, 20, 20), VerticalOptions = LayoutOptions.End, InputTransparent = true,
            Background = new LinearGradientBrush([new GradientStop(Colors.Transparent, 0), new GradientStop(Color.FromArgb("#CC12262B"), 1)], new Point(0, 0), new Point(0, 1)),
            Children = { _title, _by } };
        Content = new Grid { Children = { _player, text, _pillHost } };
    }

    public override async Task OnShownAsync()
    {
        ScreenTimeService time = Ioc.Get<ScreenTimeService>();
        time.LoopClosed += OnClosed;
        time.Changed += RefreshPill;
        RefreshPill();
        await ShowAsync(_shuffle.Next(_items.Select(i => i.Video.Id).ToList()), animate: false, forward: true);
    }

    public override void OnHidden()
    {
        ScreenTimeService time = Ioc.Get<ScreenTimeService>();
        time.LoopClosed -= OnClosed;
        time.Changed -= RefreshPill;
        time.SetPlaying(Mode.Loop, false);
        _player.Release();
    }

    private void RefreshPill() => MainThread.BeginInvokeOnMainThread(() =>
    {
        int left = Ioc.Get<Session>().LoopMinutesLeft;
        // Minutes turn amber at 5 left; otherwise a quiet dark pill
        bool amber = ScreenTimeState.IsAmber(left);
        _pillHost.Content = UI.Pill($"{left} min left", amber ? Theme.LoopAmber : Color.FromArgb("#CC12262B"), amber ? Theme.OnAccent : Colors.White);
    });

    private async void OnClosed()
    {
        if (_closing) return;
        _closing = true;
        _player.StopPlaying();
        await MainThread.InvokeOnMainThreadAsync(async () => await Host.ReplaceAsync(new LoopTimeOverScreen()));   // closes at once
    }

    private async Task MoveAsync(bool up)
    {
        List<int> ids = _items.Select(i => i.Video.Id).ToList();
        int? id = up ? _shuffle.Next(ids) : _shuffle.Previous();
        if (id == null) return;
        await ShowAsync(id, animate: true, forward: up);
    }

    private async Task ShowAsync(int? id, bool animate, bool forward)
    {
        var entry = _items.FirstOrDefault(i => i.Video.Id == id);
        if (entry.Video == null) return;
        string path = Downloads.PathFor(entry.Video.Id, entry.Video.Version);
        void Labels() { _title.Text = entry.Item.Title; _by.Text = string.IsNullOrWhiteSpace(entry.Item.AddedBy) ? "" : "Added by " + entry.Item.AddedBy; }
        if (animate) await _player.SwitchAsync(path, forward, Labels);
        else { Labels(); await _player.LoadAsync(path); }
    }
}

// ---- 10 Loop time over ----

public class LoopTimeOverScreen : ChildScreen
{
    public override AppTab? Tab => AppTab.Loop;

    public LoopTimeOverScreen()
    {
        Session session = Ioc.Get<Session>();
        VerticalStackLayout stack = new() { VerticalOptions = LayoutOptions.Center, Padding = 32, Spacing = 16, Children =
        {
            UI.Text("Loop is finished for today", 30, Theme.ChildText, bold: true, align: TextAlignment.Center),
            UI.Text("See you tomorrow.", 18, Theme.ChildQuiet, align: TextAlignment.Center),
        } };
        // It only offers Learn if Learn still has its own minutes (Loop never uses Learn's)
        if (session.LearnMinutesLeft > 0)
        {
            stack.Children.Add(UI.Text($"You still have {session.LearnMinutesLeft} minutes of Learn.", 17, Theme.LearnMint, bold: true, align: TextAlignment.Center));
            stack.Children.Add(UI.Primary("Go to Learn", Theme.LearnMint, Theme.OnAccent, async () => await Host.ShowTabAsync(AppTab.Learn), 60));
        }
        Content = stack;
    }
}

// ---- 11 No Loop videos yet ----

public class NoLoopVideosScreen : ChildScreen
{
    public override AppTab? Tab => AppTab.Loop;

    public NoLoopVideosScreen()
    {
        Session session = Ioc.Get<Session>();
        VerticalStackLayout stack = new() { VerticalOptions = LayoutOptions.Center, Padding = 32, Spacing = 16, Children =
        {
            UI.Text("No Loop videos yet", 30, Theme.ChildText, bold: true, align: TextAlignment.Center),
            UI.Text("Ask a parent to add some in the portal.", 17, Theme.ChildQuiet, align: TextAlignment.Center),
        } };
        if (session.LearnMinutesLeft > 0)
            stack.Children.Add(UI.Primary("Try Learn", Theme.LearnMint, Theme.OnAccent, async () => await Host.ShowTabAsync(AppTab.Learn), 60));
        Content = stack;
    }
}
