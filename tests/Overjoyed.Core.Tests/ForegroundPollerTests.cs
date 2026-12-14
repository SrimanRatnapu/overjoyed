using Microsoft.Extensions.Time.Testing;
using Overjoyed.Core;

namespace Overjoyed.Core.Tests;

public class ForegroundPollerTests
{
    private static readonly TimeSpan Tick = TimeSpan.FromMilliseconds(500);

    private readonly FakeTimeProvider _clock = new();
    private readonly List<string> _events = new();

    // What the "foreground" is right now. A Func, so a test can also make the read throw.
    private Func<string?> _foreground = () => null;
    private int _reads;
    private readonly ForegroundPoller _poller;

    public ForegroundPollerTests()
    {
        _poller = new ForegroundPoller(() => { _reads++; return _foreground(); }, _clock);
        _poller.Changed += _events.Add;
    }

    private void InFront(string? name) => _foreground = () => name;

    // One Advance fires a timer at most once (the poller re-arms it after each look), so step one look at a time.
    private void Looks(int count, TimeSpan? interval = null)
    {
        for (var i = 0; i < count; i++) _clock.Advance(interval ?? Tick);
    }

    [Fact]
    public void Stop_waits_for_a_handler_that_is_running_so_nothing_comes_after_it_returns()
    {
        using var inHandler = new ManualResetEventSlim();
        using var release = new ManualResetEventSlim();
        InFront("notepad");
        _poller.Changed += _ => { inHandler.Set(); release.Wait(TimeSpan.FromSeconds(10)); };
        _poller.Start();

        // Plain threads, so the handler and Stop really run in parallel with each other.
        var advance = new Thread(() => _clock.Advance(Tick)); // fires the look on another thread
        advance.Start();
        Assert.True(inHandler.Wait(TimeSpan.FromSeconds(5)), "The handler never ran.");

        var stop = new Thread(_poller.Stop);
        stop.Start();
        Assert.False(stop.Join(200), "Stop returned while a Changed handler was still running.");

        release.Set();
        Assert.True(stop.Join(TimeSpan.FromSeconds(5)));
        Assert.True(advance.Join(TimeSpan.FromSeconds(5)));
    }

    [Fact]
    public void Polls_every_500_ms_by_default_and_raises_the_first_name()
    {
        InFront("notepad");
        _poller.Start();

        _clock.Advance(Tick - TimeSpan.FromMilliseconds(1));
        Assert.Equal(0, _reads);
        Assert.Empty(_events);

        _clock.Advance(TimeSpan.FromMilliseconds(1));
        Assert.Equal(1, _reads);
        Assert.Equal(new[] { "notepad" }, _events);

        Looks(3);
        Assert.Equal(4, _reads);
    }

    [Fact]
    public void Raises_only_when_the_name_changes()
    {
        _poller.Start();

        InFront("notepad");
        _clock.Advance(Tick);
        _clock.Advance(Tick);
        InFront("Discord");
        _clock.Advance(Tick);
        _clock.Advance(Tick);
        InFront("notepad");
        _clock.Advance(Tick);

        Assert.Equal(new[] { "notepad", "Discord", "notepad" }, _events);
    }

    [Fact]
    public void Names_are_compared_ignoring_case()
    {
        _poller.Start();
        InFront("notepad");
        _clock.Advance(Tick);
        InFront("NOTEPAD");
        _clock.Advance(Tick);
        InFront("Notepad");
        _clock.Advance(Tick);

        Assert.Equal(new[] { "notepad" }, _events);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void Empty_names_are_skipped_and_the_last_name_is_kept(string? empty)
    {
        _poller.Start();
        InFront(empty);
        _clock.Advance(Tick);
        Assert.Empty(_events);

        InFront("notepad");
        _clock.Advance(Tick);
        InFront(empty);
        Looks(3);
        InFront("notepad"); // same program back: not a change
        _clock.Advance(Tick);

        Assert.Equal(new[] { "notepad" }, _events);
    }

    [Fact]
    public void A_reader_that_throws_is_skipped_and_polling_goes_on()
    {
        _poller.Start();
        InFront("notepad");
        _clock.Advance(Tick);

        _foreground = () => throw new InvalidOperationException("Access is denied.");
        Looks(3);
        Assert.Equal(new[] { "notepad" }, _events);

        InFront("ShotgunKing");
        _clock.Advance(Tick);
        Assert.Equal(new[] { "notepad", "ShotgunKing" }, _events);
    }

    [Fact]
    public void Nothing_happens_before_Start()
    {
        InFront("notepad");
        Looks(4);

        Assert.Equal(0, _reads);
        Assert.Empty(_events);
        Assert.False(_poller.IsRunning);
    }

    [Fact]
    public void Stop_stops_reading_and_raising()
    {
        InFront("notepad");
        _poller.Start();
        _clock.Advance(Tick);
        Assert.True(_poller.IsRunning);

        _poller.Stop();
        Assert.False(_poller.IsRunning);
        InFront("Discord");
        Looks(4);

        Assert.Equal(1, _reads);
        Assert.Equal(new[] { "notepad" }, _events);
    }

    [Fact]
    public void Starting_again_raises_the_current_name_even_if_it_did_not_change()
    {
        InFront("notepad");
        _poller.Start();
        _clock.Advance(Tick);
        _poller.Stop();

        _poller.Start();
        _clock.Advance(Tick);

        Assert.Equal(new[] { "notepad", "notepad" }, _events);
    }

    [Fact]
    public void Start_twice_does_not_poll_twice()
    {
        InFront("notepad");
        _poller.Start();
        _poller.Start();
        Looks(2);

        Assert.Equal(2, _reads);
        Assert.Equal(new[] { "notepad" }, _events);
    }

    [Fact]
    public void Stop_and_Dispose_can_be_called_any_number_of_times()
    {
        _poller.Stop();
        _poller.Start();
        _poller.Stop();
        _poller.Stop();
        _poller.Dispose();
        _poller.Dispose();
        _poller.Stop();
    }

    [Fact]
    public void Dispose_stops_it_and_it_cannot_be_started_again()
    {
        InFront("notepad");
        _poller.Start();
        _poller.Dispose();
        Looks(2);

        Assert.Empty(_events);
        Assert.Throws<ObjectDisposedException>(_poller.Start);
    }

    [Fact]
    public void A_handler_can_stop_the_poller()
    {
        _poller.Changed += _ => _poller.Stop();
        InFront("notepad");
        _poller.Start();
        _clock.Advance(Tick);
        InFront("Discord");
        Looks(3);

        Assert.Equal(new[] { "notepad" }, _events);
        Assert.Equal(1, _reads);
        Assert.False(_poller.IsRunning);
    }

    [Fact]
    public void A_handler_that_throws_does_not_stop_the_others_or_the_polling()
    {
        var poller = new ForegroundPoller(() => "notepad", _clock);
        var seen = new List<string>();
        poller.Changed += _ => throw new InvalidOperationException("broken handler");
        poller.Changed += seen.Add;
        poller.Start();

        _clock.Advance(Tick);
        Assert.Equal(new[] { "notepad" }, seen);
        Assert.True(poller.IsRunning);
    }

    [Fact]
    public void Interval_can_be_changed()
    {
        var reads = 0;
        var poller = new ForegroundPoller(() => { reads++; return "notepad"; }, _clock)
        {
            Interval = TimeSpan.FromMilliseconds(100),
        };
        poller.Start();
        _clock.Advance(TimeSpan.FromMilliseconds(99));
        Assert.Equal(0, reads);
        _clock.Advance(TimeSpan.FromMilliseconds(1));
        Looks(9, TimeSpan.FromMilliseconds(100));

        Assert.Equal(10, reads);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public void Interval_must_be_above_zero(int ms) =>
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            new ForegroundPoller(() => null, _clock) { Interval = TimeSpan.FromMilliseconds(ms) });

    [Fact]
    public void Constructor_rejects_nulls()
    {
        Assert.Throws<ArgumentNullException>(() => new ForegroundPoller(null!, _clock));
        Assert.Throws<ArgumentNullException>(() => new ForegroundPoller(() => null, null!));
    }

    [Fact]
    public void A_look_in_progress_when_Stop_is_called_is_thrown_away()
    {
        // The reader runs outside the lock, so Stop doesn't wait for a slow read. That read must not be raised.
        using var reading = new ManualResetEventSlim();
        using var finishRead = new ManualResetEventSlim();
        var poller = new ForegroundPoller(() =>
        {
            reading.Set();
            Assert.True(finishRead.Wait(TimeSpan.FromSeconds(10)));
            return "notepad";
        }, _clock);
        var seen = new List<string>();
        poller.Changed += seen.Add;
        poller.Start();

        var tick = new Thread(() => _clock.Advance(Tick)); // the timer fires on this thread and blocks in the reader
        tick.Start();
        Assert.True(reading.Wait(TimeSpan.FromSeconds(10)));

        poller.Stop(); // returns straight away, mid-read
        finishRead.Set();
        Assert.True(tick.Join(TimeSpan.FromSeconds(10)));

        Assert.Empty(seen);
        Assert.False(poller.IsRunning);
    }

    [Fact]
    public void A_look_from_before_a_restart_is_thrown_away()
    {
        using var reading = new ManualResetEventSlim();
        using var finishRead = new ManualResetEventSlim();
        var blockNext = true;
        var poller = new ForegroundPoller(() =>
        {
            if (blockNext)
            {
                blockNext = false;
                reading.Set();
                Assert.True(finishRead.Wait(TimeSpan.FromSeconds(10)));
                return "old";
            }
            return "new";
        }, _clock);
        var seen = new List<string>();
        poller.Changed += seen.Add;
        poller.Start();

        var tick = new Thread(() => _clock.Advance(Tick));
        tick.Start();
        Assert.True(reading.Wait(TimeSpan.FromSeconds(10)));
        poller.Stop();
        poller.Start(); // a new run, while the old read is still going
        finishRead.Set();
        Assert.True(tick.Join(TimeSpan.FromSeconds(10)));

        _clock.Advance(Tick); // the new run's first look
        Assert.Equal(new[] { "new" }, seen);
    }

    [Fact]
    public void A_handler_that_stops_the_poller_keeps_the_next_handler_from_hearing_it()
    {
        var second = new List<string>();
        _poller.Changed += _ => _poller.Stop();
        _poller.Changed += second.Add;
        InFront("game");
        _poller.Start();

        Looks(1);

        Assert.Equal(new[] { "game" }, _events); // the first handler (the test's own) heard it
        Assert.Empty(second);
    }
}
