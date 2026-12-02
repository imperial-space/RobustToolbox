using Robust.Shared.GameObjects;
using Robust.Shared.Physics.Components;
using Robust.Shared.Physics.Dynamics;
using Robust.Shared.Utility;

namespace Robust.Shared.Physics.Systems;

public partial class SharedPhysicsSystem
{
    #region AddRemove

    internal void AddAwakeBody(Entity<PhysicsComponent, TransformComponent> ent)
    {
        var body = ent.Comp1;

        if (!body.CanCollide)
        {
            Log.Error($"Tried to add non-colliding {ToPrettyString(ent)} as an awake body to map!");
            DebugTools.Assert(false);
            return;
        }

        if (body.BodyType == BodyType.Static)
        {
            Log.Error($"Tried to add static body {ToPrettyString(ent)} as an awake body to map!");
            DebugTools.Assert(false);
            return;
        }

        DebugTools.Assert(body.Awake);
        DebugTools.Assert(!AwakeBodies.Contains(ent));
        AwakeBodies.Add(ent);
        ScanJoinedBodyContacts(body); // Imperial Space Physics Awake Contact Scan
    }

    internal void RemoveSleepBody(Entity<PhysicsComponent, TransformComponent> ent)
    {
        DebugTools.Assert(!ent.Comp1.Awake);
        // Imperial Space Start Physics Paused Awake Bodies
        // DebugTools.Assert(AwakeBodies.Contains(ent));
        // AwakeBodies.Remove(ent);
        DebugTools.Assert(AwakeBodies.Contains(ent) || _heldBodies.Contains(ent));

        if (!AwakeBodies.Remove(ent))
            _heldBodies.Remove(ent);

        ent.Comp1.HeldByPause = false;
        // Imperial Space End Physics Paused Awake Bodies
    }


    #endregion
}
