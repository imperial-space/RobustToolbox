using System;
using System.Diagnostics;
using System.Linq;
using Prometheus;
using Robust.Shared.Imperial.Physics.Types;

#pragma warning disable IDE0130
namespace Robust.Shared.Physics.Systems;

public abstract partial class SharedPhysicsSystem
{
    private static readonly Histogram PhaseUsageHistogram = Metrics.CreateHistogram("robust_physics_phase_usage", "Amount of time spent in each phase of a physics substep", new HistogramConfiguration
    {
        LabelNames = new[] {"phase"},
        Buckets = Histogram.ExponentialBuckets(0.000_001, 1.5, 25)
    });

    private static readonly Counter WorkCounter = Metrics.CreateCounter(
        "robust_physics_work_total",
        "Amount of items the physics substeps went through, summed over all substeps",
        new CounterConfiguration { LabelNames = new[] {"kind"} }
    );

    private static readonly Histogram.Child[] PhaseMonitors = Enum.GetNames<PhysicsPhase>().Select(name => PhaseUsageHistogram.WithLabels(name)).ToArray();

    private static readonly Counter.Child[] WorkMonitors = Enum.GetNames<PhysicsWorkKind>().Select(name => WorkCounter.WithLabels(name)).ToArray();

    /// <summary>
    /// Bodies whose transform changed during the write-back of the current substep.
    /// Flushed into <see cref="PhysicsWorkKind.MovedBodies"/> once the write-back is done.
    /// </summary>
    private int _movedBodies;

    /// <summary>
    /// Starts timing a run of physics phases.
    /// </summary>
    /// <returns>The timestamp to pass to <see cref="LapPhase"/>, or zero while metrics are disabled.</returns>
    internal long StartPhaseTimer()
    {
        return MetricsEnabled ? Stopwatch.GetTimestamp() : 0;
    }

    /// <summary>
    /// Records the time since <paramref name="stamp"/> as one observation of <paramref name="phase"/>
    /// and moves <paramref name="stamp"/> to now, so the next phase is timed from here.
    /// </summary>
    internal void LapPhase(PhysicsPhase phase, ref long stamp)
    {
        if (!MetricsEnabled)
            return;

        var now = Stopwatch.GetTimestamp();
        PhaseMonitors[(int)phase].Observe(Stopwatch.GetElapsedTime(stamp, now).TotalSeconds);
        stamp = now;
    }

    /// <summary>
    /// Adds <paramref name="amount"/> items to the running total of <paramref name="kind"/>.
    /// </summary>
    internal void CountWork(PhysicsWorkKind kind, int amount)
    {
        if (!MetricsEnabled)
            return;

        WorkMonitors[(int)kind].Inc(amount);
    }
}
