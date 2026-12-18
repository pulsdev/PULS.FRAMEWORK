using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using MediatR;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using Puls.Cloud.Framework.Application.Outbox;
using Puls.Cloud.Framework.Cosmos.Abstractions;
using Puls.Cloud.Framework.DirectOperations;
using Puls.Cloud.Framework.DirectOperations.Repositories;
using Puls.Cloud.Framework.Domain;
using Puls.Cloud.Framework.Infrastructure.AzureServiceBus;
using Puls.Cloud.Framework.Infrastructure.Configuration;
using Puls.Cloud.Framework.Infrastructure.Configuration.Processing.Outbox;
using Xunit;

namespace Puls.Cloud.Framework.UnitTests;

public class DirectUnitOfWorkOutboxTests : IDisposable
{
    private readonly IOutboxMessageRepository _outboxRepository = Substitute.For<IOutboxMessageRepository>();
    private readonly IQueueMessagePublisher _publisher = Substitute.For<IQueueMessagePublisher>();
    private readonly ICosmosEntityChangeTracker _changeTracker = Substitute.For<ICosmosEntityChangeTracker>();
    private readonly ServiceProvider _provider;

    public DirectUnitOfWorkOutboxTests()
    {
        var services = new ServiceCollection();
        services.AddTransient<INotificationHandler<HandledEvent>, RecordingHandler>();
        _provider = services.BuildServiceProvider();

        _changeTracker.GetTrackedEntities().Returns(new List<CosmosEntity>());
        _changeTracker.GetDomainEvents().Returns(new List<IDomainEvent> { new HandledEvent(), new UnhandledEvent() });
    }

    public void Dispose() => _provider.Dispose();

    private DirectUnitOfWork UnitOfWork(OutboxProcessingOptions options)
    {
        var assemblyResolver = Substitute.For<IApplicationAssemblyResolver>();
        assemblyResolver.Resolve().Returns(typeof(HandledEvent).Assembly);

        return new DirectUnitOfWork(
            _publisher,
            new OutboxConfig { Name = "test-outboxmessages" },
            NullLogger<DirectUnitOfWork>.Instance,
            _changeTracker,
            _provider,
            _outboxRepository,
            Substitute.For<IContainerFactory>(),
            assemblyResolver,
            outboxOptions: options,
            notificationHandlerLookup: new NotificationHandlerLookup(_provider.GetRequiredService<IServiceProviderIsService>()));
    }

    [Fact]
    public async Task Stores_no_outbox_message_for_an_event_without_a_handler()
    {
        await UnitOfWork(new OutboxProcessingOptions()).CommitAsync();

        await _outboxRepository.Received(1).CreateAsync(Arg.Any<OutboxMessage>());
        await _outboxRepository.Received(1).CreateAsync(Arg.Is<OutboxMessage>(m => m.Type == typeof(HandledEvent).AssemblyQualifiedName));
        Assert.Single(_publisher.ReceivedCalls(), c => c.GetMethodInfo().Name == nameof(IQueueMessagePublisher.PublishAsync));
    }

    [Fact]
    public async Task Stores_every_event_when_skipping_is_switched_off()
    {
        await UnitOfWork(new OutboxProcessingOptions { SkipEventsWithoutHandlers = false }).CommitAsync();

        await _outboxRepository.Received(2).CreateAsync(Arg.Any<OutboxMessage>());
    }
}
