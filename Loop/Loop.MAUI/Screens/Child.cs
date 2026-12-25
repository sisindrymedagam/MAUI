using Loop.Core;
using Loop.MAUI.Services;
using Loop.MAUI.Ui;
using Microsoft.Maui.Controls.Shapes;

namespace Loop.MAUI.Screens;

public static class ChapterStyle
{
    public static (Color Color, string Icon) For(string name, int index)
    {
        Color color = Theme.ChapterColors[Math.Abs(index) % Theme.ChapterColors.Length];
        string icon = name.ToLowerInvariant() switch
        {
            "paper" => Icons.Paper,
            "drawing" => Icons.Pencil,
            "growing" => Icons.Sprout,
            "useful" => Icons.Shirt,
            _ => Icons.Book
        };
        return (color, icon);
    }

    public static Border Hero(Color color, string icon, double height = 200) => new()
    {
        BackgroundColor = color, HeightRequest = height, StrokeThickness = 0, StrokeShape = new RoundRectangle { CornerRadius = 20 },
        Content = UI.Icon(icon, Theme.OnAccent, 72, 2.5),
    };
}

/// <summary>Dark child screens with the same padding and minutes pill.</summary>
public abstract class ChildScreen : Screen
{
    protected static Label Heading(string t) => UI.Text(t, 34, Theme.ChildText, bold: true);
    protected static Label Quiet(string t) => UI.Text(t, 16, Theme.ChildQuiet);

    protected static View MinutesPill(int minutes)
    {
        bool amber = ScreenTimeState.IsAmber(minutes);
        return UI.Pill($"{minutes} min left", Color.FromArgb("#2A454B"), amber ? Theme.LoopAmber : Theme.ChildText);
    }

    protected static View BackRow(string text, Action onTap)
    {
        HorizontalStackLayout row = new() { Spacing = 4, Padding = new Thickness(0, 4, 0, 8), Children = { UI.Icon(Icons.ChevronLeft, Theme.ChildText, 22), UI.Text(text, 17, Theme.ChildText, bold: true) } };
        row.GestureRecognizers.Add(new TapGestureRecognizer { Command = new Command(onTap) });
        return row;
    }
}

// ---- 5 Home ----

public class HomeScreen : ChildScreen
{
    public override AppTab? Tab => AppTab.Home;
    private readonly VerticalStackLayout _stack = new() { Spacing = 14, Padding = new Thickness(24, 40, 24, 16) };

    public HomeScreen() { Content = UI.Scroll(_stack); }

    public override async Task OnShownAsync()
    {
        Session session = Ioc.Get<Session>();
        Store store = Ioc.Get<Store>();
        _stack.Children.Clear();
        _stack.Children.Add(Heading($"Hi, {session.ChildName}"));
        _stack.Children.Add(Quiet("What do you want to do?"));

        // An unfinished lesson comes first, with Carry on
        List<LessonInfo> lessons = LessonRules.ForAge(await store.LessonsAsync(), session.AgeGroup).ToList();
        var progress = (await store.ProgressAsync()).Select(p => (p.LessonId, p.LastStep, p.Finished, p.UpdatedUtc));
        var unfinished = LessonRules.Unfinished(progress, id => lessons.FirstOrDefault(l => l.Id == id)?.StepVideoIds.Length ?? 0);
        LessonInfo? carry = unfinished == null ? null : lessons.FirstOrDefault(l => l.Id == unfinished.Value.LessonId);
        List<ChapterRow> chapters = await store.ChaptersAsync();

        if (carry != null && !Ioc.Get<ScreenTimeService>().LearnOut)
        {
            int idx = chapters.FindIndex(c => c.Id == carry.ChapterId);
            (Color color, string icon) = ChapterStyle.For(idx >= 0 ? chapters[idx].Name : "", idx);
            int stopped = unfinished!.Value.LastStep;
            LessonInfo lesson = carry;
            _stack.Children.Add(UI.Card(new VerticalStackLayout { Spacing = 8, Children =
            {
                ChapterStyle.Hero(color, icon, 150),
                UI.Text(lesson.Name, 22, Theme.ChildText, bold: true),
                UI.Text($"You stopped at step {stopped + 1} of {lesson.StepVideoIds.Length}", 15, Theme.ChildQuiet),
                UI.Primary("Carry on", Theme.LearnMint, Theme.OnAccent, async () => await StartAsync(lesson, stopped + 1), 60),
            } }, Theme.ChildCard, 20, new Thickness(12, 12, 12, 14)));
        }

        HorizontalStackLayout cards = new() { Spacing = 12 };
        Grid row = new() { ColumnSpacing = 12 };
        row.ColumnDefinitions.Add(new ColumnDefinition(GridLength.Star));
        if (session.LoopEnabled) row.ColumnDefinitions.Add(new ColumnDefinition(GridLength.Star));
        row.Add(ModeCard("Learn", Theme.LearnMint, Icons.Book, session.LearnMinutesLeft == 0 ? "Back tomorrow" : $"{session.LearnMinutesLeft} min left", async () => await Host.ShowTabAsync(AppTab.Learn)), 0, 0);
        if (session.LoopEnabled)
            row.Add(ModeCard("Loop", Theme.LoopAmber, Icons.Loop, session.LoopClosed ? "Back tomorrow" : $"{session.LoopMinutesLeft} min left", async () => await Host.ShowTabAsync(AppTab.Loop)), 1, 0);
        _stack.Children.Add(row);

        string? note = Prefs.Get(Keys.SyncFailedNote);
        if (note == nameof(SyncStatus.SignInRequired)) _stack.Children.Add(UI.Text(Messages.SessionExpired, 15, Theme.ChildQuiet));
        else if (note != null) _stack.Children.Add(UI.Text(Messages.UpdateFailed, 15, Theme.ChildQuiet));

        // Check for new things in the background; never blocks the child
        _ = BackgroundSyncAsync();
    }

    private async Task BackgroundSyncAsync()
    {
        SyncEngine sync = Ioc.Get<SyncEngine>();
        if (sync.LastSyncUtc is { } last && DateTime.UtcNow - last < TimeSpan.FromMinutes(10)) return;
        await sync.SyncAsync();
    }

    private static View ModeCard(string name, Color accent, string icon, string sub, Func<Task> go)
    {
        Border card = UI.Card(new VerticalStackLayout { Spacing = 6, Children =
        {
            UI.Icon(icon, accent, 32),
            UI.Text(name, 22, accent, bold: true),
            UI.Text(sub, 15, Theme.ChildText, bold: true),
        } }, Theme.ChildCard, 18, new Thickness(16, 18));
        card.MinimumHeightRequest = 120;
        card.GestureRecognizers.Add(new TapGestureRecognizer { Command = new Command(async () => await go()) });
        return card;
    }

    private async Task StartAsync(LessonInfo lesson, int step) => await LessonStart.RunAsync(Host, lesson, step);
}

public static class LessonStart
{
    /// <summary>Opens the lesson player, but only if every step is saved on this phone and Learn has minutes.</summary>
    public static async Task RunAsync(Host host, LessonInfo lesson, int startStep)
    {
        if (Ioc.Get<ScreenTimeService>().LearnOut) { await host.ReplaceAsync(new LearnTimeOverScreen()); return; }
        Store store = Ioc.Get<Store>();
        Dictionary<int, VideoRow> videos = (await store.VideosAsync()).ToDictionary(v => v.Id);
        if (!LessonRules.CanStart(lesson, id => videos.TryGetValue(id, out VideoRow? v) && Downloads.IsSaved(v.Id, v.Version)))
        {
            await Application.Current!.Windows[0].Page!.DisplayAlertAsync("Still getting ready", "This lesson isn't saved on the phone yet. Ask a parent to check for updates in Settings.", "OK");
            return;
        }
        await host.PushAsync(new LessonScreen(lesson, startStep));
    }
}

// ---- 7 Learn ----

public class LearnScreen : ChildScreen
{
    public override AppTab? Tab => AppTab.Learn;
    private readonly VerticalStackLayout _stack = new() { Spacing = 14, Padding = new Thickness(24, 40, 24, 16) };

    public LearnScreen() { Content = UI.Scroll(_stack); }

    public override async Task OnShownAsync()
    {
        Session session = Ioc.Get<Session>();
        Store store = Ioc.Get<Store>();
        _stack.Children.Clear();
        Grid head = new() { ColumnDefinitions = { new ColumnDefinition(GridLength.Star), new ColumnDefinition(GridLength.Auto) } };
        head.Add(Heading("Learn"), 0, 0);
        head.Add(MinutesPill(session.LearnMinutesLeft), 1, 0);
        _stack.Children.Add(head);
        _stack.Children.Add(Quiet("Pick a chapter."));

        List<LessonInfo> lessons = LessonRules.ForAge(await store.LessonsAsync(), session.AgeGroup).ToList();
        List<ChapterRow> chapters = (await store.ChaptersAsync()).Where(c => lessons.Any(l => l.ChapterId == c.Id)).ToList();
        if (chapters.Count == 0)
        {
            _stack.Children.Add(UI.Text("Your lessons are getting ready. Ask a parent to check for updates in Settings.", 16, Theme.ChildQuiet));
            return;
        }
        Grid grid = new() { ColumnSpacing = 12, RowSpacing = 12 };
        grid.ColumnDefinitions.Add(new ColumnDefinition(GridLength.Star));
        grid.ColumnDefinitions.Add(new ColumnDefinition(GridLength.Star));
        List<ChapterRow> all = await store.ChaptersAsync();
        for (int i = 0; i < chapters.Count; i++)
        {
            ChapterRow ch = chapters[i];
            (Color color, string icon) = ChapterStyle.For(ch.Name, all.FindIndex(c => c.Id == ch.Id));
            int count = lessons.Count(l => l.ChapterId == ch.Id);
            Border tile = new()
            {
                BackgroundColor = color, HeightRequest = 170, StrokeThickness = 0, StrokeShape = new RoundRectangle { CornerRadius = 20 }, Padding = new Thickness(16),
                Content = new Grid { RowDefinitions = { new RowDefinition(GridLength.Star), new RowDefinition(GridLength.Auto) }, Children =
                {
                    UI.Icon(icon, Theme.OnAccent, 40, 2.2).With(v => { v.HorizontalOptions = LayoutOptions.Start; }),
                    new VerticalStackLayout { Spacing = 0, Children = { UI.Text(ch.Name, 20, Theme.OnAccent, bold: true), UI.Text(count == 1 ? "1 lesson" : $"{count} lessons", 15, Theme.OnAccent, bold: true) } }.With(v => Grid.SetRow(v, 1)),
                } },
            };
            ChapterRow target = ch; int colorIndex = all.FindIndex(c => c.Id == ch.Id);
            tile.GestureRecognizers.Add(new TapGestureRecognizer { Command = new Command(async () => await Host.PushAsync(new ChapterScreen(target, lessons.Where(l => l.ChapterId == target.Id).ToList(), colorIndex))) });
            grid.Add(tile, i % 2, i / 2);
        }
        _stack.Children.Add(grid);
    }
}

// ---- 12 Chapter ----

public class ChapterScreen : ChildScreen
{
    private readonly ChapterRow _chapter;
    private readonly List<LessonInfo> _lessons;
    private readonly int _colorIndex;
    public override AppTab? Tab => AppTab.Learn;

    public ChapterScreen(ChapterRow chapter, List<LessonInfo> lessons, int colorIndex)
    {
        _chapter = chapter; _lessons = lessons; _colorIndex = colorIndex;
        VerticalStackLayout stack = new() { Spacing = 12, Padding = new Thickness(24, 40, 24, 16) };
        stack.Children.Add(BackRow("Learn", async () => await Host.PopAsync()));
        stack.Children.Add(Heading(chapter.Name));
        if (!string.IsNullOrWhiteSpace(chapter.Info)) stack.Children.Add(Quiet(chapter.Info));
        foreach (LessonInfo l in lessons)
        {
            LessonInfo lesson = l;
            Grid row = new() { ColumnDefinitions = { new ColumnDefinition(GridLength.Star), new ColumnDefinition(GridLength.Auto) } };
            row.Add(new VerticalStackLayout { Spacing = 2, Children = { UI.Text(l.Name, 19, Theme.ChildText, bold: true), UI.Text($"{l.Minutes} min · {LessonRules.Who(l)}", 15, Theme.ChildQuiet) } }, 0, 0);
            row.Add(UI.Icon(Icons.ChevronRight, Theme.LearnMint, 24), 1, 0);
            Border card = UI.Card(row, Theme.ChildCard, 14, new Thickness(18, 14));
            card.GestureRecognizers.Add(new TapGestureRecognizer { Command = new Command(async () => await Host.PushAsync(new LessonInfoScreen(lesson, _chapter.Name, _colorIndex))) });
            stack.Children.Add(card);
        }
        Content = UI.Scroll(stack);
    }
}

// ---- 13 Lesson info ----

public class LessonInfoScreen : ChildScreen
{
    public override bool ShowTabs => false;

    public LessonInfoScreen(LessonInfo lesson, string chapterName, int colorIndex)
    {
        (Color color, string icon) = ChapterStyle.For(chapterName, colorIndex);
        Session session = Ioc.Get<Session>();
        HorizontalStackLayout chips = new() { Spacing = 8 };
        foreach (string chip in new[] { $"{lesson.Minutes} minutes", $"{lesson.StepVideoIds.Length} steps", LessonRules.Who(lesson) })
            chips.Children.Add(UI.Card(UI.Text(chip, 15, Theme.ChildText, bold: true), Theme.ChildCard, 18, new Thickness(12, 8)));

        VerticalStackLayout stack = new() { Spacing = 12, Padding = new Thickness(24, 40, 24, 16), Children =
        {
            BackRow(chapterName, async () => await Host.PopAsync()),
            ChapterStyle.Hero(color, icon, 210),
            UI.Text(lesson.Name, 30, Theme.ChildText, bold: true),
            new ScrollView { Orientation = ScrollOrientation.Horizontal, Content = chips, HorizontalScrollBarVisibility = ScrollBarVisibility.Never },
        } };
        if (LessonRules.ShowGrownUpNote(session.AgeGroup)) stack.Children.Add(UI.Text("A grown-up stays beside you for this one.", 16, Theme.LoopAmber, bold: true));
        if (!string.IsNullOrWhiteSpace(lesson.Materials))
        {
            stack.Children.Add(UI.Text("You need", 18, Theme.ChildText, bold: true));
            stack.Children.Add(UI.Text(lesson.Materials, 16, Theme.ChildQuiet));
        }
        Grid page = new() { RowDefinitions = { new RowDefinition(GridLength.Star), new RowDefinition(GridLength.Auto) } };
        page.Add(UI.Scroll(stack), 0, 0);
        View start = UI.Primary("Start", Theme.LearnMint, Theme.OnAccent, async () => await LessonStart.RunAsync(Host, lesson, 1), 60);
        start.Margin = new Thickness(24, 8, 24, 24);
        page.Add(start, 0, 1);
        Content = page;
    }
}

// ---- 17 Learn time over ----

public class LearnTimeOverScreen : ChildScreen
{
    public override AppTab? Tab => AppTab.Learn;

    public LearnTimeOverScreen()
    {
        Content = new VerticalStackLayout
        {
            VerticalOptions = LayoutOptions.Center, Padding = 32, Spacing = 16,
            Children =
            {
                UI.Icon(Icons.Check, Theme.LearnMint, 56, 3).With(v => v.HorizontalOptions = LayoutOptions.Center),
                UI.Text("That's enough learning for today", 28, Theme.ChildText, bold: true, align: TextAlignment.Center),
                UI.Text("Your step is saved. Come back tomorrow to carry on.", 17, Theme.ChildQuiet, align: TextAlignment.Center),
                UI.Primary("Back to Home", Theme.LearnMint, Theme.OnAccent, async () => await Host.ShowTabAsync(AppTab.Home), 60),
            }
        };
    }
}

// ---- 27 Offline, nothing saved ----

public class OfflineScreen : ChildScreen
{
    public override bool ShowTabs => false;
    private readonly Label _note = UI.Text("", 15, Theme.ChildQuiet, align: TextAlignment.Center);

    public OfflineScreen()
    {
        Content = new VerticalStackLayout
        {
            VerticalOptions = LayoutOptions.Center, Padding = 32, Spacing = 16,
            Children =
            {
                UI.Text("You're offline", 30, Theme.ChildText, bold: true, align: TextAlignment.Center),
                UI.Text("Nothing is saved on this phone yet. Connect to Wi-Fi and try again.", 17, Theme.ChildQuiet, align: TextAlignment.Center),
                UI.Primary("Try again", Theme.LearnMint, Theme.OnAccent, async () => await RetryAsync(), 60),
                _note,
            }
        };
    }

    private async Task RetryAsync()
    {
        _note.Text = "Checking…";
        SyncResult r = await Ioc.Get<SyncEngine>().SyncAsync(force: true);
        bool anything = (await Ioc.Get<Store>().LessonsAsync()).Count > 0 || (await Ioc.Get<Store>().VideosAsync()).Count > 0;
        if (r.Status == SyncStatus.Success || anything) await Host.ReplaceAsync(new HomeScreen());
        else _note.Text = r.Message ?? Messages.UpdateFailed;
    }
}

public static class ViewExtensions
{
    public static T With<T>(this T view, Action<T> change) where T : View { change(view); return view; }
}
