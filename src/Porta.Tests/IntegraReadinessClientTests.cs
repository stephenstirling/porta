using System.IO.Pipes;
using System.Text;
using Porta.Services;
using Xunit;

namespace Porta.Tests;

[Trait(RecordingTestFramework.Timing, "")]
public sealed class IntegraReadinessClientTests
{
    [Fact]
    public async Task WaitsThroughStartingUntilIntegraReportsReady()
    {
        var pipeName = "Porta.Tests.Readiness." + Guid.NewGuid().ToString("N");
        var server = Task.Run(async () =>
        {
            foreach (var response in new[] { "STARTING", $"READY\t{Environment.ProcessId}\t1.2.3" })
            {
                await using var pipe = new NamedPipeServerStream(
                    pipeName, PipeDirection.InOut, 1, PipeTransmissionMode.Byte, PipeOptions.Asynchronous);
                await pipe.WaitForConnectionAsync();
                using var reader = new StreamReader(pipe, Encoding.UTF8, false, 1024, leaveOpen: true);
                await using var writer = new StreamWriter(pipe, new UTF8Encoding(false), 1024, leaveOpen: true) { AutoFlush = true };

                Assert.Equal("PING", await reader.ReadLineAsync());
                await writer.WriteLineAsync(response);
            }
        });

        var result = await IntegraReadinessClient.WaitUntilReadyAsync(
            pipeName, TimeSpan.FromSeconds(5), TimeSpan.FromMilliseconds(20));

        await server;
        Assert.True(result.IsReady, result.Error);
        Assert.Equal(Environment.ProcessId, result.ProcessId);
        Assert.Equal("1.2.3", result.Version);
    }

    [Fact]
    public async Task ReturnsUsefulFailureWhenEndpointNeverAppears()
    {
        var pipeName = "Porta.Tests.Missing." + Guid.NewGuid().ToString("N");

        var result = await IntegraReadinessClient.WaitUntilReadyAsync(
            pipeName, TimeSpan.FromMilliseconds(150), TimeSpan.FromMilliseconds(20));

        Assert.False(result.IsReady);
        Assert.Contains("timeout", result.Error, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task StopsImmediatelyWhenEndpointRejectsRequest()
    {
        var pipeName = "Porta.Tests.Error." + Guid.NewGuid().ToString("N");
        var server = Task.Run(async () =>
        {
            await using var pipe = new NamedPipeServerStream(
                pipeName, PipeDirection.InOut, 1, PipeTransmissionMode.Byte, PipeOptions.Asynchronous);
            await pipe.WaitForConnectionAsync();
            using var reader = new StreamReader(pipe, Encoding.UTF8, false, 1024, leaveOpen: true);
            await using var writer = new StreamWriter(pipe, new UTF8Encoding(false), 1024, leaveOpen: true) { AutoFlush = true };
            Assert.Equal("PING", await reader.ReadLineAsync());
            await writer.WriteLineAsync("ERROR");
        });

        var result = await IntegraReadinessClient.WaitUntilReadyAsync(
            pipeName, TimeSpan.FromSeconds(5), TimeSpan.FromMilliseconds(20));

        await server;
        Assert.False(result.IsReady);
        Assert.Contains("rejected", result.Error, StringComparison.OrdinalIgnoreCase);
    }
    [Fact]
    public async Task RetriesAfterServerDisconnectsWithoutAResponse()
    {
        var pipeName = "Porta.Tests.Disconnect." + Guid.NewGuid().ToString("N");
        var server = Task.Run(async () =>
        {
            // Simulate a stale or interrupted endpoint connection.
            await using (var disconnected = new NamedPipeServerStream(
                pipeName, PipeDirection.InOut, 1, PipeTransmissionMode.Byte, PipeOptions.Asynchronous))
            {
                await disconnected.WaitForConnectionAsync();
                using var reader = new StreamReader(disconnected, Encoding.UTF8, false, 1024, leaveOpen: true);
                Assert.Equal("PING", await reader.ReadLineAsync());
            }

            await using var ready = new NamedPipeServerStream(
                pipeName, PipeDirection.InOut, 1, PipeTransmissionMode.Byte, PipeOptions.Asynchronous);
            await ready.WaitForConnectionAsync();
            using var readyReader = new StreamReader(ready, Encoding.UTF8, false, 1024, leaveOpen: true);
            await using var writer = new StreamWriter(ready, new UTF8Encoding(false), 1024, leaveOpen: true) { AutoFlush = true };
            Assert.Equal("PING", await readyReader.ReadLineAsync());
            await writer.WriteLineAsync($"READY\t{Environment.ProcessId}\t1.2.3");
        });

        var result = await IntegraReadinessClient.WaitUntilReadyAsync(
            pipeName, TimeSpan.FromSeconds(5), TimeSpan.FromMilliseconds(20));

        await server;
        Assert.True(result.IsReady, result.Error);
    }

    [Fact]
    public async Task AcceptsReadyResponseFromAnAlreadyRunningIntegraInstance()
    {
        var pipeName = "Porta.Tests.Existing." + Guid.NewGuid().ToString("N");
        var server = Task.Run(async () =>
        {
            await using var pipe = new NamedPipeServerStream(
                pipeName, PipeDirection.InOut, 1, PipeTransmissionMode.Byte, PipeOptions.Asynchronous);
            await pipe.WaitForConnectionAsync();
            using var reader = new StreamReader(pipe, Encoding.UTF8, false, 1024, leaveOpen: true);
            await using var writer = new StreamWriter(pipe, new UTF8Encoding(false), 1024, leaveOpen: true) { AutoFlush = true };
            Assert.Equal("PING", await reader.ReadLineAsync());
            await writer.WriteLineAsync($"READY\t{Environment.ProcessId}\t2.0.0");
        });

        var result = await IntegraReadinessClient.WaitUntilReadyAsync(
            pipeName, TimeSpan.FromSeconds(5), TimeSpan.FromMilliseconds(20));

        await server;
        Assert.True(result.IsReady, result.Error);
        Assert.Equal("2.0.0", result.Version);
    }

    [Fact]
    public async Task ThrowsWhenCallerCancelsReadinessWait()
    {
        using var cancellation = new CancellationTokenSource(TimeSpan.FromMilliseconds(100));
        var pipeName = "Porta.Tests.Cancel." + Guid.NewGuid().ToString("N");

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            IntegraReadinessClient.WaitUntilReadyAsync(
                pipeName, TimeSpan.FromSeconds(5), TimeSpan.FromMilliseconds(20), cancellation.Token));
    }


    [Fact]
    public async Task ReportsWhenLaunchedIntegraExitsBeforeReady()
    {
        var pipeName = "Porta.Tests.Exited." + Guid.NewGuid().ToString("N");
        using var process = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo
        {
            FileName = "cmd.exe",
            Arguments = "/c exit 23",
            UseShellExecute = false,
            CreateNoWindow = true
        });
        Assert.NotNull(process);
        await process.WaitForExitAsync();

        var result = await IntegraReadinessClient.WaitUntilReadyAsync(
            pipeName, TimeSpan.FromSeconds(5), TimeSpan.FromMilliseconds(20), launchedProcess: process);

        Assert.False(result.IsReady);
        Assert.Contains("exit code 23", result.Error, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task AcceptsReadyFromExistingInstanceAfterLaunchedProcessExits()
    {
        var pipeName = "Porta.Tests.ExistingAfterExit." + Guid.NewGuid().ToString("N");
        var serverListening = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var server = Task.Run(async () =>
        {
            await using var pipe = new NamedPipeServerStream(
                pipeName, PipeDirection.InOut, 1, PipeTransmissionMode.Byte, PipeOptions.Asynchronous);
            serverListening.SetResult();
            await pipe.WaitForConnectionAsync();
            using var reader = new StreamReader(pipe, Encoding.UTF8, false, 1024, leaveOpen: true);
            await using var writer = new StreamWriter(pipe, new UTF8Encoding(false), 1024, leaveOpen: true) { AutoFlush = true };
            Assert.Equal("PING", await reader.ReadLineAsync());
            await writer.WriteLineAsync($"READY\t{Environment.ProcessId}\t2.1.0");
        });

        await serverListening.Task;
        using var process = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo
        {
            FileName = "cmd.exe",
            Arguments = "/c exit 23",
            UseShellExecute = false,
            CreateNoWindow = true
        });
        Assert.NotNull(process);
        await process.WaitForExitAsync();

        var result = await IntegraReadinessClient.WaitUntilReadyAsync(
            pipeName, TimeSpan.FromSeconds(5), TimeSpan.FromMilliseconds(20), launchedProcess: process);

        await server;
        Assert.True(result.IsReady, result.Error);
        Assert.Equal("2.1.0", result.Version);
    }

    [Fact]
    public async Task FailsQuicklyWhenLaunchedProcessExitsAndNoInstanceIsListening()
    {
        var pipeName = "Porta.Tests.ExitedNoInstance." + Guid.NewGuid().ToString("N");
        using var process = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo
        {
            FileName = "cmd.exe",
            Arguments = "/c exit 23",
            UseShellExecute = false,
            CreateNoWindow = true
        });
        Assert.NotNull(process);
        await process.WaitForExitAsync();

        var stopwatch = System.Diagnostics.Stopwatch.StartNew();
        var result = await IntegraReadinessClient.WaitUntilReadyAsync(
            pipeName, TimeSpan.FromSeconds(5), TimeSpan.FromMilliseconds(20), launchedProcess: process);

        Assert.False(result.IsReady);
        Assert.Contains("exit code 23", result.Error, StringComparison.OrdinalIgnoreCase);
        Assert.True(stopwatch.Elapsed < TimeSpan.FromSeconds(3),
            $"Expected early-exit detection, but waited {stopwatch.Elapsed}.");
    }

    private static System.Diagnostics.Process StartLongRunningProcess() =>
        System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo
        {
            FileName = "cmd.exe",
            Arguments = "/c ping -n 30 127.0.0.1 > nul",
            UseShellExecute = false,
            CreateNoWindow = true
        })!;

    [Fact]
    public async Task RunningProcessThatNeverOpensTheEndpointIsUnconfirmedNotFailed()
    {
        // An Integra from before the readiness endpoint stays running and never opens the pipe.
        var pipeName = "Porta.Tests.OldIntegra." + Guid.NewGuid().ToString("N");
        using var process = StartLongRunningProcess();
        try
        {
            var stopwatch = System.Diagnostics.Stopwatch.StartNew();
            var result = await IntegraReadinessClient.WaitUntilReadyAsync(
                pipeName, TimeSpan.FromSeconds(10), TimeSpan.FromMilliseconds(20),
                launchedProcess: process, noEndpointGrace: TimeSpan.FromMilliseconds(400));

            Assert.True(result.Unconfirmed);
            Assert.False(result.IsReady);
            Assert.Null(result.Error);
            Assert.True(stopwatch.Elapsed < TimeSpan.FromSeconds(5), $"Waited {stopwatch.Elapsed}.");
        }
        finally { process.Kill(); }
    }

    [Fact]
    public async Task ProcessThatExitedCleanlyWithNoEndpointIsUnconfirmedNotFailed()
    {
        // A second Integra launch hands over to the running one and exits 0.
        var pipeName = "Porta.Tests.HandedOver." + Guid.NewGuid().ToString("N");
        using var process = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo
        {
            FileName = "cmd.exe",
            Arguments = "/c exit 0",
            UseShellExecute = false,
            CreateNoWindow = true
        });
        Assert.NotNull(process);
        await process.WaitForExitAsync();

        var result = await IntegraReadinessClient.WaitUntilReadyAsync(
            pipeName, TimeSpan.FromSeconds(10), TimeSpan.FromMilliseconds(20), launchedProcess: process);

        Assert.True(result.Unconfirmed);
        Assert.Null(result.Error);
    }

    [Fact]
    public async Task EndpointThatAppearsWithinTheGraceIsStillWaitedFor()
    {
        var pipeName = "Porta.Tests.SlowEndpoint." + Guid.NewGuid().ToString("N");
        using var process = StartLongRunningProcess();
        try
        {
            var server = Task.Run(async () =>
            {
                await Task.Delay(300);
                await using var pipe = new NamedPipeServerStream(
                    pipeName, PipeDirection.InOut, 1, PipeTransmissionMode.Byte, PipeOptions.Asynchronous);
                await pipe.WaitForConnectionAsync();
                using var reader = new StreamReader(pipe, Encoding.UTF8, false, 1024, leaveOpen: true);
                await using var writer = new StreamWriter(pipe, new UTF8Encoding(false), 1024, leaveOpen: true) { AutoFlush = true };
                Assert.Equal("PING", await reader.ReadLineAsync());
                await writer.WriteLineAsync($"READY\t{Environment.ProcessId}\t3.0.0");
            });

            var result = await IntegraReadinessClient.WaitUntilReadyAsync(
                pipeName, TimeSpan.FromSeconds(10), TimeSpan.FromMilliseconds(20),
                launchedProcess: process, noEndpointGrace: TimeSpan.FromSeconds(3));

            await server;
            Assert.True(result.IsReady, result.Error);
            Assert.False(result.Unconfirmed);
        }
        finally { process.Kill(); }
    }
}
