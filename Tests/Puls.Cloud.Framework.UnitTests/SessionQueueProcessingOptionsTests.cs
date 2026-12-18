using System;
using System.Collections.Generic;
using Azure.Messaging.ServiceBus;
using Microsoft.Extensions.Configuration;
using Puls.Cloud.Framework.Infrastructure.AzureServiceBus;
using Xunit;

namespace Puls.Cloud.Framework.UnitTests;

public class SessionQueueProcessingOptionsTests
{
    [Fact]
    public void Outbox_defaults_read_many_sessions_one_message_at_a_time_and_release_idle_sessions_fast()
    {
        var options = new OutboxProcessingOptions().ToProcessorOptions();

        Assert.Equal(32, options.MaxConcurrentSessions);
        Assert.Equal(1, options.MaxConcurrentCallsPerSession);
        Assert.Equal(TimeSpan.FromSeconds(1), options.SessionIdleTimeout);
        Assert.Equal(0, options.PrefetchCount);
        Assert.Equal(TimeSpan.FromMinutes(10), options.MaxAutoLockRenewalDuration);
        Assert.False(options.AutoCompleteMessages);
        Assert.Equal(ServiceBusReceiveMode.PeekLock, options.ReceiveMode);
        Assert.True(new OutboxProcessingOptions().SkipEventsWithoutHandlers);
    }

    [Fact]
    public void Internal_command_defaults_keep_the_earlier_values_and_add_the_idle_timeout()
    {
        var options = new InternalCommandProcessingOptions().ToProcessorOptions();

        Assert.Equal(10, options.MaxConcurrentSessions);
        Assert.Equal(5, options.MaxConcurrentCallsPerSession);
        Assert.Equal(50, options.PrefetchCount);
        Assert.Equal(TimeSpan.FromMinutes(5), options.MaxAutoLockRenewalDuration);
        Assert.Equal(TimeSpan.FromSeconds(1), options.SessionIdleTimeout);
    }

    [Fact]
    public void Values_bind_from_the_Outbox_section()
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string>
            {
                ["Outbox:MaxConcurrentSessions"] = "64",
                ["Outbox:SessionIdleTimeout"] = "00:00:03",
                ["Outbox:SkipEventsWithoutHandlers"] = "false",
            })
            .Build();

        var options = new OutboxProcessingOptions();
        configuration.GetSection(OutboxProcessingOptions.SectionName).Bind(options);

        Assert.Equal(64, options.ToProcessorOptions().MaxConcurrentSessions);
        Assert.Equal(TimeSpan.FromSeconds(3), options.ToProcessorOptions().SessionIdleTimeout);
        Assert.False(options.SkipEventsWithoutHandlers);
        Assert.Equal(1, options.MaxConcurrentCallsPerSession);
    }

    [Fact]
    public void A_zero_idle_timeout_falls_back_to_the_sdk_default()
    {
        var options = new OutboxProcessingOptions { SessionIdleTimeout = TimeSpan.Zero };

        Assert.Null(options.ToProcessorOptions().SessionIdleTimeout);
    }

    [Theory]
    [InlineData(1, false)]
    [InlineData(4, false)]
    [InlineData(5, true)]
    [InlineData(9, true)]
    public void The_fifth_delivery_is_the_last(int deliveryCount, bool isLast)
    {
        Assert.Equal(isLast, new OutboxProcessingOptions().IsLastAttempt(deliveryCount));
    }

    [Fact]
    public void Retry_delay_grows_with_the_delivery_count_up_to_the_cap()
    {
        var options = new OutboxProcessingOptions();

        Assert.Equal(TimeSpan.FromSeconds(2), options.GetRetryDelay(1));
        Assert.Equal(TimeSpan.FromSeconds(8), options.GetRetryDelay(4));
        Assert.Equal(TimeSpan.FromSeconds(30), options.GetRetryDelay(100));
        Assert.Equal(TimeSpan.Zero, new OutboxProcessingOptions { RetryDelay = TimeSpan.Zero }.GetRetryDelay(3));
    }
}
