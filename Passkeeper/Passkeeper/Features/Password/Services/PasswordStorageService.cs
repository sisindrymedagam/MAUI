namespace Passkeeper.Features.Password.Services;

public class PasswordStorageService
{
    private readonly VaultDatabase _vault;
    private SQLiteAsyncConnection _database = null!;

    public PasswordStorageService(VaultDatabase vault)
    {
        _vault = vault;
    }

    private async Task InitializeAsync()
    {
        _database = await _vault.GetConnectionAsync();
    }

    public async Task<List<Models.PasswordDto>> GetListAsync()
    {
        await InitializeAsync();
        return await _database.Table<Models.PasswordDto>().ToListAsync();
    }

    public async Task<Models.PasswordDto?> GetAsync(int id)
    {
        await InitializeAsync();
        return await _database.Table<Models.PasswordDto>().Where(p => p.Id == id).FirstOrDefaultAsync();
    }

    public async Task<int> SaveAsync(Models.PasswordDto item)
    {
        await InitializeAsync();
        DateTime now = DateTime.UtcNow;
        if (item.CreatedAtUtc == default)
            item.CreatedAtUtc = now;
        item.UpdatedAtUtc = now;
        return await (item.Id == 0 ? _database.InsertAsync(item) : _database.UpdateAsync(item));
    }

    public async Task<int> DeleteAsync(Models.PasswordDto item)
    {
        await InitializeAsync();
        return await _database.DeleteAsync(item);
    }
}