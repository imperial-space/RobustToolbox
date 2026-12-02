#pragma warning disable IDE0130
namespace Robust.Shared.GameObjects;

public abstract partial class MetaDataSystem
{
    /// <summary>
    /// Drops the list of loose children the parent of the entity keeps if the change of its flags moved it into or out of a container.
    /// The container system sets that flag itself, this only covers the public flag setters.
    /// </summary>
    private void InvalidateLooseChildrenOnFlagChange(EntityUid uid, MetaDataFlags oldFlags, MetaDataFlags newFlags)
    {
        if (((oldFlags ^ newFlags) & MetaDataFlags.InContainer) == 0x0)
            return;

        _transformSystem.InvalidateLooseChildren(Transform(uid).ParentUid);
    }
}
