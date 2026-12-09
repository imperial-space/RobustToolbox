using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Reflection;
using Prometheus;
using Robust.Server.Imperial.GameObjects;
using Robust.Shared.GameObjects;
using Robust.Shared.Input;
using Robust.Shared.Log;
using Robust.Shared.Network.Messages;

#pragma warning disable IDE0130
namespace Robust.Server.GameObjects;

public sealed partial class ServerEntityManager
{
    private static readonly Counter SlowMessageCounter = Metrics.CreateCounter(
        "robust_entity_net_slow_messages_total",
        "Client entity messages whose handlers ran for net.slow_entity_message_ms or longer",
        new CounterConfiguration { LabelNames = new[] {"message"} }
    );

    private static readonly Counter SlowMessageSecondsCounter = Metrics.CreateCounter(
        "robust_entity_net_slow_message_seconds_total",
        "Time the handlers of the messages counted in robust_entity_net_slow_messages_total ran for",
        new CounterConfiguration { LabelNames = new[] {"message"} }
    );

    private ISawmill _slowMessageSawmill = default!;

    private long _slowMessageThreshold;
    private readonly List<(MsgEntity Message, long Elapsed)> _timedMessages = new();

    private void InitializeSlowMessages()
    {
        _slowMessageSawmill = LogManager.GetSawmill("net.ent.slow");
        _configurationManager.OnValueChanged(EntityNetICCvars.SlowMessageMilliseconds, OnSlowMessageMillisecondsChanged, true);
    }

    private void OnSlowMessageMillisecondsChanged(int value)
    {
        _slowMessageThreshold = Math.Max(0, value) * Stopwatch.Frequency / 1000;
    }

    private void DispatchTimedEntityNetworkMessage(MsgEntity message)
    {
        if (_slowMessageThreshold == 0)
        {
            DispatchEntityNetworkMessage(message);
            return;
        }

        var start = Stopwatch.GetTimestamp();
        DispatchEntityNetworkMessage(message);
        var elapsed = Stopwatch.GetTimestamp() - start;

        _timedMessages.Add((message, elapsed));

        if (elapsed >= _slowMessageThreshold)
            ReportSlowMessage(message, elapsed);
    }

    private void FinishTimedEntityNetworkMessages()
    {
        if (_timedMessages.Count == 0)
            return;

        var total = 0L;
        var slowest = _timedMessages[0];
        foreach (var timed in _timedMessages)
        {
            total += timed.Elapsed;

            if (timed.Elapsed > slowest.Elapsed)
                slowest = timed;
        }

        if (total >= _slowMessageThreshold && slowest.Elapsed < _slowMessageThreshold)
            ReportSlowTick(total, slowest);

        _timedMessages.Clear();
    }

    private void ReportSlowMessage(MsgEntity message, long elapsed)
    {
        var label = GetMessageLabel(message);

        SlowMessageCounter.WithLabels(label).Inc();
        SlowMessageSecondsCounter.WithLabels(label).Inc((double)elapsed / Stopwatch.Frequency);

        _slowMessageSawmill.Warning($"Client entity message {DescribeMessage(message)} from {message.MsgChannel.UserName} took {ToMilliseconds(elapsed):F1} ms in tick {_gameTiming.CurTick}");
    }

    private void ReportSlowTick(long total, (MsgEntity Message, long Elapsed) slowest)
    {
        var heaviest = _timedMessages
            .GroupBy(timed => GetMessageLabel(timed.Message))
            .Select(group => (Label: group.Key, Count: group.Count(), Elapsed: group.Sum(timed => timed.Elapsed)))
            .OrderByDescending(group => group.Elapsed)
            .Take(3)
            .Select(group => $"{group.Label} x{group.Count} {ToMilliseconds(group.Elapsed):F1} ms");

        _slowMessageSawmill.Warning($"{_timedMessages.Count} client entity messages took {ToMilliseconds(total):F1} ms together in tick {_gameTiming.CurTick}, most in {string.Join(", ", heaviest)}. "
                                    + $"Slowest: {DescribeMessage(slowest.Message)} from {slowest.Message.MsgChannel.UserName}, {ToMilliseconds(slowest.Elapsed):F1} ms");
    }

    private string GetMessageLabel(MsgEntity message)
    {
        return message.SystemMessage switch
        {
            BoundUIWrapMessage wrap => $"{nameof(BoundUIWrapMessage)}/{wrap.Message.GetType().Name}",
            FullInputCmdMessage input => $"{nameof(FullInputCmdMessage)}/{GetKeyFunctionName(input)}",
            { } other => other.GetType().Name,
            null => message.Type.ToString(),
        };
    }

    private string DescribeMessage(MsgEntity message)
    {
        return message.SystemMessage switch
        {
            BoundUIWrapMessage wrap => $"{GetMessageLabel(message)} ({wrap.UiKey.GetType().Name}.{wrap.UiKey}) on {ToPrettyString(wrap.Entity)}{DescribeEntityMembers(wrap.Message, wrap.Entity)}",
            FullInputCmdMessage input => $"{GetMessageLabel(message)} {input.State} on {ToPrettyString(input.Uid)}",
            { } other => $"{GetMessageLabel(message)}{DescribeEntityMembers(other, NetEntity.Invalid)}",
            null => message.Type.ToString(),
        };
    }

    private string GetKeyFunctionName(FullInputCmdMessage input)
    {
        return _playerManager.KeyMap.TryGetKeyFunction(input.InputFunctionId, out var function) ? function.FunctionName : input.InputFunctionId.ToString();
    }

    private string DescribeEntityMembers(object message, NetEntity described)
    {
        var type = message.GetType();
        var fields = type.GetFields(BindingFlags.Public | BindingFlags.Instance)
            .Where(field => IsEntityType(field.FieldType))
            .Select(field => (field.Name, Value: field.GetValue(message)));
        var properties = type.GetProperties(BindingFlags.Public | BindingFlags.Instance)
            .Where(property => property.CanRead && property.GetIndexParameters().Length == 0 && IsEntityType(property.PropertyType))
            .Select(property => (property.Name, Value: property.GetValue(message)));

        var entities = fields.Concat(properties)
            .Where(member => member.Value is NetEntity entity && entity != NetEntity.Invalid && entity != described)
            .Select(member => $"{member.Name}={ToPrettyString((NetEntity)member.Value!)}")
            .ToList();

        return entities.Count == 0 ? string.Empty : $" ({string.Join(", ", entities)})";
    }

    private bool IsEntityType(Type type)
    {
        return type == typeof(NetEntity) || type == typeof(NetEntity?);
    }

    private double ToMilliseconds(long stopwatchTicks)
    {
        return stopwatchTicks * 1000.0 / Stopwatch.Frequency;
    }
}
