using Robust.Shared.Configuration;
using Robust.Shared.Imperial.Threading.Types;

namespace Robust.Shared.Imperial.Threading;

[CVarDefs]
public sealed partial class ThreadingICCvars : CVars
{
    /// <summary>
    /// How a parallel job that the caller waits for gets its batches run, a value of <see cref="ParallelBlockingMode"/>.
    /// </summary>
    public static readonly CVarDef<int> BlockingMode = CVarDef.Create("thread.parallel_blocking_mode", (int)ParallelBlockingMode.Caller);

    /// <summary>
    /// How many microseconds a caller that has run out of batches spins for the thread pool to finish the ones it took before the caller goes to sleep.
    /// Only matters in <see cref="ParallelBlockingMode.Caller"/>. At 0 the caller goes to sleep at once.
    /// </summary>
    public static readonly CVarDef<int> CallerSpinMicroseconds = CVarDef.Create("thread.parallel_caller_spin_microseconds", 100);
}
