using System;
using System.Threading;
using System.Threading.Tasks;
using Azure.Messaging.ServiceBus;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Puls.Cloud.Framework.Infrastructure.AzureServiceBus;

namespace Puls.Cloud.Framework.Application.Outbox
{
    /// <summary>
    /// Reads the "{ServiceName}-outboxmessages" session queue (one session per aggregate) and publishes each domain
    /// event. Settings come from the "Outbox" configuration section (<see cref="OutboxProcessingOptions"/>).
    /// </summary>
    public class OutboxMessageBackgroundService : BackgroundService
    {
        private readonly ServiceBusSessionProcessor _serviceBusSessionProcessor;
        private readonly IOutboxMessageProcessor _outboxMessageProcessor;
        private readonly OutboxProcessingOptions _options;
        private readonly ILogger<OutboxMessageBackgroundService> _logger;

        public OutboxMessageBackgroundService(
            ILogger<OutboxMessageBackgroundService> logger,
            ServiceBusClient serviceBusClient,
            IOutboxMessageProcessor outboxMessageProcessor,
            IConfiguration configuration,
            OutboxProcessingOptions options = null)
        {
            _logger = logger;
            _outboxMessageProcessor = outboxMessageProcessor;
            _options = options ?? new OutboxProcessingOptions();
            var serviceName = configuration.GetValue<string>("ServiceName").ToLower();

            _serviceBusSessionProcessor = serviceBusClient.CreateSessionProcessor(
                $"{serviceName}-outboxmessages",
                _options.ToProcessorOptions());

            _serviceBusSessionProcessor.ProcessMessageAsync += ProcessOutboxMessageAsync;
            _serviceBusSessionProcessor.ProcessErrorAsync += ProcessOutboxErrorAsync;
        }

        protected override async Task ExecuteAsync(CancellationToken stoppingToken)
        {
            _logger.LogInformation(
                "Reading the outbox queue: {MaxConcurrentSessions} sessions, {MaxConcurrentCallsPerSession} calls per session, session idle timeout {SessionIdleTimeout}",
                _options.MaxConcurrentSessions, _options.MaxConcurrentCallsPerSession, _options.SessionIdleTimeout);

            await _serviceBusSessionProcessor.StartProcessingAsync(stoppingToken);

            try
            {
                await Task.Delay(Timeout.Infinite, stoppingToken);
            }
            finally
            {
                await _serviceBusSessionProcessor.StopProcessingAsync(CancellationToken.None);
            }
        }

        private Task ProcessOutboxMessageAsync(ProcessSessionMessageEventArgs args) =>
            SessionMessageSettlement.HandleAsync(args, _outboxMessageProcessor.ProcessMessageAsync, _options, _logger);

        private Task ProcessOutboxErrorAsync(ProcessErrorEventArgs args)
        {
            _logger.LogError(args.Exception, "Service Bus processing error: {ErrorSource}", args.ErrorSource);
            return Task.CompletedTask;
        }
    }
}
