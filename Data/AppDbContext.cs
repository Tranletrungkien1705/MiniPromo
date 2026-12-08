using Microsoft.EntityFrameworkCore;
using MiniPromo.Models;

namespace MiniPromo.Data;

public class AppDbContext : DbContext
{
    private readonly Guid _orgId;
    public AppDbContext(DbContextOptions<AppDbContext> options, ITenantContext tenant) : base(options) => _orgId = tenant.OrgId;

    public DbSet<Org> Orgs => Set<Org>();
    public DbSet<Campaign> Campaigns => Set<Campaign>();
    public DbSet<Prize> Prizes => Set<Prize>();
    public DbSet<Entry> Entries => Set<Entry>();
    public DbSet<VoucherBatch> VoucherBatches => Set<VoucherBatch>();
    public DbSet<Voucher> Vouchers => Set<Voucher>();
    public DbSet<AntiFraudRule> AntiFraudRules => Set<AntiFraudRule>();
    public DbSet<BlockedEntry> BlockedEntries => Set<BlockedEntry>();

    protected override void OnModelCreating(ModelBuilder b)
    {
        if (Database.IsNpgsql()) b.HasDefaultSchema("minipromo");
        b.Entity<Org>().HasIndex(x => x.ApiKey).IsUnique();
        b.Entity<Campaign>(e =>
        {
            e.HasIndex(x => x.Code).IsUnique();
            e.Property(x => x.BudgetCap).HasPrecision(18, 2);
            e.Property(x => x.BudgetUsed).HasPrecision(18, 2);
            e.Property(x => x.EstimatedGmv).HasPrecision(18, 2);
            e.Ignore(x => x.IsLiveNow);
            e.HasQueryFilter(x => x.OrgId == _orgId);
        });
        b.Entity<Prize>(e =>
        {
            e.Property(x => x.Value).HasPrecision(18, 2);
            e.Ignore(x => x.Remaining);
            e.HasOne(x => x.Campaign).WithMany(x => x.Prizes).HasForeignKey(x => x.CampaignId);
            e.HasQueryFilter(x => x.OrgId == _orgId);
        });
        b.Entity<Entry>(e =>
        {
            e.HasIndex(x => new { x.CampaignId, x.Code }).IsUnique();
            e.HasOne(x => x.Campaign).WithMany().HasForeignKey(x => x.CampaignId);
            e.HasOne(x => x.Prize).WithMany().HasForeignKey(x => x.PrizeId);
            e.HasQueryFilter(x => x.OrgId == _orgId);
        });
        b.Entity<VoucherBatch>(e =>
        {
            e.HasIndex(x => new { x.OrgId, x.BatchCode }).IsUnique();
            e.Property(x => x.DiscountValue).HasPrecision(18, 2);
            e.Property(x => x.DiscountPercent).HasPrecision(5, 2);
            e.Property(x => x.MaxDiscountAmount).HasPrecision(18, 2);
            e.Property(x => x.MinOrderAmount).HasPrecision(18, 2);
            e.HasOne(x => x.Campaign).WithMany().HasForeignKey(x => x.CampaignId);
            e.HasQueryFilter(x => x.OrgId == _orgId);
        });
        b.Entity<Voucher>(e =>
        {
            e.HasIndex(x => new { x.CampaignId, x.Code }).IsUnique();
            e.Property(x => x.DiscountValue).HasPrecision(18, 2);
            e.Property(x => x.DiscountPercent).HasPrecision(5, 2);
            e.Property(x => x.MaxDiscountAmount).HasPrecision(18, 2);
            e.Property(x => x.MinOrderAmount).HasPrecision(18, 2);
            e.Property(x => x.RedeemedOrderAmount).HasPrecision(18, 2);
            e.Property(x => x.ActualDiscountApplied).HasPrecision(18, 2);
            e.HasOne(x => x.Campaign).WithMany().HasForeignKey(x => x.CampaignId);
            e.HasOne(x => x.Batch).WithMany().HasForeignKey(x => x.BatchId);
            e.HasQueryFilter(x => x.OrgId == _orgId);
        });
        b.Entity<AntiFraudRule>(e =>
        {
            e.HasIndex(x => new { x.OrgId, x.RuleCode }).IsUnique();
            e.HasQueryFilter(x => x.OrgId == _orgId);
        });
        b.Entity<BlockedEntry>(e =>
        {
            e.Property(x => x.EstimatedSavedValue).HasPrecision(18, 2);
            e.HasQueryFilter(x => x.OrgId == _orgId);
        });
    }

    public override int SaveChanges() { StampOrg(); return base.SaveChanges(); }
    public override Task<int> SaveChangesAsync(CancellationToken ct = default) { StampOrg(); return base.SaveChangesAsync(ct); }
    private void StampOrg()
    {
        foreach (var e in ChangeTracker.Entries<IOrgOwned>())
            if (e.State == EntityState.Added && e.Entity.OrgId == Guid.Empty) e.Entity.OrgId = _orgId;
    }
}
