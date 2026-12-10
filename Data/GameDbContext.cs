using Microsoft.EntityFrameworkCore;
using VanDao.Game;

namespace VanDao.Data;

public class GameDbContext(DbContextOptions<GameDbContext> options) : DbContext(options)
{
    public Guid? RequestOwnerId { get; set; }
    /// <summary>Nhân vật request này lấy qua cache RAM (PlayerCache): OnlineBoundary bỏ chúng khỏi cache nếu transaction không commit.</summary>
    public HashSet<Guid> TouchedPlayers { get; } = new();
    /// <summary>Server online: số lệnh SQL / lần mở kết nối của request (header Server-Timing). Null ở bản offline.</summary>
    public VanDao.Online.DbTiming? Timing { get; set; }
    public DbSet<OnlineRequest> OnlineRequests => Set<OnlineRequest>();
    public DbSet<Pet> Pets => Set<Pet>();
    public DbSet<Player> Players => Set<Player>();
    public DbSet<InventoryItem> Inventory => Set<InventoryItem>();
    public DbSet<LogEntry> Logs => Set<LogEntry>();
    public DbSet<EquippedItem> Equipment => Set<EquippedItem>();
    public DbSet<LeaderboardEntry> LeaderboardEntries => Set<LeaderboardEntry>();
    public DbSet<MarketListing> MarketListings => Set<MarketListing>();
    public DbSet<ArenaRank> ArenaRanks => Set<ArenaRank>();
    public DbSet<ArenaFight> ArenaFights => Set<ArenaFight>();
    public DbSet<DonateCode> DonateCodes => Set<DonateCode>();
    public DbSet<ChatMessage> ChatMessages => Set<ChatMessage>();
    public DbSet<Sect> Sects => Set<Sect>();
    public DbSet<SectMember> SectMembers => Set<SectMember>();
    public DbSet<SectApplication> SectApplications => Set<SectApplication>();
    public DbSet<SectBoss> SectBosses => Set<SectBoss>();
    public DbSet<SectBossHit> SectBossHits => Set<SectBossHit>();

    /// <summary>Sau mỗi lần lưu: ghi Id nhật ký lớn nhất vào Meta (SaveGuard). Bản game cũ ghi nhật ký mà không cập nhật mốc này
    /// → lần mở sau bản mới phát hiện được (SaveGuard.Check đánh dấu nhân vật).</summary>
    public override async Task<int> SaveChangesAsync(CancellationToken ct = default)
    {
        if (RequestOwnerId is { } owner)
            foreach (var entry in ChangeTracker.Entries<Player>()) {
                if (entry.State == EntityState.Added) entry.Entity.OwnerId = owner;
                else if ((entry.State is EntityState.Modified or EntityState.Deleted)
                    && entry.Entity.OwnerId != owner) throw new InvalidOperationException("Player ownership mismatch.");
                if (entry.State == EntityState.Modified && entry.Property(p => p.OwnerId).IsModified
                    && entry.Property(p => p.OwnerId).OriginalValue != owner)
                    throw new InvalidOperationException("Player ownership cannot be changed.");
            }
        TouchCachedPlayers();
        var n = await base.SaveChangesAsync(ct);
        if (!Database.IsSqlite()) return n;
        try { await Database.ExecuteSqlRawAsync("""INSERT INTO "Meta" ("Key", "Value") SELECT 'log_mark', CAST(COALESCE(MAX("Id"), 0) AS TEXT) FROM "Logs" WHERE 1 ON CONFLICT("Key") DO UPDATE SET "Value" = excluded."Value";""", ct); }
        catch (Exception) { }   // chưa có bảng Meta (công cụ / test): bỏ qua
        return n;
    }

    /// <summary>Cây nhân vật lấy từ cache: chỉ đổi dòng con (túi đồ, trang bị, linh thú, nhật ký) thì vẫn UPDATE dòng Player,
    /// để điều kiện xmin kiểm tra cả cây chứ không chỉ khi các cột của Player đổi.</summary>
    private void TouchCachedPlayers()
    {
        if (TouchedPlayers.Count == 0) return;
        ChangeTracker.DetectChanges();
        var dirty = ChangeTracker.Entries().Where(e => e.State is EntityState.Added or EntityState.Modified or EntityState.Deleted)
            .Select(e => e.Entity switch {
                InventoryItem i => i.PlayerId, EquippedItem q => q.PlayerId, Pet x => x.PlayerId, LogEntry l => l.PlayerId, _ => Guid.Empty })
            .Where(id => id != Guid.Empty && TouchedPlayers.Contains(id)).ToHashSet();
        foreach (var entry in ChangeTracker.Entries<Player>())
            if (entry.State == EntityState.Unchanged && dirty.Contains(entry.Entity.Id))
                entry.Property(p => p.LastTickAt).IsModified = true;
    }

    protected override void OnModelCreating(ModelBuilder b)
    {
        if (Database.ProviderName?.Contains("Npgsql") == true) b.HasDefaultSchema("game");
        b.Entity<OnlineRequest>(e => {
            e.HasKey(r => new { r.OwnerId, r.RequestId });
            e.HasIndex(r => new { r.OwnerId, r.CreatedAt });
            e.Property(r => r.Fingerprint).HasMaxLength(64);
        });
        b.Entity<Player>(e =>
        {
            e.HasKey(p => p.Id);
            e.HasIndex(p => p.OwnerId).IsUnique().HasFilter("\"OwnerId\" IS NOT NULL");
            e.HasQueryFilter(p => RequestOwnerId == null || p.OwnerId == RequestOwnerId);
            e.HasMany(p => p.Pets).WithOne().HasForeignKey(p => p.PlayerId).OnDelete(DeleteBehavior.Cascade);
            e.Property(p => p.Name).HasMaxLength(64);
            if (Database.ProviderName?.Contains("Npgsql") == true) e.Property(p => p.OwnerId).IsRequired();
            // PostgreSQL: uint + IsRowVersion = cột hệ thống xmin (không tạo cột thật); SQLite offline không dùng
            if (Database.ProviderName?.Contains("Npgsql") == true) e.Property(p => p.Version).IsRowVersion();
            else e.Ignore(p => p.Version);
            e.HasMany(p => p.Inventory).WithOne().HasForeignKey(i => i.PlayerId).OnDelete(DeleteBehavior.Cascade);
            e.HasMany(p => p.Logs).WithOne().HasForeignKey(l => l.PlayerId).OnDelete(DeleteBehavior.Cascade);
            e.HasMany(p => p.Equipment).WithOne().HasForeignKey(q => q.PlayerId).OnDelete(DeleteBehavior.Cascade);
        });

        b.Entity<InventoryItem>(e =>
        {
            e.HasKey(i => new { i.PlayerId, i.ItemId });
            e.Property(i => i.ItemId).HasMaxLength(40);
        });

        b.Entity<EquippedItem>(e =>
        {
            e.HasKey(q => new { q.PlayerId, q.Slot });
            e.Property(q => q.Slot).HasMaxLength(20);
            e.Property(q => q.ItemId).HasMaxLength(40);
        });

        b.Entity<LogEntry>(e =>
        {
            e.HasKey(l => l.Id);
            e.HasIndex(l => new { l.PlayerId, l.Id });
            e.Property(l => l.Text).HasMaxLength(LogEntry.TextMax);
            e.Property(l => l.Kind).HasMaxLength(10);
        });

        b.Entity<LeaderboardEntry>(e =>
        {
            e.HasKey(l => l.PlayerId);
            e.HasOne<Player>().WithOne().HasForeignKey<LeaderboardEntry>(l => l.PlayerId).OnDelete(DeleteBehavior.Cascade);
            e.Property(l => l.Name).HasMaxLength(64);
            e.Property(l => l.RealmName).HasMaxLength(64);
            e.Property(l => l.StageName).HasMaxLength(64);
        });

        b.Entity<MarketListing>(e =>
        {
            e.HasKey(l => l.Id);
            e.HasOne<Player>().WithMany().HasForeignKey(l => l.SellerId).OnDelete(DeleteBehavior.Cascade);
            e.Property(l => l.SellerName).HasMaxLength(64);
            e.Property(l => l.BuyerName).HasMaxLength(64);
            e.Property(l => l.ItemId).HasMaxLength(40);
            e.Property(l => l.Currency).HasMaxLength(40).HasDefaultValue("linh_thach");
            e.Property(l => l.Status).HasMaxLength(10);
            e.HasIndex(l => new { l.Status, l.CreatedAt });
            e.HasIndex(l => new { l.SellerId, l.Status });
            e.HasIndex(l => new { l.BuyerId, l.ClosedAt });
        });

        b.Entity<ChatMessage>(e =>
        {
            e.HasKey(m => m.Id);
            e.HasOne<Player>().WithMany().HasForeignKey(m => m.PlayerId).OnDelete(DeleteBehavior.Cascade);
            e.Property(m => m.Kind).HasMaxLength(10);
            e.Property(m => m.Name).HasMaxLength(64);
            e.Property(m => m.Text).HasMaxLength(ChatRules.SystemMaxLen);
            e.HasIndex(m => m.At);
            e.HasIndex(m => new { m.PlayerId, m.At });
            e.HasIndex(m => new { m.SectId, m.Id });
            e.HasOne<Sect>().WithMany().HasForeignKey(m => m.SectId).OnDelete(DeleteBehavior.Cascade);
        });

        b.Entity<Sect>(e =>
        {
            e.HasKey(s => s.Id);
            e.Property(s => s.Name).HasMaxLength(32);
            e.Property(s => s.NameKey).HasMaxLength(32);
            e.HasIndex(s => s.NameKey).IsUnique();
            e.Property(s => s.Notice).HasMaxLength(SectData.NoticeMax);
            e.Property(s => s.BuffDay).HasMaxLength(10);
        });

        b.Entity<SectMember>(e =>
        {
            e.HasKey(m => m.PlayerId);
            e.HasOne<Player>().WithOne().HasForeignKey<SectMember>(m => m.PlayerId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne<Sect>().WithMany().HasForeignKey(m => m.SectId).OnDelete(DeleteBehavior.SetNull);
            e.Property(m => m.Role).HasMaxLength(10);
            e.Property(m => m.CheckinDay).HasMaxLength(10);
            e.Property(m => m.DonateDay).HasMaxLength(10);
            e.Property(m => m.ShopWeek).HasMaxLength(10);
            e.Property(m => m.ShopBought).HasMaxLength(400);
            e.HasIndex(m => m.SectId);
        });

        b.Entity<SectApplication>(e =>
        {
            e.HasKey(a => a.Id);
            e.HasOne<Sect>().WithMany().HasForeignKey(a => a.SectId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne<Player>().WithMany().HasForeignKey(a => a.PlayerId).OnDelete(DeleteBehavior.Cascade);
            e.HasIndex(a => new { a.SectId, a.PlayerId }).IsUnique();
            e.HasIndex(a => a.PlayerId);
        });

        b.Entity<SectBoss>(e =>
        {
            e.HasKey(x => new { x.SectId, x.Day });
            e.Property(x => x.Day).HasMaxLength(10);
            e.Property(x => x.BossId).HasMaxLength(40);
            e.HasOne<Sect>().WithMany().HasForeignKey(x => x.SectId).OnDelete(DeleteBehavior.Cascade);
        });

        b.Entity<SectBossHit>(e =>
        {
            e.HasKey(x => new { x.SectId, x.Day, x.PlayerId });
            e.Property(x => x.Day).HasMaxLength(10);
            e.HasOne<Sect>().WithMany().HasForeignKey(x => x.SectId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne<Player>().WithMany().HasForeignKey(x => x.PlayerId).OnDelete(DeleteBehavior.Cascade);
            e.HasIndex(x => x.PlayerId);
        });

        b.Entity<ArenaRank>(e =>
        {
            e.HasKey(a => a.PlayerId);
            e.HasOne<Player>().WithOne().HasForeignKey<ArenaRank>(a => a.PlayerId).OnDelete(DeleteBehavior.Cascade);
            e.HasIndex(a => a.Pos).IsUnique();
        });

        b.Entity<ArenaFight>(e =>
        {
            e.HasKey(f => f.Id);
            e.Property(f => f.AttackerName).HasMaxLength(64);
            e.Property(f => f.DefenderName).HasMaxLength(64);
            e.Property(f => f.Status).HasMaxLength(10);
            e.HasIndex(f => new { f.AttackerId, f.CreatedAt });
            e.HasIndex(f => new { f.DefenderId, f.CreatedAt });
        });
        b.Entity<DonateCode>(e =>
        {
            e.HasKey(c => c.Code);
            e.Property(c => c.Code).HasMaxLength(20);
            e.Property(c => c.Note).HasMaxLength(100);
            e.HasIndex(c => c.CreatedAt);
        });
        if (Database.ProviderName?.Contains("Npgsql") == true) {
            var utc = new Microsoft.EntityFrameworkCore.Storage.ValueConversion.ValueConverter<DateTime, DateTime>(
                v => DateTime.SpecifyKind(v, DateTimeKind.Utc), v => DateTime.SpecifyKind(v, DateTimeKind.Utc));
            foreach (var property in b.Model.GetEntityTypes().SelectMany(e => e.GetProperties()).Where(p => p.ClrType == typeof(DateTime)))
                property.SetValueConverter(utc);
        }
    }
}

public static class SchemaUpgrade
{
    /// <summary>
    /// EnsureCreated không sửa DB đã có, nên tự thêm cột/bảng mới cho file vandao.db của bản cũ.
    /// </summary>
    public static void Apply(GameDbContext db)
    {
        var conn = db.Database.GetDbConnection();
        conn.Open();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = "SELECT COUNT(*) FROM pragma_table_info('Players') WHERE name = 'AutoExplore'";
        if (Convert.ToInt64(cmd.ExecuteScalar()) == 0)
        {
            cmd.CommandText = "ALTER TABLE \"Players\" ADD COLUMN \"AutoExplore\" INTEGER NOT NULL DEFAULT 1";
            cmd.ExecuteNonQuery();
        }
        // Nhiệm vụ tân thủ: lần đầu thêm cột thì người đã Trúc Cơ trở lên coi như xong chuỗi (không nhận quà tân thủ).
        cmd.CommandText = "SELECT COUNT(*) FROM pragma_table_info('Players') WHERE name = 'NewbieQuestStep'";
        if (Convert.ToInt64(cmd.ExecuteScalar()) == 0)
        {
            cmd.CommandText = "ALTER TABLE \"Players\" ADD COLUMN \"NewbieQuestStep\" INTEGER NOT NULL DEFAULT 0";
            cmd.ExecuteNonQuery();
            cmd.CommandText = "UPDATE \"Players\" SET \"NewbieQuestStep\" = 14 WHERE \"Realm\" >= 1";
            cmd.ExecuteNonQuery();
        }
        // cột luyện đan / luyện thể thêm sau
        foreach (var (col, def) in new[]
        {
            ("OwnerId", "TEXT NULL"), ("LastChannelAt", "TEXT NOT NULL DEFAULT '0001-01-01 00:00:00'"),
            ("StarterChosen", "INTEGER NOT NULL DEFAULT 1"),
            ("Hatch", "TEXT NOT NULL DEFAULT ''"),
            ("AlchemyExp", "INTEGER NOT NULL DEFAULT 0"), ("RefineRecipe", "INTEGER NOT NULL DEFAULT -1"),
            ("RefineStartAt", "TEXT NOT NULL DEFAULT '2000-01-01 00:00:00'"), ("RefineEndAt", "TEXT NOT NULL DEFAULT '2000-01-01 00:00:00'"),
            ("RefineLeft", "INTEGER NOT NULL DEFAULT 0"), ("RefineCatalyst", "INTEGER NOT NULL DEFAULT 0"),
            ("LastRefine", "TEXT NOT NULL DEFAULT ''"), ("LastRefineAt", "TEXT NOT NULL DEFAULT '0001-01-01 00:00:00'"),
            ("BodyHp", "INTEGER NOT NULL DEFAULT 0"), ("BodyDef", "INTEGER NOT NULL DEFAULT 0"),
            ("Area", "INTEGER NOT NULL DEFAULT 1"), ("AreaMax", "INTEGER NOT NULL DEFAULT 1"),
            ("Skills", "TEXT NOT NULL DEFAULT ''"), ("BossKills", "INTEGER NOT NULL DEFAULT 0"), ("SkillSlots", "TEXT NOT NULL DEFAULT ''"),
            ("LearnedManuals", "TEXT NOT NULL DEFAULT ''"), ("ManualVersion", "INTEGER NOT NULL DEFAULT 0"), ("ActiveManual", "TEXT NOT NULL DEFAULT ''"), ("ManualProgress", "TEXT NOT NULL DEFAULT ''"),
            ("BreakCooldownUntil", "TEXT NOT NULL DEFAULT '0001-01-01 00:00:00'"), ("DebuffUntil", "TEXT NOT NULL DEFAULT '0001-01-01 00:00:00'"),
            ("PillBonus", "REAL NOT NULL DEFAULT 0"), ("Skin", "TEXT NOT NULL DEFAULT ''"), ("SkinsUnlocked", "TEXT NOT NULL DEFAULT ''"),
            ("Gender", "TEXT NOT NULL DEFAULT 'male'"),
            ("Admin", "TEXT NOT NULL DEFAULT ''"), ("AdminPoints", "INTEGER NOT NULL DEFAULT 0"),
            ("ElixirPoints", "INTEGER NOT NULL DEFAULT 0"),
            ("MapRealm", "INTEGER NOT NULL DEFAULT -1"), ("Redeemed", "TEXT NOT NULL DEFAULT ''"), ("SpinHistory", "TEXT NOT NULL DEFAULT ''"),
            ("SpinDay", "TEXT NOT NULL DEFAULT ''"), ("SpinDailyUsed", "INTEGER NOT NULL DEFAULT 0"),
            ("PetSpinDay", "TEXT NOT NULL DEFAULT ''"), ("PetSpinDailyUsed", "INTEGER NOT NULL DEFAULT 0"),
            ("LoginDay", "TEXT NOT NULL DEFAULT ''"), ("LoginStep", "INTEGER NOT NULL DEFAULT 0"),
            ("SwarmDay", "TEXT NOT NULL DEFAULT ''"), ("SwarmClaims", "INTEGER NOT NULL DEFAULT 0"), ("SwarmEntries", "INTEGER NOT NULL DEFAULT 0"),
            ("VipStoneDay", "TEXT NOT NULL DEFAULT ''"), ("VipStoneCount", "INTEGER NOT NULL DEFAULT 0"),
            ("ShopDay", "TEXT NOT NULL DEFAULT ''"), ("ShopBought", "TEXT NOT NULL DEFAULT ''"),
            ("SpinPityUsed", "INTEGER NOT NULL DEFAULT 0"), ("PetSpinPityUsed", "INTEGER NOT NULL DEFAULT 0"),
            ("Chapter", "INTEGER NOT NULL DEFAULT 0"), ("ChapterMax", "INTEGER NOT NULL DEFAULT 0"), ("MapVer", "INTEGER NOT NULL DEFAULT 0"),
            ("Diff", "INTEGER NOT NULL DEFAULT 0"), ("DiffProg", "TEXT NOT NULL DEFAULT ''"), ("Cleared", "TEXT NOT NULL DEFAULT ''"),
            ("EventKey", "TEXT NOT NULL DEFAULT ''"), ("EventPoints", "INTEGER NOT NULL DEFAULT 0"), ("EventClaimed", "TEXT NOT NULL DEFAULT ''"),
            ("KyDuyenKey", "TEXT NOT NULL DEFAULT ''"), ("ThienThu", "TEXT NOT NULL DEFAULT ''"), ("DaoTam", "INTEGER NOT NULL DEFAULT 0"),
            ("LbSecret", "TEXT NOT NULL DEFAULT ''"), ("Tainted", "INTEGER NOT NULL DEFAULT 0"), ("Flagged", "INTEGER NOT NULL DEFAULT 0"),
            ("GemVault", "TEXT NOT NULL DEFAULT ''"), ("GemSlots", "TEXT NOT NULL DEFAULT ''"),
            ("ForgeLevels", "TEXT NOT NULL DEFAULT ''"), ("ForgeState", "TEXT NOT NULL DEFAULT ''"), ("BiCanhState", "TEXT NOT NULL DEFAULT ''"), ("PermanentPills", "TEXT NOT NULL DEFAULT ''"), ("DongPhuState", "TEXT NOT NULL DEFAULT ''"),
            ("Speed2", "INTEGER NOT NULL DEFAULT 0"), ("Speed2On", "INTEGER NOT NULL DEFAULT 0"),
            ("NewbieQuestCount", "INTEGER NOT NULL DEFAULT 0"),
            ("DqDay", "TEXT NOT NULL DEFAULT ''"), ("DqCounts", "TEXT NOT NULL DEFAULT ''"), ("DqClaimed", "INTEGER NOT NULL DEFAULT 0"),
            ("DqWeek", "TEXT NOT NULL DEFAULT ''"), ("DqWeekPoints", "INTEGER NOT NULL DEFAULT 0"), ("DqWeekClaimed", "INTEGER NOT NULL DEFAULT 0"),
            ("Christmas2026Earned", "INTEGER NOT NULL DEFAULT 0"), ("Christmas2026Hung", "INTEGER NOT NULL DEFAULT 0"),
            ("Christmas2026Claimed", "INTEGER NOT NULL DEFAULT 0"),
            ("Christmas2026DailyEarned", "INTEGER NOT NULL DEFAULT 0"), ("Christmas2026DailyHung", "INTEGER NOT NULL DEFAULT 0"),
            ("Christmas2026DailyClaimed", "INTEGER NOT NULL DEFAULT 0"),
        })
        {
            cmd.CommandText = $"SELECT COUNT(*) FROM pragma_table_info('Players') WHERE name = '{col}'";
            if (Convert.ToInt64(cmd.ExecuteScalar()) > 0) continue;
            cmd.CommandText = $"ALTER TABLE \"Players\" ADD COLUMN \"{col}\" {def}";
            cmd.ExecuteNonQuery();
        }
        cmd.CommandText = """
            CREATE TABLE IF NOT EXISTS "Equipment" (
                "PlayerId" TEXT NOT NULL,
                "Slot" TEXT NOT NULL,
                "ItemId" TEXT NOT NULL,
                CONSTRAINT "PK_Equipment" PRIMARY KEY ("PlayerId", "Slot"),
                CONSTRAINT "FK_Equipment_Players_PlayerId" FOREIGN KEY ("PlayerId") REFERENCES "Players" ("Id") ON DELETE CASCADE
            )
            """;
        cmd.ExecuteNonQuery();
        cmd.CommandText = """
            CREATE TABLE IF NOT EXISTS "Pets" (
                "Id" TEXT NOT NULL PRIMARY KEY, "PlayerId" TEXT NOT NULL, "DefId" TEXT NOT NULL,
                "Level" INTEGER NOT NULL DEFAULT 1, "Exp" INTEGER NOT NULL DEFAULT 0,
                "Form" INTEGER NOT NULL DEFAULT 0, "AptAtk" INTEGER NOT NULL DEFAULT 100,
                "AptDef" INTEGER NOT NULL DEFAULT 100, "AptHp" INTEGER NOT NULL DEFAULT 100,
                "Slot" INTEGER NOT NULL DEFAULT 0, "FoodSpent" INTEGER NOT NULL DEFAULT 0,
                "CreatedAt" TEXT NOT NULL,
                FOREIGN KEY ("PlayerId") REFERENCES "Players" ("Id") ON DELETE CASCADE);
            CREATE INDEX IF NOT EXISTS "IX_Pets_PlayerId" ON "Pets" ("PlayerId");
            """;
        cmd.ExecuteNonQuery();
        ReplaceSpears(cmd);
        cmd.CommandText = "SELECT COUNT(*) FROM pragma_table_info('Pets') WHERE name = 'AppearanceForm'";
        if (Convert.ToInt64(cmd.ExecuteScalar()) == 0)
        {
            cmd.CommandText = "ALTER TABLE \"Pets\" ADD COLUMN \"AppearanceForm\" INTEGER NOT NULL DEFAULT -1";
            cmd.ExecuteNonQuery();
        }
        cmd.CommandText = "SELECT COUNT(*) FROM pragma_table_info('Pets') WHERE name = 'Quality'";
        if (Convert.ToInt64(cmd.ExecuteScalar()) == 0)
        {
            cmd.CommandText = "ALTER TABLE \"Pets\" ADD COLUMN \"Quality\" INTEGER NOT NULL DEFAULT -1";   // -1: linh thú cũ giữ phẩm theo loài
            cmd.ExecuteNonQuery();
        }
        cmd.CommandText = "SELECT COUNT(*) FROM pragma_table_info('Pets') WHERE name = 'Stars'";
        if (Convert.ToInt64(cmd.ExecuteScalar()) == 0)
        {
            cmd.CommandText = "ALTER TABLE \"Pets\" ADD COLUMN \"Stars\" INTEGER NOT NULL DEFAULT 0";
            cmd.ExecuteNonQuery();
        }
        cmd.CommandText = "SELECT COUNT(*) FROM pragma_table_info('Pets') WHERE name = 'StarPts'";
        if (Convert.ToInt64(cmd.ExecuteScalar()) == 0)
        {
            cmd.CommandText = "ALTER TABLE \"Pets\" ADD COLUMN \"StarPts\" INTEGER NOT NULL DEFAULT 0";   // con đã có sao (luật cũ 1 con/sao): quy đổi trong PetData.Pts
            cmd.ExecuteNonQuery();
        }
        // bồi dưỡng linh thú: thức tỉnh huyết mạch + 3 ô trang bị linh thú
        foreach (var (col, def) in new[] { ("Realm", "INTEGER NOT NULL DEFAULT -1"), ("Awaken", "INTEGER NOT NULL DEFAULT 0"), ("GearCollar", "TEXT NOT NULL DEFAULT ''"), ("GearArmor", "TEXT NOT NULL DEFAULT ''"), ("GearCharm", "TEXT NOT NULL DEFAULT ''") })
        {
            cmd.CommandText = $"SELECT COUNT(*) FROM pragma_table_info('Pets') WHERE name = '{col}'";
            if (Convert.ToInt64(cmd.ExecuteScalar()) != 0) continue;
            cmd.CommandText = $"ALTER TABLE \"Pets\" ADD COLUMN \"{col}\" {def}";
            cmd.ExecuteNonQuery();
        }
        // tin rao Chợ định giá bằng Cực phẩm linh thạch (11/2026): bảng chỉ có ở file tạo từ bản có Chợ online
        cmd.CommandText = "SELECT COUNT(*) FROM pragma_table_info('MarketListings') WHERE name = 'Currency'";
        if (Convert.ToInt64(cmd.ExecuteScalar()) == 0)
        {
            cmd.CommandText = "SELECT COUNT(*) FROM sqlite_master WHERE type = 'table' AND name = 'MarketListings'";
            if (Convert.ToInt64(cmd.ExecuteScalar()) > 0)
            {
                cmd.CommandText = "ALTER TABLE \"MarketListings\" ADD COLUMN \"Currency\" TEXT NOT NULL DEFAULT 'linh_thach'";
                cmd.ExecuteNonQuery();
            }
        }
        UpgradeSect(cmd);
        // vật phẩm đã bị gỡ khỏi game (vd. trang bị Trúc Cơ / Kim Đan bản cũ): xóa khỏi túi và ô trang bị để save cũ không lỗi
        var known = string.Join(",", VanDao.Game.GameData.AllItems.Select(i => $"'{i.Id.Replace("'", "''")}'"));
        cmd.CommandText = $"DELETE FROM \"Inventory\" WHERE \"ItemId\" NOT IN ({known}); DELETE FROM \"Equipment\" WHERE \"ItemId\" NOT IN ({known});";
        cmd.ExecuteNonQuery();
        conn.Close();
    }

    /// <summary>Tông Môn (11/2026): bảng tông, thành viên, đơn xin vào; chat tông dùng ChatMessages.SectId
    /// (file cũ chưa có bảng chat thì tạo luôn).</summary>
    private static void UpgradeSect(System.Data.Common.DbCommand cmd)
    {
        cmd.CommandText = """
            CREATE TABLE IF NOT EXISTS "Sects" (
                "Id" INTEGER NOT NULL CONSTRAINT "PK_Sects" PRIMARY KEY AUTOINCREMENT,
                "Name" TEXT NOT NULL, "NameKey" TEXT NOT NULL, "Level" INTEGER NOT NULL, "Fund" INTEGER NOT NULL,
                "Notice" TEXT NOT NULL, "AutoAccept" INTEGER NOT NULL, "MinRealm" INTEGER NOT NULL,
                "LeaderId" TEXT NOT NULL, "CreatedAt" TEXT NOT NULL);
            CREATE UNIQUE INDEX IF NOT EXISTS "IX_Sects_NameKey" ON "Sects" ("NameKey");
            CREATE TABLE IF NOT EXISTS "SectMembers" (
                "PlayerId" TEXT NOT NULL CONSTRAINT "PK_SectMembers" PRIMARY KEY,
                "SectId" INTEGER NULL, "Role" TEXT NOT NULL, "Contribution" INTEGER NOT NULL, "TotalContribution" INTEGER NOT NULL,
                "JoinedAt" TEXT NOT NULL, "LeftAt" TEXT NULL, "CheckinDay" TEXT NOT NULL, "DonateDay" TEXT NOT NULL,
                "DonateCount" INTEGER NOT NULL, "ShopWeek" TEXT NOT NULL, "ShopBought" TEXT NOT NULL,
                CONSTRAINT "FK_SectMembers_Players_PlayerId" FOREIGN KEY ("PlayerId") REFERENCES "Players" ("Id") ON DELETE CASCADE,
                CONSTRAINT "FK_SectMembers_Sects_SectId" FOREIGN KEY ("SectId") REFERENCES "Sects" ("Id") ON DELETE SET NULL);
            CREATE INDEX IF NOT EXISTS "IX_SectMembers_SectId" ON "SectMembers" ("SectId");
            CREATE TABLE IF NOT EXISTS "SectApplications" (
                "Id" INTEGER NOT NULL CONSTRAINT "PK_SectApplications" PRIMARY KEY AUTOINCREMENT,
                "SectId" INTEGER NOT NULL, "PlayerId" TEXT NOT NULL, "At" TEXT NOT NULL,
                CONSTRAINT "FK_SectApplications_Players_PlayerId" FOREIGN KEY ("PlayerId") REFERENCES "Players" ("Id") ON DELETE CASCADE,
                CONSTRAINT "FK_SectApplications_Sects_SectId" FOREIGN KEY ("SectId") REFERENCES "Sects" ("Id") ON DELETE CASCADE);
            CREATE UNIQUE INDEX IF NOT EXISTS "IX_SectApplications_SectId_PlayerId" ON "SectApplications" ("SectId", "PlayerId");
            CREATE INDEX IF NOT EXISTS "IX_SectApplications_PlayerId" ON "SectApplications" ("PlayerId");
            CREATE TABLE IF NOT EXISTS "ChatMessages" (
                "Id" INTEGER NOT NULL CONSTRAINT "PK_ChatMessages" PRIMARY KEY AUTOINCREMENT,
                "At" TEXT NOT NULL, "Kind" TEXT NOT NULL, "PlayerId" TEXT NULL, "Name" TEXT NOT NULL,
                "Realm" INTEGER NOT NULL, "Text" TEXT NOT NULL, "SectId" INTEGER NULL,
                CONSTRAINT "FK_ChatMessages_Players_PlayerId" FOREIGN KEY ("PlayerId") REFERENCES "Players" ("Id") ON DELETE CASCADE,
                CONSTRAINT "FK_ChatMessages_Sects_SectId" FOREIGN KEY ("SectId") REFERENCES "Sects" ("Id") ON DELETE CASCADE);
            CREATE INDEX IF NOT EXISTS "IX_ChatMessages_At" ON "ChatMessages" ("At");
            CREATE INDEX IF NOT EXISTS "IX_ChatMessages_PlayerId_At" ON "ChatMessages" ("PlayerId", "At");
            """;
        cmd.ExecuteNonQuery();
        cmd.CommandText = "SELECT COUNT(*) FROM pragma_table_info('ChatMessages') WHERE name = 'SectId'";
        if (Convert.ToInt64(cmd.ExecuteScalar()) == 0)
        {
            // SQLite không thêm được FK bằng ALTER: cột trơn, xóa tin khi giải tán tông do ServerSect làm
            cmd.CommandText = "ALTER TABLE \"ChatMessages\" ADD COLUMN \"SectId\" INTEGER NULL";
            cmd.ExecuteNonQuery();
        }
        cmd.CommandText = "CREATE INDEX IF NOT EXISTS \"IX_ChatMessages_SectId_Id\" ON \"ChatMessages\" (\"SectId\", \"Id\")";
        cmd.ExecuteNonQuery();
        cmd.CommandText = """
            CREATE TABLE IF NOT EXISTS "SectBosses" (
                "SectId" INTEGER NOT NULL, "Day" TEXT NOT NULL, "BossId" TEXT NOT NULL,
                "MaxHp" REAL NOT NULL, "Damage" REAL NOT NULL, "DefeatedAt" TEXT NULL,
                CONSTRAINT "PK_SectBosses" PRIMARY KEY ("SectId", "Day"),
                CONSTRAINT "FK_SectBosses_Sects_SectId" FOREIGN KEY ("SectId") REFERENCES "Sects" ("Id") ON DELETE CASCADE);
            CREATE TABLE IF NOT EXISTS "SectBossHits" (
                "SectId" INTEGER NOT NULL, "Day" TEXT NOT NULL, "PlayerId" TEXT NOT NULL,
                "Hits" INTEGER NOT NULL, "Damage" REAL NOT NULL, "ChestClaimed" INTEGER NOT NULL,
                CONSTRAINT "PK_SectBossHits" PRIMARY KEY ("SectId", "Day", "PlayerId"),
                CONSTRAINT "FK_SectBossHits_Sects_SectId" FOREIGN KEY ("SectId") REFERENCES "Sects" ("Id") ON DELETE CASCADE,
                CONSTRAINT "FK_SectBossHits_Players_PlayerId" FOREIGN KEY ("PlayerId") REFERENCES "Players" ("Id") ON DELETE CASCADE);
            CREATE INDEX IF NOT EXISTS "IX_SectBossHits_PlayerId" ON "SectBossHits" ("PlayerId");
            """;
        cmd.ExecuteNonQuery();
        void AddColumn(string table, string column, string ddl)
        {
            cmd.CommandText = $"SELECT COUNT(*) FROM pragma_table_info('{table}') WHERE name = '{column}'";
            if (Convert.ToInt64(cmd.ExecuteScalar()) != 0) return;
            cmd.CommandText = $"ALTER TABLE \"{table}\" ADD COLUMN \"{column}\" {ddl}";
            cmd.ExecuteNonQuery();
        }
        AddColumn("Sects", "BuffDay", "TEXT NOT NULL DEFAULT ''");
        AddColumn("SectMembers", "BossRef", "REAL NOT NULL DEFAULT 0");
    }

    /// <summary>Vũ khí dạng Thương đã bỏ: đổi sang Kiếm cùng bộ, cùng phẩm (trong túi thì cộng dồn vào chồng kiếm sẵn có; đang mặc thì thay tại chỗ).
    /// Chạy trước bước xóa vật phẩm lạ để người chơi không mất đồ.</summary>
    private static void ReplaceSpears(System.Data.Common.DbCommand cmd)
    {
        void Param(string name, object value) { var p = cmd.CreateParameter(); p.ParameterName = name; p.Value = value; cmd.Parameters.Add(p); }
        foreach (var table in new[] { "Inventory", "Equipment" })
        {
            cmd.CommandText = $"SELECT DISTINCT \"ItemId\" FROM \"{table}\" WHERE \"ItemId\" LIKE '%thuong%'";
            var ids = new List<string>();
            using (var r = cmd.ExecuteReader()) while (r.Read()) ids.Add(r.GetString(0));
            foreach (var from in ids)
            {
                if (VanDao.Game.GameData.ReplaceSpear(from) is not { } to) continue;
                cmd.Parameters.Clear(); Param("$from", from); Param("$to", to);
                cmd.CommandText = table == "Equipment"
                    ? "UPDATE \"Equipment\" SET \"ItemId\" = $to WHERE \"ItemId\" = $from"
                    : """
                      INSERT INTO "Inventory" ("PlayerId", "ItemId", "Count")
                        SELECT "PlayerId", $to, "Count" FROM "Inventory" WHERE "ItemId" = $from
                        ON CONFLICT ("PlayerId", "ItemId") DO UPDATE SET "Count" = "Count" + excluded."Count";
                      DELETE FROM "Inventory" WHERE "ItemId" = $from;
                      """;
                cmd.ExecuteNonQuery();
            }
        }
        cmd.Parameters.Clear();
    }
}
