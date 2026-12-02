namespace Robust.Shared.Imperial.Physics.Types;

/// <summary>
/// Parts of one physics substep that are timed separately while metrics are enabled.
/// The value is the index of the phase in the metric tables, so the values stay contiguous from zero.
/// </summary>
/// <remarks>
/// <see cref="FindNewContacts"/>, <see cref="CollideContacts"/> and <see cref="Step"/> are totals.
/// The values that follow each of them split that total up, so a total must not be summed with its own parts.
/// </remarks>
internal enum PhysicsPhase : byte
{
    /// <summary>
    /// Raising the before-solve event, which runs the before-solve update of every controller.
    /// </summary>
    BeforeSolve = 0,

    /// <summary>
    /// Total time of the broadphase pass that looks for new contacts.
    /// </summary>
    FindNewContacts = 1,

    /// <summary>
    /// Querying the broadphase trees for every proxy in the move buffer.
    /// </summary>
    FindNewContactsJob = 2,

    /// <summary>
    /// Turning the found pairs into contacts.
    /// </summary>
    FindNewContactsMerge = 3,

    /// <summary>
    /// Total time of updating the existing contacts.
    /// </summary>
    CollideContacts = 4,

    /// <summary>
    /// Gathering the contacts to update and dropping those that are no longer valid.
    /// </summary>
    CollideContactsScan = 5,

    /// <summary>
    /// Updating the manifolds of the contacts that are still alive.
    /// </summary>
    CollideContactsManifolds = 6,

    /// <summary>
    /// Raising the start and end collide events.
    /// </summary>
    CollideContactsEvents = 7,

    /// <summary>
    /// Total time of the solver step.
    /// </summary>
    Step = 8,

    /// <summary>
    /// Building islands out of the awake bodies.
    /// </summary>
    StepIslandBuild = 9,

    /// <summary>
    /// Solving the islands.
    /// </summary>
    StepSolve = 10,

    /// <summary>
    /// Writing the solved velocities and transforms back, including everything a transform write triggers.
    /// </summary>
    StepUpdateBodies = 11,

    /// <summary>
    /// Returning the island data to its pools.
    /// </summary>
    StepCleanup = 12,

    /// <summary>
    /// Raising the after-solve event, which runs the after-solve update of every controller.
    /// </summary>
    AfterSolve = 13,
}
