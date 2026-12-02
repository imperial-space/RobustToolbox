namespace Robust.Shared.Imperial.Threading.Types;

/// <summary>
/// Ways of running the batches of a parallel job whose caller waits for it to finish.
/// </summary>
public enum ParallelBlockingMode
{
    /// <summary>
    /// Every batch is queued to the thread pool and the caller sleeps until the last one is done.
    /// </summary>
    Pool = 0,

    /// <summary>
    /// The caller runs batches itself and the thread pool helps with the ones it has not got to yet.
    /// </summary>
    Caller = 1,
}
