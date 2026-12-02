using System.Collections.Generic;

#pragma warning disable IDE0130
namespace Robust.Shared.GameObjects;

public sealed partial class TransformComponent
{
    /// <summary>
    /// Children of this entity that are not inside a container, as found by the entity lookup system.
    /// Null until a search first finds one, after that an empty list whenever the last search found none.
    /// Only meaningful while <see cref="LooseChildrenCached"/> is set.
    /// </summary>
    internal List<EntityUid>? LooseChildren;

    /// <summary>
    /// Whether <see cref="LooseChildren"/> still describes the children of this entity.
    /// Cleared whenever a child is added or removed, or a child enters or leaves a container.
    /// </summary>
    internal bool LooseChildrenCached;
}
