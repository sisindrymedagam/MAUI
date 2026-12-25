using Loop.Core;
using Loop.MAUI.Services;
using Loop.MAUI.Ui;
using Microsoft.Maui.Controls.Shapes;

namespace Loop.MAUI.Screens;

public abstract class SettingsPage : ParentScreen
{
    public override AppTab? Tab => AppTab.Settings;

    protected static async Task<bool> Confirm(string title, string message, string accept, string cancel = "Cancel") =>
        await Application.Current!.Windows[0].Page!.DisplayAlertAsync(title, message, accept, cancel);

    protected static Border Row(string title, string sub, Action onTap)
    {
        Grid g = new() { ColumnDefinitions = { new ColumnDefinition(GridLength.Star), new ColumnDefinition(GridLength.Auto) }, MinimumHeightRequest = 48 };
        g.Add(new VerticalStackLayout { Spacing = 2, Children = { UI.Text(title, 18, Theme.ParentText, bold: true), UI.Text(sub, 15, Theme.ParentQuiet) } }, 0, 0);
        g.Add(UI.Icon(Icons.ChevronRight, Theme.ParentButton, 24), 1, 0);
        Border b = UI.Card(g, Theme.ParentCard, 0, new Thickness(16, 12));
        b.GestureRecognizers.Add(new TapGestureRecognizer { Command = new Command(onTap) });
        return b;
    }
}

// ---- 19 PIN check ----

public class PinCheckScreen : SettingsPage
{
    private readonly PinPad _pad = new();

    public PinCheckScreen()
    {
        _pad.Entered += async pin => await CheckAsync(pin);
        VerticalStackLayout top = new() { Spacing = 14, Children =
        {
            Title("Parent PIN"), Body("Enter your PIN to open settings."), _pad, Message,
            UI.LinkText("Forgot PIN? Sign in again", Theme.ParentButton, async () => await Host.PushAsync(new ForgotPinScreen())).With(l => l.HorizontalOptions = LayoutOptions.Center),
        } };
        Content = Page(top, UI.Quiet("Back", Theme.ParentMuted, Theme.ParentText, async () => await Host.ShowTabAsync(AppTab.Home)));
    }

    public override async Task OnShownAsync()
    {
        TimeSpan left = Ioc.Get<PinService>().LockRemaining();
        if (left > TimeSpan.Zero) Say(LockText(left));
        await Task.CompletedTask;
    }

    private static string LockText(TimeSpan left) => $"Too many tries. Try again in {Math.Max(1, (int)Math.Ceiling(left.TotalMinutes))} minutes.";

    private async Task CheckAsync(string pin)
    {
        PinService svc = Ioc.Get<PinService>();
        PinService.Result r = await svc.CheckAsync(pin);
        _pad.Clear();
        switch (r)
        {
            case PinService.Result.Ok: await Host.ReplaceAsync(new SettingsScreen()); break;
            case PinService.Result.Locked: Say(LockText(svc.LockRemaining())); break;
            default: Say("That PIN isn't right. Try again."); break;
        }
    }
}

// ---- Forgot PIN: only with the account password, online ----

public class ForgotPinScreen : SettingsPage
{
    private readonly Entry _password = UI.Field("Account password", password: true);

    public override bool ShowTabs => false;

    public ForgotPinScreen()
    {
        VerticalStackLayout top = new() { Spacing = 14, Children =
        {
            BackLink("Back", async () => await Host.PopAsync()),
            Title("Forgot PIN?"),
            Body("Sign in again with the parent account to choose a new PIN. Your videos and today's minutes stay."),
            FieldLabel("Account password"), UI.FieldBox(_password), Message,
        } };
        Content = Page(top, UI.Primary("Continue", Theme.ParentButton, Colors.White, async () => await GoAsync()));
    }

    private async Task GoAsync()
    {
        if (string.IsNullOrEmpty(_password.Text)) { Say(Messages.WrongPassword); return; }
        Say("Checking…", good: true);
        Outcome o = await Ioc.Get<ServerClient>().VerifyPasswordAsync(_password.Text);
        switch (o)
        {
            case Outcome.Ok: await Host.ReplaceAsync(new SetPinScreen(forgot: true)); break;
            case Outcome.WrongPassword: Say(Messages.WrongPassword); break;
            case Outcome.TooManyTries: Say("Too many tries. Wait a little and try again."); break;
            case Outcome.SignInRequired: Say("The sign-in has expired. Sign in again from Settings after opening it, or erase and set up again."); break;
            default: Say("You need to be online to reset your PIN."); break;
        }
    }
}

// ---- 8 Settings ----

public class SettingsScreen : SettingsPage
{
    private readonly VerticalStackLayout _list = new() { Spacing = 0 };
    private readonly Label _status = UI.Text("", 15, Theme.ParentQuiet);
    private readonly Label _signedIn = UI.Text("", 15, Theme.ParentQuiet).With(l => l.Margin = new Thickness(0, 24, 0, 0));

    // The page is built once. Showing Settings again only refills it, so no view is ever moved between two parents.
    public SettingsScreen()
    {
        VerticalStackLayout top = new() { Spacing = 14, Children =
        {
            Title("Settings"),
            new Border { Content = _list, StrokeThickness = 0, BackgroundColor = Colors.White, StrokeShape = new RoundRectangle { CornerRadius = 12 } },
            _status,
            _signedIn,
        } };
        Grid buttons = new() { ColumnSpacing = 12, ColumnDefinitions = { new ColumnDefinition(GridLength.Star), new ColumnDefinition(GridLength.Star) } };
        buttons.Add(UI.Quiet("Sign out", Theme.ParentMuted, Theme.ParentText, async () => await Host.PushAsync(new SignOutScreen())), 0, 0);
        buttons.Add(UI.Outline("Full reset", Theme.Destructive, Theme.Destructive, async () => await Host.PushAsync(new FullResetScreen()), 48), 1, 0);
        Content = Page(top, buttons);
    }

    public override async Task OnShownAsync()
    {
        Session session = Ioc.Get<Session>();
        var (saved, _) = Downloads.Usage();
        int total = (await Ioc.Get<Store>().VideosAsync()).Count;
        DateTime? last = Ioc.Get<SyncEngine>().LastSyncUtc;
        string updated = last == null ? "never updated" : "updated " + last.Value.ToLocalTime().ToString("HH:mm");
        string host = Uri.TryCreate(Prefs.Get(Keys.ServerAddress), UriKind.Absolute, out Uri? u) ? u.Host : "";
        string limits = $"Loop {(session.Limits.ShownLoop == null ? "Off" : session.Limits.ShownLoop + " min")}, Learn {session.Limits.ShownLearn} min";

        _list.Children.Clear();
        _list.Children.Add(Row("Child", $"{session.ChildName}, ages {Age.Label(session.AgeGroup)}", async () => await Host.PushAsync(new ChildSettingsScreen())));
        _list.Children.Add(Line());
        _list.Children.Add(Row("Screen time", limits, async () => await Host.PushAsync(new ScreenTimeScreen())));
        _list.Children.Add(Line());
        _list.Children.Add(Row("Parent PIN", "Change your PIN", async () => await Host.PushAsync(new ChangePinScreen())));
        _list.Children.Add(Line());
        _list.Children.Add(Row("Server", host, async () => await Host.PushAsync(new ServerSetupScreen(change: true))));
        _list.Children.Add(Line());
        _list.Children.Add(Row("Videos", $"{saved} of {Math.Max(total, saved)} on this phone, {updated}", async () => await CheckAsync()));
        if (Prefs.Get(Keys.SyncFailedNote) == nameof(SyncStatus.SignInRequired))
        {
            _list.Children.Add(Line());
            _list.Children.Add(Row("Sign in again", Messages.SessionExpired, async () => await Host.PushAsync(new SignInScreen(again: true))));
        }
        _signedIn.Text = $"Signed in as {session.Email}";
    }

    private static BoxView Line() => new() { HeightRequest = 1, BackgroundColor = Theme.ParentLine };

    private async Task CheckAsync()
    {
        _status.TextColor = Theme.ParentQuiet; _status.Text = "Checking for new videos…";
        SyncResult r = await Ioc.Get<SyncEngine>().SyncAsync();
        if (r.Status == SyncStatus.Success) { _status.Text = "Up to date."; await OnShownAsync(); }
        else { _status.TextColor = Theme.Destructive; _status.Text = r.Message ?? Messages.UpdateFailed; }
    }
}

// ---- 20 Screen time ----

public class ScreenTimeScreen : SettingsPage
{
    private readonly Label _learn = UI.Text("", 26, Theme.ParentText, align: TextAlignment.Center);
    private readonly Label _loop = UI.Text("", 26, Theme.ParentText, align: TextAlignment.Center);

    public ScreenTimeScreen()
    {
        Session s = Ioc.Get<Session>();
        VerticalStackLayout top = new() { Spacing = 14, Children =
        {
            BackLink("Settings", async () => await Host.PopAsync()),
            Title($"Screen time for {s.ChildName}"),
            Control("Learn", $"{(int)(s.Time.UsedSeconds(Mode.Learn) / 60)} min used today", _learn, d => Change(learn: d)),
            Control("Loop", $"{(int)(s.Time.UsedSeconds(Mode.Loop) / 60)} min used today", _loop, d => Change(loop: d)),
            Body("Making time doesn't count. Only playing video uses minutes."),
        } };
        Content = Page(top);
        Paint();
    }

    private static View Control(string name, string used, Label value, Action<int> change)
    {
        Grid head = new() { ColumnDefinitions = { new ColumnDefinition(GridLength.Star), new ColumnDefinition(GridLength.Auto) } };
        head.Add(UI.Text(name, 19, Theme.ParentText, bold: true), 0, 0);
        head.Add(UI.Text(used, 15, Theme.ParentQuiet), 1, 0);

        Button Square(string icon, int dir)
        {
            Button b = new() { Text = dir < 0 ? "−" : "+", FontSize = 30, FontFamily = Theme.Semibold, TextColor = Colors.White, BackgroundColor = Theme.ParentButton, CornerRadius = 12, WidthRequest = 60, HeightRequest = 56, Padding = 0 };
            b.Clicked += (_, _) => change(dir);
            return b;
        }
        Grid stepper = new() { ColumnDefinitions = { new ColumnDefinition(GridLength.Auto), new ColumnDefinition(GridLength.Star), new ColumnDefinition(GridLength.Auto) } };
        stepper.Add(Square("", -1), 0, 0); stepper.Add(value, 1, 0); stepper.Add(Square("", 1), 2, 0);
        value.VerticalOptions = LayoutOptions.Center;

        return UI.Card(new VerticalStackLayout { Spacing = 10, Children = { head, stepper, UI.Text("Less time starts now. More time starts tomorrow.", 15, Theme.ParentQuiet) } }, Theme.ParentCard, 16);
    }

    private void Change(int? loop = null, int? learn = null)
    {
        Session s = Ioc.Get<Session>();
        DateOnly today = FamilyClock.Today();
        if (loop != null) s.Limits.SetLoop(LimitRanges.StepLoop(s.Limits.ShownLoop, loop.Value), today);
        if (learn != null) s.Limits.SetLearn(LimitRanges.StepLearn(s.Limits.ShownLearn, learn.Value), today);
        s.Limits.ChangedAtUtc = DateTime.UtcNow;
        s.SaveLimits();
        Paint();
        _ = Ioc.Get<SyncEngine>().PushLimitsAsync();   // goes to the server now if online, otherwise at the next sync
        Ioc.Get<ScreenTimeService>().StopAll();
    }

    private void Paint()
    {
        LimitState l = Ioc.Get<Session>().Limits;
        _learn.Text = $"{l.ShownLearn} minutes";
        _loop.Text = l.ShownLoop == null ? "Off" : $"{l.ShownLoop} minutes";
    }

    public override void OnHidden() => Ioc.Get<Host>().RefreshTabs();   // turning Loop off or on changes the tab bar
}

// ---- 21 Child and age ----

public class ChildSettingsScreen : SettingsPage
{
    private readonly Entry _name = UI.Field("Nickname");
    private readonly AgeCards _ages;

    public ChildSettingsScreen()
    {
        Session s = Ioc.Get<Session>();
        _name.Text = s.ChildName;
        _ages = new AgeCards(s.AgeGroup);
        VerticalStackLayout top = new() { Spacing = 14, Children =
        {
            BackLink("Settings", async () => await Host.PopAsync()),
            Title("Child"), FieldLabel("Nickname"), UI.FieldBox(_name), _ages,
            Body("Changing the age keeps finished lessons and today's minutes."), Message,
        } };
        Content = Page(top, UI.Primary("Save", Theme.ParentButton, Colors.White, async () => await SaveAsync()));
    }

    private async Task SaveAsync()
    {
        string nick = (_name.Text ?? "").Trim();
        if (nick.Length == 0 || nick.Length > 30) { Say("Type a nickname of 1 to 30 letters."); return; }
        Session s = Ioc.Get<Session>();
        var r = await Ioc.Get<ServerClient>().UpdateChildAsync(s.ChildId, nick, _ages.Selected);
        if (!r.Ok) { Say(r.Outcome == Outcome.Offline ? "Can't reach the server. Check your connection and try again." : Messages.Generic); return; }
        s.ChildName = nick; s.AgeGroup = _ages.Selected;
        await Host.PopAsync();
    }
}

// ---- 22 Change PIN ----

public class ChangePinScreen : SettingsPage
{
    private readonly PinPad _pad = new();
    private readonly Label _heading = Title("Your current PIN");
    private int _phase;          // 0 current, 1 new, 2 again
    private string? _new;

    public ChangePinScreen()
    {
        _pad.Entered += async pin => await OnEnteredAsync(pin);
        VerticalStackLayout top = new() { Spacing = 14, Children = { BackLink("Settings", async () => await Host.PopAsync()), _heading, _pad, Message } };
        Content = Page(top);
    }

    private async Task OnEnteredAsync(string pin)
    {
        PinService svc = Ioc.Get<PinService>();
        _pad.Clear();
        switch (_phase)
        {
            case 0:
                PinService.Result r = await svc.VerifyAsync(pin);
                if (r == PinService.Result.Locked) { Say($"Too many tries. Try again in {Math.Max(1, (int)Math.Ceiling(svc.LockRemaining().TotalMinutes))} minutes."); return; }
                if (r == PinService.Result.Wrong) { Say("That PIN isn't right. Try again."); return; }
                _phase = 1; _heading.Text = "Choose a new PIN"; Say(""); break;
            case 1:
                PinProblem p = await svc.CheckNewAsync(pin);
                if (p != PinProblem.None) { Say(p == PinProblem.SameAsCurrent ? "Choose a different PIN from the current one." : Messages.PinTooSimple); return; }
                _new = pin; _phase = 2; _heading.Text = "Enter it again"; Say(""); break;
            default:
                if (pin != _new) { _phase = 1; _new = null; _heading.Text = "Choose a new PIN"; Say("Those didn't match. Start again."); return; }
                if (!await svc.SetAsync(pin)) { Say("Couldn't save the PIN safely on this phone."); return; }
                await Host.PopAsync(); break;
        }
    }
}

// ---- 24 Sign out ----

public class SignOutScreen : SettingsPage
{
    public SignOutScreen()
    {
        VerticalStackLayout top = new() { Spacing = 14, Children =
        {
            BackLink("Settings", async () => await Host.PopAsync()),
            Title("Sign out?"),
            Body("This phone will go back to the sign-in screen."),
            ListCard("Goes from this phone", Theme.Destructive, Icons.CrossMark, ["Your sign-in", "Parent PIN", "Saved videos and lessons", "Other settings on this phone"]),
            ListCard("Stays on this phone", Theme.ParentButton, Icons.Check, ["Server address", "Today's minutes and lesson progress"]),
        } };
        VerticalStackLayout bottom = new() { Spacing = 10, Children =
        {
            UI.Primary("Sign out", Theme.Destructive, Colors.White, async () => await GoAsync()),
            UI.Quiet("Cancel", Theme.ParentMuted, Theme.ParentText, async () => await Host.PopAsync()),
        } };
        Content = Page(top, bottom);
    }

    internal static Border ListCard(string heading, Color accent, string icon, string[] items)
    {
        VerticalStackLayout list = new() { Spacing = 8, Children = { UI.Text(heading, 17, accent, bold: true) } };
        foreach (string item in items)
            list.Children.Add(new HorizontalStackLayout { Spacing = 10, Children = { UI.Icon(icon, accent, 20, 2.5), UI.Text(item, 16, Theme.ParentText) } });
        return UI.Card(list, Theme.ParentCard, 14);
    }

    private async Task GoAsync()
    {
        EraseService erase = Ioc.Get<EraseService>();
        // Send unsent minutes and progress first. If that fails, warn the parent and let them continue.
        if (!await erase.SendUnsentAsync() && !await Confirm("Couldn't send everything", Messages.SendUnsentFailed, "Sign out anyway")) return;
        await erase.SignOutAsync();
        await Host.ReplaceAsync(new SignInScreen());
    }
}

// ---- 25 Full reset ----

public class FullResetScreen : SettingsPage
{
    public override bool ShowTabs => false;

    public FullResetScreen()
    {
        VerticalStackLayout top = new() { Spacing = 14, Padding = new Thickness(0, 20, 0, 0), Children =
        {
            Title("Erase Loop on this phone?"),
            Body("You'll start again from server setup. This can't be undone."),
            SignOutScreen.ListCard("Removed from this phone", Theme.Destructive, Icons.CrossMark, ["Server address", "Your sign-in", "Parent PIN", "Saved videos and lessons", "All settings on this phone"]),
            SignOutScreen.ListCard("Safe on your server", Theme.ParentButton, Icons.Check, ["Videos, lessons and progress", "Time limits and minutes used"]),
        } };
        VerticalStackLayout bottom = new() { Spacing = 10, Children =
        {
            UI.Primary("Erase and start over", Theme.Destructive, Colors.White, async () => await GoAsync()),
            UI.Quiet("Cancel", Theme.ParentMuted, Theme.ParentText, async () => await Host.PopAsync()),
        } };
        Content = Page(top, bottom);
    }

    private async Task GoAsync()
    {
        EraseService erase = Ioc.Get<EraseService>();
        if (!await erase.SendUnsentAsync() && !await Confirm("Can't reach the server", Messages.ResetOffline, "Erase anyway")) return;
        await erase.FullResetAsync();
        await Host.ReplaceAsync(new ServerSetupScreen());
    }
}
