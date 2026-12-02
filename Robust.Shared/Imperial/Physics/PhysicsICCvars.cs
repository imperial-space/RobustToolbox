using Robust.Shared.Configuration;

namespace Robust.Shared.Imperial.Physics;

[CVarDefs]
public sealed partial class PhysicsICCvars : CVars
{
    /// <summary>
    /// Whether the server keeps the awake body of a paused entity out of the set of awake bodies while nothing simulates it.
    /// Turning it off puts every such body back, which makes each substep walk all of them again.
    /// </summary>
    public static readonly CVarDef<bool> HoldPausedBodies = CVarDef.Create("physics.hold_paused_bodies", true, CVar.SERVERONLY);

    /// <summary>
    /// Amount of solver steps between two checks of the held bodies for a state nothing reported, such as IgnorePaused set at runtime.
    /// </summary>
    public static readonly CVarDef<int> HeldBodySweepInterval = CVarDef.Create("physics.held_body_sweep_interval", 64, CVar.SERVERONLY);

    /// <summary>
    /// Amount of contact updates between two that look at every contact instead of only at the contacts of awake bodies.
    /// At 1 every update looks at every contact.
    /// </summary>
    public static readonly CVarDef<int> FullContactScanInterval = CVarDef.Create("physics.full_contact_scan_interval", 64, CVar.REPLICATED | CVar.SERVER);
}
