
namespace Passkeeper.Features.MFACodes.Services;

public class MFAService
{
    private readonly VaultDatabase _vault;
    private SQLiteAsyncConnection _database = null!;

    public MFAService(VaultDatabase vault)
    {
        _vault = vault;
    }

    private async Task InitializeAsync()
    {
        _database = await _vault.GetConnectionAsync();
    }

    public async Task<List<MFACodeDto>> GetListAsync()
    {
        await InitializeAsync();
        return await _database.Table<MFACodeDto>().ToListAsync();
    }

    public async Task<MFACodeDto?> GetAsync(int id)
    {
        await InitializeAsync();
        return await _database.Table<MFACodeDto>().Where(p => p.Id == id).FirstOrDefaultAsync();
    }

    public async Task<int> SaveAsync(MFACodeDto item)
    {
        await InitializeAsync();
        DateTime now = DateTime.UtcNow;
        if (item.CreatedAtUtc == default)
            item.CreatedAtUtc = now;
        item.UpdatedAtUtc = now;
        return await (item.Id == 0 ? _database.InsertAsync(item) : _database.UpdateAsync(item));
    }

    public async Task<int> DeleteAsync(MFACodeDto item)
    {
        await InitializeAsync();
        return await _database.DeleteAsync(item);
    }
}