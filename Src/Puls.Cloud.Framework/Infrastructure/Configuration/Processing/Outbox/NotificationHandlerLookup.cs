using System;
using System.Collections.Concurrent;
using MediatR;
using Microsoft.Extensions.DependencyInjection;

namespace Puls.Cloud.Framework.Infrastructure.Configuration.Processing.Outbox;

/// <summary>
/// Tells whether publishing a notification of a given type would reach any <see cref="INotificationHandler{TNotification}"/>.
/// It asks the container for <c>INotificationHandler&lt;T&gt;</c> closed over the runtime type, which is what
/// <see cref="IMediator.Publish(object, System.Threading.CancellationToken)"/> resolves, so open generic handlers
/// count too. Handlers are not instantiated. When the container cannot answer, or answering fails, it says
/// "has a handler", so an event is never dropped on doubt.
/// </summary>
public sealed class NotificationHandlerLookup
{
    private readonly IServiceProviderIsService _isService;
    private readonly ConcurrentDictionary<Type, bool> _cache = new();

    public NotificationHandlerLookup(IServiceProviderIsService isService = null)
    {
        _isService = isService;
    }

    public bool HasHandler(Type notificationType)
    {
        if (_isService is null || notificationType is null)
        {
            return true;
        }

        return _cache.GetOrAdd(notificationType, Lookup);
    }

    private bool Lookup(Type notificationType)
    {
        try
        {
            return _isService.IsService(typeof(INotificationHandler<>).MakeGenericType(notificationType));
        }
        catch (Exception)
        {
            return true;
        }
    }
}
