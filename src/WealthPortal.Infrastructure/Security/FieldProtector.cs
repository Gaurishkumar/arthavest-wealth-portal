using System.ComponentModel.DataAnnotations;
using System.Security.Cryptography;
using System.Text;
using Microsoft.Extensions.Options;
using WealthPortal.Application.Abstractions;

namespace WealthPortal.Infrastructure.Security;

public sealed class FieldProtectionOptions
{
    public const string Section = "DataProtection";

    /// <summary>Base64, 32 bytes. AES-256 key for encrypted columns.</summary>
    [Required] public string EncryptionKey { get; set; } = "";

    /// <summary>Base64, at least 32 bytes. HMAC key for blind indexes. Different from the encryption key.</summary>
    [Required] public string HashKey { get; set; } = "";
}

/// <summary>
/// AES-256-GCM encryption for single columns. GCM also detects tampering: a modified value fails to decrypt.
/// Stored form: v1:base64(nonce + tag + ciphertext). The prefix leaves room for key rotation later.
/// </summary>
public sealed class FieldProtector : IFieldHasher
{
    private const string Prefix = "v1:";
    private const int NonceSize = 12;
    private const int TagSize = 16;
    private readonly byte[] _encryptionKey;
    private readonly byte[] _hashKey;

    public FieldProtector(IOptions<FieldProtectionOptions> options)
    {
        _encryptionKey = Decode(options.Value.EncryptionKey, "EncryptionKey");
        _hashKey = Decode(options.Value.HashKey, "HashKey");
        if (_encryptionKey.Length != 32)
            throw new InvalidOperationException("DataProtection:EncryptionKey must be exactly 32 bytes.");
    }

    public string Encrypt(string plain)
    {
        // A fresh random nonce every time: encrypting the same PAN twice gives different output.
        var nonce = RandomNumberGenerator.GetBytes(NonceSize);
        var data = Encoding.UTF8.GetBytes(plain);
        var cipher = new byte[data.Length];
        var tag = new byte[TagSize];
        using var aes = new AesGcm(_encryptionKey, TagSize);
        aes.Encrypt(nonce, data, cipher, tag);
        return Prefix + Convert.ToBase64String([.. nonce, .. tag, .. cipher]);
    }

    public string Decrypt(string stored)
    {
        if (!stored.StartsWith(Prefix, StringComparison.Ordinal))
            throw new CryptographicException("Unknown encryption format.");
        var bytes = Convert.FromBase64String(stored[Prefix.Length..]);
        var nonce = bytes.AsSpan(0, NonceSize);
        var tag = bytes.AsSpan(NonceSize, TagSize);
        var cipher = bytes.AsSpan(NonceSize + TagSize);
        var plain = new byte[cipher.Length];
        using var aes = new AesGcm(_encryptionKey, TagSize);
        aes.Decrypt(nonce, cipher, tag, plain);
        return Encoding.UTF8.GetString(plain);
    }

    /// <summary>Keyed, so somebody with only the database cannot try all possible PANs.</summary>
    public string Hash(string value) =>
        Convert.ToHexString(HMACSHA256.HashData(_hashKey, Encoding.UTF8.GetBytes(value)));

    private static byte[] Decode(string value, string name)
    {
        byte[] key;
        try
        {
            key = Convert.FromBase64String(value);
        }
        catch (FormatException)
        {
            throw new InvalidOperationException($"DataProtection:{name} must be base64. Run scripts/setup-dev.ps1.");
        }
        return key.Length >= 32 ? key : throw new InvalidOperationException($"DataProtection:{name} must be at least 32 bytes.");
    }
}
