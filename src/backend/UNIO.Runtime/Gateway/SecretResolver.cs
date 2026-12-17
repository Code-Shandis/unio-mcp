using System.Text.RegularExpressions;

namespace UNIO.Runtime.Gateway;

public sealed record SecretResult(bool Ok, string? Value, string? Error)
{
    public static SecretResult Fail(string error) => new(false, null, error);
}

/// <summary>
/// Resolves a credential REFERENCE to its secret value inside the runtime. The Control plane only ever stores the reference
/// (<c>env:NAME</c> or <c>file:NAME</c>), so the secret never travels through the database, the broker or the API.
/// Lookups are namespaced by tenant: a tenant can only reach secrets provisioned for it, and can never name an arbitrary
/// environment variable or file of the runtime (connection strings, signing keys, ...).
/// </summary>
public sealed partial class SecretResolver(GatewayOptions options, Func<string, string?>? getEnv = null)
{
    public const string EnvPrefix = "UNIO_SECRET_";
    private const int MaxBytes = 8 * 1024;
    private readonly Func<string, string?> _env = getEnv ?? Environment.GetEnvironmentVariable;

    [GeneratedRegex("^(env|file):([A-Za-z0-9._-]{1,100})$")] private static partial Regex RefPattern();
    [GeneratedRegex("^[A-Za-z0-9_]{1,100}$")] private static partial Regex EnvName();
    [GeneratedRegex("^[A-Za-z0-9][A-Za-z0-9._-]{0,99}$")] private static partial Regex FileName();

    /// <summary>The environment variable an <c>env:NAME</c> reference maps to for a tenant.</summary>
    public static string EnvVarFor(Guid tenantId, string name) => $"{EnvPrefix}{tenantId:N}_{name}".ToUpperInvariant();

    public async Task<SecretResult> ResolveAsync(Guid tenantId, string? reference, CancellationToken ct)
    {
        // Errors name the reference only, never any value or any path outside the secrets directory.
        var m = RefPattern().Match(reference ?? "");
        if (!m.Success) return SecretResult.Fail("Credential reference must look like env:NAME or file:NAME.");
        var kind = m.Groups[1].Value; var name = m.Groups[2].Value;

        if (kind == "env")
        {
            if (!EnvName().IsMatch(name)) return SecretResult.Fail("Environment secret names may contain only letters, digits and underscores.");
            var v = _env(EnvVarFor(tenantId, name));
            return string.IsNullOrEmpty(v) ? SecretResult.Fail($"Secret '{reference}' is not provisioned for this tenant.") : new SecretResult(true, v.Trim(), null);
        }

        if (!FileName().IsMatch(name) || name.Contains("..", StringComparison.Ordinal)) return SecretResult.Fail("Invalid secret file name.");
        var dir = Path.GetFullPath(Path.Combine(options.SecretsDirectory, tenantId.ToString("N")));
        var path = Path.GetFullPath(Path.Combine(dir, name));
        if (!path.StartsWith(dir + Path.DirectorySeparatorChar, StringComparison.Ordinal)) return SecretResult.Fail("Invalid secret file name.");   // defence in depth beyond the name pattern
        var info = new FileInfo(path);
        if (!info.Exists) return SecretResult.Fail($"Secret '{reference}' is not provisioned for this tenant.");
        if (info.Length > MaxBytes) return SecretResult.Fail($"Secret '{reference}' is larger than {MaxBytes} bytes.");
        var text = (await File.ReadAllTextAsync(path, ct)).Trim();
        return text.Length == 0 ? SecretResult.Fail($"Secret '{reference}' is empty.") : new SecretResult(true, text, null);
    }
}
