using Loop.Core;
using Loop.MAUI.Services;
using Loop.MAUI.Ui;
using Microsoft.Maui.Controls.Shapes;

namespace Loop.MAUI.Screens;

/// <summary>
/// The lesson player: screens 14 (step), 15 (step finished), 16 (lesson made) and 18 (step for ages 3–4).
/// Learn rules: the video stops on its last frame, steps are fixed, progress is saved after each step.
/// </summary>
public class LessonScreen : Screen
{
    private readonly LessonInfo _lesson;
    private readonly bool _little;
    private readonly bool _older;
    private readonly PlayerView _player = new(loop: false);
    private readonly Grid _root = new();
    private readonly HorizontalStackLayout _bars = new() { Spacing = 6, HeightRequest = 6 };
    private readonly Label _stepLabel = UI.Text("", 15, Theme.LearnMint, bold: true);
    private readonly Label _say;
    private readonly Label _tip = UI.Text("", 15, Theme.ChildQuiet);
    private readonly Label _aloud = UI.Text("Reading aloud…", 14, Theme.ChildQuiet);
    private readonly VerticalStackLayout _actions = new() { Spacing = 14, HorizontalOptions = LayoutOptions.End, VerticalOptions = LayoutOptions.End, Margin = new Thickness(0, 0, 14, 150) };
    private readonly ContentView _pillHost = new() { HorizontalOptions = LayoutOptions.End };
    private readonly ContentView _overlay = new() { IsVisible = false };
    private List<StepInfo> _steps = [];
    private Dictionary<int, VideoRow> _videos = [];
    private int _step;                  // 1-based
    private bool _slow;
    private bool _stepEnded;
    private bool _timeRanOut;
    private bool _speaking;
    private CancellationTokenSource? _speech;
    private readonly int _startStep;

    public override bool ShowTabs => false;
    public override AppTab? Tab => AppTab.Learn;

    public LessonScreen(LessonInfo lesson, int startStep)
    {
        _lesson = lesson;
        _startStep = Math.Max(1, startStep);
        string age = Ioc.Get<Session>().AgeGroup;
        _little = age == Age.Little;
        _older = age == Age.Older;
        _say = UI.Text("", _little ? 28 : 22, Colors.White, bold: true);

        BackgroundColor = Theme.ChildBg;
        _player.CanSwipe = true;
        _player.Swiped += async up => await MoveAsync(up ? _step + 1 : _step - 1, userSwipe: true);
        _player.Tapped += () => { if (!_overlay.IsVisible) _player.TogglePause(); };
        _player.Ended += () => OnStepEnded();
        _player.PlayingChanged += playing => Ioc.Get<ScreenTimeService>().SetPlaying(Mode.Learn, playing && !_overlay.IsVisible);

        // top: progress bars, close, minutes
        Grid top = new() { Padding = new Thickness(14, 18, 14, 0), VerticalOptions = LayoutOptions.Start, RowSpacing = 10,
            RowDefinitions = { new RowDefinition(GridLength.Auto), new RowDefinition(GridLength.Auto) } };
        top.Add(_bars, 0, 0);
        Grid bar = new() { ColumnDefinitions = { new ColumnDefinition(GridLength.Auto), new ColumnDefinition(GridLength.Star) } };
        Border close = new() { BackgroundColor = Color.FromArgb("#CC12262B"), WidthRequest = 48, HeightRequest = 48, StrokeThickness = 0, StrokeShape = new RoundRectangle { CornerRadius = 24 }, Content = UI.Icon(Icons.Close, Colors.White, 24) };
        close.GestureRecognizers.Add(new TapGestureRecognizer { Command = new Command(async () => await LeaveAsync()) });
        bar.Add(close, 0, 0);
        bar.Add(_pillHost, 1, 0);
        top.Add(bar, 0, 1);

        // right side buttons
        _actions.Children.Add(UI.RoundAction(Icons.Replay, "Replay", () => _player.Replay()));
        if (_little) _actions.Children.Add(UI.RoundAction(Icons.Volume, "Listen", () => _ = SpeakAsync()));
        else
        {
            _actions.Children.Add(UI.RoundAction(Icons.Clock, "Slower", ToggleSlow));
            _actions.Children.Add(UI.RoundAction(Icons.List, "Need", ShowNeed));
        }

        // bottom text
        VerticalStackLayout text = new() { Spacing = 4, Padding = new Thickness(20, 40, 20, 28), VerticalOptions = LayoutOptions.End, InputTransparent = true,
            Background = new LinearGradientBrush([new GradientStop(Colors.Transparent, 0), new GradientStop(Color.FromArgb("#E612262B"), 0.5f)], new Point(0, 0), new Point(0, 1)),
            Children = { _stepLabel, _say } };
        if (_older) text.Children.Add(_tip);
        if (_little) text.Children.Add(_aloud);

        _root.Children.Add(_player);
        _root.Children.Add(text);
        _root.Children.Add(top);
        _root.Children.Add(_actions);
        _root.Children.Add(_overlay);
        Content = _root;
    }

    public override async Task OnShownAsync()
    {
        _steps = await Ioc.Get<Store>().StepsAsync(_lesson.Id);
        _videos = (await Ioc.Get<Store>().VideosAsync()).ToDictionary(v => v.Id);
        Ioc.Get<ScreenTimeService>().LearnRanOut += OnLearnRanOut;
        Ioc.Get<ScreenTimeService>().Changed += RefreshPill;
        RefreshPill();
        await ShowStepAsync(Math.Clamp(_startStep, 1, _steps.Count), animate: false, forward: true);
    }

    public override void OnHidden()
    {
        ScreenTimeService time = Ioc.Get<ScreenTimeService>();
        time.LearnRanOut -= OnLearnRanOut;
        time.Changed -= RefreshPill;
        time.SetPlaying(Mode.Learn, false);
        _speech?.Cancel();
        _player.Release();
    }

    private void RefreshPill() => MainThread.BeginInvokeOnMainThread(() =>
    {
        int left = Ioc.Get<Session>().LearnMinutesLeft;
        _pillHost.Content = UI.Pill($"{left} min left", Color.FromArgb("#CC12262B"), ScreenTimeState.IsAmber(left) ? Theme.LoopAmber : Colors.White);
    });

    private void OnLearnRanOut() => _timeRanOut = true;   // finish the current step, save it, then show screen 17

    private async Task ShowStepAsync(int step, bool animate, bool forward)
    {
        _step = step;
        _stepEnded = false;
        _overlay.IsVisible = false;
        StepInfo info = _steps[step - 1];
        VideoRow? v = _videos.GetValueOrDefault(info.VideoId);
        if (v == null || !Downloads.IsSaved(v.Id, v.Version)) { await LeaveAsync(); return; }
        string path = Downloads.PathFor(v.Id, v.Version);

        BuildBars();
        _stepLabel.Text = LessonRules.StepLabel(step, _steps.Count);
        _say.Text = info.Say;
        _tip.Text = _older && !string.IsNullOrWhiteSpace(info.Tip) ? "Tip: " + info.Tip : "";
        _slow = false;
        _player.Speed = 1;

        if (animate) await _player.SwitchAsync(path, forward);
        else await _player.LoadAsync(path);
        if (_little) _ = SpeakAsync();   // ages 3–4: read each step aloud
    }

    private void BuildBars()
    {
        _bars.Children.Clear();
        for (int i = 1; i <= _steps.Count; i++)
        {
            _bars.Children.Add(new Border
            {
                HeightRequest = 6, WidthRequest = Math.Max(30, (DeviceDisplay.MainDisplayInfo.Width / DeviceDisplay.MainDisplayInfo.Density - 28 - 6 * (_steps.Count - 1)) / _steps.Count),
                StrokeThickness = 0, StrokeShape = new RoundRectangle { CornerRadius = 3 },
                BackgroundColor = i < _step ? Colors.White : i == _step ? Color.FromArgb("#CCFFFFFF") : Color.FromArgb("#66FFFFFF"),
            });
        }
    }

    private async Task MoveAsync(int target, bool userSwipe)
    {
        if (target < 1 || target > _steps.Count || target == _step) return;   // steps are fixed: no wrapping
        _speech?.Cancel();
        await ShowStepAsync(target, animate: true, forward: target > _step);
    }

    private void ToggleSlow()
    {
        _slow = !_slow;
        _player.Speed = _slow ? 0.5 : 1;
    }

    private void ShowNeed()
    {
        // The materials show without leaving the video
        Border card = UI.Card(new VerticalStackLayout { Spacing = 10, Children =
        {
            UI.Text("You need", 22, Theme.ChildText, bold: true),
            UI.Text(string.IsNullOrWhiteSpace(_lesson.Materials) ? "Nothing special." : _lesson.Materials, 17, Theme.ChildQuiet),
            UI.Quiet("Close", Theme.LearnMint, Theme.OnAccent, () => _overlay.IsVisible = false),
        } }, Theme.ChildBg, 20, new Thickness(22));
        card.VerticalOptions = LayoutOptions.End; card.Margin = new Thickness(16, 0, 16, 110);
        _overlay.Content = card; _overlay.IsVisible = true;
    }

    private async Task SpeakAsync()
    {
        _speech?.Cancel();
        _speech = new CancellationTokenSource();
        try
        {
            _speaking = true; _aloud.IsVisible = true;
            await TextToSpeech.Default.SpeakAsync(_say.Text, cancelToken: _speech.Token);
        }
        catch (Exception) { }   // no voice installed or cancelled: the text is still on screen
        finally { _speaking = false; _aloud.IsVisible = false; }
    }

    // ---- 15 Step finished ----

    private async void OnStepEnded()
    {
        if (_stepEnded) return;
        _stepEnded = true;
        Ioc.Get<ScreenTimeService>().SetPlaying(Mode.Learn, false);
        bool last = _step >= _steps.Count;
        Store store = Ioc.Get<Store>();
        await store.SaveProgressAsync(_lesson.Id, _step, finished: last);   // saved after every step

        if (last) { await ShowMadeAsync(); return; }
        if (_timeRanOut || Ioc.Get<ScreenTimeService>().LearnOut)
        {
            await Host.ReplaceAsync(new LearnTimeOverScreen());   // 17: the step is saved for tomorrow
            return;
        }

        _player.DimForCard();
        Border card = UI.Card(new VerticalStackLayout { Spacing = 12, Children =
        {
            UI.Text("Is this step done?", 24, Theme.ChildText, bold: true, align: TextAlignment.Center),
            UI.Primary("Next step", Theme.LearnMint, Theme.OnAccent, async () => { _overlay.IsVisible = false; await MoveAsync(_step + 1, false); }, 60),
            UI.Outline("Replay", Theme.ChildText, Theme.ChildText, () => { _overlay.IsVisible = false; _stepEnded = false; _player.Replay(); }, 52),
            UI.LinkText("I'm stuck", Theme.ChildText, async () => await Application.Current!.Windows[0].Page!.DisplayAlertAsync("Ask for help", "Show this step to a grown-up.", "OK")),
        } }, Theme.ChildBg, 24, new Thickness(22));
        card.VerticalOptions = LayoutOptions.Center; card.Margin = new Thickness(24, 0);
        _overlay.Content = card; _overlay.IsVisible = true;
    }

    // ---- 16 Lesson made ----

    private async Task ShowMadeAsync()
    {
        await Host.ReplaceAsync(new LessonMadeScreen(_lesson));
    }

    private async Task LeaveAsync()
    {
        _speech?.Cancel();
        if (!await Host.PopAsync()) await Host.ShowTabAsync(AppTab.Home);
    }

    public override bool OnBack()
    {
        if (_overlay.IsVisible) { _overlay.IsVisible = false; return true; }
        return false;
    }
}

// ---- 16 Lesson made ----

public class LessonMadeScreen : ChildScreen
{
    public override bool ShowTabs => false;
    public override AppTab? Tab => AppTab.Learn;

    public LessonMadeScreen(LessonInfo lesson)
    {
        VerticalStackLayout stack = new() { Spacing = 14, Padding = new Thickness(24, 56, 24, 24), VerticalOptions = LayoutOptions.Fill };
        stack.Children.Add(ChapterStyle.Hero(Theme.LearnMint, Icons.Check, 230));
        stack.Children.Add(UI.Text("You made it!", 32, Theme.ChildText, bold: true));
        stack.Children.Add(UI.Text(lesson.Name, 19, Theme.LearnMint, bold: true));
        stack.Children.Add(UI.Text("Show it to someone. Then see what you think.", 17, Theme.ChildQuiet));

        Grid page = new() { RowDefinitions = { new RowDefinition(GridLength.Star), new RowDefinition(GridLength.Auto) } };
        page.Add(UI.Scroll(stack), 0, 0);
        VerticalStackLayout buttons = new() { Spacing = 10, Padding = new Thickness(24, 8, 24, 24), Children =
        {
            UI.Primary("Done", Theme.LearnMint, Theme.OnAccent, async () => await Host.ShowTabAsync(AppTab.Home), 60),
            UI.Outline("Make it again", Theme.ChildText, Theme.ChildText, async () =>
            {
                await Ioc.Get<Store>().SaveProgressAsync(lesson.Id, 0, finished: false);
                await Host.ReplaceAsync(new HomeScreen());
                await LessonStart.RunAsync(Host, lesson, 1);
            }, 52),
        } };
        page.Add(buttons, 0, 1);
        Content = page;
    }
}
