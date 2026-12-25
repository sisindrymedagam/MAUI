using Loop.Web.Entities;
using Microsoft.EntityFrameworkCore;

namespace Loop.Web.Data;

public class ApplicationDbContext(DbContextOptions<ApplicationDbContext> options) : DbContext(options)
{
    public DbSet<User> Users { get; set; } = null!;

    public DbSet<Short> Shorts { get; set; } = null!;

    public DbSet<DeletedContent> DeletedContents { get; set; } = null!;

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);
    }
}
