using Loop.Core;

namespace Loop.MAUI.Services;

/// <summary>
/// Counts only playing video, one second at a time. Loop at zero stops at once and stays closed for the day.
/// Learn at zero finishes the current step first: the screen is told through <see cref="LearnRanOut"/> and decides when to stop.
/// </summary>
public class ScreenTimeService
{
    private readonly Session _session;
    private readonly SyncEngine _sync;
    private IDispatcherTimer? _timer;
    private Mode? _playing;
    private DateTime _lastTick;
    private int _saveCounter, _sendCounter;

    public event Action? Changed;
    public event Action? LoopClosed;
    public event Action? LearnRanOut;
    private bool _learnOutRaised;

    public ScreenTimeService(Session session, SyncEngine sync) { _session = session; _sync = sync; }

    public bool IsPlaying => _playing != null;

    /// <summary>The screen calls this when its video starts or stops playing. Paused, loading and making time never count.</summary>
    public void SetPlaying(Mode mode, bool playing)
    {
        if (playing)
        {
            if (_playing == mode) return;
            Flush();
            _playing = mode;
            _lastTick = DateTime.UtcNow;
            _learnOutRaised = false;
            EnsureTimer();
            _timer!.Start();
        }
        else if (_playing == mode)
        {
            Flush();
            _playing = null;
            _timer?.Stop();
            _session.SaveTime();
        }
    }

    public void StopAll()
    {
        if (_playing != null) SetPlaying(_playing.Value, false);
    }

    private void EnsureTimer()
    {
        if (_timer != null) return;
        _timer = Application.Current!.Dispatcher.CreateTimer();
        _timer.Interval = TimeSpan.FromSeconds(1);
        _timer.Tick += (_, _) => Tick();
    }

    private void Flush()
    {
        if (_playing == null) return;
        DateTime now = DateTime.UtcNow;
        double seconds = Math.Min((now - _lastTick).TotalSeconds, 5);   // a long gap (phone asleep) isn't playing time
        _lastTick = now;
        _session.Time.Add(_playing.Value, seconds);
    }

    private void Tick()
    {
        if (_playing == null) return;
        Mode mode = _playing.Value;
        Flush();
        DateOnly today = FamilyClock.Today();
        if (++_saveCounter >= 10) { _saveCounter = 0; _session.SaveTime(); }
        if (++_sendCounter >= 60) { _sendCounter = 0; _ = _sync.SendUsageAsync(); }
        Changed?.Invoke();

        if (mode == Mode.Loop)
        {
            if (_session.Time.CloseLoopIfOut(_session.Limits.Loop, today))
            {
                SetPlaying(Mode.Loop, false);
                _session.SaveTime();
                LoopClosed?.Invoke();
            }
        }
        else if (!_learnOutRaised && _session.Time.IsOut(Mode.Learn, _session.Limits.Learn))
        {
            _learnOutRaised = true;
            LearnRanOut?.Invoke();
        }
    }

    public bool LearnOut => _session.Time.IsOut(Mode.Learn, _session.Limits.Learn);
    public bool LoopOut => _session.LoopClosed;
}
