using System.Diagnostics.Metrics;
using System.Text.Json;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using RabbitMQ.Client;
using RabbitMQ.Client.Events;
using UNIO.Contracts;
using UNIO.Messaging;

namespace UNIO.Runtime.Messaging;

/// <summary>
/// Consumes control-plane configuration. Failure policy:
///  - bad signature / malformed / unsupported version  -> reject without requeue  -> DLQ immediately (retrying cannot help)
///  - transient failure (database etc.)                -> nack with requeue       -> redelivered up to the queue's delivery limit, then DLQ
/// The consumer never calls the Control plane: configuration it already holds keeps working if Control is down.
/// </summary>
public sealed class McpConfigConsumer(McpConfigProcessor processor, IOptions<MessagingOptions> options, ILogger<McpConfigConsumer> log) : BackgroundService
{
    internal static readonly Meter Meter = new("UNIO.Runtime");
    private static readonly Counter<long> Messages = Meter.CreateCounter<long>("unio_runtime_config_messages_total");

    public bool Connected { get; private set; }

    protected override async Task ExecuteAsync(CancellationToken stop)
    {
        var o = options.Value;
        if (string.IsNullOrWhiteSpace(o.SigningKey)) throw new InvalidOperationException("Messaging:SigningKey is required.");
        var backoff = TimeSpan.FromSeconds(1);

        while (!stop.IsCancellationRequested)
        {
            try
            {
                await using var conn = await RabbitTopology.Factory(o).CreateConnectionAsync(stop);
                await using var ch = await conn.CreateChannelAsync(cancellationToken: stop);
                await RabbitTopology.DeclareAsync(ch, stop);
                await ch.BasicQosAsync(0, 10, false, stop);

                var consumer = new AsyncEventingBasicConsumer(ch);
                consumer.ReceivedAsync += (_, ea) => HandleAsync(ch, ea, o.SigningKey, stop);
                await ch.BasicConsumeAsync(Topology.McpConfigQueue, autoAck: false, consumer, stop);
                Connected = true; backoff = TimeSpan.FromSeconds(1);
                log.LogInformation("Runtime config consumer connected");

                var closed = new TaskCompletionSource();
                conn.ConnectionShutdownAsync += (_, _) => { closed.TrySetResult(); return Task.CompletedTask; };
                using (stop.Register(() => closed.TrySetResult())) await closed.Task;
            }
            catch (OperationCanceledException) when (stop.IsCancellationRequested) { }
            catch (Exception ex)
            {
                log.LogWarning(ex, "Runtime consumer connection failed; retrying in {Delay}s", backoff.TotalSeconds);
                try { await Task.Delay(backoff, stop); } catch (OperationCanceledException) { }
                backoff = TimeSpan.FromSeconds(Math.Min(backoff.TotalSeconds * 2, 30));
            }
            finally { Connected = false; }
        }
    }

    private async Task HandleAsync(IChannel ch, BasicDeliverEventArgs ea, string key, CancellationToken stop)
    {
        var tag = ea.DeliveryTag;
        try
        {
            var sig = ea.BasicProperties.Headers is { } h && h.TryGetValue(MessageSigner.Header, out var v) ? v switch { byte[] b => System.Text.Encoding.UTF8.GetString(b), string s => s, _ => null } : null;
            if (!MessageSigner.Verify(ea.Body.Span, sig, key))
            {
                log.LogWarning("Rejected message {MessageId}: invalid signature", ea.BasicProperties.MessageId);
                Messages.Add(1, new KeyValuePair<string, object?>("outcome", "bad_signature"));
                await ch.BasicRejectAsync(tag, requeue: false, stop); return;
            }

            MessageEnvelope? env;
            try { env = JsonSerializer.Deserialize<MessageEnvelope>(ea.Body.Span, EnvelopeJson.Options); }
            catch (JsonException) { env = null; }
            if (env is null || env.Type != MessageTypes.McpServerConfig || env.Version != McpServerConfigV1.Version)
            {
                log.LogWarning("Rejected message {MessageId}: malformed or unsupported type/version", ea.BasicProperties.MessageId);
                Messages.Add(1, new KeyValuePair<string, object?>("outcome", "unsupported"));
                await ch.BasicRejectAsync(tag, requeue: false, stop); return;
            }

            ProcessOutcome outcome;
            try { outcome = await processor.ProcessAsync(env, stop); }
            catch (InvalidDataException ex)
            {
                log.LogWarning(ex, "Rejected message {MessageId}: invalid content", env.MessageId);
                Messages.Add(1, new KeyValuePair<string, object?>("outcome", "invalid"));
                await ch.BasicRejectAsync(tag, requeue: false, stop); return;
            }
            Messages.Add(1, new KeyValuePair<string, object?>("outcome", outcome.ToString().ToLowerInvariant()));
            log.LogInformation("Config {Outcome} for message {MessageId} (correlation {CorrelationId})", outcome, env.MessageId, env.CorrelationId);
            await ch.BasicAckAsync(tag, false, stop);
        }
        catch (OperationCanceledException) { /* shutting down: leave unacked, broker redelivers */ }
        catch (Exception ex)
        {
            log.LogError(ex, "Transient failure processing delivery {Tag}; requeueing", tag);
            Messages.Add(1, new KeyValuePair<string, object?>("outcome", "transient_error"));
            try { await ch.BasicNackAsync(tag, false, requeue: true, CancellationToken.None); } catch { /* channel gone: broker redelivers */ }
        }
    }
}
