using Loop.MAUI.Models;
using SQLite;

namespace Loop.MAUI.Services;
public class ShortsDatabase
{
    private SQLiteAsyncConnection? database;
    private readonly SemaphoreSlim _initLock = new(1, 1);

    private async Task Init()
    {
        if (database is not null)
            return;

        await _initLock.WaitAsync();
        try
        {
            if (database is not null)
                return;

            SQLiteAsyncConnection conn = new(Constants.DatabasePath, Constants.Flags);
            await conn.CreateTableAsync<ShortsListDto>();
            database = conn;
        }
        finally
        {
            _initLock.Release();
        }
    }

    // Save or update shorts
    public async Task SaveShortsAsync(IEnumerable<ShortsListDto> shorts, bool force = false)
    {
        await Init();

        if (force)
            await database!.DeleteAllAsync<ShortsListDto>();

        await database!.RunInTransactionAsync(conn =>
        {
            foreach (ShortsListDto s in shorts)
                conn.InsertOrReplace(s);
        });
    }

    // Delete shorts by id
    public async Task DeleteShortsAsync(IEnumerable<int> ids)
    {
        await Init();
        await database!.RunInTransactionAsync(conn =>
        {
            foreach (int id in ids)
                conn.Delete<ShortsListDto>(id);
        });
    }

    // Get all shorts
    public async Task<List<ShortsListDto>> GetShortsAsync()
    {
        await Init();
        return await database!.Table<ShortsListDto>().OrderByDescending(s => s.Id).ToListAsync();
    }

    // Count shorts
    public async Task<int> GetShortsCountAsync()
    {
        await Init();
        return await database!.Table<ShortsListDto>().CountAsync();
    }

    // Delete all shorts
    public async Task DeleteAllShortsAsync()
    {
        await Init();
        await database!.DeleteAllAsync<ShortsListDto>();
    }
}