using Loop.Core;
using Xunit;

namespace Loop.Core.Tests;

public class PinTests
{
    [Theory]
    [InlineData("1234", PinProblem.Run)]
    [InlineData("4321", PinProblem.Run)]
    [InlineData("7777", PinProblem.Repeated)]
    [InlineData("0123", PinProblem.Run)]
    [InlineData("12a4", PinProblem.NotFourDigits)]
    [InlineData("123", PinProblem.NotFourDigits)]
    [InlineData("12345", PinProblem.NotFourDigits)]
    [InlineData("", PinProblem.NotFourDigits)]
    [InlineData("1357", PinProblem.None)]
    [InlineData("2580", PinProblem.None)]
    [InlineData("1243", PinProblem.None)]
    public void Pin_rules(string pin, PinProblem expected) => Assert.Equal(expected, PinRules.Check(pin));

    [Fact] public void The_current_pin_is_refused_as_a_new_pin() => Assert.Equal(PinProblem.SameAsCurrent, PinRules.Check("1357", "1357"));

    [Fact]
    public void Hash_is_salted_and_verifies()
    {
        string a = PinHasher.Hash("1357"), b = PinHasher.Hash("1357");
        Assert.NotEqual(a, b);
        Assert.DoesNotContain("1357", a);
        Assert.True(PinHasher.Verify("1357", a));
        Assert.False(PinHasher.Verify("1358", a));
        Assert.False(PinHasher.Verify("1357", null));
        Assert.False(PinHasher.Verify("1357", "garbage"));
    }

    [Fact]
    public void Five_wrong_tries_lock_for_five_minutes_and_survive_a_restart()
    {
        string hash = PinHasher.Hash("1357");
        DateTime t = new(2026, 12, 25, 10, 0, 0, DateTimeKind.Utc);
        PinLock l = new();
        for (int i = 0; i < 4; i++) { Assert.False(l.TryUnlock("0000", hash, t)); Assert.False(l.IsLocked(t)); }
        Assert.False(l.TryUnlock("0000", hash, t));
        Assert.True(l.IsLocked(t));

        // even the right PIN is refused while locked
        Assert.False(l.TryUnlock("1357", hash, t.AddMinutes(4)));

        // restart: state is read back from the saved string
        PinLock restored = PinLock.Parse(l.Serialize());
        Assert.True(restored.IsLocked(t.AddMinutes(4)));
        Assert.False(restored.TryUnlock("1357", hash, t.AddMinutes(4.5)));
        Assert.True(restored.TryUnlock("1357", hash, t.AddMinutes(5.1)));
        Assert.False(restored.IsLocked(t.AddMinutes(5.1)));
        Assert.Equal(0, restored.Failures);
    }

    [Fact]
    public void A_right_pin_clears_earlier_failures()
    {
        string hash = PinHasher.Hash("1357");
        PinLock l = new(); DateTime t = DateTime.UtcNow;
        l.TryUnlock("0000", hash, t); l.TryUnlock("0000", hash, t);
        Assert.True(l.TryUnlock("1357", hash, t));
        Assert.Equal(0, l.Failures);
    }

    [Fact] public void Bad_saved_state_means_no_lock() => Assert.False(PinLock.Parse("nonsense").IsLocked(DateTime.UtcNow));
}

public class ServerAddressTests
{
    [Theory]
    [InlineData("https://loop.example.com", "https://loop.example.com")]
    [InlineData("loop.example.com", "https://loop.example.com")]
    [InlineData("  https://loop.example.com/  ", "https://loop.example.com")]
    [InlineData("https://loop.example.com:8443/some/path?x=1", "https://loop.example.com:8443")]
    [InlineData("http://loop.example.com", null)]
    [InlineData("ftp://loop.example.com", null)]
    [InlineData("", null)]
    [InlineData("https://", null)]
    [InlineData("not a url", null)]
    [InlineData("https://user:pw@loop.example.com", null)]
    public void Https_only(string input, string? expected) => Assert.Equal(expected, ServerAddress.Normalize(input));
}

public class LimitTests
{
    private static readonly DateOnly Today = new(2026, 12, 25);

    [Theory]
    [InlineData("3-4", null, 15)]
    [InlineData("5-8", 15, 30)]
    [InlineData("9-12", 20, 40)]
    public void Starting_values(string age, int? loop, int learn) => Assert.Equal((loop, learn), LimitRanges.Starting(age));

    [Fact]
    public void Steps_stay_in_range_and_loop_goes_off_below_five()
    {
        Assert.Null(LimitRanges.StepLoop(5, -1));
        Assert.Equal(5, LimitRanges.StepLoop(null, +1));
        Assert.Equal(30, LimitRanges.StepLoop(30, +1));
        Assert.Equal(10, LimitRanges.StepLearn(10, -1));
        Assert.Equal(60, LimitRanges.StepLearn(60, +1));
        Assert.Equal(35, LimitRanges.StepLearn(30, +1));
    }

    [Fact]
    public void Less_time_applies_now_and_more_time_tomorrow()
    {
        LimitState s = new() { Loop = 15, Learn = 30 };
        s.SetLearn(20, Today); Assert.Equal(20, s.Learn);
        s.SetLearn(45, Today); Assert.Equal(20, s.Learn); Assert.Equal(45, s.ShownLearn);
        s.SetLoop(25, Today); Assert.Equal(15, s.Loop); Assert.Equal(25, s.ShownLoop);

        s.Roll(Today); Assert.Equal(20, s.Learn);
        s.Roll(Today.AddDays(1));
        Assert.Equal(45, s.Learn); Assert.Equal(25, s.Loop); Assert.Null(s.PendingFrom);
    }

    [Fact]
    public void Turning_loop_off_is_immediate_and_turning_it_on_waits()
    {
        LimitState s = new() { Loop = 15, Learn = 30 };
        s.SetLoop(null, Today); Assert.Null(s.Loop);
        s.SetLoop(10, Today); Assert.Null(s.Loop); Assert.Equal(10, s.ShownLoop);
        s.Roll(Today.AddDays(1)); Assert.Equal(10, s.Loop);
    }

    [Fact]
    public void Going_back_down_cancels_a_waiting_increase()
    {
        LimitState s = new() { Loop = 15, Learn = 30 };
        s.SetLearn(50, Today);
        s.SetLearn(25, Today);
        Assert.Equal(25, s.Learn); Assert.Null(s.PendingLearn); Assert.Null(s.PendingFrom);
    }
}

public class ScreenTimeTests
{
    private static readonly DateOnly Today = new(2026, 12, 25);

    [Fact]
    public void Only_playing_time_counts_and_minutes_round_up()
    {
        ScreenTimeState t = new(); t.RollTo(Today);
        t.Add(Mode.Loop, 61);
        Assert.Equal(14, t.MinutesLeft(Mode.Loop, 15));
        Assert.Equal(30, t.MinutesLeft(Mode.Learn, 30));
        t.Add(Mode.Loop, 0); t.Add(Mode.Loop, -5);
        Assert.Equal(61, t.LoopSeconds);
    }

    [Fact]
    public void Using_all_of_loop_leaves_learn_unchanged()
    {
        ScreenTimeState t = new(); t.RollTo(Today);
        t.Add(Mode.Loop, 15 * 60);
        Assert.True(t.IsOut(Mode.Loop, 15));
        Assert.False(t.IsOut(Mode.Learn, 30));
        Assert.Equal(0, t.UsedSeconds(Mode.Learn));
    }

    [Fact]
    public void Loop_stays_closed_all_day_even_after_a_restart_and_opens_tomorrow()
    {
        ScreenTimeState t = new(); t.RollTo(Today);
        t.Add(Mode.Loop, 15 * 60);
        Assert.True(t.CloseLoopIfOut(15, Today));

        ScreenTimeState back = System.Text.Json.JsonSerializer.Deserialize<ScreenTimeState>(System.Text.Json.JsonSerializer.Serialize(t))!;
        back.RollTo(Today);
        Assert.True(back.LoopClosedToday(Today));
        Assert.True(back.CloseLoopIfOut(30, Today));   // more time today doesn't reopen it
        back.RollTo(Today.AddDays(1));
        Assert.False(back.LoopClosedToday(Today.AddDays(1)));
        Assert.Equal(0, back.LoopSeconds);
    }

    [Fact]
    public void The_higher_of_phone_and_server_minutes_wins_and_two_phones_share_one_limit()
    {
        ScreenTimeState t = new(); t.RollTo(Today);
        t.Add(Mode.Learn, 120);
        t.MergeServer(loopSeconds: 0, learnSeconds: 600);
        Assert.Equal(600, t.UsedSeconds(Mode.Learn));
        t.Add(Mode.Learn, 60);
        Assert.Equal(660, t.UsedSeconds(Mode.Learn));
        t.MergeServer(0, 100);
        Assert.Equal(660, t.UsedSeconds(Mode.Learn));
    }

    [Fact]
    public void Loop_off_counts_as_out_and_amber_is_five_or_less()
    {
        ScreenTimeState t = new(); t.RollTo(Today);
        Assert.True(t.IsOut(Mode.Loop, null));
        Assert.True(ScreenTimeState.IsAmber(5)); Assert.True(ScreenTimeState.IsAmber(1));
        Assert.False(ScreenTimeState.IsAmber(6)); Assert.False(ScreenTimeState.IsAmber(0));
    }

    [Fact]
    public void A_new_day_starts_at_zero()
    {
        ScreenTimeState t = new(); t.RollTo(Today);
        t.Add(Mode.Learn, 300); t.MergeServer(0, 400);
        t.RollTo(Today.AddDays(1));
        Assert.Equal(0, t.UsedSeconds(Mode.Learn));
    }
}

public class ShuffleTests
{
    [Fact]
    public void No_video_repeats_within_the_last_ten()
    {
        int[] ids = Enumerable.Range(1, 25).ToArray();
        LoopShuffle s = new(new Random(7));
        List<int> shown = [];
        for (int i = 0; i < 500; i++)
        {
            int v = s.Next(ids)!.Value;
            Assert.DoesNotContain(v, shown.Skip(Math.Max(0, shown.Count - 10)));
            shown.Add(v);
        }
    }

    [Fact]
    public void Few_videos_still_work_and_never_repeat_back_to_back_when_there_are_two_or_more()
    {
        LoopShuffle one = new(new Random(1));
        Assert.Equal(5, one.Next([5])); Assert.Equal(5, one.Next([5]));
        LoopShuffle three = new(new Random(2));
        int? last = null;
        for (int i = 0; i < 100; i++) { int v = three.Next([1, 2, 3])!.Value; Assert.NotEqual(last, v); last = v; }
        Assert.Null(new LoopShuffle().Next([]));
    }

    [Fact]
    public void Swiping_back_goes_to_the_previous_video_and_forward_replays_it()
    {
        int[] ids = Enumerable.Range(1, 20).ToArray();
        LoopShuffle s = new(new Random(3));
        int a = s.Next(ids)!.Value, b = s.Next(ids)!.Value, c = s.Next(ids)!.Value;
        Assert.Equal(b, s.Previous()); Assert.Equal(a, s.Previous());
        Assert.Equal(b, s.Next(ids)); Assert.Equal(c, s.Next(ids));
    }

    [Fact]
    public void A_deleted_video_is_never_picked()
    {
        LoopShuffle s = new(new Random(4));
        for (int i = 0; i < 50; i++) Assert.NotEqual(2, s.Next([1, 3, 4])!.Value);
    }
}

public class LessonRuleTests
{
    private static LessonInfo L(int id, string[] ages, params int[] steps) => new(id, 1, "L" + id, ages, 5, "", false, steps);

    [Fact]
    public void Each_age_group_sees_only_its_lessons()
    {
        var all = new[] { L(1, ["3-4"]), L(2, ["5-8"]), L(3, ["5-8", "9-12"]), L(4, ["9-12"]) };
        Assert.Equal([1], LessonRules.ForAge(all, "3-4").Select(l => l.Id));
        Assert.Equal([2, 3], LessonRules.ForAge(all, "5-8").Select(l => l.Id));
        Assert.Equal([3, 4], LessonRules.ForAge(all, "9-12").Select(l => l.Id));
    }

    [Fact]
    public void A_lesson_starts_only_when_every_step_is_saved()
    {
        var lesson = L(1, ["5-8"], 10, 11, 12);
        Assert.True(LessonRules.CanStart(lesson, _ => true));
        Assert.False(LessonRules.CanStart(lesson, id => id != 12));
        Assert.False(LessonRules.CanStart(L(2, ["5-8"], 10), _ => true));
        Assert.False(LessonRules.CanStart(L(3, ["5-8"], 1, 2, 3, 4), _ => true));
    }

    [Fact]
    public void Home_offers_the_unfinished_lesson_with_carry_on()
    {
        var progress = new (int, int, bool, DateTime)[]
        {
            (1, 3, true, new DateTime(2026,12,20)),
            (2, 1, false, new DateTime(2026,12,24)),
            (3, 1, false, new DateTime(2026,12,22)),
        };
        Assert.Equal((2, 1), LessonRules.Unfinished(progress, _ => 3));
        Assert.Null(LessonRules.Unfinished([(1, 0, false, DateTime.UtcNow)], _ => 3));
        Assert.Null(LessonRules.Unfinished([], _ => 3));
    }
}

public class ErasePlanTests
{
    [Fact]
    public void Sign_out_keeps_the_server_address_and_todays_minutes()
    {
        Assert.DoesNotContain(Keys.ServerAddress, ErasePlan.SignOutPreferences);
        Assert.DoesNotContain(Keys.ScreenTime, ErasePlan.SignOutPreferences);
        Assert.DoesNotContain(Keys.UnsentUsage, ErasePlan.SignOutPreferences);
        Assert.DoesNotContain(Keys.UnsentProgress, ErasePlan.SignOutPreferences);
        Assert.False(ErasePlan.ClearsEverything(EraseKind.SignOut));
        Assert.True(ErasePlan.KeepsServerAddress(EraseKind.SignOut));
    }

    [Fact]
    public void Sign_out_removes_sign_in_pin_and_the_child_settings_by_name()
    {
        foreach (string k in new[] { Keys.UserEmail, Keys.ChildId, Keys.ChildAge, Keys.Limits, Keys.LastChange, Keys.PinFailures })
            Assert.Contains(k, ErasePlan.SignOutPreferences);
        Assert.Contains(Keys.PinHash, Keys.SecureKeys);
        Assert.Contains(Keys.RefreshToken, Keys.SecureKeys);
    }

    [Fact]
    public void Full_reset_clears_everything_and_goes_back_to_server_setup()
    {
        Assert.True(ErasePlan.ClearsEverything(EraseKind.FullReset));
        Assert.False(ErasePlan.KeepsServerAddress(EraseKind.FullReset));
        Assert.False(ErasePlan.KeepsTodaysMinutes(EraseKind.FullReset));
        Assert.Equal(1, ErasePlan.NextScreen(EraseKind.FullReset));
        Assert.Equal(2, ErasePlan.NextScreen(EraseKind.SignOut));
    }
}
