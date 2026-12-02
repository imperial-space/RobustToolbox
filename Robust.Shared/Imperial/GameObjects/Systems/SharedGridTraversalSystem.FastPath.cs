using System.Numerics;
using Robust.Shared.Map.Components;
using Robust.Shared.Maths;
using Robust.Shared.Physics;

#pragma warning disable IDE0130
namespace Robust.Shared.GameObjects;

public sealed partial class SharedGridTraversalSystem
{
    private EntityQuery<MapGridComponent> _gridQuery;
    private EntityQuery<GridTreeComponent> _gridTreeQuery;

    private void InitializeFastPath()
    {
        _gridQuery = GetEntityQuery<MapGridComponent>();
        _gridTreeQuery = GetEntityQuery<GridTreeComponent>();
    }

    /// <summary>
    /// Whether the general grid search is certain to find the grid the entity is already parented to.
    /// </summary>
    /// <param name="xform">Transform of the entity that moved.</param>
    /// <param name="map">Map the entity is on.</param>
    /// <param name="mapPos">Position of the entity on that map.</param>
    private bool IsStillOnOwnGrid(TransformComponent xform, EntityUid map, Vector2 mapPos)
    {
        if (xform.GridUid is not { } gridUid)
            return false;

        if (xform.ParentUid != gridUid)
            return false;

        // A map that is itself a grid is what the search falls back to, so it is left to the search.
        if (gridUid == map)
            return false;

        if (!_gridQuery.TryGetComponent(gridUid, out var grid))
            return false;

        if (!_gridTreeQuery.TryGetComponent(map, out var gridTree))
            return false;

        var localPos = Vector2.Transform(mapPos, _transform.GetInvWorldMatrix(gridUid));

        if (!grid.Chunks.TryGetValue(SharedMapSystem.GetChunkIndices(localPos, grid.ChunkSize), out var chunk))
            return false;

        if (chunk.GetTile(SharedMapSystem.GetChunkRelative(localPos, grid.ChunkSize)).IsEmpty)
            return false;

        // The same box the search uses. If it touches any other grid, that grid could be found first.
        var range = new Vector2(0.2f, 0.2f);
        var aabb = new Box2(mapPos - range, mapPos + range);
        var state = (Tree: gridTree.Tree, Grid: gridUid, Own: false, Other: false);

        gridTree.Tree.Query(
            ref state,
            static (ref (B2DynamicTree<(EntityUid Uid, FixturesComponent Fixtures, MapGridComponent Grid)> Tree, EntityUid Grid, bool Own, bool Other) tuple, DynamicTree.Proxy proxy) =>
            {
                if (tuple.Tree.GetUserData(proxy).Uid == tuple.Grid)
                {
                    tuple.Own = true;
                    return true;
                }

                tuple.Other = true;
                return false;
            },
            aabb
        );

        return state.Own && !state.Other;
    }
}
