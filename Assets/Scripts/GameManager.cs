using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 玩家“暂时退出游戏”后，“继续游戏”应该回到哪个界面。
/// 这个枚举保存在 GameManager 里，跨场景保留，主菜单点“继续游戏”时根据它决定加载哪个场景。
/// </summary>
public enum ResumePoint
{
    None,   // 还没有进行中的一局，或者这一局已经结束（失败、放弃、通关）
    Map,    // 地图界面
    Battle, // 战斗进行中（重新开始同一个战斗节点）
    Event,  // 事件弹窗打开中（回到地图后重新弹出同一个事件面板）
    Rest,       // 休息区场景中
    Reward,     // 战斗已经胜利、停在奖励界面（回到战斗场景直接打开奖励界面，不重新开打）
    RewardNode  // 奖励节点弹窗打开中（回到地图后重新弹出同一个奖励节点弹窗，已领取状态保持不变）
}

/// <summary>
/// 全局数据管理器（单例）。保存需要跨场景保留的数据：信用点、卡组（程序）、硬件装备、本局生命和警戒值。
/// 挂在场景根目录的一个空物体上。它会调用 DontDestroyOnLoad，切换场景时不会被销毁。
/// 所有场景读写这些数据都通过 GameManager.Instance，不要在别处再复制一份。
///
/// 和哪些脚本配合：RewardSelectionController（把奖励写入 Deck 和 Hardwares），BattleManager（读取 Deck 组成战斗牌库），
/// MapUIController 和 RewardUIController（切换场景，数据靠 DontDestroyOnLoad 保留）。
/// MapScene 和 BattleScene 里各放了一个，靠 Awake 里的判断只留下一份。
/// </summary>
public class GameManager : MonoBehaviour
{
    /// <summary>
    /// 全局唯一的实例。任何脚本都可以通过 GameManager.Instance 拿到它。
    /// </summary>
    public static GameManager Instance { get; private set; }

    /// <summary>
    /// 警戒值的下限（固定常量，不允许改小）。
    /// 为什么单独写一份常量：第 9-C 步要求警戒值永远是 0~100 之间的数，
    /// 以后任何地方加减警戒都统一调用 ChangeThreat，由它按这两个常量夹紧，避免写出 110 或 -5 这种不合法数值。
    /// </summary>
    public const int ThreatMin = 0;

    /// <summary>
    /// 警戒值的上限（固定常量，不允许改大）。警戒值满到 100 表示处于最高警戒状态。
    /// </summary>
    public const int ThreatMax = 100;

    // ===== 警戒值与休息区的固定数值（设计者 2026-12-17 确认，不要随便改） =====

    /// <summary>
    /// 精英战斗胜利后增加的警戒值。普通战斗不加警戒。
    /// </summary>
    public const int EliteVictoryThreat = 10;

    /// <summary>
    /// 一区、二区 Boss 战斗胜利后增加的警戒值。
    /// 第三区域最终 Boss 打完直接通关，不再加警戒（加了也没有后续流程会用到）。
    /// </summary>
    public const int BossVictoryThreat = 20;

    /// <summary>
    /// 在休息区选择“降低警戒”一次减少的警戒值。休息区里“进商店”和“降低警戒”二选一。
    /// 2026-12-17 从 15 调整为 20。
    /// </summary>
    public const int RestThreatReduce = 20;

    /// <summary>
    /// 进入休息区时自动回复生命的比例（按生命上限计算，25% 即 0.25，向上取整；2026-12-17 从 20% 调整为 25%）。
    /// </summary>
    public const float RestHealPercent = 0.25f;

    [Header("全局数据")]

    [Header("玩家生命（跨场景保留）")]

    [Tooltip("本局玩家的生命上限。初始 90，事件/硬件以后可能修改它。进入战斗时同步给 PlayerStatus。")]
    public int playerMaxHealth = 90;

    [Tooltip("本局玩家当前剩余生命（整局跨场景保留）。进入战斗时同步给 PlayerStatus；战斗胜利后把战斗结束时的生命写回这里；事件扣血/休息回血也改这里。战斗中暂时退出不会写回，继续游戏按进战斗前的血量重开这场战斗。")]
    public int playerCurrentHealth = 90;

    [Header("警戒值（跨场景保留）")]

    [Tooltip("本局全局警戒值，范围固定 0~100，初始 0。只和地图行为有关，和打出卡牌无关。加减规则见下方常量：精英胜利 +10、一区/二区 Boss 胜利 +20、休息区降低警戒 -15、事件里也有加减。")]
    public int threat = 0;

    [Tooltip("信用点，玩家的货币。目前还没有获得途径，先保持 0。")]
    public int Credits = 0;

    [Tooltip("玩家的卡组，也就是已经选入的程序卡牌。奖励面板选中卡牌后会加进这里。")]
    public List<CardData> Deck = new List<CardData>();

    [Tooltip("事件用到的程序总池（所有可获得程序的来源）。事件的“获得【XXX】”这种选项在进入事件时从这里面按品质随机抽一张具体程序。第 12 步补全卡池后把新程序也加进来。")]
    public List<CardData> programPool = new List<CardData>();

    [Tooltip("开局 Ban 掉（禁用）的词条。留空（-1）表示没有 Ban。只有一张牌的全部词条都被 Ban 掉，这张牌才会从奖励/事件/商店等卡池中被过滤；没有词条的通用牌永远不受影响。")]
    public CardTag bannedTag = (CardTag)(-1);

    /// <summary>
    /// 第 10 步硬件唯一规则（2026-12-17 设计者确认）：判断玩家本局是否已经拥有这件硬件。
    /// 调用时机：奖励/商店/事件抽硬件时过滤用；背包去重也用不到（因为不会重复获得）。
    /// 参数 equipment：要判断的硬件；返回值：已拥有返回 true。
    /// </summary>
    public bool HasHardware(EquipmentData equipment)
    {
        if (equipment == null || Hardwares == null)
        {
            return false;
        }
        for (int i = 0; i < Hardwares.Count; i++)
        {
            if (Hardwares[i] == equipment)
            {
                return true;
            }
        }
        return false;
    }

    /// <summary>
    /// 第 10 步硬件唯一规则：从硬件池里挑 count 件不重复、且玩家尚未拥有的硬件。
    /// 调用时机：Boss 硬件三选一、事件随机硬件、商店硬件栏位都要用它。
    /// 参数 pool：候选硬件池；参数 wantedTiers：希望的档位顺序（例如 [Top, Strong, Normal] 表示顶级优先，抽光就往下一档补）；
    /// 参数 count：最多挑几件；参数 extraExcluded：额外要排除的硬件（例如同一次商店里前面已经挑走的，可为 null）。
    /// 返回值：挑出来的硬件列表（可能少于 count；如果所有档位都抽光或过滤完没有可选，返回空列表，对应栏位留空）。
    /// 规则（2026-12-17 设计者确认）：一局内每种硬件最多获得 1 次（已在 Hardwares 里的不再出现）；
    /// 某个档位抽光后依次往低档补（Top→Strong→Normal），低档也没有就空着。
    /// 为什么 "依次往低档补" 按传入的档位顺序而不是写死：不同调用方希望的档位顺序不同（例如 Boss 首选 Top，商店栏位可能只要同档）。
    /// </summary>
    public List<EquipmentData> PickUniqueUnownedEquipments(List<EquipmentData> pool, EquipmentTier[] tierPriority, int count, List<EquipmentData> extraExcluded = null)
    {
        List<EquipmentData> picked = new List<EquipmentData>();
        if (pool == null || count <= 0)
        {
            return picked;
        }

        // 先按档位顺序收集候选（每个档位内部是池子里所有“未拥有”的硬件）。
        // 用 tempPool 保存还没被选中的剩余项。
        List<EquipmentData> remaining = new List<EquipmentData>();
        foreach (EquipmentData equipment in pool)
        {
            if (equipment != null && !HasHardware(equipment)
                && (extraExcluded == null || !extraExcluded.Contains(equipment)))
            {
                remaining.Add(equipment);
            }
        }

        // 按档位优先级依次从高到低抽；某个档位抽空后自然进入下一档。
        List<EquipmentTier> tierOrder = new List<EquipmentTier>();
        if (tierPriority != null)
        {
            tierOrder.AddRange(tierPriority);
        }
        else
        {
            tierOrder.Add(EquipmentTier.Top);
            tierOrder.Add(EquipmentTier.Strong);
            tierOrder.Add(EquipmentTier.Normal);
        }

        // 先按传入的档位顺序抽；如果传入的档位没覆盖全（比如商店只想要特定档位），就不兜底到别的档位。
        foreach (EquipmentTier tier in tierOrder)
        {
            while (picked.Count < count)
            {
                // 从 remaining 里挑随机一件符合该档位的。
                List<EquipmentData> tierCandidates = new List<EquipmentData>();
                foreach (EquipmentData equipment in remaining)
                {
                    if (equipment != null && equipment.tier == tier)
                    {
                        tierCandidates.Add(equipment);
                    }
                }
                if (tierCandidates.Count == 0)
                {
                    break;
                }
                EquipmentData chosen = tierCandidates[UnityEngine.Random.Range(0, tierCandidates.Count)];
                picked.Add(chosen);
                remaining.Remove(chosen);
            }
        }

        return picked;
    }

    /// <summary>
    /// 判断一个词条是否已被开局 Ban 掉。没有 Ban（值为 -1）时返回 false。
    /// 调用时机：各卡池过滤（奖励/商店/事件/变化）和测试里判断一张牌能不能出现时调用。
    /// 参数 tag：要判断的词条。返回值：被 Ban 返回 true。
    /// </summary>
    public bool IsTagBanned(CardTag tag)
    {
        return bannedTag == tag;
    }

    /// <summary>
    /// 设置本局开局 Ban 掉的词条。传 (CardTag)(-1) 表示不禁用任何词条。
    /// 调用时机：主菜单点“开始游戏”后在开局 Ban 词条弹窗里选定一个词条时，由 MainMenuController 调用。
    /// 参数 tag：要禁用的词条，或 (CardTag)(-1) 表示不 Ban。没有返回值。副作用：修改 bannedTag。
    /// </summary>
    public void SetBannedTag(CardTag tag)
    {
        bannedTag = tag;
    }

    /// <summary>
    /// 判断一张程序能不能出现在可获取卡池里（按 Ban 词条规则）。
    /// 调用时机：奖励三选一抽卡、事件程序池抽卡、商店上架、变化牌池里排除时调用。
    /// 参数 card：要判断的程序。返回值：能出现返回 true。
    /// 规则：一张牌只要还有至少一个词条没被 Ban，就保留；没有词条的通用牌永远保留；
    /// 只有它带的所有词条都被 Ban 掉时才过滤掉。另外 notObtainable 的牌（运行指令、沙盒隔离、噪声数据）永远不能出现。
    /// </summary>
    public bool IsCardAllowedByBan(CardData card)
    {
        if (card == null || card.notObtainable)
        {
            return false;
        }
        if (card.tags == null || card.tags.Count == 0)
        {
            return true;
        }
        if (bannedTag == (CardTag)(-1))
        {
            return true;
        }
        // 只要有一个词条没被 Ban 就保留。
        foreach (CardTag tag in card.tags)
        {
            if (tag != bannedTag)
            {
                return true;
            }
        }
        return false;
    }

    [Tooltip("事件用到的硬件总池（事件里“获得随机硬件”从这里面抽）。目前只有测试硬件，第 10 步补全正式硬件后把新硬件也加进来。")]
    public List<EquipmentData> equipmentPool = new List<EquipmentData>();

    [Tooltip("玩家已经获得的硬件装备。奖励面板选中硬件后会加进这里。")]
    public List<EquipmentData> Hardwares = new List<EquipmentData>();

    [Header("开局卡组")]

    [Tooltip("一局开始时放进程序库的 8 张开局程序：3 张运行指令、3 张沙盒隔离、1 张穿透协议、1 张注入载荷。点开始游戏时复制一份进 Deck，这里的列表本身不会被改动。")]
    public List<CardData> startingDeck = new List<CardData>();

    [Header("当前战斗")]

    [Tooltip("当前这一场战斗是不是第三区域的大 Boss。由地图节点按钮在进入战斗前设置，战斗胜利时用来判断是否显示通关界面。")]
    public bool currentBattleIsFinalBoss = false;

    [Tooltip("第 13-5 步：当前这场战斗的怪物阵容（MonsterDatabase 的编号列表）。第一次进入战斗节点时随机生成并存下，战斗中暂时退出再继续游戏时沿用同一份，不会换怪。")]
    public List<string> savedBattleEnemyIds = new List<string>();

    [Tooltip("第 13-6 步：当前这场战斗是不是事件选项触发的战斗。为 true 时 GetCurrentBattleKind 与奖励生成会按 eventBattleVariant 处理（增强战斗 / 精英先行动）。")]
    public bool inEventBattle = false;

    [Tooltip("第 13-6 步：事件战斗的变体（Normal 普通 / Enhanced 增强 / EliteFirst 精英先行动）。非事件战斗时为 None。")]
    public EventBattleVariant eventBattleVariant = EventBattleVariant.None;

    [Header("地图进度")]

    [Tooltip("本局已经生成的地图节点。第一次进入地图时生成，之后跨场景保留，不会刷新。")]
    public List<MapNode> mapNodes = new List<MapNode>();

    [Tooltip("本局当前所在的数据扇区，从 1 开始。打完一个区域的 Boss 后加 1。")]
    public int currentSector = 1;

    [Tooltip("本局当前所在区域中可以进入的层数，从 1 开始。完成一层后加 1。")]
    public int currentFloorInSector = 1;

    [Tooltip("本局地图是否已经生成。避免从战斗场景返回地图时重新刷新地图。")]
    public bool mapGenerated = false;

    [Tooltip("玩家点击、准备进入的节点。战斗胜利后用它推进地图进度，事件/休息节点则当场推进。")]
    public MapNode pendingMapNode = null;

    [Tooltip("玩家当前所在的地图节点。进入战斗/事件/休息节点时记下，供共享功能行和奖励界面显示当前位置。")]
    public MapNode currentNode = null;

    [Header("继续游戏 / 暂时退出")]

    [Tooltip("是否有一局正在进行中。点开始游戏后变 true；失败、放弃、通关清空本局数据后变 false。主菜单据此决定“继续游戏”按钮是否显示。")]
    public bool hasActiveRun = false;

    [Tooltip("暂时退出游戏后，“继续游戏”要回到哪个界面。由各个界面在进入节点/打开奖励时写入。")]
    public ResumePoint resumePoint = ResumePoint.None;

    [Tooltip("进入奖励界面时保存的固定奖池。从奖励界面暂时退出后，继续游戏用这份奖池原样恢复选项，并把所有领取状态重置为未领取。")]
    public List<RewardPool> savedRewardPools = new List<RewardPool>();

    [Tooltip("在顶栏点“放弃这场游戏”时设为 true。切到 BattleScene 后 BattleManager 看到它就直接进入失败状态并显示失败弹窗，不会重新开打。")]
    public bool showDefeatOnStart = false;

    [Header("休息区进度（防止暂时退出后重复回血或重复选择）")]

    [Tooltip("本次休息区是否已经自动回复过生命上限 25% 的血。进入休息节点时清空；暂时退出再继续回到休息区时保持 true，避免再回一次血。")]
    public bool restHealApplied = false;

    [Tooltip("本次休息区是否已经做过二选一（进商店 / 降低警戒）。防止暂时退出再继续后可以重新选一次。")]
    public bool restChoiceMade = false;

    [Tooltip("本次休息区选了什么：0 还没选，1 选择了进入商店，2 选择了降低警戒。用于继续游戏恢复界面显示。")]
    public int restChoice = 0;

    [Tooltip("第 10 步硬件 19 热备核心：本局是否已经触发过（整局限 1 次）。开局/重置时归零。")]
    public bool hotStandbyUsed = false;

    // ===== 第 10-5 小步：商店（线上黑市）快照 =====

    [Tooltip("第 10 步商店快照：本次商店的 6 张程序（按 1 高 + 2 中 + 3 低 的顺序填，空位为 null）。进入商店时生成一份，暂时退出再继续不刷新。")]
    public List<CardData> shopProgramOffers = new List<CardData>();

    [Tooltip("第 10 步商店快照：本次商店的 4 件硬件（按区域档位抽，空位为 null）。")]
    public List<EquipmentData> shopHardwareOffers = new List<EquipmentData>();

    [Tooltip("第 10 步商店快照：程序位是否已购（下标与 shopProgramOffers 对应）。")]
    public List<bool> shopProgramSold = new List<bool>();

    [Tooltip("第 10 步商店快照：硬件位是否已购（下标与 shopHardwareOffers 对应）。")]
    public List<bool> shopHardwareSold = new List<bool>();

    [Tooltip("第 10 步商店快照：本次商店里已经使用过几次“移除程序”服务（用来算下一次价格 = 60 + 使用次数 × 20；每次进新商店归零）。")]
    public int shopRemoveServiceUsedCount = 0;

    [Tooltip("第 10 步商店快照：这份商店快照是否已经生成过。为 true 时再次打开商店（暂时退出再继续）直接沿用，不重新抽商品。")]
    public bool shopSnapshotReady = false;

    [Tooltip("第 10-5 小步：商店里“移除程序”服务按钮的美术图（2:3 竖版完整按钮图）。未拖入时显示占位方块。")]
    public Sprite shopRemoveServiceSprite;

    [Tooltip("第 10 步商店快照：这份商店是哪一次商店会话（休息节点/事件节点）的，用来判断是否要重新生成。由进入商店的地方写入节点身份。")]
    public string shopSnapshotKey = "";

    /// <summary>
    /// 清空商店快照（商品、已购状态、删牌使用次数、快照标记）。
    /// 调用时机：StartNewRun/ResetRun 重置本局时、以及需要强制换一份新商店时调用。
    /// </summary>
    public void ResetShopSnapshot()
    {
        shopProgramOffers.Clear();
        shopHardwareOffers.Clear();
        shopProgramSold.Clear();
        shopHardwareSold.Clear();
        shopRemoveServiceUsedCount = 0;
        shopSnapshotReady = false;
        shopSnapshotKey = "";
    }

    /// <summary>
    /// 第 10 步商店：计算“移除程序”服务的当前价格（第一次 60，之后每删一次 +20；每次进商店从 60 重新算）。
    /// 调用时机：商店弹窗刷新服务按钮价格/可点状态时调用。
    /// 返回值：当前信用点价格。
    /// </summary>
    public int GetRemoveServicePrice()
    {
        return 60 + shopRemoveServiceUsedCount * 20;
    }

    /// <summary>
    /// 第 10-5 小步：确保当前这份商店的快照已经生成。
    /// 调用时机：打开商店弹窗时（休息区商店、事件打开商店）调用一次。
    /// 参数 key：这次商店会话的身份标识（例如 "rest-1-3-0" / "event-1-2-N7"）；参数 sector：当前所在区域（1~3）。
    /// 没有返回值。副作用：
    ///   - 如果 key 与上次相同（暂时退出再继续、或关掉再打开同一个商店）：保留商品内容，只把已购状态和删牌次数重置；
    ///   - 如果 key 不同（换了一个休息节点/事件）：清空并重新抽一份 6 程序（3 低级 + 2 中级 + 1 高级）+ 4 硬件（一区 2 普通 + 2 强力，二/三区 1 普通 + 2 强力 + 1 顶级，按硬件唯一规则排除已拥有，抽光往低档补）。
    /// 为什么商品内容要存快照：规则要求商店内容不刷新，只重置已购状态，防止退出重进刷商品。
    /// </summary>
    public void EnsureShopSnapshot(string key, int sector)
    {
        if (shopSnapshotReady && shopSnapshotKey == key)
        {
            // 同一份商店：内容不变，只重置已购状态与删牌次数。
            for (int i = 0; i < shopProgramSold.Count; i++) { shopProgramSold[i] = false; }
            for (int i = 0; i < shopHardwareSold.Count; i++) { shopHardwareSold[i] = false; }
            shopRemoveServiceUsedCount = 0;
            return;
        }

        ResetShopSnapshot();
        shopSnapshotKey = key;

        // ---- 6 张程序：3 低级 + 2 中级 + 1 高级，同店不重复，按 Ban 规则过滤 ----
        List<CardData> eligibleCards = new List<CardData>();
        if (programPool != null)
        {
            foreach (CardData card in programPool)
            {
                if (card != null && IsCardAllowedByBan(card))
                {
                    eligibleCards.Add(card);
                }
            }
        }
        List<CardData> usedCards = new List<CardData>();
        CardRarity[] order = { CardRarity.Common, CardRarity.Common, CardRarity.Common, CardRarity.Rare, CardRarity.Rare, CardRarity.Legendary };
        foreach (CardRarity wanted in order)
        {
            CardData picked = PickShopProgramCard(eligibleCards, wanted, usedCards);
            shopProgramOffers.Add(picked);
            shopProgramSold.Add(false);
            if (picked != null) { usedCards.Add(picked); }
        }

        // ---- 4 件硬件：按区域档位要求，走硬件唯一规则（抽光往低档补，低档没有就空着）----
        List<EquipmentTier> hardwareSlots = new List<EquipmentTier>();
        if (sector <= 1)
        {
            hardwareSlots.Add(EquipmentTier.Normal);
            hardwareSlots.Add(EquipmentTier.Normal);
            hardwareSlots.Add(EquipmentTier.Strong);
            hardwareSlots.Add(EquipmentTier.Strong);
        }
        else
        {
            hardwareSlots.Add(EquipmentTier.Normal);
            hardwareSlots.Add(EquipmentTier.Strong);
            hardwareSlots.Add(EquipmentTier.Strong);
            hardwareSlots.Add(EquipmentTier.Top);
        }
        List<EquipmentData> chosenHardwares = new List<EquipmentData>();
        foreach (EquipmentTier wantedTier in hardwareSlots)
        {
            List<EquipmentTier> priority = new List<EquipmentTier>();
            priority.Add(wantedTier);
            if (wantedTier == EquipmentTier.Top) { priority.Add(EquipmentTier.Strong); priority.Add(EquipmentTier.Normal); }
            else if (wantedTier == EquipmentTier.Strong) { priority.Add(EquipmentTier.Normal); }
            List<EquipmentData> pickedList = PickUniqueUnownedEquipments(equipmentPool, priority.ToArray(), 1, chosenHardwares);
            EquipmentData pickedEquipment = pickedList.Count > 0 ? pickedList[0] : null;
            shopHardwareOffers.Add(pickedEquipment);
            shopHardwareSold.Add(false);
            if (pickedEquipment != null) { chosenHardwares.Add(pickedEquipment); }
        }

        shopSnapshotReady = true;
    }

    /// <summary>
    /// 第 10-5 小步：从可获取程序列表里按指定品质抽一张本次商店没出现过的程序；该品质没有就按品质相邻顺序兜底。
    /// 调用时机：EnsureShopSnapshot 抽 6 张商品程序时调用。
    /// 参数 pool：已按 Ban 规则过滤过的可获取程序；参数 wanted：想要的品质；参数 used：本次商店已抽走的具体程序（要排除）。
    /// 返回值：抽中的程序；全被抽光时返回 null。
    /// </summary>
    CardData PickShopProgramCard(List<CardData> pool, CardRarity wanted, List<CardData> used)
    {
        CardRarity[] fallbackOrder;
        if (wanted == CardRarity.Legendary) { fallbackOrder = new[] { CardRarity.Legendary, CardRarity.Rare, CardRarity.Common }; }
        else if (wanted == CardRarity.Rare) { fallbackOrder = new[] { CardRarity.Rare, CardRarity.Common, CardRarity.Legendary }; }
        else { fallbackOrder = new[] { CardRarity.Common, CardRarity.Rare, CardRarity.Legendary }; }

        foreach (CardRarity rarity in fallbackOrder)
        {
            List<CardData> candidates = new List<CardData>();
            foreach (CardData card in pool)
            {
                if (card != null && card.rarity == rarity && !used.Contains(card))
                {
                    candidates.Add(card);
                }
            }
            if (candidates.Count > 0)
            {
                int index = UnityEngine.Random.Range(0, candidates.Count);
                return candidates[index];
            }
        }
        return null;
    }

    [Tooltip("本次休息区自动回血实际回复了多少点生命。用于暂时退出再继续回到休息区时，顶部旁白还能显示同一个数字，不会变成 0。")]
    public int restHealAmount = 0;

    /// <summary>
    /// 物体第一次被创建时调用。如果场景里已经有一个 GameManager 留下来，就销毁这个重复的，保证全局只有一份数据。
    /// 销毁前如果旧实例的 startingDeck 是空的、而新实例带着开局卡组（例如在 BattleScene 里直接测试后回到主菜单），会把开局卡组补给旧实例。
    /// 调用时机：物体激活时 Unity 自动调用一次，早于 Start。
    /// 没有参数，也没有返回值。副作用：设置静态的 Instance，并让物体跨场景保留。
    /// 为什么要判断重复：每个场景都可能自带一个 GameManager，如果不删掉重复的，数据就会分裂成几份，
    /// 玩家在地图上拿到的卡在战斗场景里就找不到了。
    /// </summary>
    void Awake()
    {
        if (Instance != null && Instance != this)
        {
            // 如果场景里已经有一个 GameManager 留下来，而这个新的带着开局卡组、旧的却是空的，
            // 就把开局卡组补给旧的那份，避免从战斗场景直接测试后回主菜单时开局卡组丢失。
            if (Instance.startingDeck.Count == 0 && startingDeck.Count > 0)
            {
                Instance.startingDeck = new List<CardData>(startingDeck);
            }

            Destroy(gameObject);
            return;
        }

        Instance = this;

        // DontDestroyOnLoad 只能用在场景根目录的物体上。切换场景时这个物体会保留下来。
        DontDestroyOnLoad(gameObject);
    }

    /// <summary>
    /// 开始新的一局。清空上一局留下的卡组和硬件，然后把 startingDeck 里的 8 张开局程序复制进卡组。
    /// 调用时机：玩家在主菜单点“开始游戏”时，由 MainMenuController 调用。
    /// 没有参数，也没有返回值。副作用：Deck 被重新填充，Hardwares 被清空，生命和警戒值回到初始值。
    /// 为什么要复制而不是直接引用 startingDeck：奖励卡会往 Deck 里加东西，如果 Deck 和 startingDeck 是同一个列表，
    /// 原始的开局卡组就被改掉了，下一局就不对了。
    /// 为什么放在开始游戏而不是第一场战斗：如果放在战斗开始，第一场赢了选了奖励，卡组就只剩奖励卡，
    /// 第二场就没有基础牌了。在一局开头放一次，之后奖励只会往里加。
    /// </summary>
    public void StartNewRun()
    {
        Deck.Clear();
        Hardwares.Clear();
        Credits = 0;
        ResetPlayerHealth();
        ResetThreat();
        currentBattleIsFinalBoss = false;
        // 第 11 步后：开局 Ban 词条在新一局开始时先清零（-1 表示未 Ban），玩家在主菜单的选择弹窗里选定后再写入。
        bannedTag = (CardTag)(-1);
        hasActiveRun = true;
        resumePoint = ResumePoint.Map;
        savedRewardPools.Clear();
        showDefeatOnStart = false;
        // 第 10 步硬件 19 热备核心：新一局重置本局是否已用。
        hotStandbyUsed = false;
        // 第 10-5 小步：新一局清空商店快照。
        ResetShopSnapshot();
        ResetMapProgress();

        // 逐张复制，而不是 Deck = startingDeck。这样两个列表互不影响。
        foreach (CardData card in startingDeck)
        {
            if (card != null)
            {
                Deck.Add(card);
            }
        }

        if (Deck.Count != 8)
        {
            Debug.LogWarning("开局卡组应该是 8 张，目前是 " + Deck.Count + " 张。请检查 GameManager 的 startingDeck。");
        }
    }

    /// <summary>
    /// 清空整局的数据：卡组和硬件都清空。用于放弃本局、失败、重新入侵。
    /// 调用时机：玩家选择放弃本局、战斗失败、或通关后选择重新入侵时调用。
    /// 没有参数，也没有返回值。副作用：Deck 和 Hardwares 变为空，生命和警戒值回到初始值。
    /// 注意：这个方法只清空，不会再放入 8 张开局程序。下次点“开始游戏”时由 StartNewRun 放入。
    /// 为什么清空后不立刻放卡：规则定的是“下次开始游戏再放进 8 张”，这样玩家在主菜单时卡组是空的，不会误以为还有旧卡。
    /// </summary>
    public void ResetRun()
    {
        Deck.Clear();
        Hardwares.Clear();
        Credits = 0;
        ResetPlayerHealth();
        ResetThreat();
        currentBattleIsFinalBoss = false;
        // 这一局结束了：开局 Ban 词条也一并清空，下一局重新选。
        bannedTag = (CardTag)(-1);
        // 这一局结束了：不再有“继续游戏”，清楚记住的界面和奖励快照。
        hasActiveRun = false;
        resumePoint = ResumePoint.None;
        savedRewardPools.Clear();
        showDefeatOnStart = false;
        // 第 10 步硬件 19 热备核心：清空本局数据时重置。
        hotStandbyUsed = false;
        // 第 10-5 小步：清空本局数据时清空商店快照。
        ResetShopSnapshot();
        // 失败、放弃本局或通关后，地图进度也要一起清掉，下一局会重新生成一张新地图。
        ResetMapProgress();
    }

    /// <summary>
    /// 把本局的玩家生命重置为初始值（上限 75、当前 75）。
    /// 调用时机：StartNewRun 开始新一局时、ResetRun 放弃/失败/通关清空本局数据时调用。
    /// 没有参数，也没有返回值。副作用：playerMaxHealth 和 playerCurrentHealth 回到 75。
    /// 为什么放在这里集中重置：生命和卡组、信用点一样属于“本局数据”，新开一局必须回到满血，不能带着上一局的残血开打。
    /// </summary>
    public void ResetPlayerHealth()
    {
        playerMaxHealth = 90;
        playerCurrentHealth = 90;
    }

    /// <summary>
    /// 战斗胜利后把战斗结束时的生命写回本局数据，供地图、事件、休息区等非战斗场景使用。
    /// 调用时机：BattleManager.EnterBattleWin 里战斗胜利时调用。
    /// 参数 currentHealth：战斗结束时的当前生命；参数 maxHealth：战斗结束时的生命上限。
    /// 没有参数返回值。副作用：更新 playerCurrentHealth / playerMaxHealth，并把当前生命限制在 1 到上限之间。
    /// 为什么最低保留 1 点：战斗胜利时玩家不可能已经死亡；万一数值异常写进来 0，下一场战斗会直接判负，所以这里至少保留 1 点。
    /// </summary>
    public void SavePlayerHealthAfterBattle(int currentHealth, int maxHealth)
    {
        if (maxHealth <= 0)
        {
            maxHealth = 90;
        }

        playerMaxHealth = maxHealth;
        playerCurrentHealth = Mathf.Clamp(currentHealth, 1, playerMaxHealth);
    }

    /// <summary>
    /// 读取本局生命并同步给战斗里的 PlayerStatus。
    /// 调用时机：BattleManager.Start 里准备开始一场新战斗前调用。
    /// 参数 playerStatus：战斗场景里的玩家状态组件，可以为 null（为空时直接返回）。
    /// 没有返回值。副作用：修改 PlayerStatus 的 MaxHealth 和 CurrentHealth。
    /// 为什么会话开头要把上限、当前都同步过去：血量现在由 GameManager 统一保存，PlayerStatus 只是战斗里的临时显示副本。
    /// 为什么当前生命限制在 1 到上限之间：防止异常数据导致开局就是 0 血直接判负。
    /// </summary>
    public void ApplyRunHealthToPlayer(PlayerStatus playerStatus)
    {
        if (playerStatus == null)
        {
            return;
        }

        if (playerMaxHealth <= 0)
        {
            playerMaxHealth = 90;
        }

        playerStatus.MaxHealth = playerMaxHealth;
        playerStatus.CurrentHealth = Mathf.Clamp(playerCurrentHealth, 1, playerMaxHealth);
    }

    /// <summary>
    /// 确保进入事件时已经把“获得【XXX】”这类选项的具体程序抽好并保存在节点上。
    /// 调用时机：MapUIController 打开事件面板前（进入事件节点、以及暂时退出后继续游戏重新打开事件时）调用。
    /// 参数 node：要进入的事件节点。
    /// 没有返回值。副作用：第一次进入时把每个需要显示牌名的选项抽定的具体程序写进 node.resolvedOptionCards；
    /// 以后再调用不会重新抽（保证暂时退出再继续时牌名不变）。
    /// 为什么抽定结果要存在 MapNode 上：MapNode 保存在跨场景的 GameManager 里，
    /// 暂时退出再继续游戏重新加载地图时，节点还在，牌名也就不会变。
    /// </summary>
    public void EnsureEventOptionCardsResolved(MapNode node)
    {
        if (node == null || node.type != NodeType.Event)
        {
            return;
        }

        EventDefinition definition = EventCatalog.GetById(node.eventId);
        if (definition == null || definition.options == null)
        {
            return;
        }

        // 已经解析过就不再重新抽。
        if (node.resolvedOptionCards != null && node.resolvedOptionCards.Length == definition.options.Count)
        {
            return;
        }

        CardData[] resolved = new CardData[definition.options.Count];
        for (int i = 0; i < definition.options.Count; i++)
        {
            EventEffect specificEffect = EventCatalog.FindSpecificCardEffect(definition.options[i]);
            if (specificEffect != null)
            {
                // 从程序池里按这个效果要求的品质抽一张具体程序（过滤掉被 Ban 的词条牌）。
                List<CardData> allowedPool = new List<CardData>();
                if (programPool != null)
                {
                    foreach (CardData poolCard in programPool)
                    {
                        if (poolCard != null && IsCardAllowedByBan(poolCard))
                        {
                            allowedPool.Add(poolCard);
                        }
                    }
                }
                resolved[i] = EventCatalog.PickRandomCardOfRarity(allowedPool, specificEffect.rarity);
            }
            else
            {
                resolved[i] = null;
            }
        }

        node.resolvedOptionCards = resolved;
    }

    /// <summary>
    /// 确保奖励节点的固定奖池已经生成并保存在节点上（第一次进入时生成，之后永远沿用同一份）。
    /// 调用时机：MapUIController 打开奖励节点弹窗前（点奖励节点、以及暂时退出再继续游戏重新打开同一个奖励节点时）调用。
    /// 参数 node：奖励节点（node.rewardPools 为空时才会生成）。
    /// 没有返回值。副作用：第一次进入时在 node.rewardPools 写入：
    ///   · 一区第 1 个奖池 = 50 信用点，第 2 个奖池 = 普通硬件三选一；
    ///   · 二区第 1 个奖池 = 75 信用点，第 2 个奖池 = 强力硬件三选一；
    ///   第三区域没有奖励节点（若被误调用按一区规则兜底，不会崩溃）。
    /// 硬件抽取走硬件唯一规则：一区按 [普通, 强力, 普通]（抽光往低档补、没有就空着——普通是最低档，没有更低的补），
    /// 实际规则里“抽光往低档补”对普通档就是抽光就空着；二区按 [强力, 普通]。
    /// 为什么把奖池存在节点上：MapNode 放在跨场景的 GameManager 里，暂时退出再继续时节点还在，
    /// 奖池内容和领取状态都不会刷新，满足“奖池固定不刷新”。
    /// </summary>
    public void EnsureRewardNodePools(MapNode node)
    {
        if (node == null || node.type != NodeType.Reward)
        {
            return;
        }

        // 已经生成过就不再重新抽（暂时退出再继续回来时沿用旧奖池）。
        if (node.rewardPools != null && node.rewardPools.Count > 0)
        {
            return;
        }

        // 奖励节点只出现在第一、第二区域的首层：一区 50 信用点 + 普通硬件，二区 75 信用点 + 强力硬件。
        bool isSector2 = node.sector >= 2;
        int creditAmount = isSector2 ? 75 : 50;
        EquipmentTier wantedTier = isSector2 ? EquipmentTier.Strong : EquipmentTier.Normal;

        List<RewardPool> pools = new List<RewardPool>();
        // 第 1 个奖池：信用点，点一下直接领取。
        pools.Add(RewardPool.CreateCreditPool(creditAmount));

        // 第 2 个奖池：硬件三选一。
        // 档位优先级按“抽光往低档补”：普通 → [普通]；强力 → [强力, 普通]。同一次三选一内部互不重复。
        List<EquipmentTier> priority = new List<EquipmentTier>();
        priority.Add(wantedTier);
        if (wantedTier == EquipmentTier.Strong)
        {
            priority.Add(EquipmentTier.Normal);
        }
        List<EquipmentData> picked = PickUniqueUnownedEquipments(equipmentPool, priority.ToArray(), 3);
        pools.Add(RewardPool.CreateHardwarePool(picked));

        node.rewardPools = pools;
    }

    /// <summary>
    /// 把本局警戒值重置为初始值 0。
    /// 调用时机：StartNewRun 开始新一局时、ResetRun 放弃/失败/通关清空本局数据时调用。
    /// 没有参数，也没有返回值。副作用：threat 变为 0。
    /// 为什么和生命一样放在这里集中重置：警戒值是“本局数据”，新开一局必须从 0 开始，不能带着上一局的警戒继续玩。
    /// </summary>
    public void ResetThreat()
    {
        threat = ThreatMin;
    }

    /// <summary>
    /// 给本局警戒值加减一个数，并自动夹紧在 0~100 之间。
    /// 调用时机：以后地图上的行为（例如高风险事件、休息区操作等）要改警戒值时统一调用这个方法。
    /// 参数 delta：要加的数，正数表示警戒升高，负数表示警戒降低。
    /// 没有返回值。副作用：修改 threat，结果一定落在 ThreatMin 到 ThreatMax 之间。
    /// 为什么不直接改 threat 字段：所有警戒变化都走这里，就不会出现超过 100 或小于 0 的非法值；
    /// 第 9-C 步只提供加减接口，具体每次加多少、减多少由第 11 步再设计，这里不写死数值。
    /// </summary>
    public void ChangeThreat(int delta)
    {
        threat = Mathf.Clamp(threat + delta, ThreatMin, ThreatMax);
    }

    /// <summary>
    /// 把本局警戒值直接设成一个指定值，并自动夹紧在 0~100 之间。
    /// 调用时机：事件里“警戒清零”（例如高收益事件 G2 系统重置指令）这类直接设置数值的效果调用。
    /// 参数 value：要设置成的警戒值。没有返回值。副作用：修改 threat。
    /// 为什么单独提供这个方法：清零写成 ChangeThreat(-999) 虽然也能夹到 0，但意思不直观；
    /// 直接给 SetThreat(0) 能一眼看出是“设为 0”，也不依赖当前值是多少。
    /// </summary>
    public void SetThreat(int value)
    {
        threat = Mathf.Clamp(value, ThreatMin, ThreatMax);
    }

    /// <summary>
    /// 扣减玩家的本局生命，最低保留 1 点，不会把玩家扣死。
    /// 调用时机：事件里的扣血效果（例如“扣 5 点生命”）调用。
    /// 参数 amount：要扣多少点生命，传 0 或负数时什么都不做。
    /// 返回值：这次实际扣了多少点生命（快死时可能少于 amount）。
    /// 副作用：修改 playerCurrentHealth。
    /// 为什么最低保留 1 点：设计者确认事件扣血不能扣死玩家，至少留 1 点生命。
    /// </summary>
    public int DamagePlayer(int amount)
    {
        if (amount <= 0)
        {
            return 0;
        }

        if (playerMaxHealth <= 0)
        {
            playerMaxHealth = 90;
        }

        int before = Mathf.Clamp(playerCurrentHealth, 1, playerMaxHealth);
        int after = Mathf.Max(1, before - amount);
        playerCurrentHealth = after;
        return before - after;
    }

    /// <summary>
    /// 给本局信用点加减一个数，不会超过下限 0。
    /// 调用时机：事件里的信用点效果（获得或花费）调用。
    /// 参数 delta：正数是获得，负数是花费。
    /// 返回值：实际变化的数值（花费时如果钱不够，最多扣到 0）。
    /// 副作用：修改 Credits。为什么负数夹到 0：不能让信用点变成负数，花钱的选项在界面上也会先检查够不够。
    /// </summary>
    public int ChangeCredits(int delta)
    {
        int before = Mathf.Max(0, Credits);
        int after = Mathf.Max(0, before + delta);
        Credits = after;
        return after - before;
    }

    /// <summary>
    /// 提高本局玩家的生命上限，同时把当前生命提高相同的数值（不超过新上限）。
    /// 调用时机：事件里的“生命上限 +X”效果（N3/N6/N7/N8/G4）、以后的硬件效果（例如 8 号硬件）调用。
    /// 参数 amount：要增加多少点上限，传 0 或负数时什么都不做。
    /// 返回值：实际增加了多少点生命上限（总是等于 amount，保留返回值方便以后改成可被上限限制）。
    /// 副作用：修改 playerMaxHealth 和 playerCurrentHealth。
    /// 为什么要同时加当前生命：只有上限变高而当前血量不变时，玩家拿一个“生命上限 +4”几乎等于没回血，体验不好；
    /// 规则里约定这类效果表现为上限 +X 且当前生命同步 +X，不超过新上限。
    /// </summary>
    public int IncreaseMaxHealth(int amount)
    {
        if (amount <= 0)
        {
            return 0;
        }

        if (playerMaxHealth <= 0)
        {
            playerMaxHealth = 90;
        }

        int beforeMax = playerMaxHealth;
        playerMaxHealth += amount;
        int beforeCurrent = Mathf.Clamp(playerCurrentHealth, 0, beforeMax);
        playerCurrentHealth = Mathf.Clamp(beforeCurrent + amount, 0, playerMaxHealth);
        return playerMaxHealth - beforeMax;
    }

    /// <summary>
    /// 回复玩家的本局生命，最多回到生命上限，不会超过上限，也不会回复成负数。
    /// 调用时机：休息区进入时自动回血、事件里的回血选项、以后的商店/硬件回血效果调用。
    /// 参数 amount：要回复多少点生命，传 0 或负数时什么都不做。
    /// 返回值：这次实际回复了多少点生命（可能因为快满血而少于 amount）。
    /// 副作用：修改 playerCurrentHealth。
    /// 为什么返回实际回复量：界面要显示“回复了 X 点生命”，如果只写 amount，快满血时玩家会以为多回了。
    /// </summary>
    public int HealPlayer(int amount)
    {
        if (amount <= 0)
        {
            return 0;
        }

        if (playerMaxHealth <= 0)
        {
            playerMaxHealth = 90;
        }

        int before = Mathf.Clamp(playerCurrentHealth, 0, playerMaxHealth);
        int after = Mathf.Clamp(before + amount, 0, playerMaxHealth);
        playerCurrentHealth = after;
        return after - before;
    }

    /// <summary>
    /// 清空休息区的进度标记，让下一次进入休息区可以重新回血和选择。
    /// 调用时机：MapUIController 点击休息节点进入 RestScene 之前、ResetMapProgress 清空地图进度时调用。
    /// 没有参数，也没有返回值。副作用：restHealApplied、restChoiceMade 变 false，restChoice 变 0。
    /// 为什么要单独清：这些标记要跨场景保留，才能在休息区里暂时退出再继续时不重复回血；
    /// 但换到下一个休息节点时又必须重新开始，否则下一个休息区就不回血、不能选了。
    /// </summary>
    public void ResetRestProgress()
    {
        restHealApplied = false;
        restChoiceMade = false;
        restChoice = 0;
        restHealAmount = 0;
    }

    /// <summary>
    /// 清空本局的地图进度，回到第一区域第一层，并标记地图还没生成。
    /// 调用时机：StartNewRun 开始新一局时、ResetRun 清空本局数据时调用。
    /// 没有参数，也没有返回值。副作用：mapNodes 清空、currentSector 和 currentFloorInSector 回到 1、mapGenerated 变 false、pendingMapNode 和 currentNode 清空。
    /// 为什么要清空 mapNodes 并把 mapGenerated 设为 false：地图是每局随机的，上一局打过的节点不能留到下一局，
    /// 下次进入地图时 MapGenerator 看到没生成过，才会重新生成一张新地图。
    /// 为什么要清空 currentNode：它是上一局进入过的节点，新一局开始后如果不清理，功能行会显示上一局的位置。
    /// </summary>
    public void ResetMapProgress()
    {
        mapNodes.Clear();
        currentSector = 1;
        currentFloorInSector = 1;
        mapGenerated = false;
        pendingMapNode = null;
        currentNode = null;
        // 第 13-5 步：换一局或重置进度时清掉上一场的怪物阵容，下次进入战斗节点重新随机。
        savedBattleEnemyIds.Clear();
        // 第 13-6 步：换一局时清掉事件战斗上下文。
        ClearEventBattleContext();
        // 换一局或重开地图时，休息区的进度标记也要一起清掉，避免沿用上一局的“已回血/已选择”。
        ResetRestProgress();
    }

    /// <summary>
    /// 判断一个节点现在能不能进入。规则是：只能是当前区域、当前这一层的节点，而且这个节点还没进入过。
    /// 调用时机：MapUIController 生成节点按钮时（决定颜色和能不能点）、玩家点击节点时（再次确认）。
    /// 参数 node：要检查的节点。返回值：能进入返回 true，不能进入返回 false。
    /// 为什么只看“当前层”：玩家必须按层数从低到高走，前面打过的层和还没解锁的高层都不能点；
    /// Boss 层虽然不灰化显示，但同样只有在 currentFloorInSector 走到 Boss 层时才能进入。
    /// </summary>
    public bool IsNodeEnterable(MapNode node)
    {
        if (node == null)
        {
            return false;
        }

        if (node.sector != currentSector)
        {
            return false;
        }

        if (node.floorInSector != currentFloorInSector)
        {
            return false;
        }

        if (node.isVisited)
        {
            return false;
        }

        return true;
    }

    /// <summary>
    /// 把指定节点标记为已完成，并推进地图进度。
    /// 调用时机：事件/休息节点点击后立刻调用；战斗节点则在战斗胜利时通过 CompletePendingNode 调用。
    /// 参数 node：刚刚完成的节点。返回值：无。
    /// 副作用：node.isVisited 变 true；普通节点让当前层数加 1；区域 Boss 被击败后区域加 1、层数回到 1（最终 Boss 除外）。
    /// 为什么要检查楼层是否匹配：防止同一个节点被重复结算，导致一次通关跳好几层或者直接跳区域。
    /// 为什么要区分区域 Boss 和最终 Boss：前两个区域的 Boss 打完要进入下一区域第一层；
    /// 第三区域大 Boss 打完这局已经通关，不再有下一区域，把层数加到最大层之后，地图上就不会再留下可进入的节点。
    /// </summary>
    public void CompleteNode(MapNode node)
    {
        if (node == null)
        {
            return;
        }

        if (node.sector != currentSector || node.floorInSector != currentFloorInSector || node.isVisited)
        {
            return;
        }

        node.isVisited = true;

        if (node.type == NodeType.Boss)
        {
            if (currentSector < MapGenerator.TotalSectorCount)
            {
                currentSector++;
                currentFloorInSector = 1;
            }
            else
            {
                // 最终 Boss 已经击败：层数加到当前区域最大层数之后，表示这一局已经走完，不再有可进入的节点。
                currentFloorInSector++;
            }
            return;
        }

        currentFloorInSector++;
    }

    /// <summary>
    /// 完成玩家进入战斗前点选的那个节点，并把 pendingMapNode 清空。
    /// 调用时机：战斗胜利时，由 BattleManager.EnterBattleWin 调用。
    /// 没有参数，也没有返回值。副作用：调用 CompleteNode 推进进度，pendingMapNode 变 null。
    /// 为什么先把 pendingMapNode 存到局部变量再清空：CompleteNode 里会用到这个节点；
    /// 先清空可以保证即使后面哪里再次调用，也不会把同一个节点结算两次。
    /// </summary>
    public void CompletePendingNode()
    {
        if (pendingMapNode == null)
        {
            return;
        }

        MapNode completedNode = pendingMapNode;
        pendingMapNode = null;
        // 第 13-5 步：节点完成后清掉这一场的怪物阵容记录，下一个战斗节点会重新随机。
        savedBattleEnemyIds.Clear();
        CompleteNode(completedNode);
    }

    /// <summary>
    /// 第 13-6 步：清掉“当前是不是事件战斗、哪种事件战斗”的上下文。
    /// 调用时机：点击任意地图节点开始新流程时、开始新一局/重置地图进度时调用。
    /// 没有参数，也没有返回值。副作用：inEventBattle 变 false，eventBattleVariant 变 None。
    /// 为什么单独写一个方法：这个上下文在战斗胜利生成奖励时还要用，不能在 CompletePendingNode 里清，
    /// 所以改由“下一个节点开始前 / 重置进度时”统一清掉最稳妥。
    /// </summary>
    public void ClearEventBattleContext()
    {
        inEventBattle = false;
        eventBattleVariant = EventBattleVariant.None;
    }

    /// <summary>
    /// 物体被销毁时调用。如果销毁的正是当前实例，就把静态引用清空，避免之后访问到已经销毁的对象。
    /// 调用时机：游戏结束或物体被删除时，Unity 自动调用。
    /// 为什么要判断 Instance == this：重复的那个 GameManager 在 Awake 里就被销毁了，它不能把正在使用的实例清空。
    /// </summary>
    void OnDestroy()
    {
        if (Instance == this)
        {
            Instance = null;
        }
    }
}
