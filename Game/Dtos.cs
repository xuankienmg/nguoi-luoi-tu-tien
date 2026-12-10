namespace VanDao.Game;

// ---- Dữ liệu tĩnh cho giao diện ----
public record GameDataDto(
    IEnumerable<ItemDef> Items,
    IEnumerable<SlotDef> Slots,
    IEnumerable<StatDef> ExtraStats,
    IEnumerable<RealmInfoDto> Realms,
    IEnumerable<SynthDef> Synths,
    IEnumerable<ElementDef> Elements,
    IEnumerable<SkillDef> SkillTree,
    string[] PillChain,
    int Areas,
    string[] LockedRealms,
    double[]? FuseChance = null,
    IEnumerable<ChapterInfoDto>? Chapters = null,
    IEnumerable<BrewDef>? Brews = null,
    IEnumerable<HerbDropDef>? HerbDrops = null,
    IEnumerable<SkinDef>? Skins = null,
    double[]? SpinWeights = null,
    int SpinPrice = 0,
    IEnumerable<EquipmentSetDef>? EquipmentSets = null, IEnumerable<PetDef>? PetDefs = null, double[]? PetSpinWeights = null, int PetSpinPrice = 0,
    double[]? GemUpgradeChances = null, IEnumerable<ForgeRelicData.RelicDef>? ForgeRelics = null, long[]? ForgeSalvagePoints = null,
    double[]? SpinWeightsKimTien = null, double[]? SpinPityWeights = null, double[]? SpinPityWeightsKimTien = null, int SpinKimTienRealm = 0);

public record RealmInfoDto(int Index, string Id, string Name, string Desc, string[] Stages,
    string Aura, string Lotus, string Sash, string Hero, string[] Resources,
    string Cn, int BagSlots, string[] EquipSlots, string Boss, string BossImage, string BossLair, string KeyItem, string BossItem,
    string? HeroStand = null, string? HeroMed = null, string? HeroCast = null, string? Halo = null);

// ---- Trạng thái người chơi ----
public record CostDto(string Item, int Need, decimal Have);

/// <summary>Bản đồ cảnh giới hiện tại: ải đang đánh, ải đã mở, dự đoán thắng/thua từng ải, chìa khóa và yêu hạch Boss.</summary>
public record MapDto(int Area, int AreaMax, string KeyItem, string BossItem, string BossLair, double KeyChanceMin, double KeyChanceMax,
    List<AreaDto> Areas, List<SynthStateDto> Synths, bool HasBossItem, int Realm = 0,
    List<DropInfoDto>? Drops = null, double ChestChance = 0, double RareChestChance = 0, int RareChestMinArea = 0, string BossChest = "",
    int ChapterMax = 0, string Boss = "", string BossImage = "", double[]? Quality = null,
    int Diff = 0, bool[]? DiffOpen = null, bool[]? ChapterOpen = null, bool[]? ChapterCleared = null, double RewardMult = 1, double MonMult = 1,
    int NormalAreaCount = 15, int BossAreaIndex = 16, string ChapterName = "", string SuggestedRealm = "",
    ChapterInfoDto[]? Chapters = null, double StoneMult = 1, EndlessDto? Endless = null,   // StoneMult = GameData.DiffStoneReward (linh thạch tách khỏi RewardMult)
    string AreasKey = "", bool AreasOmitted = false);   // AreasKey = mã nội dung Areas; client gửi lại qua header X-Map-Key, trùng thì Areas để trống (AreasOmitted) và client giữ bản cũ

// Diff = mức độ khó đang đánh (0 Thường · 1 Khó · 2 Ác mộng); DiffOpen = mức đã mở; ChapterOpen / ChapterCleared theo mức đang chọn
// Realm = chương đang đánh (0-based, tên giữ cho tương thích client: nhãn ải "C-x")

/// <summary>Mức Thiên Giới: tầng đang đánh, tầng cao nhất đã mở (chưa hạ), trần tầng, tầng Boss kế tiếp và vài tầng xem trước (quanh tầng cao nhất).</summary>
public record EndlessDto(int Floor, int Top, int MaxFloor, int NextBoss, int BossEvery, List<AreaDto> Preview);

/// <summary>Thông tin tĩnh một chương cho thanh chọn chương.</summary>
public record ChapterInfoDto(int Index, string Name, string Realm, bool Enabled, string Boss, string BossImage, string BossLair, string KeyItem, string? BossItem,
    string? HardBossItem = null, string? NightmareBossItem = null, string? Hell2BossItem = null, string? Hell2Boss = null);   // Hell2*: hạch đột phá rơi ở Địa Ngục 2 (Kim Tiên)

/// <summary>Bảng rơi của bản đồ (tỉ lệ gốc ở ải 1; client tự nhân theo ải giống server).</summary>
public record DropInfoDto(string Item, int Min, int Max, double Chance, bool Gear, int MinArea = 1);

public record AreaDto(int Index, string Monster, string Place, decimal Hp, decimal Atk, decimal Def, bool Win, int Hits, bool Open, string Image = "",
    List<WaveInfoDto>? Waves = null, bool Elite = false, List<DropInfoDto>? Drops = null,
    List<DropInfoDto>? FirstClear = null);   // Thiên Giới: thưởng lần đầu hạ tầng Boss (Rương Boss + nguyên liệu Boss), ngoài Drops

/// <summary>Một đợt quái của ải (bảng thông tin ải trên bản đồ).</summary>
public record WaveInfoDto(string Name, string Image, string Tier, decimal Hp, decimal Atk, decimal Def, int StoneMin = 0, int StoneMax = 0, HellSkillDef[]? Skills = null, double Crit = 0, double Dodge = 0,
    double CritResist = 0, double Accuracy = 0, double Combo = 0, double ComboResist = 0, double Reflect = 0, double ReflectResist = 0,
    string Element = "", int ElementEdge = 0);   // hệ quái · +1 công pháp khắc quái, −1 bị quái khắc

public record SynthStateDto(string From, int Max);

/// <summary>Đột phá: tỉ lệ gốc, thời gian điều tức sau thất bại, thời gian suy yếu (tẩu hỏa nhập ma), thay đổi khi thành công.</summary>
public record BreakStateDto(double BaseChance, long CooldownMs, long DebuffMs, BreakPreviewDto Preview);

public record BreakPreviewDto(decimal Hp, decimal Atk, decimal Def, double RatePct, int BagSlots, string[] NewSlots, string[] NewStats, int SkillPoints = 0);

public record LogDto(DateTime At, string Text, string Kind);

public record StateDto(
    Guid Id,
    string Name,
    int Realm,
    int Stage,
    string RealmName,
    string StageName,
    decimal Qi,
    decimal QiReq,
    double Rate,
    double ChannelGain,
    bool IsPeak,
    bool HasNext,
    string TargetTitle,
    string TargetKind,
    List<CostDto> TargetCost,
    double Chance,
    double Bonus,
    long ExploreReadyInMs,
    bool AutoExplore,
    long ExploreCooldownMs,
    double ExploreQiGain,
    Dictionary<string, string> Equipment,
    BonusDto Bonuses,
    CombatStats Stats,
    BattleDto Battle,
    string RealmCn,
    string NextRealmName,
    string NextRealmCn,
    bool AtTop,
    int BagUsed,
    int BagCap,
    string[] EquipSlots,
    int Level,
    Dictionary<string, decimal> Inventory,
    MapDto Map,
    Dictionary<string, int> Skills,
    string[] SkillSlots,
    int SkillPoints,
    int SkillPointsTotal,
    BreakStateDto Break,
    List<LogDto> Logs,
    string Admin = "",    // cờ admin mode đang bật
    List<ChestOddsDto>? ChestOdds = null,   // tỉ lệ phần thưởng khi mở rương (hiện ở chế độ admin)
    double PillBonus = 0,    // tỉ lệ đột phá cộng thêm từ Phá Chướng Đan
    string Skin = "",
    string SpinHistory = "",
    EquipmentEffectsState? GearEffects = null,
    StatSourceDto[]? StatSources = null,
    EffectState[]? CombatLimits = null, PetState? Pet = null, SpinDailyDto? SpinDaily = null, SpinDailyDto? PetSpinDaily = null, string[]? UnlockedElements = null, string? ActiveManual = null,
    string[]? SkinsUnlocked = null, string Gender = "male", SpinEventDto? Event = null,
    Dictionary<string, int>? ManualProgress = null,   // số bí kíp đã lĩnh ngộ mỗi hệ (đủ CultivationManuals.Required = đã mở)
    GemStateDto? GemState = null, StarterChoiceDto? StarterChoice = null,
    AlchemyDto? Alchemy = null,   // cấp luyện đan và tỉ lệ phẩm đan tiến giai
    List<BuffDto>? Buffs = null,   // hiệu lực đan hỗ trợ đang có
    KyDuyenDto? KyDuyen = null,   // kỳ duyên Thiên Thư: khung đang mở, tiến độ 20 quyển, Đạo Tâm
    bool Speed2 = false, bool Speed2On = false,   // Gói Tốc Hành: đã mở / đang bật thám hiểm ×2
    BoNguyenDto? BoNguyen = null,   // hiệu quả Bổ Nguyên Đan hôm nay
    DailyLoginDto? DailyLogin = null,   // quà đăng nhập hằng ngày (vòng 7 ngày)
    NewbieQuestDto? NewbieQuest = null,   // nhiệm vụ tân thủ đang mở (null: đã xong chuỗi)
    DailyQuestDto? DailyQuest = null,   // nhiệm vụ ngày/tuần Hoạt Lực (null: chưa mở khóa)
    SwarmDto? Swarm = null,   // Yêu Triều: số lượt vào hôm nay
    ForgeDto? Forge = null,   // Lò Rèn: cấp, tỉ lệ, chi phí từng ô + nhật ký
    BiCanhDto? BiCanh = null, List<PermanentPillDto>? PermanentPills = null, DongPhuDto? DongPhu = null,
    ChristmasDto? Christmas = null);

public record ChristmasDto(bool Active, long EndsAt, int Earned, int Hung, string? Blocked, List<DailyQuestChestDto> Milestones, bool AdminCanClaim = false, int Snowflakes = 0, List<DailyQuestChestDto>? SnowMilestones = null);

/// <summary>Quà đăng nhập: Today = ô hôm nay (0..6; đã nhận thì là ô vừa nhận), ResetAt = 00:00 giờ VN kế tiếp.</summary>
public record DailyLoginDto(bool Online, int Today, bool ClaimedToday, long ResetAt, List<List<ItemQtyDto>> Days, string? Blocked);
/// <summary>Nhiệm vụ tân thủ đang mở. Step tính từ 0; Tab = id tab cho openTab (null: không có nút Đi tới).</summary>
public record NewbieQuestDto(int Step, int Total, string Id, string Title, string Hint, string? Tab,
                             int Progress, int Need, bool CanClaim, List<ItemQtyDto> Rewards);
/// <summary>Nhiệm vụ ngày/tuần: Points = Hoạt Lực hôm nay, WeekPoints = cộng dồn trong tuần; ResetAt/WeekResetAt = mốc reset (ms, giờ VN).</summary>
public record DailyQuestDto(bool Online, int Points, int MaxPoints, int WeekPoints, List<DailyQuestTaskDto> Tasks,
                            List<DailyQuestChestDto> Chests, List<DailyQuestChestDto> WeekChests, long ResetAt, long WeekResetAt, string? Blocked);
public record DailyQuestTaskDto(string Id, string Title, string? Tab, int Progress, int Need, int Points);
public record DailyQuestChestDto(int Points, bool Claimed, List<ItemQtyDto> Rewards);

public record StarterPetOption(string Egg, string Species, int HatchSeconds);
public record StarterChoiceDto(bool Required, CultivationManual[] Manuals, StarterPetOption[] Pets);

public record GemRecipeDto(
    string Id, string Name, string Category, string ResultItem, int ResultCount,
    Dictionary<string, int> Inputs, int Stones, string Desc, double Chance = 1.0);

public record GemStateDto(
    Dictionary<string, int> Vault,
    Dictionary<string, List<string>> Slots,
    Dictionary<string, int> MaxSockets,
    List<GemRecipeDto> Recipes,
    GemBonuses? Bonuses = null,
    Dictionary<string, Dictionary<int, List<string>>>? BagSlots = null);
/// <summary>Sự kiện quay tích lũy Thiên Cơ (track: gear · pet). Online = có giờ máy chủ, mới cộng điểm và nhận quà được.</summary>
public record SpinEventDto(bool Active, bool Online, string Key, string Track, string Name, long StartsAt, long EndsAt, int Points,
    List<SpinEventMilestoneDto> Milestones, string? Blocked, string NextTrack, long NextStartsAt);
public record SpinEventMilestoneDto(int Points, List<ItemQtyDto> Rewards, bool Claimed, bool Ready);   // Trang phục và giới tính chỉ đổi ngoại hình.

public record SpinDailyDto(int Limit, int Used, int Remaining, long ResetAt, int PityUsed = 0, int PityThreshold = SpinPity.Threshold);

public record StatSourceDto(string Name, decimal Atk = 0, decimal Def = 0, decimal Hp = 0,
    double AtkPct = 0, double DefPct = 0, double HpPct = 0, double Crit = 0,
    [property: System.Text.Json.Serialization.JsonIgnore] double Speed = 0, double Qi = 0, double Dodge = 0, double Accuracy = 0,
    double CritResist = 0, double Combo = 0, double ComboResist = 0, double Reflect = 0, double ReflectResist = 0);

/// <summary>Tỉ lệ (%) phần thưởng 1 lần mở rương với nhân vật hiện tại: Level = cấp đồ ra, Quality = % cấp Phàm → Thiên,
/// Treasure / Gear = % từng món gốc (pháp bảo / trang bị), Pill = % ra đan (PillItem, PillMin–PillMax viên).</summary>
public record ChestOddsDto(string Chest, int Level, double[] Quality, List<ItemQtyPctDto> Treasure, List<ItemQtyPctDto> Gear,
    string PillItem, int PillMin, int PillMax, double Pill,
    List<ItemQtyPctDto>? Herbs = null, int HerbMin = 1, int HerbMax = 1, double Herb = 0, double Enlightenment = 0, List<ItemQtyPctDto>? Pets = null, List<ItemQtyPctDto>? Manuals = null,
    List<ItemQtyPctDto>? Gems = null, List<ItemQtyPctDto>? Iron = null);
public record ItemQtyPctDto(string Item, double Pct);

public record BonusDto(double QiPct, double DodgePct);

/// <summary>
/// Kết quả trận đánh của chuyến thám hiểm (tính sẵn với hạt giống cố định theo chuyến)
/// để hoạt ảnh ở client khớp đúng với server.
/// </summary>
public record BattleDto(string Monster, string Image, decimal MonsterHp, decimal MonsterAtk, decimal MonsterDef,
    decimal HeroDmg, decimal MonsterDmg, int Hits, bool Win,
    decimal[] MonHpLeft, decimal[] HeroHpLeft, bool[] MonSkip, List<CastDto> Casts, decimal HeroHp,
    string Basic = "hoa_cau",    // chiêu dùng làm đòn đánh thường (để client chọn animation)
    int[]? Rage = null,          // nộ cuối mỗi lượt, 0–100 (lượt tung kỹ năng: về 0)
    decimal Burn = 0, double BurnPct = 0,    // thiêu đốt (Phần Cốt): sát thương mỗi lần kích hoạt · % công
    bool[]? Burned = null,                // lượt nào thiêu đốt kích hoạt (30%)
    // hiệu ứng trang bị theo cấp (GameService.GearEffects), mảng theo lượt như Burned:
    bool[]? Bolt = null, decimal BoltDmg = 0,  // Thiên lôi: lượt nào giáng sét · sát thương mỗi tia
    bool[]? Extra = null,                  // Liên kích: lượt nào đánh thêm 1 đòn thường (HeroDmg)
    decimal[]? Heal = null,                    // Hồi khí: máu hồi cuối lượt
    decimal[]? Reflect = null,                 // Sát thương đòn phản công của nhân vật, không phải % sát thương phản lại.
    decimal Guard = 0, decimal[]? GuardLeft = null,   // Thổ thuẫn: khiên đầu trận · khiên còn lại cuối mỗi lượt
    decimal FirstHit = 0,                      // Địa chấn: sát thương thêm ở lượt đầu
    int EnrageTurn = -1, decimal MonsterDmgEnraged = 0,   // Boss Cuồng bạo: lượt (đã lấy mẫu) bắt đầu nổi giận · sát thương mỗi đòn khi đó
    List<WaveDto>? Waves = null,
    decimal[]? BasicDamage = null, bool[]? BasicCritical = null,
    decimal[]? ExtraDamage = null, bool[]? ExtraCritical = null,
    bool[]? Dodged = null, double DodgeChance = 0,
    decimal[]? HeroHpBefore = null, decimal[]? GuardBefore = null, decimal[]? BurnDamage = null, DivineBattleDto? Divine = null, PetBattleDto? Pet = null,
    string[]? MonControl = null,           // loại khống chặn lượt phản công: "paralyze" · "stun" · "freeze" · "" (mảng theo lượt)
    bool[]? Shatter = null,                // lượt quái đóng băng từ lượt trước nhận thêm sát thương
    bool[]? Weakened = null, bool[]? WindGuard = null, decimal[]? CounterDamage = null, MonsterSkillEventDto[]? MonsterSkills = null,
    MonsterRageTurnDto[]? MonsterRage = null, int? TimingHits = null, bool[]? MonsterCritical = null,
    decimal[]? MonsterExtraDamage = null, decimal[]? MonsterReflectDamage = null, // new arrays align with all sampled turns; CounterDamage includes the monster combo hit
    string MonsterElement = "", int ElementEdge = 0,   // hệ quái/đối thủ đầu tiên · +1 khắc, −1 bị khắc (nhãn trên tên)
    string[]? BasicSecondary = null,
    string[]? DotKind = null);   // loại sát thương theo lượt đã trừ máu mỗi lượt: "burn" (5% × 2) · "poison" (3% × 4) · "" (mảng theo lượt như Burned)   // hiệu ứng bất lợi đòn thường gây ra mỗi lượt: "burn" · "poison" · "weaken" · "stun" · "paralyze" · "freeze" · ""

public record DivineTurnDto(bool Nullified, bool Saved, bool Boosted, bool Charged);
public record DivineBattleDto(int Tier, string Name, double ExtraChance, DivineTurnDto[] Turns, double BoostPct = 100);   // BoostPct: % sát thương Thiên cơ theo cảnh giới của bộ

/// <summary>Một đợt quái trong trận: chỉ số đã tính công pháp/trang bị, sát thương hai bên, lượt bắt đầu (đã lấy mẫu).</summary>
/// <summary>Stones = linh thạch rơi khi hạ quái đợt này (đã gieo sẵn theo chuyến, server cộng đúng số này).</summary>
public record WaveDto(string Name, string Image, string Tier, decimal Hp, decimal Atk, decimal Def, decimal HeroDmg, decimal MonsterDmg, int Start, int Stones = 0,
    string Element = "", int ElementEdge = 0);   // hệ quái · +1 công pháp khắc quái, −1 bị quái khắc

/// <summary>Kỹ năng tự thi triển ở lượt Turn (0-based) của hoạt ảnh trận.</summary>
/// <param name="Ultimate">Tuyệt kỹ tung khi đầy nộ (thay đòn thường): lượt dài <see cref="BattleTiming.UltimateTurnSeconds"/>, không bị né.</param>
public record CastDto(int Turn, string Skill, string Name, string Anim, decimal Dmg, bool Critical = false, string Secondary = "", bool Ultimate = false);

/// <summary>Kết quả một lần luyện chế/hợp thành: thành phẩm và nguyên liệu đã tiêu hao (dùng chung cho mọi công thức).</summary>
public record ItemQtyDto(string Item, decimal Qty);
public record CraftResultDto(string Recipe, ItemQtyDto Output, List<ItemQtyDto> Inputs, List<ItemQtyDto>? Outputs = null);

public record ActionResponse(StateDto State, string? Message = null, string? Kind = null, CraftResultDto? Craft = null);

public record CreatePlayerRequest(string? Name);

public class GameException(string message) : Exception(message);

public record PetState(List<PetDto> Owned, List<HatchDto> Hatch, int Capacity, int LevelCap, int GuardSlots, int HatchSlots, int[]? StarCost = null, PetStarRecipe[]? StarRecipes = null, PetTrainingRules? Training = null);
public record PetDto(Guid Id, string DefId, string Name, string Element, string Rarity, int Level, int Exp, int ExpNeed,
    int Form, string FormName, int Slot, decimal Atk, decimal Def, decimal Hp, int AptAtk, int AptDef, int AptHp,
    decimal ShareAtk, decimal ShareDef, decimal ShareHp, string TalentText, string SkillText, int SkillEvery,
    CostDto[] EvolveCost, bool CanEvolve, string Image, int AppearanceForm = -1, string EvolveHint = "", int Stars = 0, int ReleaseValue = 0, int StarPts = 0, string NextStarSkillText = "", string NextStarTalentText = "", PetMiracleDef? Miracle = null, PetTrainingDto? Training = null, string[]? Elements = null, decimal Power = 0,
    int Realm = 0, string RealmName = "", int LevelCap = 0, CostDto[]? BreakCost = null, double BreakChance = 0, bool CanBreak = false, string BreakHint = "");   // Power: lực chiến linh thú (như bảng xếp hạng) · Realm…BreakHint: cảnh giới riêng và đột phá
/// <summary>Bồi dưỡng của một con: khoảng tư chất, thức tỉnh, trang bị đang mặc, cộng hưởng ngũ hành.</summary>
public record PetTrainingDto(int AptMin, int AptMax, int RerollStones, int Awaken, string AwakenName, CostDto[] AwakenCost, int AwakenDonorStars, bool AwakenGate, string AwakenHint,
    Dictionary<string, string> Gear, Dictionary<string, double> GearPct, double Resonance, string ResonanceKind, string ManualElement,
    PetResonancePartDto[]? ResonanceParts = null);
/// <summary>Cộng hưởng của từng hệ linh thú (Thượng Cổ có hai hệ, cộng dồn).</summary>
public record PetResonancePartDto(string Element, double Pct, string Kind);
public record PetGearSlotDto(string Id, string Name, string Stat, string StatName);
public record PetGearInfoDto(string Id, string Slot, int Tier, double Pct);
/// <summary>Luật bồi dưỡng linh thú (hằng số), gửi kèm trạng thái để giao diện không tự đoán.</summary>
public record PetTrainingRules(PetGearSlotDto[] Slots, string[] TierNames, PetGearInfoDto[] Gear, int FuseCount, int[] FuseStones, int MaxLocks,
    int MaxAwaken, double AwakenBonus, double ResonanceSame, double ResonanceSupport, Dictionary<string, string>? Sources = null, double[]? FuseChances = null);   // Sources: cách nhận đan bồi dưỡng (tooltip)
public record HatchDto(int Slot, string Egg, DateTime ReadyAt, int ReadyInSeconds, bool Ready, int InstantCost);
/// <param name="ParalyzeTurns">Số lượt quái bị khống bởi lần thi triển này (mọi loại khống); ControlKind = "paralyze" · "stun" · "freeze".</param>
public record PetCastDto(int Turn, decimal Dmg, decimal Heal, decimal Guard, string Skill, decimal[]? Hits = null, string Kind = "", int ParalyzeTurns = 0, bool IsMiracle = false, double At = .45, string ControlKind = "");
public record PetBattleDto(Guid Id, string Name, string Image, string Element, PetCastDto[] Casts);

/// <summary>Kỳ duyên Thiên Thư. Open = kỳ duyên khung đang mở chưa xử lý (null = không có). NextAt: giờ mở khung kế (Unix ms).</summary>
public record KyDuyenDto(bool Online, string? Blocked, KyDuyenOpenDto? Open, long NextAt, int DaoTam, List<ThienThuBookDto> Books, string? Ending, string? EndingText,
    List<KyDuyenPickDto>? Encounters = null,   // chỉ ở admin mode: danh sách để chọn kỳ duyên khi kích hoạt
    List<KyDuyenEndingDto>? Endings = null);   // ba cái kết khi đủ 20 quyển, theo Đạo Tâm
/// <summary>Path: "Chính" (Đạo Tâm ≥ PathAt) · "Tà" (≤ −PathAt) · "Trung" (còn lại).</summary>
public record KyDuyenEndingDto(string Name, string Path, string Bonus);
public record KyDuyenPickDto(string Id, string Title);
public record KyDuyenOpenDto(string Key, long EndsAt, string Title, string Text, List<KyDuyenChoiceDto> Choices);
/// <summary>Chance: % thành công · Cost: linh thạch trả trước · Hint: kết quả khi thành công.</summary>
public record KyDuyenChoiceDto(string Label, int Chance, long Cost, string Hint);
public record ThienThuBookDto(string Name, int Pages, int Need, bool Open, string Bonus, string? Lore, int Realm = 0);   // Realm: cảnh giới mở quyển

public record ChatMessageDto(long Id, DateTime At, string Kind, string Name, int Realm, string RealmName, string Text, bool Mine);
/// <summary>Enabled=false: bản offline, giao diện ẩn tab Thế giới. CanPost/CooldownLeft/LockReason chỉ để hiển thị, server vẫn kiểm lại khi gửi.</summary>
public record ChatPageDto(bool Enabled, List<ChatMessageDto> Messages, int Online, bool CanPost, int CooldownLeft, string? LockReason, int MaxLen)
{
    public List<ChatMessageDto> Announcements { get; init; } = [];
    public static readonly ChatPageDto Off = new(false, [], 0, false, 0, null, ChatRules.MaxLen);
}
public record ChatPostBody(string? Text);

// Tông Môn
public record SectLevelDto(int Level, long Cost, double QiPct);
public record SectShopDto(string ItemId, int Price, int Limit, int Bought, int MinLevel);
public record SectMemberDto(Guid PlayerId, string Name, int Realm, string RealmName, string Role, long Total, DateTime LastSeen, bool Me);
public record SectApplicationDto(long Id, Guid PlayerId, string Name, int Realm, string RealmName, DateTime At);
public record SectSummaryDto(long Id, string Name, int Level, int Members, int MinRealm, bool AutoAccept, string LeaderName, bool Applied, long Fund = 0);
public record SectInfoDto(long Id, string Name, int Level, long Fund, string Notice, bool AutoAccept, int MinRealm, string LeaderName, int Members, double QiPct, long? NextCost);
/// <summary>Role rỗng = chưa có tông. RejoinWaitSec &gt; 0: vừa rời tông, chưa được xin vào / tạo tông mới.</summary>
public record SectMeDto(string Role, long Contribution, long Total, bool CheckedIn, int DonatesLeft, long[] DonateCost, int[] DonatePoints,
    long CreateCost, int RejoinWaitSec, int MinRealm, int MyRealm);
public record SectPageDto(SectMeDto Me, SectInfoDto? Sect, List<SectMemberDto> Members, List<SectApplicationDto> Applications,
    List<SectSummaryDto> List, List<SectShopDto> Shop, List<SectLevelDto> Levels, int MaxElders);
public record SectActionResponse(StateDto State, string? Message, string? Kind, SectPageDto Sect, DuelDto? Duel = null);
public record SectBossRankDto(Guid PlayerId, string Name, double Damage, int Hits, bool Me);
public record SectBossDto(string Day, string BossId, string Name, string Image, string Desc, double MaxHp, double Damage, bool Defeated,
    int HitsPerDay, int HitsLeft, int MyHits, double MyDamage, bool CanClaim, bool Claimed, bool BuffToday, bool BuffTomorrow,
    int[] TopBonus, List<SectBossRankDto> Ranking);
public record SwarmClaimRequest(Dictionary<string, int>? Kills, int Seconds);
public record SwarmDto(int Used, int Limit);

/// <summary>Lò Rèn: một ô trang bị. Odds theo thứ tự great, success, hold, damage, break.</summary>
public record ForgeSlotDto(string Slot, string? ItemId, int Level, int Charge, int Frenzy,
    double BonusPct, double NextBonusPct, long Stone, int Iron, double[] Odds);
public record ForgeLogDto(int N, string Slot, string ItemId, int From, int To, string Kind, long At);
public record ForgeDto(List<ForgeSlotDto> Slots, bool CanUndo, List<ForgeLogDto> Log, int MaxLevel, int FrenzyCharge,
    long Points = 0, List<string>? Relics = null, List<ForgeShelfDto>? Shelf = null, long RerollStone = 0, int RelicSlots = 0);
public record ForgeShelfDto(string Id, bool Bought, bool Owned);

/// <summary>Thái Hư Bí Cảnh: lượt đã vào hôm nay, tầng sâu nhất, lượt đang chơi / vừa kết thúc.</summary>
/// <summary>Động Phủ: Linh Khoáng (Stored tính tới Now, client tự cộng Rate theo giờ) + luống Dược Viên + giống trồng được.</summary>
public record DongPhuDto(int MineLevel, int MineLevelCap, int MineMaxLevel, long Rate, long NextRate, long Stored, long Cap, long UpgradeCost, long Now,
    List<DongPhuPlotDto> Plots, List<DongPhuSeedDto> Seeds);
public record DongPhuPlotDto(int Index, string? Item, long PlantedAt, long ReadyAt, bool Locked = false, long UnlockCost = 0, int NeedRealm = 0, string? NeedRealmName = null);
public record DongPhuSeedDto(string Item, long Cost, int Seconds, int Qty);
public record BiCanhDto(int Used, int Limit, int Best, BiCanhRunDto? Run, bool Unlimited = false);   // Unlimited: admin không giới hạn lượt vào
public record BiCanhRelicDto(string Id, string Name, string Icon, string Text, string Set);
public record BiCanhSetDto(string Name, int Have, int Need, string Text, bool Active);
public record BiCanhDoorDto(string Kind, string Name, string Hint, string? Monster, string? Image, string? Mechanic);
public record BiCanhChoiceDto(string Label, int Chance);
public record BiCanhEventDto(string Title, string Text, List<BiCanhChoiceDto> Choices);
public record BiCanhShopDto(string Kind, string Name, string Text, string Icon, int Cost, bool Bought);
/// <summary>Tóm tắt một trận: Hp* là tỉ lệ máu của lượt trước/sau trận (đã gồm hồi máu cổ vật = Healed).</summary>
public record BiCanhFightDto(string Name, string Image, string Kind, bool Win, int Turns, int Crits, double HpBefore, double HpAfter, double Healed,
    decimal MonsterHp, decimal MonsterAtk, string Note, DuelDto? Duel = null);
/// <summary>Phase: doors · relic · event · shop · over. Hp = tỉ lệ 0..1 của MaxHp. Rewards: đã nhận (over) hoặc sẽ nhận nếu rút lui bây giờ.</summary>
public record BiCanhRunDto(int Floor, int MaxFloor, int Cleared, double Hp, decimal MaxHp, int Stones, string Phase, string End,
    List<BiCanhDoorDto> Doors, List<BiCanhRelicDto> Relics, List<BiCanhRelicDto> Offer, BiCanhEventDto? Event, List<BiCanhShopDto> Shop,
    List<BiCanhSetDto> Sets, List<BiCanhFightDto> Fights, List<string> Log, List<ItemQtyDto> Rewards, double AtkBonus, double Reduce);
