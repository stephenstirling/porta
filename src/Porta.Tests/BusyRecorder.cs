using System.Diagnostics;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using Xunit;
using Xunit.Abstractions;
using Xunit.Sdk;

[assembly: TestFramework("Porta.Tests.RecordingTestFramework", "Porta.Tests")]

namespace Porta.Tests;

/// <summary>xunit as usual, but a failed timing test (<see cref="Timing"/>) also says what else ran and how busy the computer was.</summary>
public sealed class RecordingTestFramework(IMessageSink diagnostics) : XunitTestFramework(diagnostics)
{
    /// <summary>The trait that marks tests that depend on something happening in time.</summary>
    public const string Timing = "Timing";

    protected override ITestFrameworkExecutor CreateExecutor(AssemblyName assembly) => new Executor(assembly, SourceInformationProvider, DiagnosticMessageSink);

    private sealed class Executor(AssemblyName assembly, ISourceInformationProvider sources, IMessageSink diagnostics)
        : XunitTestFrameworkExecutor(assembly, sources, diagnostics)
    {
        protected override void RunTestCases(IEnumerable<IXunitTestCase> cases, IMessageSink sink, ITestFrameworkExecutionOptions options) =>
            base.RunTestCases(cases, new Sink(sink), options);
    }

    private sealed class Sink(IMessageSink next) : LongLivedMarshalByRefObject, IMessageSink
    {
        private readonly BusyRecorder _recorder = new();

        public bool OnMessage(IMessageSinkMessage message)
        {
            switch (message)
            {
                case ITestStarting start: _recorder.Started(start.Test.DisplayName); break;
                case ITestFailed failed when failed.Test.TestCase.Traits.ContainsKey(Timing):
                    message = new TestFailed(failed.Test, failed.ExecutionTime, failed.Output + _recorder.Report(failed.Test.DisplayName),
                        failed.ExceptionTypes, failed.Messages, failed.StackTraces, failed.ExceptionParentIndices);
                    break;
                case ITestFinished end: _recorder.Finished(end.Test.DisplayName); break;
                case ITestAssemblyFinished: _recorder.Dispose(); break;
            }
            return next.OnMessage(message);
        }
    }
}

/// <summary>
/// Notes four times a second how busy the computer and .NET's worker threads are, and which tests run. It has a thread of
/// its own, so it goes on when the worker threads are all taken.
/// </summary>
internal sealed class BusyRecorder : IDisposable
{
    internal sealed record Sample(DateTime At, double Computer, double Tests, int Workers, long Queued, double WaitMs);
    private sealed record Run(string Name, DateTime From, DateTime? To);

    private readonly object _lock = new();
    private readonly List<Sample> _samples = [];
    private readonly List<Run> _runs = [];
    private readonly ManualResetEvent _stop = new(false);
    private readonly Dictionary<int, TimeSpan> _before = Programs().ToDictionary(p => p.Id, p => p.Time);

    public BusyRecorder() => new Thread(Record) { IsBackground = true, Name = "Busy recorder", Priority = ThreadPriority.AboveNormal }.Start();

    public void Started(string test) { lock (_lock) _runs.Add(new(test, DateTime.UtcNow, null)); }

    public void Finished(string test)
    {
        lock (_lock)
        {
            int i = _runs.FindLastIndex(r => r.Name == test && r.To is null);
            if (i >= 0) _runs[i] = _runs[i] with { To = DateTime.UtcNow };
        }
    }

    public void Dispose() => _stop.Set();

    private void Record()
    {
        var (idle, all) = SystemTimes();
        var own = Environment.CpuUsage.TotalTime;
        long clock = Stopwatch.GetTimestamp(), asked = 0, answered = 0;
        while (!_stop.WaitOne(250))
        {
            // How long a small job waits for a worker thread: the last answer, or the wait so far.
            long sent = Volatile.Read(ref asked), back = Volatile.Read(ref answered);
            double wait = sent == 0 ? 0 : Stopwatch.GetElapsedTime(sent, back >= sent ? back : Stopwatch.GetTimestamp()).TotalMilliseconds;
            if (back >= sent)
            {
                Volatile.Write(ref asked, Stopwatch.GetTimestamp());
                ThreadPool.UnsafeQueueUserWorkItem(_ => Volatile.Write(ref answered, Stopwatch.GetTimestamp()), null);
            }
            var (idleNow, allNow) = SystemTimes();
            var ownNow = Environment.CpuUsage.TotalTime;
            double took = Stopwatch.GetElapsedTime(clock).TotalMilliseconds;
            var sample = new Sample(DateTime.UtcNow, allNow == all ? 0 : 1 - (double)(idleNow - idle) / (allNow - all),
                (ownNow - own).TotalMilliseconds / took / Environment.ProcessorCount, ThreadPool.ThreadCount, ThreadPool.PendingWorkItemCount, wait);
            (idle, all, own, clock) = (idleNow, allNow, ownNow, Stopwatch.GetTimestamp());
            lock (_lock) _samples.Add(sample);
        }
    }

    public string Report(string test)
    {
        lock (_lock)
        {
            var now = DateTime.UtcNow;
            var from = _runs.FindLast(r => r.Name == test)?.From ?? now;
            var text = new StringBuilder($"\nWhile this test ran ({(now - from).TotalSeconds:0.0} s, {Environment.ProcessorCount} processors):\n");
            text.AppendLine("  seconds  computer  tests  worker threads  jobs waiting  wait for a worker");
            var seen = _samples.Where(s => s.At >= from.AddSeconds(-1)).ToList();
            int step = Math.Max(1, seen.Count / 40);
            foreach (var part in seen.Chunk(step)) // the worst of each part
                text.AppendLine($"  {(part[0].At - from).TotalSeconds,7:0.0}  {part.Max(s => s.Computer),8:P0}  {part.Max(s => s.Tests),5:P0}  {part.Max(s => s.Workers),14}  {part.Max(s => s.Queued),12}  {part.Max(s => s.WaitMs),14:0} ms");
            text.AppendLine("Other tests meanwhile:");
            foreach (var run in _runs.Where(r => r.Name != test && (r.To ?? now) >= from).OrderByDescending(r => (r.To ?? now) - r.From).Take(12))
                text.AppendLine($"  {((run.To ?? now) - run.From).TotalSeconds,5:0.0} s{(run.To is null ? ", still running" : "")}  {run.Name}");
            text.AppendLine("Programs that used the most processor time since the tests began:");
            foreach (var (name, time) in Programs().Select(p => (p.Name, Time: p.Time - _before.GetValueOrDefault(p.Id))).OrderByDescending(p => p.Time).Take(6)) text.AppendLine($"  {time.TotalSeconds,5:0.0} s  {name}");
            return text.ToString();
        }
    }

    private static List<(int Id, string Name, TimeSpan Time)> Programs()
    {
        var list = new List<(int Id, string Name, TimeSpan Time)>();
        foreach (var process in Process.GetProcesses())
            using (process)
                try { if (process.Id != 0) list.Add((process.Id, process.ProcessName, process.TotalProcessorTime)); }
                catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException) { } // not ours to ask, or gone
        return list;
    }

    private static (long Idle, long All) SystemTimes() =>
        GetSystemTimes(out long idle, out long kernel, out long user) ? (idle, kernel + user) : (0, 0); // kernel includes idle

    [DllImport("kernel32.dll")] private static extern bool GetSystemTimes(out long idle, out long kernel, out long user);
}

/// <summary>Tests that take the whole computer: xunit runs them after all the others, one at a time.</summary>
[CollectionDefinition(Name, DisableParallelization = true)]
public sealed class OnItsOwn { public const string Name = "On its own"; }
