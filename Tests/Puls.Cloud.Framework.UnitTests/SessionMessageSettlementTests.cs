using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Azure.Messaging.ServiceBus;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using NSubstitute.ExceptionExtensions;
using Puls.Cloud.Framework.Infrastructure.AzureServiceBus;
using Xunit;

namespace Puls.Cloud.Framework.UnitTests;

public class SessionMessageSettlementTests
{
    private readonly ServiceBusSessionReceiver _receiver = Substitute.For<ServiceBusSessionReceiver>();
    private readonly OutboxProcessingOptions _options = new() { RetryDelay = TimeSpan.Zero };

    private ProcessSessionMessageEventArgs Args(int deliveryCount, out ServiceBusReceivedMessage message)
    {
        message = ServiceBusModelFactory.ServiceBusReceivedMessage(
            body: BinaryData.FromString("{}"),
            messageId: "message-1",
            sessionId: "aggregate-1",
            deliveryCount: deliveryCount);
        return new ProcessSessionMessageEventArgs(message, _receiver, CancellationToken.None);
    }

    private static Func<string, Task> Failing() => _ => throw new InvalidOperationException("boom");

    [Fact]
    public async Task Completes_the_message_when_processing_succeeds()
    {
        var bodies = new List<string>();
        var args = Args(1, out var message);

        await SessionMessageSettlement.HandleAsync(args, b => { bodies.Add(b); return Task.CompletedTask; }, _options, NullLogger.Instance);

        Assert.Equal(new[] { "{}" }, bodies);
        await _receiver.Received(1).CompleteMessageAsync(message, Arg.Any<CancellationToken>());
        await _receiver.DidNotReceiveWithAnyArgs().AbandonMessageAsync(default, default, default);
        await _receiver.DidNotReceiveWithAnyArgs().DeadLetterMessageAsync(default, default(string), default, default);
    }

    [Fact]
    public async Task Abandons_a_failed_message_before_its_last_attempt()
    {
        var args = Args(4, out var message);

        await SessionMessageSettlement.HandleAsync(args, Failing(), _options, NullLogger.Instance);

        await _receiver.Received(1).AbandonMessageAsync(message, Arg.Any<IDictionary<string, object>>(), Arg.Any<CancellationToken>());
        await _receiver.DidNotReceiveWithAnyArgs().CompleteMessageAsync(default, default);
        await _receiver.DidNotReceiveWithAnyArgs().DeadLetterMessageAsync(default, default(string), default, default);
    }

    [Fact]
    public async Task Dead_letters_a_failed_message_on_its_last_attempt()
    {
        var args = Args(5, out var message);

        await SessionMessageSettlement.HandleAsync(args, Failing(), _options, NullLogger.Instance);

        await _receiver.Received(1).DeadLetterMessageAsync(
            message, "ProcessingFailed", Arg.Is<string>(d => d.Contains("boom")), Arg.Any<CancellationToken>());
        await _receiver.DidNotReceiveWithAnyArgs().AbandonMessageAsync(default, default, default);
    }

    [Fact]
    public async Task A_failure_to_settle_does_not_escape()
    {
        _receiver.AbandonMessageAsync(default, default, default).ReturnsForAnyArgs(Task.FromException(new ServiceBusException("lock lost", ServiceBusFailureReason.MessageLockLost)));
        var args = Args(1, out _);

        await SessionMessageSettlement.HandleAsync(args, Failing(), _options, NullLogger.Instance);
    }
}
