using System.Collections.Generic;
using System.Diagnostics;
using Robust.Shared.Utility;

#pragma warning disable IDE0130
namespace Robust.Shared.GameObjects;

public sealed partial class EntityLookupSystem
{
    /*
     * When an entity moves, its children that are not inside a container move in the lookup trees with it.
     * Finding them used to mean a MetaData lookup for every child on every move, and a mob has dozens of
     * children that are all contained: organs, clothing, held items, actions. That made the search the single
     * most expensive part of moving a mob.
     *
     * The result of the search is now kept on the parent's transform. The transform and container systems
     * drop it whenever a child is added or removed or changes its container state, so a move normally costs
     * nothing here and only the first move after such a change searches again.
     */

    private static readonly List<EntityUid> NoLooseChildren = new(0);

    /// <summary>
    /// Returns the children of an entity that are not inside a container. The list must not be modified.
    /// </summary>
    private List<EntityUid> GetLooseChildren(EntityUid uid, TransformComponent xform)
    {
        if (xform.LooseChildrenCached)
        {
            AssertLooseChildren(uid, xform);
            return xform.LooseChildren ?? NoLooseChildren;
        }

        var loose = xform.LooseChildren;
        loose?.Clear();

        foreach (var child in xform._children)
        {
            if ((_metaQuery.GetComponent(child).Flags & MetaDataFlags.InContainer) != 0x0)
                continue;

            loose ??= new List<EntityUid>(1);
            loose.Add(child);
        }

        xform.LooseChildren = loose;
        xform.LooseChildrenCached = true;
        return loose ?? NoLooseChildren;
    }

    /// <summary>
    /// Checks that the kept list of loose children is what a fresh search would find.
    /// </summary>
    [Conditional("DEBUG")]
    private void AssertLooseChildren(EntityUid uid, TransformComponent xform)
    {
        var loose = xform.LooseChildren ?? NoLooseChildren;
        var expected = 0;

        foreach (var child in xform._children)
        {
            if ((_metaQuery.GetComponent(child).Flags & MetaDataFlags.InContainer) != 0x0)
                continue;

            expected++;
            DebugTools.Assert(loose.Contains(child), $"Loose child {ToPrettyString(child)} of {ToPrettyString(uid)} is missing from the kept list.");
        }

        DebugTools.AssertEqual(loose.Count, expected, $"Kept list of loose children of {ToPrettyString(uid)} is stale.");
    }
}
