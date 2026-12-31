using System.Runtime.InteropServices;
using Windows.Networking.Connectivity;

namespace Porta.Services;

/// <summary>Whether the PC is on the internet, and how long it has been both awake and online: a clock that stands still otherwise.</summary>
public sealed class OnlineTime
{
    private static readonly Lazy<OnlineTime> Shared = new(() =>
    {
        var time = new OnlineTime(ConnectedToInternet, Awake);
        NetworkInformation.NetworkStatusChanged += _ => time.NetworkChanged();
        return time;
    });

    private readonly object _gate = new();
    private readonly Func<bool> _online;
    private readonly Func<TimeSpan> _awake;
    private TimeSpan _total, _last;
    private bool _wasOnline;
    private TaskCompletionSource _changed = new(TaskCreationOptions.RunContinuationsAsynchronously);

    /// <param name="online">Whether the PC is on the internet now.</param>
    /// <param name="awake">A clock that stops while the PC sleeps.</param>
    public OnlineTime(Func<bool> online, Func<TimeSpan> awake)
    {
        (_online, _awake) = (online, awake);
        (_last, _wasOnline) = (awake(), online());
    }

    /// <summary>This PC's.</summary>
    public static OnlineTime Current => Shared.Value;

    public bool Online => _online();

    /// <summary>Time spent awake and online so far. The connection only changes with <see cref="NetworkChanged"/>, so nothing runs in between.</summary>
    public TimeSpan Elapsed
    {
        get
        {
            lock (_gate)
            {
                var now = _awake();
                if (_wasOnline) _total += now - _last;
                (_last, _wasOnline) = (now, _online());
                return _total;
            }
        }
    }

    /// <summary>Windows says that a connection came or went.</summary>
    public void NetworkChanged()
    {
        _ = Elapsed;
        Interlocked.Exchange(ref _changed, new(TaskCreationOptions.RunContinuationsAsynchronously)).TrySetResult();
    }

    /// <summary>Completes once the PC is online: at once when it is. Sends nothing; it only listens to Windows.</summary>
    public async Task WaitUntilOnlineAsync(CancellationToken ct)
    {
        while (true)
        {
            var changed = Volatile.Read(ref _changed).Task; // before looking, so that no change is missed
            if (Online) return;
            await changed.WaitAsync(ct);
        }
    }

    private static bool ConnectedToInternet()
    {
        try
        {
            return NetworkInformation.GetInternetConnectionProfile()?.GetNetworkConnectivityLevel() == NetworkConnectivityLevel.InternetAccess;
        }
        catch (Exception ex) when (ex is COMException or InvalidOperationException or UnauthorizedAccessException)
        {
            return true; // Windows won't say: just try
        }
    }

    private static TimeSpan Awake() => QueryUnbiasedInterruptTime(out var time) ? TimeSpan.FromTicks((long)time) : TimeSpan.Zero;

    /// <summary>Time since Windows started, in 100 ns, without the time spent asleep.</summary>
    [DllImport("kernel32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool QueryUnbiasedInterruptTime(out ulong time);
}
