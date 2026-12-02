namespace Robust.Shared.Imperial.Physics.Types;

/// <summary>
/// Kinds of items a physics substep goes through. Each kind is a running total over all substeps,
/// so dividing its rate by the rate of <see cref="Substeps"/> gives the average amount per substep.
/// The value is the index of the kind in the metric tables, so the values stay contiguous from zero.
/// </summary>
internal enum PhysicsWorkKind : byte
{
    /// <summary>
    /// Substeps run.
    /// </summary>
    Substeps = 0,

    /// <summary>
    /// Bodies in the set of awake bodies when the islands get built. Awake bodies the server holds because their entity is paused are not in it.
    /// </summary>
    AwakeBodies = 1,

    /// <summary>
    /// Islands solved, the shared island of contact-less bodies included.
    /// </summary>
    Islands = 2,

    /// <summary>
    /// Bodies in the solved islands. A static body counts once for every island it is part of.
    /// </summary>
    IslandBodies = 3,

    /// <summary>
    /// Contacts in the solved islands.
    /// </summary>
    IslandContacts = 4,

    /// <summary>
    /// Bodies whose transform changed when the solved positions were written back.
    /// </summary>
    MovedBodies = 5,

    /// <summary>
    /// All contacts that exist, awake or not.
    /// </summary>
    Contacts = 6,

    /// <summary>
    /// Contacts that had their manifold updated.
    /// </summary>
    LiveContacts = 7,

    /// <summary>
    /// Fixture proxies in the move buffer when new contacts were looked for.
    /// </summary>
    MovedProxies = 8,

    /// <summary>
    /// Fixture pairs the broadphase reported as new.
    /// </summary>
    NewPairs = 9,

    /// <summary>
    /// Contacts destroyed.
    /// </summary>
    DestroyedContacts = 10,

    /// <summary>
    /// Contacts the contact update looked at, whether or not they turned out to need a manifold update.
    /// </summary>
    ScannedContacts = 11,
}
