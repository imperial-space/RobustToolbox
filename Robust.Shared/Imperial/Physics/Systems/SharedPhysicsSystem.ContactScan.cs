using System;
using System.Buffers;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using Robust.Shared.GameObjects;
using Robust.Shared.Imperial.Physics;
using Robust.Shared.Imperial.Physics.Types;
using Robust.Shared.Physics.Components;
using Robust.Shared.Physics.Dynamics.Contacts;

#pragma warning disable IDE0130
namespace Robust.Shared.Physics.Systems;

public abstract partial class SharedPhysicsSystem
{
    /// <summary>
    /// Amount of contact updates between two that walk every contact, set by <see cref="PhysicsICCvars.FullContactScanInterval"/>.
    /// </summary>
    private int _fullContactScanInterval = 64;

    private int _fullContactScanCountdown;

    /// <summary>
    /// Contacts the next update has to look at even if neither of their bodies is in <see cref="AwakeBodies"/>.
    /// </summary>
    private readonly List<Contact> _queuedContacts = new();

    /// <summary>
    /// Amount of entries at the start of <see cref="_queuedContacts"/> that the running update has taken.
    /// They only leave the queue once that update has got through all of its contacts.
    /// </summary>
    private int _queuedContactsTaken;

    /// <summary>
    /// Identifies the current contact update. A contact carrying this value has already been gathered.
    /// </summary>
    private long _contactScanStamp;

    /// <summary>
    /// Last value handed out as <see cref="Contact.Sequence"/>.
    /// </summary>
    private long _contactSequence;

    /// <summary>
    /// The body <see cref="HandleMovedBody"/> has queued last, the fixtures of a body tend to follow each other.
    /// </summary>
    private PhysicsComponent? _lastMovedBody;

    /// <summary>
    /// Buffer of the contact update that is running, null outside of one.
    /// </summary>
    private Contact[]? _scanBuffer;

    /// <summary>
    /// Amount of contacts in <see cref="_scanBuffer"/>. Grows when the update reaches more contacts while it runs.
    /// </summary>
    private int _scanCount;

    /// <summary>
    /// Index in <see cref="_scanBuffer"/> of the next contact the running update takes.
    /// </summary>
    private int _scanPosition;

    /// <summary>
    /// <see cref="Contact.Sequence"/> of the contact the running update has taken last.
    /// </summary>
    private long _scanSequence;

    private void InitializeContactScan()
    {
        Subs.CVar(_cfg, PhysicsICCvars.FullContactScanInterval, OnFullContactScanIntervalChanged, true);
    }

    private void OnFullContactScanIntervalChanged(int value)
    {
        _fullContactScanInterval = Math.Max(1, value);
        _fullContactScanCountdown = Math.Min(_fullContactScanCountdown, _fullContactScanInterval);
    }

    /// <summary>
    /// Hands out the next <see cref="Contact.Sequence"/> for a contact that has just been created.
    /// </summary>
    private long NextContactSequence()
    {
        return ++_contactSequence;
    }

    /// <summary>
    /// Makes the contact update look at this contact even if neither of its bodies is in <see cref="AwakeBodies"/>:
    /// the running update if it has not got past the contact yet, the next one otherwise.
    /// </summary>
    internal void QueueContactScan(Contact contact)
    {
        _queuedContacts.Add(contact);
        InsertIntoRunningScan(contact);
    }

    /// <summary>
    /// Makes the contact update look at every contact of this body even if none of the bodies involved is in <see cref="AwakeBodies"/>.
    /// </summary>
    internal void QueueContactScan(PhysicsComponent body)
    {
        var node = body.Contacts.First;

        while (node != null)
        {
            QueueContactScan(node.Value);
            node = node.Next;
        }
    }

    /// <summary>
    /// Fills <paramref name="contacts"/> with the contacts this update has to look at, each of them once and in the
    /// order of the list of all contacts. The update takes them with <see cref="TryTakeScanContact"/>, then calls
    /// <see cref="FinishContactScan"/>.
    /// </summary>
    /// <param name="contacts">Buffer with room for every contact that exists.</param>
    private void BeginContactScan(Contact[] contacts)
    {
        var stamp = ++_contactScanStamp;
        var count = 0;

        _scanBuffer = contacts;
        _scanPosition = 0;
        _scanSequence = 0;
        _lastMovedBody = null;
        _queuedContactsTaken = _queuedContacts.Count;

        // A queue longer than the buffer holds repeats or contacts destroyed since they were queued,
        // and walking every contact is cheaper than sorting them.
        if (--_fullContactScanCountdown <= 0 || _queuedContactsTaken > contacts.Length)
        {
            _fullContactScanCountdown = _fullContactScanInterval;

            var mapNode = _activeContacts.First;

            while (mapNode != null && count < contacts.Length)
            {
                var contact = mapNode.Value;
                mapNode = mapNode.Next;

                contact.ScanStamp = stamp;
                contacts[count++] = contact;
            }

            _scanCount = count;
            return;
        }

        foreach (var ent in AwakeBodies)
        {
            var node = ent.Comp1.Contacts.First;

            while (node != null && count < contacts.Length)
            {
                var contact = node.Value;
                node = node.Next;

                // Both of its bodies are in AwakeBodies and the other one came first.
                if (contact.ScanStamp == stamp)
                    continue;

                contact.ScanStamp = stamp;
                contacts[count++] = contact;
            }
        }

        for (var i = 0; i < _queuedContactsTaken && count < contacts.Length; i++)
        {
            var contact = _queuedContacts[i];

            // Destroyed after it was queued.
            if ((contact.Flags & ContactFlags.Deleted) != 0x0)
                continue;

            if (contact.ScanStamp == stamp)
                continue;

            contact.ScanStamp = stamp;
            contacts[count++] = contact;
        }

        SortContactsBySequence(contacts, count);
        _scanCount = count;
    }

    /// <summary>
    /// Takes the next contact of the running update.
    /// </summary>
    private bool TryTakeScanContact([NotNullWhen(true)] out Contact? contact)
    {
        if (_scanBuffer == null || _scanPosition >= _scanCount)
        {
            contact = null;
            return false;
        }

        contact = _scanBuffer[_scanPosition++];
        _scanSequence = contact.Sequence;
        return true;
    }

    /// <summary>
    /// Adds the contacts of a body that has just joined <see cref="AwakeBodies"/> to the running update, if one is running.
    /// </summary>
    private void ScanJoinedBodyContacts(PhysicsComponent body)
    {
        if (_scanBuffer == null)
            return;

        var node = body.Contacts.First;

        while (node != null)
        {
            InsertIntoRunningScan(node.Value);
            node = node.Next;
        }
    }

    /// <summary>
    /// Adds a contact to the running update at the position the walk over all contacts would have reached it,
    /// unless the update has already taken it or got past it.
    /// </summary>
    private void InsertIntoRunningScan(Contact contact)
    {
        if (_scanBuffer == null)
            return;

        if (contact.ScanStamp == _contactScanStamp)
            return;

        // The walk had already passed it, so the next update deals with it.
        if (contact.Sequence < _scanSequence)
            return;

        // The body can get woken while one of its contacts is being destroyed.
        if ((contact.Flags & (ContactFlags.Deleting | ContactFlags.Deleted)) != 0x0)
            return;

        if (_scanCount >= _scanBuffer.Length)
            return;

        contact.ScanStamp = _contactScanStamp;

        // Only the part the update has not taken yet is moved, so the contacts it writes back stay where they are.
        var index = _scanCount++;

        while (index > _scanPosition && _scanBuffer[index - 1].Sequence > contact.Sequence)
        {
            _scanBuffer[index] = _scanBuffer[index - 1];
            index--;
        }

        _scanBuffer[index] = contact;
    }

    /// <summary>
    /// Ends the contact update that is running and drops the queued contacts it has taken.
    /// Contacts queued while it ran stay for the next one.
    /// </summary>
    private void FinishContactScan()
    {
        CountWork(PhysicsWorkKind.ScannedContacts, _scanCount);

        _scanBuffer = null;
        _scanCount = 0;
        _scanPosition = 0;
        _scanSequence = 0;
        _queuedContacts.RemoveRange(0, _queuedContactsTaken);
        _queuedContactsTaken = 0;
    }

    /// <summary>
    /// Puts the first <paramref name="count"/> contacts into the order they were created in.
    /// </summary>
    private void SortContactsBySequence(Contact[] contacts, int count)
    {
        if (count < 2)
            return;

        var keys = ArrayPool<long>.Shared.Rent(count);

        for (var i = 0; i < count; i++)
        {
            keys[i] = contacts[i].Sequence;
        }

        Array.Sort(keys, contacts, 0, count);
        ArrayPool<long>.Shared.Return(keys);
    }
}
