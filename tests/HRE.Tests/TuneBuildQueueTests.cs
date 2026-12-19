using System.Collections.Concurrent;
using System.Runtime.ExceptionServices;
using System.Windows.Forms;
using HRE.App;
using HRE.Build;
using HRE.Definitions;

namespace HRE.Tests;

/// <summary>
/// The build queue: one build at a time, away from the window, and only the newest shown. Every
/// test runs on a thread of its own and waits at most ten seconds for anything, so a queue that
/// is stuck fails the test instead of holding up the suite. Builds are held open by gates the test
/// releases; nothing depends on how long anything takes.
/// </summary>
public sealed class TuneBuildQueueTests : IDisposable {
    private static readonly TimeSpan Patience = TimeSpan.FromSeconds(10);

    private readonly List<string> made = [];

    private string NewFolder() {
        var root = Directory.CreateTempSubdirectory("hre_buildqueue_");
        made.Add(root.FullName);
        return root.FullName;
    }

    public void Dispose() {
        foreach (var folder in made) TempFolders.Delete(folder);
    }

    private static BuildJob Job(string name) => new(new Tune { Base = "base", BaseVersion = 1, Notes = name }, name, name);

    private static BuildResult ResultOf(string name) => new() { Problems = [name] };

    private static T Take<T>(BlockingCollection<T> items, string what) {
        Assert.True(items.TryTake(out var item, Patience), $"waited ten seconds for {what}");
        return item!;
    }

    private static void Within(Task task, string what) => Assert.True(task.Wait(Patience), $"waited ten seconds for {what}");

    /// <summary>Runs the test on a thread of its own, which stands for the window's thread; a test that does not end in a minute fails.</summary>
    private static void OnOwnThread(Action body, ApartmentState apartment = ApartmentState.MTA) {
        Exception? failure = null;
        var thread = new Thread(() => {
            try {
                body();
            } catch (Exception e) {
                failure = e;
            }
        }) { IsBackground = true };
        thread.SetApartmentState(apartment);
        thread.Start();
        Assert.True(thread.Join(TimeSpan.FromMinutes(1)), "the test did not end: something is stuck");
        if (failure is not null) ExceptionDispatchInfo.Capture(failure).Throw();
    }

    private sealed record Started(string Name, int Thread, bool OnPool, CancellationToken Cancel);

    /// <summary>A stand-in for the assembler: each job, named by its ECU, waits until the test lets it end.</summary>
    private sealed class FakeBuilds(bool honourCancel = true) {
        private readonly ConcurrentDictionary<string, TaskCompletionSource<BuildResult>> gates = new();
        private int inside;
        private int mostInside;

        public BlockingCollection<Started> Starts { get; } = [];
        public ConcurrentQueue<string> Ran { get; } = new();
        public int Inside => Volatile.Read(ref inside);
        public int MostInside => Volatile.Read(ref mostInside);

        private TaskCompletionSource<BuildResult> Gate(string name) => gates.GetOrAdd(name, _ => new(TaskCreationOptions.RunContinuationsAsynchronously));

        public async Task<BuildResult> Run(BuildJob job, CancellationToken cancel) {
            var name = job.PickedEcuId;
            var now = Interlocked.Increment(ref inside);
            try {
                for (var most = MostInside; now > most; most = MostInside) {
                    if (Interlocked.CompareExchange(ref mostInside, now, most) == most) break;
                }
                Ran.Enqueue(name);
                var gate = Gate(name);
                using var stop = honourCancel ? cancel.Register(() => gate.TrySetCanceled(cancel)) : default;
                Starts.Add(new Started(name, Environment.CurrentManagedThreadId, Thread.CurrentThread.IsThreadPoolThread, cancel), CancellationToken.None);
                return await gate.Task;
            } finally {
                Interlocked.Decrement(ref inside);
            }
        }

        public Started NextStart() => Take(Starts, "a build to start");

        public void Release(string name) => Gate(name).TrySetResult(ResultOf(name));

        public void Fail(string name, Exception e) => Gate(name).TrySetException(e);
    }

    /// <summary>A window thread in miniature: what is posted waits until the test runs it, on the test's own thread.</summary>
    private sealed class QueuedContext : SynchronizationContext {
        private readonly BlockingCollection<(SendOrPostCallback Callback, object? State)> posted = [];

        public int Waiting => posted.Count;

        public override void Post(SendOrPostCallback d, object? state) => posted.Add((d, state));

        public override void Send(SendOrPostCallback d, object? state) => throw new NotSupportedException("the queue only posts");

        /// <summary>Waits for something to be posted and leaves it waiting.</summary>
        public void WaitForPost() {
            var item = Take(posted, "something to be posted");
            posted.Add(item);
        }

        public void RunNext() {
            var (callback, state) = Take(posted, "something to be posted");
            callback(state);
        }
    }

    /// <summary>What a queue raised, collected from whatever thread raised it.</summary>
    private sealed class Raised {
        public BlockingCollection<BuildDone> Finished { get; } = [];
        public ConcurrentQueue<(bool Building, int Thread)> Busy { get; } = new();
        public ConcurrentQueue<int> FinishedThreads { get; } = new();

        public Raised(TuneBuildQueue queue) {
            queue.Finished += done => {
                FinishedThreads.Enqueue(Environment.CurrentManagedThreadId);
                Finished.Add(done);
            };
            queue.BusyChanged += () => Busy.Enqueue((queue.IsBuilding, Environment.CurrentManagedThreadId));
        }
    }

    [Fact]
    public void OneJobRunsAndFinishes() => OnOwnThread(() => {
        var builds = new FakeBuilds();
        using var queue = new TuneBuildQueue(builds.Run, null);
        var raised = new Raised(queue);
        Assert.False(queue.IsBuilding);
        Assert.True(queue.WhenIdle().IsCompleted, "an idle queue is idle at once");

        var job = Job("a");
        queue.Request(job);
        Assert.True(queue.IsBuilding);
        var started = builds.NextStart();
        Assert.Equal("a", started.Name);
        Assert.NotEqual(Environment.CurrentManagedThreadId, started.Thread);
        Assert.True(started.OnPool, "even the part of the build before its first await runs away from the window");

        builds.Release("a");
        var done = Take(raised.Finished, "the build to finish");
        Assert.Same(job, done.Job);
        Assert.Equal(["a"], done.Result?.Problems);
        Assert.Null(done.Failure);
        Within(queue.WhenIdle(), "the queue to be idle");
        Assert.False(queue.IsBuilding);
        Assert.Equal([true, false], raised.Busy.Select(b => b.Building));
    });

    [Fact]
    public void JobsRunOneAtATime() => OnOwnThread(() => {
        // The window's thread is in the test's hands: a job's end is handled only when the test
        // runs it, so the next job cannot start before then, whatever the timing.
        var context = new QueuedContext();
        var builds = new FakeBuilds();
        using var queue = new TuneBuildQueue(builds.Run, context);
        var raised = new Raised(queue);

        queue.Request(Job("1"));
        for (var i = 1; i <= 5; i++) {
            var started = builds.NextStart();
            Assert.Equal($"{i}", started.Name);
            if (i < 5) queue.Request(Job($"{i + 1}"));
            Assert.Equal(1, builds.Inside);
            builds.Release(started.Name);
            context.WaitForPost();
            Assert.Equal(0, builds.Inside);
            Assert.Empty(builds.Starts);
            context.RunNext();
        }
        Within(queue.WhenIdle(), "the queue to be idle");
        Assert.Equal(1, builds.MostInside);
        Assert.Equal(["1", "2", "3", "4", "5"], builds.Ran);
        Assert.Equal(["5"], raised.Finished.Select(d => d.Job.PickedEcuId));
    });

    [Fact]
    public void ManyRequestsFromManyThreadsStillRunOneAtATime() => OnOwnThread(() => {
        var inside = 0;
        var mostInside = 0;
        async Task<BuildResult> Run(BuildJob job, CancellationToken cancel) {
            var now = Interlocked.Increment(ref inside);
            for (var most = Volatile.Read(ref mostInside); now > most; most = Volatile.Read(ref mostInside)) {
                if (Interlocked.CompareExchange(ref mostInside, now, most) == most) break;
            }
            await Task.Yield();
            Interlocked.Decrement(ref inside);
            return ResultOf(job.PickedEcuId);
        }
        using var queue = new TuneBuildQueue(Run, null);
        var raised = new Raised(queue);

        var requesters = Enumerable.Range(0, 8).Select(t => Task.Run(() => {
            for (var i = 0; i < 200; i++) queue.Request(Job($"{t}-{i}"));
        })).ToArray();
        Within(Task.WhenAll(requesters), "the requests");
        queue.Request(Job("last"));
        Within(queue.WhenIdle(), "the queue to be idle");

        // Without a context the endings are handled on the threads the builds ended on, so neither the
        // order of what was raised nor the count of the turns to idle says anything here: only one at a time does.
        Assert.Equal(1, mostInside);
        Assert.False(queue.IsBuilding);
    });

    [Fact]
    public void ANewerRequestReplacesThePendingOne() => OnOwnThread(() => {
        var builds = new FakeBuilds();
        using var queue = new TuneBuildQueue(builds.Run, null);
        var raised = new Raised(queue);

        queue.Request(Job("a"));
        Assert.Equal("a", builds.NextStart().Name);
        queue.Request(Job("b"));
        queue.Request(Job("c"));
        builds.Release("a");
        Assert.Equal("c", builds.NextStart().Name);
        builds.Release("c");
        Within(queue.WhenIdle(), "the queue to be idle");

        Assert.Equal(["a", "c"], builds.Ran);
        Assert.Equal(["c"], raised.Finished.Select(d => d.Job.PickedEcuId));
    });

    [Fact]
    public void TheResultOfAJobThatWasOvertakenIsDropped() => OnOwnThread(() => {
        var builds = new FakeBuilds();
        using var queue = new TuneBuildQueue(builds.Run, null);
        var raised = new Raised(queue);

        queue.Request(Job("a"));
        builds.NextStart();
        queue.Request(Job("b"));
        builds.Release("a");
        // The end of a is handled before b starts: had its result been shown, it would be here.
        Assert.Equal("b", builds.NextStart().Name);
        Assert.Empty(raised.Finished);

        builds.Release("b");
        var done = Take(raised.Finished, "b to finish");
        Assert.Equal("b", done.Job.PickedEcuId);
        Assert.Equal(["b"], done.Result?.Problems);
        Within(queue.WhenIdle(), "the queue to be idle");
        Assert.Empty(raised.Finished);
    });

    [Fact]
    public void ARequestMadeWhileAJobEndsWaitsForItsEnd() => OnOwnThread(() => {
        // a's build has returned, but its end is still waiting on the window's thread when b is
        // asked for: b waits for that end, and a's result, older than b, is not shown.
        var context = new QueuedContext();
        var builds = new FakeBuilds();
        using var queue = new TuneBuildQueue(builds.Run, context);
        var raised = new Raised(queue);

        queue.Request(Job("a"));
        builds.NextStart();
        builds.Release("a");
        context.WaitForPost();
        queue.Request(Job("b"));
        Assert.Empty(builds.Starts);
        Assert.Equal(1, context.Waiting);

        context.RunNext();
        Assert.Empty(raised.Finished);
        Assert.Equal("b", builds.NextStart().Name);
        builds.Release("b");
        context.RunNext();
        Assert.Equal(["b"], raised.Finished.Select(d => d.Job.PickedEcuId));
        Assert.False(queue.IsBuilding);
    });

    [Fact]
    public void AFailureIsReportedNotThrown() => OnOwnThread(() => {
        var builds = new FakeBuilds();
        Task<BuildResult> Run(BuildJob job, CancellationToken cancel) =>
            job.PickedEcuId == "at once" ? throw new InvalidOperationException("The assembler is gone.") : builds.Run(job, cancel);
        using var queue = new TuneBuildQueue(Run, null);
        var raised = new Raised(queue);

        // A build that throws before it awaits anything.
        queue.Request(Job("at once"));
        var done = Take(raised.Finished, "the build to finish");
        Assert.Null(done.Result);
        Assert.Equal("The assembler is gone.", Assert.IsType<InvalidOperationException>(done.Failure).Message);
        Within(queue.WhenIdle(), "the queue to be idle");

        // A build that throws later.
        queue.Request(Job("later"));
        builds.NextStart();
        builds.Fail("later", new IOException("The disk is full."));
        done = Take(raised.Finished, "the build to finish");
        Assert.Null(done.Result);
        Assert.Equal("The disk is full.", Assert.IsType<IOException>(done.Failure).Message);

        // The queue keeps working.
        queue.Request(Job("after"));
        builds.NextStart();
        builds.Release("after");
        done = Take(raised.Finished, "the build to finish");
        Assert.Equal(["after"], done.Result?.Problems);
        Assert.Null(done.Failure);
        Within(queue.WhenIdle(), "the queue to be idle");
        Assert.False(queue.IsBuilding);
    });

    [Fact]
    public void ACancelTheQueueDidNotAskForIsAFailure() => OnOwnThread(() => {
        var builds = new FakeBuilds();
        using var queue = new TuneBuildQueue(builds.Run, null);
        var raised = new Raised(queue);

        queue.Request(Job("a"));
        builds.NextStart();
        builds.Fail("a", new OperationCanceledException("The assembler was stopped by someone else."));
        var done = Take(raised.Finished, "the build to finish");
        Assert.Null(done.Result);
        Assert.Equal("The assembler was stopped by someone else.", Assert.IsType<OperationCanceledException>(done.Failure).Message);
        Within(queue.WhenIdle(), "the queue to be idle");
        Assert.False(queue.IsBuilding);
    });

    [Fact]
    public void WhoWaitsForIdleIsLetGoBeforeTheTurnToIdleIsRaised() => OnOwnThread(() => {
        var builds = new FakeBuilds();
        using var queue = new TuneBuildQueue(builds.Run, null);
        Task? idle = null;
        bool? letGoFirst = null;
        queue.BusyChanged += () => {
            if (queue.IsBuilding || letGoFirst is not null) return;
            letGoFirst = idle!.IsCompleted;
            // A handler that asks for another build at once.
            queue.Request(Job("b"));
        };

        queue.Request(Job("a"));
        builds.NextStart();
        idle = queue.WhenIdle();
        builds.Release("a");
        Assert.Equal("b", builds.NextStart().Name);
        Assert.True(letGoFirst, "the waiter was let go after the handler had asked for another build");
        builds.Release("b");
        Within(queue.WhenIdle(), "the queue to be idle");
    });

    [Fact]
    public void AContextThatRefusesTheEndEndsTheQueue() => OnOwnThread(() => {
        var builds = new FakeBuilds();
        using var queue = new TuneBuildQueue(builds.Run, new GoneContext());
        var raised = new Raised(queue);

        queue.Request(Job("a"));
        builds.NextStart();
        var idle = queue.WhenIdle();
        builds.Release("a");
        Within(idle, "the queue to let its waiters go");
        Assert.False(queue.IsBuilding);
        Assert.Empty(raised.Finished);
        Assert.Throws<ObjectDisposedException>(() => queue.Request(Job("b")));
    });

    /// <summary>A window whose handle is gone: whatever is posted to it is refused.</summary>
    private sealed class GoneContext : SynchronizationContext {
        public override void Post(SendOrPostCallback d, object? state) => throw new InvalidOperationException("The window handle is gone.");
    }

    [Fact]
    public void IsBuildingIsTrueFromTheRequestUntilTheLastJobEnds() => OnOwnThread(() => {
        var builds = new FakeBuilds();
        using var queue = new TuneBuildQueue(builds.Run, null);
        var raised = new Raised(queue);
        // The window asks for another build when the first ends, as it does when the tune changed meanwhile.
        queue.Finished += done => {
            if (done.Job.PickedEcuId == "a") queue.Request(Job("b"));
        };

        queue.Request(Job("a"));
        Assert.True(queue.IsBuilding);
        Assert.Equal([(true, Environment.CurrentManagedThreadId)], raised.Busy);
        builds.NextStart();
        Assert.True(queue.IsBuilding);
        builds.Release("a");
        Assert.Equal("b", builds.NextStart().Name);
        Assert.True(queue.IsBuilding);
        builds.Release("b");
        Within(queue.WhenIdle(), "the queue to be idle");

        Assert.False(queue.IsBuilding);
        Assert.Equal(["a", "b"], raised.Finished.Select(d => d.Job.PickedEcuId));
        Assert.Equal([true, false], raised.Busy.Select(b => b.Building));
    });

    [Fact]
    public void DisposingCancelsTheRunningJobAndRaisesNothing() => OnOwnThread(() => {
        var builds = new FakeBuilds();
        var queue = new TuneBuildQueue(builds.Run, null);
        var raised = new Raised(queue);

        queue.Request(Job("a"));
        var started = builds.NextStart();
        queue.Request(Job("b"));
        queue.Dispose();
        Assert.True(started.Cancel.IsCancellationRequested);
        Assert.False(queue.IsBuilding);
        Within(queue.WhenIdle(), "the cancelled build to end");
        Assert.Throws<ObjectDisposedException>(() => queue.Request(Job("c")));
        queue.Dispose();

        Assert.Equal(["a"], builds.Ran);
        Assert.Empty(raised.Finished);
        Assert.Equal([true], raised.Busy.Select(b => b.Building));
    });

    [Fact]
    public void AJobThatIgnoresTheCancelRaisesNothingWhenItEnds() => OnOwnThread(() => {
        var builds = new FakeBuilds(honourCancel: false);
        var queue = new TuneBuildQueue(builds.Run, null);
        var raised = new Raised(queue);

        queue.Request(Job("a"));
        builds.NextStart();
        queue.Dispose();
        var idle = queue.WhenIdle();
        Assert.False(idle.IsCompleted, "the build still runs, so its folder is still in use");
        builds.Release("a");
        Within(idle, "the build to end");

        Assert.Empty(raised.Finished);
        Assert.Equal([true], raised.Busy.Select(b => b.Building));
    });

    [Fact]
    public void AnEndingQueuedBeforeDisposeRaisesNothing() => OnOwnThread(() => {
        var context = new QueuedContext();
        var builds = new FakeBuilds();
        var queue = new TuneBuildQueue(builds.Run, context);
        var raised = new Raised(queue);

        queue.Request(Job("a"));
        builds.NextStart();
        builds.Release("a");
        context.WaitForPost();
        queue.Dispose();
        Assert.True(queue.WhenIdle().IsCompleted, "the build has returned, so its folder is free");
        context.RunNext();

        Assert.Empty(raised.Finished);
        Assert.Equal([true], raised.Busy.Select(b => b.Building));
    });

    [Fact]
    public void AFinishedHandlerMayDisposeTheQueue() => OnOwnThread(() => {
        var builds = new FakeBuilds();
        var queue = new TuneBuildQueue(builds.Run, null);
        var raised = new Raised(queue);
        queue.Finished += _ => queue.Dispose();

        queue.Request(Job("a"));
        builds.NextStart();
        builds.Release("a");
        Take(raised.Finished, "the build to finish");
        Within(queue.WhenIdle(), "the queue to be idle");

        Assert.Equal([true], raised.Busy.Select(b => b.Building));
        Assert.Throws<ObjectDisposedException>(() => queue.Request(Job("b")));
    });

    [Fact]
    public void DisposingOnTheWindowThreadNeitherWaitsNorLeavesTheFolderLocked() => OnOwnThread(() => {
        var folder = NewFolder();
        var opened = new BlockingCollection<CancellationToken>();
        async Task<BuildResult> Run(BuildJob job, CancellationToken cancel) {
            // As the assembler does: a file in the build folder stays open until the build ends.
            using var image = new FileStream(Path.Combine(folder, "base.bin"), FileMode.Create, FileAccess.Write, FileShare.None);
            var held = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            using var stop = cancel.Register(() => held.TrySetCanceled(cancel));
            opened.Add(cancel);
            await held.Task;
            return ResultOf(job.PickedEcuId);
        }
        var context = new QueuedContext();
        var queue = new TuneBuildQueue(Run, context);
        var raised = new Raised(queue);

        queue.Request(Job("a"));
        var cancel = Take(opened, "the build to open its file");
        Assert.ThrowsAny<IOException>(() => Directory.Delete(folder, recursive: true));

        // The window's thread is not run while waiting: the dispose must not need it.
        queue.Dispose();
        Assert.True(cancel.IsCancellationRequested);
        Within(queue.WhenIdle(), "the cancelled build to end");
        BuildFolders.Delete(folder);
        Assert.False(Directory.Exists(folder), "the folder of a cancelled build can be deleted");

        while (context.Waiting > 0) context.RunNext();
        Assert.Empty(raised.Finished);
        Assert.Equal([true], raised.Busy.Select(b => b.Building));
    });

    [Fact]
    public void EventsArriveOnTheContext() => OnOwnThread(() => {
        var context = new QueuedContext();
        var builds = new FakeBuilds();
        using var queue = new TuneBuildQueue(builds.Run, context);
        var raised = new Raised(queue);
        var window = Environment.CurrentManagedThreadId;

        queue.Request(Job("a"));
        builds.NextStart();
        builds.Release("a");
        context.WaitForPost();
        Assert.Empty(raised.Finished);
        Assert.Equal([true], raised.Busy.Select(b => b.Building));
        Assert.True(queue.IsBuilding);

        context.RunNext();
        Assert.Equal(["a"], raised.Finished.Select(d => d.Job.PickedEcuId));
        Assert.Equal([window], raised.FinishedThreads);
        Assert.Equal([(true, window), (false, window)], raised.Busy);
        Assert.Equal(0, context.Waiting);
        Assert.True(queue.WhenIdle().IsCompleted);
    });

    [Fact]
    public void EventsArriveOnTheWindowThread() => OnOwnThread(() => {
        using var context = new WindowsFormsSynchronizationContext();
        var builds = new FakeBuilds();
        using var queue = new TuneBuildQueue(builds.Run, context);
        var raised = new Raised(queue);
        var window = Environment.CurrentManagedThreadId;
        queue.BusyChanged += () => {
            if (!queue.IsBuilding) Application.ExitThread();
        };
        var timedOut = false;
        using var patience = new System.Windows.Forms.Timer { Interval = (int)Patience.TotalMilliseconds };
        patience.Tick += (_, _) => {
            timedOut = true;
            Application.ExitThread();
        };

        queue.Request(Job("a"));
        builds.Release("a");
        patience.Start();
        Application.Run();

        Assert.False(timedOut, "waited ten seconds for the build to finish");
        Assert.Equal([window], raised.FinishedThreads);
        Assert.Equal([(true, window), (false, window)], raised.Busy);
    }, ApartmentState.STA);
}
