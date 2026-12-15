using System.Security.Cryptography;
using System.Text;

namespace UNIO.Messaging;

/// <summary>HMAC-SHA256 message signing. Proves the body came from a holder of the shared key and was not altered in transit.</summary>
public static class MessageSigner
{
    public const string Header = "x-unio-signature";

    public static string Sign(ReadOnlySpan<byte> body, string key) =>
        Convert.ToHexString(HMACSHA256.HashData(Encoding.UTF8.GetBytes(key), body));

    public static bool Verify(ReadOnlySpan<byte> body, string? signature, string key)
    {
        if (string.IsNullOrEmpty(signature)) return false;
        var expected = Encoding.ASCII.GetBytes(Sign(body, key));
        return CryptographicOperations.FixedTimeEquals(expected, Encoding.ASCII.GetBytes(signature));
    }
}

public sealed class MessagingOptions
{
    public const string Section = "Messaging";
    public string Host { get; set; } = "localhost";
    public int Port { get; set; } = 5672;
    public string User { get; set; } = "guest";
    public string Password { get; set; } = "guest";
    public string VirtualHost { get; set; } = "/";
    /// <summary>Shared HMAC key for inter-plane messages. Must come from a secret store in production.</summary>
    public string SigningKey { get; set; } = "";
}
