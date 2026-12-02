using System;
using System.Collections.Generic;
using System.Numerics;
using Robust.Shared.GameObjects;
using Robust.Shared.Imperial.Physics;
using Robust.Shared.Physics.Components;
using Robust.Shared.Physics.Dynamics;
using Robust.Shared.Physics.Dynamics.Contacts;

#pragma warning disable IDE0130
namespace Robust.Shared.Physics.Systems;

public abstract partial class SharedPhysicsSystem
{
    /// <summary>
    /// Amount of solver steps between two checks of the held bodies, set by <see cref="PhysicsICCvars.HeldBodySweepInterval"/>.
    /// </summary>
    private int _heldBodySweepInterval = 64;

    /// <summary>
    /// Awake bodies of paused entities. They are not in <see cref="AwakeBodies"/> while they are here.
    /// </summary>
    private readonly HashSet<Entity<PhysicsComponent, TransformComponent>> _heldBodies = new();

    private readonly List<Entity<PhysicsComponent, TransformComponent>> _heldBodyBuffer = new();

    /// <summary>
    /// Paused bodies the island build that is running has refused to start an island from and could hold.
    /// </summary>
    private readonly List<Entity<PhysicsComponent, TransformComponent>> _pausedSeeds = new();

    private int _heldBodySweepCountdown = 64;

    /// <summary>
    /// Whether awake bodies of paused entities get held, set by <see cref="PhysicsICCvars.HoldPausedBodies"/> on the server.
    /// </summary>
    private bool _holdPausedBodies;

    private void InitializePausedBodies()
    {
        // The setting only exists on the server. The client never holds bodies.
        if (!_cfg.IsCVarRegistered(PhysicsICCvars.HoldPausedBodies.Name))
            return;

        Subs.CVar(_cfg, PhysicsICCvars.HoldPausedBodies, OnHoldPausedBodiesChanged, true);
        Subs.CVar(_cfg, PhysicsICCvars.HeldBodySweepInterval, OnHeldBodySweepIntervalChanged, true);
    }

    private void OnHoldPausedBodiesChanged(bool value)
    {
        _holdPausedBodies = value;

        if (!value)
            ReleaseAllHeldBodies();
    }

    private void OnHeldBodySweepIntervalChanged(int value)
    {
        _heldBodySweepInterval = Math.Max(1, value);
        _heldBodySweepCountdown = Math.Min(_heldBodySweepCountdown, _heldBodySweepInterval);
    }

    /// <summary>
    /// Remembers a paused body the island build did not start an island from, if it could be held.
    /// <see cref="HoldPausedSeeds"/> decides what happens to it once the build knows whether an island has reached it.
    /// </summary>
    private void AddPausedSeed(Entity<PhysicsComponent, TransformComponent> ent)
    {
        if (!_holdPausedBodies)
            return;

        if (!IsHoldableBody(ent))
            return;

        _pausedSeeds.Add(ent);
    }

    /// <summary>
    /// Holds every paused body of the island build that no island has reached.
    /// </summary>
    private void HoldPausedSeeds()
    {
        foreach (var ent in _pausedSeeds)
        {
            // Still set for every body that is part of an island of this build, it only gets reset after the solve.
            // Such a body is simulated this step, so it has to stay with the awake bodies.
            if (ent.Comp1.Island)
                continue;

            HoldPausedBody(ent);
        }

        _pausedSeeds.Clear();
    }

    /// <summary>
    /// Whether nothing but the solver would look at this body while it is in <see cref="AwakeBodies"/>.
    /// </summary>
    private bool IsHoldableBody(Entity<PhysicsComponent, TransformComponent> ent)
    {
        var body = ent.Comp1;

        // Content controllers walk AwakeBodies and act on bodies that move.
        if (body.LinearVelocity != Vector2.Zero || body.AngularVelocity != 0f)
            return false;

        // Grids are not in a broadphase (their TransformComponent.Broadphase stays null) and have no proxies,
        // so HandleMovedBody would never see them move.
        if (ent.Comp2.Broadphase is not { } broadphase)
            return false;

        var node = body.Contacts.First;

        while (node != null)
        {
            var contact = node.Value;
            node = node.Next;

            // A grid that moves changes a contact with a body on another broadphase without moving any proxy.
            if (contact.XformA?.Broadphase?.Uid != broadphase.Uid || contact.XformB?.Broadphase?.Uid != broadphase.Uid)
                return false;
        }

        return true;
    }

    /// <summary>
    /// Moves an awake body of a paused entity out of <see cref="AwakeBodies"/>.
    /// </summary>
    private void HoldPausedBody(Entity<PhysicsComponent, TransformComponent> ent)
    {
        if (!AwakeBodies.Remove(ent))
            return;

        var body = ent.Comp1;

        _heldBodies.Add(ent);
        body.HeldByPause = true;

        // A body woken during or after this substep's contact update can carry contacts that went stale while it
        // slept. In AwakeBodies the next update would have looked at them, so it still does.
        QueueContactScan(body);

        // Forces only get cleared for bodies in AwakeBodies, and that happens at the end of the step that is
        // running. The body is not simulated in this step, so clearing them here gives the same result.
        if (!_autoClearForces)
            return;

        if (body.Force != Vector2.Zero)
        {
            body.Force = Vector2.Zero;
            DirtyField(ent.Owner, body, nameof(PhysicsComponent.Force));
        }

        if (body.Torque != 0f)
        {
            body.Torque = 0f;
            DirtyField(ent.Owner, body, nameof(PhysicsComponent.Torque));
        }
    }

    /// <summary>
    /// Puts a held body back into <see cref="AwakeBodies"/>.
    /// </summary>
    private void ReleaseHeldBody(Entity<PhysicsComponent, TransformComponent> ent)
    {
        var body = ent.Comp1;

        body.HeldByPause = false;

        if (!_heldBodies.Remove(ent))
            return;

        if (!body.Awake)
            return;

        AwakeBodies.Add(ent);
        ScanJoinedBodyContacts(body);
    }

    /// <summary>
    /// Puts the body of an entity back into <see cref="AwakeBodies"/> if it is held.
    /// Called when the pause of the entity ends.
    /// </summary>
    internal void ReleasePausedBody(EntityUid uid)
    {
        if (_heldBodies.Count == 0)
            return;

        if (!PhysicsQuery.TryGetComponent(uid, out var body))
            return;

        ReleasePausedBody(uid, body);
    }

    /// <summary>
    /// Puts the body back into <see cref="AwakeBodies"/> if it is held.
    /// Called when the pause of the entity ends, when something wakes a body that is already awake and when it gets a velocity.
    /// </summary>
    private void ReleasePausedBody(EntityUid uid, PhysicsComponent body)
    {
        if (!body.HeldByPause)
            return;

        if (!XformQuery.TryGetComponent(uid, out var xform))
            return;

        ReleaseHeldBody(new Entity<PhysicsComponent, TransformComponent>(uid, body, xform));
    }

    /// <summary>
    /// Puts the bodies of a contact that has just been created back into <see cref="AwakeBodies"/> if they are held,
    /// so that the next island build decides again whether they can be held with that contact.
    /// </summary>
    private void ReleaseHeldContactBodies(Contact contact)
    {
        if (_heldBodies.Count == 0)
            return;

        if (contact.BodyA is { HeldByPause: true } bodyA && contact.XformA != null)
            ReleaseHeldBody(new Entity<PhysicsComponent, TransformComponent>(contact.EntityA, bodyA, contact.XformA));

        if (contact.BodyB is { HeldByPause: true } bodyB && contact.XformB != null)
            ReleaseHeldBody(new Entity<PhysicsComponent, TransformComponent>(contact.EntityB, bodyB, contact.XformB));
    }

    /// <summary>
    /// Keeps the contact update right about a body whose fixture proxy has moved while paused bodies are held.
    /// A held body that moves goes back into <see cref="AwakeBodies"/>, where its contacts get gathered. The
    /// contacts of a sleeping body that moves get queued, because a held body on the other side would not
    /// bring them into the update, and a held body on the other side of a contact that now crosses into
    /// another broadphase goes back as well, as it could not be held with that contact.
    /// </summary>
    internal void HandleMovedBody(FixtureProxy proxy)
    {
        if (_heldBodies.Count == 0)
            return;

        var body = proxy.Body;

        if (body.HeldByPause)
        {
            ReleaseHeldBody(new Entity<PhysicsComponent, TransformComponent>(proxy.Entity, body, proxy.Xform));
            return;
        }

        // In AwakeBodies, so its contacts get gathered anyway.
        if (body.Awake)
            return;

        if (ReferenceEquals(body, _lastMovedBody))
            return;

        _lastMovedBody = body;

        var node = body.Contacts.First;

        while (node != null)
        {
            var contact = node.Value;
            node = node.Next;

            QueueContactScan(contact);

            if (contact.XformA?.Broadphase?.Uid != contact.XformB?.Broadphase?.Uid)
                ReleaseHeldContactBodies(contact);
        }
    }

    /// <summary>
    /// Puts every held body back into <see cref="AwakeBodies"/>.
    /// </summary>
    private void ReleaseAllHeldBodies()
    {
        _heldBodyBuffer.AddRange(_heldBodies);

        foreach (var ent in _heldBodyBuffer)
        {
            ReleaseHeldBody(ent);
        }

        _heldBodyBuffer.Clear();
    }

    /// <summary>
    /// Releases held bodies that should not be held any more. Everything else that ends a hold is handled when it
    /// happens, so this only catches a state that was changed some other way, such as IgnorePaused being set.
    /// </summary>
    private void SweepHeldBodies()
    {
        if (--_heldBodySweepCountdown > 0)
            return;

        _heldBodySweepCountdown = _heldBodySweepInterval;

        if (_heldBodies.Count == 0)
            return;

        foreach (var ent in _heldBodies)
        {
            if (!IsStillHoldable(ent))
                _heldBodyBuffer.Add(ent);
        }

        foreach (var ent in _heldBodyBuffer)
        {
            ReleaseHeldBody(ent);
        }

        _heldBodyBuffer.Clear();
    }

    /// <summary>
    /// Whether a held body is still awake, paused in a way it does not ignore, and still one <see cref="IsHoldableBody"/> accepts.
    /// </summary>
    private bool IsStillHoldable(Entity<PhysicsComponent, TransformComponent> ent)
    {
        var body = ent.Comp1;

        if (!body.Awake)
            return false;

        if (body.IgnorePaused)
            return false;

        if (!IsHoldableBody(ent))
            return false;

        return EntityManager.MetaQuery.TryGetComponent(ent.Owner, out var metadata) && metadata.EntityPaused;
    }
}
