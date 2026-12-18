# PULS Framework Version 10.0.4 Release Notes

## Summary

Outbox throughput. Only **PulsCloud.Cloud.Framework** changes; the other packages stay at 10.0.3.

A bulk import in one service left 19,000+ messages in `{service}-outboxmessages`, processed at about 10 per
minute. The outbox queue has one session per aggregate, and the session processor set no `SessionIdleTimeout`, so
after each aggregate's 1–3 messages every session slot waited the client's `TryTimeout` (60 s) before it took the next
session: 10 slots × 1 session per minute ≈ 600 aggregates per hour.

## Changes

### Session queues are configurable, with a 1 s idle timeout
`OutboxMessageBackgroundService` and `InternalCommandMessageBackgroundService` read their settings from the optional
configuration sections `Outbox` and `InternalCommands` (`OutboxProcessingOptions`, `InternalCommandProcessingOptions`).

| Setting | Outbox default | InternalCommands default |
|---|---|---|
| `MaxConcurrentSessions` | 32 (was 10) | 10 (unchanged) |
| `MaxConcurrentCallsPerSession` | 1 (was 5) | 5 (unchanged) |
| `SessionIdleTimeout` | 00:00:01 (was 60 s) | 00:00:01 (was 60 s) |
| `PrefetchCount` | 0 (was 50) | 50 (unchanged) |
| `MaxAutoLockRenewalDuration` | 00:10:00 (unchanged) | 00:05:00 (unchanged) |
| `MaxDeliveryAttempts` | 5 | 5 (not used yet) |
| `RetryDelay` / `MaxRetryDelay` | 00:00:02 / 00:00:30 | (not used yet) |
| `SkipEventsWithoutHandlers` | true | – |

One call per outbox session keeps the events of one aggregate in order; throughput comes from the number of sessions.

```json
"Outbox": { "MaxConcurrentSessions": 64 }
```

### Outbox handlers are awaited and retried
`OutboxMessageProcessor` used to start the handlers in a fire-and-forget `Task.Run` and the queue message was completed
at once: nothing limited how many handlers ran, a failure was never retried, and a restart lost work in flight.

Now the handlers are awaited.
- **Success:** the outbox document is deleted and the queue message completed.
- **Failure:** the error is written to the document's `Error` and the message is abandoned after
  `RetryDelay × delivery count`, so Service Bus delivers it again.
- **Last attempt (`MaxDeliveryAttempts`):** the message is dead-lettered with reason `ProcessingFailed`.

A failed outbox document no longer gets `ProcessedDate`, so a dead-lettered message can be resubmitted.

### No outbox message for events without a handler
`DirectUnitOfWork` stores no outbox document or queue message for a domain event that no `INotificationHandler<T>`
would receive. Publishing it did nothing, so it only cost a Cosmos write, a queue message and a session. The check asks
the container for `INotificationHandler<T>` closed over the event type, as `IMediator.Publish` does, so open generic
handlers count, and on any doubt the event is stored. Set `Outbox:SkipEventsWithoutHandlers` to `false` to store every
event as before.

## Behaviour changes for consumers

- **Notification handlers can run more than once.** MediatR runs an event's handlers one after another and stops at the
  first exception; on retry the handlers before it run again. Handlers that publish integration events or schedule
  mails or other commands can then do so twice (before 10.0.4 the handlers after the failing one were lost instead).
  Handlers must be idempotent.
- **Handler failures are visible:** failed messages are retried and then dead-lettered instead of being completed.
  Watch the outbox dead-letter queue.
- **More handlers run at the same time** than before: 32 sessions per instance, and the queue drains much faster.
  Watch Cosmos 429s after upgrading, and lower `Outbox:MaxConcurrentSessions` if needed.
- Services that worked around the idle timeout by lowering `ServiceBusRetryOptions.TryTimeout` can remove that.

## Tests
New project `Tests/Puls.Cloud.Framework.UnitTests` covers the options, settlement (complete / abandon / dead-letter),
the outbox processor (awaited handler, retry after failure, error recording) and skipping events without a handler.
