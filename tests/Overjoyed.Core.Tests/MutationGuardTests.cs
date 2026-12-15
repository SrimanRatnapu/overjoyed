using Microsoft.Extensions.Time.Testing;
using Overjoyed.Core;

namespace Overjoyed.Core.Tests;

/// <summary>
/// Tests found by mutation testing: each one fails if a specific small change (a removed line, a flipped condition) is
/// made to the code, where the rest of the suite didn't notice. The comment on each says what it guards.
/// </summary>
public class MutationGuardTests
{
    private readonly FakeTimeProvider _clock = new();

    private sealed class CountingInput : IInputModule
    {
        public int Starts, Stops;
        public bool FailStart;
        public string Id => "fake";
        public string DisplayName => "Fake";
        public IReadOnlyList<string> Triggers => Array.Empty<string>();
        public event Action<Signal>? SignalRaised;
        public void Start() { Starts++; if (FailStart) throw new InvalidOperationException("no driver"); }
        public void Stop() => Stops++;
        public void Raise(Signal s) => SignalRaised?.Invoke(s);
    }

    private sealed class TimersIgnoreDispose(TimeProvider inner) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => inner.GetUtcNow();
        public override long GetTimestamp() => inner.GetTimestamp();
        public override long TimestampFrequency => inner.TimestampFrequency;
        public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period) =>
            new T(inner.CreateTimer(callback, state, dueTime, period));
        private sealed class T(ITimer inner) : ITimer
        {
            public bool Change(TimeSpan d, TimeSpan p) => inner.Change(d, p);
            public void Dispose() { }
            public ValueTask DisposeAsync() => ValueTask.CompletedTask;
        }
    }

    private static Layout One(string trigger, string output, string control, Behavior b = Behavior.Hold) =>
        new() { Bindings = { new Binding { Trigger = trigger, Output = output, Control = control, Behavior = b } } };

    private (Engine, FakeOutput) Running(Layout layout, TimeProvider? time = null)
    {
        var output = new FakeOutput();
        var engine = new Engine(Array.Empty<IInputModule>(), new[] { output }, time: time ?? _clock);
        engine.Start();
        engine.UseLayout(layout);
        output.Calls.Clear();
        return (engine, output);
    }

    [Fact] // Engine.cs:201 _activeTriggers.Remove: a released slice must not be re-pressed by a layout switch (stuck key)
    public void a_released_trigger_isnt_pressed_again_by_a_layout_switch()
    {
        var (engine, output) = Running(One("dial.north", "fake", "A"));
        engine.Handle(new Signal("dial.north", SignalKind.Press));
        engine.Handle(new Signal("dial.north", SignalKind.Release));
        engine.UseLayout(One("dial.north", "fake", "B"));
        Assert.Equal(new[] { "press A", "release A" }, output.Calls);
    }

    [Fact] // Engine.cs:202 _lastMoves.Remove on centre: a stick back in the centre must stay centred after a switch
    public void a_centred_stick_isnt_pushed_again_by_a_layout_switch()
    {
        var (engine, output) = Running(One("pad.stick", "fake", "LeftStick"));
        engine.Handle(new Signal("pad.stick", SignalKind.Move, 1, 0));
        engine.Handle(new Signal("pad.stick", SignalKind.Move, 0, 0));
        engine.UseLayout(One("pad.stick", "fake", "RightStick"));
        Assert.Equal(new[] { "move LeftStick 1 0", "move LeftStick 0 0" }, output.Calls);
    }

    [Fact] // a hold still held stays down (no release and press again) in a layout that holds the same control
    public void a_hold_still_held_stays_down_after_switching_to_a_layout_with_the_same_control()
    {
        var layout = One("dial.north", "fake", "A");
        var (engine, output) = Running(layout);
        engine.Handle(new Signal("dial.north", SignalKind.Press));
        engine.UseLayout(layout.Clone());
        Assert.Equal(new[] { "press A" }, output.Calls);
        engine.Handle(new Signal("dial.north", SignalKind.Release));
        Assert.Equal("release A", output.Calls[^1]);
    }

    [Fact] // Engine.cs:300 _taps.Remove when a tap ends: a later tap is a plain press, no release-and-gap
    public void a_tap_after_the_first_one_ended_presses_at_once()
    {
        var (engine, output) = Running(One("dial.north", "fake", "A", Behavior.Tap));
        engine.Handle(new Signal("dial.north", SignalKind.Press));
        for (int i = 0; i < 40; i++) _clock.Advance(TimeSpan.FromMilliseconds(5)); // past TapTime and TapGap
        engine.Handle(new Signal("dial.north", SignalKind.Press));
        Assert.Equal(new[] { "press A", "release A", "press A" }, output.Calls);
    }

    [Fact] // Engine.cs:290 || -> && and :258 earlier.Timer.Dispose: a real timer may fire after Dispose
    public void a_stale_tap_timer_doesnt_cut_the_newer_tap_short()
    {
        var (engine, output) = Running(One("dial.north", "fake", "A", Behavior.Tap), new TimersIgnoreDispose(_clock));
        engine.Handle(new Signal("dial.north", SignalKind.Press));      // down at 0, due up at 50
        _clock.Advance(TimeSpan.FromMilliseconds(10));
        engine.Handle(new Signal("dial.north", SignalKind.Press));      // queued: up at 50, down again at 90, up at 140
        for (int i = 0; i < 25; i++) _clock.Advance(TimeSpan.FromMilliseconds(5)); // to 135: stale timers fired
        Assert.Equal(new[] { "press A", "release A", "press A" }, output.Calls);
        _clock.Advance(TimeSpan.FromMilliseconds(5));
        Assert.Equal(new[] { "press A", "release A", "press A", "release A" }, output.Calls);
    }

    [Fact] // Engine.cs:133, :153, :154, :146, :100 subscription bookkeeping and restart
    public void inputs_are_stopped_and_a_restart_handles_each_signal_once()
    {
        var input = new CountingInput();
        var output = new FakeOutput();
        var engine = new Engine(new[] { input }, new[] { output }, time: _clock);
        engine.UseLayout(One("fake.go", "fake", "A", Behavior.Toggle));
        engine.Start();
        engine.Start();
        engine.Stop();
        engine.Stop();
        Assert.Equal(1, input.Starts);
        Assert.Equal(1, input.Stops);
        engine.Start();
        output.Calls.Clear();
        input.Raise(new Signal("fake.go", SignalKind.Press)); // handled twice = toggled on and off
        Assert.Equal(new[] { "press A" }, output.Calls);
    }

    [Fact] // Engine.cs:133 -= -> += on a failed input start
    public void an_input_that_failed_to_start_isnt_listened_to_at_all()
    {
        var input = new CountingInput { FailStart = true };
        var output = new FakeOutput();
        var engine = new Engine(new[] { input }, new[] { output }, time: _clock);
        engine.UseLayout(One("fake.go", "fake", "A", Behavior.Toggle));
        engine.Start();
        output.Calls.Clear();
        input.Raise(new Signal("fake.go", SignalKind.Press));
        Assert.Empty(output.Calls);
    }

    [Fact] // Engine.cs:119/161: a stick pushed before Stop isn't pushed again by a layout set before the next Start
    public void Stop_forgets_sticks()
    {
        var (engine, output) = Running(One("pad.stick", "fake", "LeftStick"));
        engine.Handle(new Signal("pad.stick", SignalKind.Move, 1, 0));
        engine.Stop();
        output.Calls.Clear();
        engine.UseLayout(One("pad.stick", "fake", "LeftStick"));
        Assert.Empty(output.Calls);
    }

    private static (double X, double Y) At(double degrees, double radius = 100)
    {
        var rad = degrees * Math.PI / 180;
        return (radius * Math.Sin(rad), -radius * Math.Cos(rad));
    }

    [Theory] // DialInput.cs:377-379 IsNear is only tested for slice 0
    [InlineData(1, 90 + 52, true)]
    [InlineData(1, 90 + 54, false)]
    [InlineData(1, 0, false)]
    [InlineData(2, 180, true)]
    [InlineData(3, 270 - 52, true)]
    [InlineData(3, 0, false)]
    public void IsNear_works_for_every_slice(int slice, double degrees, bool near)
    {
        var (x, y) = At(degrees);
        Assert.Equal(near, DialMath.IsNear(x, y, slice, 4, 30, 8));
    }

    [Fact] // same, through the dial: from east straight to north must press north
    public void from_east_straight_up_presses_north()
    {
        var dial = new DialInput(_clock);
        var signals = new List<Signal>();
        dial.SignalRaised += signals.Add;
        var (ex, ey) = At(90); dial.PointerMoved(ex, ey);
        var (nx, ny) = At(0); dial.PointerMoved(nx, ny);
        Assert.Equal(0, dial.CurrentSlice);
    }

    [Fact] // DialInput.cs:236 changed: leaving a waiting slice for the centre must raise StateChanged (UI clears the ring)
    public void leaving_a_waiting_slice_raises_StateChanged()
    {
        var dial = new DialInput(_clock) { DwellTime = TimeSpan.FromMilliseconds(500) };
        dial.PointerMoved(0, -100);
        int changes = 0;
        dial.StateChanged += () => changes++;
        dial.PointerMoved(0, 0);
        Assert.Equal(1, changes);
        Assert.Null(dial.PendingDwell);
    }

    [Fact] // DialInput.cs:206 ComeBack's CancelPending: after the late press nothing is waiting any more
    public void a_dwell_that_ended_while_away_presses_once_on_return_and_isnt_pending()
    {
        var dial = new DialInput(_clock) { DwellTime = TimeSpan.FromMilliseconds(500), GraceTime = TimeSpan.FromMilliseconds(200) };
        var signals = new List<Signal>();
        dial.SignalRaised += signals.Add;
        dial.PointerMoved(0, -100);
        _clock.Advance(TimeSpan.FromMilliseconds(450));
        dial.PointerMoved(100, 0);                     // twitch east
        _clock.Advance(TimeSpan.FromMilliseconds(100)); // dwell due while away
        dial.PointerMoved(0, -100);                    // back: presses now
        Assert.Null(dial.PendingDwell);
        dial.PointerMoved(100, 0);                     // another twitch and back
        _clock.Advance(TimeSpan.FromMilliseconds(50));
        dial.PointerMoved(0, -100);
        Assert.Single(signals);
    }

    [Fact] // DialPlacement.cs:55-56
    public void AtEdge_sees_every_edge_and_only_the_edges()
    {
        var b = new ScreenRect(0, 0, 1000, 800);
        Assert.True(DialPlacement.AtEdge(new DialPosition(740, 300), 260, b));
        Assert.True(DialPlacement.AtEdge(new DialPosition(300, 540), 260, b));
        Assert.True(DialPlacement.AtEdge(new DialPosition(0, 300), 260, b));
        Assert.True(DialPlacement.AtEdge(new DialPosition(300, 0), 260, b));
        Assert.False(DialPlacement.AtEdge(new DialPosition(739, 539), 260, b));
        Assert.False(DialPlacement.AtEdge(new DialPosition(1, 1), 260, b));
    }

    [Fact] // Layout.cs:110 First(): LayoutEditorWindow does result.Find(name) ?? _entries[0]
    public void Find_gives_null_for_an_unknown_name() =>
        Assert.Null(new LayoutLoadResult(new[] { new StoredLayout(new Layout { Name = "A" }, "a.json", true, false) }, []).Find("B"));

    [Fact] // AppSettings.cs:146 overwrite: true
    public void the_backup_of_a_broken_settings_file_is_the_latest_one()
    {
        var folder = Path.Combine(Path.GetTempPath(), "oj-k44-" + Guid.NewGuid());
        Directory.CreateDirectory(folder);
        try
        {
            var store = new SettingsStore(Path.Combine(folder, "settings.json"));
            File.WriteAllText(store.Path, "{ broken 1");
            store.Load();
            File.WriteAllText(store.Path, "{ broken 2");
            store.Load();
            Assert.Equal("{ broken 2", File.ReadAllText(store.BackupPath));
        }
        finally { Directory.Delete(folder, true); }
    }

    [Fact] // AppSettings.cs:170/172 retries: a file busy for a moment is still read
    public void a_settings_file_busy_for_a_moment_is_still_read()
    {
        var folder = Path.Combine(Path.GetTempPath(), "oj-k45-" + Guid.NewGuid());
        Directory.CreateDirectory(folder);
        try
        {
            var store = new SettingsStore(Path.Combine(folder, "settings.json"));
            File.WriteAllText(store.Path, "{ \"dialSize\": 300 }");
            var handle = File.Open(store.Path, FileMode.Open, FileAccess.ReadWrite, FileShare.None);
            var unlock = new Thread(() => { Thread.Sleep(150); handle.Dispose(); });
            unlock.Start();
            var settings = store.Load(out var problem);
            unlock.Join();
            Assert.Null(problem);
            Assert.Equal(300, settings.DialSize);
        }
        finally { Directory.Delete(folder, true); }
    }

    [Fact] // LayoutDraft adjacent duplicate (was a survivor at 61de6f8)
    public void Check_finds_a_duplicate_right_after_the_original()
    {
        var b = new Binding { Trigger = "dial.north", Output = "keyboard", Control = "W" };
        var draft = new LayoutDraft(new Layout { Name = "X", Bindings = { b, b.Clone() } });
        Assert.Contains("Binding 2 does the same as binding 1.", draft.Check([]));
    }

    // ---- Two real bugs mutation testing found (fixed) ----

    [Fact]
    public void three_quick_taps_are_three_presses()
    {
        var (engine, output) = Running(One("dial.north", "fake", "A", Behavior.Tap));
        engine.Handle(new Signal("dial.north", SignalKind.Press));
        _clock.Advance(TimeSpan.FromMilliseconds(10));
        engine.Handle(new Signal("dial.north", SignalKind.Press)); // gap until 30
        _clock.Advance(TimeSpan.FromMilliseconds(10));
        engine.Handle(new Signal("dial.north", SignalKind.Press)); // during the gap
        for (int i = 0; i < 30; i++) _clock.Advance(TimeSpan.FromMilliseconds(10));
        Assert.Equal(3, output.Calls.Count(c => c == "press A"));
    }

    [Fact]
    public void turning_dwell_off_while_the_pointer_twitched_away_doesnt_press_the_slice_it_left()
    {
        var dial = new DialInput(_clock) { DwellTime = TimeSpan.FromMilliseconds(500), GraceTime = TimeSpan.FromMilliseconds(200) };
        var signals = new List<Signal>();
        dial.SignalRaised += signals.Add;
        dial.PointerMoved(0, -100);   // north waiting
        dial.PointerMoved(0, 0);      // twitch to the centre (grace)
        dial.DwellTime = TimeSpan.Zero;
        _clock.Advance(TimeSpan.FromMilliseconds(300)); // stayed in the centre
        Assert.Null(dial.CurrentSlice);
        Assert.DoesNotContain(signals, s => s.Kind == SignalKind.Press);
    }

    private sealed class Throwing(string id) : IOutputModule
    {
        public bool FailRelease, FailMove, FailPress;
        public List<string> Calls { get; } = new();
        public string Id => id;
        public string DisplayName => id;
        public IReadOnlyList<string> Controls => Array.Empty<string>();
        public void Start() { }
        public void Stop() { }
        public void Press(string c) { if (FailPress) throw new InvalidOperationException("gone"); Calls.Add($"press {c}"); }
        public void Release(string c) { if (FailRelease) throw new InvalidOperationException("gone"); Calls.Add($"release {c}"); }
        public void Move(string c, float x, float y) { if (FailMove) throw new InvalidOperationException("gone"); Calls.Add(FormattableString.Invariant($"move {c} {x} {y}")); }
    }

    [Fact] // Engine NextTapStep Safely around Release (timer thread: with the real clock an exception kills the app)
    public void a_tap_whose_release_fails_on_the_timer_is_logged_not_thrown()
    {
        var pad = new Throwing("pad") { FailRelease = true };
        var engine = new Engine(Array.Empty<IInputModule>(), new[] { pad }, time: _clock);
        var logs = new List<string>();
        engine.Log += logs.Add;
        engine.Start();
        engine.UseLayout(One("dial.north", "pad", "A", Behavior.Tap));
        engine.Handle(new Signal("dial.north", SignalKind.Press));
        _clock.Advance(TimeSpan.FromMilliseconds(100));
        Assert.Contains(logs, l => l.Contains("pad A failed"));
    }

    [Fact] // Engine NextTapStep Safely around the gap's Press
    public void a_tap_whose_gap_press_fails_on_the_timer_is_logged_not_thrown()
    {
        var pad = new Throwing("pad");
        var engine = new Engine(Array.Empty<IInputModule>(), new[] { pad }, time: _clock);
        var logs = new List<string>();
        engine.Log += logs.Add;
        engine.Start();
        engine.UseLayout(One("dial.north", "pad", "A", Behavior.Tap));
        engine.Handle(new Signal("dial.north", SignalKind.Press));
        engine.Handle(new Signal("dial.north", SignalKind.Press)); // second tap: queued for after the gap
        pad.FailPress = true;
        for (int i = 0; i < 30; i++) _clock.Advance(TimeSpan.FromMilliseconds(5));
        Assert.Contains(logs, l => l.Contains("pad A failed"));
    }

    [Fact] // ReleaseAll Safely around centring
    public void a_stick_that_fails_to_centre_doesnt_keep_the_other_stick_pushed()
    {
        var bad = new Throwing("bad");
        var good = new FakeOutput("good");
        var engine = new Engine(Array.Empty<IInputModule>(), new IOutputModule[] { bad, good }, time: _clock);
        engine.Start();
        engine.UseLayout(new Layout { Bindings = {
            new Binding { Trigger = "pad.stick", Output = "bad", Control = "LeftStick" },
            new Binding { Trigger = "pad.stick", Output = "good", Control = "LeftStick" } } });
        engine.Handle(new Signal("pad.stick", SignalKind.Move, 1, 0));
        engine.Handle(new Signal("pad.stick", SignalKind.Move, 0.5f, 0));
        bad.FailMove = true;
        engine.Stop(); // must not throw
        Assert.Contains("move LeftStick 0 0", good.Calls);
    }

    [Fact] // UseLayout re-apply without Safely
    public void a_failing_output_during_a_layout_switch_doesnt_skip_the_other_held_bindings()
    {
        var bad = new Throwing("bad") { FailPress = true };
        var good = new FakeOutput("good");
        var engine = new Engine(Array.Empty<IInputModule>(), new IOutputModule[] { bad, good }, time: _clock);
        engine.Start();
        engine.UseLayout(One("dial.north", "good", "W"));
        engine.Handle(new Signal("dial.north", SignalKind.Press));
        engine.UseLayout(new Layout { Bindings = {
            new Binding { Trigger = "dial.north", Output = "bad", Control = "A" },
            new Binding { Trigger = "dial.north", Output = "good", Control = "S" } } }); // must not throw
        Assert.Equal("press S", good.Calls[^1]);
    }

    [Fact] // case-insensitive trigger and output ids
    public void trigger_and_output_ids_ignore_letter_case()
    {
        var output = new FakeOutput("keyboard");
        var engine = new Engine(Array.Empty<IInputModule>(), new[] { output }, time: _clock);
        engine.Start();
        engine.UseLayout(One("Dial.North", "Keyboard", "W"));
        engine.Handle(new Signal("dial.north", SignalKind.Press));
        Assert.Equal("press W", output.Calls[^1]);
    }

    [Fact] // LayoutStore.TryLoad: a file that can't be opened is a problem, the rest still load
    public void a_locked_layout_file_is_a_problem_not_a_crash()
    {
        var folder = Path.Combine(Path.GetTempPath(), "oj-k55-" + Guid.NewGuid());
        Directory.CreateDirectory(folder);
        try
        {
            var store = new LayoutStore(folder);
            store.Save(new Layout { Name = "Good" }, null);
            File.WriteAllText(Path.Combine(folder, "locked.json"), "{ \"name\": \"Locked\" }");
            using (File.Open(Path.Combine(folder, "locked.json"), FileMode.Open, FileAccess.ReadWrite, FileShare.None))
            {
                var result = store.LoadAll();
                Assert.Equal(new[] { "Good" }, result.Layouts.Select(l => l.Name));
                Assert.Single(result.Problems);
            }
        }
        finally { Directory.Delete(folder, true); }
    }

    [Fact] // ForegroundPoller: Stop must not wait for a slow read (the existing test's Assert inside the reader is swallowed)
    public void Stop_returns_while_a_read_is_still_going()
    {
        using var reading = new ManualResetEventSlim();
        using var finishRead = new ManualResetEventSlim();
        var poller = new ForegroundPoller(() => { reading.Set(); finishRead.Wait(TimeSpan.FromSeconds(10)); return "notepad"; }, _clock);
        poller.Start();
        var tick = new Thread(() => _clock.Advance(TimeSpan.FromMilliseconds(500)));
        tick.Start();
        Assert.True(reading.Wait(TimeSpan.FromSeconds(5)));
        var stop = new Thread(poller.Stop);
        stop.Start();
        var returned = stop.Join(TimeSpan.FromSeconds(2));
        finishRead.Set();
        tick.Join();
        stop.Join();
        Assert.True(returned, "Stop waited for the read");
    }

    private DialInput GraceDial(int dwellMs, List<Signal> signals)
    {
        var dial = new DialInput(_clock) { DwellTime = TimeSpan.FromMilliseconds(dwellMs), GraceTime = TimeSpan.FromMilliseconds(200) };
        dial.SignalRaised += signals.Add;
        return dial;
    }

    [Fact] // DialInput.ComeBack: only a dwell that was DUE while away presses on return
    public void a_twitch_and_back_before_the_dwell_ends_doesnt_press_early()
    {
        var signals = new List<Signal>();
        var dial = GraceDial(500, signals);
        dial.PointerMoved(0, -100);
        _clock.Advance(TimeSpan.FromMilliseconds(100));
        dial.PointerMoved(100, 0);
        _clock.Advance(TimeSpan.FromMilliseconds(50));
        dial.PointerMoved(0, -100);
        Assert.Empty(signals);
        _clock.Advance(TimeSpan.FromMilliseconds(350));
        Assert.Single(signals);
    }

    [Fact] // DialInput.Go: the grace timer goes where the pointer is NOW, not where it first twitched to
    public void after_the_grace_time_the_slice_the_pointer_is_in_now_is_pressed()
    {
        var signals = new List<Signal>();
        var dial = GraceDial(0, signals);
        dial.PointerMoved(0, -100);   // north
        dial.PointerMoved(100, 0);    // east (grace)
        dial.PointerMoved(0, 100);    // then south, and stays
        _clock.Advance(TimeSpan.FromMilliseconds(250));
        Assert.Equal(2, dial.CurrentSlice);
    }

    [Fact] // DialInput.OnGraceTimer RaiseSafely
    public void a_release_that_fails_on_the_grace_timer_is_reported_not_thrown()
    {
        var signals = new List<Signal>();
        var dial = GraceDial(0, signals);
        Exception? reported = null;
        dial.DwellPressFailed += ex => reported = ex;
        dial.PointerMoved(0, -100);
        dial.SignalRaised += s => { if (s.Kind == SignalKind.Release) throw new InvalidOperationException("pad gone"); };
        dial.PointerMoved(0, 0);
        _clock.Advance(TimeSpan.FromMilliseconds(250)); // must not throw
        Assert.Equal("pad gone", reported?.Message);
    }

    [Fact] // DialInput.Stop lets go at once, even with grace
    public void Stop_lets_go_at_once_even_with_grace()
    {
        var signals = new List<Signal>();
        var dial = GraceDial(0, signals);
        dial.PointerMoved(0, -100);
        dial.Stop();
        Assert.Null(dial.CurrentSlice);
        Assert.Equal(SignalKind.Release, signals[^1].Kind);
    }
}
