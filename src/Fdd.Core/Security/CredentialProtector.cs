using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace Fdd.Core.Security;

/// <summary>Where the encryption key comes from. Never the database.</summary>
public interface IEncryptionKeyProvider
{
    /// <summary>The 32-byte key, or null when none is configured.</summary>
    byte[]? GetKey();
}

/// <summary>
/// Reads the key from the FDD_ENCRYPTION_KEY environment variable (base64, 32 bytes), on developer machines and
/// servers alike. `fdd key` creates one.
/// </summary>
public sealed class EnvironmentKeyProvider : IEncryptionKeyProvider
{
    public const string Variable = "FDD_ENCRYPTION_KEY";

    public byte[]? GetKey()
    {
        var value = Environment.GetEnvironmentVariable(Variable);
        if (string.IsNullOrWhiteSpace(value))
            return null;
        try
        {
            var key = Convert.FromBase64String(value.Trim());
            return key.Length == 32 ? key : null;
        }
        catch (FormatException)
        {
            return null;
        }
    }

    public static string NewKey() => Convert.ToBase64String(RandomNumberGenerator.GetBytes(32));
}

/// <summary>What a connection needs to authenticate. Serialized and encrypted as a whole.</summary>
public sealed record Credentials(string? Username, string Secret);

/// <summary>
/// Encrypts connection credentials with AES-GCM. Decrypted values are used only inside the server, to call the
/// external system; they are never returned by a tool or written to a log.
/// </summary>
public sealed class CredentialProtector(IEncryptionKeyProvider keys)
{
    private const string Prefix = "v1:";
    private const int NonceSize = 12;
    private const int TagSize = 16;

    public bool IsConfigured => keys.GetKey() is not null;

    public string Protect(Credentials credentials)
    {
        var key = RequireKey();
        var plain = JsonSerializer.SerializeToUtf8Bytes(credentials);
        var nonce = RandomNumberGenerator.GetBytes(NonceSize);
        var cipher = new byte[plain.Length];
        var tag = new byte[TagSize];
        using (var aes = new AesGcm(key, TagSize))
            aes.Encrypt(nonce, plain, cipher, tag);
        CryptographicOperations.ZeroMemory(plain);
        return Prefix + Convert.ToBase64String([.. nonce, .. cipher, .. tag]);
    }

    public Credentials Unprotect(string protectedValue)
    {
        var key = RequireKey();
        if (!protectedValue.StartsWith(Prefix, StringComparison.Ordinal))
            throw new CredentialException("The stored credentials are not in a known format.");

        var data = Convert.FromBase64String(protectedValue[Prefix.Length..]);
        if (data.Length < NonceSize + TagSize)
            throw new CredentialException("The stored credentials are damaged.");
        var nonce = data.AsSpan(0, NonceSize);
        var cipher = data.AsSpan(NonceSize, data.Length - NonceSize - TagSize);
        var tag = data.AsSpan(data.Length - TagSize);
        var plain = new byte[cipher.Length];
        try
        {
            using var aes = new AesGcm(key, TagSize);
            aes.Decrypt(nonce, cipher, tag, plain);
            return JsonSerializer.Deserialize<Credentials>(plain)
                ?? throw new CredentialException("The stored credentials are empty.");
        }
        catch (AuthenticationTagMismatchException)
        {
            throw new CredentialException(
                $"The stored credentials cannot be decrypted. Was {EnvironmentKeyProvider.Variable} changed since the connection was added?");
        }
        finally
        {
            CryptographicOperations.ZeroMemory(plain);
        }
    }

    private byte[] RequireKey() => keys.GetKey() ?? throw new CredentialException(
        $"No encryption key. Set {EnvironmentKeyProvider.Variable} to a 32-byte base64 key; `fdd key` creates one.");
}

/// <summary>A problem with stored credentials. Its message never contains a secret.</summary>
public sealed class CredentialException(string message) : Exception(message);
