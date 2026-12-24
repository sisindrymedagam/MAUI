using CommunityToolkit.Maui.Storage;
using Passkeeper.Features.MFACodes.Services;
using Passkeeper.Features.Password.Services;
using Passkeeper.Security;

namespace Passkeeper.Services;

public sealed record RestoreResult(int PasswordsAdded, int PasswordsSkipped, int CodesAdded, int CodesSkipped);

/// <summary>Exports the vault to an encrypted file and merges one back in (existing entries are never overwritten).</summary>
public sealed class BackupService(PasswordStorageService passwords, MFAService codes)
{
    public const string FileExtension = ".pkbk";

    /// <returns>True when the user saved the file; false if they cancelled the save dialog.</returns>
    public async Task<bool> ExportAsync(string backupPassword)
    {
        List<PasswordDto> pw = await passwords.GetListAsync();
        List<MFACodeDto> mfa = await codes.GetListAsync();

        BackupData data = new(1, DateTime.UtcNow,
            [.. pw.Select(p => new BackupPassword(p.Url, p.Username, p.Password, p.Note, p.Company, p.CreatedAtUtc, p.UpdatedAtUtc))],
            [.. mfa.Select(c => new BackupCode(c.AccountName, c.Issuer, c.AccountSecret, c.Algorithm, c.Digits, c.Period, c.CreatedAtUtc, c.UpdatedAtUtc))]);

        byte[] file = BackupCrypto.Encrypt(data, backupPassword);
        using MemoryStream stream = new(file);
        FileSaverResult result = await FileSaver.Default.SaveAsync($"passkeeper-{DateTime.Now:yyyyMMdd-HHmm}{FileExtension}", stream);
        return result.IsSuccessful;
    }

    public async Task<RestoreResult> RestoreAsync(byte[] file, string backupPassword)
    {
        return await MergeAsync(BackupCrypto.Decrypt(file, backupPassword));
    }

    /// <summary>Imports a Chrome/Bitwarden CSV export. The CSV is plaintext: the caller should warn the user to delete it afterwards.</summary>
    public async Task<RestoreResult> ImportCsvAsync(string csv)
    {
        CsvImportResult parsed = CsvImporter.Parse(csv);
        return await MergeAsync(new BackupData(1, DateTime.UtcNow, parsed.Passwords, parsed.Codes));
    }

    private async Task<RestoreResult> MergeAsync(BackupData data)
    {
        List<PasswordDto> existingPw = await passwords.GetListAsync();
        HashSet<string> pwKeys = existingPw.Select(p => PasswordKey(p.Url, p.Username)).ToHashSet();
        int pwAdded = 0, pwSkipped = 0;
        foreach (BackupPassword p in data.Passwords)
        {
            if (!pwKeys.Add(PasswordKey(p.Url, p.Username)))
            {
                pwSkipped++;
                continue;
            }
            await passwords.SaveAsync(new PasswordDto
            {
                Url = p.Url, Username = p.Username, Password = p.Password, Note = p.Note, Company = p.Company,
                CreatedAtUtc = p.CreatedAtUtc, UpdatedAtUtc = p.UpdatedAtUtc
            });
            pwAdded++;
        }

        HashSet<string> codeKeys = (await codes.GetListAsync()).Select(c => Totp.NormalizeSecret(c.AccountSecret)).ToHashSet();
        int codeAdded = 0, codeSkipped = 0;
        foreach (BackupCode c in data.Codes)
        {
            if (!codeKeys.Add(Totp.NormalizeSecret(c.Secret)))
            {
                codeSkipped++;
                continue;
            }
            await codes.SaveAsync(new MFACodeDto
            {
                AccountName = c.AccountName, Issuer = c.Issuer, AccountSecret = c.Secret, Algorithm = c.Algorithm,
                Digits = c.Digits, Period = c.Period, CreatedAtUtc = c.CreatedAtUtc, UpdatedAtUtc = c.UpdatedAtUtc
            });
            codeAdded++;
        }

        return new RestoreResult(pwAdded, pwSkipped, codeAdded, codeSkipped);
    }

    private static string PasswordKey(string url, string username) =>
        $"{url.Trim().ToLowerInvariant()}\n{username.Trim().ToLowerInvariant()}";
}
