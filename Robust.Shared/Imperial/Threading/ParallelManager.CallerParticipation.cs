using System;
using System.Diagnostics;
using System.Threading;
using Robust.Shared.Imperial.Threading;
using Robust.Shared.Imperial.Threading.Types;
using Robust.Shared.Log;

#pragma warning disable IDE0130
namespace Robust.Shared.Threading;

internal sealed partial class ParallelManager
{
    /// <summary>
    /// Amount of processor pauses between two looks at whether the helpers are done.
    /// </summary>
    private const int SpinPauses = 16;

    private ParallelBlockingMode _blockingMode = ParallelBlockingMode.Caller;

    /// <summary>
    /// How long a caller spins for its helpers before it goes to sleep, in <see cref="Stopwatch"/> ticks.
    /// </summary>
    private long _callerSpinTicks;

    private void InitializeCallerParticipation()
    {
        _cfg.OnValueChanged(ThreadingICCvars.BlockingMode, OnBlockingModeChanged, true);
        _cfg.OnValueChanged(ThreadingICCvars.CallerSpinMicroseconds, OnCallerSpinChanged, true);
    }

    private void OnBlockingModeChanged(int value)
    {
        _blockingMode = (ParallelBlockingMode)value;
    }

    private void OnCallerSpinChanged(int value)
    {
        _callerSpinTicks = Math.Max(0, value) * Stopwatch.Frequency / 1_000_000;
    }

    /// <summary>
    /// Runs every batch of <paramref name="job"/> and returns once all of them are done.
    /// The calling thread executes batches alongside the thread pool.
    /// </summary>
    private void ProcessNowWithCaller(IParallelRangeRobustJob job, int amount)
    {
        var batchSize = job.BatchSize;
        var batches = (int) MathF.Ceiling(amount / (float) batchSize);
        var run = new CallerRun(_sawmill, job, amount, batchSize, batches);

        // The caller is one of the workers, so one helper less than there are batches or cores is enough.
        var helpers = Math.Min(batches, Math.Min(ParallelProcessCount, Environment.ProcessorCount)) - 1;

        for (var i = 0; i < helpers; i++)
        {
            // Same queueing as InternalProcess: UnsafeQueue is fine as long as we don't use async locals.
            ThreadPool.UnsafeQueueUserWorkItem(run, true);
        }

        run.Execute();
        run.WaitForCompletion(_callerSpinTicks);
    }

    /// <summary>
    /// One blocking run of a parallel job, shared by the caller and the pool threads that help it.
    /// A helper that only starts once every batch is claimed finds nothing to do and leaves at once.
    /// </summary>
    private sealed class CallerRun : IThreadPoolWorkItem
    {
        private readonly ISawmill _sawmill;
        private readonly IParallelRangeRobustJob _job;
        private readonly int _amount;
        private readonly int _batchSize;
        private readonly int _batches;

        /// <summary>
        /// Index of the next batch nobody has claimed yet. Goes past <see cref="_batches"/> once all are claimed.
        /// </summary>
        private int _next;

        /// <summary>
        /// Amount of batches that have finished running.
        /// </summary>
        private int _completed;

        public CallerRun(ISawmill sawmill, IParallelRangeRobustJob job, int amount, int batchSize, int batches)
        {
            _sawmill = sawmill;
            _job = job;
            _amount = amount;
            _batchSize = batchSize;
            _batches = batches;
        }

        /// <summary>
        /// Claims and runs batches until none are left. Called by the caller of the job and by every helper.
        /// </summary>
        public void Execute()
        {
            while (true)
            {
                var index = Interlocked.Increment(ref _next) - 1;

                if (index >= _batches)
                    return;

                var start = index * _batchSize;
                var end = Math.Min(start + _batchSize, _amount);

                try
                {
                    _job.ExecuteRange(start, end);
                }
                catch (Exception exc)
                {
                    LogException(exc);
                }
                finally
                {
                    CompleteBatch();
                }
            }
        }

        /// <summary>
        /// Blocks until the helpers have finished the batches they claimed.
        /// Spins first, because a helper that is still running is usually done sooner than the caller could be woken up again.
        /// </summary>
        /// <param name="spinTicks">How long to spin before going to sleep, in <see cref="Stopwatch"/> ticks.</param>
        public void WaitForCompletion(long spinTicks)
        {
            if (Volatile.Read(ref _completed) == _batches)
                return;

            var spinStart = Stopwatch.GetTimestamp();

            while (Stopwatch.GetTimestamp() - spinStart < spinTicks)
            {
                if (Volatile.Read(ref _completed) == _batches)
                    return;

                Thread.SpinWait(SpinPauses);
            }

            // Monitor waits on an event the runtime keeps per thread, so sleeping here creates no kernel object.
            lock (this)
            {
                while (Volatile.Read(ref _completed) != _batches)
                {
                    Monitor.Wait(this);
                }
            }
        }

        /// <summary>
        /// Counts a finished batch and wakes the caller if it was the last one.
        /// </summary>
        private void CompleteBatch()
        {
            if (Interlocked.Increment(ref _completed) != _batches)
                return;

            lock (this)
            {
                Monitor.PulseAll(this);
            }
        }

        private void LogException(Exception exc)
        {
            try
            {
                _sawmill.Error($"Exception in ParallelManager: {exc}");
            }
            catch
            {
                // A log handler that throws must not end this thread's part in the run. On a helper the exception
                // would escape the thread pool work item and end the process, on the caller ProcessNow would return
                // while helpers may still be running batches.
            }
        }
    }
}
