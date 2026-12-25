using Loop.Core;
using Loop.MAUI.Models;
using Loop.MAUI.Services;
using Loop.MAUI.Ui;
using Microsoft.Maui.Controls.Shapes;

namespace Loop.MAUI.Screens;

/// <summary>Light-themed parent screens share a padded page with a header and a bottom action area.</summary>
public abstract class ParentScreen : Screen
{
    public override bool ParentTheme => true;

    protected static Grid Page(View top, View? bottom = null)
    {
        Grid g = new() { Padding = new Thickness(24, 28, 24, 20), RowSpacing = 12, RowDefinitions = { new RowDefinition(GridLength.Star), new RowDefinition(GridLength.Auto) } };
        g.Add(UI.Scroll(top), 0, 0);
        if (bottom != null) g.Add(bottom, 0, 1);
        return g;
    }

    protected static View BackLink(string text, Action onTap)
    {
        HorizontalStackLayout row = new() { Spacing = 4, Padding = new Thickness(0, 4, 0, 12), Children = { UI.Icon(Icons.ChevronLeft, Theme.ParentButton, 22), UI.Text(text, 17, Theme.ParentButton, bold: true) } };
        row.GestureRecognizers.Add(new TapGestureRecognizer { Command = new Command(onTap) });
        return row;
    }

    protected static Label Title(string text) => UI.Text(text, 28, Theme.ParentText, bold: true);
    protected static Label Body(string text) => UI.Text(text, 16, Theme.ParentQuiet);
    protected static Label Step(string text) => UI.Text(text, 15, Theme.ParentButton, bold: true);
    protected static Label FieldLabel(string text) => UI.Text(text, 15, Theme.ParentText, bold: true);

    protected Label Message { get; } = UI.Text("", 15, Theme.Destructive);
    protected void Say(string text, bool good = false) { Message.TextColor = good ? Theme.ParentButton : Theme.Destructive; Message.Text = text; }
}

// ---- 1 Server setup (also 23 Change server) ----

public class ServerSetupScreen : ParentScreen
{
    private readonly bool _change;
    private readonly Entry _address = UI.Field("https://loop.example.com", Keyboard.Url);
    private readonly Button _continue;
    private string? _tested;

    public override bool ShowTabs => _change;

    public ServerSetupScreen(bool change = false)
    {
        _change = change;
        _address.Text = change ? Prefs.Get(Keys.ServerAddress) : null;
        _address.TextChanged += (_, _) => { _tested = null; Enable(false); Message.Text = ""; };
        _continue = UI.Primary("Continue", Theme.ParentButton, Colors.White, async () => await ContinueAsync());
        Enable(false);

        VerticalStackLayout top = new() { Spacing = 14 };
        if (change) top.Children.Add(BackLink("Settings", async () => await Host.PopAsync()));
        else top.Children.Add(Step("Step 1 of 4"));
        top.Children.Add(Title(change ? "Change server" : "Connect to your server"));
        top.Children.Add(Body(change
            ? "Your current address stays until the new one passes the test. Changing it signs you out, and you will sign in again on the new server."
            : "Enter the address where you host Loop. You only do this once on each phone."));
        top.Children.Add(FieldLabel("Server address"));
        top.Children.Add(UI.FieldBox(_address));
        top.Children.Add(UI.Outline("Test connection", Theme.ParentButton, Theme.ParentButton, async () => await TestAsync()));
        top.Children.Add(Message);
        Content = Page(top, _continue);
    }

    private void Enable(bool on)
    {
        _continue.IsEnabled = on;
        _continue.BackgroundColor = on ? Theme.ParentButton : Theme.ParentMuted;
        _continue.TextColor = on ? Colors.White : Theme.ParentQuiet;
    }

    private async Task TestAsync()
    {
        string? address = ServerAddress.Normalize(_address.Text);
        if (address == null) { Say(Messages.NotLoopServer); return; }
        Say("Testing…", good: true);
        var r = await Ioc.Get<ServerClient>().HealthAsync(address);
        if (!r.Ok) { Say(Messages.NotLoopServer); Enable(false); return; }
        _tested = address;
        Say("Connected to Loop.", good: true);
        Enable(true);
    }

    private async Task ContinueAsync()
    {
        if (_tested == null) return;
        if (_change && _tested != Prefs.Get(Keys.ServerAddress))
        {
            // The old address was kept until the new one passed. Now the parent is signed out and signs in on the new server.
            await Ioc.Get<EraseService>().SignOutAsync();
        }
        Prefs.Set(Keys.ServerAddress, _tested);
        await Host.ReplaceAsync(new SignInScreen());
    }
}

// ---- 2 Sign in ----

public class SignInScreen : ParentScreen
{
    private readonly bool _again;
    private readonly Entry _email = UI.Field("Email", Keyboard.Email);
    private readonly Entry _password = UI.Field("Password", password: true);
    private bool _busy;

    public override bool ShowTabs => _again;

    /// <param name="again">The sign-in expired. Saved videos stay; on success the parent goes back to where they were.</param>
    public SignInScreen(bool again = false)
    {
        _again = again;
        _email.Text = Ioc.Get<Session>().Email;
        VerticalStackLayout top = new() { Spacing = 14 };
        if (again) top.Children.Add(BackLink("Back", async () => await Host.PopAsync()));
        else top.Children.Add(Step("Step 2 of 4"));
        top.Children.Add(Title("Sign in"));
        top.Children.Add(Body("Use the parent account for your Loop server."));
        top.Children.Add(UI.Card(UI.Text(Prefs.Get(Keys.ServerAddress) ?? "", 15, Theme.ParentQuiet), Theme.ParentCard, 12, new Thickness(14, 10), Theme.ParentLine, 1));
        top.Children.Add(FieldLabel("Email"));
        top.Children.Add(UI.FieldBox(_email));
        top.Children.Add(FieldLabel("Password"));
        top.Children.Add(UI.FieldBox(_password));
        top.Children.Add(Message);
        Content = Page(top, UI.Primary("Sign in", Theme.ParentButton, Colors.White, async () => await SignInAsync()));
    }

    private async Task SignInAsync()
    {
        if (_busy) return;
        string email = (_email.Text ?? "").Trim();   // phone keyboards often add a trailing space
        if (email.Length == 0 || string.IsNullOrEmpty(_password.Text)) { Say(Messages.WrongPassword); return; }
        _busy = true; Say("Signing in…", good: true);
        try
        {
            Session session = Ioc.Get<Session>();
            var r = await Ioc.Get<ServerClient>().LoginAsync(email, _password.Text);
            if (!r.Ok)
            {
                // A failed sign-in changes nothing that is saved
                Say(r.Outcome switch
                {
                    Outcome.WrongPassword => Messages.WrongPassword,
                    Outcome.Offline => "Can't reach the server. Check your connection and try again.",
                    Outcome.TooManyTries => "Too many tries. Wait a little and try again.",
                    _ => Messages.Generic
                });
                return;
            }

            // A different account must not see the first account's videos
            if (session.Email != null && !string.Equals(session.Email, email, StringComparison.OrdinalIgnoreCase))
            {
                await Ioc.Get<Store>().EraseContentAsync(includeProgress: true);
                Downloads.EraseAll();
                foreach (string k in new[] { Keys.ChildId, Keys.ChildName, Keys.ChildAge, Keys.Limits, Keys.LastChange, Keys.ScreenTime }) Prefs.Remove(k);
                session.Reload();
            }
            session.Email = email;

            if (_again) { await Host.ReplaceAsync(new HomeScreen()); return; }

            if (!await Ioc.Get<PinService>().HasPinAsync()) { await Host.ReplaceAsync(new SetPinScreen()); return; }
            await SetupFlow.AfterPinAsync(Host);
        }
        finally { _busy = false; }
    }
}

public static class SetupFlow
{
    /// <summary>After a PIN exists: find the child on the server, or ask for one; then get ready.</summary>
    public static async Task AfterPinAsync(Host host)
    {
        Session session = Ioc.Get<Session>();
        var kids = await Ioc.Get<ServerClient>().ChildrenAsync();
        if (kids.Ok && kids.Value!.Children.Count > 0)
        {
            Prefs.Set(Keys.FamilyTimeZone, kids.Value.TimeZone);
            ChildDto child = kids.Value.Children.FirstOrDefault(c => c.Id == session.ChildId) ?? kids.Value.Children[0];
            session.ApplyChild(child);
            await host.ReplaceAsync(new GettingReadyScreen());
        }
        else await host.ReplaceAsync(new AddChildScreen());
    }
}

// ---- 3 Set PIN ----

public class SetPinScreen : ParentScreen
{
    private readonly PinPad _pad = new();
    private readonly Label _heading = Title("Set a parent PIN");
    private string? _first;
    private readonly bool _forgot;

    public override bool ShowTabs => _forgot;

    /// <param name="forgot">The parent proved their password: a new PIN keeps all content and today's minutes.</param>
    public SetPinScreen(bool forgot = false)
    {
        _forgot = forgot;
        _pad.Entered += async pin => await OnEnteredAsync(pin);
        VerticalStackLayout top = new() { Spacing = 14, Children =
        {
            forgot ? UI.Text("Forgot PIN", 15, Theme.ParentButton, bold: true) : Step("Step 3 of 4"),
            _heading,
            Body("Four digits. You will need it to open Settings. It stays on this phone."),
            _pad, Message
        } };
        Content = Page(top);
    }

    private async Task OnEnteredAsync(string pin)
    {
        if (_first == null)
        {
            if (PinRules.Check(pin) != PinProblem.None) { Say(Messages.PinTooSimple); _pad.Clear(); return; }
            _first = pin; Say(""); _heading.Text = "Enter it again"; _pad.Clear();
            return;
        }
        if (pin != _first) { _first = null; _heading.Text = "Set a parent PIN"; Say("Those didn't match. Start again."); _pad.Clear(); return; }
        if (!await Ioc.Get<PinService>().SetAsync(pin)) { Say("Couldn't save the PIN safely on this phone. Please sign in again."); _pad.Clear(); return; }
        if (_forgot) { await Host.ReplaceAsync(new SettingsScreen()); return; }
        await SetupFlow.AfterPinAsync(Host);
    }
}

// ---- 4 Add child ----

public class AgeCards : VerticalStackLayout
{
    private readonly Dictionary<string, Border> _cards = [];
    public string Selected { get; private set; } = Age.Middle;
    public event Action<string>? Changed;

    public AgeCards(string selected)
    {
        Spacing = 10;
        Selected = selected;
        foreach ((string age, string text) in new[]
        {
            (Age.Little, "Steps read aloud, bigger buttons, a grown-up beside them."),
            (Age.Middle, "Short steps to read or hear. Most lessons alone."),
            (Age.Older, "Harder projects with extra tips."),
        })
        {
            Border card = UI.Card(new VerticalStackLayout { Spacing = 4, Children =
            {
                UI.Text("Ages " + Age.Label(age), 18, Theme.ParentText, bold: true),
                UI.Text(text, 15, Theme.ParentQuiet),
            } }, Theme.ParentCard, 14, new Thickness(16, 14), Theme.ParentLine, 1.5);
            string chosen = age;
            card.GestureRecognizers.Add(new TapGestureRecognizer { Command = new Command(() => Select(chosen)) });
            _cards[age] = card;
            Children.Add(card);
        }
        Paint();
    }

    private void Select(string age) { Selected = age; Paint(); Changed?.Invoke(age); }

    private void Paint()
    {
        foreach ((string age, Border card) in _cards)
        {
            bool on = age == Selected;
            card.Stroke = new SolidColorBrush(on ? Theme.ParentButton : Theme.ParentLine);
            card.StrokeThickness = on ? 3 : 1.5;
        }
    }
}

public class AddChildScreen : ParentScreen
{
    private readonly Entry _name = UI.Field("Nickname");
    private readonly AgeCards _ages = new(Age.Middle);
    private bool _busy;

    public override bool ShowTabs => false;   // setup must be finished, not skipped

    public AddChildScreen()
    {
        VerticalStackLayout top = new() { Spacing = 14, Children =
        {
            Step("Step 4 of 4"), Title("Who is this for?"),
            Body("You can add more children later in the portal."),
            FieldLabel("Nickname"), UI.FieldBox(_name), _ages, Message
        } };
        Content = Page(top, UI.Primary("Finish setup", Theme.ParentButton, Colors.White, async () => await FinishAsync()));
    }

    private async Task FinishAsync()
    {
        if (_busy) return;
        string nick = (_name.Text ?? "").Trim();
        if (nick.Length == 0 || nick.Length > 30) { Say("Type a nickname of 1 to 30 letters."); return; }
        _busy = true;
        try
        {
            var r = await Ioc.Get<ServerClient>().CreateChildAsync(nick, _ages.Selected);
            if (!r.Ok) { Say(r.Outcome == Outcome.Offline ? "Can't reach the server. Check your connection and try again." : Messages.Generic); return; }
            Ioc.Get<Session>().ApplyChild(r.Value!);
            await Host.ReplaceAsync(new GettingReadyScreen());
        }
        finally { _busy = false; }
    }
}

// ---- 26 Getting ready ----

public class GettingReadyScreen : Screen
{
    public override bool ShowTabs => false;

    public GettingReadyScreen()
    {
        Content = new VerticalStackLayout
        {
            VerticalOptions = LayoutOptions.Center, HorizontalOptions = LayoutOptions.Center, Spacing = 18, Padding = 32,
            Children =
            {
                new ActivityIndicator { IsRunning = true, Color = Theme.LearnMint, WidthRequest = 48, HeightRequest = 48 },
                UI.Text("Getting ready", 28, Theme.ChildText, bold: true, align: TextAlignment.Center),
                UI.Text("Downloading your first lessons and videos. This can take a few minutes on Wi-Fi.", 16, Theme.ChildQuiet, align: TextAlignment.Center),
            }
        };
    }

    public override async Task OnShownAsync()
    {
        Ioc.Get<Session>().Onboarded = true;
        SyncResult r = await Ioc.Get<SyncEngine>().SyncAsync(force: true);
        bool anything = (await Ioc.Get<Store>().LessonsAsync()).Count > 0 || (await Ioc.Get<Store>().VideosAsync()).Count > 0;
        if (r.Status == SyncStatus.Success || anything) await Host.ReplaceAsync(new HomeScreen());
        else await Host.ReplaceAsync(new OfflineScreen());
    }
}
