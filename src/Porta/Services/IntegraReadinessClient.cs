using System.Diagnostics;
using System.IO.Pipes;
using System.Security.Cryptography;
using System.Text;

namespace Porta.Services;

/// <summary>Waits until the Integra instance launched by Porta has initialized its app shell.</summary>
public static class IntegraReadinessClient
{
    private static readonly TimeSpan DefaultTimeout = TimeSpan.FromSeconds(20);
    private static readonly TimeSpan RetryInterval = TimeSpan.FromMilliseconds(300);
    private static readonly TimeSpan ProcessExitGracePeriod = TimeSpan.FromSeconds(1);
    private static readonly TimeSpan ConnectionAttemptTimeout = TimeSpan.FromMilliseconds(200);

    public static string DefaultPipeName
    {
        get
        {
            var profile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            if (string.IsNullOrWhiteSpace(profile))
                profile = Environment.UserDomainName + "\\" + Environment.UserName;

            var hash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(profile)))[..24];
            return "Integra.Readiness." + hash;
        }
    }

    /// <summary>
    /// Polls Integra's same-user named pipe until it reports READY or the overall timeout expires.
    /// The optional pipe name and timings allow deterministic tests without launching Integra.
    /// </summary>
    public static async Task<ReadinessResult> WaitUntilReadyAsync(
        string? pipeName = null,
        TimeSpan? timeout = null,
        TimeSpan? retryInterval = null,
        CancellationToken cancellationToken = default,
        Process? launchedProcess = null)
    {
        var name = string.IsNullOrWhiteSpace(pipeName) ? DefaultPipeName : pipeName;
        var limit = timeout ?? DefaultTimeout;
        var retry = retryInterval ?? RetryInterval;
        if (limit <= TimeSpan.Zero) throw new ArgumentOutOfRangeException(nameof(timeout), "Timeout must be positive.");
        if (retry < TimeSpan.Zero) throw new ArgumentOutOfRangeException(nameof(retryInterval), "Retry interval cannot be negative.");
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        deadline.CancelAfter(limit);

        Stopwatch? processExitTimer = null;

        while (!deadline.IsCancellationRequested)
        {
            if (launchedProcess is { HasExited: true })
                processExitTimer ??= Stopwatch.StartNew();
            try
            {
                await using var client = new NamedPipeClientStream(
                    ".",
                    name,
                    PipeDirection.InOut,
                    PipeOptions.Asynchronous);

                using (var connectAttempt = CancellationTokenSource.CreateLinkedTokenSource(deadline.Token))
                {
                    connectAttempt.CancelAfter(ConnectionAttemptTimeout);
                    try
                    {
                        await client.ConnectAsync(connectAttempt.Token);
                    }
                    catch (OperationCanceledException) when (!deadline.IsCancellationRequested)
                    {
                        // The endpoint is not listening yet. Retry, while still honoring process-exit grace.
                        if (launchedProcess is { HasExited: true })
                        {
                            processExitTimer ??= Stopwatch.StartNew();
                            if (processExitTimer.Elapsed >= ProcessExitGracePeriod)
                                return ReadinessResult.Failed(DescribeEarlyExit(launchedProcess));
                        }
                        await Task.Delay(retry, deadline.Token);
                        continue;
                    }
                }

                using var reader = new StreamReader(client, Encoding.UTF8, detectEncodingFromByteOrderMarks: false, bufferSize: 1024, leaveOpen: true);
                await using var writer = new StreamWriter(client, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false), bufferSize: 1024, leaveOpen: true)
                {
                    AutoFlush = true
                };

                await writer.WriteLineAsync("PING");
                var response = await reader.ReadLineAsync(deadline.Token);

                if (response is null && launchedProcess is { HasExited: true })
                    processExitTimer ??= Stopwatch.StartNew();

                if (response == "STARTING")
                {
                    await Task.Delay(retry, deadline.Token);
                    continue;
                }

                if (response == "ERROR")
                    return ReadinessResult.Failed("Integra's readiness endpoint rejected the request.");

                if (response is not null)
                {
                    var fields = response.Split('\t');
                    if (fields.Length == 3 && fields[0] == "READY"
                        && int.TryParse(fields[1], out var processId) && processId > 0
                        && !string.IsNullOrWhiteSpace(fields[2]))
                        return ReadinessResult.Ready(processId, fields[2]);

                    return ReadinessResult.Failed("Integra returned an invalid readiness response.");
                }
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                throw;
            }
            catch (OperationCanceledException)
            {
                break;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or TimeoutException)
            {
                // Integra may not have created its pipe yet, or may be between accepting clients.
            }

            if (launchedProcess is { HasExited: true })
                processExitTimer ??= Stopwatch.StartNew();
            if (processExitTimer?.Elapsed >= ProcessExitGracePeriod)
                return ReadinessResult.Failed(DescribeEarlyExit(launchedProcess!));

            try { await Task.Delay(retry, deadline.Token); }
            catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested) { break; }
        }

        cancellationToken.ThrowIfCancellationRequested();
        return ReadinessResult.Failed($"Integra did not become ready before the {limit.TotalSeconds:0.#}-second launch timeout.");
    }

    private static string DescribeEarlyExit(Process process)
    {
        try
        {
            return $"Integra exited before reporting ready (exit code {process.ExitCode}). Check %LOCALAPPDATA%\\Integra\\Logs\\startup.log for details.";
        }
        catch (InvalidOperationException)
        {
            return "Integra exited before reporting ready. Check %LOCALAPPDATA%\\Integra\\Logs\\startup.log for details.";
        }
    }
}

public sealed record ReadinessResult(bool IsReady, int? ProcessId, string? Version, string? Error)
{
    public static ReadinessResult Ready(int processId, string version) => new(true, processId, version, null);
    public static ReadinessResult Failed(string error) => new(false, null, null, error);
}
