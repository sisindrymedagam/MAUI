using System.Collections.ObjectModel;
using Passkeeper.Features.MFACodes.Services;
using Passkeeper.Security;
using System.Windows.Input;

namespace Passkeeper.Features.MFACodes.Pages;

public partial class MFACodesListPage : ContentPage
{
    private readonly MFAService _mfaService;
    private readonly IDispatcherTimer _timer;
    private MFACodeDto? _editing;

    public ObservableCollection<MFACodeDto> MFACodes { get; } = [];
    public ICommand RefreshCommand { get; }

    private bool isRefreshing;
    public bool IsRefreshing
    {
        get => isRefreshing;
        set { isRefreshing = value; OnPropertyChanged(); }
    }

    public MFACodesListPage(MFAService mfaService)
    {
        InitializeComponent();
        _mfaService = mfaService;
        RefreshCommand = new Command(async () => await RefreshAsync());
        BindingContext = this;

        _timer = Dispatcher.CreateTimer();
        _timer.Interval = TimeSpan.FromSeconds(1);
        _timer.Tick += (_, _) => TickCodes();
    }

    protected override async void OnAppearing()
    {
        base.OnAppearing();
        await LoadAsync();
        _timer.Start();
    }

    protected override void OnDisappearing()
    {
        base.OnDisappearing();
        _timer.Stop();
    }

    private async Task LoadAsync()
    {
        List<MFACodeDto> items = await _mfaService.GetListAsync();
        MFACodes.Clear();
        foreach (MFACodeDto item in items.OrderBy(i => i.Name, StringComparer.CurrentCultureIgnoreCase))
        {
            MFACodes.Add(item);
        }
        TickCodes();
    }

    private void TickCodes()
    {
        DateTime now = DateTime.UtcNow;
        foreach (MFACodeDto item in MFACodes)
        {
            item.Refresh(now);
        }
    }

    protected override bool OnBackButtonPressed()
    {
        if (AddCodePanel.IsVisible)
        {
            AddCodePanel.Hide();
            return true;
        }
        return base.OnBackButtonPressed();
    }

    private void HideTabBar(object sender, EventArgs e)
    {
        if (Parent is Shell shell)
        {
            shell.FlyoutBehavior = FlyoutBehavior.Disabled;
        }
    }

    private void ShowTabBar(object sender, EventArgs e)
    {
        if (Parent is Shell shell)
        {
            shell.FlyoutBehavior = FlyoutBehavior.Disabled;
        }
    }

    private void OnAddCodeClicked(object sender, EventArgs e)
    {
        _editing = null;
        ClearAddForm();
        SheetTitle.Text = "Add Authenticator Code";
        ConfirmButton.Text = "Add Code";
        SecretEntry.IsEnabled = true;
        AddCodePanel.Show();
    }

    private void OnCancelAdd(object sender, EventArgs e)
    {
        AddCodePanel.Hide();
        ClearAddForm();
    }

    private async void OnConfirmAdd(object sender, EventArgs e)
    {
        string name = NameEntry.Text?.Trim() ?? "";
        string issuer = IssuerEntry.Text?.Trim() ?? "";
        string secretInput = SecretEntry.Text?.Trim() ?? "";
        TotpParameters parameters = new("");

        if (_editing is null && secretInput.StartsWith("otpauth://", StringComparison.OrdinalIgnoreCase))
        {
            // Pasted setup link: take every field from the URI (name/issuer typed by the user win).
            if (!Totp.TryParseUri(secretInput, out string uriAccount, out string uriIssuer, out parameters))
            {
                await DisplayAlert("Error", "That otpauth:// link isn't a valid TOTP setup link.", "OK");
                return;
            }
            if (name.Length == 0) name = uriAccount;
            if (issuer.Length == 0) issuer = uriIssuer;
        }
        else if (_editing is null)
        {
            if (!Totp.IsValidSecret(secretInput))
            {
                await DisplayAlert("Error", "Enter a valid Base32 secret key (letters A-Z and digits 2-7, at least 16 characters).", "OK");
                return;
            }
            parameters = new TotpParameters(Totp.NormalizeSecret(secretInput));
        }

        if (string.IsNullOrWhiteSpace(name) && string.IsNullOrWhiteSpace(issuer))
        {
            await DisplayAlert("Error", "Please enter an account name.", "OK");
            return;
        }

        DateTime now = DateTime.UtcNow;
        if (_editing is { } existing)
        {
            existing.AccountName = name;
            existing.Issuer = issuer;
            existing.UpdatedAtUtc = now;
            await _mfaService.SaveAsync(existing);
        }
        else
        {
            MFACodeDto created = new()
            {
                AccountName = name,
                Issuer = issuer,
                AccountSecret = parameters.Secret,
                Algorithm = parameters.Algorithm,
                Digits = parameters.Digits,
                Period = parameters.Period,
                CreatedAtUtc = now,
                UpdatedAtUtc = now
            };
            await _mfaService.SaveAsync(created);
        }

        AddCodePanel.Hide();
        ClearAddForm();
        _editing = null;
        await LoadAsync();
    }

    private async void OnDeleteMFACode(object sender, EventArgs e)
    {
        if (sender is SwipeItem { CommandParameter: MFACodeDto mfaCode })
        {
            bool confirm = await DisplayAlert("Delete Code",
                $"Are you sure you want to delete '{mfaCode.DisplayName}'? You may lose access to the account if you have no other way to sign in.",
                "Delete", "Cancel");

            if (confirm)
            {
                await _mfaService.DeleteAsync(mfaCode);
                MFACodes.Remove(mfaCode);
            }
        }
    }

    private void OnEditMFACode(object sender, EventArgs e)
    {
        if (sender is SwipeItem { CommandParameter: MFACodeDto mfaCode })
        {
            _editing = mfaCode;
            NameEntry.Text = mfaCode.AccountName;
            IssuerEntry.Text = mfaCode.Issuer;
            SecretEntry.Text = "";
            SecretEntry.Placeholder = "Secret key (cannot be changed)";
            SecretEntry.IsEnabled = false;
            SheetTitle.Text = "Edit Authenticator Code";
            ConfirmButton.Text = "Save";
            AddCodePanel.Show();
        }
    }

    private void ClearAddForm()
    {
        NameEntry.Text = "";
        IssuerEntry.Text = "";
        SecretEntry.Text = "";
        SecretEntry.Placeholder = "Secret key or otpauth:// link";
        SecretEntry.IsEnabled = true;
    }

    private async Task RefreshAsync()
    {
        IsRefreshing = true;
        await LoadAsync();
        IsRefreshing = false;
    }
}
