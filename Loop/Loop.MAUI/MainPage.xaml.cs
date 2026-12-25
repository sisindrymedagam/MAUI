using Loop.MAUI.Models;
using Loop.MAUI.Pages;
using Loop.MAUI.ViewModels;

namespace Loop.MAUI;

public partial class MainPage : ContentPage
{
    private ShortsViewModel? VM => BindingContext as ShortsViewModel;
    private bool _isPaused = false;
    private bool _isTransitioning = false;
    private bool _isOnScreen = false;
    private int _moveVersion = 0; // goes up when the page is left, to cancel a swipe that is still waiting
    private double _containerHeight = 0;
    private bool _isDraggingProgress = false;
    private readonly IServiceProvider ServiceProvider;
    public MainPage(IServiceProvider serviceProvider)
    {
        InitializeComponent();
        BindingContext = serviceProvider.GetService<ShortsViewModel>();
        ServiceProvider = serviceProvider;
        NavigationPage.SetHasNavigationBar(this, false);

        if (Player != null)
        {
            Player.MediaOpened += OnMediaOpened;
        }
    }

    protected override void OnSizeAllocated(double width, double height)
    {
        base.OnSizeAllocated(width, height);
        double h = VideoContainer?.Height > 0 ? VideoContainer.Height : RootGrid.Height;
        if (h > 0)
            _containerHeight = h;
    }

    protected override async void OnAppearing()
    {
        base.OnAppearing();
        _isOnScreen = true;

        if (Player != null && Player.Source != null)
        {
            PlayPlayer();
            UpdateProgressFromPlayer();
        }
        else
        {
            if (VM is not null)
                await VM.LoadOrSyncAsync();
        }
    }

    protected override void OnDisappearing()
    {
        _isOnScreen = false;
        _moveVersion++;
        base.OnDisappearing();
    }

    public void StopVideo()
    {
        _moveVersion++;
        PausePlayer();
    }

    private async void OnVideoTapped(object sender, TappedEventArgs e)
    {
        // Nothing to play: a tap tries again
        if (VM is not null && VM.CurrentVideo is null)
        {
            await VM.LoadOrSyncAsync();
            return;
        }

        if (_isPaused)
        {
            PlayPlayer();
        }
        else
        {
            PausePlayer();
        }
    }

    private void NavigateToSettings(object sender, EventArgs e)
    {
        PausePlayer();
        Navigation.PushAsync(new SettingsPage(ServiceProvider), true);
    }

    private async void OnSwipedUp(object sender, SwipedEventArgs e)
    {
        if (_isTransitioning || VM is null) return;
        await AnimateAndSwitchAsync(next: true);
    }

    private async void OnSwipedDown(object sender, SwipedEventArgs e)
    {
        if (_isTransitioning || VM is null) return;
        await AnimateAndSwitchAsync(next: false);
    }

    private async Task AnimateAndSwitchAsync(bool next)
    {
        if (VideoContainer == null || VM is null) return;

        _isTransitioning = true;
        int version = _moveVersion;

        try
        {
            // Get the video before moving, so the screen is never blank while it downloads
            ShortsListDto? target = await VM.PrepareMoveAsync(next);

            // Nothing ready, or the page was paused or left while waiting
            if (target is null) return;
            if (version != _moveVersion)
            {
                VM.StatusMessage = string.Empty;
                return;
            }

            if (VideoInfoContainer != null)
                VideoInfoContainer.InputTransparent = true;

            double height = _containerHeight > 0 ? _containerHeight : (VideoContainer.Height > 0 ? VideoContainer.Height : RootGrid.Height);
            if (height <= 0)
            {
                // layout not ready; skip animation but still switch
                VM.Show(target);
                PlayPlayer();
                return;
            }

            double outY = next ? -height : height;
            double inStartY = next ? height : -height;

            var fadeOutTask = VideoContainer.FadeToAsync(0, 150, Easing.CubicIn);
            var slideOutTask = VideoContainer.TranslateToAsync(0, outY, 200, Easing.CubicIn);
            await Task.WhenAll(fadeOutTask, slideOutTask);

            VM.Show(target);
            // let UI/layout settle before resuming playback
            await Task.Yield();
            if (version == _moveVersion)
                PlayPlayer();

            VideoContainer.TranslationY = inStartY;
            VideoContainer.Opacity = 0;

            var fadeInTask = VideoContainer.FadeToAsync(1, 180, Easing.CubicOut);
            var slideInTask = VideoContainer.TranslateToAsync(0, 0, 220, Easing.CubicOut);
            await Task.WhenAll(fadeInTask, slideInTask);

            // slight cooldown to avoid rapid re-entry and let layout settle
            await Task.Delay(120);
        }
        catch (Exception ex)
        {
            // Never leave the video off screen or the page locked
            System.Diagnostics.Debug.WriteLine($"Switch failed: {ex.Message}");
            VideoContainer.TranslationY = 0;
            VideoContainer.Opacity = 1;
        }
        finally
        {
            if (VideoInfoContainer != null)
                VideoInfoContainer.InputTransparent = false;
            _isTransitioning = false;
        }
    }

    private void PausePlayer()
    {
        // With no video loaded there is nothing to pause, and the play icon would stay on screen
        if (Player?.Source != null)
        {
            Player.Pause();
            PlayOverlay.IsVisible = true;
            PauseOverlay.IsVisible = true;
            ProgressContainer.IsVisible = true;
            UpdateProgressFromPlayer();

            // Fade animation for overlay
            PlayOverlay.FadeToAsync(1, 250, Easing.CubicIn);
            PauseOverlay.FadeToAsync(0.35, 250, Easing.CubicIn);
            _isPaused = true;
            Grid.SetRowSpan(VideoInfoBoxViewContainer, 2);
            VideoTitleLabel.LineBreakMode = LineBreakMode.WordWrap;
        }
    }


    private void PlayPlayer()
    {
        if (Player != null)
        {
            Player.Play();
            PlayOverlay.IsVisible = false;
            PlayOverlay.Opacity = 0;
            PauseOverlay.FadeToAsync(0, 200, Easing.CubicOut);
            PauseOverlay.IsVisible = false;
            ProgressContainer.IsVisible = false;
            _isPaused = false;
            Grid.SetRowSpan(VideoInfoBoxViewContainer, 0);
            VideoTitleLabel.LineBreakMode = LineBreakMode.TailTruncation;
        }
    }

    private void OnMediaOpened(object? sender, EventArgs e)
    {
        // A download finished while Settings was open: don't play behind it
        if (!_isOnScreen)
        {
            MainThread.BeginInvokeOnMainThread(PausePlayer);
            return;
        }

        UpdateProgressFromPlayer();
    }

    private void UpdateProgressFromPlayer()
    {
        if (Player == null || ProgressSlider == null) return;
        double durationSeconds = Player.Duration.TotalSeconds;
        if (double.IsInfinity(durationSeconds) || double.IsNaN(durationSeconds) || durationSeconds <= 0)
        {
            // Unknown duration, set a safe max and reset value
            ProgressSlider.Maximum = 1;
            if (!_isDraggingProgress) ProgressSlider.Value = 0;
            return;
        }

        double totalSeconds = durationSeconds;
        double currentSeconds = Player.Position.TotalSeconds;
        if (currentSeconds < 0) currentSeconds = 0;
        if (currentSeconds > totalSeconds) currentSeconds = totalSeconds;
        ProgressSlider.Maximum = totalSeconds;
        if (!_isDraggingProgress)
            ProgressSlider.Value = currentSeconds;
    }

    private void OnProgressDragStarted(object sender, EventArgs e)
    {
        _isDraggingProgress = true;
    }

    private void OnProgressDragCompleted(object sender, EventArgs e)
    {
        if (Player == null) { _isDraggingProgress = false; return; }
        double targetSeconds = ProgressSlider?.Value ?? 0;
        if (targetSeconds < 0) targetSeconds = 0;
        double durationSeconds = Player.Duration.TotalSeconds;
        if (double.IsInfinity(durationSeconds) || double.IsNaN(durationSeconds) || durationSeconds <= 0)
            durationSeconds = 0;
        if (durationSeconds > 0 && targetSeconds > durationSeconds)
            targetSeconds = durationSeconds;
        try
        {
            Player.SeekTo(TimeSpan.FromSeconds(targetSeconds));
            if (ProgressSlider != null)
                ProgressSlider.Value = targetSeconds;
        }
        catch { }
        finally
        {
            _isDraggingProgress = false;
            // Stay paused; user can tap to play
            UpdateProgressFromPlayer();
        }
    }
}