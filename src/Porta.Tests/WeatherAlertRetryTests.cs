using Porta.Models;
using Porta.Services;
using Xunit;

namespace Porta.Tests;

/// <summary>
/// A failed check for weather warnings: when it is tried again, and when the row says so. With a made-up PC whose clock,
/// sleep and internet connection the test sets; nothing is sent.
/// </summary>
public sealed class WeatherAlertRetryTests
{
    private static readonly WeatherPlace Place = new(40.12, -75.4, "Springfield", "US");
    private static readonly IReadOnlyList<WeatherAlert> None = [];

    /// <summary>The PC: its clock, its sleep, its connection, and the service it asks.</summary>
    private sealed class Pc
    {
        private readonly List<(TimeSpan Due, TaskCompletionSource Done)> _waiting = [];
        private DateTime _now = new(2026, 6, 15, 12, 0, 0, DateTimeKind.Utc);
        private TimeSpan _awake;
        private bool _online = true;

        public Pc()
        {
            Time = new OnlineTime(() => _online, () => _awake);
            Checker = new AlertChecker(_ => { Asked.Add(_now); return Task.FromResult(Answer); }, Time, Delay, () => _now);
        }

        public OnlineTime Time { get; }
        public AlertChecker Checker { get; }
        public List<DateTime> Asked { get; } = [];
        /// <summary>What the service answers; null: the check fails.</summary>
        public IReadOnlyList<WeatherAlert>? Answer { get; set; }
        public bool Wanted { get; set; } = true;

        public string? Row => AlertText.Line(Checker.For(Place), _now)?.Text;
        public bool CardSaysFailed => Checker.For(Place) is { } check && AlertText.CardSaysFailed(check, _now);
        public DateTime Now => _now;

        public void OpenMenu(WeatherPlace? place = null) => _ = Checker.RefreshIfStaleAsync(place ?? Place, () => Wanted);

        public void Pass(TimeSpan time)
        {
            for (var end = _awake + time; ;)
            {
                var next = _waiting.Where(w => w.Due <= end).OrderBy(w => w.Due).FirstOrDefault();
                var to = next.Done is null ? end : next.Due;
                _now += to - _awake;
                _awake = to;
                if (next.Done is null) return;
                _waiting.Remove(next);
                next.Done.SetResult();
            }
        }

        public void Sleep(TimeSpan time) => _now += time;

        public void Connect(bool online)
        {
            _online = online;
            Time.NetworkChanged();
        }

        private Task Delay(TimeSpan time, CancellationToken ct)
        {
            var done = new TaskCompletionSource();
            _waiting.Add((_awake + time, done));
            return done.Task.WaitAsync(ct);
        }
    }

    private static async Task Until(Func<bool> done)
    {
        for (int i = 0; i < 200 && !done(); i++) await Task.Delay(10);
        Assert.True(done());
    }

    [Fact]
    public async Task Just_woken_up_it_waits_for_the_internet_and_the_row_stays_as_it_is()
    {
        var pc = new Pc { Answer = None };
        pc.OpenMenu();
        Assert.Single(pc.Asked);

        pc.Connect(false);
        pc.Sleep(TimeSpan.FromHours(11));
        pc.OpenMenu(); // awake, but not connected yet
        Assert.Single(pc.Asked);
        Assert.True(pc.CardSaysFailed); // an answer from last night isn't "no warnings" now
        Assert.Null(pc.Row);

        pc.Pass(TimeSpan.FromHours(2)); // offline for hours doesn't count
        pc.OpenMenu();
        Assert.Single(pc.Asked);
        Assert.Null(pc.Row);

        pc.Connect(true);
        await Until(() => pc.Asked.Count == 2);
        await Until(() => !pc.CardSaysFailed);
        Assert.Null(pc.Row);
    }

    [Fact]
    public void One_brief_failure_shows_on_the_card_only_and_is_tried_again_after_10_seconds()
    {
        var pc = new Pc();
        var changes = 0;
        pc.Checker.Changed += () => changes++;
        pc.OpenMenu();
        Assert.True(pc.CardSaysFailed);
        Assert.Null(pc.Row);

        pc.Answer = None;
        pc.OpenMenu(); // opening the menu again meanwhile asks nothing more
        pc.Pass(TimeSpan.FromSeconds(9));
        Assert.Single(pc.Asked);
        pc.Pass(TimeSpan.FromSeconds(1));
        Assert.Equal(2, pc.Asked.Count);
        Assert.False(pc.CardSaysFailed);
        Assert.Equal(2, changes); // the row and card follow without the menu being opened again

        pc.Pass(TimeSpan.FromMinutes(29));
        pc.OpenMenu();
        Assert.Equal(2, pc.Asked.Count); // back to every 30 minutes
    }

    [Fact]
    public void An_hour_of_failures_shows_in_the_row_until_a_check_works()
    {
        var pc = new Pc();
        var start = pc.Now;
        pc.OpenMenu();
        pc.Pass(TimeSpan.FromMinutes(20));
        // At once, after 10 seconds, 1 minute and 5 minutes, and then no more by itself.
        Assert.Equal([0, 10, 70, 370], pc.Asked.Select(t => (t - start).TotalSeconds));
        Assert.Null(pc.Row);

        pc.Pass(TimeSpan.FromMinutes(20));
        pc.OpenMenu();
        pc.Pass(TimeSpan.FromMinutes(7));
        Assert.Equal(8, pc.Asked.Count);
        Assert.Null(pc.Row); // 47 minutes

        pc.Pass(TimeSpan.FromMinutes(30));
        Assert.Null(pc.Row); // time alone isn't a failure: the last one was 46 minutes after the first
        pc.OpenMenu();
        Assert.Equal(AlertText.Unknown, pc.Row);
        Assert.True(pc.CardSaysFailed);

        pc.Answer = None;
        pc.Pass(TimeSpan.FromSeconds(10));
        Assert.Null(pc.Row);
        Assert.False(pc.CardSaysFailed);

        pc.Answer = null; // the count starts again
        pc.Pass(TimeSpan.FromMinutes(40));
        pc.OpenMenu();
        Assert.Null(pc.Row);
    }

    [Fact]
    public async Task Time_asleep_or_offline_is_not_part_of_the_hour()
    {
        var pc = new Pc();
        pc.OpenMenu();
        pc.Pass(TimeSpan.FromMinutes(7));
        pc.Sleep(TimeSpan.FromHours(9));
        pc.OpenMenu();
        pc.Pass(TimeSpan.FromMinutes(7));
        pc.Connect(false);
        pc.Pass(TimeSpan.FromHours(3));
        pc.OpenMenu();
        int before = pc.Asked.Count;
        pc.Connect(true);
        await Until(() => pc.Asked.Count > before);
        Assert.Null(pc.Row); // 14 minutes awake and online

        Assert.InRange(pc.Time.Elapsed, TimeSpan.FromMinutes(14), TimeSpan.FromMinutes(15));
    }

    [Fact]
    public void A_retry_due_during_sleep_waits_for_the_connection_after_it()
    {
        var pc = new Pc();
        pc.OpenMenu();
        pc.Connect(false);
        pc.Pass(TimeSpan.FromSeconds(30)); // the retry is due, without a connection
        Assert.Single(pc.Asked);
    }

    [Fact]
    public void A_known_warning_stays_in_the_row_through_the_failures_until_it_ends()
    {
        var pc = new Pc();
        pc.Answer = [new("Flood Warning", AlertLevel.Warning, 1, new DateTimeOffset(pc.Now).AddHours(2), null)];
        pc.OpenMenu();
        pc.Answer = null;
        for (int i = 0; i < 3; i++)
        {
            pc.Pass(TimeSpan.FromMinutes(37));
            pc.OpenMenu();
            Assert.Equal("Flood Warning", pc.Row);
        }
        pc.Pass(TimeSpan.FromMinutes(10)); // it has ended; whether there is another isn't known
        Assert.True(pc.CardSaysFailed);
        Assert.Equal(AlertText.Unknown, pc.Row);
    }

    [Fact]
    public void Switched_off_or_moved_elsewhere_nothing_more_is_sent_for_the_old_place()
    {
        var pc = new Pc();
        pc.OpenMenu();
        pc.Wanted = false;
        pc.Pass(TimeSpan.FromMinutes(10));
        Assert.Single(pc.Asked);

        pc = new Pc();
        pc.OpenMenu();
        var elsewhere = new WeatherPlace(41.5, -80.25, "Townname", "US");
        pc.Answer = None;
        pc.OpenMenu(elsewhere);
        Assert.Equal(2, pc.Asked.Count);
        Assert.Null(pc.Checker.For(Place));
        Assert.False(pc.Checker.For(elsewhere)!.Failed);
        pc.Pass(TimeSpan.FromMinutes(10));
        Assert.Equal(2, pc.Asked.Count);
    }
}
