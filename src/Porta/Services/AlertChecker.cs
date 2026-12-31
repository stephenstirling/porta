using Porta.Models;

namespace Porta.Services;

/// <summary>
/// When the National Weather Service is asked, and what is known since. At most every 30 minutes; only after a failure
/// again after 10 seconds, 1 minute and 5 minutes. Never while the PC is offline, such as just after waking up.
/// Used on the UI thread only.
/// </summary>
/// <param name="ask">Asks for the place's alerts; null when that failed. Never throws.</param>
public sealed class AlertChecker(
    Func<WeatherPlace, Task<IReadOnlyList<WeatherAlert>?>> ask, OnlineTime time,
    Func<TimeSpan, CancellationToken, Task> delay, Func<DateTime> utcNow)
{
    public static readonly IReadOnlyList<TimeSpan> RetryAfter = [TimeSpan.FromSeconds(10), TimeSpan.FromMinutes(1), TimeSpan.FromMinutes(5)];

    private WeatherPlace? _place;
    private AlertCheck? _check;
    private CancellationTokenSource? _running; // null: no check or retry is under way

    /// <summary>There is an answer, or a check failed.</summary>
    public event Action? Changed;

    /// <summary>What is known for the place, or null when nothing has been asked for it.</summary>
    public AlertCheck? For(WeatherPlace place) => Same(_place, place) ? _check : null;

    /// <summary>Asks again if the last try for this place is 30 minutes old and no retry is waiting.</summary>
    /// <param name="wanted">Asked before every request: the setting may be off by then, or the place another one.</param>
    public async Task RefreshIfStaleAsync(WeatherPlace place, Func<bool> wanted)
    {
        if (_running is not null && Same(_place, place)) return;
        if (!NationalWeatherService.IsStale(For(place), utcNow())) return;
        _running?.Cancel(); // that was for another place
        if (!Same(_place, place)) (_place, _check) = (place, null);
        using var mine = _running = new CancellationTokenSource();
        try { await CheckAsync(place, wanted, mine.Token); }
        catch (OperationCanceledException) when (mine.IsCancellationRequested) { }
        finally { if (_running == mine) _running = null; }
    }

    private async Task CheckAsync(WeatherPlace place, Func<bool> wanted, CancellationToken ct)
    {
        if (!time.Online)
        {
            Log.Write("weather warnings: no internet connection yet, waiting for it");
            Set(null); // the card says so meanwhile
        }
        for (int retry = 0; ; retry++)
        {
            await time.WaitUntilOnlineAsync(ct);
            if (!wanted()) return;
            var alerts = await ask(place);
            ct.ThrowIfCancellationRequested();
            Set(alerts);
            if (alerts is not null || retry == RetryAfter.Count) return;
            await delay(RetryAfter[retry], ct);
        }
    }

    private void Set(IReadOnlyList<WeatherAlert>? alerts)
    {
        _check = NationalWeatherService.Next(_check, alerts, utcNow(), time.Elapsed);
        Changed?.Invoke();
    }

    private static bool Same(WeatherPlace? a, WeatherPlace b) => a is not null && NationalWeatherService.AlertsUrl(a) == NationalWeatherService.AlertsUrl(b);
}
