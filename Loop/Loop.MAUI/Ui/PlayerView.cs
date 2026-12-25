using CommunityToolkit.Maui.Core;
using CommunityToolkit.Maui.Core.Primitives;
using CommunityToolkit.Maui.Views;
using Microsoft.Maui.Controls.Shapes;

namespace Loop.MAUI.Ui;

public static class Motion
{
    /// <summary>False when the phone has animations turned off, so we swap instantly.</summary>
    public static bool Enabled
    {
        get
        {
#if ANDROID
            try
            {
                var ctx = Android.App.Application.Context;
                return Android.Provider.Settings.Global.GetFloat(ctx.ContentResolver, Android.Provider.Settings.Global.AnimatorDurationScale, 1f) > 0f;
            }
            catch (Exception) { return true; }
#else
            return true;
#endif
        }
    }
}

/// <summary>
/// The one player used by Loop and Learn. Portrait, AspectFit.
/// Swipe out: slide 200 ms + fade 150 ms CubicIn. Swipe in: slide 220 ms + fade 180 ms CubicOut, after MediaOpened.
/// Then input is ignored for 120 ms. A drag under 70 px springs back in 220 ms.
/// Pause dims to 35% in 250 ms; resume fades out in 200 ms, then hides. Step finished dims to 60%.
/// </summary>
public class PlayerView : ContentView
{
    private const double SwipeDistance = 70;
    private readonly MediaElement _player;
    private readonly Grid _stage = new();
    private readonly BoxView _dim = new() { BackgroundColor = Colors.Black, Opacity = 0, IsVisible = false, InputTransparent = true };
    private readonly View _playIcon;
    private bool _busy;
    private bool _opened;
    private TaskCompletionSource? _openedSignal;
    private double _dragY;

    public event Action<bool>? PlayingChanged;
    public event Action? Ended;
    public event Action<bool>? Swiped;      // true = up (next)
    public event Action? Tapped;
    public event Action? Failed;

    public bool CanSwipe { get; set; } = true;
    public bool IsPaused { get; private set; }
    public bool IsPlaying => _player.CurrentState == MediaElementState.Playing;
    public bool HasSource => _player.Source != null;
    public TimeSpan Position => _player.Position;

    public PlayerView(bool loop)
    {
        BackgroundColor = Theme.ChildBg;
        _player = new MediaElement
        {
            ShouldAutoPlay = false,
            ShouldLoopPlayback = loop,
            ShouldShowPlaybackControls = false,
            ShouldKeepScreenOn = true,
            Aspect = Aspect.AspectFit,
            HorizontalOptions = LayoutOptions.Fill,
            VerticalOptions = LayoutOptions.Fill,
            InputTransparent = true,
        };
        _player.MediaOpened += (_, _) => { _opened = true; _openedSignal?.TrySetResult(); };
        _player.MediaEnded += (_, _) => MainThread.BeginInvokeOnMainThread(() => Ended?.Invoke());
        _player.MediaFailed += (_, _) => MainThread.BeginInvokeOnMainThread(() => { _openedSignal?.TrySetResult(); Failed?.Invoke(); });
        _player.StateChanged += (_, e) =>
        {
            bool playing = e.NewState == MediaElementState.Playing;
            MainThread.BeginInvokeOnMainThread(() => PlayingChanged?.Invoke(playing));
        };

        _playIcon = new Border
        {
            BackgroundColor = Color.FromArgb("#99000000"), WidthRequest = 88, HeightRequest = 88, StrokeThickness = 0,
            StrokeShape = new RoundRectangle { CornerRadius = 44 }, Opacity = 0, IsVisible = false, InputTransparent = true,
            HorizontalOptions = LayoutOptions.Center, VerticalOptions = LayoutOptions.Center,
            Content = UI.Icon(Icons.Play, Colors.White, 40),
        };

        _stage.Children.Add(_player);
        _stage.Children.Add(_dim);
        _stage.Children.Add(_playIcon);
        Content = _stage;

        TapGestureRecognizer tap = new();
        tap.Tapped += (_, _) => { if (!_busy) Tapped?.Invoke(); };
        GestureRecognizers.Add(tap);

        PanGestureRecognizer pan = new();
        pan.PanUpdated += OnPan;
        GestureRecognizers.Add(pan);
    }

    // ---- loading ----

    /// <summary>Show a video without animating (first load, or Learn steps).</summary>
    public async Task LoadAsync(string path, bool autoplay = true, double speed = 1)
    {
        _opened = false;
        _openedSignal = new TaskCompletionSource();
        _player.Speed = speed;
        _player.Source = MediaSource.FromFile(path);
        await Task.WhenAny(_openedSignal.Task, Task.Delay(6000));
        IsPaused = false;
        HideDim(instant: true);
        if (autoplay) _player.Play();
    }

    /// <summary>Swipe out, load the next file, wait until it is open, swipe in. Never leaves the screen blank or locked.</summary>
    public async Task SwitchAsync(string path, bool next, Action? whileHidden = null)
    {
        if (_busy) return;
        _busy = true;
        try
        {
            double height = Height > 0 ? Height : 800;
            bool animate = Motion.Enabled;
            if (animate)
            {
                await Task.WhenAll(
                    _stage.FadeToAsync(0, 150, Easing.CubicIn),
                    _stage.TranslateToAsync(0, next ? -height : height, 200, Easing.CubicIn));
            }
            _opened = false;
            _openedSignal = new TaskCompletionSource();
            whileHidden?.Invoke();
            _player.Source = MediaSource.FromFile(path);
            IsPaused = false;
            HideDim(instant: true);
            await Task.WhenAny(_openedSignal.Task, Task.Delay(6000));
            _player.Play();
            if (animate)
            {
                _stage.TranslationY = next ? height : -height;
                await Task.WhenAll(
                    _stage.FadeToAsync(1, 180, Easing.CubicOut),
                    _stage.TranslateToAsync(0, 0, 220, Easing.CubicOut));
            }
        }
        catch (Exception)
        {
            // Whatever happens the video must be back on screen
        }
        finally
        {
            _stage.TranslationY = 0; _stage.Opacity = 1;
            await Task.Delay(120);   // ignore input right after a swipe
            _busy = false;
        }
    }

    // ---- controls ----

    public void Play()
    {
        _player.Play();
        IsPaused = false;
        HideDim(instant: false);
    }

    public void Pause(bool showIcon = true)
    {
        _player.Pause();
        IsPaused = true;
        _dim.IsVisible = true;
        _ = _dim.FadeToAsync(0.35, Motion.Enabled ? 250u : 0u, Easing.CubicIn);
        if (showIcon) { _playIcon.IsVisible = true; _ = _playIcon.FadeToAsync(1, Motion.Enabled ? 250u : 0u, Easing.CubicIn); }
    }

    public void TogglePause() { if (IsPaused) Play(); else Pause(); }

    /// <summary>Dims behind the "Is your step done?" card.</summary>
    public void DimForCard()
    {
        _dim.IsVisible = true;
        _ = _dim.FadeToAsync(0.6, Motion.Enabled ? 250u : 0u, Easing.CubicIn);
    }

    public void Replay()
    {
        HideDim(instant: true);
        IsPaused = false;
        _player.SeekTo(TimeSpan.Zero);
        _player.Play();
    }

    public double Speed { get => _player.Speed; set => _player.Speed = value; }

    private async void HideDim(bool instant)
    {
        if (instant || !Motion.Enabled)
        {
            _dim.Opacity = 0; _dim.IsVisible = false; _playIcon.Opacity = 0; _playIcon.IsVisible = false;
            return;
        }
        _ = _playIcon.FadeToAsync(0, 150, Easing.CubicOut);
        await _dim.FadeToAsync(0, 200, Easing.CubicOut);
        _dim.IsVisible = false; _playIcon.IsVisible = false;
    }

    /// <summary>Stop and let go of the file when the screen is left.</summary>
    public void Release()
    {
        try { _player.Stop(); _player.Source = null; } catch (Exception) { }
    }

    public void StopPlaying() { try { _player.Pause(); } catch (Exception) { } }

    // ---- dragging ----

    private async void OnPan(object? sender, PanUpdatedEventArgs e)
    {
        if (_busy || !CanSwipe) return;
        switch (e.StatusType)
        {
            case GestureStatus.Running:
                _dragY = e.TotalY;
                _stage.TranslationY = _dragY * 0.6;
                break;
            case GestureStatus.Completed:
            case GestureStatus.Canceled:
                double dy = _dragY; _dragY = 0;
                if (Math.Abs(dy) >= SwipeDistance && e.StatusType == GestureStatus.Completed)
                {
                    _stage.TranslationY = 0;
                    Swiped?.Invoke(dy < 0);
                }
                else
                {
                    // A short drag springs back
                    await _stage.TranslateToAsync(0, 0, Motion.Enabled ? 220u : 0u, Easing.SpringOut);
                }
                break;
        }
    }
}
