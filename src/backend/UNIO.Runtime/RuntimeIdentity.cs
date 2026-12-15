namespace UNIO.Runtime;

/// <summary>Identity of this runtime process. A new instance id per start lets Control tell a restart from a long outage.</summary>
public sealed class RuntimeIdentity
{
    public Guid InstanceId { get; } = Guid.NewGuid();
    public DateTimeOffset StartedAt { get; } = DateTimeOffset.UtcNow;
    public static string Role => "config-consumer";
    public static string BuildVersion => typeof(RuntimeIdentity).Assembly.GetName().Version?.ToString() ?? "0.0.0";
}
