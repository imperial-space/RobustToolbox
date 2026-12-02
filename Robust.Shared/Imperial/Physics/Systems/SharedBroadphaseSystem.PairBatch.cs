using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Numerics;
using Robust.Shared.GameObjects;
using Robust.Shared.Map.Components;
using Robust.Shared.Maths;
using Robust.Shared.Physics.Components;
using Robust.Shared.Physics.Dynamics;

#pragma warning disable IDE0130
namespace Robust.Shared.Physics.Systems;

public abstract partial class SharedBroadphaseSystem
{
    [ThreadStatic]
    private static PairBatchState? _pairBatchState;

    /// <summary>
    /// Looks for new pairs for a run of proxies in the move buffer of <paramref name="job"/>.
    /// Finds exactly what running the job's own per-proxy step for each of them would find.
    /// </summary>
    private void FindPairsBatch(BroadphaseContactJob job, int startIndex, int endIndex)
    {
        var state = _pairBatchState ??= new PairBatchState();
        state.Begin(this, job.Pairs);

        try
        {
            FindPairsBatch(job, state, startIndex, endIndex);
        }
        finally
        {
            state.End();
        }
    }

    /// <summary>
    /// The loop of <see cref="FindPairsBatch(BroadphaseContactJob, int, int)"/>, with the batch state already set up.
    /// </summary>
    private void FindPairsBatch(BroadphaseContactJob job, PairBatchState state, int startIndex, int endIndex)
    {
        for (var i = startIndex; i < endIndex; i++)
        {
            var proxy = job.MoveBuffer[i];
            var xform = proxy.Xform;

            // A proxy without a broadphase or a map is not supposed to be in the buffer.
            // The original step knows what to do with it, so it gets to deal with it.
            if (xform.Broadphase is not { Valid: true } own || xform.MapUid is not { } mapUid || !state.HasBroadphase(own.Uid))
            {
                job.Execute(i);
                continue;
            }

            var worldAABB = state.GetWorldMatrix(own.Uid).TransformBox(proxy.AABB);
            var enlargedAABB = worldAABB.Enlarged(GetBroadphaseExpand(proxy.Body, job.FrameTime));

            state.Proxy = proxy;
            state.OwnBroadphase = own.Uid;
            state.WorldAABB = worldAABB;
            state.EnlargedAABB = enlargedAABB;

            // Every grid near the proxy first, then the map itself, same as MapManager.FindGridsIntersecting
            // with an approximate check and without the map.
            if (state.TryGetGridTree(mapUid, out var gridTree))
            {
                state.GridTree = gridTree.Tree;

                gridTree.Tree.Query(ref state, static (ref PairBatchState batch, DynamicTree.Proxy gridProxy) =>
                {
                    var data = batch.GridTree.GetUserData(gridProxy);
                    var localAABB = batch.GetInverseWorldMatrix(data.Uid).TransformBox(batch.EnlargedAABB);

                    if (!batch.System._map.GetLocalMapChunks(data.Uid, data.Grid, localAABB).MoveNext(out _))
                        return true;

                    batch.System.FindPairsOnBroadphase(batch, data.Uid);
                    return true;
                }, enlargedAABB);
            }

            FindPairsOnBroadphase(state, mapUid);
        }
    }

    /// <summary>
    /// Tests the current proxy of the batch against the physics trees of one broadphase.
    /// </summary>
    private void FindPairsOnBroadphase(PairBatchState state, EntityUid broadphase)
    {
        var proxy = state.Proxy;

        // Broadphase can't intersect with entities on itself so skip.
        if (proxy.Entity == broadphase)
            return;

        // If it's the same broadphase as our body's one then don't need to translate the AABB.
        var aabb = state.OwnBroadphase == broadphase ? proxy.AABB : state.GetInverseWorldMatrix(broadphase).TransformBox(state.WorldAABB);
        var broadphaseComp = state.GetBroadphase(broadphase);
        var queryState = (state.Pairs, _physicsSystem.MoveBuffer, this, _physicsSystem, proxy);

        QueryBroadphase(broadphaseComp.DynamicTree, queryState, aabb);

        if ((proxy.Body.BodyType & BodyType.Static) != 0x0)
            return;

        QueryBroadphase(broadphaseComp.StaticTree, queryState, aabb);
    }

    /// <summary>
    /// What one batch of the pair search has worked out so far. One instance per thread, reset for every batch.
    /// </summary>
    private sealed class PairBatchState
    {
        private const int Slots = 8;

        public SharedBroadphaseSystem System = default!;
        public List<(FixtureProxy, FixtureProxy, PairFlag)> Pairs = default!;

        public FixtureProxy Proxy = default!;
        public EntityUid OwnBroadphase;
        public Box2 WorldAABB;
        public Box2 EnlargedAABB;
        public B2DynamicTree<(EntityUid Uid, FixturesComponent Fixtures, MapGridComponent Grid)> GridTree = default!;

        private readonly EntityUid[] _inverseUids = new EntityUid[Slots];
        private readonly Matrix3x2[] _inverses = new Matrix3x2[Slots];
        private int _inverseCount;

        private readonly EntityUid[] _broadphaseUids = new EntityUid[Slots];
        private readonly BroadphaseComponent?[] _broadphases = new BroadphaseComponent?[Slots];
        private int _broadphaseCount;

        private EntityUid _worldMatrixUid;
        private Matrix3x2 _worldMatrix;

        private EntityUid _gridTreeMap;
        private GridTreeComponent? _gridTree;

        public void Begin(SharedBroadphaseSystem system, List<(FixtureProxy, FixtureProxy, PairFlag)> pairs)
        {
            System = system;
            Pairs = pairs;
            _inverseCount = 0;
            _broadphaseCount = 0;
            _worldMatrixUid = EntityUid.Invalid;
            _gridTreeMap = EntityUid.Invalid;
            _gridTree = null;
        }

        /// <summary>
        /// Drops every reference so that the thread does not keep entities of a finished batch alive.
        /// </summary>
        public void End()
        {
            System = default!;
            Pairs = default!;
            Proxy = default!;
            GridTree = default!;
            _gridTree = null;
            Array.Clear(_broadphases, 0, _broadphaseCount);
            _broadphaseCount = 0;
        }

        public Matrix3x2 GetWorldMatrix(EntityUid uid)
        {
            if (_worldMatrixUid == uid)
                return _worldMatrix;

            _worldMatrix = System._transform.GetWorldMatrix(uid);
            _worldMatrixUid = uid;
            return _worldMatrix;
        }

        public Matrix3x2 GetInverseWorldMatrix(EntityUid uid)
        {
            for (var i = 0; i < _inverseCount; i++)
            {
                if (_inverseUids[i] == uid)
                    return _inverses[i];
            }

            var matrix = System._transform.GetInvWorldMatrix(uid);

            if (_inverseCount < Slots)
            {
                _inverseUids[_inverseCount] = uid;
                _inverses[_inverseCount] = matrix;
                _inverseCount++;
            }

            return matrix;
        }

        public bool HasBroadphase(EntityUid uid)
        {
            for (var i = 0; i < _broadphaseCount; i++)
            {
                if (_broadphaseUids[i] == uid)
                    return true;
            }

            if (!System._broadphaseQuery.TryGetComponent(uid, out var broadphase))
                return false;

            Remember(uid, broadphase);
            return true;
        }

        public BroadphaseComponent GetBroadphase(EntityUid uid)
        {
            for (var i = 0; i < _broadphaseCount; i++)
            {
                if (_broadphaseUids[i] == uid)
                    return _broadphases[i]!;
            }

            var broadphase = System._broadphaseQuery.GetComponent(uid);
            Remember(uid, broadphase);
            return broadphase;
        }

        public bool TryGetGridTree(EntityUid map, [NotNullWhen(true)] out GridTreeComponent? gridTree)
        {
            if (_gridTreeMap != map)
            {
                _gridTreeMap = map;
                System.TryComp(map, out _gridTree);
            }

            gridTree = _gridTree;
            return gridTree != null;
        }

        private void Remember(EntityUid uid, BroadphaseComponent broadphase)
        {
            if (_broadphaseCount >= Slots)
                return;

            _broadphaseUids[_broadphaseCount] = uid;
            _broadphases[_broadphaseCount] = broadphase;
            _broadphaseCount++;
        }
    }
}
