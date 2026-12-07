using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;
using Northgate.Policies.Api.Domain;
using Northgate.Policies.Api.Http.Errors;

namespace Northgate.Policies.Api.Infrastructure;

public sealed class AppDbContext(DbContextOptions<AppDbContext> options) : DbContext(options)
{
    public DbSet<BusinessType> BusinessTypes => Set<BusinessType>();
    public DbSet<Quote> Quotes => Set<Quote>();
    public DbSet<Policy> Policies => Set<Policy>();
    public DbSet<PolicyVersion> PolicyVersions => Set<PolicyVersion>();
    public DbSet<PremiumMovement> PremiumMovements => Set<PremiumMovement>();
    public DbSet<PolicyNumberCounter> PolicyNumberCounters => Set<PolicyNumberCounter>();

    protected override void ConfigureConventions(ModelConfigurationBuilder builder)
    {
        // Money as INTEGER cents: exact and summable in SQLite (design D2).
        builder.Properties<decimal>().HaveConversion<MoneyToCentsConverter>();
        // Timestamps are UTC; SQLite returns them without a kind (design D10).
        builder.Properties<DateTime>().HaveConversion<UtcDateTimeConverter>();
        builder.Properties<DateTime?>().HaveConversion<UtcDateTimeConverter>();
        // Enums as their Glossary names.
        builder.Properties<QuoteStatus>().HaveConversion<string>();
        builder.Properties<MovementType>().HaveConversion<string>();
    }

    protected override void OnModelCreating(ModelBuilder model)
    {
        model.Entity<BusinessType>(e =>
        {
            e.HasKey(b => b.Code);
            e.HasData(
                new BusinessType { Code = "Office", Name = "Office", RatePerThousand = 1.20m },
                new BusinessType { Code = "Retail shop", Name = "Retail shop", RatePerThousand = 2.10m },
                new BusinessType { Code = "Restaurant", Name = "Restaurant", RatePerThousand = 3.40m },
                new BusinessType { Code = "Workshop", Name = "Workshop", RatePerThousand = 4.50m });
        });

        model.Entity<Quote>(e =>
        {
            e.HasKey(q => q.Id);
            e.Property(q => q.BusinessName).HasMaxLength(200);
            e.HasOne<BusinessType>().WithMany().HasForeignKey(q => q.BusinessTypeCode);
            e.OwnsMany(q => q.ReviewReasons, r => r.ToJson());
        });

        model.Entity<Policy>(e =>
        {
            e.HasKey(p => p.Id);
            e.HasIndex(p => p.PolicyNumber).IsUnique();
            e.HasIndex(p => p.QuoteId).IsUnique();   // at most one policy per quote (R02-ISSUE-7)
            e.HasOne<Quote>().WithOne().HasForeignKey<Policy>(p => p.QuoteId);
            e.HasMany(p => p.Versions).WithOne().HasForeignKey(v => v.PolicyId);
            e.HasMany(p => p.Movements).WithOne().HasForeignKey(m => m.PolicyId);
        });

        model.Entity<PolicyVersion>(e =>
        {
            e.HasKey(v => v.Id);
            e.HasIndex(v => new { v.PolicyId, v.VersionNumber }).IsUnique();
        });

        model.Entity<PremiumMovement>(e =>
        {
            e.HasKey(m => m.Id);
            e.Property(m => m.Reason).HasMaxLength(500);
        });

        model.Entity<PolicyNumberCounter>(e =>
        {
            e.HasKey(c => c.Year);
            e.Property(c => c.Year).ValueGeneratedNever();
            e.Property(c => c.LastValue).IsConcurrencyToken();
        });
    }
}

public sealed class MoneyToCentsConverter() : ValueConverter<decimal, long>(v => Money.ToCents(v), v => Money.FromCents(v));

public sealed class UtcDateTimeConverter() : ValueConverter<DateTime, DateTime>(
    v => v.Kind == DateTimeKind.Utc ? v : v.ToUniversalTime(),
    v => DateTime.SpecifyKind(v, DateTimeKind.Utc));

/// <summary>Rejects any update or delete of a recorded movement or version before SQL is sent (NFR1-3).</summary>
public sealed class ImmutabilityInterceptor : SaveChangesInterceptor
{
    public override InterceptionResult<int> SavingChanges(DbContextEventData eventData, InterceptionResult<int> result)
    {
        Guard(eventData.Context);
        return base.SavingChanges(eventData, result);
    }

    public override ValueTask<InterceptionResult<int>> SavingChangesAsync(DbContextEventData eventData,
        InterceptionResult<int> result, CancellationToken cancellationToken = default)
    {
        Guard(eventData.Context);
        return base.SavingChangesAsync(eventData, result, cancellationToken);
    }

    private static void Guard(DbContext? context)
    {
        if (context is null) return;
        var tampered = context.ChangeTracker.Entries()
            .Any(e => e.Entity is PremiumMovement or PolicyVersion && e.State is EntityState.Modified or EntityState.Deleted);
        if (tampered)
            throw DomainException.For(ErrorCode.MOVEMENT_IMMUTABLE, "Recorded premium movements and versions cannot be changed.");
    }
}

/// <summary>Creates the schema and the immutability triggers (design D3).</summary>
public static class DatabaseInitializer
{
    private static readonly string[] Triggers =
    [
        "CREATE TRIGGER IF NOT EXISTS trg_premium_movements_no_update BEFORE UPDATE ON PremiumMovements BEGIN SELECT RAISE(ABORT, 'MOVEMENT_IMMUTABLE'); END;",
        "CREATE TRIGGER IF NOT EXISTS trg_premium_movements_no_delete BEFORE DELETE ON PremiumMovements BEGIN SELECT RAISE(ABORT, 'MOVEMENT_IMMUTABLE'); END;",
        "CREATE TRIGGER IF NOT EXISTS trg_policy_versions_no_update BEFORE UPDATE ON PolicyVersions BEGIN SELECT RAISE(ABORT, 'MOVEMENT_IMMUTABLE'); END;",
        "CREATE TRIGGER IF NOT EXISTS trg_policy_versions_no_delete BEFORE DELETE ON PolicyVersions BEGIN SELECT RAISE(ABORT, 'MOVEMENT_IMMUTABLE'); END;",
    ];

    public static void Initialize(AppDbContext db)
    {
        db.Database.EnsureCreated();
        foreach (var sql in Triggers) db.Database.ExecuteSqlRaw(sql);
    }
}

/// <summary>
/// Policy numbers NGC-YYYY-NNNNNN. The counter row is changed in the caller's transaction; its
/// concurrency token makes a racing writer fail instead of reusing a number.
/// </summary>
public static class PolicyNumberGenerator
{
    public static async Task<string> NextAsync(AppDbContext db, int year, CancellationToken ct = default)
    {
        var counter = await db.PolicyNumberCounters.FindAsync([year], ct);
        if (counter is null)
        {
            counter = new PolicyNumberCounter { Year = year, LastValue = 0 };
            db.PolicyNumberCounters.Add(counter);
        }
        counter.LastValue++;
        return $"NGC-{year}-{counter.LastValue:D6}";
    }
}
