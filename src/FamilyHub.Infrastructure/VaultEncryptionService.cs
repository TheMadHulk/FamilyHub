using System.Security.Cryptography;
using System.Text;
using FamilyHub.Application.Options;
using Microsoft.Extensions.Options;

namespace FamilyHub.Infrastructure;

public interface IVaultEncryptionService
{
    string Encrypt(string plainText);
    string Decrypt(string cipherText);
    string Mask(string plainText);
}

public class VaultEncryptionService(IOptions<VaultOptions> options) : IVaultEncryptionService
{
    private byte[] GetKey()
    {
        var keyString = options.Value.EncryptionKey;
        if (string.IsNullOrWhiteSpace(keyString))
        {
            keyString = Convert.ToBase64String(SHA256.HashData(Encoding.UTF8.GetBytes("familyhub-dev-key-change-in-production")));
        }

        var key = Convert.FromBase64String(keyString);
        if (key.Length != 32)
            throw new InvalidOperationException("Vault encryption key must be 32 bytes (base64-encoded).");
        return key;
    }

    public string Encrypt(string plainText)
    {
        var key = GetKey();
        var nonce = RandomNumberGenerator.GetBytes(12);
        var plainBytes = Encoding.UTF8.GetBytes(plainText);
        var cipherBytes = new byte[plainBytes.Length];
        var tag = new byte[16];
        using var aes = new AesGcm(key, 16);
        aes.Encrypt(nonce, plainBytes, cipherBytes, tag);
        var combined = new byte[nonce.Length + tag.Length + cipherBytes.Length];
        Buffer.BlockCopy(nonce, 0, combined, 0, nonce.Length);
        Buffer.BlockCopy(tag, 0, combined, nonce.Length, tag.Length);
        Buffer.BlockCopy(cipherBytes, 0, combined, nonce.Length + tag.Length, cipherBytes.Length);
        return Convert.ToBase64String(combined);
    }

    public string Decrypt(string cipherText)
    {
        var key = GetKey();
        var combined = Convert.FromBase64String(cipherText);
        var nonce = combined[..12];
        var tag = combined[12..28];
        var cipherBytes = combined[28..];
        var plainBytes = new byte[cipherBytes.Length];
        using var aes = new AesGcm(key, 16);
        aes.Decrypt(nonce, cipherBytes, tag, plainBytes);
        return Encoding.UTF8.GetString(plainBytes);
    }

    public string Mask(string plainText)
    {
        if (plainText.Length <= 4)
            return new string('*', plainText.Length);
        return new string('*', plainText.Length - 4) + plainText[^4..];
    }
}
