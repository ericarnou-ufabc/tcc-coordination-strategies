using Amazon.EventBridge;
using Amazon.SQS;
using Fines.Application.Ports;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace Fines.Infrastructure.Messaging;

/// <summary>Messaging registrations shared by E2 and E3 (one configuration, EQ5/EQ6). Not registered for E1.</summary>
public static class MessagingServiceCollectionExtensions
{
    /// <summary>
    /// AWS clients configured only by the environment (<c>AWS_REGION</c>, credentials, and <c>AWS_ENDPOINT_URL</c>
    /// in scenario A; A-04), the outbox <see cref="IEventPublisher"/> and the <see cref="OutboxPublisher"/>.
    /// </summary>
    public static IServiceCollection AddFineServiceMessaging(this IServiceCollection services, MessagingOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        ArgumentOutOfRangeException.ThrowIfLessThan(options.Concurrency, 1);

        services.AddSingleton(options);
        services.AddSingleton<IAmazonEventBridge>(_ => new AmazonEventBridgeClient());
        services.AddSingleton<IAmazonSQS>(_ => new AmazonSQSClient());
        services.AddScoped<IEventPublisher, OutboxEventPublisher>();
        services.AddSingleton<OutboxPublisher>();
        services.AddHostedService(provider => provider.GetRequiredService<OutboxPublisher>());
        return services;
    }

    /// <summary>One <see cref="SqsConsumer{THandler}"/> for <paramref name="queueName"/>; <typeparamref name="THandler"/> is resolved per message.</summary>
    public static IServiceCollection AddSqsConsumer<THandler>(this IServiceCollection services, string queueName)
        where THandler : class, IMessageHandler =>
        services.AddSqsConsumer(queueName, provider => provider.GetRequiredService<THandler>());

    /// <summary>One <see cref="SqsConsumer{THandler}"/> for <paramref name="queueName"/>; the handler is built per message in the message's scope.</summary>
    public static IServiceCollection AddSqsConsumer<THandler>(this IServiceCollection services, string queueName, Func<IServiceProvider, THandler> handlerFactory)
        where THandler : class, IMessageHandler
    {
        services.AddSingleton<IHostedService>(provider => new SqsConsumer<THandler>(
            queueName,
            handlerFactory,
            provider.GetRequiredService<IAmazonSQS>(),
            provider.GetRequiredService<IServiceScopeFactory>(),
            provider.GetRequiredService<MessagingOptions>(),
            provider.GetRequiredService<ILogger<SqsConsumer<THandler>>>()));
        return services;
    }
}
