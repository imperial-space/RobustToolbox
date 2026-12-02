using System.Collections.Generic;
using Microsoft.Extensions.ObjectPool;
using Robust.Shared.Physics.Dynamics.Joints;
using Robust.Shared.Utility;

#pragma warning disable IDE0130
namespace Robust.Shared.Physics.Systems;

public abstract partial class SharedPhysicsSystem
{
    /// <summary>
    /// Pool for the per-island lists of joints that broke during a solve.
    /// Almost every list stays empty, so allocating a new one for every island on every substep was pure garbage.
    /// </summary>
    private readonly ObjectPool<List<(Joint Joint, float Error)>> _islandBrokenJointPool =
        new DefaultObjectPool<List<(Joint Joint, float Error)>>(new ListPolicy<(Joint Joint, float Error)>(), MaxIslands);
}
