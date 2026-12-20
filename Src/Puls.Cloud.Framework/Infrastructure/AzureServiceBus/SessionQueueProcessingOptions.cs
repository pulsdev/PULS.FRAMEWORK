using System;
using Azure.Messaging.ServiceBus;

namespace Puls.Cloud.Framework.Infrastructure.AzureServiceBus;

/// <summary>
/// How a session queue (outbox or internal commands) is read. Bound from the configuration section
/// <see cref="OutboxProcessingOptions.SectionName"/> or <see cref="InternalCommandProcessingOptions.SectionName"/>;
/// every value is optional.
/// </summary>
public abstract class SessionQueueProcessingOptions
{
    /// <summary>Sessions read at the same time by one service instance.</summary>
    public int MaxConcurrentSessions { get; set; } = 32;

    /// <summary>Messages of one session handled at the same time.</summary>
    public int MaxConcurrentCallsPerSession { get; set; } = 1;

    /// <summary>
    /// How long a session slot waits for another message of its session before it takes the next session.
    /// Without it the SDK waits the client's TryTimeout (60 s by default), which with many small sessions, such as
    /// one per aggregate, leaves almost every slot idle.
    /// </summary>
    public TimeSpan SessionIdleTimeout { get; set; } = TimeSpan.FromSeconds(1);

    /// <summary>Messages fetched ahead per session. 0 avoids holding locks on messages of many small sessions.</summary>
    public int PrefetchCount { get; set; }

    public TimeSpan MaxAutoLockRenewalDuration { get; set; } = TimeSpan.FromMinutes(5);

    /// <summary>
    /// Deliveries of one message before it is dead-lettered. Earlier failures abandon the message so Service Bus
    /// delivers it again. Keep it below the queue's own MaxDeliveryCount (10 by default).
    /// </summary>
    public int MaxDeliveryAttempts { get; set; } = 5;

    /// <summary>
    /// Wait before a failed message is abandoned, multiplied by its delivery count (2 s, 4 s, 6 s, ...). An abandoned
    /// session message comes back at once, so without it every retry would hit the same transient fault (for example
    /// a Cosmos 429) within milliseconds. Capped at <see cref="MaxRetryDelay"/>.
    /// </summary>
    public TimeSpan RetryDelay { get; set; } = TimeSpan.FromSeconds(2);

    public TimeSpan MaxRetryDelay { get; set; } = TimeSpan.FromSeconds(30);

    public ServiceBusSessionProcessorOptions ToProcessorOptions() => new()
    {
        AutoCompleteMessages = false,
        ReceiveMode = ServiceBusReceiveMode.PeekLock,
        MaxConcurrentSessions = Math.Max(1, MaxConcurrentSessions),
        MaxConcurrentCallsPerSession = Math.Max(1, MaxConcurrentCallsPerSession),
        SessionIdleTimeout = SessionIdleTimeout > TimeSpan.Zero ? SessionIdleTimeout : null,
        PrefetchCount = Math.Max(0, PrefetchCount),
        MaxAutoLockRenewalDuration = MaxAutoLockRenewalDuration,
    };

    /// <summary>True when a failed message should be dead-lettered rather than abandoned for another delivery.</summary>
    public bool IsLastAttempt(int deliveryCount) => deliveryCount >= Math.Max(1, MaxDeliveryAttempts);

    /// <summary>How long to wait before abandoning a message that failed on its <paramref name="deliveryCount"/>th delivery.</summary>
    public TimeSpan GetRetryDelay(int deliveryCount)
    {
        if (RetryDelay <= TimeSpan.Zero)
        {
            return TimeSpan.Zero;
        }

        var delay = TimeSpan.FromTicks(RetryDelay.Ticks * Math.Max(1, deliveryCount));
        return delay < MaxRetryDelay ? delay : MaxRetryDelay;
    }
}

/// <summary>Outbox queue (domain event notifications). Configuration section "Outbox".</summary>
public sealed class OutboxProcessingOptions : SessionQueueProcessingOptions
{
    public const string SectionName = "Outbox";

    public OutboxProcessingOptions()
    {
        // As before; handlers are awaited inside the message lock now.
        MaxAutoLockRenewalDuration = TimeSpan.FromMinutes(10);
    }

    /// <summary>
    /// Store no outbox message for a domain event that has no notification handler. Publishing it later would do
    /// nothing, so it only costs a Cosmos write, a queue message and a session.
    /// </summary>
    public bool SkipEventsWithoutHandlers { get; set; } = true;
}

/// <summary>
/// Internal command queue. Configuration section "InternalCommands". Its sessions are per command type, so several
/// calls per session and prefetching stay on by default, as before.
/// </summary>
public sealed class InternalCommandProcessingOptions : SessionQueueProcessingOptions
{
    public const string SectionName = "InternalCommands";

    public InternalCommandProcessingOptions()
    {
        MaxConcurrentSessions = 10;
        MaxConcurrentCallsPerSession = 5;
        PrefetchCount = 50;
    }
}
