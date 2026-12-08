using System.IO.Pipes;
using System.Text;
using Porta.Services;
using Xunit;

namespace Porta.Tests;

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
}
