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
    public DbSet<PromotionRule> PromotionRules => Set<PromotionRule>();
    public DbSet<StackingMatrix> StackingMatrices => Set<StackingMatrix>();
    public DbSet<FlashSaleSlot> FlashSaleSlots => Set<FlashSaleSlot>();
    public DbSet<FlashSaleItem> FlashSaleItems => Set<FlashSaleItem>();
    public DbSet<StockReservation> StockReservations => Set<StockReservation>();
    public DbSet<Bundle> Bundles => Set<Bundle>();
    public DbSet<SerialBatch> SerialBatches => Set<SerialBatch>();
    public DbSet<SerialCode> SerialCodes => Set<SerialCode>();
    public DbSet<BudgetLedger> BudgetLedgers => Set<BudgetLedger>();
    public DbSet<TradeDeptFiling> TradeDeptFilings => Set<TradeDeptFiling>();
    public DbSet<ClaimFulfillment> ClaimFulfillments => Set<ClaimFulfillment>();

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
        b.Entity<PromotionRule>(e =>
        {
            e.HasIndex(x => new { x.OrgId, x.RuleCode }).IsUnique();
            e.Property(x => x.MinOrderAmount).HasPrecision(18, 2);
            e.Property(x => x.DiscountValue).HasPrecision(18, 2);
            e.Property(x => x.DiscountPercent).HasPrecision(5, 2);
            e.Property(x => x.MaxDiscountAmount).HasPrecision(18, 2);
            e.HasQueryFilter(x => x.OrgId == _orgId);
        });
        b.Entity<StackingMatrix>(e =>
        {
            e.HasIndex(x => new { x.OrgId, x.MatrixCode }).IsUnique();
            e.HasQueryFilter(x => x.OrgId == _orgId);
        });
        b.Entity<FlashSaleSlot>(e =>
        {
            e.HasIndex(x => new { x.OrgId, x.SlotCode }).IsUnique();
            e.HasQueryFilter(x => x.OrgId == _orgId);
        });
        b.Entity<FlashSaleItem>(e =>
        {
            e.Ignore(x => x.RemainingQty);
            e.Property(x => x.OriginalPrice).HasPrecision(18, 2);
            e.Property(x => x.FlashPrice).HasPrecision(18, 2);
            e.HasOne(x => x.Slot).WithMany(s => s.Items).HasForeignKey(x => x.SlotId);
            e.HasQueryFilter(x => x.OrgId == _orgId);
        });
        b.Entity<StockReservation>(e =>
        {
            e.HasIndex(x => new { x.OrgId, x.ReservationId }).IsUnique();
            e.Property(x => x.DiscountApplied).HasPrecision(18, 2);
            e.HasQueryFilter(x => x.OrgId == _orgId);
        });
        b.Entity<Bundle>(e =>
        {
            e.HasIndex(x => new { x.OrgId, x.BundleCode }).IsUnique();
            e.Property(x => x.RegularPriceTotal).HasPrecision(18, 2);
            e.Property(x => x.BundlePrice).HasPrecision(18, 2);
            e.HasQueryFilter(x => x.OrgId == _orgId);
        });
        b.Entity<SerialBatch>(e =>
        {
            e.HasIndex(x => new { x.OrgId, x.BatchCode }).IsUnique();
            e.HasQueryFilter(x => x.OrgId == _orgId);
        });
        b.Entity<SerialCode>(e =>
        {
            e.HasIndex(x => new { x.CampaignId, x.SerialNumber }).IsUnique();
            e.HasQueryFilter(x => x.OrgId == _orgId);
        });
        b.Entity<BudgetLedger>(e =>
        {
            e.Property(x => x.Amount).HasPrecision(18, 2);
            e.Property(x => x.BalanceAfter).HasPrecision(18, 2);
            e.HasQueryFilter(x => x.OrgId == _orgId);
        });
        b.Entity<TradeDeptFiling>(e =>
        {
            e.HasIndex(x => new { x.OrgId, x.FilingNo }).IsUnique();
            e.Property(x => x.TotalPrizeValue).HasPrecision(18, 2);
            e.Property(x => x.MaxDiscountPctApplied).HasPrecision(5, 2);
            e.Property(x => x.UnclaimedPrizeValue).HasPrecision(18, 2);
            e.Property(x => x.StateDutyPayable50Pct).HasPrecision(18, 2);
            e.HasQueryFilter(x => x.OrgId == _orgId);
        });
        b.Entity<ClaimFulfillment>(e =>
        {
            e.Property(x => x.PrizeValue).HasPrecision(18, 2);
            e.Property(x => x.PitTaxAmount).HasPrecision(18, 2);
            e.Property(x => x.NetPrizeValue).HasPrecision(18, 2);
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
