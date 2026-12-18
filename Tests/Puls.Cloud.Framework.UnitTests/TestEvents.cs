using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using MediatR;
using Puls.Cloud.Framework.Domain;

namespace Puls.Cloud.Framework.UnitTests;

public class HandledEvent : IDomainEvent
{
    public DateTime OccurredOn { get; set; } = DateTime.UtcNow;
    public string AggregateId { get; set; } = "aggregate-1";
    public string Payload { get; set; }
}

public class UnhandledEvent : IDomainEvent
{
    public DateTime OccurredOn { get; set; } = DateTime.UtcNow;
    public string AggregateId { get; set; } = "aggregate-1";
}

/// <summary>Records what it handled; fails while <see cref="FailuresLeft"/> is above zero.</summary>
public class RecordingHandler : INotificationHandler<HandledEvent>
{
    public List<string> Handled { get; } = new();
    public int FailuresLeft { get; set; }

    public Task Handle(HandledEvent notification, CancellationToken cancellationToken)
    {
        Handled.Add(notification.Payload);
        if (FailuresLeft > 0)
        {
            FailuresLeft--;
            throw new InvalidOperationException("handler failed");
        }

        return Task.CompletedTask;
    }
}

public class GenericHandler<T> : INotificationHandler<T> where T : INotification
{
    public Task Handle(T notification, CancellationToken cancellationToken) => Task.CompletedTask;
}
