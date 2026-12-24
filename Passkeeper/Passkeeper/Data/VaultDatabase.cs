using System.Security.Cryptography;

namespace Passkeeper.Data;

/// <summary>
/// Owns the single SQLCipher-encrypted connection to the vault. The 256-bit key is random,
/// generated on first run and kept in SecureStorage (Android Keystore). It is never derived from the PIN.
/// </summary>
public sealed class VaultDatabase
{
    private const string KeyName = "vault_db_key";
    private readonly SemaphoreSlim _gate = new(1, 1);
    private SQLiteAsyncConnection? _connection;

    public async Task<SQLiteAsyncConnection> GetConnectionAsync()
    {
        if (_connection is not null)
            return _connection;

        await _gate.WaitAsync();
        try
        {
            if (_connection is not null)
                return _connection;

            string key = await GetOrCreateKeyAsync();
            await MigratePlaintextDatabaseIfNeededAsync(key);

            SQLiteAsyncConnection connection = Open(key);
            await connection.CreateTableAsync<PasswordDto>();
            await connection.CreateTableAsync<MFACodeDto>();
            _connection = connection;
            return connection;
        }
        finally
        {
            _gate.Release();
        }
    }

    /// <summary>Closes the connection, deletes the database file and the key. Used by "Clear all data".</summary>
    public async Task DestroyAsync()
    {
        await _gate.WaitAsync();
        try
        {
            if (_connection is not null)
            {
                await _connection.CloseAsync();
                _connection = null;
            }

            SQLiteAsyncConnection.ResetPool();
            foreach (string suffix in new[] { "", "-wal", "-shm", "-journal" })
            {
                string path = Constants.DatabasePath + suffix;
                if (File.Exists(path))
                    File.Delete(path);
            }

            SecureStorage.Remove(KeyName);
        }
        finally
        {
            _gate.Release();
        }
    }

    private static SQLiteAsyncConnection Open(string key) =>
        new(new SQLiteConnectionString(Constants.DatabasePath, Constants.Flags, storeDateTimeAsTicks: true, key: key));

    private static async Task<string> GetOrCreateKeyAsync()
    {
        string? key = await SecureStorage.GetAsync(KeyName);
        if (!string.IsNullOrEmpty(key))
            return key;

        key = Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
        await SecureStorage.SetAsync(KeyName, key);
        return key;
    }

    /// <summary>Older builds stored the vault as an unencrypted SQLite file; re-create it encrypted.</summary>
    private static async Task MigratePlaintextDatabaseIfNeededAsync(string key)
    {
        string path = Constants.DatabasePath;
        if (!File.Exists(path) || new FileInfo(path).Length == 0)
            return;

        // SQLite files start with this 16-byte magic header only when they are NOT encrypted.
        byte[] header = new byte[16];
        await using (FileStream fs = File.OpenRead(path))
        {
            if (await fs.ReadAsync(header) < 16)
                return;
        }
        if (!System.Text.Encoding.ASCII.GetString(header).StartsWith("SQLite format 3", StringComparison.Ordinal))
            return;

        List<PasswordDto> passwords;
        List<MFACodeDto> codes;
        SQLiteAsyncConnection plain = new(new SQLiteConnectionString(path, Constants.Flags, storeDateTimeAsTicks: true));
        try
        {
            passwords = await plain.Table<PasswordDto>().ToListAsync();
            codes = await plain.Table<MFACodeDto>().ToListAsync();
        }
        catch (SQLiteException)
        {
            passwords = [];
            codes = [];
        }
        await plain.CloseAsync();
        SQLiteAsyncConnection.ResetPool();

        string temp = path + ".enc";
        if (File.Exists(temp))
            File.Delete(temp);

        SQLiteAsyncConnection encrypted = new(new SQLiteConnectionString(temp, Constants.Flags, storeDateTimeAsTicks: true, key: key));
        await encrypted.CreateTableAsync<PasswordDto>();
        await encrypted.CreateTableAsync<MFACodeDto>();
        await encrypted.InsertAllAsync(passwords);
        await encrypted.InsertAllAsync(codes);
        await encrypted.CloseAsync();
        SQLiteAsyncConnection.ResetPool();

        // Only replace the plaintext file once the encrypted copy is fully written.
        File.Move(temp, path, overwrite: true);
    }
}
