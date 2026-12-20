using System.Linq;
using MediatR;
using Microsoft.Extensions.DependencyInjection;
using Puls.Cloud.Framework.Infrastructure.Configuration.Processing.Outbox;
using Xunit;

namespace Puls.Cloud.Framework.UnitTests;

public class NotificationHandlerLookupTests
{
    [Fact]
    public void Finds_a_handler_and_none_for_an_event_without_one()
    {
        var services = new ServiceCollection();
        services.AddTransient<INotificationHandler<HandledEvent>, RecordingHandler>();
        using var provider = services.BuildServiceProvider();

        var lookup = new NotificationHandlerLookup(provider.GetRequiredService<IServiceProviderIsService>());

        Assert.True(lookup.HasHandler(typeof(HandledEvent)));
        Assert.False(lookup.HasHandler(typeof(UnhandledEvent)));
    }

    [Fact]
    public void An_open_generic_handler_counts_as_a_handler()
    {
        var services = new ServiceCollection();
        services.AddTransient(typeof(INotificationHandler<>), typeof(GenericHandler<>));
        using var provider = services.BuildServiceProvider();

        var lookup = new NotificationHandlerLookup(provider.GetRequiredService<IServiceProviderIsService>());

        Assert.True(lookup.HasHandler(typeof(UnhandledEvent)));
    }

    [Theory]
    [InlineData(typeof(HandledEvent))]
    [InlineData(typeof(UnhandledEvent))]
    public void Agrees_with_the_handlers_MediatR_resolves_when_publishing(System.Type eventType)
    {
        // MediatR's scan registers RecordingHandler and also the open generic GenericHandler<T>.
        var services = new ServiceCollection();
        services.AddMediatR(cfg => cfg.RegisterServicesFromAssemblyContaining<RecordingHandler>());
        using var provider = services.BuildServiceProvider();

        var lookup = new NotificationHandlerLookup(provider.GetRequiredService<IServiceProviderIsService>());
        var resolved = provider.GetServices(typeof(INotificationHandler<>).MakeGenericType(eventType));

        Assert.Equal(resolved.Any(), lookup.HasHandler(eventType));
    }

    [Fact]
    public void Without_a_container_that_can_answer_every_event_counts_as_handled()
    {
        Assert.True(new NotificationHandlerLookup().HasHandler(typeof(UnhandledEvent)));
    }
}
