using Microsoft.EntityFrameworkCore;
using VanDao.Data;

namespace VanDao.Game;

/// <summary>
/// Toàn bộ luật chơi chạy ở server. Client chỉ hiển thị và gửi hành động,
/// nên người chơi không thể sửa tu vi hay vật phẩm từ trình duyệt.
/// </summary>
public partial class GameService(GameDbContext db, LeaderboardService? lb = null, MarketService? market = null, VersionService? version = null, ArenaService? arena = null, ServerLeaderboard? board = null, ServerMarket? serverMarket = null, ServerArena? serverArena = null, ServerLogCache? logCache = null, DonateStore? donateStore = null, DonateClient? donateClient = null, PlayerCache? playerCache = null, ServerChat? serverChat = null)
{
    private readonly IMarketStore? _market = (IMarketStore?)serverMarket ?? market;   // online Server: tin rao trong schema game
    private readonly IArenaStore? _arena = (IArenaStore?)serverArena ?? arena;   // online Server: bậc thang trong schema game
    private readonly VersionService? _version = version;   // giờ máy chủ cho sự kiện
    public const int LogKeep = 100;
    public const int LogShow = 40;

    // ================= Truy vấn =================

    public async Task<Player> CreateAsync(string? name, Guid? id = null)
    {
        if (db.RequestOwnerId is not null && !string.IsNullOrWhiteSpace(name)
            && (name.Trim().Length is < 2 or > 20 || name.Any(c => char.IsControl(c) || "<>\"'`".Contains(c))))
            throw new GameException("Đạo hiệu cần 2–20 ký tự và không chứa ký tự điều khiển hoặc HTML.");
        var p = new Player { Id = id ?? Guid.NewGuid(), OwnerId = db.RequestOwnerId, Name = string.IsNullOrWhiteSpace(name) ? "Đạo hữu" : name.Trim()[..Math.Min(64, name.Trim().Length)], LbSecret = NewLbSecret(), ManualVersion = 1, StarterChosen = false };
        foreach (var (item, n) in GameData.StartingInventory) p.Add(item, n);

        db.Players.Add(p);
        p.ExploreReadyAt = DateTime.UtcNow.AddSeconds(ExploreSeconds(p));
        AddLog(p, "Đạo tâm vừa khởi. Nhân vật sẽ tự đi thám hiểm, nhặt linh tài và tích tu vi.");
        AddLog(p, "Chọn công pháp và trứng linh thú để bắt đầu tu luyện.", "gold");

        await db.SaveChangesAsync();
        return p;
    }

    /// <summary>
    /// Tu sĩ đang chơi trên máy này: người có tiến độ cao nhất (cảnh giới, tầng, số vật phẩm),
    /// hoà thì lấy người chơi gần nhất; chưa có thì tạo mới.
    /// Không dựa vào localStorage vì cửa sổ desktop chạy server ở cổng ngẫu nhiên mỗi lần mở
    /// (bản cũ vì vậy đã lỡ tạo thêm các tu sĩ trống — cách chọn này lấy lại đúng nhân vật thật).
    /// </summary>
    public async Task<Player> CurrentAsync()
    {
        // online: mỗi tài khoản đúng một nhân vật (chỉ mục duy nhất OwnerId) → chỉ cần Id, khỏi đọc số lượng vật phẩm
        if (db.RequestOwnerId is not null)
        {
            var mine = await db.Players.Select(x => x.Id).FirstOrDefaultAsync();
            return mine == Guid.Empty ? await CreateAsync(null) : await LoadAsync(mine);
        }
        // SQLite không cộng được cột decimal (Count) → lấy số lượng về rồi xếp ở client (máy chỉ có vài nhân vật)
        var rows = await db.Players
            .Select(x => new { x.Id, x.Realm, x.Stage, Items = x.Inventory.Select(i => i.Count).ToList(), x.LastTickAt })
            .ToListAsync();
        var id = rows.OrderByDescending(x => x.Realm).ThenByDescending(x => x.Stage).ThenByDescending(x => x.Items.Sum()).ThenByDescending(x => x.LastTickAt)
            .Select(x => x.Id).FirstOrDefault();
        return id == Guid.Empty ? await CreateAsync(null) : await LoadAsync(id);
    }

    /// <summary>Nạp người chơi và cộng tu vi theo thời gian thực đã trôi qua.</summary>
    public async Task<Player> LoadAsync(Guid id)
    {
        await SectBuff.EnsureAsync(db, id, DateTime.UtcNow);   // cấp tông cho buff tu luyện trong Tick (đọc lại tối đa mỗi 60 giây)
        if (playerCache is not null)
        {
            db.TouchedPlayers.Add(id);   // OnlineBoundary: không commit thì bỏ cây khỏi cache
            if (playerCache.TryTake(id) is { } cached)
            {
                // cây đã nạp ở request trước: gắn lại (Unchanged), chỉ chạy phần theo thời gian thực; chuyển đổi bản cũ đã chạy ở lần nạp đầu
                if (db.Entry(cached).State == EntityState.Detached) db.Attach(cached);
                Tick(cached, DateTime.UtcNow);
                SyncEvent(cached);
                FixEquipmentSlots(cached);
                return cached;
            }
        }
        var p = await db.Players.Include(x => x.Inventory).Include(x => x.Equipment).Include(x => x.Pets).AsSplitQuery().FirstOrDefaultAsync(x => x.Id == id)
                ?? throw new KeyNotFoundException();
        // Retired guard slots return their pets to rest; only one active pet contributes.
        foreach (var pet in p.Pets.Where(pet => pet.Slot > 1)) pet.Slot = 0;
        // trang bị bản cũ (chưa có phẩm / sai cấp) đang mặc → món đúng cấp cùng phẩm, mặc nguyên tại chỗ
        foreach (var e in p.Equipment) if (GameData.UpgradeGear(e.ItemId) is { } up) e.ItemId = up;
        // món đang mặc đã bị bỏ khỏi game → tháo vào túi để ConvertLegacy quy đổi ra linh thạch
        foreach (var e in p.Equipment.Where(e => !GameData.ItemById.ContainsKey(e.ItemId)).ToList())
        {
            p.Add(e.ItemId, 1);
            p.Equipment.Remove(e);
            db.Equipment.Remove(e);
        }
        ConvertLegacy(p);
        CultivationManuals.Migrate(p);
        MigratePetRealms(p);                                    // linh thú cũ: cảnh giới riêng = cảnh giới chủ nhân lúc cập nhật (chỉ số không đổi)
        p.SkillSlots = string.Join(',', p.Slots().Select(id => SkillData.ById.TryGetValue(id, out var skill)
            && CultivationManuals.IsUnlocked(p, skill.Element) ? id : ""));
        // bảng xếp hạng: nhân vật cũ chưa có khóa → tạo; đang bật cờ / còn điểm admin → loại khỏi bảng xếp hạng
        if (p.LbSecret.Length == 0) p.LbSecret = NewLbSecret();
        // online Server: chỉ tài khoản Online:AdminUsers dùng được admin, không đánh dấu (vẫn lên bảng, Chợ, Lôi đài)
        if (board is null && (p.Admin.Length > 0 || p.AdminPoints > 0)) p.Tainted = true;
        // đòn thường đã bỏ (Hỏa Tiễn, Thủy Châm) → đổi sang đòn thường còn lại cùng hệ
        if (p.SkillSlots.Length > 0)
            p.SkillSlots = string.Join(',', p.SkillSlots.Split(',').Select(x => SkillData.RemovedBasics.TryGetValue(x.Trim(), out var to) ? to : x));
        // công pháp kích hoạt: bản cũ chưa chọn → hệ cấp cao nhất; ô đòn thường luôn theo hệ đang kích hoạt
        CultivationManuals.SyncActive(p);
        // luật điểm mới (tầng/kỳ +1, đại cảnh giới +12, hạ Boss không cho điểm): đã dùng quá số điểm → tẩy kỹ năng, hoàn điểm
        if (SkillPoints(p) < 0)
        {
            p.SetSkillLevels(new Dictionary<string, int> { [SkillData.StartSkill] = 1 });
            p.SkillSlots = "";
            Log(p, $"Luật điểm kỹ năng đã đổi (+{SkillData.PointsPerStage} mỗi tầng/kỳ, +{SkillData.PointsPerRealm} mỗi đại cảnh giới): kỹ năng đã được tẩy, hoàn lại {SkillPoints(p)} điểm để lĩnh ngộ lại.", "gold");
        }
        Tick(p, DateTime.UtcNow);
        SyncEvent(p);   // sự kiện Thiên Cơ: sang đợt mới thì gửi quà còn sót, đặt lại tiến độ
        FixEquipmentSlots(p);
        playerCache?.Put(p);
        return p;
    }

    /// <summary>
    /// Nạp → hành động → lưu (Run / RunCraft / RunAsync, Lôi đài). Hành động lỗi giữa chừng có thể đã sửa cây trong RAM → bỏ khỏi cache.
    /// Có cache nhân vật, không có transaction bao ngoài: lần lưu gặp xung đột (dòng Player bị ghi từ nơi khác) thì nạp lại và chạy lại đúng một lần.
    /// Trong transaction online (OnlineBoundary): không tạo savepoint nữa (12/2026, bớt một lượt đi về Supabase mỗi request).
    /// Xung đột chỉ xảy ra khi nơi khác ghi vào dòng Player (deploy rolling, sửa tay DB; mọi request của tài khoản đã xếp hàng
    /// qua khóa advisory) → ném ra, OnlineBoundary rollback cả transaction, bỏ cây khỏi cache và trả 503; client tự gửi lại
    /// cùng Idempotency-Key, lần sau đọc lại database.
    /// </summary>
    public async Task<(Player Player, T Result)> ActAsync<T>(Guid id, Func<Player, Task<T>> action)
    {
        var retry = playerCache is not null && db.Database.CurrentTransaction is null;
        for (var attempt = 0; ; attempt++)
        {
            try
            {
                var p = await LoadAsync(id);
                var result = await action(p);
                await SaveAsync(p);
                return (p, result);
            }
            catch (DbUpdateConcurrencyException) when (attempt == 0 && retry)
            {
                db.ChangeTracker.Clear();
                Forget(id);
            }
            catch
            {
                Forget(id);
                throw;
            }
        }
    }

    /// <summary>Bỏ cây nhân vật và ảnh chụp bảng xếp hạng đã ghi nhớ: lần sau đọc lại database.</summary>
    public void Forget(Guid id)
    {
        playerCache?.Evict(id);
        board?.ForgetStaged(id);
    }

    private void FixEquipmentSlots(Player p)
    {
        // ô "Nhẫn 2" cũ (ring2) → ô Hộ phù / Nhẫn: món đang mặc sai loại ô thì chuyển sang ô đúng nếu trống, không thì trả về túi
        foreach (var e in p.Equipment.Where(e => GameData.ItemById.TryGetValue(e.ItemId, out var d) && d.Slot != e.Slot).ToList())
        {
            var want = GameData.ItemById[e.ItemId].Slot!;
            p.Equipment.Remove(e); db.Equipment.Remove(e);
            if (Realm(p).EquipSlots.Contains(want) && p.Equipment.All(x => x.Slot != want))
                p.Equipment.Add(new EquippedItem { PlayerId = p.Id, Slot = want, ItemId = e.ItemId });
            else p.Add(e.ItemId, 1);
        }
        // ô trang bị chưa mở ở cảnh giới hiện tại (dữ liệu bản cũ) → trả món về túi
        foreach (var e in p.Equipment.Where(e => !Realm(p).EquipSlots.Contains(e.Slot)).ToList())
        {
            p.Add(e.ItemId, 1);
            p.Equipment.Remove(e);
            db.Equipment.Remove(e);
        }
    }

    /// <summary>Số ô túi đang dùng: mỗi món trang bị một ô, mỗi loại vật phẩm một ô. Linh thạch và Cực phẩm linh thạch là tiền tệ, không chiếm ô (không hiện trong hành trang).</summary>
    public static int BagUsed(Player p) =>
        p.Inventory.Where(i => i.Count > 0 && !IsCurrency(i.ItemId)).Sum(i => GameData.ItemById.TryGetValue(i.ItemId, out var d) && d.Slot is not null ? (int)Math.Min(i.Count, int.MaxValue) : 1);

    public static int BagCap(Player p) => Realm(p).BagSlots;

    /// <summary>Tiền tệ (Linh thạch, Cực phẩm linh thạch): không chiếm ô túi, nhận vào luôn được.</summary>
    public static bool IsCurrency(string? itemId) => itemId is "linh_thach" or VipCurrency;

    /// <summary>Thêm vật phẩm rơi vào túi nếu còn chỗ; trả về số lượng thực nhận.</summary>
    /// <summary>Thiên Giới (đã thắng tầng area): Boss tầng ≥ EndlessData.ThaiAtCoreFloor rơi 1 hạch đột phá Thái Ất mỗi lần hạ, kể cả đánh lại
    /// (thất bại đột phá mất hạch nên không chỉ rơi lần đầu). Trả số hạch bỏ lại vì hành trang đầy.</summary>
    public static int GrantThaiAtCore(Player p, int area, Dictionary<string, int> loot)
    {
        if (!EndlessData.DropsThaiAtCore(area)) return 0;
        var got = TryAddLoot(p, GameData.ThaiAtCore, 1);
        if (got > 0) loot[GameData.ThaiAtCore] = loot.GetValueOrDefault(GameData.ThaiAtCore) + got;
        return 1 - got;
    }
    private static int TryAddLoot(Player p, string itemId, int n)
    {
        if (GemData.IsGemOrStone(itemId) || IsCurrency(itemId))
        {
            if (n > 0) p.Add(itemId, n);
            return n;
        }
        var free = BagCap(p) - BagUsed(p);
        var isGear = GameData.ItemById[itemId].Slot is not null;
        if (isGear) n = Math.Max(0, Math.Min(n, free));
        else if (p.Count(itemId) == 0 && free <= 0) n = 0;   // loại vật phẩm mới cần thêm một ô
        if (n > 0) p.Add(itemId, n);
        return n;
    }

    public async Task<StateDto> BuildStateAsync(Player p)
    {
        var query = db.Logs.Where(l => l.PlayerId == p.Id)
            .OrderByDescending(l => l.Id).Take(LogShow)
            .Select(l => new LogDto(DateTime.SpecifyKind(l.At, DateTimeKind.Utc), l.Text, l.Kind));
        List<LogDto> logs;
        if (playerCache is not null)
        {
            // cache nhân vật: các dòng đã lưu được ghi nhận lúc SaveAsync, chỉ đọc database ở lần đầu
            if (playerCache.TryGetLogs(p, out var known)) logs = [.. known];
            else
            {
                var rows = await db.Logs.Where(l => l.PlayerId == p.Id).OrderByDescending(l => l.Id).Take(LogShow)
                    .Select(l => new { l.Id, l.At, l.Text, l.Kind }).ToListAsync();
                var count = rows.Count < LogShow ? rows.Count : await db.Logs.CountAsync(l => l.PlayerId == p.Id);
                logs = rows.Select(l => new LogDto(DateTime.SpecifyKind(l.At, DateTimeKind.Utc), l.Text, l.Kind)).ToList();
                playerCache.SetLogs(p, rows.Count > 0 ? rows[0].Id : 0, count, logs);
            }
        }
        else if (logCache is null) logs = await query.ToListAsync();
        else
        {
            // online Server: chưa có dòng mới thì dùng lại danh sách đã đọc
            var top = await db.Logs.Where(l => l.PlayerId == p.Id).MaxAsync(l => (long?)l.Id) ?? 0;
            if (logCache.TryGet(p.Id, top, out var hit)) logs = [.. hit];
            else { logs = await query.ToListAsync(); logCache.Set(p.Id, top, logs); }
        }
        // log mới thêm trong request này chưa lưu thì chưa có trong DB
        logs.InsertRange(0, p.Logs.Where(l => l.Id == 0).OrderByDescending(l => l.At)
            .Select(l => new LogDto(l.At, l.Text, l.Kind)));

        var r = Realm(p);
        var peak = IsPeak(p);
        var next = NextRealm(p);
        var cost = TargetCost(p);

        string title, kind;
        if (peak && next is null) { title = $"{r.Name} {r.Stages[p.Stage]}"; kind = "Đỉnh phong hiện tại"; }
        else if (peak) { title = $"{next!.Name} · {next.Stages[0]}"; kind = "Đột phá cảnh giới"; }
        else { title = $"{r.Name} · {r.Stages[p.Stage + 1]}"; kind = "Đột phá tầng tiếp theo"; }

        return new StateDto(
            p.Id, p.Name, p.Realm, p.Stage, r.Name, r.Stages[p.Stage],
            p.Qi, r.QiReq(p.Stage), ShownRate(p), ShownRate(p) * GameData.ChannelMultiplier,
            peak, next is not null, title, kind,
            cost.Select(kv => new CostDto(kv.Key, kv.Value, Alchemy.Have(p, kv.Key))).ToList(),
            Chance(p), p.Bonus,
            Math.Max(0, (long)(p.ExploreReadyAt - DateTime.UtcNow).TotalMilliseconds),
            p.AutoExplore,
            (long)(ExploreSeconds(p) * 1000),
            ExploreQi(p),
            p.Equipment.ToDictionary(e => e.Slot, e => e.ItemId),
            new BonusDto(Bonus(p, i => i.QiPct), Bonus(p, i => i.SpeedPct)),
            Stats(p),
            Battle(p),
            r.Cn, next?.Name ?? "Viên mãn", next?.Cn ?? "", next is null && peak,
            BagUsed(p), BagCap(p), r.EquipSlots, Level(p),
            p.Inventory.Where(i => i.Count > 0).ToDictionary(i => i.ItemId, i => i.Count),
            MapStateFor(p),   // danh sách ải bỏ trống khi client đã có đúng bản này (GameService.MapSync.cs)
            SkillLevels(p), p.Slots(), SkillPoints(p), SkillData.PointsEarned(Level(p), p.Realm, p.BossKills) + p.ElixirPoints,
            new BreakStateDto(BaseBreakChance(p), Math.Max(0, (long)(p.BreakCooldownUntil - DateTime.UtcNow).TotalMilliseconds),
                Math.Max(0, (long)(p.DebuffUntil - DateTime.UtcNow).TotalMilliseconds), BreakPreview(p)),
            logs.Take(LogShow).ToList(), Player.AdminEnabled ? p.Admin : "", Player.AdminEnabled ? ChestOdds(p) : [],   // tỉ lệ rương chỉ hiện ở admin mode: bản phát hành khỏi tính + gửi ~11 KB mỗi lần đồng bộ
            p.PillBonus, CurrentSkin(p), p.SpinHistory, EquipmentEffects.Calculate(p), StatSources(p), CombatLimits(p), PetStateFor(p), SpinDailyFor(p), SpinDailyFor(p, pet: true), CultivationManuals.Unlocked(p), CultivationManuals.Active(p),
            UnlockedSkins(p).ToArray(), CurrentGender(p), EventStateFor(p), CultivationManuals.ProgressAll(p), GemData.BuildState(p), StarterChoiceFor(p), Alchemy.State(p), SupportPills.State(p, DateTime.UtcNow), KyDuyenStateFor(p), p.Speed2, p.Speed2On, BoNguyenState(p), DailyLoginStateFor(p), NewbieQuestStateFor(p), DailyQuestStateFor(p), SwarmStateFor(p), ForgeStateFor(p), BiCanhStateFor(p), PermanentPillData.State(p), DongPhuStateFor(p), ChristmasStateAt(p, EventNow));
    }

    /// <summary>Tỉ lệ phần thưởng khi mở từng loại rương, tính đúng như OpenOne (dùng cho chế độ admin).</summary>
    public static List<ChestOddsDto> ChestOdds(Player p) => GameData.AllItems.Where(i => i.Type == "chest").Select(chest =>
    {
        var kv=new KeyValuePair<string,GameData.ChestDef>(chest.Id,GameData.Chests[GameData.ChestBase(chest.Id)]);
        var cd=kv.Value;var table=ChestRewards.Table(p.Realm,kv.Key,GameData.ChestDiff(kv.Key),p.Chapter);
        List<ItemQtyPctDto> Group(string group)=>table.Where(x=>x.Group==group).GroupBy(x=>x.BaseItem??x.Item)
            .Select(g=>new ItemQtyPctDto(g.Key,g.Sum(x=>x.Probability)*100)).ToList();
        double Chance(string group)=>table.Where(x=>x.Group==group).Sum(x=>x.Probability)*100;
        var quality = new double[GameData.RarityOrder.Length];
        foreach (var reward in table.Where(x => x.Group == "gear"))
            quality[Array.IndexOf(GameData.RarityOrder, GameData.ItemById[reward.Item].Rarity)] += reward.Probability;
        var gearChance = quality.Sum();
        return new ChestOddsDto(kv.Key,GameData.GearLevels[Math.Clamp(p.Realm,0,GameData.GearLevels.Length-1)],
            quality.Select(q => q / gearChance * 100).ToArray(),Group("treasure"),Group("gear"),
            GameData.Realms[p.Realm].StageCost(0).Keys.First(k=>k!="linh_thach"),cd.PillMin,cd.PillMax,Chance("pill"),
            Group("herb"),cd.HerbMin,cd.HerbMax,Chance("herb"),Chance("enlightenment"),Group("pet"),Group("manual"),Group("gem"),Group("iron"));
    }).ToList();

    // ================= Hành động =================

    public string Channel(Player p)
    {
        if (db.RequestOwnerId is not null) {
            var now = DateTime.UtcNow;
            if (now - p.LastChannelAt < TimeSpan.FromSeconds(1)) throw new GameException("Vận công quá nhanh. Hãy chờ một giây.");
            p.LastChannelAt = now;
        }
        var gain = Rate(p) * GameData.ChannelMultiplier;
        p.Qi = Math.Min(QiReq(p), p.Qi + QiOf(gain));
        return $"+{gain:0.#} tu vi";
    }

    public (string msg, string kind) Equip(Player p, string itemId, string? targetSlot = null, int copy = 0)
    {
        if (!GameData.ItemById.TryGetValue(itemId, out var def) || def.Slot is null) throw new GameException("Vật phẩm này không trang bị được.");
        if (p.Count(itemId) < 1) throw new GameException("Không có vật phẩm này trong hành trang.");
        if (p.Realm < def.MinRealm) throw new GameException($"Cần cảnh giới {GameData.Realms[def.MinRealm].Name} để mặc {def.Name}.");
        // mỗi món một ô (Hộ phù và Nhẫn là 2 ô riêng từ 10/2026)
        var options = new[] { def.Slot };
        var open = options.Where(o => Realm(p).EquipSlots.Contains(o)).ToArray();
        if (open.Length == 0)
        {
            var opens = GameData.Realms.FirstOrDefault(r => r.EquipSlots.Contains(def.Slot));
            throw new GameException($"Ô {GameData.Slots.First(x => x.Id == def.Slot).Name} mở ở cảnh giới {opens?.Name}.");
        }
        string target;
        if (targetSlot is not null)
        {
            if (!open.Contains(targetSlot)) throw new GameException($"{def.Name} không mặc được vào ô này.");
            target = targetSlot;
        }
        else target = open.FirstOrDefault(o => p.Equipment.All(e => e.Slot != o)) ?? open[0];

        if (copy < 0 || copy >= p.Count(itemId)) throw new GameException("Món trang bị đã chọn không còn trong túi.");
        var incoming = GemData.BagCopy(p, itemId, copy);
        var sockets = GemData.GetSlots(p);
        var outgoing = sockets.GetValueOrDefault(target) ?? new GemSlotData();
        p.Add(itemId, -1, copy);
        var slot = p.Equipment.FirstOrDefault(e => e.Slot == target);
        if (slot is null) p.Equipment.Add(slot = new EquippedItem { PlayerId = p.Id, Slot = target });
        else
        {
            var bagIndex = p.CountInt(slot.ItemId);
            p.Add(slot.ItemId, 1);
            GemData.StoreBagCopy(p, slot.ItemId, bagIndex, outgoing);
        }
        slot.ItemId = itemId;
        sockets = GemData.GetSlots(p);
        sockets[target] = incoming;
        GemData.SetSlots(p, sockets);
        return ($"Đã trang bị {def.Name}.", "good");
    }

    /// <summary>Trang bị nhanh: mỗi ô đang mở chọn món (trong túi hoặc đang mặc) cho Chiến lực cao nhất.
    /// Chạy 2 vòng để tính cả thưởng cùng bộ (đổi một ô có thể làm ô khác đáng đổi theo). Không tháo món nào ra để trống.</summary>
    public (string msg, string kind) EquipBest(Player p)
    {
        var before = Power(p); var changed = new List<string>();
        decimal Try(string slotId, string itemId, int copy)
        {
            var cur = p.Equipment.FirstOrDefault(e => e.Slot == slotId);
            var oldItem = cur?.ItemId; var oldSockets = p.GemSlots;
            var incoming = GemData.BagCopy(p, itemId, copy);
            var sockets = GemData.GetSlots(p); sockets[slotId] = incoming; GemData.SetSlots(p, sockets);
            var tmp = cur ?? new EquippedItem { PlayerId = p.Id, Slot = slotId };
            if (cur is null) p.Equipment.Add(tmp);
            tmp.ItemId = itemId;
            try { return Power(p); }
            finally { p.GemSlots = oldSockets; if (cur is null) p.Equipment.Remove(tmp); else cur.ItemId = oldItem!; }
        }
        // lượt 2 chỉ để bắt cộng hưởng sau khi đã đổi món; lượt 1 không đổi gì thì lượt 2 cũng vậy
        for (var pass = 0; pass < 2 && (pass == 0 || changed.Count > 0); pass++)
            foreach (var s in Realm(p).EquipSlots)
            {
                // các bản sao cùng món, cùng ngọc khảm cho cùng chiến lực: chỉ thử bản đầu (trước đây thử từng bản, mỗi bản tính lại Power)
                var cands = p.Inventory.Where(i => i.Count > 0 && GameData.ItemById.TryGetValue(i.ItemId, out var d) && d.Slot == s && d.MinRealm <= p.Realm)
                    .SelectMany(i => Enumerable.Range(0, (int)Math.Min(i.Count, int.MaxValue)).Select(copy => (Id: i.ItemId, Copy: copy)))
                    .DistinctBy(c => (c.Id, Gems: GemData.BagCopy(p, c.Id, c.Copy) is var g ? $"{g.Extra}|{string.Join(',', g.Sockets)}" : "")).ToList();
                var best = Power(p); (string Id, int Copy)? pick = null;
                foreach (var candidate in cands) { var v = Try(s, candidate.Id, candidate.Copy); if (v > best) { best = v; pick = candidate; } }
                if (pick is null) continue;
                Equip(p, pick.Value.Id, s, pick.Value.Copy);
                changed.Add(GameData.ItemById[pick.Value.Id].Name);
            }
        if (changed.Count == 0) return Log(p, "Trang bị nhanh: đồ đang mặc đã là tốt nhất trong hành trang.", "");
        var after = Power(p);
        return Log(p, $"Trang bị nhanh {changed.Count} món ({string.Join(", ", changed.Distinct())}): Chiến lực {before:N0} → {after:N0} (+{after - before:N0}).", "good");
    }

    /// <summary>Dùng vật phẩm: rương thì mở (kèm kết quả cho thông báo), còn lại như Use.</summary>
    /// <param name="n">Số rương / đan tu vi dùng một lần; 0 = tối đa. Đan dừng khi đầy tu vi.</param>
    public (string msg, string kind, CraftResultDto? craft) UseItem(Player p, string itemId, int n = 1, Random? random = null, string? choice = null)
    {
        if (PassiveBooks.SkillOf(itemId) is { } bookSkill)
        {
            if (p.Count(itemId) < 1) throw new GameException("Không có bí kíp này trong hành trang.");
            if (PassiveBooks.IsLearned(p, bookSkill)) throw new GameException("Đã học bị động này; bí kíp được giữ nguyên.");
            if (!CultivationManuals.IsUnlocked(p, bookSkill.Element)) throw new GameException("Cần mở cây kỹ năng hệ này trước; bí kíp được giữ nguyên.");
            if (p.Realm < bookSkill.MinRealm) throw new GameException($"Cần cảnh giới {GameData.Realms[bookSkill.MinRealm].Name}; bí kíp được giữ nguyên.");
            PassiveBooks.Learn(p, bookSkill);
            p.SetSkillLevels(SkillLevels(p));                           // ghi cấp 1 (miễn điểm)
            p.Add(itemId, -1);
            var (bm, bk) = Log(p, $"Học bị động {bookSkill.Name} từ bí kíp (cấp 1). Dùng điểm kỹ năng để nâng cấp.", "gold");
            return (bm, bk, null);
        }
        if (CultivationManuals.All.FirstOrDefault(m => m.Item == itemId) is { } manual)
        {
            if (p.Count(itemId) < 1) throw new GameException("Không có bí kíp này trong hành trang.");
            if (!CultivationManuals.Available.Contains(manual)) throw new GameException("Công pháp này chưa mở. Bí kíp được giữ nguyên.");
            if (CultivationManuals.IsUnlocked(p, manual.Element)) throw new GameException("Đã học công pháp hệ này; bí kíp được giữ nguyên.");
            var count = CultivationManuals.Comprehend(p, manual.Element);
            p.Add(itemId, -1);
            var elementName = SkillData.Elements.First(e => e.Id == manual.Element).Name;
            var (message, kind) = count >= CultivationManuals.Required
                ? Log(p, $"Lĩnh ngộ {manual.Name}: mở vĩnh viễn cây kỹ năng {elementName}.", "gold")
                : Log(p, $"Lĩnh ngộ {manual.Name}: {count}/{CultivationManuals.Required} bí kíp ({count * 100 / CultivationManuals.Required}%). Đủ {CultivationManuals.Required} cuốn để mở cây kỹ năng {elementName}.", "good");
            return (message, kind, null);
        }
        if (GameData.ItemById.TryGetValue(itemId, out var d) && d.Type == "chest") return OpenChests(p, d, n, random);
        if (itemId == ChristmasEvent.Envelope)
        {
            if (p.Count(itemId) < 1) throw new GameException("Hành trang đã hết lì xì.");
            var amount = (random ?? Random.Shared).Next(1_000_000, 100_000_001);
            p.Add(itemId, -1);
            p.Add("linh_thach", amount);
            var (message, kind) = Log(p, $"Mở lì xì Giáng Sinh: nhận {amount:N0} linh thạch.", "gold");
            return (message, kind, new CraftResultDto("chest:li_xi", new("linh_thach", amount), [new(itemId, 1)]));
        }
        if (ChristmasEvent.GemChestLevel(itemId) is > 0 and var level)
            return OpenChristmasGemChest(p, itemId, level, choice);
        if (d?.Type == "eventchest") return OpenEventChest(p, d, n);
        if (d?.Type == "skin") { var (sm, sk) = OpenSkinChest(p, itemId); return (sm, sk, null); }
        if (d?.Type == "egg")
        {
            var occupied=PetStateFor(p).Hatch.Select(h=>h.Slot).ToHashSet();
            var slot=Enumerable.Range(0,PetData.HatchSlots(p.Realm)).FirstOrDefault(s=>!occupied.Contains(s),-1);
            if(slot<0)throw new GameException("Không còn ổ ấp trống.");
            var (message,kind)=Hatch(p,itemId,slot);
            return (message,kind,null);
        }
        var (m, k) = Use(p, itemId, n);
        return (m, k, null);
    }

    /// <summary>
    /// Mở rương: 1 phần thưởng. Pháp bảo (ô offhand) với tỉ lệ nhỏ; còn lại chia giữa trang bị
    /// trong bảng rơi của cảnh giới hiện tại và đan dược dùng để lên tầng/kỳ của cảnh giới đó.
    /// Rương hiếm: pháp bảo nhiều hơn, trang bị chỉ lấy phẩm cao nhất, đan nhiều hơn.
    /// </summary>
    /// <summary>Mở n rương cùng loại (0 = mở hết), dừng khi hết rương hoặc hành trang đầy; gộp phần thưởng vào một thông báo.</summary>
    private (string msg, string kind, CraftResultDto craft) OpenChests(Player p, ItemDef chest, int n, Random? random = null)
    {
        if (p.Count(chest.Id) < 1) throw new GameException("Không có rương này trong hành trang.");
        var want = n <= 0 ? p.Count(chest.Id) : Math.Min(n, p.Count(chest.Id));
        var got = new List<ItemQtyDto>();
        var opened = 0; var full = false;
        while (opened < want)
        {
            var res = OpenOne(p, chest, random, out var bonus);
            if (res is null) { full = true; break; }
            opened++;
            foreach (var r in bonus.Prepend(res))
            {
                var i = got.FindIndex(g => g.Item == r.Item);
                if (i >= 0) got[i] = got[i] with { Qty = got[i].Qty + r.Qty }; else got.Add(r);
            }
        }
        if (opened == 0) throw new GameException("Hành trang đầy, dọn bớt rồi mở rương.");
        // món giá trị nhất lên đầu (pháp bảo → phẩm cao → đan)
        int Rank(ItemQtyDto x) { var d = GameData.ItemById[x.Item]; return (d.Slot == "offhand" ? 10 : 0) + Array.IndexOf(GameData.RarityOrder, d.Rarity); }
        got = got.OrderByDescending(Rank).ToList();
        var best = GameData.ItemById[got[0].Item];
        var text = string.Join(", ", got.Select(g => $"{g.Qty} {GameData.Label(GameData.ItemById[g.Item])}{(GameData.ItemById[g.Item].Slot == "offhand" ? " (pháp bảo)" : "")}"));
        var (msg, kind) = Log(p, $"Mở {(opened > 1 ? $"{opened} " : "")}{chest.Name}: nhận {text}.{(full ? " Hành trang đầy, dừng lại." : "")}",
            best.Slot == "offhand" || Array.IndexOf(GameData.RarityOrder, best.Rarity) >= 2 ? "gold" : "loot");
        return (msg, kind, new CraftResultDto("chest:" + chest.Id, got[0], new() { new(chest.Id, opened) }, got));
    }

    /// <summary>Mở 1 rương; null = hành trang đầy (rương được giữ lại).</summary>
    private ItemQtyDto? OpenOne(Player p, ItemDef chest, Random? random, out List<ItemQtyDto> bonus)
    {
        bonus = new();
        var reward=ChestRewards.Roll(p.Realm,chest.Id,random ?? Random.Shared,GameData.ChestDiff(chest.Id),p.Chapter);   // theo mức của rương, không theo mức đang đánh
        var item=reward.Item;var n=reward.Qty;
        p.Add(chest.Id, -1);
        var added = TryAddLoot(p, item, n);
        if (added < n)
        {
            if (added > 0) p.Add(item, -added);
            p.Add(chest.Id, 1);
            return null;
        }
        // Rương Boss Địa Ngục: thêm 1 phần thưởng phụ (Thiên Giới: 2); hành trang đầy thì bỏ phần phụ, không chặn việc mở rương.
        for (var b = GameData.BossChestBonusCount(GameData.ChestDiff(chest.Id)); b > 0; b--)
        {
            if (ChestRewards.RollBonus(p.Realm, chest.Id, random ?? Random.Shared, GameData.ChestDiff(chest.Id), p.Chapter) is not { } extra) break;
            var got = TryAddLoot(p, extra.Item, extra.Qty);
            if (got < extra.Qty) { if (got > 0) p.Add(extra.Item, -got); } else bonus.Add(new ItemQtyDto(extra.Item, extra.Qty));
        }
        return new ItemQtyDto(item, n);
    }

    /// <summary>Dùng vật phẩm tiêu hao (đan dược hồi linh khí).</summary>
    public (string msg, string kind) Use(Player p, string itemId, int n = 1)
    {
        if (GameData.ItemById.TryGetValue(itemId, out var el) && el.Type == "elixir") return UseElixir(p, el, n);
        if (!GameData.ItemById.TryGetValue(itemId, out var def) || def.UseQiSeconds <= 0)
            throw new GameException("Đan dược chỉ dùng khi đột phá.");
        if (p.Count(itemId) < 1) throw new GameException("Không có vật phẩm này trong hành trang.");
        if (n < 0) throw new GameException("Số lượng không hợp lệ.");
        var cap = QiReq(p);
        if (p.Qi >= cap) throw new GameException("Tu vi đã đầy bình cảnh, không tiêu hao đan.");
        var gain = Rate(p) * def.UseQiSeconds;
        if (gain <= 0) throw new GameException("Chưa thể nhận thêm tu vi, không tiêu hao đan.");
        var available = p.CountInt(itemId);
        var limit = n == 0 ? available : Math.Min(n, available);
        var before = p.Qi;
        if (IsBoNguyen(itemId))   // không giới hạn lượt, hiệu quả giảm theo giờ tu luyện đã nhận trong ngày
        {
            var now = DateTimeOffset.UtcNow;
            var need = (double)(cap - p.Qi);
            double from = BoNguyenSecondsToday(p, now), at = from, got = 0;
            var used = 0;
            while (used < limit && got < need * (1 - 1e-12))   // dừng khi đầy tu vi, giữ đan còn dư
            {
                got += Rate(p) * BoNguyenEffectiveSeconds(at, def.UseQiSeconds);
                at += def.UseQiSeconds; used++;
            }
            p.Qi = Math.Min(cap, p.Qi + QiOf(got));
            p.Add(itemId, -used);
            BoNguyenRecord(p, at - from, now);
            var st = BoNguyenState(p, now);
            return Log(p, $"Dùng {used:N0} {def.Name}: +{Math.Floor(p.Qi - before):N0} tu vi. Hiệu quả Bổ Nguyên Đan hôm nay còn {st.EfficiencyPct}%.", "good");
        }
        var usedN = Math.Min(limit, (int)Math.Min(available, Math.Ceiling((double)(cap - p.Qi) / gain)));
        p.Qi = Math.Min(cap, p.Qi + QiOf(gain * usedN));
        p.Add(itemId, -usedN);
        return Log(p, $"Dùng {usedN:N0} {def.Name}: +{Math.Floor(p.Qi - before):N0} tu vi.", "good");
    }

    /// <summary>Dùng đan đặc biệt: Tẩy Tủy Đan (tẩy công pháp, hoàn điểm) · Phá Chướng Đan (+tỉ lệ đột phá đại cảnh giới).</summary>
    private (string msg, string kind) UseElixir(Player p, ItemDef def, int n = 1)
    {
        if (p.Count(def.Id) < 1) throw new GameException("Không có vật phẩm này trong hành trang.");
        if (PermanentPillData.ById.ContainsKey(def.Id))
        {
            var (pm, pk) = PermanentPillData.Use(p, def.Id, n);
            return Log(p, pm, pk);
        }
        if (SupportPills.Is(def.Id))
        {
            var (bm, bk) = SupportPills.Use(p, def.Id, n, DateTime.UtcNow);
            return Log(p, bm, bk);
        }
        if (def.Id == SpecialPillData.HoDao || def.Id == SpecialPillData.BanDao) return UseSpecialPill(p, def, n);
        if (def.Id == "ngo_dao_dan")                                  // dùng nhiều viên một lần (n = 0: dùng hết)
        {
            if (p.Realm < def.MinRealm) throw new GameException("Ngộ Đạo Đan chỉ dùng được từ cảnh giới Nguyên Anh.");
            if (n < 0) throw new GameException("Số lượng không hợp lệ.");
            var used = n == 0 ? p.CountInt(def.Id) : Math.Min(n, p.CountInt(def.Id));
            p.ElixirPoints += used;
            p.Add(def.Id, -used);
            return Log(p, $"Dùng {(used > 1 ? $"{used:N0} " : "")}{def.Name}: +{used:N0} điểm công pháp vĩnh viễn.", "gold");
        }
        if (def.Id == "tay_tuy_dan")
        {
            var refund = SkillPointsSpent(p);
            if (refund <= 0) throw new GameException("Chưa lĩnh ngộ công pháp nào để tẩy.");
            p.SetSkillLevels(new());                                   // linh căn bẩm sinh tự giữ cấp 1 (SkillLevels)
            var lv = SkillLevels(p);
            p.SkillSlots = string.Join(',', p.Slots().Select(id => id.Length > 0 && SkillData.ById.TryGetValue(id, out var sk)
                && (sk.Tree == "basic" || lv.GetValueOrDefault(id) > 0) ? id : ""));
            p.Add(def.Id, -1);
            return Log(p, $"Dùng {def.Name}: kinh mạch gột sạch, hoàn lại {refund} điểm kỹ năng để lĩnh ngộ lại.", "gold");
        }
        var r = GameData.BreakPillRealm(def.Id);
        if (r >= 0)
        {
            if (p.Realm != r)
                throw new GameException($"{def.Name} chỉ dùng được ở cảnh giới {GameData.Realms[r].Name}.");
            if (IsPeak(p) && NextRealm(p) is null) throw new GameException("Đã đạt cảnh giới cao nhất.");
            if (Chance(p) >= .95) throw new GameException("Tỉ lệ đột phá đã đạt tối đa, không tiêu hao đan.");
            if (p.PillBonus >= GameData.BreakPillMax - 1e-9)
                throw new GameException($"Dược lực đã đạt tối đa +{GameData.BreakPillMax * 100:0}%, đột phá trước rồi dùng tiếp.");
            var need = GameData.BreakPillCost(r, p.PillBonus);
            if (p.Count(def.Id) < need) throw new GameException($"Lần dùng này cần {need} viên {def.Name} (đang có {p.CountInt(def.Id)}).");
            p.PillBonus = Math.Round(Math.Min(GameData.BreakPillMax, p.PillBonus + GameData.BreakPillStep(r)), 3);
            p.Add(def.Id, -need);
            return Log(p, $"Dùng {need} {def.Name}: đang cộng {(p.PillBonus * 100).ToString("0.#", System.Globalization.CultureInfo.InvariantCulture)} điểm % cho lần đột phá kế tiếp (tối đa +{GameData.BreakPillMax * 100:0} điểm %, trần tổng 95%).", "good");
        }
        throw new GameException("Đan này chưa dùng được.");
    }

    /// <summary>Trang phục đang hiệu lực: bỏ qua skin không còn tồn tại hoặc chưa đủ cảnh giới (vd. admin hạ cảnh giới).</summary>
    private static string CurrentSkin(Player p) =>
        GameData.SkinById.TryGetValue(p.Skin ?? "", out var s) && SkinWearable(p, s) ? s.Id : "";
    private static string CurrentGender(Player p) =>
        GameData.SkinById.TryGetValue(CurrentSkin(p), out var s) ? s.Gender : p.Gender == "female" ? "female" : "male";

    public (string msg, string kind) SetGender(Player p, string? gender)
    {
        if (gender is not ("male" or "female")) throw new GameException("Giới tính không hợp lệ.");
        var current = CurrentSkin(p);
        if (GameData.SkinById.TryGetValue(current, out var s) && s.Gender != gender)
        {
            var counterpart = gender == "female" ? s.Id + "_nu" : s.Id.Replace("_nu", "");
            p.Skin = GameData.SkinById.TryGetValue(counterpart, out var next) && SkinWearable(p, next) ? next.Id : "";
        }
        else if (current.Length == 0) p.Skin = "";
        p.Gender = gender;
        return (gender == "female" ? "Đã chuyển ngoại hình nữ." : "Đã chuyển ngoại hình nam.", "");
    }
    private static IEnumerable<string> UnlockedSkins(Player p) => (p.SkinsUnlocked ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries);
    /// <summary>Trang phục không cần rương thì luôn mở; cần rương thì phải đã mở rương đó.</summary>
    private static bool SkinOpen(Player p, SkinDef s) => s.UnlockItem is null || UnlockedSkins(p).Contains(s.Id);
    /// <summary>Mặc được: trang phục mở bằng rương thì không cần cảnh giới; trang phục theo cảnh giới thì phải đạt MinRealm.</summary>
    private static bool SkinWearable(Player p, SkinDef s) => SkinOpen(p, s) && (s.UnlockItem is not null || p.Realm >= s.MinRealm);

    /// <summary>Mở rương trang phục: mở khóa vĩnh viễn trang phục tương ứng, tốn 1 rương.</summary>
    private (string msg, string kind) OpenSkinChest(Player p, string itemId)
    {
        if (p.Count(itemId) < 1) throw new GameException("Không có rương này trong hành trang.");
        var s = GameData.Skins.FirstOrDefault(x => x.UnlockItem == itemId) ?? throw new GameException("Rương trang phục này chưa gắn với trang phục nào.");
        if (SkinOpen(p, s)) throw new GameException($"Đã mở khóa {s.Name}; rương được giữ nguyên.");
        p.SkinsUnlocked = string.Join(',', UnlockedSkins(p).Append(s.Id));
        p.Add(itemId, -1);
        return Log(p, $"Mở {GameData.ItemById[itemId].Name}: mở khóa trang phục {s.Name}, mặc được ngay.", "gold");
    }

    /// <summary>Đổi trang phục (rỗng = tự đổi theo cảnh giới).</summary>
    public (string msg, string kind) SetSkin(Player p, string? skin)
    {
        skin ??= "";
        if (skin.Length == 0) { p.Gender = CurrentGender(p); p.Skin = ""; return ("Trang phục: tự đổi theo cảnh giới.", ""); }
        if (!GameData.SkinById.TryGetValue(skin, out var s)) throw new GameException("Trang phục không tồn tại.");
        if (!SkinOpen(p, s)) throw new GameException($"Mở {GameData.ItemById[s.UnlockItem!].Name} để dùng trang phục {s.Name}.");
        if (!SkinWearable(p, s)) throw new GameException($"Cần đạt cảnh giới {GameData.Realms[s.MinRealm].Name} để mặc {s.Name}.");
        p.Skin = s.UnlockItem is null && s.HeroStand == Realm(p).HeroStand ? "" : s.Id;
        p.Gender = s.Gender;
        return ($"Đã thay trang phục {s.Name}.", "");
    }

    /// <summary>Bỏ vật phẩm khỏi túi.</summary>
    public (string msg, string kind) Drop(Player p, string itemId, int n, int copy = 0)
    {
        if (!GameData.ItemById.TryGetValue(itemId, out var def)) throw new GameException("Vật phẩm không tồn tại.");
        if (def.Slot is not null && (copy < 0 || copy >= p.Count(itemId))) throw new GameException("Món trang bị đã chọn không còn trong túi.");
        n = Math.Clamp(n, 1, p.CountInt(itemId) - (def.Slot is not null ? copy : 0));
        if (p.Count(itemId) < 1) throw new GameException("Không có vật phẩm này trong hành trang.");
        p.Add(itemId, -n, def.Slot is not null ? copy : 0);
        return ($"Đã bỏ {n} {def.Name}.", "");
    }

    /// <summary>Bán trang bị trong hành trang lấy linh thạch (món đang mặc không bán được).</summary>
    public (string msg, string kind) Sell(Player p, string itemId, int n, int copy = 0)
    {
        if (!GameData.ItemById.TryGetValue(itemId, out var def) || def.Sell <= 0) throw new GameException("Vật phẩm này không bán được.");
        if (p.Count(itemId) < 1) throw new GameException("Không có món này trong hành trang.");
        if (def.Slot is not null && (copy < 0 || copy >= p.Count(itemId))) throw new GameException("Món trang bị đã chọn không còn trong túi.");
        n = Math.Clamp(n, 1, p.CountInt(itemId) - (def.Slot is not null ? copy : 0));
        var gain = (decimal)def.Sell * n;
        p.Add(itemId, -n, def.Slot is not null ? copy : 0);
        p.Add("linh_thach", gain);
        RecordQuestEvent(p, NewbieQuestData.EvSell);
        return Log(p, $"Bán {(n > 1 ? n + " " : "")}{def.Name}: +{gain:N0} linh thạch.", "loot");
    }

    /// <summary>Bán hết trang bị trong hành trang có độ hiếm từ maxRarity trở xuống (0 = Phàm cấp … 4 = Thiên cấp).</summary>
    /// <summary>Bán hàng loạt theo độ hiếm (≤ maxRarity). gearOnly: chỉ trang bị.
    /// items: giới hạn trong các món "id:số,id:số" (vd. trang hành trang đang xem); null = cả hành trang.
    /// Đồ đang mặc không nằm trong hành trang nên không bao giờ bị bán.</summary>
    /// pick: các món người chơi tự chọn (chọn nhiều trong hành trang).
    public (string msg, string kind) SellBulk(Player p, int maxRarity, bool gearOnly = false, string? items = null, bool pick = false)
    {
        Dictionary<string, decimal>? scope = null;
        if (!string.IsNullOrWhiteSpace(items))
        {
            scope = new();
            foreach (var part in items.Split(',', StringSplitOptions.RemoveEmptyEntries))
            {
                var kv = part.Split(':');
                if (kv.Length == 2 && decimal.TryParse(kv[1], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var c) && c > 0) scope[kv[0]] = scope.GetValueOrDefault(kv[0]) + Math.Floor(c);
            }
        }
        var owned = p.Inventory.Where(i => i.Count > 0 && !GemData.IsGem(i.ItemId))
            .ToDictionary(i => i.ItemId, i => i.Count);
        foreach (var (id, n) in GemData.GetVault(p)) if (n > 0) owned[id] = n;
        var list = owned.Where(i => GameData.ItemById.TryGetValue(i.Key, out var d) && d.Sell > 0
                && (!gearOnly || d.Slot is not null)
                && (pick || d.Tier == 0)
                && (pick || d.Type != "skin")
                && (pick || d.Type != "stone") && i.Key != "linh_thach"   // bán theo độ hiếm không đụng tới linh thạch (tiền tệ)
                && (scope is null || scope.ContainsKey(i.Key))
                && Array.IndexOf(GameData.RarityOrder, d.Rarity) <= maxRarity)
            .Select(i => (ItemId: i.Key, Count: i.Value)).ToList();
        decimal count = 0, gain = 0;
        foreach (var i in list)
        {
            var d = GameData.ItemById[i.ItemId];
            var n = scope is null ? i.Count : Math.Min(i.Count, scope[i.ItemId]);
            count += n; gain += d.Sell * n;
        }
        if (count == 0) throw new GameException(gearOnly ? "Không có trang bị nào để bán." : "Không có món nào để bán.");
        foreach(var i in list){var n=scope is null?i.Count:Math.Min(i.Count,scope[i.ItemId]);p.Add(i.ItemId,-n);}
        p.Add("linh_thach", gain);
        RecordQuestEvent(p, NewbieQuestData.EvSell);
        return Log(p, $"Bán {count} {(gearOnly ? "món trang bị" : "món")}{(scope is null ? "" : pick ? " đã chọn" : " (trang đang xem)")}: +{gain:N0} linh thạch.", "loot");
    }

    /// <summary>Cấp hiển thị: đếm liên tục qua các tầng/kỳ của mọi cảnh giới.</summary>
    public static int Level(Player p) => GameData.Realms.Take(p.Realm).Sum(r => r.Stages.Length) + p.Stage + 1;

    public (string msg, string kind) Unequip(Player p, string slotId)
    {
        var slot = p.Equipment.FirstOrDefault(e => e.Slot == slotId) ?? throw new GameException("Ô này đang trống.");
        if (BagUsed(p) >= BagCap(p)) throw new GameException("Hành trang đầy, không tháo được.");
        var sockets = GemData.GetSlots(p);
        var outgoing = sockets.GetValueOrDefault(slotId) ?? new GemSlotData();
        var bagIndex = p.CountInt(slot.ItemId);
        sockets.Remove(slotId);
        GemData.SetSlots(p, sockets);
        p.Add(slot.ItemId, 1);
        GemData.StoreBagCopy(p, slot.ItemId, bagIndex, outgoing);
        p.Equipment.Remove(slot);
        db?.Equipment.Remove(slot);
        return ($"Đã tháo {GameData.ItemById[slot.ItemId].Name}.", "");
    }

    public (string msg, string kind) Advance(Player p, Random? random = null)
    {
        var r = Realm(p);
        if (p.Qi < QiReq(p)) throw new GameException("Tu vi chưa đủ.");
        var cost = TargetCost(p);

        var peak = IsPeak(p);
        var next = peak ? NextRealm(p) ?? throw new GameException("Đã đạt cảnh giới cao nhất.") : r;
        var target = peak ? next.Name : $"{r.Name} {r.Stages[p.Stage + 1]}";
        if (!Alchemy.Has(p, cost)) throw new GameException(cost.TryGetValue(r.BossItem, out var need) && p.Count(r.BossItem) < need
            ? $"Thiếu {GameData.ItemById[r.BossItem].Name} ({p.Count(r.BossItem)}/{need}): " + (r.BossItem == GameData.ThaiAtCore ? $"đánh bại Boss Thiên Giới từ tầng {EndlessData.ThaiAtCoreFloor} trở lên để nhận." : $"đánh bại Boss {(GameData.ChapterDropping(r.BossItem)?.Boss.Name ?? r.Boss.Name)} (chương {(GameData.ChapterDropping(r.BossItem)?.Index ?? p.Realm) + 1}{(GameData.BossItemDifficulty(r.BossItem) > 0 ? " · " + GameData.DiffNames[GameData.BossItemDifficulty(r.BossItem)] : "")}) để nhận.")
            : "Thiếu vật liệu.");
        var now = DateTime.UtcNow;
        if (p.Cheat("break")) { p.DebuffUntil = p.BreakCooldownUntil = DateTime.MinValue; }   // admin: bỏ điều tức
        if (now < p.DebuffUntil) throw new GameException($"Kinh mạch còn hỗn loạn sau tẩu hỏa nhập ma, cần điều tức thêm {Math.Ceiling((p.DebuffUntil - now).TotalSeconds)} giây.");
        if (now < p.BreakCooldownUntil) throw new GameException($"Khí tức chưa ổn định, chờ thêm {Math.Ceiling((p.BreakCooldownUntil - now).TotalSeconds)} giây.");
        var chance = Chance(p);
        var roll = (random ?? Random.Shared).NextDouble();

        if (roll >= chance)
        {
            // thất bại: mất toàn bộ nguyên liệu, kể cả yêu hạch Boss
            Alchemy.Pay(p, cost);
            var major = peak && roll >= 1 - (1 - chance) * GameData.BreakMajorShare;
            var loss = major ? GameData.BreakMajorLoss : GameData.BreakFailLoss;
            var guarded = SpecialPillData.HoDaoActive(p);   // Hộ Đạo Đan: không mất tu vi, không tẩu hỏa nhập ma
            if (guarded) { SpecialPillData.SetHoDao(p, false); loss = 0; }
            p.Qi = Math.Max(0, p.Qi - QiReq(p) * CombatNumber.Factor(loss));
            p.Bonus = Math.Round(p.Bonus + GameData.BreakFailBonus, 2);
            p.BreakCooldownUntil = now.AddSeconds(major ? GameData.BreakMajorCooldown : GameData.BreakFailCooldown);
            if (major && !guarded) p.DebuffUntil = now.AddSeconds(GameData.DebuffSeconds);
            if (guarded) return Log(p, $"Đột phá {target} thất bại, Hộ Đạo Đan hộ trì: không tổn tu vi, không tẩu hỏa nhập ma. Lần sau +{p.Bonus * 100:0}% tỉ lệ.", "bad");
            return Log(p, major
                ? $"Tẩu hỏa nhập ma! Đột phá {target} thất bại, tổn {loss * 100:0}% tu vi, suy yếu {GameData.DebuffSeconds / 60:0} phút. Lần sau +{p.Bonus * 100:0}% tỉ lệ."
                : $"Linh khí phản phệ, đột phá {target} thất bại. Tổn {loss * 100:0}% tu vi, lần sau +{p.Bonus * 100:0}% tỉ lệ.", major ? "major" : "bad");
        }

        Alchemy.Pay(p, cost);   // đan tiến giai: dùng viên phẩm cao nhất trước
        if (!peak)
        {
            p.Stage++; p.Qi = 0; p.Bonus = 0; p.PillBonus = 0;
            return Log(p, $"Đột phá thành công: {r.Name} {r.Stages[p.Stage]}, +{SkillData.PointsForBreak(false)} điểm kỹ năng.", "good");
        }
        {
            // The final two realms keep the selected costume; they do not unlock outfits.
            if (p.Realm < 7 && GameData.SkinById.TryGetValue(p.Skin ?? "", out var outfit) && outfit.UnlockItem is null)
                p.Skin = "";
            p.Realm++;
            p.Stage = 0;
            p.Qi = 0;
            p.Bonus = 0;
            p.PillBonus = 0;
            p.ExploreReadyAt = DateTime.UtcNow.AddSeconds(ExploreSeconds(p));
            ChatSystem($"Thiên địa chấn động! {p.Name} đột phá thành công {next.Name}.");
            return Log(p, $"Thiên địa dị tượng! Đột phá thành công cảnh giới {next.Name}, +{SkillData.PointsForBreak(true)} điểm kỹ năng.", "gold");
        }
    }

    /// <summary>Thay đổi khi đột phá kế tiếp: chỉ số gốc, tốc độ tu luyện, ô hành trang, ô trang bị và chỉ số phụ mới mở.</summary>
    private static BreakPreviewDto BreakPreview(Player p)
    {
        var r = Realm(p);
        var next = IsPeak(p) ? NextRealm(p) : r;
        if (next is null) return new BreakPreviewDto(0, 0, 0, 0, 0, Array.Empty<string>(), Array.Empty<string>());
        var ns = IsPeak(p) ? 0 : p.Stage + 1;
        var a = GameData.BaseStats(r, p.Stage); var b = GameData.BaseStats(next, ns);
        var rate = GameData.QiRate(r, p.Stage); var rate2 = GameData.QiRate(next, ns);
        var slots = next.EquipSlots.Except(r.EquipSlots).Select(s => GameData.Slots.First(x => x.Id == s).Name).ToArray();
        var stats = next == r ? Array.Empty<string>() : GameData.ExtraStats.Where(x => x.MinRealm == p.Realm + 1).Select(x => x.Name).ToArray();
        return new BreakPreviewDto(b.Hp - a.Hp, b.Atk - a.Atk, b.Def - a.Def, Math.Round((rate2 / rate - 1) * 100), next.BagSlots - r.BagSlots, slots, stats,
            SkillData.PointsForBreak(next != r));
    }

    // ================= Admin mode =================

    public static readonly string[] AdminFlags = { "god", "break", "fast", "fast05", "fast2", "fast3", "fast5", "boss", "map", "petevo", "kyduyen" };
    public async Task<(string? msg, string? kind)> AdminClearDataFlagAsync(Player p, string? targetId = null)
    {
        if (!Player.AdminEnabled) throw new GameException("Chỉ admin được gỡ cờ dữ liệu.");
        if (!string.IsNullOrWhiteSpace(targetId))
        {
            if (!Guid.TryParse(targetId, out var target) || target == Guid.Empty) throw new GameException("ID người chơi không hợp lệ.");
            if (target != p.Id)
            {
                if (lb is null) throw new GameException("Chưa cấu hình bảng xếp hạng online.");
                await lb.ClearDataFlagAsync(target);
                var local = await db.Players.SingleOrDefaultAsync(x => x.Id == target);
                if (local is not null) local.Flagged = false;
                Forget(target);   // nhân vật khác bị sửa ngoài cây của nó trong cache
                return Log(p, $"[Admin] Đã gỡ cờ cảnh báo dữ liệu cho người chơi {target}.", "good");
            }
        }
        if (lb is not null) await lb.ClearDataFlagAsync(p);
        p.Flagged = false;
        return Log(p, "[Admin] Đã gỡ cờ cảnh báo dữ liệu. Giữ nguyên trạng thái từng sử dụng admin.", "good");
    }
    /// <summary>Tốc độ thám hiểm: cờ admin (×0.5 / ×2 / ×3 / ×5; "fast" cũ = ×3) thắng; không có cờ thì Gói Tốc Hành đang bật = ×2.</summary>
    private static double FastMult(Player p) => p.Cheat("fast5") ? 5 : p.Cheat("fast3") || p.Cheat("fast") ? 3 : p.Cheat("fast2") ? 2 : p.Cheat("fast05") ? .5
        : p.Speed2 && p.Speed2On ? 2 : 1;

    /// <summary>Bật / tắt thám hiểm ×2 của Gói Tốc Hành.</summary>
    public (string msg, string kind) SetSpeed2(Player p, bool on)
    {
        if (!p.Speed2) throw new GameException("Cần mở Gói Tốc Hành ở Tạp Hóa VIP.");
        if (p.Speed2On == on) return Log(p, on ? "Thám hiểm ×2 đang bật." : "Thám hiểm ×2 đang tắt.", "good");   // không đổi thì không khởi động lại chuyến
        p.Speed2On = on;
        p.ExploreReadyAt = DateTime.UtcNow.AddSeconds(ExploreSeconds(p));   // chuyến mới theo tốc độ mới
        return Log(p, on ? "Thám hiểm ×2: bật." : "Thám hiểm ×2: tắt.", "good");
    }

    /// <summary>Lệnh admin: give · petkit · petstar · stones · qi · realm · clearcd · points · maxfire · resetskills · resetall · unlock · explore · flag · kyduyen · shopreset.</summary>
    public (string msg, string kind) AdminAction(Player p, string action, string? arg, int n)
    {
        n = Math.Clamp(n, 1, 1_000_000_000);
        // mọi lệnh admin (trừ reset về từ đầu) loại nhân vật khỏi bảng xếp hạng
        if (action != "resetall" && board is null) p.Tainted = true;
        switch (action)
        {
            case "give":
                if (arg is null || !GameData.ItemById.TryGetValue(arg, out var it)) throw new GameException("Vật phẩm không tồn tại.");
                p.Add(arg, n);
                return Log(p, $"[Admin] +{n:N0} {GameData.Label(it)}.", "good");
            case "petkit":
                // mọi Thú Đản + đan dược / nguyên liệu linh thú, mỗi loại n cái
                foreach (var pi in PetData.Items.Concat(PetTraining.Items)) p.Add(pi.Id, n);
                return Log(p, $"[Admin] +{n:N0} mỗi loại Thú Đản, đan dược và trang bị linh thú ({PetData.Items.Length + PetTraining.Items.Length} loại).", "good");
            case "gemkit":
                foreach (var gi in GemData.Items) p.Add(gi.Id, n);
                return Log(p, $"[Admin] +{n:N0} Tinh Thạch ({GemData.Items.Count} loai).", "good");
            case "petstar":
                return AdminPetStar(p, arg, n);
            case "petlevel":
                return AdminPetLevel(p, arg, n);
            case "giveset":
            {
                // arg = "<tên bộ>|<phẩm 0–3>": nhận n món mỗi loại của cả bộ (kể cả pháp bảo trong bộ) ở phẩm đã chọn
                var parts = (arg ?? "").Split('|');
                if (parts.Length != 2 || !int.TryParse(parts[1], out var q) || q < 0 || q >= GameData.QualityMult.Length) throw new GameException("Bộ / phẩm không hợp lệ.");
                var bases = GameData.GearBases.Where(b => b.Set == parts[0]).ToList();
                if (bases.Count == 0) throw new GameException("Bộ trang bị không tồn tại.");
                foreach (var b in bases) p.Add(GameData.GearId(b, q), n);
                return Log(p, $"[Admin] +{n:N0} bộ {parts[0]} [cấp {GameData.GearLevelOf(bases[0])} · {GameData.QualityName[q]}] ({bases.Count} món).", "good");
            }
            case "eventpts":
                SyncEvent(p);
                p.EventPoints += n;
                return Log(p, $"[Admin] +{n:N0} điểm sự kiện Thiên Cơ (đang có {p.EventPoints:N0}).", "good");
            case "kyduyen":
            {
                // kích hoạt kỳ duyên ngay: bật cờ "kyduyen" (khung giờ hiện tại luôn mở), mở lại khung; arg = id kỳ duyên muốn gặp, trống = theo khung giờ
                var pick = string.IsNullOrEmpty(arg) ? null : KyDuyen.Encounters.FirstOrDefault(x => x.Id == arg) ?? throw new GameException("Kỳ duyên không tồn tại.");
                var set = p.Admin.Split(',', StringSplitOptions.RemoveEmptyEntries).Where(f => !f.StartsWith(KyDuyenPickFlag) && !f.StartsWith(KyDuyenAtFlag)).ToHashSet();
                set.Add("kyduyen");
                if (pick is not null) set.Add(KyDuyenPickFlag + pick.Id);
                set.Add(KyDuyenAtFlag + (EventNow ?? DateTimeOffset.UtcNow).ToUnixTimeSeconds() / 60);   // khung đủ 10 phút tính từ lúc bấm
                p.Admin = string.Join(',', set);
                p.KyDuyenKey = "";
                return Log(p, $"[Admin] Kích hoạt kỳ duyên{(pick is null ? " theo khung giờ" : $": {pick.Title}")}.", "good");
            }
            case "stones":
                p.Add("linh_thach", n);
                return Log(p, $"[Admin] +{n:N0} linh thạch.", "good");
            case "qi":
                p.Qi = QiReq(p);
                return Log(p, "[Admin] Tu vi đầy bình cảnh.", "good");
            case "realm":
            {
                var parts = (arg ?? "").Split(':');
                if (parts.Length != 2 || !int.TryParse(parts[0], out var ri) || !int.TryParse(parts[1], out var si)
                    || ri < 0 || ri >= GameData.Realms.Count || si < 0 || si >= GameData.Realms[ri].Stages.Length)
                    throw new GameException("Cảnh giới / tầng không hợp lệ.");
                p.Realm = ri; p.Stage = si; p.Qi = 0; p.Bonus = 0; p.PillBonus = 0;
                p.ExploreReadyAt = DateTime.UtcNow.AddSeconds(ExploreSeconds(p));
                foreach (var e in p.Equipment.Where(e => !Realm(p).EquipSlots.Contains(e.Slot)).ToList()) { p.Add(e.ItemId, 1); p.Equipment.Remove(e); db.Equipment.Remove(e); }
                return Log(p, $"[Admin] Chuyển tới {Realm(p).Name} {Realm(p).Stages[si]}.", "gold");
            }
            case "alchemymax":
                p.AlchemyExp = Alchemy.ExpAt(Alchemy.MaxRank);
                return Log(p, $"[Admin] Luyện đan đầy cấp: {Alchemy.RankName(Alchemy.MaxRank)}.", "good");
            case "clearcd":
                p.BreakCooldownUntil = p.DebuffUntil = DateTime.MinValue;
                return Log(p, "[Admin] Đã xóa điều tức và suy yếu.", "good");
            case "points":
                p.AdminPoints += n;
                return Log(p, $"[Admin] +{n} điểm kỹ năng.", "good");
            case "maxfire":
            case "maxskill":
            {
                // học tối đa cây kỹ năng một hệ (arg = id hệ, "all" = mọi hệ đã mở); maxfire giữ cho nút cũ = Hỏa
                var el = action == "maxfire" ? "hoa" : arg ?? "";
                var picked = SkillData.Elements.Where(e => e.Open && (el == "all" || e.Id == el)).ToArray();
                if (picked.Length == 0) throw new GameException("Hệ công pháp không hợp lệ.");
                var lv = SkillLevels(p);
                foreach (var e in picked)
                {
                    CultivationManuals.Unlock(p, e.Id);
                    foreach (var s in SkillData.Skills.Where(s => s.Element == e.Id)) { lv[s.Id] = s.MaxLv; if (s.Book != "") PassiveBooks.Learn(p, s); }
                }
                p.SetSkillLevels(lv);
                if (SkillPoints(p) < 0) p.AdminPoints += -SkillPoints(p);
                return Log(p, $"[Admin] Học tối đa toàn bộ cây {(el == "all" ? "mọi hệ" : picked[0].Name + " hệ")}.", "good");
            }
            case "resetskills":
                p.SetSkillLevels(new Dictionary<string, int> { [SkillData.StartSkill] = 1 });
                p.SkillSlots = "";
                p.AdminPoints = 0;                                   // về đúng số điểm kiếm được
                return Log(p, "[Admin] Đã reset cây kỹ năng, hoàn toàn bộ điểm.", "good");
            case "petmax":
                foreach(var pet in p.Pets){pet.Level=PetData.AdminLevelCap;pet.Exp=0;pet.Form=2;pet.Realm=PetData.MaxRealm;}
                return Log(p,$"[Admin] Linh thú đạt cấp {PetData.AdminLevelCap}, thần thú.","gold");
            case "resetall":
            {
                // về đúng trạng thái nhân vật mới tạo: giữ Id, tên, ngày tạo và cờ admin mode
                var now = DateTime.UtcNow;
                p.StarterChosen = false;
                p.NewbieQuestStep = 0; p.NewbieQuestCount = 0;
                p.Realm = 0; p.Stage = 0; p.Qi = 0; p.Bonus = 0; p.PillBonus = 0; p.LearnedManuals = ""; p.ManualProgress = ""; p.ManualVersion = 1; p.ActiveManual = "";
                p.Area = 1; p.AreaMax = 1; p.Chapter = 0; p.ChapterMax = 0; p.Diff = 0; p.DiffProg = ""; p.Cleared = ""; p.BossKills = 0;
                p.BreakCooldownUntil = p.DebuffUntil = DateTime.MinValue;
                p.Skills = ""; p.SkillSlots = ""; p.AdminPoints = 0; p.Redeemed = ""; p.SpinHistory = ""; p.SkinsUnlocked = "";
                p.SpinPityUsed = p.PetSpinPityUsed = 0;
                p.Hatch=""; db.Pets.RemoveRange(p.Pets); p.Pets.Clear();
                p.ElixirPoints = 0;
                p.AlchemyExp = 0; p.RefineRecipe = -1; p.RefineLeft = 0; p.RefineCatalyst = false;
                p.RefineStartAt = p.RefineEndAt = now; p.LastRefine = ""; p.LastRefineAt = DateTime.MinValue;
                p.BodyHp = 0; p.BodyDef = 0;
                p.GemVault = ""; p.GemSlots = ""; p.ForgeLevels = ""; p.ForgeState = ""; p.DongPhuState = "";
                p.KyDuyenKey = ""; p.ThienThu = ""; p.DaoTam = 0;
                p.LastTickAt = now;
                foreach (var e in p.Equipment.ToList()) { p.Equipment.Remove(e); db.Equipment.Remove(e); }
                // giữ lại dòng của vật phẩm khởi đầu (tránh EF theo dõi trùng khóa khi xóa rồi thêm lại), xóa phần còn lại
                foreach (var i in p.Inventory.Where(i => !GameData.StartingInventory.ContainsKey(i.ItemId)).ToList()) { p.Inventory.Remove(i); db.Inventory.Remove(i); }
                foreach (var i in p.Inventory) i.Count = 0;
                foreach (var (item, cnt) in GameData.StartingInventory) p.Add(item, cnt);
                p.Logs.Clear();
                db.Logs.Where(l => l.PlayerId == p.Id).ExecuteDelete();
                playerCache?.ForgetLogs(p.Id);
                p.ExploreReadyAt = now.AddSeconds(ExploreSeconds(p));
                p.Flagged = false;                // tu lại từ đầu: bỏ dấu "từng mở bằng bản cũ"
                p.Tainted = board is null && p.Admin.Length > 0;   // tu lại từ đầu sạch (không còn cờ admin) → được lên bảng xếp hạng lại
                AddLog(p, "Đạo tâm vừa khởi. Nhân vật sẽ tự đi thám hiểm, nhặt linh tài và tích tu vi.");
                return Log(p, "[Admin] Đã reset nhân vật về từ đầu.", "gold");
            }
            case "unlock":
            {
                // mở hết ải chương đang đánh; đang ở chương cao nhất đã mở và đã mở hết ải thì mở thêm chương kế
                var c = Chap(p);
                if (p.Diff > 0)                                             // Khó / Ác mộng: mở hết ải chương đang đánh, đã mở hết thì đánh dấu đã hạ Boss (mở mức kế)
                {
                    if (MapAreaMax(p) >= GameData.AreasFor(p.Diff)) { MarkCleared(p, p.Diff, c.Index); return Log(p, $"[Admin] Đánh dấu đã hạ Boss chương {c.Index + 1} mức {GameData.DiffNames[p.Diff]}.", "good"); }
                    SetDiffProg(p, p.Diff, c.Index, GameData.AreasFor(p.Diff)); p.Add(c.KeyItem, 1);
                    return Log(p, $"[Admin] Mở toàn bộ ải {DiffTag(p)}{c.Index + 1}-1 → {c.Index + 1}-{GameData.AreasFor(p.Diff)}, +1 {GameData.ItemById[c.KeyItem].Name}.", "good");
                }
                if (p.Chapter == p.ChapterMax && p.AreaMax >= GameData.AreasFor(p.Diff) && !IsCleared(p, 0, c.Index)) { MarkCleared(p, 0, c.Index); }
                if (p.Chapter == p.ChapterMax && p.AreaMax >= GameData.AreasFor(p.Diff) && p.ChapterMax + 1 < GameData.OpenChapters) { p.ChapterMax++; p.AreaMax = 1; p.Chapter = p.ChapterMax; p.Area = 1; return Log(p, $"[Admin] Mở chương {p.ChapterMax + 1} · {Chap(p).Name}.", "good"); }
                if (p.Chapter == p.ChapterMax) p.AreaMax = GameData.AreasFor(p.Diff);
                p.Add(c.KeyItem, 1);
                return Log(p, $"[Admin] Mở toàn bộ ải {c.Index + 1}-1 → {c.Index + 1}-{GameData.AreasFor(p.Diff)}, +1 {GameData.ItemById[c.KeyItem].Name}.", "good");
            }
            case "shopreset":
                return AdminShopReset(p, DateTimeOffset.UtcNow);
            case "bicanhreset":   // Thái Hư Bí Cảnh: trả lượt hôm nay, bỏ lượt đang chơi
                p.BiCanhState = "";
                return ("Đã reset lượt Thái Hư Bí Cảnh.", "good");
            case "swarmreset":
                p.SwarmDay = "";
                p.SwarmEntries = p.SwarmClaims = 0;
                return Log(p, "[Admin] Đã đặt lại lượt Yêu Triều của nhân vật.", "good");
            case "explore":
                p.ExploreReadyAt = DateTime.UtcNow;
                return Log(p, "[Admin] Chuyến thám hiểm kết thúc ngay.", "good");
            case "flag":
            {
                if (arg is null || !AdminFlags.Contains(arg)) throw new GameException("Cờ admin không hợp lệ.");
                var set = p.Admin.Split(',', StringSplitOptions.RemoveEmptyEntries).ToHashSet();
                var on = set.Add(arg); if (!on) set.Remove(arg);
                var fast = arg.StartsWith("fast");
                if (fast && on) set.RemoveWhere(f => f.StartsWith("fast") && f != arg);   // ×0.5 / ×2 / ×3 / ×5: chỉ bật một mức
                if (arg == "kyduyen" && !on) set.RemoveWhere(f => f.StartsWith(KyDuyenPickFlag) || f.StartsWith(KyDuyenAtFlag));   // tắt kỳ duyên luôn mở: bỏ cả kỳ duyên đã chọn sẵn và giờ kích hoạt
                p.Admin = string.Join(',', set);
                if (fast) p.ExploreReadyAt = DateTime.UtcNow.AddSeconds(ExploreSeconds(p));
                if (arg == "map" && !on)                                    // tắt full bản đồ: đang đứng ở chương / ải chưa mở thật → về chỗ đã mở
                {
                    if (p.Diff > 0 && !ChapterOpen(p, p.Diff, p.Chapter))   // giữ map đang treo: bổ sung mốc đã hạ Boss thay vì ép về Thường
                    {
                        for (var d = 0; d < p.Diff; d++) for (var c = 0; c < GameData.OpenChapters; c++) MarkCleared(p, d, c);
                        for (var c = 0; c < p.Chapter; c++) MarkCleared(p, p.Diff, c);
                    }
                    if (!ChapterOpen(p, p.Diff, p.Chapter)) { p.Diff = 0; p.Chapter = Math.Clamp(p.Chapter, 0, p.ChapterMax); }
                    if (p.Area > MapAreaMax(p)) p.Area = MapAreaMax(p);
                }
                var name = arg == "god" ? "Bất tử" : arg == "break" ? "Đột phá luôn thành công" : arg == "boss" ? "Đánh Boss không cần chìa khóa"
                    : arg == "map" ? "Mở full bản đồ" : arg == "petevo" ? "Tiến hóa linh thú không cần điều kiện"
                    : $"Tốc độ thám hiểm ×{(arg == "fast" ? "3" : arg == "fast05" ? "0.5" : arg[4..])}";
                return Log(p, $"[Admin] {name}: {(on ? "BẬT" : "TẮT")}.", on ? "good" : "");
            }
            default: throw new GameException("Lệnh admin không tồn tại.");
        }
    }

    // ================= Công pháp =================

    public static Dictionary<string, int> SkillLevels(Player p)
    {
        var d = p.SkillLevels().Where(kv => SkillData.ById.TryGetValue(kv.Key, out var skill)
            && SkillData.Elements.Any(e => e.Id == skill.Element && e.Open)).ToDictionary(kv => kv.Key, kv => kv.Value);
        if (!d.ContainsKey(SkillData.StartSkill)) d[SkillData.StartSkill] = 1;   // linh căn bẩm sinh
        foreach (var b in PassiveBooks.LearnedSkills(p)) d.TryAdd(b.Id, 1);      // bị động đã học từ bí kíp: giữ tối thiểu cấp 1 (tẩy tủy không mất, cấp 1 miễn điểm vì Cost = 0)
        return d;
    }

    public static int SkillPointsSpent(Player p) =>
        SkillLevels(p).Sum(kv => SkillData.ById.TryGetValue(kv.Key, out var s) && s.Tree != "basic"   // đòn thường không dùng điểm
            ? Enumerable.Range(0, kv.Value).Sum(l => s.Id == SkillData.StartSkill && l == 0 ? 0 : s.CostAt(l)) : 0);

    public static int SkillPoints(Player p) => SkillData.PointsEarned(Level(p), p.Realm, p.BossKills) + p.ElixirPoints + p.AdminPoints - SkillPointsSpent(p);

    /// <summary>Nâng một kỹ năng lên 1 cấp: hệ đã mở, đủ cảnh giới, đủ kỹ năng tiền đề, đủ điểm.</summary>
    public (string msg, string kind) UpgradeSkill(Player p, string id)
    {
        if (!SkillData.ById.TryGetValue(id, out var s)) throw new GameException("Kỹ năng không tồn tại.");
        if (!CultivationManuals.IsUnlocked(p, s.Element)) throw new GameException("Cần học bí kíp công pháp của hệ này trước.");
        var lv = SkillLevels(p);
        if (s.Tree == "basic") throw new GameException($"{s.Name} là đòn đánh thường, luôn sẵn có, không dùng điểm kỹ năng.");
        if (PassiveBooks.Locked(p, s)) throw new GameException($"Cần dùng {GameData.ItemById[s.Book].Name} (bán ở Tạp Hóa VIP) để học {s.Name}.");
        var cur = lv.GetValueOrDefault(id);
        if (cur >= s.MaxLv) throw new GameException($"{s.Name} đã đạt cấp tối đa.");
        if (p.Realm < s.MinRealm) throw new GameException($"Cần cảnh giới {GameData.Realms[s.MinRealm].Name}.");
        foreach (var r in s.Req)
        {
            var (rid, rlv) = (r.Split(':')[0], int.Parse(r.Split(':')[1]));
            if (lv.GetValueOrDefault(rid) < rlv) throw new GameException($"Cần {SkillData.ById[rid].Name} cấp {rlv}.");
        }
        var cost = s.CostAt(cur);
        if (SkillPoints(p) < cost) throw new GameException($"Cần {cost} điểm kỹ năng.");
        lv[id] = cur + 1;
        p.SetSkillLevels(lv);
        if (cur == 0)
        {
            // lĩnh ngộ chiêu mới: tự đặt vào ô trống phù hợp
            var slots = p.Slots();
            var free = Enumerable.Range(0, SkillData.SkillSlotCount).FirstOrDefault(i => slots[i] == "" && SkillData.FitsSlot(s, i), -1);
            if (free >= 0) { slots[free] = id; p.SkillSlots = string.Join(',', slots); }
        }
        return Log(p, cur == 0 ? $"Lĩnh ngộ công pháp {s.Name}." : $"{s.Name} tăng lên cấp {cur + 1}.", "good");
    }

    public (string msg, string kind) UpgradeSkillsMax(Player p, string element)
    {
        if (!CultivationManuals.IsUnlocked(p, element))
            throw new GameException("Cần học bí kíp công pháp của hệ này trước.");
        var skills = SkillData.ById.Values.Where(s => s.Element == element && s.Tree != "basic")
            .OrderBy(s => s.MinRealm).ThenBy(s => s.Row).ThenBy(s => s.Col).ToArray();
        var before = SkillPoints(p);
        var count = 0;
        while (true)
        {
            var levels = SkillLevels(p);
            var next = skills.FirstOrDefault(s => levels.GetValueOrDefault(s.Id) < s.MaxLv && !PassiveBooks.Locked(p, s)
                && p.Realm >= s.MinRealm && SkillPoints(p) >= s.CostAt(levels.GetValueOrDefault(s.Id))
                && s.Req.All(r => { var parts = r.Split(':'); return levels.GetValueOrDefault(parts[0]) >= int.Parse(parts[1]); }));
            if (next == null) break;
            UpgradeSkill(p, next.Id);
            count++;
        }
        if (count == 0) throw new GameException("Không có kỹ năng đủ điều kiện để nâng.");
        return Log(p, $"Tự cộng công pháp: +{count} cấp kỹ năng, dùng {before - SkillPoints(p)} điểm.", "good");
    }

    /// <summary>Đặt kỹ năng vào ô (skill rỗng = tháo). Kỹ năng đã nằm ở ô khác sẽ được đổi chỗ.</summary>
    public (string msg, string kind) SetSkillSlot(Player p, int slot, string? skill)
    {
        if (slot < 0 || slot >= SkillData.SkillSlotCount) throw new GameException("Ô kỹ năng không hợp lệ.");
        if (slot == SkillData.BasicSlot)
        {
            // ô đòn thường đi theo công pháp đang kích hoạt: chọn đòn thường hệ khác = kích hoạt hệ đó
            if (string.IsNullOrEmpty(skill)) throw new GameException("Đòn thường đi theo công pháp đang kích hoạt, không tháo được.");
            if (!SkillData.ById.TryGetValue(skill, out var b) || b.Tree != "basic") throw new GameException("Ô đòn thường chỉ đặt đòn đánh thường.");
            return ActivateManual(p, b.Element);
        }
        var slots = p.Slots();
        if (string.IsNullOrEmpty(skill))
        {
            var old = slots[slot]; slots[slot] = "";
            p.SkillSlots = string.Join(',', slots);
            return (old.Length > 0 && SkillData.ById.TryGetValue(old, out var od) ? $"Tháo {od.Name}." : "", "");
        }
        if (!SkillData.ById.TryGetValue(skill, out var s)) throw new GameException("Kỹ năng không tồn tại.");
        if (!CultivationManuals.IsUnlocked(p, s.Element)) throw new GameException("Cần học bí kíp công pháp của hệ này trước.");
        if (s.Tree != "basic" && SkillLevels(p).GetValueOrDefault(skill) < 1) throw new GameException($"Chưa lĩnh ngộ {s.Name}.");
        if (!SkillData.FitsSlot(s, slot))
            throw new GameException(s.Category is "Căn cơ" or "Bị động" ? $"{s.Name} là bị động, luôn có hiệu lực, không cần đặt vào ô."
                : slot == SkillData.BasicSlot ? "Ô đòn thường chỉ đặt đòn đánh thường của công pháp đã học." : $"{s.Name} là đòn đánh thường, đặt ở ô Đòn thường.");
        var at = Array.IndexOf(slots, skill);
        if (at >= 0 && at != slot) slots[at] = SkillData.FitsSlot(SkillData.ById.GetValueOrDefault(slots[slot]) ?? s, at) ? slots[slot] : "";
        slots[slot] = skill;
        p.SkillSlots = string.Join(',', slots);
        return ($"Trang bị {s.Name} vào ô {(slot == SkillData.BasicSlot ? "Đòn thường" : "Kỹ năng")}.", "good");
    }

    /// <summary>Kích hoạt công pháp một hệ: đổi đòn đánh thường sang hệ đó; bị động hệ khác chỉ còn InactiveRate. Đổi tự do.</summary>
    public (string msg, string kind) ActivateManual(Player p, string element)
    {
        var manual = CultivationManuals.All.FirstOrDefault(m => m.Element == element) ?? throw new GameException("Công pháp không tồn tại.");
        if (!CultivationManuals.IsUnlocked(p, element)) throw new GameException("Cần học bí kíp công pháp của hệ này trước.");
        if (CultivationManuals.BasicOf(element) is not { } basic) throw new GameException("Hệ này chưa có đòn đánh thường.");
        if (CultivationManuals.Active(p) == element)
        {
            // A first learned manual can be the computed fallback before a state refresh.
            // Persist it and its basic even when no manual switch is necessary.
            p.ActiveManual = element;
            CultivationManuals.SyncActive(p);
            return ($"Đang kích hoạt {manual.Name}.", "");
        }
        var before = Power(p);
        p.ActiveManual = element;
        CultivationManuals.SyncActive(p);
        var after = Power(p);
        return Log(p, $"Kích hoạt {manual.Name}: đòn thường đổi thành {basic.Name}; bị động hệ khác còn {CultivationManuals.InactiveRate:P0}. Chiến lực {before:N0} → {after:N0}.", "good");
    }

    /// <summary>Tổng hiệu quả bị động của các kỹ năng đã học (đơn vị %); hệ không kích hoạt chỉ tính InactiveRate.</summary>
    private static (double atk, double def, double hp, double crit, double speed, double qi, double monAtk) SkillBonus(Player p)
    {
        double a = 0, d = 0, h = 0, c = 0, sp = 0, q = 0, m = 0;
        var active = CultivationManuals.Active(p);
        foreach (var (id, l) in SkillLevels(p))
        {
            if (!SkillData.ById.TryGetValue(id, out var s) || s.Tree == "basic") continue;
            var f = s.Factor(l) * CultivationManuals.Rate(active, s.Element);
            a += s.AtkPct * f; d += s.DefPct * f; h += s.HpPct * f; c += s.Crit * f; sp += s.Speed * f; q += s.QiPct * f; m += SkillSecondaryEffects.DebuffEnabled(active, s.Element) ? s.MonAtkDown * f : 0;
        }
        return (a, d, h, c, sp, q, Math.Min(40, m));
    }

    /// <summary>Bị động cho chiêu thức: % sát thương Hỏa, % xuyên thấu, cấp mở hiệu ứng thiêu đốt.</summary>
    private static (double skill, double pen, double burn) SkillExtra(Player p)
    {
        double k = 0, pe = 0, bu = 0;
        var active = CultivationManuals.Active(p);
        foreach (var (id, l) in SkillLevels(p))
            if (SkillData.ById.TryGetValue(id, out var s) && s.Tree != "basic")
            {
                var f = s.Factor(l) * CultivationManuals.Rate(active, s.Element);
                k += s.SkillPct * f; pe += s.Pen * f; bu += SkillSecondaryEffects.DebuffEnabled(active, s.Element) ? s.BurnPct * f : 0;   // thiêu đốt chỉ cần > 0 để mở, không bị giảm tác dụng
            }
        return (k, Math.Min(80, pe), bu);
    }

    // ================= Đan dược: luyện chế theo đan phương =================

    /// <summary>Đường dẫn cũ không còn nhận hợp thành đan.</summary>
    public (string msg, string kind, CraftResultDto craft) Synthesize(Player p, string fromId, int n) =>
        throw new GameException("Đã bỏ hợp thành đan. Hãy chọn đan phương trong Luyện chế · Đan dược.");

    /// <summary>Luyện đan theo đan phương n lần (0 = tối đa): tiêu nguyên liệu, nhận n viên. Luôn thành công.
    /// Đan bậc N cần cấp luyện đan N Phẩm; mỗi viên cộng EXP luyện đan. Đan tiến giai ra Thượng / Trung / Hạ phẩm theo Alchemy.Odds.</summary>
    public (string msg, string kind, CraftResultDto craft) Brew(Player p, string outId, int n, Random? random = null)
    {
        if (n < 0) throw new GameException("Số lần luyện chế không hợp lệ.");
        var b = GameData.Brews.FirstOrDefault(x => x.Out == outId) ?? throw new GameException("Không có đan phương này.");
        if (p.Realm < GameData.ItemById[outId].MinRealm)
            throw new GameException($"Cần đạt cảnh giới {GameData.Realms[GameData.ItemById[outId].MinRealm].Name} để luyện {GameData.ItemById[outId].Name}.");
        var tier = GameData.ItemById[outId].Tier;
        var rank = Alchemy.Rank(p);
        if (rank < tier) throw new GameException($"Cần cấp luyện đan {Alchemy.RankName(tier)} để luyện {GameData.ItemById[outId].Name} (hiện {Alchemy.RankName(rank)}).");
        var max = MaxBrew(p, b);
        if (max < 1)
        {
            var miss = b.In.First(kv => p.Count(kv.Key) < kv.Value);
            throw new GameException($"Thiếu {GameData.ItemById[miss.Key].Name}: cần {miss.Value:N0}, đang có {p.Count(miss.Key):N0}.");
        }
        if (n > max) throw new GameException($"Chỉ đủ nguyên liệu luyện {max} viên, chưa đủ cho ×{n}.");
        n = n == 0 ? max : n;
        // túi đầy: chỉ luyện được khi đã có sẵn chồng thành phẩm hoặc một nguyên liệu bị dùng hết (nhả ô)
        if (p.Count(outId) == 0 && BagUsed(p) >= BagCap(p) && !b.In.Any(kv => kv.Key != "linh_thach" && p.Count(kv.Key) == kv.Value * n))
            throw new GameException("Hành trang đầy.");
        foreach (var (k, c) in b.In) p.Add(k, -c * n);
        var got = new int[3];
        var danTam = SupportPills.Active(p, SupportPills.DanTam, DateTime.UtcNow) is { } dt ? SupportPills.ById[SupportPills.DanTam].Value[dt.Q] : 1;   // Đan Tâm Đan: ×EXP, +Thượng phẩm
        var rng = random ?? Random.Shared;
        var failChance = Alchemy.FailChance(rank, tier);
        var failed = 0;
        for (var i = 0; i < n; i++)
        {
            if (rng.NextDouble() < failChance) { failed++; continue; }   // lò hỏng: mất nguyên liệu, không ra đan
            got[Alchemy.HasQuality(outId) ? Alchemy.Roll(rng, rank, tier, danTam > 1 ? SupportPills.DanTamThuongBonus : 0) : 0]++;
        }
        var ok = n - failed;
        var outputs = new[] { 2, 1, 0 }.Where(q => got[q] > 0).Select(q => new ItemQtyDto(q == 0 ? outId : outId + (q == 1 ? "_trung" : "_thuong"), got[q])).ToList();
        foreach (var o in outputs) p.Add(o.Item, o.Qty);
        Alchemy.Gain(p, tier, (ok + failed * Alchemy.FailExpRate) * danTam);
        var rankUp = Alchemy.Rank(p) > rank ? $" Cấp luyện đan tăng lên {Alchemy.RankName(Alchemy.Rank(p))}!" : "";
        var detail = Alchemy.HasQuality(outId) && ok > 0 ? $" ({string.Join(" · ", new[] { 2, 1, 0 }.Where(q => got[q] > 0).Select(q => $"{Alchemy.QualityNames[q]} {got[q]}"))})" : "";
        var name = GameData.ItemById[outId].Name;
        var inputs = b.In.Select(kv => new ItemQtyDto(kv.Key, kv.Value * n)).ToList();
        RecordQuestEvent(p, NewbieQuestData.EvBrew);   // nhiệm vụ tân thủ: khai lò là tính, kể cả hỏng hết (cấp 1 hỏng 45%)
        RecordDaily(p, DailyQuestData.EvBrew, n);   // nhiệm vụ ngày: mỗi lò tính 1
        if (ok == 0)
        {
            var (fm, fk) = Log(p, $"Luyện {name} thất bại {failed}/{n} lò, nguyên liệu đã tiêu hao.{rankUp}", "bad");
            return (fm, fk, new CraftResultDto($"brew>{outId}:fail", new ItemQtyDto(outId, 0), inputs, new()));
        }
        var failTx = failed > 0 ? $" Hỏng {failed}/{n} lò." : "";
        var (msg, kind) = Log(p, $"Luyện thành {ok} {name}{detail}.{failTx}{rankUp}", "gold");
        return (msg, kind, new CraftResultDto($"brew>{outId}", outputs[0], inputs, outputs));
    }

    private static int MaxBrew(Player p, BrewDef b) => b.In.Min(kv => kv.Value > 0 ? p.CountInt(kv.Key) / kv.Value : int.MaxValue);

    // ================= Luyện khí: ghép 9 trang bị cùng phẩm → 1 phẩm cao hơn =================

    /// <summary>Ghép đúng GameData.FuseCount trang bị trong túi (items: danh sách id, lặp lại khi lấy nhiều món cùng id), cùng một phẩm.
    /// Thành công (GameData.FuseChance[phẩm]): 1 món phẩm kế tiếp; thất bại: 1 món cùng phẩm. Loại món gieo ngẫu nhiên trong các món đã bỏ vào.</summary>
    public (string msg, string kind, CraftResultDto craft) Fuse(Player p, string? items, Random? random = null)
    {
        var ids = (items ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).ToList();
        if (ids.Count != GameData.FuseCount) throw new GameException($"Cần đúng {GameData.FuseCount} trang bị để luyện khí.");
        var defs = ids.Select(id => GameData.ItemById.TryGetValue(id, out var d) && d.Slot is not null && d.Base is not null ? d
            : throw new GameException("Chỉ ghép được trang bị.")).ToList();
        var q = Array.IndexOf(GameData.RarityOrder, defs[0].Rarity);
        if (defs.Any(d => d.Rarity != defs[0].Rarity)) throw new GameException("Các trang bị phải cùng phẩm.");
        if (q < 0 || q >= GameData.FuseChance.Length) throw new GameException($"{GameData.QualityName[^1]} đã là phẩm cao nhất.");
        foreach (var g in ids.GroupBy(x => x))
            if (p.Count(g.Key) < g.Count()) throw new GameException($"Không đủ {GameData.ItemById[g.Key].Name} trong hành trang.");
        foreach (var g in ids.GroupBy(x => x)) p.Add(g.Key, -g.Count());
        var rng = random ?? Random.Shared;
        var ok = rng.NextDouble() < GameData.FuseChance[q];
        var baseDef = GameData.GearBaseById[defs[rng.Next(defs.Count)].Base!];
        var outId = GameData.GearId(baseDef, ok ? q + 1 : q);
        p.Add(outId, 1);
        var label = GameData.Label(GameData.ItemById[outId]);
        var (msg, kind) = ok
            ? Log(p, $"Luyện khí thành công: {GameData.FuseCount} trang bị {GameData.QualityName[q]} → {label}.", "gold")
            : Log(p, $"Luyện khí thất bại: {GameData.FuseCount} trang bị {GameData.QualityName[q]} chỉ còn lại {label}.", "bad");
        RecordQuestEvent(p, NewbieQuestData.EvFuse);
        RecordDaily(p, DailyQuestData.EvFuse);
        var inputs = ids.GroupBy(x => x).Select(g => new ItemQtyDto(g.Key, g.Count())).ToList();
        return (msg, kind, new CraftResultDto(ok ? "fuse:ok" : "fuse:fail", new(outId, 1), inputs));
    }

    /// <summary>Hợp các nhóm đủ 9 món trong túi ban đầu; không dùng lại đầu ra trong cùng thao tác.</summary>
    public (string msg, string kind, CraftResultDto craft) QuickFuseGear(Player p, Random? random = null, int? grade = null)
    {
        if (grade is int selectedGrade && (selectedGrade < 0 || selectedGrade >= GameData.FuseChance.Length))
            throw new GameException("Phẩm trang bị không hợp lệ.");
        var rng = random ?? Random.Shared;
        var inputs = new List<ItemQtyDto>();
        var outputs = new Dictionary<string, int>();
        var batches = 0;
        var successes = 0;
        var owned = p.Inventory.Where(i => i.Count > 0
            && GameData.ItemById.TryGetValue(i.ItemId, out var d) && d.Slot is not null && d.Base is not null)
            .ToDictionary(i => i.ItemId, i => (int)Math.Min(i.Count, int.MaxValue));
        for (var q = 0; q < GameData.FuseChance.Length; q++)
        {
            if (grade.HasValue && q != grade.Value) continue;
            var pool = owned.Where(i => GameData.ItemById[i.Key].Rarity == GameData.RarityOrder[q])
                .OrderBy(i => GameData.ItemById[i.Key].Sell).ThenBy(i => i.Key).ToList();
            var times = (int)Math.Min(pool.Sum(i => (long)i.Value) / GameData.FuseCount, 1000);
            if (times == 0) continue;
            var need = times * GameData.FuseCount;
            var selected = new List<string>(need);
            foreach (var (id, count) in pool)
            {
                var take = Math.Min(need, count);
                if (take == 0) break;
                p.Add(id, -take);
                inputs.Add(new(id, take));
                selected.AddRange(Enumerable.Repeat(id, take));
                need -= take;
            }
            for (var i = 0; i < times; i++)
            {
                var ok = rng.NextDouble() < GameData.FuseChance[q];
                if (ok) successes++;
                var source = GameData.ItemById[selected[i * GameData.FuseCount + rng.Next(GameData.FuseCount)]];
                var id = GameData.GearId(GameData.GearBaseById[source.Base!], ok ? q + 1 : q);
                outputs[id] = outputs.GetValueOrDefault(id) + 1;
            }
            batches += times;
        }
        if (batches == 0) throw new GameException("Cần ít nhất 9 trang bị cùng phẩm có thể nâng cấp.");
        foreach (var (id, count) in outputs) p.Add(id, count);
        var produced = outputs.Select(i => new ItemQtyDto(i.Key, i.Value)).ToList();
        RecordQuestEvent(p, NewbieQuestData.EvFuse);
        RecordDaily(p, DailyQuestData.EvFuse);
        var (msg, kind) = Log(p, $"Hợp nhanh trang bị: {batches} lượt, {successes} thành công, {batches - successes} thất bại.", "good");
        return (msg, kind, new CraftResultDto(successes == 0 ? "fuse:fail" : "fuse:batch", produced[0], inputs, produced));
    }

    // ================= Hệ thống Tinh Thạch: Kho, Khảm Nạm & Lò Hợp =================

    public (string msg, string kind) SocketGem(Player p, string slot, int socketIndex, string itemId)
    {
        if (!GemData.EquipSlots.Contains(slot)) throw new GameException("Ô trang bị không hợp lệ.");
        if (!p.Equipment.Any(e => e.Slot == slot)) throw new GameException("Hãy chọn trang bị đang mặc để khảm Tinh Thạch.");
        var maxSockets = GemData.MaxSockets(p, slot);
        if (socketIndex < 0 || socketIndex >= maxSockets) throw new GameException($"Lỗ khảm số {socketIndex + 1} chưa được mở.");
        if (!GemData.ById.TryGetValue(itemId, out var gemDef)) throw new GameException("Vật phẩm Tinh Thạch không hợp lệ.");
        if (!GemData.CanSocket(itemId, slot)) throw new GameException($"{GemData.SlotNames[slot]} chỉ khảm được Tinh Thạch {(GemData.SlotGemCategory(slot) == "defense" ? "phòng thủ" : "tấn công")}.");
        if (GemData.GetCount(p, itemId) < 1) throw new GameException($"Kho không còn {gemDef.Name}.");

        var slots = GemData.GetSlots(p);
        if (!slots.TryGetValue(slot, out var slotData))
        {
            slotData = new GemSlotData();
            slots[slot] = slotData;
        }

        while (slotData.Sockets.Count <= socketIndex) slotData.Sockets.Add("");

        var oldGem = slotData.Sockets[socketIndex];
        if (!string.IsNullOrEmpty(oldGem))
        {
            throw new GameException("Lỗ khảm đã có ngọc. Không thể thay thế Tinh Thạch đã khảm.");
        }

        // Lấy Tinh Thạch mới từ kho
        GemData.Add(p, itemId, -1);
        slotData.Sockets[socketIndex] = itemId;
        GemData.SetSlots(p, slots);

        var slotName = GemData.SlotNames.GetValueOrDefault(slot, slot);
        return Log(p, $"Đã khảm {gemDef.Name} vào ô {slotName} (Lỗ {socketIndex + 1}).", "good");
    }

    public (string msg, string kind) UnsocketGem(Player p, string slot, int socketIndex)
    {
        if (!GemData.EquipSlots.Contains(slot)) throw new GameException("Ô trang bị không hợp lệ.");
        var slots = GemData.GetSlots(p);
        if (!slots.TryGetValue(slot, out var data) || data is null || socketIndex < 0 || socketIndex >= data.Sockets.Count || string.IsNullOrEmpty(data.Sockets[socketIndex]))
            throw new GameException("Lỗ khảm này đang trống hoặc không hợp lệ.");
        var itemId = data.Sockets[socketIndex];
        var name = GemData.ById.TryGetValue(itemId, out var item) ? item.Name : itemId;
        data.Sockets[socketIndex] = "";      // gỡ miễn phí nhưng viên Tinh Thạch vỡ luôn, không trả về túi
        GemData.SetSlots(p, slots);
        return Log(p, $"Đã gỡ {name} khỏi {GemData.SlotNames.GetValueOrDefault(slot, slot)} (Lỗ {socketIndex + 1}): viên Tinh Thạch đã vỡ.", "bad");
    }

    public (string msg, string kind) UnlockSocket(Player p, string slot)
        => throw new GameException("Lỗ khảm mở tự động theo cảnh giới; đạo cụ mở lỗ đã ngừng sử dụng.");

    public (string msg, string kind, CraftResultDto? craft) CraftGemRecipe(Player p, string recipeId, int times = 1, Random? random = null)
        => throw new GameException("Công thức cũ đã ngừng sử dụng. Hãy chọn 9 Tinh Thạch cùng phẩm trong Lò Hợp.");

    public (string msg, string kind, CraftResultDto? craft) QuickFuseGems(Player p, int? onlyLevel = null)
    {
        if (onlyLevel is { } ol && (ol < 0 || ol >= GemData.GemQualities.Length - 1)) throw new GameException("Phẩm Tinh Thạch không hợp lệ.");
        // Consume only materials present when this action starts. Outputs do not cascade into another upgrade.
        var vault = GemData.GetVault(p);
        var logs = new List<string>();
        var inputs = new List<ItemQtyDto>();
        var outputs = new Dictionary<string, int>();
        for (var level = 0; level < GemData.GemQualities.Length - 1; level++)
        {
            if (onlyLevel.HasValue && onlyLevel.Value != level) continue;   // hợp riêng một phẩm
            var ids = GemData.GemsAtLevel(level);
            var batches = ids.Sum(id => (long)vault.GetValueOrDefault(id)) / 9;
            if (batches == 0) continue;
            // Bound one request; the player can repeat the action for unusually large admin inventories.
            batches = Math.Min(batches, 1000);
            var need = (int)batches * 9;
            foreach (var id in ids)
            {
                var take = Math.Min(need, vault.GetValueOrDefault(id));
                if (take == 0) continue;
                vault[id] -= take; need -= take;
                p.Add(id, -take); inputs.Add(new(id, take));
            }
            var successPool = GemData.GemsAtLevel(level + 1);
            var failPool = GemData.GemsAtLevel(level);
            for (var i = 0; i < batches; i++)
            {
                var pool = Random.Shared.NextDouble() < GemData.UpgradeChances[level] ? successPool : failPool;
                var result = pool[Random.Shared.Next(pool.Count)];
                outputs[result] = outputs.GetValueOrDefault(result) + 1;
            }
            logs.Add($"{batches} lượt phẩm {GameData.QualityName[Array.IndexOf(GameData.RarityOrder, GemData.GemQualities[level])]}");
        }
        if (outputs.Count == 0) throw new GameException("Cần ít nhất 9 Tinh Thạch cùng phẩm có thể nâng cấp.");
        foreach (var (id, count) in outputs) p.Add(id, count);
        var produced = outputs.Select(kv => new ItemQtyDto(kv.Key, kv.Value)).ToList();
        var message = "Hợp nhanh: " + string.Join(", ", logs) + ". Nhận " + string.Join(", ", produced.Select(o => $"{o.Qty} {GemData.ById[o.Item].Name}"));
        AddLog(p, message, "good");
        return (message, "good", new CraftResultDto("gem:batch", produced[0], inputs, produced));
    }

    public (string msg, string kind, CraftResultDto? craft) CraftGemFromItems(Player p, string? itemsStr, int times = 1, Random? random = null)
    {
        if (string.IsNullOrWhiteSpace(itemsStr)) throw new GameException("Chọn 9 Tinh Thạch cùng phẩm chất.");
        var rawItems = itemsStr.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        if (rawItems.Length > 9) throw new GameException("Lò Hợp chỉ chứa 9 ngọc.");
        var counts = new Dictionary<string, int>();
        foreach (var raw in rawItems)
        {
            var parts = raw.Split(':');
            var id = parts[0];
            var count = 1;
            if (parts.Length > 2 || (parts.Length == 2 && (!int.TryParse(parts[1], out count) || count < 1 || count > 9)))
                throw new GameException("Số lượng ngọc không hợp lệ.");
            counts[id] = counts.GetValueOrDefault(id) + count;
        }
        var evaluation = GemData.EvaluateFusion(counts);
        if (!evaluation.IsValid) throw new GameException(evaluation.Hint!);
        var maxTimes = counts.Min(kv => p.CountInt(kv.Key) / kv.Value);
        if (maxTimes < 1) throw new GameException("Không đủ Tinh Thạch trong kho.");
        times = Math.Clamp(times, 1, Math.Min(maxTimes, 1000));
        foreach (var (id, count) in counts) p.Add(id, -count * times);
        var randomSource = random ?? Random.Shared;
        var failPool = GemData.GemsAtLevel(GemData.GemLevel(counts.Keys.First()));
        var produced = new Dictionary<string, int>();
        var successes = 0;
        for (var i = 0; i < times; i++)
        {
            var success = randomSource.NextDouble() < evaluation.Chance;
            if (success) successes++;
            var pool = success ? evaluation.PossibleResults : failPool;
            var result = pool[randomSource.Next(pool.Count)];
            produced[result] = produced.GetValueOrDefault(result) + 1;
        }
        foreach (var (id, count) in produced) p.Add(id, count);
        var output = produced.Select(kv => new ItemQtyDto(kv.Key, kv.Value)).ToList();
        var message = $"Lò Hợp: {successes}/{times} lượt thành công. Nhận " + string.Join(", ", output.Select(o => $"{o.Qty} {GemData.ById[o.Item].Name}")) + ".";
        var kind = successes == 0 ? "bad" : "good";
        AddLog(p, message, kind);
        return (message, kind, new CraftResultDto(successes == 0 ? "gem:fail" : "gem:ok", output[0], counts.Select(kv => new ItemQtyDto(kv.Key, kv.Value * times)).ToList(), output));
    }

    // ================= Vòng quay: linh thạch → vé → quay vòng 10 phẩm trang bị =================

    /// <summary>Nhập code quà tặng: mỗi code nhận 1 lần cho mỗi nhân vật (Player.Redeemed, xóa khi tu lại từ đầu).</summary>
    public (string msg, string kind) RedeemCode(Player p, string? code)
    {
        var c = (code ?? "").Trim().ToUpperInvariant();
        if (c.Length == 0) throw new GameException("Hãy nhập code.");
        if (!GameData.GiftCodes.TryGetValue(c, out var g)) throw new GameException("Code không đúng.");
        var used = p.Redeemed.Split(',', StringSplitOptions.RemoveEmptyEntries);
        if (used.Contains(c)) throw new GameException("Code này đã được nhận cho nhân vật hiện tại.");
        // mỗi loại vật phẩm chưa có trong túi cần thêm một ô (Linh Tinh nằm kho riêng)
        var newSlots = g.Count(x => !GemData.IsGemOrStone(x.Item) && !IsCurrency(x.Item) && p.Count(x.Item) == 0);
        if (newSlots > 0 && BagUsed(p) + newSlots > BagCap(p))
            throw new GameException(newSlots == 1 ? "Hành trang đầy, dọn bớt một ô rồi nhập lại." : $"Hành trang cần trống {newSlots} ô, dọn bớt rồi nhập lại.");
        p.Redeemed = string.Join(',', used.Append(c));
        foreach (var (item, qty) in g) p.Add(item, qty);
        return Log(p, $"Nhập code {c}: {string.Join(", ", g.Select(x => $"+{x.Qty:N0} {GameData.ItemById[x.Item].Name}"))}.", "gold");
    }

    /// <summary>Nhập code: code donate (NLTT-…) cộng Cực Phẩm Linh Thạch (online: đánh dấu trong DB; offline: hỏi backend); code khác như RedeemCode.</summary>
    public async Task<(string msg, string kind)> RedeemCodeAsync(Player p, string? code)
    {
        if (!DonateStore.IsDonateCode(code)) return RedeemCode(p, code);
        var c = code!.Trim().ToUpperInvariant();
        // Cực Phẩm là tiền tệ, không chiếm ô túi (xem BagUsed): túi đầy vẫn nhập được code donate
        int amount;
        if (donateStore is not null)
            amount = await donateStore.ClaimAsync(c, p.Id, db.RequestOwnerId, offline: false) ?? throw new GameException("Code không đúng hoặc đã được dùng.");
        else if (donateClient is not null)
        {
            // backend trả lại số cũ khi cùng nhân vật nhập lại (phòng mất phản hồi), nên save offline phải nhớ code đã cộng
            var used = p.Redeemed.Split(',', StringSplitOptions.RemoveEmptyEntries);
            if (used.Contains(c)) throw new GameException("Code không đúng hoặc đã được dùng.");
            amount = await donateClient.RedeemAsync(c, p.Id);
            p.Redeemed = string.Join(',', used.Append(c));
        }
        else throw new GameException("Bản này chưa nhập được code donate.");
        p.Add(VipCurrency, amount);
        return Log(p, $"Nhập code donate {c}: +{amount:N0} Cực Phẩm Linh Thạch. Cảm ơn đạo hữu đã ủng hộ!", "gold");
    }

    /// <summary>Đổi linh thạch lấy vé quay (n = số vé, 0 = đổi tối đa: không vượt số lượt quay còn lại hôm nay trừ vé đang có).</summary>
    public (string msg, string kind) BuySpinTicket(Player p, int n, bool pet = false, DateTimeOffset? now = null)
    {
        var price = pet ? GameData.PetSpinTicketPrice : GameData.SpinTicketPrice;
        var ticket = pet ? GameData.PetSpinTicket : GameData.SpinTicket;
        var max = p.CountInt("linh_thach") / price;
        if (n <= 0)
        {
            var need = SpinDailyFor(p, now, pet).Remaining - p.CountInt(ticket);
            if (need <= 0) throw new GameException("Số vé đang có đã đủ cho lượt quay còn lại hôm nay.");
            n = Math.Min(max, need);
        }
        if (max <= 0 || n > max) throw new GameException($"Cần {(long)price * Math.Max(1, n):N0} linh thạch để đổi {Math.Max(1, n)} vé quay.");
        if (p.Count(ticket) == 0 && BagUsed(p) >= BagCap(p)) throw new GameException("Hành trang đầy, không nhận được vé quay.");
        p.Add("linh_thach", -n * price);
        p.Add(ticket, n);
        return Log(p, $"Đổi {(long)n * price:N0} linh thạch lấy {n} {GameData.ItemById[ticket].Name}.", "good");
    }

    /// <summary>Quay n lượt (1..SpinMaxBatch), mỗi lượt tốn 1 vé: nhận 1 trang bị bộ cảnh giới hiện tại, phẩm gieo theo GameData.SpinWeights.</summary>
    public (string msg, string kind, CraftResultDto craft) Spin(Player p, int n, DateTimeOffset? now = null)
    {
        n = Math.Clamp(n, 1, GameData.SpinMaxBatch);
        var quota = CheckSpinDaily(p, n, now);
        var have = p.Count(GameData.SpinTicket);
        if (have < n) throw new GameException(have == 0 ? "Chưa có vé quay. Đổi vé bằng linh thạch trước." : $"Cần {n} vé quay (đang có {have}).");
        var free = BagCap(p) - BagUsed(p) + (have == n ? 1 : 0);   // dùng hết vé thì trả lại ô của vé
        if (free < n) throw new GameException($"Hành trang cần {n} ô trống để nhận trang bị.");
        var pool = GameData.SpinPool(p.Realm);
        var pity = p.SpinPityUsed;
        var outs = Enumerable.Range(0, n)
            .Select(_ => GameData.GearId(pool[Random.Shared.Next(pool.Length)], SpinPity.Roll(ref pity, pet: false, realm: p.Realm))).ToList();
        p.SpinPityUsed = pity;
        RecordSpinDaily(p, n, quota);
        var ev = AddEventPoints(p, "gear", n);   // sự kiện Thiên Cơ tuần Trang bị
        RecordDaily(p, DailyQuestData.EvSpin, n);
        p.Add(GameData.SpinTicket, -n);
        foreach (var id in outs) p.Add(id, 1);
        p.SpinHistory = string.Join(';', p.SpinHistory.Split(';', StringSplitOptions.RemoveEmptyEntries)
            .Prepend($"{DateTimeOffset.UtcNow.ToUnixTimeSeconds()}|{string.Join(',', outs)}").Take(GameData.SpinHistoryKeep));
        int Q(string id) => Array.IndexOf(GameData.RarityOrder, GameData.ItemById[id].Rarity);
        var best = outs.MaxBy(Q)!;
        var labels = string.Join(", ", outs.OrderByDescending(Q).Select(id => GameData.Label(GameData.ItemById[id])));
        var (msg, kind) = Log(p, $"Vòng quay {n} lượt: {labels}.{(ev > 0 ? $" Thiên Cơ +{ev} điểm." : "")}", Q(best) >= 4 ? "gold" : "good");
        var got = outs.GroupBy(x => x).Select(g => new ItemQtyDto(g.Key, g.Count())).ToList();
        return (msg, kind, new CraftResultDto($"spin:{Q(best)}", new(best, 1), new List<ItemQtyDto> { new(GameData.SpinTicket, n) }, got));
    }

    // ================= Bản đồ: 10 chương × (15 ải + ải Boss) =================

    /// <summary>Chọn ải để tự động thám hiểm trong chương đang đánh. Ải Boss (BossArea) cần lệnh Boss và đã mở ải cuối.</summary>
    public (string msg, string kind) SelectArea(Player p, int area)
    {
        if (GameData.IsEndless(p.Diff))
        {
            if (area < 1 || area > MapAreaMax(p)) throw new GameException("Tầng này chưa mở.");
            if (p.Area == area) return ("", "");
            p.Area = area;
            p.ExploreReadyAt = DateTime.UtcNow.AddSeconds(ExploreSeconds(p));
            return ($"Chuyển sang tầng {area} · {EndlessData.ThemeName(area)}{(EndlessData.IsBoss(area) ? " · Boss" : EndlessData.IsElite(area) ? " · tinh anh" : "")}.", "");
        }
        var c = Chap(p); var C = DiffTag(p) + (c.Index + 1);
        if (area == GameData.BossAreaFor(p.Diff))
        {
            if (MapAreaMax(p) < GameData.AreasFor(p.Diff)) throw new GameException($"Mở ải {C}-{GameData.AreasFor(p.Diff)} trước khi khiêu chiến Boss.");
            if (p.Count(c.KeyItem) < 1 && !p.Cheat("boss")) throw new GameException($"Cần {GameData.ItemById[c.KeyItem].Name} để vào {c.BossLair}. Rơi ở mọi ải thường của chương.");
        }
        else if (area < 1 || area > MapAreaMax(p)) throw new GameException("Ải này chưa mở.");
        if (p.Area == area) return ("", "");
        p.Area = area;
        p.ExploreReadyAt = DateTime.UtcNow.AddSeconds(ExploreSeconds(p));   // bắt đầu chuyến mới ở ải vừa chọn
        return area == GameData.BossAreaFor(p.Diff)
            ? Log(p, p.Count(c.KeyItem) > 0 ? $"Cầm {GameData.ItemById[c.KeyItem].Name} tiến vào {c.BossLair}, khiêu chiến {c.Boss.Name}!" : $"[Admin] Vào {c.BossLair} không cần lệnh, khiêu chiến {c.Boss.Name}!", "gold")
            : ($"Chuyển sang ải {C}-{area} · {GameData.AreaPlace(c, area, p.Diff)}.", "");
    }

    public MapDto PreviewMap(Player p, int chapter)
    {
        if (!ChapterOpen(p, p.Diff, chapter)) throw new GameException("Chương này chưa mở.");
        // Detached scalar copy; map calculations only read the shared collections.
        var view = (Player)db.Entry(p).CurrentValues.ToObject();
        view.Inventory = p.Inventory; view.Equipment = p.Equipment; view.Pets = p.Pets;
        view.Chapter = chapter;
        return MapState(view) with { Area = chapter == p.Chapter ? p.Area : 0 };
    }

    public async Task<MapDto> PreviewMapAsync(Guid id, int chapter)
    {
        // cache nhân vật: xem bản đồ chỉ đọc cây đã nạp (không chạy Tick, không sửa gì)
        if (playerCache is not null) db.TouchedPlayers.Add(id);
        if (playerCache?.TryTake(id) is { } cached)
        {
            if (db.Entry(cached).State == EntityState.Detached) db.Attach(cached);
            return PreviewMap(cached, chapter);
        }
        var p = await db.Players.Include(x => x.Inventory).Include(x => x.Equipment).Include(x => x.Pets)
            .AsSplitQuery().FirstOrDefaultAsync(x => x.Id == id) ?? throw new KeyNotFoundException();
        return PreviewMap(p, chapter);
    }

    public (string msg, string kind) SelectMapArea(Player p, int chapter, int area)
    {
        var view = PreviewMap(p, chapter);
        if (area < 1 || area > GameData.BossAreaFor(p.Diff) || !view.Areas[area - 1].Open) throw new GameException("Ải này chưa mở.");
        if (area == GameData.BossAreaFor(p.Diff) && p.Count(view.KeyItem) < 1 && !p.Cheat("boss"))
            throw new GameException($"Cần {GameData.ItemById[view.KeyItem].Name} để khiêu chiến Boss.");
        SelectMap(p, chapter);
        return SelectArea(p, area);
    }

    /// <summary>Chọn chương (0-based) đã mở: chương đã qua mở hết ải; vào ải cao nhất đã mở của chương đó.</summary>
    public (string msg, string kind) SelectMap(Player p, int chapter)
    {
        if (chapter < 0 || chapter >= GameData.Chapters.Count || !GameData.Chapters[chapter].Enabled) throw new GameException("Chương này tạm thời chưa mở.");
        if (!ChapterOpen(p, p.Diff, chapter)) throw new GameException(p.Diff == 0 ? $"Đánh bại Boss chương {chapter} để mở chương {chapter + 1}."
            : $"Đánh bại Boss chương {chapter} ở mức {GameData.DiffNames[p.Diff]} để mở chương {chapter + 1}.");
        if (p.Chapter == chapter) return ("", "");
        p.Chapter = chapter;
        p.Area = MapAreaMax(p);
        p.ExploreReadyAt = DateTime.UtcNow.AddSeconds(ExploreSeconds(p));
        var c = Chap(p);
        return Log(p, $"Chuyển sang chương {chapter + 1} · {c.Name}: ải {DiffTag(p)}{chapter + 1}-{p.Area} · {GameData.AreaPlace(c, p.Area, p.Diff)}.", "");
    }

    /// <summary>Chọn mức độ khó (0 Thường · 1 Khó · 2 Ác mộng). Giữ chương đang đánh nếu đã mở ở mức đó, không thì sang chương cao nhất đã mở.</summary>
    public (string msg, string kind) SelectDiff(Player p, int d)
    {
        if (d < 0 || d >= GameData.DiffNames.Length) throw new GameException("Mức độ không hợp lệ.");
        if (p.Diff == d) return ("", "");
        var ch = ChapterOpen(p, d, p.Chapter) ? p.Chapter
            : Enumerable.Range(0, GameData.Chapters.Count).Where(c => ChapterOpen(p, d, c)).DefaultIfEmpty(-1).Max();
        if (ch < 0) throw new GameException($"Đánh bại Boss chương {GameData.OpenChapters} ở mức {GameData.DiffNames[d - 1]} để mở mức {GameData.DiffNames[d]}.");
        p.Diff = d; p.Chapter = ch;
        p.Area = MapAreaMax(p);
        p.ExploreReadyAt = DateTime.UtcNow.AddSeconds(ExploreSeconds(p));
        var c = Chap(p);
        if (GameData.IsEndless(d)) return Log(p, $"Chuyển sang mức {GameData.DiffNames[d]}: tầng {p.Area} · {EndlessData.ThemeName(p.Area)}.", "gold");
        return Log(p, $"Chuyển sang mức {GameData.DiffNames[d]}: chương {ch + 1} · {c.Name}, ải {DiffTag(p)}{ch + 1}-{p.Area}.", d > 0 ? "gold" : "");
    }

    // ---- tiến độ theo mức độ khó ----
    private static string DiffTag(Player p) => p.Diff > 0 ? GameData.DiffNames[p.Diff] + " " : "";
    /// <summary>Chỉ số "chương" cho kỹ năng / nội tại Boss Địa Ngục: Thiên Giới (Player.Chapter luôn 0) dùng mức cuối của Địa Ngục 2 (chương 10).</summary>
    private static int SkillChapter(Player p) => GameData.IsEndless(p.Diff) ? GameData.OpenChapters - 1 : p.Chapter;
    private static HashSet<string> ClearedSet(Player p) => p.Cleared.Split(';', StringSplitOptions.RemoveEmptyEntries).ToHashSet();
    /// <summary>Đã hạ Boss chương c ở mức d (mức Thường: mọi chương dưới chương cao nhất đã mở cũng tính là đã qua).</summary>
    private static bool IsCleared(Player p, int d, int c) => (d == 0 && c < p.ChapterMax) || ClearedSet(p).Contains($"{d}.{c}");
    private static void MarkCleared(Player p, int d, int c) { var s = ClearedSet(p); if (s.Add($"{d}.{c}")) p.Cleared = string.Join(";", s); }
    /// <summary>Chương c đã mở ở mức d. Thường: theo ChapterMax. Khó / Ác mộng: mở cả mức khi đã hạ Boss chương cuối ở mức trước,
    /// rồi đi lần lượt từ chương 1 (hạ Boss chương N ở mức đó mở chương N+1).</summary>
    private static bool ChapterOpen(Player p, int d, int c) =>
        c >= 0 && c < GameData.Chapters.Count && GameData.Chapters[c].Enabled
        && (p.Cheat("map")                                          // admin: full bản đồ, mọi chương ở mọi mức
            || (d == 0 ? c <= p.ChapterMax : DiffUnlocked(p, d) && (c == 0 || IsCleared(p, d, c - 1))));
    /// <summary>Mức d (Khó / Ác mộng) mở khi đã hạ Boss chương cuối đang mở ở mức d−1.</summary>
    private static bool DiffUnlocked(Player p, int d) => d == 0 || IsCleared(p, d - 1, GameData.OpenChapters - 1);
    private static Dictionary<string, int> DiffProgMap(Player p) => p.DiffProg.Split(';', StringSplitOptions.RemoveEmptyEntries)
        .Select(x => x.Split('=')).Where(x => x.Length == 2 && int.TryParse(x[1], out _)).ToDictionary(x => x[0], x => int.Parse(x[1]));
    private static void SetDiffProg(Player p, int d, int c, int a)
    {
        var m = DiffProgMap(p); m[$"{d}.{c}"] = a;
        p.DiffProg = string.Join(";", m.Select(kv => $"{kv.Key}={kv.Value}"));
    }

    private static MapDto MapState(Player p)
    {
        var c = Chap(p); var amax = MapAreaMax(p);
        var heroElement = CultivationManuals.Active(p);
        AreaDto AreaAt(int a)
        {
            var b = BattleAt(p, a, forecast: true);   // dự đoán ải: không tính Boss lang thang
            var ws = GameData.AreaWaves(c, a, p.Diff);
            return new AreaDto(a, b.Monster, GameData.AreaPlace(c, a, p.Diff),
                b.MonsterHp, b.MonsterAtk, b.MonsterDef, b.Win, b.Hits, a <= amax || (a == GameData.BossAreaFor(p.Diff) && amax >= GameData.AreasFor(p.Diff)), b.Image,
                ws.Select(w => { var (lo, hi) = GameData.StoneRange(c, a, w.Tier, p.Diff); return new WaveInfoDto(w.Name, w.Image, w.Tier, w.Hp, w.Atk, w.Def, lo, hi, GameData.IsHell(p.Diff) ? HellMonsterSkills.For(w, c.Index) : null,
                    w.Crit, w.Dodge, w.CritResist, w.Accuracy, w.Combo, w.ComboResist, w.Reflect, w.ReflectResist,
                    MonsterElements.Of(w.Image), ElementCounter.Edge(heroElement, MonsterElements.Of(w.Image))); }).ToList(),
                ws.Any(w => w.Tier == "elite"),a==GameData.BossAreaFor(p.Diff)?
                    PetLoot.BossMaterials(c.Index,p.Diff).Select(d=>new DropInfoDto(d.Item,d.Min,d.Max,d.Chance,false)).ToList():
                    GameData.IsEndless(p.Diff) && EndlessData.DropsThaiAtCore(a)
                        ? [.. PetLoot.StageOdds(c,p.Diff,a), new DropInfoDto(GameData.ThaiAtCore, 1, 1, 1, false)]   // hạch Thái Ất: mỗi lần hạ Boss
                        : PetLoot.StageOdds(c,p.Diff,a),
                GameData.IsEndless(p.Diff) && EndlessData.IsBoss(a)
                    ? PetLoot.BossMaterials(c.Index, p.Diff).Select(d => new DropInfoDto(d.Item, d.Min, d.Max, d.Chance, false))
                        .Prepend(new DropInfoDto(GameData.ChestId(GameData.BossChest, p.Diff), GameData.DiffBossChests[p.Diff], GameData.DiffBossChests[p.Diff], 1, false)).ToList()
                    : null);
        }
        EndlessDto? endless = null;
        List<AreaDto> areas;
        if (GameData.IsEndless(p.Diff))
        {
            // Thiên Giới: không dựng 300 ải; chỉ tầng đang đánh (areas) và vài tầng quanh tầng cao nhất đã mở (Endless.Preview)
            var top = Math.Min(amax, EndlessData.MaxFloor);
            var nextBoss = Math.Min(EndlessData.MaxFloor, (top + EndlessData.BossEvery - 1) / EndlessData.BossEvery * EndlessData.BossEvery);
            // xem trước quanh tầng đang chọn (để lùi xuống tầng thấp vẫn thấy quái tầng đó) + tầng cao nhất và tầng Boss kế tiếp
            var cur = Math.Clamp(p.Area, 1, EndlessData.MaxFloor);
            var hi = Math.Min(EndlessData.MaxFloor, top + 1);
            var lo = Math.Max(1, Math.Min(cur - 2, hi - 4));
            var shown = Enumerable.Range(lo, Math.Min(5, hi - lo + 1)).Append(top).Append(nextBoss).Distinct().OrderBy(x => x).ToList();
            areas = new List<AreaDto> { AreaAt(cur) };
            endless = new EndlessDto(Math.Clamp(p.Area, 1, EndlessData.MaxFloor), top, EndlessData.MaxFloor, nextBoss, EndlessData.BossEvery,
                shown.Select(f => f == areas[0].Index ? areas[0] : AreaAt(f)).ToList());
        }
        else areas = Enumerable.Range(1, GameData.BossAreaFor(p.Diff)).Select(AreaAt).ToList();
        return new MapDto(p.Area, amax, c.KeyItem, c.BossItem ?? "", c.BossLair, GameData.KeyChance(1), GameData.KeyChance(GameData.AreasFor(p.Diff)), areas,
            new List<SynthStateDto>(), c.BossItem is not null && p.Count(c.BossItem) > 0, c.Index,
            GameData.DiffDrops(c, p.Diff).Select(d => new DropInfoDto(d.Item, d.Min, d.Max, GameData.DropChance(d), GameData.GearBaseById.ContainsKey(d.Item)))
                .Concat(GameData.HerbDropDefsFor(c, p.Diff).Select(h => new DropInfoDto(h.Item, h.Min, h.Max, h.Chance, false, h.MinArea))).ToList(),
            GameData.ChestChance, GameData.RareChestChance, GameData.RareChestMinArea, GameData.ChestId(GameData.BossChest, p.Diff),
            p.ChapterMax, c.Boss.Name, c.Boss.Image, GameData.DiffQualityOf(c, p.Diff),
            p.Diff, Enumerable.Range(0, GameData.DiffNames.Length).Select(d => Enumerable.Range(0, GameData.Chapters.Count).Any(x => ChapterOpen(p, d, x))).ToArray(),
            GameData.Chapters.Select(x => ChapterOpen(p, p.Diff, x.Index)).ToArray(), GameData.Chapters.Select(x => IsCleared(p, p.Diff, x.Index)).ToArray(),
            GameData.DiffReward[p.Diff], GameData.DiffStatScale(p.Diff, c.Index),
            GameData.AreasFor(p.Diff), GameData.BossAreaFor(p.Diff), c.Name, c.Realm,
            Enumerable.Range(0, GameData.Chapters.Count).Select(i => { var ch = GameData.ChapterFor(p.Diff, i);
                return new ChapterInfoDto(i, ch.Name, ch.Realm, ch.Enabled, ch.Boss.Name, ch.Boss.Image, ch.BossLair, ch.KeyItem, ch.BossItem); }).ToArray(),
            GameData.DiffStoneReward[p.Diff], endless);
    }

    /// <summary>Quy đổi vật phẩm của bản cũ (3 loại linh thạch, nguyên liệu luyện đan, đan phẩm chất…).</summary>
    public static void ConvertLegacy(Player p)
    {
        foreach (var inv in p.Inventory.Where(i => i.Count > 0 && !GameData.ItemById.ContainsKey(i.ItemId)).ToList())
        {
            var id = inv.ItemId;
            var q = id.LastIndexOf("_q", StringComparison.Ordinal);
            if (GameData.RemovedGearRefund(id) is > 0 and var lt) p.Add("linh_thach", inv.Count * lt);       // trang bị đã bỏ khỏi game → hoàn linh thạch
            else if (GameData.UpgradeGear(id) is { } up) p.Add(up, inv.Count);                                      // trang bị bản cũ → đúng cấp, cùng phẩm
            else if (q > 0 && GameData.ItemById.ContainsKey(id[..q])) p.Add(id[..q], inv.Count);              // đan phẩm chất → đan gốc
            else if (q > 0 && GameData.Legacy.TryGetValue(id[..q], out var lq)) p.Add(lq.To, inv.Count * lq.Factor);
            else if (GameData.Legacy.TryGetValue(id, out var l)) p.Add(l.To, inv.Count * l.Factor);
            inv.Count = 0;
        }
        foreach (var inv in p.Inventory.Where(i => i.Count > 0 && GemData.IsGemOrStone(i.ItemId)).ToList())
        {
            GemData.Add(p, inv.ItemId, (int)Math.Min(inv.Count, int.MaxValue));
            inv.Count = 0;
        }
        p.RefineRecipe = -1;
        // bản đồ theo cảnh giới (bản cũ) → bản đồ 10 chương: mọi tu sĩ bắt đầu lại từ ải 1-1
        if (p.MapVer < 1) { p.Chapter = p.ChapterMax = 0; p.Area = p.AreaMax = 1; p.MapRealm = -1; p.MapVer = 1; p.ExploreReadyAt = DateTime.UtcNow; }
        // 11/2026: Địa Ngục 1 rút từ 30 ải + Boss ải 31 xuống 15 ải + Boss ải 16: ải 16–30 cũ → ải 15, Boss ải 31 cũ → Boss ải 16.
        if (p.MapVer < 2)
        {
            if (p.Diff == 3) p.Area = p.Area >= 31 ? GameData.BossAreaFor(3) : Math.Min(p.Area, GameData.AreasFor(3));
            if (p.DiffProg.Length > 0)
                p.DiffProg = string.Join(";", DiffProgMap(p).Select(kv => $"{kv.Key}={(kv.Key.StartsWith("3.") ? Math.Min(kv.Value, GameData.AreasFor(3)) : kv.Value)}"));
            p.MapVer = 2;
        }
        p.ChapterMax = Math.Clamp(p.ChapterMax, 0, GameData.OpenChapters - 1);
        p.Chapter = Math.Clamp(p.Chapter, 0, p.ChapterMax);
        p.AreaMax = Math.Clamp(p.AreaMax, 1, GameData.Areas);
        p.Diff = Math.Clamp(p.Diff, 0, GameData.DiffNames.Length - 1);
        // map đang treo không tự đổi: thiếu mốc "đã hạ Boss" (admin map đã tắt, save cũ…) thì bổ sung mốc cho đúng chỗ đang đứng,
        // chỉ khi chương bị khóa hẳn mới về Thường. Người chơi chỉ đổi map khi tự chọn.
        if (p.Diff > 0 && !ChapterOpen(p, p.Diff, p.Chapter) && p.Chapter < GameData.OpenChapters)
        {
            for (var d = 0; d < p.Diff; d++)
                for (var c = 0; c < GameData.OpenChapters; c++) MarkCleared(p, d, c);
            for (var c = 0; c < p.Chapter; c++) MarkCleared(p, p.Diff, c);
        }
        if (!ChapterOpen(p, p.Diff, p.Chapter)) { p.Diff = 0; p.Chapter = Math.Clamp(p.Chapter, 0, p.ChapterMax); }
        p.Area = Math.Clamp(p.Area, 1, GameData.BossAreaFor(p.Diff));
        if (p.Area < GameData.BossAreaFor(p.Diff)) p.Area = Math.Min(p.Area, MapAreaMax(p));
        // bỏ kỳ "Đại viên mãn" (Trúc Cơ, Kim Đan còn 3 kỳ): tu sĩ đang ở kỳ cũ cuối → Hậu kỳ, giữ tu vi tối đa đủ đột phá
        if (p.Stage > Realm(p).Stages.Length - 1) { p.Stage = Realm(p).Stages.Length - 1; p.Qi = Math.Min(p.Qi, QiReq(p)); }
    }

    public async Task<Player> ResetAsync(Player p)
    {
        Forget(p.Id);   // nhân vật được tạo lại từ đầu: lần sau đọc database
        var spinQuota = SpinDailyFor(p);
        var petSpinQuota = SpinDailyFor(p, pet: true);
        db.Players.Remove(p);
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();
        // giữ nguyên Id để client không phải đổi
        var fresh = await CreateAsync(p.Name, p.Id);
        RecordSpinDaily(fresh, 0, spinQuota);
        RecordSpinDaily(fresh, 0, petSpinQuota, pet: true);
        fresh.LoginDay = p.LoginDay; fresh.LoginStep = p.LoginStep;   // tu lại không nhận lại quà đăng nhập hôm nay
        fresh.DqDay = p.DqDay; fresh.DqCounts = p.DqCounts; fresh.DqClaimed = p.DqClaimed;   // tu lại giữ nhiệm vụ ngày/tuần
        fresh.DqWeek = p.DqWeek; fresh.DqWeekPoints = p.DqWeekPoints; fresh.DqWeekClaimed = p.DqWeekClaimed;
        fresh.Christmas2026Earned = p.Christmas2026Earned;
        fresh.Christmas2026Hung = p.Christmas2026Hung;
        fresh.Christmas2026Claimed = p.Christmas2026Claimed;
        fresh.Christmas2026DailyEarned = p.Christmas2026DailyEarned;
        fresh.Christmas2026DailyHung = p.Christmas2026DailyHung;
        fresh.Christmas2026DailyClaimed = p.Christmas2026DailyClaimed;
        fresh.PermanentPills = p.PermanentPills;   // hạn mức trọn đời gắn với Id, tán công không cho dùng lại đan
        fresh.BiCanhState = BiCanhData.KeepDaily(p.BiCanhState);   // tu lại không được thêm lượt Thái Hư hôm nay
        fresh.LbSecret = p.LbSecret;   // giữ khóa bảng xếp hạng để ghi đè đúng dòng cũ
        AddLog(fresh, "Tán công trùng tu, bắt đầu lại từ Luyện Khí tầng 1.");
        await db.SaveChangesAsync();
        return fresh;
    }

    // ================= Bảng xếp hạng =================

    private static string NewLbSecret() => Convert.ToHexString(System.Security.Cryptography.RandomNumberGenerator.GetBytes(24));

    /// <summary>Lực chiến: cùng công thức với ô "Lực chiến" trong Hành trang (inventory.js → power).</summary>
    public static decimal Power(Player p)
    {
        var st = Stats(p, buffs: false);
        return CombatRatings.Power(st.Atk, st.Def, st.Hp, new(st.Crit, st.CritResist, st.Accuracy, st.Dodge,
            st.Combo, st.ComboResist, st.Reflect, st.ReflectResist));
    }

    /// <summary>Đặt đạo hiệu hiển thị trên bảng xếp hạng (2–20 ký tự): mỗi lần đổi tiêu 1 Thẻ đổi tên.</summary>
    public (string msg, string kind) Rename(Player p, string? name)
    {
        var n = CleanName(name);
        if (n == p.Name) throw new GameException("Đạo hiệu mới trùng đạo hiệu hiện tại.");
        if (p.Count(GameData.RenameCard) < 1) throw new GameException("Cần 1 Thẻ đổi tên (mua ở Chợ → Tạp Hóa bà Dĩm).");
        p.Add(GameData.RenameCard, -1);
        p.Name = n;
        return Log(p, $"Đổi đạo hiệu thành {n} (tiêu 1 Thẻ đổi tên).", "good");
    }

    private static string CleanName(string? name)
    {
        var n = string.Join(' ', (name ?? "").Split(' ', StringSplitOptions.RemoveEmptyEntries));
        if (n.Length is < 2 or > 20) throw new GameException("Đạo hiệu cần 2–20 ký tự.");
        if (n.Any(char.IsControl) || n.Any(c => "<>\"'`".Contains(c))) throw new GameException("Đạo hiệu có ký tự không hợp lệ.");
        return n;
    }

    public async Task SaveAsync(Player p)
    {
        if (board is not null) await board.StageAsync(p);   // online Server: bảng xếp hạng ghi cùng transaction với nhân vật
        await db.SaveChangesAsync();
        // giới hạn nhật ký để DB không phình; cache nhân vật biết số dòng → chỉ hỏi database khi vượt LogKeep
        if (playerCache?.NoteSavedLogs(p, LogShow, LogKeep) is not false)
        {
            var cutoff = await db.Logs.Where(l => l.PlayerId == p.Id).OrderByDescending(l => l.Id)
                .Skip(LogKeep).Select(l => l.Id).FirstOrDefaultAsync();
            if (cutoff > 0) playerCache?.LogsTrimmed(p, await db.Logs.Where(l => l.PlayerId == p.Id && l.Id <= cutoff).ExecuteDeleteAsync());
        }
        lb?.Track(p);   // bảng xếp hạng online: gửi nền, có giới hạn tần suất
        _arena?.TrackLoadout(p, lb?.Excluded(p) == true);   // Lôi đài: ảnh chụp kỹ năng cho người khác đánh
    }

    public Task<LeaderboardDto> LeaderboardAsync(Player p, string? by, int page = 0) => board?.GetAsync(p, by, page) ?? lb?.GetAsync(p, by, page) ?? Task.FromResult(new LeaderboardDto(false, by ?? "realm", [], null, p.Tainted, p.Name));

    /// <summary>Hồ sơ một người trên bảng xếp hạng (Server: ảnh chụp trong DB; còn lại: Supabase). Null = không có trên bảng.</summary>
    public Task<LbProfileDto?> LeaderboardProfileAsync(Player me, Guid other) =>
        board?.ProfileAsync(me, other) ?? lb?.ProfileAsync(me, other) ?? throw new GameException("Bảng xếp hạng online chưa được cấu hình.");
    public void PushLeaderboard(Player p) => lb?.Track(p, force: true);

    // ================= Nội bộ =================

    /// <summary>
    /// Cộng tu vi theo thời gian thực và chạy các chuyến thám hiểm tự động đã đến hạn
    /// (cả lúc người chơi vắng mặt, tối đa MaxOfflineSeconds).
    /// </summary>
    private void Tick(Player p, DateTime now)
    {
        if (!p.StarterChosen) { p.LastTickAt = now; p.ExploreReadyAt = now; return; }
        var gap = Math.Clamp((now - p.LastTickAt).TotalSeconds, 0, GameData.MaxOfflineSeconds);
        var before = p.Qi;
        // đan hỗ trợ: Tụ Linh cộng % tu vi trong thời gian hiệu lực; lượt vừa offline (≥ OfflineGapSeconds) thì Bế Quan nhân tu vi — lấy mức có lợi hơn, không cộng dồn
        var from = now.AddSeconds(-gap);
        var tuLinh = SupportPills.Overlap(p, SupportPills.TuLinh, from, now) * SupportPills.Value(p, SupportPills.TuLinh, from, 0);
        var beQuan = gap >= SupportPills.OfflineGapSeconds ? SupportPills.Overlap(p, SupportPills.BeQuan, from, now) * (SupportPills.Value(p, SupportPills.BeQuan, from, 1) - 1) : 0;
        p.Qi = Math.Min(QiReq(p), p.Qi + QiOf(Rate(p) * (gap + Math.Max(tuLinh, beQuan))));
        p.LastTickAt = now;

        var trips = 0;
        var losses = 0;
        var lost = 0;   // vật phẩm bỏ lại vì túi đầy
        var loot = new Dictionary<string, int>();
        string? place = null;
        // luôn tự động thám hiểm (tu sĩ của bản cũ đang bế quan thì cho đi tiếp)
        if (!p.AutoExplore)
        {
            p.AutoExplore = true;
            p.ExploreReadyAt = now.AddSeconds(ExploreSeconds(p));
        }
        string? special = null, specialKind = "gold";
        var bossWins = 0;
        string? lostTo = null;                                      // quái (đợt) đã khiến chuyến thua                                            // số lần hạ Boss trong lượt cập nhật này (khiêu chiến liên tục đến hết chìa khóa)
        var startArea = p.Area;
        var mapTag = DiffTag(p) + (p.Chapter + 1);
        var endlessRun = GameData.IsEndless(p.Diff);
        string Lbl(int a) => endlessRun ? $"tầng {a}" : $"ải {mapTag}-{a}";   // nhãn ải / tầng trong nhật ký
        var dif = p.Diff; var rm = GameData.DiffRewardAt(dif, p.Chapter);   // mức Khó / Ác mộng: thưởng nhiều hơn, tăng theo chương
        var stay = p.Cheat("map");   // admin full bản đồ: giữ nguyên ải đã chọn (không lùi khi thua, không tự sang ải / chương / mức mới); tiến độ thật vẫn ghi
        // linh thạch rơi khi hạ từng quái: thắng = mọi đợt, thua = các đợt đã hạ trước đợt cuối
        void AddStones(BattleDto bt, bool win)
        {
            var ws = bt.Waves ?? new List<WaveDto>();
            var n = ws.Take(win ? ws.Count : Math.Max(0, ws.Count - 1)).Sum(w => w.Stones);
            if (n <= 0) return;
            var got = TryAddLoot(p, "linh_thach", n);
            if (got > 0) loot["linh_thach"] = loot.GetValueOrDefault("linh_thach") + got;
        }
        var startChapter = p.Chapter;
        {
            var r = Chap(p);
            var t = p.ExploreReadyAt < now.AddSeconds(-GameData.MaxOfflineSeconds) ? now.AddSeconds(-GameData.MaxOfflineSeconds) : p.ExploreReadyAt;
            while (t <= now)
            {
                var area = p.Area;
                var tripAt = t;   // đan hỗ trợ (Tụ Linh, Tật Hành) tính theo thời điểm của chuyến
                var battle = BattleAt(p, area, t);
                trips++;
                place = GameData.AreaPlace(r, area, dif);
                if (area == GameData.BossAreaFor(p.Diff))
                {
                    // ải Boss: mỗi lần khiêu chiến tốn 1 lệnh (thắng hay thua). Thắng: rương Boss (+ nguyên liệu đột phá ở chương 1–3),
                    // lần đầu hạ Boss chương cao nhất thì mở chương kế và chuyển sang ải 1 của chương đó; còn lệnh thì khiêu chiến tiếp.
                    var freeBoss = p.Cheat("boss") && p.Count(r.KeyItem) < 1;            // admin: không cần lệnh (không tiêu hao, đánh liên tục)
                    if (!freeBoss && p.Count(r.KeyItem) < 1) { p.Area = GameData.AreasFor(p.Diff); t = t.AddSeconds(ExploreSeconds(p, tripAt)); continue; }
                    if (!freeBoss) p.Add(r.KeyItem, -1);
                    var keysLeft = p.Count(r.KeyItem);
                    var keyName = GameData.ItemById[r.KeyItem].Name;
                    if (battle.Win)
                    {
                        bossWins++;
                        AddStones(battle, true);
                        var coreDrop = r.BossItem is not null && Random.Shared.NextDouble() < GameData.BossCoreChance;   // cân bằng 11/2026: yêu hạch rơi theo tỉ lệ (cũ chắc chắn)
                        if (coreDrop) p.Add(r.BossItem!, 1);
                        p.BossKills++;
                        RecordDaily(p, DailyQuestData.EvBoss);
                        p.Qi = Math.Min(QiReq(p), p.Qi + QiOf(ExploreQi(p, tripAt) * 5 * rm));
                        var bossChest = GameData.ChestId(GameData.BossChest, dif);   // Rương Boss của mức đang đánh
                        var nChest = TryAddLoot(p, bossChest, GameData.DiffBossChests[dif]);   // Mỗi lần hạ Boss tối đa 1 rương ở mọi mức khó.
                        var chestOk = nChest > 0;
                        if (chestOk) loot[bossChest] = loot.GetValueOrDefault(bossChest) + nChest;
                        foreach(var (item,quantity) in PetLoot.RollBossMaterials(r.Index,dif,Random.Shared)){
                            var received=TryAddLoot(p,item,quantity);
                            if(received>0)loot[item]=loot.GetValueOrDefault(item)+received;
                            lost+=quantity-received;
                        }
                        var firstClear = !IsCleared(p, dif, r.Index);
                        MarkCleared(p, dif, r.Index);
                        var times = bossWins > 1 ? $" (lần {bossWins})" : "";
                        var gotText = string.Join(", ", new[] { coreDrop ? GameData.ItemById[r.BossItem!].Name : null, chestOk ? GameData.ItemById[bossChest].Name : null }.Where(x => x is not null));
                        special = $"Đánh bại {r.Boss.Name} ở {r.BossLair}{times}!{(gotText.Length > 0 ? $" Nhận {gotText}." : "")}{(chestOk ? "" : " Hành trang đầy, bỏ lại Rương Boss.")}"
                            + (freeBoss ? " [Admin: không cần lệnh]" : $" Tiêu hao {keyName}, còn {keysLeft}.");
                        specialKind = "gold";
                        // lần đầu hạ Boss (Khó / Ác mộng / Địa ngục): mở chương kế và chuyển luôn sang ải 1 của chương đó
                        if (firstClear && dif > 0 && r.Index + 1 < GameData.OpenChapters)
                        {
                            special += $" Mở chương {r.Index + 2} mức {GameData.DiffNames[dif]}!";
                            if (!stay)
                            {
                                p.Chapter = r.Index + 1; p.Area = 1;
                                special += $" Chuyển sang ải {DiffTag(p)}{p.Chapter + 1}-{p.Area}.";
                                t = t.AddSeconds(ExploreSeconds(p, tripAt));
                                break;                                               // sang chương mới: các chuyến sau tính ở lượt cập nhật kế
                            }
                        }
                        // lần đầu hạ Boss chương cuối: mở mức kế và chuyển luôn sang ải 1-1 của mức đó
                        if (firstClear && r.Index == GameData.OpenChapters - 1 && GameData.IsEndless(dif + 1))
                            special += $" Mở mức {GameData.DiffNames[dif + 1]}! Chọn ở bản đồ khi muốn thử sức.";   // Thiên Giới: người chơi tự chuyển, không bị kéo khỏi Địa Ngục 2
                        else if (firstClear && r.Index == GameData.OpenChapters - 1 && dif + 1 < GameData.DiffNames.Length)
                        {
                            if (stay) special += $" Mở mức {GameData.DiffNames[dif + 1]}!";
                            else
                            {
                                p.Diff = dif + 1; p.Chapter = 0; p.Area = MapAreaMax(p);
                                special += $" Mở mức {GameData.DiffNames[p.Diff]}! Chuyển sang ải {DiffTag(p)}1-{p.Area}.";
                            }
                            t = t.AddSeconds(ExploreSeconds(p, tripAt));
                            break;                                                   // sang mức mới: các chuyến sau tính ở lượt cập nhật kế
                        }
                        // lần đầu hạ Boss của chương cao nhất (mức Thường): mở chương kế
                        if (dif == 0 && r.Index == p.ChapterMax && p.ChapterMax + 1 < GameData.OpenChapters)
                        {
                            p.ChapterMax++; p.AreaMax = 1;
                            if (!stay) { p.Chapter = p.ChapterMax; p.Area = 1; }
                            var nc = GameData.Chapters[p.ChapterMax];
                            special += $" Mở chương {nc.Index + 1} · {nc.Name}!";
                            t = t.AddSeconds(ExploreSeconds(p, tripAt));
                            break;                                                   // sang chương mới: các chuyến sau tính ở lượt cập nhật kế
                        }
                        if (keysLeft > 0 || p.Cheat("boss")) { t = t.AddSeconds(ExploreSeconds(p, tripAt)); continue; }   // còn lệnh: ở lại ải Boss, đánh tiếp
                        special += $" Trở về ải {mapTag}-{GameData.AreasFor(p.Diff)}.";
                    }
                    else
                    {
                        losses++;
                        special = $"Không địch nổi {r.Boss.Name}, rút khỏi {r.BossLair}{(freeBoss ? "" : $" (tiêu hao {keyName}, còn {keysLeft})")}. Tu luyện thêm rồi quay lại.";
                        specialKind = "bad";
                    }
                    p.Area = GameData.AreasFor(p.Diff);
                    t = t.AddSeconds(ExploreSeconds(p, tripAt));
                    continue;
                }
                t = t.AddSeconds(ExploreSeconds(p, tripAt));
                var wander = WanderingBoss.Meet(p, area, tripAt);
                if (wander is not null)
                {
                    // Boss lang thang: thắng rơi linh thảo / tinh thạch, thua thì Boss bỏ đi; không đổi ải
                    if (battle.Win)
                    {
                        AddStones(battle, true);
                        var got = new List<string>();
                        foreach (var (item, n) in WanderingBoss.RollLoot(wander, p.Realm, Random.Shared))
                        {
                            var received = TryAddLoot(p, item, n);
                            if (received > 0) { loot[item] = loot.GetValueOrDefault(item) + received; got.Add($"{received} {GameData.ItemById[item].Name}"); }
                            lost += n - received;
                        }
                        p.Qi = Math.Min(QiReq(p), p.Qi + QiOf(ExploreQi(p, tripAt) * 2 * rm));
                        special = $"Gặp {wander.Name} ở {place} và đánh bại nó!{(got.Count > 0 ? $" Nhận {string.Join(", ", got)}." : " Hành trang đầy, bỏ lại chiến lợi phẩm.")}";
                        specialKind = "gold";
                    }
                    else
                    {
                        losses++;
                        lostTo = wander.Name;
                        special = $"Gặp {wander.Name} ở {place} nhưng không địch nổi, nó bỏ đi vào sâu trong rừng núi.";
                        specialKind = "bad";
                    }
                    continue;
                }
                if (!battle.Win)
                {
                    // thua trận: rút lui về ải trước, chỉ nhận nửa tu vi
                    losses++;
                    AddStones(battle, false);                                    // quái đã hạ trước khi thua vẫn rơi linh thạch
                    lostTo = battle.Waves is { Count: > 0 } lw ? lw[^1].Name : battle.Monster;
                    p.Qi = Math.Min(QiReq(p), p.Qi + QiOf(ExploreQi(p, tripAt) / 2 * rm));
                    if (p.Area > 1 && !stay) p.Area--;
                    continue;
                }
                AddStones(battle, true);                                          // linh thạch: rơi theo từng quái gục
                RecordDaily(p, DailyQuestData.EvKill, battle.Waves is { Count: > 0 } kw ? kw.Count : 1);   // nhiệm vụ ngày: mỗi quái gục tính 1
                foreach (var group in PetLoot.StageGroups(r,dif,area))
                {
                    if(group.Choices[0].Item=="linh_thach")continue;
                    if(Random.Shared.NextDouble()>=group.Chance)continue;
                    var d=PetLoot.Choose(group,Random.Shared);
                    var isGear = GameData.GearBaseById.TryGetValue(d.Item, out var gb);
                    if (isGear && dif > 0) gb = GameData.RealmGear(gb!, p.Realm);   // Khó / Ác mộng: đồ theo bộ cảnh giới của người chơi (Hợp Thể → Thiên Hợp)
                    var n = PetLoot.RollQuantity(d.Item, d.Min, d.Max, dif, r.Index, Random.Shared);
                    // trang bị: cấp theo cảnh giới yêu cầu của món, cấp bậc theo GameData.DropQuality (Khó / Ác mộng nâng phẩm)
                    var dropId = isGear ? GameData.RollGear(gb!.Id, GameData.DiffQuality(GameData.DiffQualityOf(r, dif) ?? GameData.DropQualityOf(gb!.MinRealm), dif, r.Index)) : d.Item;
                    var got = TryAddLoot(p, dropId, n);
                    if (got > 0) loot[dropId] = loot.GetValueOrDefault(dropId) + got;
                    lost += n - got;
                }
                p.Qi = Math.Min(QiReq(p), p.Qi + QiOf(ExploreQi(p, tripAt) * rm));
                if (endlessRun && EndlessData.IsBoss(area) && area == MapAreaMax(p))
                {
                    // Thiên Giới: tầng Boss không cần lệnh; lần đầu hạ mỗi tầng Boss nhận Rương Boss + nguyên liệu Boss, tu vi ×5 (đánh lại tầng đã qua chỉ nhận như tầng thường)
                    var bossChest = GameData.ChestId(GameData.BossChest, dif);
                    var nChest = TryAddLoot(p, bossChest, GameData.DiffBossChests[dif]);
                    if (nChest > 0) loot[bossChest] = loot.GetValueOrDefault(bossChest) + nChest;
                    foreach (var (item, quantity) in PetLoot.RollBossMaterials(r.Index, dif, Random.Shared))
                    {
                        var received = TryAddLoot(p, item, quantity);
                        if (received > 0) loot[item] = loot.GetValueOrDefault(item) + received;
                        lost += quantity - received;
                    }
                    p.BossKills++;
                    RecordDaily(p, DailyQuestData.EvBoss);
                    p.Qi = Math.Min(QiReq(p), p.Qi + QiOf(ExploreQi(p, tripAt) * 4 * rm));   // thêm 4 phần: tổng ×5 như Boss ải
                    special = $"Đánh bại Boss {battle.Monster} ở tầng {area}!{(nChest > 0 ? $" Nhận {GameData.ItemById[bossChest].Name}." : " Hành trang đầy, bỏ lại Rương Boss.")}";
                    specialKind = "gold";
                }
                if (endlessRun) lost += GrantThaiAtCore(p, area, loot);   // 12/2026: hạch Thái Ất mỗi lần hạ Boss tầng ≥ 30
                // thắng ở ải cao nhất → mở và tiến sang ải kế
                if (dif == 0 && p.Chapter == p.ChapterMax && area == p.AreaMax && p.AreaMax < GameData.AreasFor(p.Diff)) { p.AreaMax++; if (!stay) p.Area = p.AreaMax; }
                else if (dif > 0 && area == MapAreaMax(p) && area < GameData.AreasFor(p.Diff)) { SetDiffProg(p, dif, p.Chapter, area + 1); p.Area = area + 1; }
            }
            p.ExploreReadyAt = t;
        }

        var gained = Math.Floor(p.Qi - before);
        var qiText = p.Qi >= QiReq(p) && gained <= 0 ? "tu vi đã đầy bình cảnh, cần đột phá" : $"+{gained:N0} tu vi";
        var lootText = string.Join(", ", loot.Select(kv => $"+{kv.Value} {GameData.Label(GameData.ItemById[kv.Key])}"))
            + (lost > 0 ? $"{(loot.Count > 0 ? ", " : "")}hành trang đầy nên bỏ lại {lost} món" : "");
        var gotEquip = loot.Keys.Any(k => GameData.ItemById[k].Slot is not null || GameData.ItemById[k].Type == "key");
        if (special is not null) AddLog(p, special, specialKind);
        var areaTag = Lbl(startArea);
        if (p.Chapter == startChapter && p.Area != startArea && startArea <= GameData.AreasFor(dif) && trips > 0 && gap <= 60)
            AddLog(p, p.Area > startArea ? $"Qua {areaTag}, mở {Lbl(p.Area)} · {GameData.AreaPlace(Chap(p), p.Area, p.Diff)}." : $"Thua ở {areaTag}, lùi về {Lbl(p.Area)}.", p.Area > startArea ? "good" : "bad");
        if (gap > 60)
            AddLog(p, trips > 0
                ? $"Vắng mặt {Math.Round(gap / 60)} phút: thám hiểm {trips} chuyến{(losses > 0 ? $" (thua {losses})" : "")}, {qiText}{(lootText.Length > 0 ? ", " + lootText : "")}."
                : $"Vắng mặt {Math.Round(gap / 60)} phút, thu được {gained:N0} tu vi.", "gold");
        else if (special is not null && trips == 1) { }
        else if (trips > 0 && losses == trips)
            AddLog(p, $"Thám hiểm {areaTag} · {place}: bị {lostTo ?? GameData.AreaWaves(GameData.ChapterFor(dif, startChapter), startArea, dif)[0].Name} đánh trọng thương, phải rút lui. Cần thêm tấn công, máu hoặc phòng thủ.{(lootText.Length > 0 ? $" Nhặt được {lootText}." : "")}", "bad");
        else if (trips > 0)
            AddLog(p, $"Thám hiểm {areaTag} · {place}: hạ {WaveNames(GameData.ChapterFor(dif, startChapter), startArea, dif)}: {(p.Qi >= QiReq(p) && gained <= 0 ? "tu vi đã đầy" : $"+{gained:N0} tu vi")}{(lootText.Length > 0 ? ", " + lootText : "")}.", gotEquip ? "gold" : "loot");
    }

    /// <summary>Tên các đợt quái của ải, gộp loài trùng: "Yêu Lang ×2, Độc Xà" · tinh anh ghi kèm.</summary>
    private static string WaveNames(ChapterDef r, int area, int diff = 0) =>
        string.Join(", ", GameData.AreaWaves(r, area, diff).GroupBy(w => w.Name)
            .Select(g => g.First().Name + (g.Count() > 1 ? $" ×{g.Count()}" : "") + (g.First().Tier == "elite" ? " (tinh anh)" : "")));

    /// <summary>Tổng chỉ số % từ trang bị đang mặc.</summary>
    private static double Bonus(Player p, Func<ItemDef, double> stat) =>
        EquipmentEffects.ValidItems(p).Sum(stat);

    /// <summary>Tu vi mỗi giây đã tính trang bị (gồm Hấp linh).</summary>
    /// <summary>Tốc độ tu vi hiển thị cho client: tính cả Tụ Linh Đan đang có (Rate gốc vẫn dùng cho Bổ Nguyên Đan).</summary>
    private static double ShownRate(Player p) => Rate(p) * (1 + SupportPills.Value(p, SupportPills.TuLinh, DateTime.UtcNow, 0));
    private static double Rate(Player p) =>
        (p.StarterChosen ? GameData.QiRate(Realm(p), p.Stage) : 0) * (1 + (Bonus(p, i => i.QiPct) + SkillBonus(p).qi + GearEffects(p).Qi + PetTalent(p,"qi") + KyDuyen.Total(p).QiPct + SectBuff.QiPct(p.Id)) / 100) * (DateTime.UtcNow < p.DebuffUntil ? GameData.DebuffRate : 1);   // + buff Tông Môn theo cấp tông (SectBuff)

    /// <summary>Tổng hiệu ứng riêng của trang bị đang mặc, đã áp trần (xem plan "Hiệu ứng riêng theo cấp trang bị").</summary>
    public record GearFx(double Qi, double ExploreQi, double Pen, double SkillPct, double Rage, double Guard, double ExtraHit, double HpPct,
        double Dodge, double Regen, double Shield, double FirstHit, double Reflect, double Lightning, double LightningPct, double MonAtkDown,
        double CritBonus, double SetPct, double SetCrit, double SetSpeed);
    public static GearFx GearEffects(Player p)
    {
        var snapshot = EquipmentEffects.Calculate(p);
        double S(string id) => snapshot.Effects.FirstOrDefault(e => e.Id == id)?.Effective ?? 0;
        var boltPct = EquipmentEffects.ValidItems(p).SelectMany(i => i.Effects ?? Array.Empty<ItemEffect>())
            .Where(e => e.Id == "thien_loi").Select(e => e.Value2).DefaultIfEmpty(0).Max();
        var gems = GemData.GetSocketedBonuses(p);
        return new GearFx(
            S("hap_linh") + gems.QiPct,
            S("tu_linh"),
            S("pha_giap") + gems.Pen + PermanentPillData.Total(p, "pen"),
            S("linh_ap") + gems.SkillPct,
            S("tinh_tam") + gems.Rage,
            S("ho_the") + gems.Guard,
            S("lien_kich") + gems.ExtraHit,
            S("vung_than"),
            S("than_phap") + gems.Dodge,
            S("hoi_khi") + gems.Regen,
            S("tho_thuan") + gems.Shield,
            S("dia_chan"),
            S("dia_mach") + gems.Reflect,
            S("thien_loi") + gems.Lightning,
            Math.Max(boltPct, gems.LightningPct),
            S("thien_uy"),
            S("thien_menh"),
            S("set_pct"),
            S("crit"),
            S("speed"));
    }

    /// <summary>Thời lượng một chuyến: đi đường + số lượt đánh + kết thúc. Tấn công cao thì hạ quái nhanh hơn.</summary>
    /// <summary>Thời gian một chuyến thám hiểm bắt đầu lúc at (mặc định bây giờ); Tật Hành Đan rút ngắn theo phẩm.</summary>
    private static double ExploreSeconds(Player p, DateTime? at = null)
    {
        var battle = Battle(p);
        var moveSpeed = GemData.GetSocketedBonuses(p).MoveSpeed;
        var t = Math.Max(GameData.MinExploreSeconds,
            (GameData.WalkSeconds / (1 + moveSpeed / 100)
            + BattleTiming.CombatSeconds(battle, moveSpeed)));
        t *= 1 - SupportPills.Value(p, SupportPills.TatHanh, at ?? DateTime.UtcNow, 0);
        var k = FastMult(p);                                  // admin / Gói Tốc Hành: tốc độ thám hiểm ×0.5 / ×2 / ×3 / ×5
        return k != 1 ? Math.Max(1, t / k) : t;
    }

    private static EffectState[] CombatLimits(Player p)
    {
        var gems = GemData.GetSocketedBonuses(p);
        var snapshot = EquipmentEffects.Calculate(p);
        double Raw(string id) => snapshot.Effects.FirstOrDefault(e => e.Id == id)?.Raw ?? 0;
        var sk = SkillBonus(p);
        var extra = SkillExtra(p);
        var items = EquipmentEffects.ValidItems(p);
        var lv = SkillLevels(p);
        double guard = 0, dodge = 0;
        foreach (var id in p.Slots().Skip(1).Where(id => lv.GetValueOrDefault(id) > 0 && SkillData.ById.ContainsKey(id)))
        {
            var active = SkillData.Active(SkillData.ById[id], lv[id]); guard += active.shield; dodge += active.dodge;
        }
        EffectState Limit(string id, string name, double value, double cap) => new(id, name,
            Math.Round(value, 4), Math.Round(Math.Min(value, cap), 4), cap, "%");
        EffectState Uncapped(string id, string name, double value) => new(id, name, Math.Round(value, 4), Math.Round(value, 4), null, "%");
        var crit = PermanentPillData.Total(p, "crit") + 5 + PetTalent(p,"crit") + items.Sum(i => i.CritPct) + sk.crit + Raw("crit") + Raw("thien_menh") + gems.Crit + KyDuyen.Total(p).Crit;
        var basic = SkillData.ById.GetValueOrDefault(p.Slots()[SkillData.BasicSlot]);
        var stats = Stats(p);
        return new[]
        {
            Uncapped("crit", "Bạo kích chung", crit),
            Uncapped("basic_crit", "Bạo kích đòn thường", crit + (basic?.Crit ?? 0)),
            Uncapped("lien_kich", "Liên kích (gồm thần thông)", stats.Combo),
            Uncapped("combo_resist", "Kháng liên kích", stats.ComboResist),
            Uncapped("reflect", "Phản đòn", stats.Reflect),
            Uncapped("reflect_resist", "Kháng phản đòn", stats.ReflectResist),
            Limit("pha_giap", "Tổng bỏ qua thủ", Raw("pha_giap") + extra.pen + PetTalent(p,"pen"), 80),
            Limit("ho_the", "Tổng giảm sát thương", Raw("ho_the") + guard + PetTalent(p,"guard"), 60),
            Uncapped("dodge", "Né tránh", stats.Dodge),
            Limit("thien_uy", "Tổng giảm công quái", Raw("thien_uy") + sk.monAtk, 40),
            Uncapped("accuracy", "Chính xác", stats.Accuracy),
            Uncapped("gem_crit_damage", "Sát thương bạo kích cộng thêm", gems.CritDamage + PermanentPillData.Total(p, "critDamage")),
            Limit("gem_block", "Tỉ lệ block 50% sát thương", gems.Block, 50),
            Uncapped("gem_lifesteal", "Hút máu theo sát thương thực", gems.LifeSteal + PermanentPillData.Total(p, "lifeSteal")),
            Uncapped("crit_resist", "Kháng bạo kích", stats.CritResist),
            new EffectState("rage_per_hit", "Nộ mỗi đòn trúng", SkillData.RagePerHit + gems.RagePerHit, GemCombat.RagePerHit(gems), SkillData.RagePerHit + GemCombat.MaxBonusRagePerHit, " nộ"),
            Limit("gem_move_speed", "Tốc độ chạy từ Tinh Thạch", gems.MoveSpeed, 60),
            Limit("gem_regen", "Hồi máu mỗi lượt từ Tinh Thạch", gems.Regen, 10),
            Limit("gem_absorb", "Hấp thụ sát thương", gems.Absorb, 40),
            Limit("gem_elite_reduction", "Giảm sát thương từ quái tinh anh", gems.EliteReduction, 30),
            Limit("gem_boss_reduction", "Giảm sát thương từ boss", gems.BossReduction, 30),
            Limit("gem_absorb_heal", "Tỉ lệ chuyển hấp thụ thành máu", gems.AbsorbHealChance, 50)
        };
    }

    private static StatSourceDto[] StatSources(Player p)
    {
        var b = GameData.BaseStats(Realm(p), p.Stage);
        var items = EquipmentEffects.ValidItems(p);
        var sk = SkillBonus(p);
        var fx = GearEffects(p);
        var effects = EquipmentEffects.Calculate(p);
        var sets = effects.SetBonuses;
        double ItemEffect(string id) => (effects.Effects.FirstOrDefault(e => e.Id == id)?.Effective ?? 0) - sets.GetValueOrDefault(id);
        var ability = DivineAbility.For(p);
        var gems = GemData.GetSocketedBonuses(p);
        var levels = SkillLevels(p);
        var equippedDodge = p.Slots().Skip(1).Where(id => levels.GetValueOrDefault(id) > 0 && SkillData.ById.ContainsKey(id))
            .Sum(id => SkillData.Active(SkillData.ById[id], levels[id]).dodge);
        var tt = KyDuyen.Total(p);
        return new[]
        {
            new StatSourceDto("Nền cảnh giới", b.Atk, b.Def, b.Hp, Crit: 5,
                Dodge: p.Realm >= 1 ? GameData.BaseSpeed[Math.Min(p.Realm, GameData.BaseSpeed.Length - 1)] : 0),
            new StatSourceDto("Trang bị trực tiếp", items.Sum(i => (decimal)i.Atk), items.Sum(i => (decimal)i.Def), items.Sum(i => (decimal)i.Hp),   // decimal: bộ Kim Tiên phẩm cao vượt int
                Crit: items.Sum(i => i.CritPct), Dodge: items.Sum(i => i.SpeedPct), Qi: items.Sum(i => i.QiPct),
                Accuracy: items.Sum(i => i.AccuracyPct), CritResist: items.Sum(i => i.CritResistPct),
                Combo: items.Sum(i => i.ComboPct), ComboResist: items.Sum(i => i.ComboResistPct),
                Reflect: items.Sum(i => i.ReflectPct), ReflectResist: items.Sum(i => i.ReflectResistPct)),
            new StatSourceDto("Khảm Tinh Thạch", gems.Atk, gems.Def, gems.Hp, Crit: gems.Crit, Dodge: gems.Speed + gems.Dodge, Accuracy: gems.Accuracy, Qi: gems.QiPct,
                CritResist: gems.CritResist, Combo: gems.ExtraHit, Reflect: gems.Reflect,
                ComboResist: gems.ComboResist, ReflectResist: gems.ReflectResist),
            new StatSourceDto("Linh thú", PetBonus(p).Atk, PetBonus(p).Def, PetBonus(p).Hp, AtkPct: PetTalent(p,"atk"), DefPct: PetTalent(p,"def"), HpPct: PetTalent(p,"hp"), Crit: PetTalent(p,"crit"), Dodge: PetTalent(p,"speed"), Qi: PetTalent(p,"qi"), Combo: PetTalent(p,"extra")),
            new StatSourceDto("Đan vĩnh viễn", (decimal)PermanentPillData.Total(p, "atk"), (decimal)PermanentPillData.Total(p, "def"), (decimal)PermanentPillData.Total(p, "hp"), Crit: PermanentPillData.Total(p, "crit"), Dodge: PermanentPillData.Total(p, "dodge"), Accuracy: PermanentPillData.Total(p, "accuracy"), Combo: PermanentPillData.Total(p, "combo")),
            new StatSourceDto("Luyện thể", Def: p.BodyDef, Hp: p.BodyHp),
            new StatSourceDto("Thiên Thư", AtkPct: tt.AtkPct, DefPct: tt.DefPct, HpPct: tt.HpPct, Crit: tt.Crit, Qi: tt.QiPct),
            new StatSourceDto("Công pháp", AtkPct: sk.atk, DefPct: sk.def, HpPct: sk.hp, Crit: sk.crit, Dodge: sk.speed + equippedDodge, Qi: sk.qi),
            new StatSourceDto("Hiệu ứng món", Dodge: fx.Dodge - gems.Dodge, HpPct: fx.HpPct, Qi: fx.Qi - sets.GetValueOrDefault("hap_linh"),
                Crit: ItemEffect("crit") + ItemEffect("thien_menh"), CritResist: ItemEffect("crit_resist"),
                Combo: ItemEffect("lien_kich"), Reflect: ItemEffect("dia_mach")),
            new StatSourceDto("Thưởng bộ", AtkPct: fx.SetPct, DefPct: fx.SetPct, HpPct: fx.SetPct,
                Crit: fx.SetCrit + sets.GetValueOrDefault("thien_menh"), Dodge: fx.SetSpeed, Qi: sets.GetValueOrDefault("hap_linh"),
                CritResist: sets.GetValueOrDefault("crit_resist"), Combo: sets.GetValueOrDefault("lien_kich"), Reflect: sets.GetValueOrDefault("dia_mach")),
            new StatSourceDto("Thần thông", Combo: ability.Tier == 8 ? DivineAbility.ExtraBonus(ability.SetRealm) : 0),
            new StatSourceDto("Linh đan", AtkPct: SpecialPillData.BanDaoBonus(p) + ChienYPct(p), DefPct: ChienYPct(p), HpPct: SpecialPillData.BanDaoBonus(p))
        };
    }

    private static double ChienYPct(Player p) => SupportPills.Value(p, SupportPills.ChienY, DateTime.UtcNow, 0) * 100;

    /// <summary>Chỉ số chiến đấu = chỉ số gốc theo cảnh giới/tầng + trang bị.</summary>
    /// <param name="buffs">false: bỏ đan hỗ trợ có thời hạn (Chiến Ý) — dùng cho Lôi đài và Lực chiến xếp hạng.</param>
    public static CombatStats Stats(Player p, bool buffs = true)
    {
        var b = GameData.BaseStats(Realm(p), p.Stage);
        var items = EquipmentEffects.ValidItems(p);
        decimal Sum(Func<ItemDef, int> f) => items.Sum(i => (decimal)f(i));
        var forge = ForgeData.Levels(p);                                         // Lò Rèn: % theo cấp của ô
        double ForgeMult(string slot) => ForgeData.BonusMult(forge, slot);                              // Linh Văn Khắc: % chỉ số rèn ×1,1
        decimal SumF(Func<ItemDef, long> f) => items.Sum(i => f(i) * (1 + (decimal)(ForgeData.BonusPct(forge.GetValueOrDefault(i.Slot!)) * ForgeMult(i.Slot!)) / 100));
        double SumD(Func<ItemDef, double> f) => items.Sum(f);
        var baseSpeed = GameData.BaseSpeed[Math.Min(p.Realm, GameData.BaseSpeed.Length - 1)];
        bool On(string id) => p.Realm >= GameData.ExtraStats.First(x => x.Id == id).MinRealm;
        var weak = DateTime.UtcNow < p.DebuffUntil ? GameData.DebuffStat : 1;   // tẩu hỏa nhập ma
        var sk = SkillBonus(p);                                                  // công pháp bị động
        var fx = GearEffects(p);                                                 // Vững thân (máu) + thưởng cùng bộ
        var gems = GemData.GetSocketedBonuses(p);
        var legacyDodge = Math.Max(0, (On("dodge") ? baseSpeed : 0) + SumD(i => i.SpeedPct) + fx.SetSpeed + sk.speed + PetTalent(p,"speed") + gems.Speed);
        var levels = SkillLevels(p);
        var activeDodge = p.Slots().Skip(1).Where(id => levels.GetValueOrDefault(id) > 0 && SkillData.ById.ContainsKey(id))
            .Sum(id => SkillData.Active(SkillData.ById[id], levels[id]).dodge);
        var ability = DivineAbility.For(p);
        var combo = SumD(i => i.ComboPct) + fx.ExtraHit + PetTalent(p,"extra");
        if (ability.Tier == 8) combo += DivineAbility.ExtraBonus(ability.SetRealm);
        var critResist = SumD(i => i.CritResistPct) + gems.CritResist
            + EquipmentEffects.Calculate(p).Effects.Where(e => e.Id == "crit_resist").Sum(e => e.Effective);
        var tt = KyDuyen.Total(p);                                               // Thiên Thư: quyển đã đủ + kết thúc
        var banDao = SpecialPillData.BanDaoBonus(p);                             // Bàn Đào Trường Sinh Đan: +% máu/công vĩnh viễn
        var chienY = buffs ? ChienYPct(p) : 0;                                   // Hỗn Nguyên Chiến Ý Đan: +% công/thủ
        return new CombatStats(
            CombatNumber.Clamp((b.Atk + SumF(i => i.Atk) + PetBonus(p).Atk + gems.Atk + (decimal)PermanentPillData.Total(p, "atk")) * CombatNumber.Factor(weak * (1 + (sk.atk + fx.SetPct + PetTalent(p,"atk") + tt.AtkPct + banDao + chienY) / 100))),
            CombatNumber.Clamp((b.Hp + SumF(i => i.Hp) + p.BodyHp + PetBonus(p).Hp + gems.Hp + (decimal)PermanentPillData.Total(p, "hp")) * CombatNumber.Factor(1 + (sk.hp + fx.HpPct + fx.SetPct + PetTalent(p,"hp") + tt.HpPct + banDao) / 100)),
            CombatNumber.Clamp((b.Def + SumF(i => i.Def) + p.BodyDef + PetBonus(p).Def + gems.Def + (decimal)PermanentPillData.Total(p, "def")) * CombatNumber.Factor(weak * (1 + (sk.def + fx.SetPct + PetTalent(p,"def") + tt.DefPct + chienY) / 100))),
            legacyDodge,
            Math.Max(0, 5 + SumD(i => i.CritPct) + sk.crit + fx.SetCrit + fx.CritBonus + PetTalent(p,"crit") + gems.Crit + tt.Crit + PermanentPillData.Total(p, "crit")),
            CombatDodge.Chance(legacyDodge, fx.Dodge, activeDodge) + PermanentPillData.Total(p, "dodge"), SumD(i => i.AccuracyPct) + gems.Accuracy + PermanentPillData.Total(p, "accuracy"), gems.MoveSpeed, combo + PermanentPillData.Total(p, "combo"),
            critResist + tt.ResistAll, SumD(i => i.ComboResistPct) + gems.ComboResist + tt.ResistAll, SumD(i => i.ReflectPct) + fx.Reflect, SumD(i => i.ReflectResistPct) + gems.ReflectResist + tt.ResistAll);
    }

    /// <summary>
    /// Trận đánh theo lượt với hạt giống cố định theo chuyến: tu sĩ đánh trước, quái phản đòn sau mỗi lượt.
    /// Thắng nếu hạ được quái trước khi hết máu.
    /// </summary>
    public static BattleDto Battle(Player p) => BattleAt(p, p.Area);

    /// <param name="trip">Thời điểm kết thúc chuyến (mặc định ExploreReadyAt): làm hạt giống ngẫu nhiên cố định
    /// để trận client đang diễn và trận server chốt kết quả ra cùng một kết quả (thiêu đốt 30%).</param>
    /// <param name="foe">Đánh riêng một quái thay cho các đợt của ải (quái ẩn / Boss kỳ duyên).</param>
    public static BattleDto BattleAt(Player p, int area, DateTime? trip = null, bool forecast = false, MonsterDef? foe = null)
    {
        var tripSec = (trip ?? p.ExploreReadyAt).Ticks / TimeSpan.TicksPerSecond;
        var rng = new Random(unchecked((p.Id.GetHashCode() * 31 + area) * 31 + (int)(tripSec % 1_000_000_007)));
        var stoneRng = new Random(unchecked((p.Id.GetHashCode() * 37 + area) * 41 + (int)(tripSec % 1_000_000_007)));   // linh thạch mỗi quái: cùng chuyến ra cùng số ở client và server
        var dodgeRng = new Random(unchecked((p.Id.GetHashCode() * 53 + area) * 59 + (int)(tripSec % 1_000_000_007)));
        var activePet=p.Pets.FirstOrDefault(x=>x.Slot==1 && PetData.ById.ContainsKey(x.DefId));
        var petDef=activePet is null?null:PetData.ById[activePet.DefId];
        var petCasts=new List<PetCastDto>();
        var st = Stats(p);
        var petCombat = activePet is null || petDef is null ? null : new PetCombat(petDef, activePet.Form, st, PetData.StarsOf(activePet),
            new Random(unchecked((p.Id.GetHashCode()*71+area)*73+(int)(tripSec%1_000_000_007))),PetData.QualityOf(activePet,petDef)==5,
            PetStats(p, activePet), PetData.QualityOf(activePet, petDef));   // Linh Uy: chỉ số riêng + phẩm riêng của con
        var fx = GearEffects(p);                               // hiệu ứng riêng của trang bị theo cấp
        var gems = PermanentPillData.CombatBonuses(p);
        var down = Math.Min(40, SkillBonus(p).monAtk + fx.MonAtkDown);   // công pháp khống chế + Thiên uy làm yếu đòn quái
        var (skillPct, pen, burnPct) = SkillExtra(p);                   // Hỏa Tụ / Liệt Diễm Tâm / Xích Diễm Đạo Thể · Hỏa Linh Chân Ý
        pen = Math.Min(80, pen + fx.Pen + PetTalent(p,"pen")); skillPct += fx.SkillPct;      // Phá giáp · Linh áp
        // các đợt quái của ải (ải thường 3 đợt, ải Boss 1): đã trừ công (khống chế) và thủ (phá giáp)
        var wander = forecast || foe is not null ? null : WanderingBoss.Meet(p, area, trip ?? p.ExploreReadyAt);   // Boss lang thang: thay cả chuyến bằng 1 đợt Boss theo cảnh giới
        var waves = (foe is not null ? new[] { foe } : wander is null ? GameData.AreaWaves(Chap(p), area, p.Diff) : new[] { WanderingBoss.Monster(wander, p.Realm, p.Stage) }).Select(w => w with {
            Atk = down > 0 ? CombatNumber.Round((double)w.Atk * (1 - down / 100)) : w.Atk,
            Def = pen > 0 ? CombatNumber.Clamp(Math.Floor((double)w.Def * (1 - pen / 100))) : w.Def }).ToArray();   // làm tròn xuống: quái thủ thấp vẫn thấy tác dụng
        var heroCritResistance = st.CritResist;
        var wave = 0; var m = waves[0];
        var hellStates = new List<HellMonsterCombat>();
        HellMonsterCombat? hell = GameData.IsHell(p.Diff) ? new(m, SkillChapter(p), wave) : null;
        if (hell is not null) hellStates.Add(hell);
        double critMult = 0.5 + (PetTalent(p,"critdmg") + gems.CritDamage + KyDuyen.Total(p).CritDmg)/100;
        var power = (double)st.Atk * (1 + Math.Min(100, CombatRatingRules.Opposed(st.Crit, m.CritResist)) / 100 * critMult);
        // đòn đánh thường = chiêu ở ô 1 (Hỏa Cầu / Thủy Cầu), chưa đặt thì đánh 100% công
        var lv = SkillLevels(p);
        var basicId = p.Slots()[SkillData.BasicSlot];
        if (!SkillData.ById.TryGetValue(basicId, out var selectedBasic) || selectedBasic.Tree != "basic") basicId = "hoa_cau";
        var bdef = SkillData.ById[basicId];        // mặc định: Hỏa Cầu
        var bpower = (double)st.Atk;
        var heroBase = CombatNumber.Round(bpower * bdef.DmgBase * (1 + skillPct / 100) / 100);
        var heroElement = CultivationManuals.Active(p);
        double HeroK(MonsterDef x) => ElementCounter.Multiplier(heroElement, MonsterElements.Of(x.Image));   // tương khắc: sau khi trừ thủ
        decimal HeroDmgVs(MonsterDef x) => Math.Max(1, CombatNumber.Scale(Math.Max(1, heroBase - x.Def), HeroK(x)));
        var heroDmg = HeroDmgVs(m);

        // kỹ năng trong ô: chiêu công tự thi triển theo lượt, chiêu thủ giảm sát thương, khống làm quái đứng yên, thân pháp né đòn
        var equipped = p.Slots().Skip(1).Where(id => id.Length > 0 && lv.GetValueOrDefault(id) > 0 && SkillData.ById.ContainsKey(id))
            .Select(id => (s: SkillData.ById[id], l: lv[id])).ToList();
        var activeManual = heroElement;
        double shield = 0, dodge = 0, burn = 0; int stun = 0;
        foreach (var (s, l) in equipped)
        {
            var a = SkillData.Active(s, l);
            shield += a.shield; dodge += a.dodge; stun += SkillSecondaryEffects.DebuffEnabled(activeManual, s.Element) ? a.stun : 0;
            burn += SkillSecondaryEffects.DebuffEnabled(activeManual, s.Element) && a.burn > 0 ? SkillData.Damage(s, l) * a.burn / 100 : 0;
        }
        shield = Math.Min(60, shield + fx.Guard + PetTalent(p,"guard")); dodge = st.Dodge; stun = Math.Min(4, stun);
        var secondary = new SkillEffectCombat(activeManual, SkillSecondaryEffects.PassiveBonuses(lv)); var currentTurn = 0;
        var openingCut = false;   // hiệu ứng bất lợi mới (thiêu đốt, khống, suy yếu…) đè khống đầu trận của đợt này
        var secondaryRng = new Random(unchecked((p.Id.GetHashCode() * 83 + area) * 89 + (int)(tripSec % 1_000_000_007)));
        decimal BaseMonHit(double atk, bool withSecondary = true) => p.Cheat("god") ? 0 : Math.Max(1, CombatNumber.Round(Math.Max(1, atk * (1 - Math.Min(40, (petCombat?.AttackDown ?? 0) + (withSecondary ? secondary.AttackDown(currentTurn) : 0)) / 100) - (double)st.Def) * (1 - Math.Min(60, shield + (petCombat?.GuardBonus ?? 0)) / 100)));   // Né xử lý riêng từng đòn.
        decimal MonHit(double atk, bool withSecondary = true, MonsterDef? x = null, bool element = true)   // element=false: phản đòn theo chỉ số không chịu tương khắc
        {
            var hit = GemCombat.ReduceMonsterDamage(BaseMonHit(atk, withSecondary), gems, m.Tier);
            var k = element ? ElementCounter.Multiplier(MonsterElements.Of((x ?? m).Image), heroElement) : 1;
            return k == 1 || hit <= 0 ? hit : Math.Max(1, CombatNumber.Scale(hit, k));
        }
        var monDmg = MonHit((double)m.Atk);
        // Boss: kỹ năng ẩn — Yêu thân (giảm sát thương nhận) · Cuồng bạo (máu thấp thì công tăng)
        var isBoss = GameData.IsBossArea(p.Diff, area);
        var trait = isBoss ? GameData.DiffTrait(Chap(p), p.Diff) : null;
        double TakeK(MonsterDef x) => x.Tier == "elite" ? 1 - GameData.EliteDmgReduce / 100 : trait is null ? 1 : 1 - trait.DmgReduce / 100;   // tinh anh: giảm 5% sát thương nhận
        var takeK = TakeK(m);
        double PetK()   // tương khắc của linh thú: hệ có lợi nhất của loài so với hệ quái đang đánh
        {
            if (petDef is null) return takeK;
            var target = MonsterElements.Of(m.Image);
            return takeK * ElementCounter.Multiplier(ElementCounter.Best(petDef.Elements, target), target);
        }
        var monDmgEnr = trait is null ? monDmg : MonHit((double)m.Atk * (1 + trait.EnrageAtk / 100));
        var enraged = false; var enrageAt = -1;

        // Thiêu đốt: 5% máu tối đa, hai lượt kể cả lượt kích hoạt; không cộng dồn.
        var passiveBurn = burnPct > 0 || burn > 0;                                       // bị động: 30% mỗi lượt từ lượt 2
        var basicDebuffChance = SkillSecondaryEffects.BasicChance(bdef, lv, activeManual, SkillSecondaryEffects.PassiveBonuses(lv));   // đòn thường gây hiệu ứng bất lợi cùng hệ
        var canBurn = passiveBurn || equipped.Any(e => SkillData.ActiveBurnChance(e.s, e.l, activeManual) > 0)   // kỹ năng Hỏa: % theo cấp khi tung
            || basicDebuffChance > 0 && SkillSecondaryEffects.ForBasic(bdef)?.Kind is "burn" or "poison";
        var burning = new CombatBurn();
        var burnDmg = canBurn ? Math.Max(1, CombatNumber.Round(m.Hp * .05m)) : 0;
        var burnDamage = new List<decimal>();
        // hiệu ứng trang bị: khiên đầu trận · đòn Địa chấn · tia Thiên lôi · hồi máu mỗi lượt
        var guard = CombatNumber.Scale(st.Hp, fx.Shield / 100) + (petCombat?.InitialShield() ?? 0); var guardLeft = guard;
        var firstHit = fx.FirstHit > 0 ? Math.Max(1, CombatNumber.Round(power * fx.FirstHit / 100)) : 0;
        var boltDmg = fx.Lightning > 0 ? Math.Max(1, CombatNumber.Round(power * fx.LightningPct / 100)) : 0;
        var regen = CombatNumber.Scale(st.Hp, (fx.Regen + PetTalent(p,"regen")) / 100);
        var woodLevels = SkillLevels(p);
        double WoodBonus(Func<SkillDef, double> value) => woodLevels.Sum(kv => SkillData.ById.TryGetValue(kv.Key, out var def) && def.Element == "moc" ? value(def) * def.Factor(kv.Value) * CultivationManuals.Rate(CultivationManuals.Active(p), "moc") : 0);
        var woodHeal = WoodBonus(s => s.HealOnCastPct);
        var woodEmergency = WoodBonus(s => s.EmergencyHealPct);
        var woodRecovered = false;
        var ability = DivineAbility.For(p);
        var divine = new DivineCombat(ability.Tier, ability.SetRealm, st.Hp);   // chỉ số thần thông theo cảnh giới của bộ
        var divineRng = new Random(unchecked((p.Id.GetHashCode()*71+area)*79+(int)(tripSec%1_000_000_007)));
        var extraChance = ComboCombat.Chance(st.Combo, m.ComboResist);   // Một nguồn kháng từ hồ sơ quái.
        var divineTurns = new List<DivineTurnDto>();
        var hitBoosted = false;
        decimal monHp = m.Hp, heroHp = st.Hp; int turns = 0, rage = Math.Clamp((int)fx.Rage, 0, SkillData.RageStartMax), tw = 0; var win = false;   // Tĩnh tâm: vào trận đã có nộ · tw: lượt trong đợt
        var waveFirst = new List<int> { 0 };                                  // lượt (thật) bắt đầu mỗi đợt
        bool NextWave(int t)                                                  // hạ xong đợt này: quái đợt sau bước vào, máu tu sĩ giữ nguyên
        {
            if (wave + 1 >= waves.Length) return false;
            wave++; m = waves[wave]; heroDmg = HeroDmgVs(m); monDmg = MonHit((double)m.Atk); monDmgEnr = monDmg; takeK = TakeK(m);
            extraChance = ComboCombat.Chance(st.Combo, m.ComboResist);
            hell = GameData.IsHell(p.Diff) ? new(m, SkillChapter(p), wave) : null;
            if (hell is not null) hellStates.Add(hell);
            monHp = m.Hp; burning.Reset(); secondary.ClearEnemy(); petCombat?.NextWave(); openingCut = false; tw = -1; waveFirst.Add(t + 1);
            return true;
        }
        var enemyRage = new MonsterRageCombat(m.Tier, m.Image);
        var enemyRages = new List<MonsterRageTurnDto>();
        var monLeft = new List<decimal>(); var heroLeft = new List<decimal>(); var skip = new List<bool>(); var casts = new List<CastDto>(); var rages = new List<int>(); var burns = new List<bool>();
        var bolts = new List<bool>(); var extras = new List<bool>(); var heals = new List<decimal>(); var reflects = new List<decimal>(); var guards = new List<decimal>();
        var monsterCriticals = new List<bool>();
        var monsterExtraDamage = new List<decimal>();
        var monsterReflectDamage = new List<decimal>();
        var basicDamage = new List<decimal>(); var basicCritical = new List<bool>();
        var extraDamage = new List<decimal>(); var extraCritical = new List<bool>();
        var dodged = new List<bool>();
        var monControl = new List<string>(); var shatters = new List<bool>();   // loại khống chặn phản công · lượt đánh vỡ băng (+10%)
        var basicSecondary = new List<string>(); var dotKinds = new List<string>();   // loại sát thương theo lượt mỗi lượt: "burn" · "poison"                                 // hiệu ứng bất lợi do đòn thường gây ra mỗi lượt ("" = không)
        var weakened = new List<bool>(); var windGuard = new List<bool>(); var counterDamage = new List<decimal>();
        var heroBefore = new List<decimal>(); var guardBefore = new List<decimal>();
        var petTargetBurning = false;
        var landedHits = 0;
        decimal HitDamage(double raw, bool critical, bool boost = true, bool ultimate = false)
        {
            if (!GemCombat.Hits(rng, st.Accuracy + secondary.AccuracyBonus(currentTurn), m.Dodge)) return 0;
            landedHits++;
            var damage=Math.Max(1, CombatNumber.Round(Math.Max(1, raw * (critical ? 1 + critMult : 1) - (double)m.Def) * takeK * HeroK(m)));
            damage = petCombat?.AmplifyOwner(damage, critical, petTargetBurning) ?? damage;
            if(!boost)return hell is null ? damage : hell.Resist(hell.OwnerDamage(damage), ultimate);
            var amplified=divine.Amplify(damage);
            hitBoosted |= amplified!=damage;
            return hell is null ? amplified : hell.Resist(hell.OwnerDamage(amplified), ultimate);   // Boss Địa Ngục: nội tại Ngục Thể
        }
        // thứ tự mỗi lượt (giữ cố định để gieo số giống nhau): thiêu đốt → thiên lôi → đòn thường / kỹ năng → liên kích → quái đánh → phản đòn → hồi máu
        for (var t = 0; t < 150; t++, tw++)
        {
            if (tw == 0) enemyRage = new(m.Tier, m.Image);
            enemyRages.Add(new(enemyRage.Rage, enemyRage.Rage, false, enemyRage.SkillId));
            monsterCriticals.Add(false);
            monsterExtraDamage.Add(0); monsterReflectDamage.Add(0);
            currentTurn = t; landedHits = 0; decimal pendingSkillHeal = 0; counterDamage.Add(0);
            var rebornOnCounter = false;
            heroBefore.Add(heroHp); guardBefore.Add(guardLeft);
            hell?.BeginTurn(t, tw);
            divine.BeginTurn(); hitBoosted=false;
            divineTurns.Add(new(false,false,false,divine.Charged));
            decimal dmg = 0; decimal castLeech = 0;   // Thủy: hút máu từ chiêu chủ động (hồi sau khi đánh)
            petTargetBurning = petCombat?.Burning == true;
            var petPulse = petCombat?.BeginTurn(t, ref heroHp, monHp, m.Def, PetK());
            if (petPulse is not null) petCasts.Add(petPulse);
            var preMiracle=petCombat?.TryMiracle(t,ref heroHp,monHp,m.Def,PetK());
            if (petCombat?.NewDebuff.Length > 0) { burning.Reset(); secondary.ClearEnemy(); openingCut = true; } // debuff mới nhất đè debuff cũ
            if(preMiracle is not null)petCasts.Add(preMiracle);
            var burnTrig = passiveBurn && tw > 0 && rng.Next(100) < SkillData.BurnChance;
            if (burnTrig) { petCombat?.ClearDebuffs(); secondary.ClearEnemy(); openingCut = true; burning.Apply("burn"); } // thiêu đốt mới đè khống / suy yếu
            decimal burnHit = 0;                                   // đốt / độc trừ máu ở lượt của địch, trước khi quái hành động (xem dưới)
            petTargetBurning |= burning.TurnsLeft > 0;
            burnDamage.Add(0); dotKinds.Add(""); burns.Add(false);
            var bolt = boltDmg > 0 && rng.NextDouble() * 100 < fx.Lightning;   // tỉ lệ có phần lẻ (vd 15.8%): so số thực, không làm tròn lên           // Thiên lôi
            if (bolt) dmg = CombatNumber.Add(dmg, boltDmg);
            bolts.Add(bolt);
            if (t == 0) dmg = CombatNumber.Add(dmg, firstHit);                                       // Địa chấn
            var full = rage >= SkillData.RageMax; var fired = false;          // đầu lượt đã đủ 100 nộ → lượt này tung kỹ năng chủ động
            foreach (var (s, l) in equipped)
            {
                var a = SkillData.Active(s, l);
                var pct = SkillData.Damage(s, l);
                if (pct == 0 || a.stun > 0 && a.burn > 0)
                {
                    if (t == 0) casts.Add(new CastDto(0, s.Id, s.Name, s.Anim, 0));   // chiêu thủ / khống / thân pháp: thi triển đầu trận
                    continue;
                }
                if (!full) continue;                                           // đủ 100 nộ mới tung kỹ năng chủ động
                fired = true;
                var critical = CombatRatingRules.Roll(rng, st.Crit, m.CritResist);
                var cd = HitDamage((double)st.Atk * pct * (1 + skillPct / 100) / 100, critical, ultimate: true);
                // Phần sát thương phụ được giảm theo Yêu thân một lần trước khi cộng các đòn.
                casts.Add(new CastDto(t, s.Id, s.Name, s.Anim, cd, critical && cd > 0, Ultimate: true));
                var (castEndHeal, castSteal) = SkillSecondaryEffects.CastHeal(s, cd, st.Hp);   // Mộc hồi cuối lượt · Thủy hút máu
                pendingSkillHeal += castEndHeal; castLeech += castSteal;
                var targetAlive = SkillSecondaryEffects.TargetSurvives(monHp, dmg, takeK,
                    CombatNumber.Round(burnHit + (petPulse?.Dmg ?? 0) + (preMiracle?.Dmg ?? 0) + casts.Where(c => c.Turn == t).Sum(c => c.Dmg)));
                var proc = cd > 0 ? secondary.TryApply(s, l, t, secondaryRng, targetAlive) : null;
                if (proc is not null)
                {
                    casts[^1] = casts[^1] with { Secondary = proc.Kind };
                    if (proc.Target == "monster") { burning.Reset(); petCombat?.ClearDebuffs(); openingCut = true; petTargetBurning = proc.Kind == "burn"; }
                    if (proc.Kind is "burn" or "poison") { burning.Apply(proc.Kind); petTargetBurning = true; }   // thiêu đốt 5% × 2 lượt · nhiễm độc 3% × 4 lượt, tính từ lượt địch này
                }
            }
            if (takeK < 1) dmg = CombatNumber.Scale(dmg, takeK);
            dmg = CombatNumber.Round(dmg + burnHit + (petPulse?.Dmg ?? 0) + (preMiracle?.Dmg ?? 0)); // sát thương linh thú đã tính giảm riêng
            dmg = CombatNumber.Round(dmg + casts.Where(c => c.Turn == t).Sum(c => c.Dmg));
            var basicCrit = !fired && CombatRatingRules.Roll(rng, st.Crit + bdef.Crit, m.CritResist);
            var basicHit = fired ? 0 : HitDamage(bpower * bdef.DmgBase * (1 + skillPct / 100) / 100, basicCrit);
            basicDamage.Add(basicHit); basicCritical.Add(basicCrit && basicHit > 0);
            var basicProc = basicHit > 0 && basicDebuffChance > 0   // đòn thường trúng: thử gây hiệu ứng bất lợi cùng hệ (rng riêng, không lệch chuỗi số chính)
                ? secondary.TryApplyBasic(bdef, lv, t, secondaryRng, monHp > CombatNumber.Add(dmg, basicHit)) : null;
            basicSecondary.Add(basicProc?.Kind ?? "");
            if (basicProc is not null)
            {
                burning.Reset(); petCombat?.ClearDebuffs(); petTargetBurning = false; openingCut = true;   // hiệu ứng mới đè hiệu ứng cũ
                if (basicProc.Kind is "burn" or "poison") { burning.Apply(basicProc.Kind); petTargetBurning = true; }
            }
            if (fired) rage = 0;                                               // tung chiêu thay cho đòn thường, nộ về 0
            else { dmg = CombatNumber.Add(dmg, basicHit); if (basicHit > 0) rage = Math.Min(SkillData.RageMax, rage + GemCombat.RagePerHit(gems)); }
            if (fired) rage = Math.Min(SkillData.RageMax, rage + GemCombat.RagePerHit(gems) * landedHits);
            var extra = ComboCombat.Roll(rng, st.Combo, m.ComboResist);
            var extraCrit = false;
            decimal extraHit = 0;
            var rageBonusHits = Math.Clamp(gems.ExtraAttacks,0,1);
            var bonusHits = rageBonusHits + (extra ? 1 : 0);
            for (var hitIndex = 0; hitIndex < bonusHits; hitIndex++)
            {
                var critical = CombatRatingRules.Roll(rng, st.Crit + bdef.Crit, m.CritResist);
                var hit = HitDamage(bpower * bdef.DmgBase * (1 + skillPct / 100) / 100, critical, false);
                extraHit = CombatNumber.Add(extraHit, hit); extraCrit |= critical && hit > 0;
                if (hit > 0 && hitIndex < rageBonusHits) rage = Math.Min(SkillData.RageMax, rage + GemCombat.RagePerHit(gems));
            }
            extra = extraHit > 0;
            dmg = CombatNumber.Add(dmg, extraHit);
            var shatter = petCombat?.Shatter(t) == true || secondary.Shatter(t); // băng từ skill hoặc linh thú, chỉ một lần +10%
            if (shatter) dmg = CombatNumber.Scale(dmg, 1 + PetData.FreezeDamageBonus);
            shatters.Add(shatter);
            extraDamage.Add(extraHit); extraCritical.Add(extraCrit);
            extras.Add(extra);
            rages.Add(rage);
            petCombat?.RecordOwnerTurn();
            if(petCombat is not null && petDef is not null && monHp > dmg && petCombat.SkillReady)
            {
                var cast = petCombat.Cast(t, ref heroHp, monHp - dmg, m.Hp, m.Def, PetK(), takeK);
                if (petCombat.NewDebuff.Length > 0) { burning.Reset(); secondary.ClearEnemy(); openingCut = true; }
                dmg = CombatNumber.Add(dmg, cast.Dmg); guardLeft += cast.Guard;
                petCasts.Add(cast);
            }
            dmg = hell?.Absorb(dmg) ?? dmg;
            // Thiêu đốt / kỳ tích linh thú đầu lượt: client diễn sau đòn tu sĩ. Đòn tu sĩ đã đủ hạ quái thì bỏ phần này,
            // nếu không thanh máu treo đúng lượng sát thương linh thú như thể tuyệt kỹ chưa giết được quái.
            var prePet = (petPulse?.Dmg ?? 0) + (preMiracle?.Dmg ?? 0);
            if (prePet > 0 && monHp <= dmg - prePet)
            {
                dmg -= prePet;
                if (petPulse is { Dmg: > 0 }) petCasts.RemoveAt(petCasts.LastIndexOf(petPulse));
                if (preMiracle is { Dmg: > 0 }) petCasts[petCasts.LastIndexOf(preMiracle)] = preMiracle with { Dmg = 0, Hits = null };
            }
            var ownerDamage =CombatNumber.Round(basicHit + extraHit + casts.Where(c => c.Turn == t).Sum(c => c.Dmg));
            var leech = GemCombat.Heal(heroHp, st.Hp, GemCombat.LifeSteal(Math.Min(dmg, ownerDamage), monHp, gems));
            heroHp += leech;
            var waterLeech = heroHp > 0 ? Math.Min(castLeech, Math.Max(0, st.Hp - heroHp)) : 0;   // không vượt máu tối đa
            heroHp += waterLeech; leech += waterLeech;
            var ownerHpDamage = Math.Min(monHp, Math.Min(dmg, ownerDamage));
            monHp -= dmg; turns = t + 1;
            if (!p.Cheat("god") && CombatRatingRules.Counter(rng, m.Reflect, st.ReflectResist, ownerHpDamage, monHp)
                && GemCombat.Hits(rng, m.Accuracy, dodge + (petCombat?.DodgeBonus ?? 0) + secondary.DodgeBonus(t)))
            {
                var counter = MonHit((double)m.Atk, element: false);
                var absorbed = Math.Min(guardLeft, counter); guardLeft -= absorbed; petCombat?.Absorb(absorbed);
                var counterMitigation = GemCombat.Mitigate(counter - absorbed, gems, rng);
                var beforeReaction = heroHp;
                heroHp = divine.Receive(heroHp, counterMitigation.Damage);
                monsterReflectDamage[t] = Math.Max(0, beforeReaction - Math.Max(0, heroHp));
                pendingSkillHeal += counterMitigation.Healing;
                if (heroHp <= 0 && petCombat?.TryMiracle(t, ref heroHp, monHp, m.Def, PetK(), false) is { } counterMiracle)
                {
                    rebornOnCounter = counterMiracle.Kind == "butterfly_rebirth";
                    petCasts.Add(counterMiracle with { At = .55 });
                }
            }
            divineTurns[t] = new(false,false,hitBoosted,divine.Charged);
            if (monHp > 0 && heroHp > 0)   // lượt của địch: đốt / độc trừ máu trước khi quái hành động (lượt gây hiệu ứng cũng tính)
            {
                burnHit = burning.Tick(m.Hp, false);
                if (burnHit > 0)
                {
                    burnHit = hell?.Absorb(burnHit) ?? burnHit;
                    monHp -= burnHit; burnDamage[^1] = burnHit; burns[^1] = true; dotKinds[^1] = burning.Kind;
                }
            }
            monLeft.Add(Math.Max(0, monHp));
            weakened.Add(monHp > 0 && secondary.AttackDown(t) > 0); windGuard.Add(secondary.DodgeBonus(t) > 0);
            if (monHp <= 0 || heroHp <= 0) {
                var finalHeal = heroHp > 0 ? Math.Min(pendingSkillHeal, Math.Max(0, st.Hp - heroHp)) : 0;
                heroHp += finalHeal;
                heroLeft.Add(Math.Max(0, heroHp)); skip.Add(true); monControl.Add(""); heals.Add(finalHeal + leech); reflects.Add(0); guards.Add(guardLeft); dodged.Add(false);
                if (heroHp > 0 && NextWave(t)) continue; win = monHp <= 0 && heroHp > 0; break;
            }
            var skillControl = secondary.ControlKind(t);
            var opening = tw < stun && !openingCut;                                // khống đầu trận (chiêu Khống): mất khi bị hiệu ứng mới đè
            var stunned = opening || petCombat?.Paralyzed == true || skillControl.Length > 0;
            monControl.Add(petCombat?.Paralyzed == true ? petCombat.ControlKind : skillControl.Length > 0 ? skillControl : opening ? "stun" : "");
            var evaded = false;
            var nullified = false;
            decimal refl = 0, heal = leech;
            if (!stunned)
            {
                if (!enraged && trait is not null && trait.EnrageAtk > 0 && monHp < m.Hp * CombatNumber.Factor(trait.EnrageAt / 100)) {
                    enraged = true; enrageAt = t;
                    m = MonsterCombatRatings.EnrageResistances(m, p.Diff, reduceBoss: foe is null && wander is null);
                }   // Cuồng bạo: tăng công theo trait và nhân đôi ba chỉ số kháng.
                var rageMultiplier = enemyRage.CounterMultiplier();
                var combo = ComboCombat.Roll(rng, m.Combo, st.ComboResist);
                var allAvoided = true; var anyNullified = false;
                decimal actualMonDmg = 0, dealt = 0;
                for (var strike = 0; strike < (combo ? 2 : 1) && heroHp > 0; strike++)
                {
                    var monsterUltimate = strike == 0 && enemyRage.Ultimate;   // tuyệt kỹ nộ của quái/Boss không thể né
                    var missed = !p.Cheat("god") && !monsterUltimate && CombatRatingRules.Roll(dodgeRng,
                        dodge + (petCombat?.DodgeBonus ?? 0) + secondary.DodgeBonus(t), m.Accuracy);
                    var canceled = !missed && !p.Cheat("god") && divine.Nullify(divineRng);
                    if (missed || canceled) divine.Avoided();
                    allAvoided &= missed || canceled; anyNullified |= canceled;
                    var damage = strike == 0
                        ? MonsterRageCombat.ScaleCounter(MonHit((double)m.Atk * (enraged && trait is not null ? 1 + trait.EnrageAtk / 100 : 1) * (hell?.CounterMultiplier(t, tw) ?? 1)), rageMultiplier)
                        : MonHit((double)m.Atk); // Combo is one ordinary hit, never another ultimate or rage charge.
                    var critical = MonsterCombatRatings.RollCritical(rng, m, heroCritResistance);
                    if (critical) damage = CombatNumber.Round(damage * 1.5m);
                    if (strike == 0) monsterCriticals[t] = critical && !missed && !canceled;
                    var hit = missed || canceled ? 0 : damage;
                    actualMonDmg = CombatNumber.Add(actualMonDmg, hit);
                    var absorbed = Math.Min(guardLeft, hit); guardLeft -= absorbed; petCombat?.Absorb(absorbed); hit -= absorbed;
                    var mitigation = GemCombat.Mitigate(hit, gems, rng);
                    pendingSkillHeal += mitigation.Healing;
                    var hpBefore = heroHp;
                    heroHp = divine.Receive(heroHp, mitigation.Damage);
                    dealt = CombatNumber.Add(dealt, Math.Max(0, hpBefore - Math.Max(0, heroHp)));
                    counterDamage[t] = CombatNumber.Add(counterDamage[t], mitigation.Damage);
                    if (strike == 1) monsterExtraDamage[t] = mitigation.Damage;
                    if (!missed && !canceled) hell?.CounterLanded();
                }
                evaded = allAvoided && !anyNullified;
                nullified = allAvoided && anyNullified;
                enemyRages[t] = enemyRages[t] with { After = enemyRage.Rage, Ultimate = enemyRage.Ultimate, Damage = counterDamage[t] };
                if (CombatRatingRules.Counter(rng, st.Reflect, m.ReflectResist, dealt, heroHp)
                    && GemCombat.Hits(rng, st.Accuracy + secondary.AccuracyBonus(t), m.Dodge))
                {
                    refl = CombatRatingRules.CounterDamage(st.Atk, m.Def, (1 - takeK) * 100);
                    if (hell is not null) refl = hell.Absorb(hell.Resist(hell.OwnerDamage(refl)));
                    monHp -= refl; monLeft[^1] = Math.Max(0, monHp);
                }
                if (!evaded && heroHp > 0 && monHp > 0 && actualMonDmg > 0 && petCombat?.Reflect(t, monHp, m.Def, PetK()) is { } counter)
                { monHp -= hell?.Absorb(counter.Dmg) ?? counter.Dmg; monLeft[^1] = Math.Max(0, monHp); petCasts.Add(counter); }
            }
            if (heroHp > 0 && hell is not null) {
                var burnHitHero = GemCombat.ReduceMonsterDamage(hell.TickBurn(t), gems, m.Tier);
                if (p.Cheat("god") && burnHitHero > 0) { hell.Events[^1] = hell.Events[^1] with { Value = 0 }; burnHitHero = 0; }
                var absorbed = Math.Min(guardLeft, burnHitHero); guardLeft -= absorbed; petCombat?.Absorb(absorbed);
                if (burnHitHero > 0) heroHp = divine.Receive(heroHp, burnHitHero - absorbed);
            }
            var postMiracle=petCombat?.TryMiracle(t,ref heroHp,monHp,m.Def,PetK(),false);
            if (petCombat?.NewDebuff.Length > 0) { burning.Reset(); secondary.ClearEnemy(); openingCut = true; }
            if(postMiracle is not null){petCasts.Add(postMiracle);monHp-=postMiracle.Dmg;monLeft[^1]=Math.Max(0,monHp);}
            var woodCast = fired && equipped.Any(e => e.s.Element == "moc" && SkillData.Damage(e.s, e.l) > 0);
            var woodRecovery = woodCast ? CombatNumber.Scale(st.Hp, woodHeal / 100) : 0;
            if (heroHp > 0 && heroHp < st.Hp * .3m && !woodRecovered && woodEmergency > 0 && !rebornOnCounter && postMiracle?.Kind!="butterfly_rebirth")
            {
                woodRecovery += CombatNumber.Scale(st.Hp, woodEmergency / 100);
                woodRecovered = true;
            }
            var turnRecovery = regen + woodRecovery + pendingSkillHeal;
            if (heroHp > 0 && turnRecovery > 0 && !rebornOnCounter && postMiracle?.Kind!="butterfly_rebirth") { var recovered = petCombat?.Healing(turnRecovery, heroHp) ?? Math.Min(turnRecovery, st.Hp - heroHp); heal += recovered; heroHp += recovered; }
            heroLeft.Add(Math.Max(0, heroHp)); skip.Add(stunned); heals.Add(heal); reflects.Add(refl); guards.Add(guardLeft); dodged.Add(evaded);
            divineTurns[t] = new(nullified,divine.Saved,hitBoosted,divine.Charged);
            if (heroHp <= 0) break;
            if (monHp <= 0) { if (NextWave(t)) continue; win = true; break; }   // quái gục vì phản đòn
        }
        // hoạt ảnh tối đa MaxHits lượt: trận dài hơn thì lấy mẫu đều các lượt
        // Replay and trip duration both use every simulated turn, on every monster tier.
        LastTurns = turns;
        var idxL = new List<int>(); var waveDtos = new List<WaveDto>();
        var timingHits = 0;
        for (var w = 0; w < waveFirst.Count; w++)
        {
            int s0 = waveFirst[w], n = (w + 1 < waveFirst.Count ? waveFirst[w + 1] : turns) - s0;
            if (n <= 0) break;
            timingHits += n;
            var start = idxL.Count;
            idxL.AddRange(Enumerable.Range(s0, n));
            var wm = waves[w];
            var (slo, shi) = GameData.StoneRange(Chap(p), area, wm.Tier, p.Diff);
            waveDtos.Add(new WaveDto(wm.Name, wm.Image, wm.Tier, wm.Hp, wm.Atk, wm.Def, HeroDmgVs(wm), MonHit((double)wm.Atk, false, wm), start, shi > 0 ? stoneRng.Next(slo, shi + 1) : 0,
                MonsterElements.Of(wm.Image), ElementCounter.Edge(heroElement, MonsterElements.Of(wm.Image))));
        }
        var idx = idxL.ToArray(); var hits = idx.Length; var m0 = waves[0];
        var castShown = casts.Where(c => idx.Contains(c.Turn)).Select(c => c with { Turn = Array.IndexOf(idx, c.Turn) }).ToList();
        return new BattleDto(m0.Name, m0.Image, m0.Hp, m0.Atk, m0.Def, waveDtos[0].HeroDmg, waveDtos[0].MonsterDmg, hits, win,
            idx.Select(i => monLeft[i]).ToArray(), idx.Select(i => heroLeft[i]).ToArray(), idx.Select(i => skip[i]).ToArray(), castShown, st.Hp, basicId,
            idx.Select(i => rages[i]).ToArray(), burnDmg, canBurn ? CombatBurn.Percent : 0, idx.Select(i => burns[i]).ToArray(),
            idx.Select(i => bolts[i]).ToArray(), boltDmg, idx.Select(i => extras[i]).ToArray(), idx.Select(i => heals[i]).ToArray(),
            idx.Select(i => reflects[i]).ToArray(), guard, idx.Select(i => guards[i]).ToArray(), firstHit,
            enrageAt < 0 ? -1 : Array.FindIndex(idx, i => i >= enrageAt), monDmgEnr, waveDtos,
            idx.Select(i => basicDamage[i]).ToArray(), idx.Select(i => basicCritical[i]).ToArray(),
            idx.Select(i => extraDamage[i]).ToArray(), idx.Select(i => extraCritical[i]).ToArray(),
            idx.Select(i => dodged[i]).ToArray(), dodge,
            idx.Select(i => heroBefore[i]).ToArray(), idx.Select(i => guardBefore[i]).ToArray(), idx.Select(i => burnDamage[i]).ToArray(),
            new(ability.Tier,ability.Name,extraChance,idx.Select(i=>divineTurns[i]).ToArray(),DivineAbility.BoostPct(ability.SetRealm)),
            activePet is null || petDef is null ? null : new PetBattleDto(activePet.Id,petDef.Name,petDef.Forms[PetAppearance(activePet)].Image,petDef.Element,
                petCasts.Select(c=>c with {Turn=Array.FindIndex(idx,i=>i>=c.Turn)}).Where(c=>c.Turn>=0).ToArray()),
            idx.Select(i => monControl[i]).ToArray(), idx.Select(i => shatters[i]).ToArray(),
            idx.Select(i => weakened[i]).ToArray(), idx.Select(i => windGuard[i]).ToArray(), idx.Select(i => counterDamage[i]).ToArray(),
            GameData.IsHell(p.Diff) ? hellStates.SelectMany(h => h.Events).Where(e => idx.Contains(e.Turn)).Select(e => e with { Turn = Array.IndexOf(idx, e.Turn) }).ToArray() : null,
            idx.Select(i => enemyRages[i]).ToArray(), timingHits, idx.Select(i => monsterCriticals[i]).ToArray(),
            idx.Select(i => monsterExtraDamage[i]).ToArray(), idx.Select(i => monsterReflectDamage[i]).ToArray(),
            MonsterElement: MonsterElements.Of(m0.Image), ElementEdge: ElementCounter.Edge(heroElement, MonsterElements.Of(m0.Image)),
            BasicSecondary: idx.Select(i => basicSecondary[i]).ToArray(), DotKind: idx.Select(i => burns[i] ? dotKinds[i] : "").ToArray());
    }
    /// <summary>Số lượt thật của trận vừa tính (công cụ mô phỏng cân bằng).</summary>
    [ThreadStatic] public static int LastTurns;

    private static double ExploreQi(Player p, DateTime? at = null) => GameData.QiRate(Realm(p), p.Stage) * GameData.ExploreQiSeconds * (1 + GearEffects(p).ExploreQi / 100)   // + Tụ linh
        * (1 + SupportPills.Value(p, SupportPills.TuLinh, at ?? DateTime.UtcNow, 0));                                                                 // + Tụ Linh Đan

    internal static RealmDef Realm(Player p) => GameData.Realms[p.Realm];
    /// <summary>Chương đang đánh.</summary>
    private static ChapterDef Chap(Player p) => GameData.ChapterFor(p.Diff, p.Chapter);
    /// <summary>Ải cao nhất đã mở trong chương đang đánh: chương đã qua mở hết ải.</summary>
    private static int MapAreaMax(Player p) => p.Cheat("map") ? GameData.AreasFor(p.Diff)   // admin: full bản đồ
        : p.Diff == 0 ? (p.Chapter < p.ChapterMax ? GameData.AreasFor(p.Diff) : p.AreaMax)
        : IsCleared(p, p.Diff, p.Chapter) ? GameData.AreasFor(p.Diff) : Math.Clamp(DiffProgMap(p).GetValueOrDefault($"{p.Diff}.{p.Chapter}", 1), 1, GameData.AreasFor(p.Diff));
    private static decimal QiReq(Player p) => Realm(p).QiReq(p.Stage);
    /// <summary>Lượng tu vi tính bằng double (tốc độ × thời gian) → decimal; không âm, không ném lỗi với NaN / vô cực.</summary>
    private static decimal QiOf(double v) => double.IsNaN(v) || v <= 0 ? 0 : v >= 1e24 ? 1_000_000_000_000_000_000_000_000m : (decimal)v;
    private static bool IsPeak(Player p) => p.Stage == Realm(p).Stages.Length - 1;

    private static RealmDef? NextRealm(Player p) =>
        Realm(p).BreakCost is not null && p.Realm + 1 < GameData.Realms.Count ? GameData.Realms[p.Realm + 1] : null;

    private static Dictionary<string, int> TargetCost(Player p) =>
        IsPeak(p) ? Realm(p).BreakCost ?? new() : Realm(p).StageCost(p.Stage);

    private static double BaseBreakChance(Player p) => IsPeak(p) ? Realm(p).BreakChance : GameData.StageBreakChance(p.Realm);
    private static double Chance(Player p) => p.Cheat("break") || BaseBreakChance(p) >= 1 ? 1 : Math.Clamp(BaseBreakChance(p) + p.Bonus + p.PillBonus + Alchemy.Bonus(p, TargetCost(p)), 0, 0.95);

    private void AddLog(Player p, string text, string kind = "")
    {
        // dòng quá dài (tổng hợp nhiều chiến lợi phẩm…) làm PostgreSQL online từ chối cả lượt lưu: cắt bớt khi ghi nhật ký
        var entry = new LogEntry { PlayerId = p.Id, Text = LogEntry.Fit(text), Kind = kind, At = DateTime.UtcNow };
        p.Logs.Add(entry);
        db?.Logs.Add(entry);
    }

    private (string, string) Log(Player p, string text, string kind)
    {
        AddLog(p, text, kind);
        return (text, kind);
    }
}
