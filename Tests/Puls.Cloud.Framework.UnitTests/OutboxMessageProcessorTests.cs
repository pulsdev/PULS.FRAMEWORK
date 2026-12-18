using System;
using System.Threading.Tasks;
using MediatR;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Newtonsoft.Json;
using NSubstitute;
using Puls.Cloud.Framework.Application.Outbox;
using Puls.Cloud.Framework.DirectOperations.Repositories;
using Puls.Cloud.Framework.Infrastructure.Configuration;
using Puls.Cloud.Framework.Infrastructure.Configuration.Processing.Outbox;
using Xunit;

namespace Puls.Cloud.Framework.UnitTests;

// Uses the static ServiceCompositionRoot, so it runs on its own.
[Collection(nameof(ServiceCompositionRootCollection))]
public class OutboxMessageProcessorTests : IDisposable
{
    private readonly IOutboxMessageRepository _repository = Substitute.For<IOutboxMessageRepository>();
    private readonly RecordingHandler _handler = new();
    private readonly ServiceProvider _provider;
    private readonly OutboxMessageProcessor _processor;
    private readonly OutboxMessage _outboxMessage;
    private readonly string _queueMessageBody;

    public OutboxMessageProcessorTests()
    {
        var services = new ServiceCollection();
        // MediatR from an assembly without handlers, so the only handler is the one below.
        services.AddMediatR(cfg => cfg.RegisterServicesFromAssemblyContaining<IMediator>());
        services.AddSingleton<INotificationHandler<HandledEvent>>(_handler);
        _provider = services.BuildServiceProvider();

        ServiceCompositionRoot.SetServiceProvider(null);

        _outboxMessage = new OutboxMessage(
            DateTime.UtcNow,
            typeof(HandledEvent).AssemblyQualifiedName,
            JsonConvert.SerializeObject(new HandledEvent { Payload = "hello" }));
        _queueMessageBody = JsonConvert.SerializeObject(new { Id = _outboxMessage.Id, AggregateId = "aggregate-1" });

        var id = _outboxMessage.Id.ToString();
        _repository.GetByIdAsync(id, id).Returns(_outboxMessage);

        _processor = new OutboxMessageProcessor(
            _repository,
            NullLogger<OutboxMessageProcessor>.Instance,
            Substitute.For<IApplicationAssemblyResolver>(),
            _provider.GetRequiredService<IServiceScopeFactory>());
    }

    public void Dispose() => _provider.Dispose();

    [Fact]
    public async Task Waits_for_the_handler_then_deletes_the_outbox_document()
    {
        await _processor.ProcessMessageAsync(_queueMessageBody);

        Assert.Equal(new[] { "hello" }, _handler.Handled);
        var id = _outboxMessage.Id.ToString();
        await _repository.Received(1).DeleteAsync(id, id);
        await _repository.DidNotReceive().UpdateAsync(Arg.Any<OutboxMessage>());
    }

    [Fact]
    public async Task A_failing_handler_throws_records_the_error_and_keeps_the_document_for_a_retry()
    {
        _handler.FailuresLeft = 1;

        await Assert.ThrowsAsync<InvalidOperationException>(() => _processor.ProcessMessageAsync(_queueMessageBody));

        await _repository.Received(1).UpdateAsync(Arg.Is<OutboxMessage>(m =>
            m.Error.Contains("handler failed") && m.ProcessedDate == null));
        await _repository.DidNotReceive().DeleteAsync(Arg.Any<string>(), Arg.Any<string>());
    }

    [Fact]
    public async Task A_redelivery_after_a_failure_runs_the_handler_again()
    {
        _handler.FailuresLeft = 1;

        await Assert.ThrowsAsync<InvalidOperationException>(() => _processor.ProcessMessageAsync(_queueMessageBody));
        await _processor.ProcessMessageAsync(_queueMessageBody);

        Assert.Equal(new[] { "hello", "hello" }, _handler.Handled);
        var id = _outboxMessage.Id.ToString();
        await _repository.Received(1).DeleteAsync(id, id);
    }

    [Fact]
    public async Task An_already_processed_message_is_not_published_again()
    {
        _outboxMessage.ProcessedDate = DateTime.UtcNow;

        await _processor.ProcessMessageAsync(_queueMessageBody);

        Assert.Empty(_handler.Handled);
    }

    [Fact]
    public async Task A_failed_delete_does_not_fail_the_message()
    {
        var id = _outboxMessage.Id.ToString();
        _repository.DeleteAsync(id, id).Returns(Task.FromException(new Exception("cosmos down")));

        await _processor.ProcessMessageAsync(_queueMessageBody);

        Assert.Single(_handler.Handled);
    }
}

[CollectionDefinition(nameof(ServiceCompositionRootCollection), DisableParallelization = true)]
public class ServiceCompositionRootCollection
{
}
