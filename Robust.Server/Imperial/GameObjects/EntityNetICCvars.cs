using Robust.Shared;
using Robust.Shared.Configuration;

namespace Robust.Server.Imperial.GameObjects;

[CVarDefs]
public sealed partial class EntityNetICCvars : CVars
{
    public static readonly CVarDef<int> SlowMessageMilliseconds = CVarDef.Create("net.slow_entity_message_ms", 100, CVar.SERVERONLY);
}
