#pragma warning disable IDE0130
namespace Robust.Shared.GameObjects;

public abstract partial class SharedTransformSystem
{
    /// <summary>
    /// Makes the entity lookup system search again for the children of this entity that are not inside a container.
    /// Has to be called whenever a child of the entity enters or leaves a container without changing its parent.
    /// </summary>
    internal void InvalidateLooseChildren(EntityUid parent)
    {
        if (XformQuery.TryGetComponent(parent, out var xform))
            xform.LooseChildrenCached = false;
    }
}
