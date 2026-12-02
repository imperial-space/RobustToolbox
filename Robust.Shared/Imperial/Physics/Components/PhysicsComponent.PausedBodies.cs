#pragma warning disable IDE0130
namespace Robust.Shared.Physics.Components;

public sealed partial class PhysicsComponent
{
    /// <summary>
    /// Whether the physics system holds this awake body outside of its set of awake bodies because the entity is paused.
    /// Owned by the physics system, nothing else should write it.
    /// </summary>
    internal bool HeldByPause;
}
