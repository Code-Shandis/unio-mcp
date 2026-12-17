using RabbitMQ.Client;
using UNIO.Contracts;

namespace UNIO.Messaging;

public static class RabbitTopology
{
    public static ConnectionFactory Factory(MessagingOptions o) => new()
    {
        HostName = o.Host, Port = o.Port, UserName = o.User, Password = o.Password, VirtualHost = o.VirtualHost,
        AutomaticRecoveryEnabled = true,
        NetworkRecoveryInterval = TimeSpan.FromSeconds(5),
        RequestedConnectionTimeout = TimeSpan.FromSeconds(5),
    };

    /// <summary>
    /// Idempotent. Called by BOTH planes so the runtime's durable queue exists before the first message is published
    /// (a topic exchange silently drops messages that match no queue).
    /// Quorum queue + delivery limit: transient failures are redelivered, then dead-lettered instead of looping forever.
    /// </summary>
    public static async Task DeclareAsync(IChannel ch, CancellationToken ct = default)
    {
        await ch.ExchangeDeclareAsync(Topology.ControlExchange, ExchangeType.Topic, durable: true, cancellationToken: ct);
        await ch.ExchangeDeclareAsync(Topology.RuntimeExchange, ExchangeType.Topic, durable: true, cancellationToken: ct);
        await ch.ExchangeDeclareAsync(Topology.RuntimeDlx, ExchangeType.Direct, durable: true, cancellationToken: ct);

        await ch.QueueDeclareAsync(Topology.McpConfigDlq, durable: true, exclusive: false, autoDelete: false,
            arguments: new Dictionary<string, object?> { ["x-queue-type"] = "quorum" }, cancellationToken: ct);
        await ch.QueueBindAsync(Topology.McpConfigDlq, Topology.RuntimeDlx, Topology.McpConfigQueue, cancellationToken: ct);

        await ch.QueueDeclareAsync(Topology.McpConfigQueue, durable: true, exclusive: false, autoDelete: false,
            arguments: new Dictionary<string, object?>
            {
                ["x-queue-type"] = "quorum",
                ["x-dead-letter-exchange"] = Topology.RuntimeDlx,
                ["x-dead-letter-routing-key"] = Topology.McpConfigQueue,
                ["x-delivery-limit"] = Topology.MaxDeliveryAttempts,
            }, cancellationToken: ct);
        await ch.QueueBindAsync(Topology.McpConfigQueue, Topology.ControlExchange,
            $"{MessageTypes.McpServerConfig}.#", cancellationToken: ct);

        // Runtime -> Control direction (Control owns the consuming queue).
        await ch.ExchangeDeclareAsync(Topology.ControlDlx, ExchangeType.Direct, durable: true, cancellationToken: ct);
        await ch.QueueDeclareAsync(Topology.RuntimeEventsDlq, durable: true, exclusive: false, autoDelete: false,
            arguments: new Dictionary<string, object?> { ["x-queue-type"] = "quorum" }, cancellationToken: ct);
        await ch.QueueBindAsync(Topology.RuntimeEventsDlq, Topology.ControlDlx, Topology.RuntimeEventsQueue, cancellationToken: ct);
        await ch.QueueDeclareAsync(Topology.RuntimeEventsQueue, durable: true, exclusive: false, autoDelete: false,
            arguments: new Dictionary<string, object?>
            {
                ["x-queue-type"] = "quorum",
                ["x-dead-letter-exchange"] = Topology.ControlDlx,
                ["x-dead-letter-routing-key"] = Topology.RuntimeEventsQueue,
                ["x-delivery-limit"] = Topology.MaxDeliveryAttempts,
            }, cancellationToken: ct);
        await ch.QueueBindAsync(Topology.RuntimeEventsQueue, Topology.RuntimeExchange, $"{MessageTypes.McpServerConfigAck}.#", cancellationToken: ct);
        await ch.QueueBindAsync(Topology.RuntimeEventsQueue, Topology.RuntimeExchange, $"{MessageTypes.WorkerStatus}.#", cancellationToken: ct);
        await ch.QueueBindAsync(Topology.RuntimeEventsQueue, Topology.RuntimeExchange, $"{MessageTypes.McpServerHealth}.#", cancellationToken: ct);
        await ch.QueueBindAsync(Topology.RuntimeEventsQueue, Topology.RuntimeExchange, $"{MessageTypes.McpServerCatalog}.#", cancellationToken: ct);
    }
}
