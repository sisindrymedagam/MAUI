using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace Passkeeper.Security;

public sealed record BackupPassword(string Url, string Username, string Password, string? Note, string? Company, DateTime CreatedAtUtc, DateTime UpdatedAtUtc);

public sealed record BackupCode(string AccountName, string Issuer, string Secret, string Algorithm, int Digits, int Period, DateTime CreatedAtUtc, DateTime UpdatedAtUtc);

public sealed record BackupData(int Version, DateTime ExportedAtUtc, List<BackupPassword> Passwords, List<BackupCode> Codes);

public class BackupException(string message) : Exception(message);

/// <summary>
/// Portable encrypted backup: "PKBK1" | salt(16) | nonce(12) | AES-256-GCM ciphertext | tag(16).
/// The key comes from a user-chosen backup password (PBKDF2-SHA256), so the device DB key never leaves the device.
/// The header is authenticated as associated data.
/// </summary>
public static class BackupCrypto
{
    public const int MinPasswordLength = 10;
    private const int Iterations = 600_000;
    private static readonly byte[] Magic = "PKBK1"u8.ToArray();
    private const int SaltSize = 16, NonceSize = 12, TagSize = 16, KeySize = 32;

    public static byte[] Encrypt(BackupData data, string password)
    {
        if (password is null || password.Length < MinPasswordLength)
            throw new BackupException($"Backup password must be at least {MinPasswordLength} characters.");

        byte[] plaintext = JsonSerializer.SerializeToUtf8Bytes(data);
        byte[] salt = RandomNumberGenerator.GetBytes(SaltSize);
        byte[] nonce = RandomNumberGenerator.GetBytes(NonceSize);
        byte[] key = Rfc2898DeriveBytes.Pbkdf2(Encoding.UTF8.GetBytes(password), salt, Iterations, HashAlgorithmName.SHA256, KeySize);

        byte[] header = [.. Magic, .. salt, .. nonce];
        byte[] ciphertext = new byte[plaintext.Length];
        byte[] tag = new byte[TagSize];
        using (AesGcm aes = new(key, TagSize))
        {
            aes.Encrypt(nonce, plaintext, ciphertext, tag, header);
        }
        CryptographicOperations.ZeroMemory(key);
        CryptographicOperations.ZeroMemory(plaintext);
        return [.. header, .. ciphertext, .. tag];
    }

    public static BackupData Decrypt(byte[] file, string password)
    {
        int headerSize = Magic.Length + SaltSize + NonceSize;
        if (file.Length < headerSize + TagSize || !file.AsSpan(0, Magic.Length).SequenceEqual(Magic))
            throw new BackupException("This is not a Passkeeper backup file.");

        byte[] salt = file[Magic.Length..(Magic.Length + SaltSize)];
        byte[] nonce = file[(Magic.Length + SaltSize)..headerSize];
        byte[] ciphertext = file[headerSize..^TagSize];
        byte[] tag = file[^TagSize..];
        byte[] key = Rfc2898DeriveBytes.Pbkdf2(Encoding.UTF8.GetBytes(password ?? ""), salt, Iterations, HashAlgorithmName.SHA256, KeySize);
        byte[] plaintext = new byte[ciphertext.Length];
        try
        {
            using AesGcm aes = new(key, TagSize);
            aes.Decrypt(nonce, ciphertext, tag, plaintext, file[..headerSize]);
            BackupData? data = JsonSerializer.Deserialize<BackupData>(plaintext);
            if (data is null || data.Version != 1)
                throw new BackupException("Unsupported backup version.");
            return data with { Passwords = data.Passwords ?? [], Codes = data.Codes ?? [] };
        }
        catch (CryptographicException)
        {
            throw new BackupException("Wrong password, or the backup file is damaged.");
        }
        catch (JsonException)
        {
            throw new BackupException("The backup contents are unreadable.");
        }
        finally
        {
            CryptographicOperations.ZeroMemory(key);
            CryptographicOperations.ZeroMemory(plaintext);
        }
    }
}
