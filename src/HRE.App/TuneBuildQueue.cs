using System.Diagnostics.CodeAnalysis;
using HRE.Build;
using HRE.Definitions;

namespace HRE.App;

/// <summary>
/// A build asked for: the tune as it was when the build was asked for, the ECU picked in the
/// window, and the ECU the build is for (the ECU the base was written for when the picked one
/// cannot be built).
/// </summary>
public sealed record BuildJob(Tune Tune, string PickedEcuId, string BuildEcuId);

/// <summary>How a build ended: exactly one of <see cref="Result"/> and <see cref="Failure"/> is set.</summary>
public sealed record BuildDone(BuildJob Job, BuildResult? Result, Exception? Failure);

/// <summary>
/// Runs the builds of a tune away from the window, one at a time, and shows only the newest. The rules:
/// <list type="number">
/// <item>At most one job runs at a time. A job is started with <see cref="Task.Run(Func{Task})"/>, so even
/// the part of the build before its first <c>await</c> is off the caller's thread.</item>
/// <item><see cref="Request"/> while nothing runs starts the job. <see cref="Request"/> while a job runs
/// makes the new job the pending one, replacing any pending job, which is dropped without running.</item>
/// <item><see cref="IsBuilding"/> turns true in <see cref="Request"/> (on the caller's thread, which raises
/// <see cref="BusyChanged"/> there when the queue was idle) and turns false only when a job ends with
/// nothing pending.</item>
/// <item>When a job ends, one callback is posted to the context (or run where the job ended when there is
/// no context). In it, in this order: the job is marked ended; if it is the latest job requested,
/// <see cref="Finished"/> is raised with its result or its failure, otherwise the result is dropped; if a
/// job is pending, it starts (a <see cref="Request"/> from a handler of <see cref="Finished"/> starts its
/// job itself, as nothing runs then); if nothing runs or is pending, <see cref="IsBuilding"/> turns false,
/// the tasks of <see cref="WhenIdle"/> complete and <see cref="BusyChanged"/> is raised. So a
/// <see cref="Request"/> from a handler of <see cref="Finished"/> keeps the queue busy without
/// <see cref="IsBuilding"/> flickering.</item>
/// <item>State is guarded by a lock; events are raised outside it.</item>
/// <item>An exception thrown by the build is reported as <see cref="BuildDone.Failure"/>, never thrown.
/// After <see cref="Dispose"/>, an <see cref="OperationCanceledException"/> from the cancelled build is
/// dropped silently.</item>
/// <item><see cref="Dispose"/> cancels the token of the running job, drops the pending one, turns
/// <see cref="IsBuilding"/> false, raises nothing afterwards, and does not block. A queue whose context
/// refuses the end of a job (the window's handle is gone) ends as if disposed. <see cref="Request"/> after <see cref="Dispose"/> throws
/// <see cref="ObjectDisposedException"/>. <see cref="WhenIdle"/> after <see cref="Dispose"/> completes when
/// the cancelled job has ended, so the caller may then delete the build folder.</item>
/// <item><see cref="WhenIdle"/> completes at once when idle.</item>
/// <item>A handler of <see cref="Finished"/> that throws does not stop the queue: the pending job still
/// starts, or the queue still turns idle (its waiters let go, <see cref="BusyChanged"/> raised), before the
/// exception goes on. With a context, it goes on out of the posted callback, on the context's thread, as
/// any exception there does (for the window, its handler of unhandled exceptions). Without a context, the
/// callback ran on the pool thread where the build ended, inside the task the job was started with, which
/// nobody waits for: the exception faults that task and is thrown nowhere; it is seen only by
/// <see cref="TaskScheduler.UnobservedTaskException"/>, when that task is collected.</item>
/// </list>
/// The queue is meant to be used from the thread of its context: the events are in order there.
/// </summary>
[SuppressMessage("Naming", "CA1711:Identifiers should not have incorrect suffix", Justification = "It is a queue of builds, though not a collection.")]
public sealed class TuneBuildQueue : IDisposable {
    private readonly Func<BuildJob, CancellationToken, Task<BuildResult>> run;
    private readonly SynchronizationContext? context;
    private readonly Lock gate = new();

    // Everything below is read and written only under the gate.
    private long requested;
    private Entry? current;
    private Entry? pending;
    private bool building;
    private bool disposed;
    private TaskCompletionSource? idle;

    /// <summary>A job and its place in the order of requests.</summary>
    private sealed class Entry(BuildJob job, long number) {
        public BuildJob Job { get; } = job;
        public long Number { get; } = number;

        // Never disposed: it has no timer and no wait handle, and a cancel may still be running its
        // callbacks when the build returns.
        public CancellationTokenSource Cancel { get; } = new();

        /// <summary>The build has returned: the folder is no longer in use. Under the gate.</summary>
        public bool Returned { get; set; }
    }

    /// <param name="run">The build: it is given the job and a token that is cancelled only by <see cref="Dispose"/>.</param>
    /// <param name="context">Where the end of a job is handled and the events are raised, the window's; null to handle it where the job ended.</param>
    public TuneBuildQueue(Func<BuildJob, CancellationToken, Task<BuildResult>> run, SynchronizationContext? context) {
        ArgumentNullException.ThrowIfNull(run);
        this.run = run;
        this.context = context;
    }

    /// <summary>True from a <see cref="Request"/> until the last job asked for has ended; false after <see cref="Dispose"/>.</summary>
    public bool IsBuilding {
        get {
            lock (gate) return building;
        }
    }

    /// <summary>The latest job asked for has ended. Raised on the context.</summary>
    public event Action<BuildDone>? Finished;

    /// <summary><see cref="IsBuilding"/> changed.</summary>
    public event Action? BusyChanged;

    /// <summary>Asks for a build: it starts now if nothing runs, or else after the running one, in place of any job still waiting.</summary>
    /// <exception cref="ObjectDisposedException">The queue was disposed.</exception>
    public void Request(BuildJob job) {
        ArgumentNullException.ThrowIfNull(job);
        Entry? start = null;
        bool turnedBusy;
        lock (gate) {
            ObjectDisposedException.ThrowIf(disposed, this);
            var entry = new Entry(job, ++requested);
            turnedBusy = !building;
            building = true;
            if (current is null) {
                current = start = entry;
            } else {
                pending = entry;
            }
        }
        // Raised before the job starts, so that the turn to idle cannot overtake it; a handler that
        // throws must not leave the job marked running but never started.
        try {
            if (turnedBusy) BusyChanged?.Invoke();
        } finally {
            if (start is not null) Start(start);
        }
    }

    /// <summary>Completes when nothing runs or waits; after <see cref="Dispose"/>, when the cancelled build has returned.</summary>
    public Task WhenIdle() {
        lock (gate) {
            var free = disposed ? current is null || current.Returned : !building;
            if (free) return Task.CompletedTask;
            idle ??= new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            return idle.Task;
        }
    }

    /// <summary>Cancels the running build and drops the waiting one; nothing is raised afterwards. Does not wait for the build.</summary>
    public void Dispose() {
        TaskCompletionSource? released = null;
        lock (gate) {
            if (disposed) return;
            disposed = true;
            building = false;
            pending = null;
            if (current is { Returned: false }) {
                // The token turns cancelled now; what is registered on it runs on the thread pool,
                // so none of the build runs here, on the window's thread, under the gate.
                _ = current.Cancel.CancelAsync();
            } else {
                released = idle;
                idle = null;
            }
        }
        released?.TrySetResult();
    }

    private void Start(Entry entry) => _ = Task.Run(() => Execute(entry));

    private async Task Execute(Entry entry) {
        BuildResult? result = null;
        Exception? failure = null;
        try {
            // Whatever context the pool thread may carry, the end is handled here and posted below.
            result = await run(entry.Job, entry.Cancel.Token).ConfigureAwait(false);
            if (result is null) failure = new InvalidOperationException("the build gave no result");
        } catch (Exception e) {
            failure = e;
        }

        TaskCompletionSource? released = null;
        bool gone;
        lock (gate) {
            entry.Returned = true;
            gone = disposed;
            if (gone) {
                released = idle;
                idle = null;
            }
        }
        if (gone) {
            released?.TrySetResult();
            return;
        }
        if (context is null) {
            End(entry, result, failure);
            return;
        }
        try {
            context.Post(_ => End(entry, result, failure), null);
        } catch (Exception e) when (e is InvalidOperationException or ObjectDisposedException) {
            // The window's handle is gone (it closed without disposing the queue): nobody is left to
            // hear of the end, so the queue ends here and whoever waits for it to be idle is let go.
            lock (gate) {
                disposed = true;
                building = false;
                pending = null;
                current = null;
                released = idle;
                idle = null;
            }
            released?.TrySetResult();
        }
    }

    /// <summary>The end of a job, on the context.</summary>
    private void End(Entry entry, BuildResult? result, Exception? failure) {
        bool latest;
        lock (gate) {
            if (disposed) return;
            current = null;
            latest = entry.Number == requested;
        }
        try {
            if (latest) Finished?.Invoke(new BuildDone(entry.Job, failure is null ? result : null, failure));
        } finally {
            Continue();
        }
    }

    /// <summary>Starts the pending job, or turns idle when nothing runs or waits.</summary>
    private void Continue() {
        Entry? next = null;
        TaskCompletionSource? released = null;
        lock (gate) {
            // Nothing building: another ending already turned the queue idle (without a context, two
            // endings may overlap), and it must not be turned idle twice.
            if (disposed || current is not null || !building) return;
            if (pending is not null) {
                current = next = pending;
                pending = null;
            } else {
                building = false;
                released = idle;
                idle = null;
            }
        }
        if (next is not null) {
            Start(next);
            return;
        }
        // The waiters are let go first: a handler of BusyChanged that asks for another build must
        // not see WhenIdle complete while that build runs.
        released?.TrySetResult();
        BusyChanged?.Invoke();
    }
}
