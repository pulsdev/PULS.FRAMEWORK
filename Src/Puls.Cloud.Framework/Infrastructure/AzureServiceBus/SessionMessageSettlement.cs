using System;
using System.Threading.Tasks;
using Azure.Messaging.ServiceBus;
using Microsoft.Extensions.Logging;

namespace Puls.Cloud.Framework.Infrastructure.AzureServiceBus;

/// <summary>
/// Runs a session message through <paramref name="process"/> and settles it: complete on success; on failure abandon
/// it (after a short wait) so Service Bus delivers it again, or dead-letter it once
/// <see cref="SessionQueueProcessingOptions.MaxDeliveryAttempts"/> is reached.
/// </summary>
internal static class SessionMessageSettlement
{
    private const int MaxDeadLetterDescriptionLength = 1000;

    public static async Task HandleAsync(
        ProcessSessionMessageEventArgs args,
        Func<string, Task> process,
        SessionQueueProcessingOptions options,
        ILogger logger)
    {
        var message = args.Message;
        try
        {
            await process(message.Body.ToString());
        }
        catch (Exception ex)
        {
            await SettleFailureAsync(args, ex, options, logger);
            return;
        }

        await args.CompleteMessageAsync(message, args.CancellationToken);
    }

    private static async Task SettleFailureAsync(
        ProcessSessionMessageEventArgs args,
        Exception exception,
        SessionQueueProcessingOptions options,
        ILogger logger)
    {
        var message = args.Message;
        try
        {
            if (options.IsLastAttempt(message.DeliveryCount))
            {
                logger.LogError(exception,
                    "Message {MessageId} of session {SessionId} failed on delivery {DeliveryCount}; dead-lettering it",
                    message.MessageId, message.SessionId, message.DeliveryCount);

                await args.DeadLetterMessageAsync(
                    message,
                    "ProcessingFailed",
                    Truncate($"{exception.GetType().Name}: {exception.Message}"),
                    args.CancellationToken);
                return;
            }

            logger.LogWarning(exception,
                "Message {MessageId} of session {SessionId} failed on delivery {DeliveryCount}; it will be retried",
                message.MessageId, message.SessionId, message.DeliveryCount);

            var delay = options.GetRetryDelay(message.DeliveryCount);
            if (delay > TimeSpan.Zero)
            {
                await Task.Delay(delay, args.CancellationToken);
            }

            await args.AbandonMessageAsync(message, cancellationToken: args.CancellationToken);
        }
        catch (Exception settleException)
        {
            // Lost lock or shutdown: the lock expires and Service Bus delivers the message again.
            logger.LogWarning(settleException, "Could not settle failed message {MessageId}", message.MessageId);
        }
    }

    private static string Truncate(string text) =>
        text.Length <= MaxDeadLetterDescriptionLength ? text : text[..MaxDeadLetterDescriptionLength];
}
