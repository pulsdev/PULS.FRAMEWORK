using System;
using System.Threading.Tasks;
using Puls.Cloud.Framework.Application.Outbox;
using Puls.Cloud.Framework.DirectOperations.Repositories;
using MediatR;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Newtonsoft.Json;
using static Puls.Cloud.Framework.DirectOperations.DirectUnitOfWork;

namespace Puls.Cloud.Framework.Infrastructure.Configuration.Processing.Outbox
{
    /// <summary>
    /// Publishes the domain event of one outbox message and waits for its handlers. On success the outbox document is
    /// deleted. On failure the error is written to the document and the exception is rethrown, so the outbox
    /// background service can abandon the queue message for another delivery, or dead-letter it.
    /// </summary>
    public class OutboxMessageProcessor : IOutboxMessageProcessor
    {
        private readonly IOutboxMessageRepository _outboxRepository;
        private readonly ILogger<OutboxMessageProcessor> _logger;
        private readonly IApplicationAssemblyResolver _assemblyResolver;
        private readonly IServiceScopeFactory _scopeFactory;

        public OutboxMessageProcessor(IOutboxMessageRepository outboxRepository,
            ILogger<OutboxMessageProcessor> logger,
            IApplicationAssemblyResolver assemblyResolver,
            IServiceScopeFactory scopeFactory = null)
        {
            _outboxRepository = outboxRepository;
            _logger = logger;
            _assemblyResolver = assemblyResolver;
            _scopeFactory = scopeFactory;
        }

        public async Task ProcessMessageAsync(string messageBody)
        {
            var reference = JsonConvert.DeserializeObject<OutboxMessageReference>(messageBody)
                ?? throw new InvalidOperationException("The outbox queue message has no body.");
            var id = reference.Id.ToString();

            var outboxMessage = await _outboxRepository.GetByIdAsync(id, id);
            if (outboxMessage == null)
            {
                _logger.LogWarning("Outbox message not found: {MessageId}", reference.Id);
                return;
            }

            if (outboxMessage.ProcessedDate is not null)
            {
                _logger.LogInformation("Message already processed: {MessageId}", reference.Id);
                return;
            }

            try
            {
                await PublishAsync(outboxMessage);
            }
            catch (Exception ex)
            {
                await RecordErrorAsync(outboxMessage, ex);
                throw;
            }

            try
            {
                await _outboxRepository.DeleteAsync(id, id);
            }
            catch (Exception ex)
            {
                // The handlers have run. Failing here would deliver the message again and run them twice.
                _logger.LogWarning(ex, "Outbox message {MessageId} was processed but could not be deleted", outboxMessage.Id);
            }

            _logger.LogInformation("Successfully processed outbox message: {MessageId}", outboxMessage.Id);
        }

        private async Task PublishAsync(OutboxMessage outboxMessage)
        {
            var notificationType = Type.GetType(outboxMessage.Type)
                ?? throw new InvalidOperationException($"Could not resolve message type: {outboxMessage.Type}");

            var notification = JsonConvert.DeserializeObject(outboxMessage.Data, notificationType)
                ?? throw new InvalidOperationException($"Outbox message {outboxMessage.Id} has no data.");

            using var scope = CreateScope();
            var mediator = scope.ServiceProvider.GetRequiredService<IMediator>();
            await mediator.Publish(notification);
        }

        private IServiceScope CreateScope()
        {
            var serviceProvider = ServiceCompositionRoot.ServiceProvider;
            if (serviceProvider != null)
            {
                return serviceProvider.CreateScope();
            }

            return _scopeFactory?.CreateScope()
                ?? throw new InvalidOperationException("No service provider: call ServiceCompositionRoot.SetServiceProvider at startup.");
        }

        private async Task RecordErrorAsync(OutboxMessage outboxMessage, Exception exception)
        {
            // ProcessedDate stays empty: the message is delivered again, and a dead-lettered one can be resubmitted.
            outboxMessage.Error = exception.ToString();
            try
            {
                await _outboxRepository.UpdateAsync(outboxMessage);
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Could not record the error of outbox message {MessageId}", outboxMessage.Id);
            }
        }
    }
}
