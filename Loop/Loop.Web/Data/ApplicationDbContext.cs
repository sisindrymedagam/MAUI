using Loop.Web.Entities;
using Microsoft.EntityFrameworkCore;

namespace Loop.Web.Data;

public class ApplicationDbContext(DbContextOptions<ApplicationDbContext> options) : DbContext(options)
{
    public DbSet<User> Users { get; set; } = null!;
    public DbSet<Short> Shorts { get; set; } = null!;
    public DbSet<DeletedContent> DeletedContents { get; set; } = null!;
    public DbSet<Family> Families { get; set; } = null!;
    public DbSet<Device> Devices { get; set; } = null!;
    public DbSet<Child> Children { get; set; } = null!;
    public DbSet<ScreenLimit> ScreenLimits { get; set; } = null!;
    public DbSet<DailyUsage> DailyUsages { get; set; } = null!;
    public DbSet<LoopVideoChild> LoopVideoChildren { get; set; } = null!;
    public DbSet<Chapter> Chapters { get; set; } = null!;
    public DbSet<Lesson> Lessons { get; set; } = null!;
    public DbSet<LessonAge> LessonAges { get; set; } = null!;
    public DbSet<LessonStep> LessonSteps { get; set; } = null!;
    public DbSet<LessonProgress> LessonProgresses { get; set; } = null!;
    public DbSet<ChangeCounter> ChangeCounters { get; set; } = null!;
    public DbSet<HiddenLesson> HiddenLessons { get; set; } = null!;
    public DbSet<UploadSession> UploadSessions { get; set; } = null!;

    protected override void OnModelCreating(ModelBuilder b)
    {
        base.OnModelCreating(b);
        b.Entity<ChangeCounter>().Property(c => c.Id).ValueGeneratedNever();
        b.Entity<User>().HasIndex(u => u.Email).IsUnique();
        b.Entity<HiddenLesson>().HasIndex(h => new { h.FamilyId, h.LessonId }).IsUnique();
        b.Entity<Device>().HasIndex(d => d.RefreshTokenHash);
        b.Entity<Device>().HasIndex(d => d.PreviousRefreshTokenHash);
        b.Entity<Child>().HasIndex(c => c.FamilyId);
        b.Entity<ScreenLimit>().HasIndex(l => l.ChildId).IsUnique();
        b.Entity<DailyUsage>().HasIndex(u => new { u.ChildId, u.DeviceId, u.Date }).IsUnique();
        b.Entity<LessonProgress>().HasIndex(p => new { p.ChildId, p.LessonId }).IsUnique();
        b.Entity<Short>().HasIndex(s => s.ChangeNumber);
        b.Entity<Lesson>().HasIndex(s => s.ChangeNumber);
        b.Entity<Lesson>().HasIndex(l => l.PackKey);
        b.Entity<Chapter>().HasIndex(s => s.ChangeNumber);
        b.Entity<DeletedContent>().HasIndex(d => d.ChangeNumber);
    }

    // Every changed row that phones sync gets the next change number, so two changes in the same
    // instant can never be missed. The counter row has a concurrency check; a clash retries.
    public override async Task<int> SaveChangesAsync(bool acceptAllChangesOnSuccess, CancellationToken cancellationToken = default)
    {
        for (int attempt = 0; ; attempt++)
        {
            ChangeTracker.DetectChanges();
            List<Microsoft.EntityFrameworkCore.ChangeTracking.EntityEntry> numbered = ChangeTracker.Entries()
                .Where(e => e.State is EntityState.Added or EntityState.Modified && e.Entity is IChanged
                    || e.State == EntityState.Added && e.Entity is DeletedContent)
                .ToList();
            ChangeCounter? counter = null;
            if (numbered.Count > 0)
            {
                counter = await ChangeCounters.FirstOrDefaultAsync(c => c.Id == 1, cancellationToken);
                if (counter == null)
                {
                    counter = new ChangeCounter { Id = 1, Value = 0 };
                    ChangeCounters.Add(counter);
                }
                foreach (var e in numbered)
                {
                    long n = ++counter.Value;
                    if (e.Entity is IChanged c) c.ChangeNumber = n; else ((DeletedContent)e.Entity).ChangeNumber = n;
                }
            }
            try
            {
                return await base.SaveChangesAsync(acceptAllChangesOnSuccess, cancellationToken);
            }
            catch (DbUpdateConcurrencyException) when (counter != null && attempt < 4)
            {
                foreach (var entry in ChangeTracker.Entries<ChangeCounter>()) await entry.ReloadAsync(cancellationToken);
            }
        }
    }
}
