using System.Collections.Generic;
using UnityEngine;

// 这个脚本是一场战斗的“总指挥”，负责牌堆、回合流程、怪物列表、buff、召唤物、效果结算和胜负判定。
// 挂在 BattleScene 里一个单独的空物体上，不要挂在玩家或敌人身上。
// 和哪些脚本配合：
//   PlayerStatus（玩家的生命、护盾、算力、带宽、buff）
//   EnemyStatus（怪物的生命、护盾、buff、行动循环和本回合意图；场景里可以有 1 到 3 个）
//   CardData（卡牌数据，出牌时读取 effects）
//   CombatTypes（效果、意图、召唤物等数据结构）
//   GameManager（读取 Deck 组成战斗牌库）
//   BattleUITest 和 EnemyIntentUI（界面，读取这里的状态，并把按钮点击转交给这里）
//   RewardUIController（胜利后打开奖励面板）
//   RewardPool（生成奖池）

/// <summary>
/// 战斗进行到哪一步。同一时间只会处于下面一种状态。
/// 每一步都是完整的阶段，切换进去后做完这一步的事，再进入下一步。
/// </summary>
public enum BattleState
{
    PlayerTurnStart, // 玩家回合开始：清护盾、回满算力、带宽截断后恢复 1 点、结算 buff 和毒、抽牌
    PlayerTurn,      // 玩家出牌阶段：可以点卡打出，或点结束回合
    EnemyTurn,       // 怪物回合：清护盾、结算 buff 和毒、从左到右执行意图
    BattleWin,       // 所有怪物死亡，战斗胜利
    BattleLose       // 玩家生命归零，战斗失败
}

/// <summary>
/// 一场战斗的流程控制。
///
/// 玩家回合的顺序（规则已定，不要随意调换）：
/// 1 清零玩家护盾；2 算力回满，带宽先截断到上限再恢复 1 点；3 结算 buff 和毒；
/// 4 抽牌（首回合 5 张，之后 3 张）；5 出牌；6 回合结束：剩余手牌进弃牌堆、召唤物依次行动、结束效果触发。
///
/// 怪物回合的顺序：1 清零怪物护盾；2 结算怪物身上的 buff 和毒；3 从左到右执行意图。
/// 先手默认是玩家。如果某个效果让怪物先动，就先结算这个效果，再轮到怪物。
/// </summary>
public class BattleManager : MonoBehaviour
{
    [Header("战斗双方")]

    [Tooltip("场景里挂着 PlayerStatus 的玩家物体。")]
    public PlayerStatus player;

    [Tooltip("场景里的所有怪物，从左到右填入。战斗开始时会读取这个列表，怪物死亡后会从列表里移除。最多 3 个。")]
    public List<EnemyStatus> enemies = new List<EnemyStatus>();

    [Header("当前状态")]

    [Tooltip("战斗现在处于哪一步。运行时由状态机自己改，一般不用手动点。")]
    public BattleState currentState;

    [Tooltip("本回合是不是怪物先行动。默认是 false，即玩家先手。只有某个效果明确让怪物先动时才会变成 true。")]
    public bool enemyActsFirstThisRound = false;

    [Tooltip("是否已经经过第一回合。第一回合抽 5 张，之后每回合抽 3 张，靠这个标记区分。")]
    public bool hasFirstTurnStarted = false;

    [Header("牌堆")]

    [Tooltip("兜底的开局牌库。只有 GameManager 的卡组为空时才会使用它，正常一局开始时卡组都会有牌。")]
    public List<CardData> fallbackDeck = new List<CardData>();

    [Tooltip("还没抽到的牌。战斗开始时从 GameManager.Deck 复制一份进来（每张包装成一个 CardInstance）。")]
    public List<CardInstance> drawPile = new List<CardInstance>();

    [Tooltip("玩家现在手里的牌。回合开始时抽进来，打出或结束回合时离开。上限 10 张，是硬性上限。")]
    public List<CardInstance> hand = new List<CardInstance>();

    [Tooltip("已经打出、或回合结束时没打出的牌。抽牌堆不够时，这里的牌会被洗回抽牌堆。")]
    public List<CardInstance> discardPile = new List<CardInstance>();

    [Header("召唤物")]

    [Tooltip("玩家现在的召唤物。上限 3 个，超出时顶掉最早召唤的那一个。")]
    public List<SummonUnit> summons = new List<SummonUnit>();

    [Header("胜利奖励")]

    [Tooltip("程序奖池的程序来源。按区域和战斗类型决定品质后从这里对应品质的池子里抽 3 张不重复的程序。")]
    public List<CardData> allCards = new List<CardData>();

    [Tooltip("硬件奖池的装备来源。每个硬件奖池会从这里随机抽 3 件不重复的装备。")]
    public List<EquipmentData> allEquipments = new List<EquipmentData>();

    [Tooltip("奖励主面板，场景里挂着 RewardUIController 的物体。胜利时打开它。")]
    public RewardUIController rewardUI;

    [Header("战斗内选牌弹窗（第 12-5-2 小步）")]
    [Tooltip("战斗界面的 Canvas，用于打开选牌弹窗。BattleUITest 会在运行时自动填好，一般不用手动拖。")]
    public Canvas battleCanvas;

    [Tooltip("战斗界面使用的中文字体（SIMHEI），选牌弹窗里的文字会用它。BattleUITest 会在运行时自动填好。")]
    public Font chineseFont;

    [Header("第 13 步怪物特殊意图用")]
    [Tooltip("垃圾牌【噪声数据】的卡牌资产（Assets/Data/Cards/Card_Noise.asset）。怪物执行 specialId=noise 的意图时会把它塞进玩家的待抽程序堆。")]
    public CardData noiseCard;

    // ===== 战斗胜利奖励数值（设计者 2026-12-17 确认，不要随便改） =====

    // 普通战斗胜利的信用点范围（含两端）。
    const int NormalBattleCreditMin = 18;
    const int NormalBattleCreditMax = 28;

    // 精英战斗胜利的信用点范围（含两端）。
    const int EliteBattleCreditMin = 40;
    const int EliteBattleCreditMax = 60;

    // 一区、二区 Boss 胜利的信用点范围（含两端）。最终 Boss 直接通关，没有奖励。
    const int BossBattleCreditMin = 80;
    const int BossBattleCreditMax = 110;

    // 二区普通战斗每张程序选项抽到低级程序的权重（总权重 100，其余给中级程序）。
    const int Sector2NormalLowWeight = 80;

    // 三区普通战斗每张程序选项抽到低级程序的权重（总权重 100，其余给中级程序）。
    const int Sector3NormalLowWeight = 40;

    // 手牌上限。规则是硬性上限：任何效果都不能让手牌超过 10 张，超出的牌直接进弃牌堆。
    // 之所以定 10，是因为界面的手牌区一排最多只能放 10 张，超过就排不下了。
    const int MaxHandSize = 10;

    // 召唤物上限。超出时顶掉最早召唤的那一个。
    const int MaxSummonCount = 3;

    // 首回合抽牌数和之后每回合抽牌数。首回合多抽是为了让玩家一开始有足够的选择。
    const int FirstTurnDrawCount = 5;
    const int NormalTurnDrawCount = 3;

    // 每回合开始时恢复的带宽点数。带宽每回合只回这一点，所以它是稀缺资源。
    const int BandwidthRecoveredEachTurn = 1;

    // 每个奖池里有几个可选项，玩家从中三选一。
    const int OptionsPerPool = 3;

    // ===== 战斗类型（用于决定奖励） =====

    /// <summary>
    /// 当前这场战斗的类型，决定信用点范围、程序奖励品质规则和是否给硬件奖励。
    /// 普通战斗、精英战斗、区域 Boss（一区/二区）；最终 Boss 打完直接通关，不走奖励面板。
    /// </summary>
    public enum BattleKind
    {
        Normal, // 普通战斗
        Elite,  // 精英战斗
        Boss    // 区域 Boss（一区、二区）
    }

    /// <summary>
    /// 读取当前这场战斗的类型。优先看玩家进入战斗时记下的地图节点 currentNode；
    /// 如果直接打开 BattleScene 测试（currentNode 为空），按普通战斗处理。
    /// 调用时机：战斗胜利生成奖励时调用。
    /// 返回值：Normal / Elite / Boss。
    /// </summary>
    public BattleKind GetCurrentBattleKind()
    {
        // 第 13-6 步：事件选项触发的战斗，按事件战斗变体判定类型（精英先行动算精英战，其余算普通战）。
        if (GameManager.Instance != null && GameManager.Instance.inEventBattle)
        {
            return GameManager.Instance.eventBattleVariant == EventBattleVariant.EliteFirst ? BattleKind.Elite : BattleKind.Normal;
        }
        if (GameManager.Instance != null && GameManager.Instance.currentNode != null)
        {
            NodeType nodeType = GameManager.Instance.currentNode.type;
            if (nodeType == NodeType.Elite)
            {
                return BattleKind.Elite;
            }
            if (nodeType == NodeType.Boss)
            {
                return BattleKind.Boss;
            }
        }
        return BattleKind.Normal;
    }

    /// <summary>
    /// 读取当前这场战斗应该用哪张背景图（文件名常量，供 BattleUITest 铺背景用）。
    /// 调用时机：BattleUITest.Awake 建战斗背景时调用一次。
    /// 没有参数。返回值：GameBackgrounds 里的背景文件名。副作用：无（只读当前战斗类型和区域）。
    /// </summary>
    public string GetCurrentBattleBackgroundName()
    {
        bool isFinalBoss = GameManager.Instance != null && GameManager.Instance.currentBattleIsFinalBoss;
        return GameBackgrounds.PickBattleBackground(GetCurrentBattleKind(), GetCurrentBattleSector(), isFinalBoss);
    }

    /// <summary>
    /// 读取当前这场战斗所在的区域（1~3）。优先看 currentNode.sector，没有节点时退回 GameManager.currentSector。
    /// 调用时机：生成程序奖励时决定品质规则用。
    /// 返回值：区域编号 1 到 3。
    /// </summary>
    int GetCurrentBattleSector()
    {
        if (GameManager.Instance != null)
        {
            if (GameManager.Instance.currentNode != null)
            {
                return GameManager.Instance.currentNode.sector;
            }
            return GameManager.Instance.currentSector;
        }
        return 1;
    }

    // 测试兜底数值。只有怪物没有配置行动循环时才会用到，正式怪物数据做好后不会再用。
    const int FallbackAttackDamage = 5;
    const int FallbackShieldGain = 5;

    // 下一个召唤物的召唤编号。每召唤一个就加 1，用来决定召唤物之间的先后顺序。
    private int nextSummonOrder = 0;

    // ===== 第 12 步：单场战斗内的持续效果状态（每场战斗开始都会重新开局，所以跟着 BattleManager 走即可） =====

    /// <summary>
    /// 本场战斗累计召唤过的子线程数量（包括已经消失的、被顶掉的）。
    /// 用途：【并发打击】这类“本场战斗你每召唤过一个子线程，伤害 +2”的效果。
    /// 为什么只增不减：规则要求统计“本场全部召唤过”的数量，已消失的也要算。
    /// </summary>
    private int summonedSubthreadCountThisBattle = 0;

    /// <summary>
    /// 本场战斗“每回合开始时获得 N 点护盾”的累计值（可叠加）。
    /// 用途：【护盾结转】这类效果。要在玩家回合开始“清零护盾”之后再加上，否则会被一起清掉。
    /// </summary>
    private int turnStartShieldGainThisBattle = 0;

    /// <summary>
    /// 本场战斗由卡牌效果提供的“每回合多抽 N 张程序”的总数（可叠加）。
    /// 规则：卡牌的这类效果对战斗开始时的首回合首次抽牌无效，所以首回合抽牌不会加这一份。
    /// </summary>
    private int extraDrawPerTurnFromCards = 0;

    /// <summary>
    /// 留给硬件的“每回合多抽 N 张程序”。和卡牌来源分开记，因为规则说硬件的同类效果在首回合也能生效。
    /// 目前硬件还没实装，默认 0；加上 [System.NonSerialized] 是为了不在 Inspector 里占位置。
    /// </summary>
    [System.NonSerialized]
    public int extraDrawPerTurnFromHardware = 0;

    /// <summary>
    /// 本回合“玩家打出的下一张牌算力消耗 -N”的待触发数值（例如【满载编译】）。
    /// 规则：只对玩家主动打出的下一张牌生效，回合结束没打出就作废；可以和“消耗变为 0”同时存在，但“变为 0”优先、不叠加。
    /// </summary>
    private int nextCardComputeDiscountThisTurn = 0;

    /// <summary>
    /// 本回合“玩家打出的下一张牌消耗变为 0”的待触发标记（例如【临时提权】）。
    /// 只要为 true，下一张牌的算力和带宽消耗都按 0 算，并且覆盖上面的减费效果；
    /// 这张牌打出后标记清掉（只生效一次），回合结束也会清掉。
    /// </summary>
    private bool nextCardCostZeroThisTurn = false;

    /// <summary>
    /// 存到下回合开始时再给的算力（例如【批量挂起】的“下回合算力 +1”）。
    /// 为什么要先存起来：打出牌的当回合不能用，要等下一个回合开始时、在算力强制变回上限之后再加，所以可以临时超过上限。
    /// </summary>
    private int pendingDelayedComputeNextTurn = 0;

    /// <summary>
    /// 存到下回合开始时再给的带宽（例如【批量挂起】的“下回合带宽 +1”）。
    /// 结算位置和算力一样，在回合开始强制变化（带宽先截断、再自然恢复）之后加，所以可以临时超过上限。
    /// </summary>
    private int pendingDelayedBandwidthNextTurn = 0;

    /// <summary>
    /// 本回合“每打出一张渗透词条牌获得 N 点护盾”的被动数值（第 12-6-2 小步，【渗透反馈】），0 表示没有。
    /// 为什么只在回合内有效：规则写的是“本回合每打出一张渗透牌获得护盾”，所以回合结束时要清空。
    /// 为什么自身打出时不触发：设置这个数值发生在它自己的效果结算里，而触发检查是在效果结算之前做的，
    /// 顺序天然就保证了自身这一次不会被算进去。
    /// </summary>
    private int exploitShieldPerCardThisTurn = 0;

    // ===== 第 12-6-3 小步：溢出回灌与计数打击 =====

    /// <summary>
    /// 【溢出回灌】的被动是否已在本场战斗中生效。
    /// 规则：本场战斗每累计造成 amount 点玩家伤害，获得 bonusAmount 点算力（触发后扣掉阈值重新累计）。
    /// </summary>
    private bool accumulatedDamageToComputeActive = false;

    /// <summary>
    /// 【溢出回灌】的累计伤害阈值（例如 12）：玩家造成的伤害累计到这个数就触发一次。
    /// </summary>
    private int accumulatedDamageThreshold = 0;

    /// <summary>
    /// 【溢出回灌】每次触发给的算力（例如 1）。
    /// </summary>
    private int accumulatedDamageBonusCompute = 0;

    /// <summary>
    /// 【溢出回灌】当前已经累计了多少点玩家伤害（只算玩家主动打出的伤害，打进护盾也算，不含蠕虫与子线程）。
    /// </summary>
    private int accumulatedPlayerDamage = 0;

    // ===== 第 12-7-2 小步：蠕虫被动监听与源头 =====

    /// <summary>
    /// 【蠕虫监听】的被动数值：本场战斗每当敌人触发一次蠕虫，抽 N 张程序（可叠加）。
    /// </summary>
    private int drawOnPoisonTriggerAmount = 0;

    /// <summary>
    /// 【蠕虫源头】的回血比例（百分比）：每当敌人触发一次蠕虫，玩家回复“该次蠕虫层数 × 这个百分比”的血量，向上取整。
    /// </summary>
    private int healOnPoisonTriggerPercent = 0;

    /// <summary>
    /// 【蠕虫源头】的另一半效果：玩家回合开始时，每个敌人获得 N 层蠕虫（可叠加）。
    /// </summary>
    private int enemiesGainPoisonAtTurnStart = 0;

    // ===== 第 12-8 小步：防火墙类状态 =====

    /// <summary>【镜像回环】的反伤数值：本场战斗敌人每对玩家造成一次伤害，该敌人受到这么多点伤害（每回合段都算，被盾完全吸收也算）。</summary>
    private int reflectDamageThisBattle = 0;

    /// <summary>【白名单】本回合玩家每段受到的伤害减免（只对玩家生效，回合结束清零）。</summary>
    private int incomingDamageReductionThisTurn = 0;

    /// <summary>【全量快照】下回合开始时是否保留全部护盾（优先级高于护盾结转；生效一次后清掉）。</summary>
    private bool keepAllShieldNextTurn = false;

    /// <summary>【护盾泄压】本场战斗玩家每次获得护盾时对随机敌人造成的伤害（每次获得护盾触发一次，不是每点护盾）。</summary>
    private int gainShieldDamagePassiveThisBattle = 0;

    // ===== 第 12-9 小步：多线程类状态 =====

    /// <summary>本场战斗子线程数量上限（初始 3，可被【线程池扩容】等效果提高）。</summary>
    private int maxSummonCountThisBattle = 3;

    /// <summary>【死亡回响】是否本场战斗生效：子线程死亡（含被顶掉）时对随机敌人造成等同其攻击力的伤害。</summary>
    private bool summonDeathDamagePassiveThisBattle = false;

    /// <summary>【按需调度】本场战斗每打出一张牌召唤子线程的参数（攻击 2、生命 3、持续 2 回合，每回合最多 3 次）。</summary>
    private bool summonOnCardPlayedActive = false;
    private int summonOnCardPlayedAttack = 2;
    private int summonOnCardPlayedHealth = 3;
    private int summonOnCardPlayedActions = 2;
    private int summonOnCardPlayedMaxPerTurn = 3;
    /// <summary>【按需调度】本回合已经触发过几次（每回合开始时刷新为 0）。</summary>
    private int summonOnCardPlayedUsedThisTurn = 0;

    /// <summary>
    /// 标记“下一次结算完这张牌后不要触发【按需调度】”。
    /// 为什么需要：规则写明【按需调度】自己打出的这一张不召唤子线程；它结算激活被动后，
    /// TryPlayCardInstance 末尾统一触发被动时要跳过这一次。若不用标记，直接判断卡牌是不是【按需调度】也等价，
    /// 这里用标记兼容以后可能出现的同类牌。
    /// </summary>
    private bool skipNextCardPlayedSummonTrigger = false;

    /// <summary>
    /// 兼容旧界面用的属性。旧的 EnemyIntentUI 只认一个意图，这里返回第一个存活怪物的意图类型。
    /// 调用时机：界面每帧读取一次。
    /// 返回值：第一个怪物本回合第一个意图的类型；没有怪物时返回攻击。
    /// 为什么保留：界面改造完成后会删掉这个属性，现在先保证旧界面能编译、能显示。
    /// </summary>
    public EnemyIntent currentIntent
    {
        get
        {
            if (enemies.Count == 0 || enemies[0].intentsThisTurn.Count == 0)
            {
                return EnemyIntent.Attack;
            }

            return enemies[0].intentsThisTurn[0].intent;
        }
    }

    /// <summary>
    /// 游戏开始时 Unity 自动调用一次。检查引用，准备牌库，然后进入第一回合。
    /// 调用时机：BattleScene 加载后，由 Unity 自动调用。
    /// 为什么先准备牌库再开始回合：回合开始时要抽牌，牌库必须先有牌。
    /// </summary>
    void Start()
    {
        // 玩家在顶栏点“放弃这场游戏”时会设置 showDefeatOnStart，然后切到本场景。
        // 这种情况下不开打、不准备牌库，直接把状态设为失败，让 BattleUITest 显示现有的失败弹窗。
        if (GameManager.Instance != null && GameManager.Instance.showDefeatOnStart)
        {
            GameManager.Instance.showDefeatOnStart = false;
            EnterBattleLose();
            return;
        }

        // 从奖励界面“暂时退出游戏”后点继续游戏回来：showDefeatOnStart 为 false，但 resumePoint 是 Reward。
        // 这种情况也不重新开打，直接恢复之前的奖池并打开奖励界面（由 Start 里下面调用 rewardUI.Show 处理）。
        if (GameManager.Instance != null && GameManager.Instance.resumePoint == ResumePoint.Reward
            && GameManager.Instance.savedRewardPools.Count > 0)
        {
            currentState = BattleState.BattleWin;
            if (rewardUI != null)
            {
                rewardUI.Show(GameManager.Instance.savedRewardPools);
            }
            else
            {
                Debug.LogError("BattleManager 还没接上奖励主面板 rewardUI，无法恢复奖励界面。");
            }
            return;
        }

        if (player == null)
        {
            Debug.LogError("BattleManager 还没接上玩家。请在 Inspector 里拖入挂着 PlayerStatus 的物体。");
            return;
        }

        // 把 GameManager 里跨场景保存的本局生命同步给战斗里的 PlayerStatus，避免每场战斗都从 75 血重新开始。
        // 战斗中暂时退出再继续时，GameManager 里的血量是“进入这场战斗前”的数值，所以会按进战斗前的血量重开这场战斗。
        if (GameManager.Instance != null)
        {
            GameManager.Instance.ApplyRunHealthToPlayer(player);
        }

        // 第 13-5 步：从地图进入战斗节点时，按当前区域 + 战斗类型生成/沿用这一场的怪物阵容，替换场景自带的占位怪。
        PrepareBattleRoster();

        RemoveDeadEnemiesFromList();
        if (enemies.Count == 0)
        {
            Debug.LogError("BattleManager 没有接上任何怪物。请在 Inspector 的 enemies 里拖入怪物。");
            return;
        }

        PrepareDrawPileFromRun();
        // 第 11 步：应用高警戒惩罚（≥20 开局护盾、≥40 永久强化、≥60 生命 +10%、≥80 追加强化、≥100 怪物先行动）。
        // 放在 PrepareDrawPileFromRun 重置单场状态之后、硬件战斗开始效果之前：护盾要在玩家第一回合打之前就有，
        // 怪物先行动要在首个回合之前就跑。
        ApplyHighThreatBattleStartEffects();
        // 第 10-2 小步：战斗开始钩子——应用“战斗开始时”触发的硬件（冲击新星/生命扩容/永久强化/线程加速器/预载孵化仓、20/21 等）。
        // 放在 EnterPlayerTurnStart 之前，符合“战斗开始触发”的时机；此时玩家还没进首个回合，冲击新星直接清怪也按胜利处理。
        ApplyBattleStartHardwareEffects();
        if (currentState == BattleState.BattleWin)
        {
            return;
        }
        // 第 13-6 步：事件精英战斗“精英先行动”——第一回合先跑一次怪物回合，结束后再进入玩家首个回合。
        if (enemyActsFirstThisRound)
        {
            enemyActsFirstThisRound = false;
            EnterEnemyTurn();
            return;
        }
        EnterPlayerTurnStart();
    }

    /// <summary>
    /// 第 13-5 步：按“当前区域 + 战斗类型”生成这一场战斗的怪物编号列表（MonsterDatabase 的 id）。
    /// 调用时机：PrepareBattleRoster 判断进度里还没有保存过阵容时调用；临时冒烟测试也会直接调用检查各区域阵容。
    /// 参数 kind：战斗类型（Normal/Elite/Boss）；参数 sector：所在区域（1~3）。
    /// 返回值：按出场从左到右顺序排好的怪物编号列表。
    /// 规则（设计者 2026-12-17 确认）：
    ///   普通战斗：每个区域有“单体强”和“群聚弱”两套，每场随机抽一套；
    ///     一区：端口哨兵 ｜ 嗅探爬虫×2 + 日志清理者；
    ///     二区：加密守卫 ｜ 蜜罐诱饵×2 + 权限校验器；
    ///     三区：反制程序 ｜ 追踪模块×2 + 入侵检测探针；
    ///   精英：一区看门狗 + 嗅探爬虫×1；二区审计官（战斗中自己召唤蜜罐诱饵）；三区核心加密锁 + 追踪模块×2；
    ///   Boss：一区边界网关；二区索引核心；三区（最终 Boss）中央防火墙核心。
    /// </summary>
    public List<string> BuildBattleEnemyIds(BattleKind kind, int sector)
    {
        List<string> ids = new List<string>();

        if (kind == BattleKind.Boss)
        {
            if (sector >= 3)
            {
                ids.Add("central_firewall_core");
            }
            else if (sector == 2)
            {
                ids.Add("index_core");
            }
            else
            {
                ids.Add("boundary_gateway");
            }
            return ids;
        }

        if (kind == BattleKind.Elite)
        {
            if (sector >= 3)
            {
                // 核心加密锁：素质较差但携带 2 只追踪模块。
                ids.Add("core_crypto_lock");
                ids.Add("tracker_module");
                ids.Add("tracker_module");
            }
            else if (sector == 2)
            {
                // 审计官：初始不带小怪，靠召唤意图往场上加蜜罐诱饵。
                ids.Add("auditor");
            }
            else
            {
                // 看门狗：携带 1 只嗅探爬虫。
                ids.Add("watchdog");
                ids.Add("sniff_crawler");
            }
            return ids;
        }

        // 普通战斗：单体强 / 群聚弱 随机二选一（具体出哪套由每场随机决定）。
        bool singleStrong = Random.Range(0, 2) == 0;
        if (sector <= 1)
        {
            if (singleStrong)
            {
                ids.Add("port_sentinel");
            }
            else
            {
                ids.Add("sniff_crawler");
                ids.Add("sniff_crawler");
                ids.Add("log_cleaner");
            }
        }
        else if (sector == 2)
        {
            if (singleStrong)
            {
                ids.Add("crypto_guard");
            }
            else
            {
                ids.Add("honeypot");
                ids.Add("honeypot");
                ids.Add("permission_checker");
            }
        }
        else
        {
            if (singleStrong)
            {
                ids.Add("counter_program");
            }
            else
            {
                ids.Add("tracker_module");
                ids.Add("tracker_module");
                ids.Add("ids_probe");
            }
        }
        return ids;
    }

    /// <summary>
    /// 第 13-5 步：准备这一场战斗的怪物阵容。
    /// 调用时机：Start 里在检查怪物数量之前调用一次。
    /// 没有参数，也没有返回值。副作用：销毁并清空场景自带的占位怪物，按 GameManager.savedBattleEnemyIds 重新创建怪物加入 enemies。
    /// 什么时候不做替换（保留场景里原本配置的怪）：
    ///   1. GameManager 不存在，或者 currentNode 为空（直接打开 BattleScene 调试/跑冒烟测试）；
    ///   2. currentNode 不是战斗类节点（普通/精英/Boss 以外的节点，例如事件节点）。
    /// 为什么阵容保存在 GameManager：战斗中暂时退出再继续游戏会重新加载 BattleScene，
    /// 如果每次都重新随机，玩家退出再进来会看到完全不同的怪；保存起来后同一场战斗始终是同一份阵容。
    /// </summary>
    void PrepareBattleRoster()
    {
        if (GameManager.Instance == null)
        {
            return;
        }

        // 第 13-6 步：事件选项触发的战斗，当前节点是事件节点，同样需要按事件所在区域生成阵容。
        bool isEventBattle = GameManager.Instance.inEventBattle;
        if (!isEventBattle)
        {
            if (GameManager.Instance.currentNode == null)
            {
                return;
            }
            NodeType nodeType = GameManager.Instance.currentNode.type;
            if (nodeType != NodeType.Battle && nodeType != NodeType.Elite && nodeType != NodeType.Boss)
            {
                return;
            }
        }

        if (GameManager.Instance.savedBattleEnemyIds == null)
        {
            GameManager.Instance.savedBattleEnemyIds = new List<string>();
        }

        // 这份阵容还没生成过：按当前区域 + 战斗类型抽一套并保存。
        if (GameManager.Instance.savedBattleEnemyIds.Count == 0)
        {
            List<string> rosterIds = BuildBattleEnemyIds(GetCurrentBattleKind(), GetCurrentBattleSector());
            GameManager.Instance.savedBattleEnemyIds.AddRange(rosterIds);
            Debug.Log("第 13 步生成战斗阵容：" + string.Join("、", rosterIds.ToArray()));
        }

        // 销毁场景自带的占位怪物（只影响本次加载出来的场景对象），再按保存的阵容创建真正的怪物。
        foreach (EnemyStatus oldEnemy in enemies)
        {
            if (oldEnemy != null)
            {
                oldEnemy.gameObject.SetActive(false);
                Destroy(oldEnemy.gameObject);
            }
        }
        enemies.Clear();

        foreach (string enemyId in GameManager.Instance.savedBattleEnemyIds)
        {
            EnemyStatus created = MonsterDatabase.CreateEnemy(enemyId, transform);
            if (created != null)
            {
                enemies.Add(created);
            }
            else
            {
                Debug.LogWarning("战斗阵容里的怪物编号【" + enemyId + "】在 MonsterDatabase 里找不到，已跳过。");
            }
        }

        // 第 13-6 步：事件战斗的两种特殊处理。
        if (isEventBattle)
        {
            EventBattleVariant variant = GameManager.Instance.eventBattleVariant;
            if (variant == EventBattleVariant.Enhanced)
            {
                // 增强战斗：所有怪物的攻击伤害 +2（不加生命值）。普通循环、狂暴循环、随机循环都要加。
                foreach (EnemyStatus enemy in enemies)
                {
                    AddAttackBonusToEnemy(enemy, 2);
                }
                Debug.Log("事件增强战斗：所有怪物攻击 +2。");
            }
            else if (variant == EventBattleVariant.EliteFirst)
            {
                // 精英先行动：第一回合由怪物先行动（Start 里根据这个标记先跑一次怪物回合）。
                enemyActsFirstThisRound = true;
                Debug.Log("事件精英战斗：怪物先行动。");
            }
        }
    }

    /// <summary>
    /// 第 13-6 步：把一只怪物所有循环（普通/狂暴/随机备用）里的攻击伤害都加上 bonus（增强战斗用）。
    /// 调用时机：PrepareBattleRoster 里处理 Enhanced 事件战斗时调用。
    /// 参数 enemy：目标怪物；参数 bonus：每段攻击增加的伤害。没有返回值。
    /// </summary>
    void AddAttackBonusToEnemy(EnemyStatus enemy, int bonus)
    {
        if (enemy == null || bonus == 0)
        {
            return;
        }
        AddAttackBonusToCycle(enemy.patternCycle, bonus);
        AddAttackBonusToCycle(enemy.enragePatternCycle, bonus);
        AddAttackBonusToCycle(enemy.alternatePatternCycle, bonus);
    }

    /// <summary>
    /// 给一套循环里所有 Attack 行动的伤害加 bonus。
    /// 调用时机：AddAttackBonusToEnemy 里对每套循环调用。
    /// 参数 cycle：行动循环；参数 bonus：增加量。没有返回值。
    /// </summary>
    void AddAttackBonusToCycle(List<EnemyTurnData> cycle, int bonus)
    {
        if (cycle == null)
        {
            return;
        }
        foreach (EnemyTurnData turn in cycle)
        {
            if (turn == null || turn.actions == null)
            {
                continue;
            }
            foreach (EnemyActionData action in turn.actions)
            {
                if (action != null && action.intent == EnemyIntent.Attack)
                {
                    action.amount += bonus;
                }
            }
        }
    }

    /// <summary>
    /// 从 GameManager 读取本局的卡组，复制成战斗开始时的抽牌堆。
    /// 调用时机：战斗开始时，只在 Start 里调用一次。
    /// 没有参数，也没有返回值。副作用：drawPile 被填满，hand 和 discardPile 清空。
    /// 为什么要复制而不是直接用 GameManager 的列表：抽牌会把牌从抽牌堆拿走，如果直接用原列表，卡组就会被抽空。
    /// 为什么卡组为空时用 fallbackDeck：这是安全保护，正常情况下卡组一定有 10 张，只有直接进战斗场景测试时才会空。
    /// </summary>
    void PrepareDrawPileFromRun()
    {
        drawPile.Clear();
        hand.Clear();
        discardPile.Clear();

        // 每场战斗重新开始时，把“单场战斗持续效果”的累计状态全部清零，避免上一场的数值带进来。
        ResetBattlePersistentEffects();

        List<CardData> sourceDeck = null;
        if (GameManager.Instance != null && GameManager.Instance.Deck.Count > 0)
        {
            sourceDeck = GameManager.Instance.Deck;
        }
        else
        {
            Debug.LogWarning("GameManager 的卡组是空的，本场战斗改用 fallbackDeck 兜底。");
            sourceDeck = fallbackDeck;
        }

        foreach (CardData card in sourceDeck)
        {
            if (card != null)
            {
                // 每一张都包成一个 CardInstance，之后战斗里的保留/一次性/计数等状态都记在实例上。
                drawPile.Add(new CardInstance(card));
            }
        }

        // 开局就打乱抽牌堆。卡组的排列是按卡的种类堆在一起的（先 5 张运行指令，再 5 张沙盒隔离），
        // 不打乱的话，第一回合抽到的牌永远是同一种，玩家每局开头都一样。
        // 这一步只在战斗开始时做一次，之后牌库空了的刷新仍然按原来的规则洗牌。
        ShuffleDrawPile();
    }

    /// <summary>
    /// 玩家回合开始。按规则依次做：清护盾、回满算力、带宽截断再恢复、结算 buff 和毒、抽牌，然后进入出牌阶段。
    /// 调用时机：战斗开始时，以及怪物回合结束后，由 Start 或 EnterEnemyTurn 调用。
    /// 没有参数，也没有返回值。会修改玩家护盾、算力、带宽、buff，并把牌从抽牌堆抽进手牌。
    /// 为什么先清护盾再结算其他：护盾是本回合的防御，要先清掉上一回合的，新回合才从零算起。
    /// </summary>
    void EnterPlayerTurnStart()
    {
        currentState = BattleState.PlayerTurnStart;

        // 第 10-2 小步：每场战斗从第 1 个玩家回合开始编号（用于硬件 12 定时注入器“偶数回合”/硬件 2、5“首个回合”）。
        playerTurnNumberThisBattle++;

        // 第 12-9 小步：【按需调度】每回合最多触发次数在回合开始时刷新。
        summonOnCardPlayedUsedThisTurn = 0;

        // 第 10-2 小步：每回合一次类硬件被动在回合开始刷新。
        feedbackCoilUsedThisTurn = false;
        pollingAcceleratorExploitBonusUsedThisTurn = false;
        // 第 10-3 小步：第二批每回合一次类硬件被动在回合开始刷新。
        stateRelayUsedThisTurn = false;
        exploitBladeUsedThisTurn = false;
        debrisRecyclerUsedThisTurn = false;
        shieldStackUsedThisTurn = false;
        twinExecutorUsedThisTurn = false;

        // 第 1 步：清零玩家护盾。保留比例默认为 0，所以会全部清零。
        // 第 12-8 小步：【全量快照】优先级高于护盾结转——本回合若标记了“保留全部护盾”，就不清零并消耗掉这个标记。
        if (keepAllShieldNextTurn)
        {
            keepAllShieldNextTurn = false;
            Debug.Log("【全量快照】生效：本回合保留全部护盾。");
        }
        else
        {
            player.ClearShieldForNewTurn();
        }

        // 第 2 步：算力回满。
        player.CurrentCompute = player.MaxCompute;

        // 带宽先截断到上限，超出的部分直接消失，然后再恢复 1 点。
        // 为什么先截断：规则要求超出上限的带宽不能留到下一回合，否则带宽会一直攒着超过上限。
        player.CurrentBandwidth = Mathf.Min(player.CurrentBandwidth, player.MaxBandwidth);
        // 第 10-3 小步：硬件 9 零带宽补偿器——带宽为 0 时，自然恢复带宽 +1。
        int bandwidthRecovery = BandwidthRecoveredEachTurn + hardwareExtraBandwidthRecoveryPerTurn;
        if (HasHardware(HardwareEffect.ZeroBandwidthCompensator) && player.CurrentBandwidth <= 0 && player.MaxBandwidth > 0)
        {
            bandwidthRecovery += 1;
            Debug.Log("【零带宽补偿器】带宽为 0，自然恢复带宽 +1。");
        }
        player.RestoreBandwidth(bandwidthRecovery);

        // 第 10-2 小步：回合开始硬件钩子（冷启动核心/应急护盾核心/自动注入器/定时注入器）。
        // 时机和卡牌“回合开始额外效果”一致：排在清盾/算力回满/带宽截断恢复之后。
        ApplyTurnStartHardwareEffects();

        // 第 2.5 步：结算“回合开始时额外获得护盾/资源”这类卡牌效果。
        // 为什么放在强制变化（清盾、算力变上限、带宽截断）之后：规则要求这类效果排在强制变化之后结算。
        ApplyTurnStartExtraEffects();

        // 第 12-5-1 小步：回合开始带宽恢复/延迟带宽后可能已经满，检查【满载编译】这类自动入手牌。
        CheckAutoEnterHandWhenBandwidthFull();

        // 第 3 步：结算玩家身上的 buff 和毒，按施加顺序依次触发。
        SettleBuffs(player);

        // 玩家可能在毒伤中死亡，这时要立即判负，不继续后面的流程。
        if (player.IsDead)
        {
            EnterBattleLose();
            return;
        }

        // 第 4 步：抽牌。首回合 5 张，之后每回合 3 张；额外抽牌由 GetTurnDrawCount 统一计算。
        int drawCount = GetTurnDrawCount();
        hasFirstTurnStarted = true;
        DrawCards(drawCount);

        // 这里打印的是回合开始后手牌的真实张数，不是应该抽的数量，方便发现牌库不够的情况。
        Debug.Log("玩家回合开始。护盾已清零，算力已回满，带宽已结算。应抽 " + drawCount + " 张，手里现在有 " + hand.Count + " 张。");
        EnterPlayerTurn();
    }

    /// <summary>
    /// 进入出牌阶段。玩家可以在这一阶段点卡或结束回合。
    /// 调用时机：玩家回合开始流程结束后，由 EnterPlayerTurnStart 调用。
    /// 没有参数，也没有返回值。会修改 currentState，并为每个怪物决定本回合的意图。
    /// 为什么怪物意图在这里才决定：玩家需要在出牌前知道怪物下一步会干什么，才能决定怎么打。
    /// </summary>
    void EnterPlayerTurn()
    {
        currentState = BattleState.PlayerTurn;
        PrepareEnemyIntents();
        AnnounceEnemyIntent();
    }

    /// <summary>
    /// 玩家点“结束回合”按钮时调用。按规则进行玩家回合的结束阶段，然后进入怪物回合。
    /// 调用时机：玩家点结束回合按钮，由 BattleUITest.EndTurn 调用。
    /// 没有参数，也没有返回值。副作用：剩余手牌进弃牌堆、召唤物依次行动，然后进入怪物回合。
    /// 为什么要先检查阶段：只有出牌阶段可以结束回合，避免在别的阶段被误触发。
    /// </summary>
    public void EndPlayerTurn()
    {
        if (currentState != BattleState.PlayerTurn)
        {
            return;
        }

        // 第 12-4-2 小步：回合结束，本回合没打出的“下一张牌减费 / 消耗变为 0”效果作废，不能留到下个回合。
        ClearNextCardCostModifiers();

        // 第 12-6-1 小步：玩家这一回合行动完毕，玩家自己身上的虚弱持续时间减 1（减到 0 移除）。
        // 为什么放在这里：怪物是在它的回合给玩家上虚弱的，放在玩家行动完之后递减，“1 回合虚弱”正好覆盖玩家这一整回合。
        TickWeakenOnPlayer();

        // 第 12-6-2 小步：【渗透反馈】的“本回合每打出一张渗透牌获得护盾”只在本回合有效，回合结束清空。
        exploitShieldPerCardThisTurn = 0;

        // 第 12-8 小步：【白名单】的本回合伤害减免只在本回合有效，回合结束清空。
        incomingDamageReductionThisTurn = 0;

        // 第 6 步：回合结束。剩余手牌先按“是否保留”分流：带保留的留在手里，其余进弃牌堆。
        // 保留规则（第 12 步）：retainUntilPlayed 或 retainOneTurn 为 true 的牌跳过这次弃牌；
        // retainOneTurn 只跳过这一次，跳过之后把标记清掉，下回合结束就会正常弃掉。
        List<CardInstance> keptCards = new List<CardInstance>();
        foreach (CardInstance cardInstance in hand)
        {
            if (cardInstance == null)
            {
                continue;
            }

            if (cardInstance.retainUntilPlayed)
            {
                keptCards.Add(cardInstance);
            }
            else if (cardInstance.retainOneTurn)
            {
                // 保留一回合：这次留下，并清掉标记，下一次回合结束就正常弃掉。
                cardInstance.retainOneTurn = false;
                keptCards.Add(cardInstance);
            }
            else
            {
                // 第 12-6-3 小步：牌离手进弃牌堆时，把它的【计数打击】统计清零（重新抽回手里从 0 开始计）。
                cardInstance.exploitCountInHand = 0;
                discardPile.Add(cardInstance);
            }
        }
        hand.Clear();
        hand.AddRange(keptCards);

        // 召唤物依次行动。
        SummonsActAtTurnEnd();

        // 第 10-3 小步：硬件 14 护盾偏转器——回合结束时若你有至少 10 点护盾，对所有敌方单位造成 3 点伤害；
        // 若场上只剩一个敌方单位，伤害翻倍（6 点）。放在召唤物行动之后，回合结束阶段。
        if (HasHardware(HardwareEffect.ShieldDeflector) && player.CurrentShield >= 10)
        {
            int deflectedDamage = enemies.Count == 1 ? 6 : 3;
            foreach (EnemyStatus enemy in new List<EnemyStatus>(enemies))
            {
                if (enemy != null && !enemy.IsDead)
                {
                    enemy.TakeDamage(deflectedDamage, false);
                }
            }
            Debug.Log("【护盾偏转器】回合结束护盾 ≥10，对所有敌人造成 " + deflectedDamage + " 点伤害。");
            RemoveDeadEnemiesFromList();
        }

        // 召唤物可能把怪物全部打死，这时立即胜利，不再进入怪物回合。
        RemoveDeadEnemiesFromList();
        if (enemies.Count == 0)
        {
            EnterBattleWin();
            return;
        }

        // 先手判断：默认玩家先手。enemyActsFirstThisRound 留给效果系统在需要时设置。
        // 这一版只实现默认先手，所以这里直接进入怪物回合。
        EnterEnemyTurn();
    }

    /// <summary>
    /// 怪物回合。按规则依次做：清护盾、结算 buff 和毒、从左到右执行意图，然后交回玩家回合开始。
    /// 调用时机：玩家结束回合后，由 EndPlayerTurn 调用。
    /// 没有参数，也没有返回值。会修改怪物护盾、怪物 buff，并对玩家造成伤害。
    /// 为什么怪物护盾在回合开始清零：和玩家一样，防御只在自己的回合里有用，不能一直攒着。
    /// </summary>
    void EnterEnemyTurn()
    {
        currentState = BattleState.EnemyTurn;

        // 第 13 步方案 B：每个怪物回合开始时，先把所有怪物的“本回合是否已行动”标记清掉。
        foreach (EnemyStatus enemy in enemies)
        {
            enemy.actedThisTurn = false;
        }

        // 第 1 步：清零每个怪物的护盾。
        foreach (EnemyStatus enemy in enemies)
        {
            enemy.ClearShieldForNewTurn();
        }

        // 第 2 步：结算每个怪物身上的 buff 和毒。毒可能让怪物死亡，所以结算后要移除死掉的怪物。
        // 复制一份再遍历，因为结算过程中列表可能被修改。
        foreach (EnemyStatus enemy in new List<EnemyStatus>(enemies))
        {
            SettleBuffs(enemy);
        }
        RemoveDeadEnemiesFromList();

        if (enemies.Count == 0)
        {
            EnterBattleWin();
            return;
        }

        // 第 3 步：从左到右执行每个怪物的意图。
        // 复制一份再遍历，防止怪物中途死亡被移除时，下标错位。
        List<EnemyStatus> actingEnemies = new List<EnemyStatus>(enemies);
        foreach (EnemyStatus enemy in actingEnemies)
        {
            // 每个怪物行动前都要检查玩家是否还活着，玩家死了立即判负。
            if (player.IsDead)
            {
                EnterBattleLose();
                return;
            }

            ExecuteEnemyIntent(enemy);
        }

        if (player.IsDead)
        {
            EnterBattleLose();
            return;
        }

        // 第 12-6-1 小步：怪物全部行动完毕，怪物身上的虚弱持续时间减 1（减到 0 移除）。
        // 为什么放在怪物行动之后：玩家在出牌阶段给怪物挂的“1 回合虚弱”要覆盖怪物接下来这一次行动。
        TickWeakenOnEnemies();

        // 怪物回合结束，回到玩家回合开始。
        EnterPlayerTurnStart();
    }

    /// <summary>
    /// 执行一个怪物本回合的意图。攻击会打玩家或召唤物，防御会给怪物加护盾，强化会给怪物加 buff。
    /// 调用时机：怪物回合里，按从左到右的顺序依次调用。
    /// 参数 enemy：要执行意图的怪物。
    /// 没有返回值。副作用：可能扣玩家血、扣召唤物血、给怪物加护盾或 buff，并把行动循环向后移一格。
    /// 为什么攻击要先打召唤物：规则是召唤物先挡伤害，溢出的伤害不转给玩家。
    /// </summary>
    void ExecuteEnemyIntent(EnemyStatus enemy)
    {
        EnemyTurnData turn = GetCurrentTurnData(enemy);
        List<EnemyActionData> actions = GetCurrentActions(enemy);

        // 第 12-8 小步：记录当前行动的怪物，供【镜像回环】在 AttackSummonOrPlayer 里反伤。
        currentAttackingEnemy = enemy;

        // 如果行动循环里配置了多条行动，就按顺序逐条执行；没配置时用测试兜底：攻击和防御交替。
        if (actions.Count == 0)
        {
            if (enemy.cycleIndex % 2 == 0)
            {
                // 测试兜底攻击：每层强化让自己的攻击伤害 +1；被虚弱时最终伤害 ×75%。
                int fallbackDamage = FallbackAttackDamage + GetBuffStacks(enemy.buffs, BuffType.Strength);
                fallbackDamage = ApplyWeakenToDamage(fallbackDamage, enemy.buffs);
                AttackSummonOrPlayer(fallbackDamage);
            }
            else
            {
                enemy.GainShield(FallbackShieldGain);
            }

            enemy.cycleIndex++;
            enemy.actedThisTurn = true;
            currentAttackingEnemy = null;
            return;
        }
        foreach (EnemyActionData action in actions)
        {
            if (action == null)
            {
                continue;
            }

            if (action.intent == EnemyIntent.Attack)
            {
                // 每一段伤害都单独选目标：先打最早召唤的召唤物，召唤物没了再打玩家。
                // 溢出的伤害不会转给下一个召唤物，也不会转给玩家。
                // 强化 buff 只给怪物自己的攻击加伤害；召唤物伤害和蠕虫伤害都不受它影响。
                int hitCount = Mathf.Max(1, action.hitCount);
                int damage = action.amount + GetBuffStacks(enemy.buffs, BuffType.Strength);
                // 第 12-6-1 小步：怪物身上有虚弱时，最终伤害 ×75%（先加强化再乘，向上取整）。
                damage = ApplyWeakenToDamage(damage, enemy.buffs);
                for (int hit = 0; hit < hitCount; hit++)
                {
                    AttackSummonOrPlayer(damage);
                }
            }
            else if (action.intent == EnemyIntent.Defend)
            {
                // 第 13 步：Defend 支持队友辅助范围（supportScope）。None=按老规则只给自己加盾；
                // AllAllies=所有存活怪物（含自己）；OtherAllies=除自己外的所有存活怪物。
                ExecuteEnemyDefend(enemy, action);
            }
            else if (action.intent == EnemyIntent.Buff)
            {
                // 强化类意图按配置分派：给自己、给所有/其他友方怪物上正面强化，或者给玩家上负面削弱（只锁定玩家，不对召唤物施放）。
                // amount 填层数（没填时按旧行为给 1 层），durationTurns 填持续回合数，-1 表示不按时间消失（例如蠕虫）。
                ExecuteEnemyBuff(enemy, action);
            }
            else if (action.intent == EnemyIntent.Summon)
            {
                // 第 13 步：召唤小怪（审计官、最终 Boss 用到）。
                ExecuteEnemySummon(enemy, action);
            }
            else
            {
                // 未知意图：按 specialId 分派（蓄力、塞垃圾牌等）。没配或未实现时打警告，不做任何事。
                ExecuteEnemyUnknownAction(enemy, action);
            }
        }

        // 行动循环向后移动一格，下回合就是下一个意图。
        AdvanceEnemyCycle(enemy);
        // 方案 B：记录“本回合已经行动过”，给已行动过的怪物施加限时强化时要补 1 回合。
        enemy.actedThisTurn = true;
        currentAttackingEnemy = null;
    }

    /// <summary>
    /// 第 13 步：推进怪物行动循环一格；如果打完了一整轮，按需触发“循环随机”（在 A/B 两套循环里随机挑下一轮）。
    /// 调用时机：ExecuteEnemyIntent 执行完本回合全部行动后调用一次。
    /// 参数 enemy：刚行动完的怪物。没有返回值。
    /// 说明：循环随机（randomizeCycles）只有两套循环都配置了才生效，可以连续抽到同一套。
    /// </summary>
    void AdvanceEnemyCycle(EnemyStatus enemy)
    {
        List<EnemyTurnData> activeCycle = GetActiveCycleList(enemy);
        int cycleLength = activeCycle != null ? activeCycle.Count : 0;

        enemy.cycleIndex++;
        if (cycleLength > 0 && enemy.cycleIndex >= cycleLength)
        {
            // 一整轮执行完了，从头开始；如果开启循环随机，就在 A/B 两套循环里随机选下一轮。
            enemy.cycleIndex = 0;
            if (enemy.randomizeCycles
                && enemy.patternCycle != null && enemy.patternCycle.Count > 0
                && enemy.alternatePatternCycle != null && enemy.alternatePatternCycle.Count > 0)
            {
                enemy.activeCycleIndex = Random.Range(0, 2);
                Debug.Log("【循环随机】" + (string.IsNullOrEmpty(enemy.enemyName) ? enemy.name : enemy.enemyName)
                    + " 下一轮随机选中 " + (enemy.activeCycleIndex == 0 ? "A" : "B") + " 套循环。");
            }
        }
    }

    /// <summary>
    /// 第 13 步：半血狂暴检查。怪物生命降到上限的一半或以下时，永久切换成狂暴循环（enragePatternCycle），
    /// 循环下标归零从狂暴循环第 1 回合重新开始。
    /// 调用时机：GetCurrentTurnData 每次取回合数据前、PrepareEnemyIntents 算意图前、以及 BattleUITest 每帧同步时调用。
    /// 参数 enemy：要检查的怪物。返回值：这次调用是否刚好触发了狂暴切换（true 表示刚切换）。
    /// 为什么是“半血或以下”：规则原文“生命降到上限的一半以下时”，实现按含等于处理（46 血怪降到 23 就狂暴）。
    /// 为什么切换后把 cycleIndex 归零：狂暴循环是另一套独立循环，从它自己的第 1 回合开始算，玩家才能背得下来。
    /// </summary>
    public bool UpdateEnrageState(EnemyStatus enemy)
    {
        if (enemy == null || enemy.isEnraged || enemy.IsDead)
        {
            return false;
        }
        if (enemy.enragePatternCycle == null || enemy.enragePatternCycle.Count == 0)
        {
            return false;
        }
        if (enemy.MaxHealth <= 0)
        {
            return false;
        }
        // 用“当前生命 × 2 <= 上限”判断，避免整数除法把 23 / 2 截成 11 造成差 1 的偏差。
        if (enemy.CurrentHealth * 2 > enemy.MaxHealth)
        {
            return false;
        }

        enemy.isEnraged = true;
        enemy.cycleIndex = 0;
        Debug.Log("【半血狂暴】" + (string.IsNullOrEmpty(enemy.enemyName) ? enemy.name : enemy.enemyName)
            + " 生命降到一半以下，切换成狂暴循环。");
        return true;
    }

    /// <summary>
    /// 第 13 步：每帧由界面调用，检查所有怪物是否刚触发半血狂暴；有怪物切换时立刻重算本回合意图，
    /// 让玩家打残怪物的那一刻，意图图标就换成狂暴循环的意图，而不是等到下个回合。
    /// 调用时机：BattleUITest.Update 每帧在刷新怪物区域之前调用。
    /// 没有参数，也没有返回值。
    /// </summary>
    public void SyncEnrageAndIntents()
    {
        bool anyChanged = false;
        foreach (EnemyStatus enemy in enemies)
        {
            if (UpdateEnrageState(enemy))
            {
                anyChanged = true;
            }
        }
        if (anyChanged)
        {
            PrepareEnemyIntents();
        }
    }

    /// <summary>
    /// 第 13 步：返回怪物当前生效的那一套行动循环（按优先级：狂暴循环 > 循环随机选中的 B 套 > 普通 A 套）。
    /// 调用时机：GetCurrentTurnData、AdvanceEnemyCycle 里取循环列表时调用。
    /// 参数 enemy：要查询的怪物。返回值：当前生效的循环列表（可能为空列表，但不会返回 null 以外的未初始化对象）。
    /// </summary>
    List<EnemyTurnData> GetActiveCycleList(EnemyStatus enemy)
    {
        if (enemy == null)
        {
            return null;
        }
        if (enemy.isEnraged && enemy.enragePatternCycle != null && enemy.enragePatternCycle.Count > 0)
        {
            return enemy.enragePatternCycle;
        }
        if (enemy.randomizeCycles && enemy.activeCycleIndex == 1
            && enemy.alternatePatternCycle != null && enemy.alternatePatternCycle.Count > 0)
        {
            return enemy.alternatePatternCycle;
        }        if (enemy.patternCycle != null && enemy.patternCycle.Count > 0)
        {
            return enemy.patternCycle;
        }
        if (enemy.randomizeCycles && enemy.alternatePatternCycle != null && enemy.alternatePatternCycle.Count > 0)
        {
            return enemy.alternatePatternCycle;
        }
        return enemy.patternCycle;
    }

    /// <summary>
    /// 执行怪物的 Defend 意图：根据 supportScope 决定给谁加护盾。
    /// 调用时机：ExecuteEnemyIntent 里遇到 enemy.intent == EnemyIntent.Defend 时调用。
    /// 参数 enemy：正在行动的怪物；参数 action：这条防御行动（amount 是护盾量，supportScope 是作用范围）。
    /// 副作用：给目标怪物调用 GainShield（可能有 1 只或多只）。
    /// </summary>
    void ExecuteEnemyDefend(EnemyStatus enemy, EnemyActionData action)
    {
        int shieldAmount = action.amount;
        if (shieldAmount <= 0)
        {
            return;
        }

        if (action.supportScope == EnemySupportScope.None)
        {
            // 老规则：默认给自己加盾。
            enemy.GainShield(shieldAmount);
            return;
        }

        List<EnemyStatus> targets = GetSupportTargets(enemy, action.supportScope);
        foreach (EnemyStatus target in targets)
        {
            target.GainShield(shieldAmount);
        }
        Debug.Log("【" + enemy.name + "】给 " + targets.Count + " 个友方怪物各加 " + shieldAmount + " 点护盾。");
    }

    /// <summary>
    /// 执行怪物的 Buff 意图：支持给自己、给所有/其他友方怪物、给玩家施加 buff。
    /// 调用时机：ExecuteEnemyIntent 里遇到 enemy.intent == EnemyIntent.Buff 时调用。
    /// 参数 enemy：正在行动的怪物；参数 action：这条 buff 行动（buffType/buffTarget/supportScope/durationTurns/amount）。
    /// 方案 B（设计者 2026-12-17 确认）：给怪物施加“有持续时间的强化”时，如果目标本回合已经行动过（actedThisTurn == true），
    /// 就把剩余回合数 +1 再记，保证“持续 N 回合”等于目标接下来 N 个自己的完整行动回合都吃到加成。
    /// </summary>
    void ExecuteEnemyBuff(EnemyStatus enemy, EnemyActionData action)
    {
        // amount 填层数（没填时按旧行为给 1 层）。虚弱没有层数，stacks 固定记 1 只是为了让 buff 条目存在。
        int stacks = action.amount > 0 ? action.amount : 1;
        int turns = action.durationTurns;

        if (action.buffTarget == EnemyActionTarget.Player)
        {
            // 对玩家施放负面效果（蠕虫、虚弱等），只锁定玩家，不会对召唤物施放。
            player.AddBuff(action.buffType, stacks, turns);
            Debug.Log("【" + enemy.name + "】对玩家施加了 " + action.buffType + " " + stacks + " 层（持续 " + turns + " 回合）。");
            return;
        }

        if (action.supportScope == EnemySupportScope.None)
        {
            // 给自己上正面强化。
            ApplyEnemyBuffWithSchemeB(enemy, action.buffType, stacks, turns);
            Debug.Log("【" + enemy.name + "】给自己施加了 " + action.buffType + " " + stacks + " 层，持续 " + turns + " 回合。");
            return;
        }

        // 队友辅助：给所有存活怪物（含自己）或除自己外的所有存活怪物上 buff。
        List<EnemyStatus> targets = GetSupportTargets(enemy, action.supportScope);
        foreach (EnemyStatus target in targets)
        {
            ApplyEnemyBuffWithSchemeB(target, action.buffType, stacks, turns);
        }
        Debug.Log("【" + enemy.name + "】给 " + targets.Count + " 个友方怪物各施加 " + action.buffType + " " + stacks + " 层（持续 " + turns + " 回合）。");
    }

    /// <summary>
    /// 方案 B：给一个怪物施加 buff，如果是“有限持续时间的强化（Strength，turns >= 0）”且目标本回合已经行动过，
    /// 就把 remainingTurns 加 1 再记，抵消它在回合开始时已经被扣掉的那 1 回合。
    /// 调用时机：ExecuteEnemyBuff 给怪物施加 buff 时调用。
    /// 参数 target：目标怪物；type：buff 种类；stacks：层数；turns：持续回合数（-1 表示永久/无持续）。
    /// 说明：蠕虫没有持续时间（turns = -1）不受影响；虚弱由玩家侧施加，怪物只对玩家施加虚弱，不会走这里。
    /// </summary>
    void ApplyEnemyBuffWithSchemeB(EnemyStatus target, BuffType type, int stacks, int turns)
    {
        if (target == null)
        {
            return;
        }
        int finalTurns = turns;
        if (type == BuffType.Strength && turns >= 0 && target.actedThisTurn)
        {
            finalTurns = turns + 1;
        }
        target.AddBuff(type, stacks, finalTurns);
    }

    /// <summary>
    /// 按 supportScope 返回友方辅助的目标列表（只包含存活怪物）。
    /// 调用时机：ExecuteEnemyDefend / ExecuteEnemyBuff 处理队友辅助时调用。
    /// 参数 caster：施放辅助的怪物；参数 scope：AllAllies（含自己）/ OtherAllies（不含自己）。
    /// 返回值：目标列表；None 时返回只含 caster 自己的列表。
    /// </summary>
    List<EnemyStatus> GetSupportTargets(EnemyStatus caster, EnemySupportScope scope)
    {
        List<EnemyStatus> targets = new List<EnemyStatus>();
        if (scope == EnemySupportScope.None)
        {
            if (caster != null && !caster.IsDead)
            {
                targets.Add(caster);
            }
            return targets;
        }

        foreach (EnemyStatus candidate in enemies)
        {
            if (candidate == null || candidate.IsDead)
            {
                continue;
            }
            if (scope == EnemySupportScope.OtherAllies && candidate == caster)
            {
                continue;
            }
            targets.Add(candidate);
        }
        return targets;
    }

    /// <summary>
    /// 执行怪物的 Summon 意图：在场上召唤一只由 summonEnemyId 指定的怪物。
    /// 调用时机：ExecuteEnemyIntent 里遇到 enemy.intent == EnemyIntent.Summon 时调用。
    /// 参数 enemy：正在召唤的怪物；参数 action：召唤行动（summonEnemyId / summonMaxAlive / summonFallbackAllyShield）。
    /// 规则（设计者 2026-12-17）：
    ///   - summonMaxAlive > 0 时，场上同编号存活小怪数量达到上限就不再召唤；
    ///   - 达到上限（或因编号数据不存在无法召唤）时，如果 summonFallbackAllyShield > 0，改为给所有存活友方怪物加对应护盾
    ///     （例如最终 Boss 狂暴后“场上小怪已满时改为给所有友方加护盾 6”）；
    ///   - 召唤出来的怪物会追加到 enemies 列表最右边，界面 RefreshEnemyArea 会自动补上槽位。
    /// </summary>
    void ExecuteEnemySummon(EnemyStatus enemy, EnemyActionData action)
    {
        string summonId = action.summonEnemyId;
        MonsterTemplate template = MonsterDatabase.Get(summonId);
        bool blocked = template == null;

        if (!blocked && action.summonMaxAlive > 0)
        {
            int aliveCount = 0;
            foreach (EnemyStatus candidate in enemies)
            {
                if (candidate != null && !candidate.IsDead && candidate.enemyId == summonId)
                {
                    aliveCount++;
                }
            }
            if (aliveCount >= action.summonMaxAlive)
            {
                blocked = true;
            }
        }

        if (blocked)
        {
            if (action.summonFallbackAllyShield > 0)
            {
                // 场上小怪已满（或数据不存在时的兜底）：改成给所有友方加护盾。
                List<EnemyStatus> allies = GetSupportTargets(enemy, EnemySupportScope.AllAllies);
                foreach (EnemyStatus ally in allies)
                {
                    ally.GainShield(action.summonFallbackAllyShield);
                }
                Debug.Log("【" + enemy.name + "】召唤位置已满，改为给 " + allies.Count + " 个友方怪物各加 " + action.summonFallbackAllyShield + " 点护盾。");
            }
            else
            {
                Debug.Log("【" + enemy.name + "】尝试召唤【" + summonId + "】但没有成功（数据不存在或场上有上限限制）。");
            }
            return;
        }

        // 新召唤出来的怪物挂在和当前敌人列表同一个父物体下（BattleManager 所在物体），方便管理和测试查找。
        EnemyStatus summoned = MonsterDatabase.CreateEnemy(summonId, transform);
        if (summoned == null)
        {
            return;
        }
        summoned.isSummoned = true;
        // 新召唤的怪物本回合已经过去（它从下个怪物回合开始行动），actedThisTurn 记为 true，
        // 这样如果本次召唤后同一回合里又给它加强化（比如别的怪），不会错误地多补 1 回合。
        summoned.actedThisTurn = true;
        enemies.Add(summoned);

        // 给新召唤的怪物立刻算好下回合意图，避免它没轮到行动前界面意图栏是空的。
        summoned.intentsThisTurn = GetIntentsFromCycle(summoned);

        Debug.Log("【" + enemy.name + "】召唤了【" + summoned.enemyName + "】（生命 " + summoned.MaxHealth + "）。");
    }

    /// <summary>
    /// 执行 Unknown 意图：按 specialId 分派特殊效果。
    /// 调用时机：ExecuteEnemyIntent 遇到 EnemyIntent.Unknown（以及其它未单独处理的情况）时调用。
    /// 参数 enemy：正在行动的怪物；参数 action：specialId 决定具体做什么。
    /// 目前支持：
    ///   - "charge"：蓄力——本回合什么都不做，只打一条日志（下回合更强的威力靠意图循环配置实现）；
    ///   - "noise"：往玩家待抽程序堆随机塞入 amount 张【噪声数据】（默认 1 张）。
    /// 其它 specialId 或空值：打印警告，不做任何事（不崩溃）。
    /// </summary>
    void ExecuteEnemyUnknownAction(EnemyStatus enemy, EnemyActionData action)
    {
        if (action.intent == EnemyIntent.Unknown && action.specialId == "charge")
        {
            Debug.Log("【" + enemy.name + "】正在蓄力，本回合什么都不做。");
            return;
        }

        if (action.intent == EnemyIntent.Unknown && action.specialId == "noise")
        {
            int count = action.amount > 0 ? action.amount : 1;
            CardData noise = ResolveNoiseCard();
            if (noise == null)
            {
                Debug.LogWarning("【" + enemy.name + "】想往待抽程序堆塞【噪声数据】，但 BattleManager.noiseCard 没有配置卡牌资产。");
                return;
            }
            for (int i = 0; i < count; i++)
            {
                CardInstance noiseInstance = new CardInstance(noise);
                // 塞进待抽程序堆的随机位置（夹在 0~drawPile.Count 之间），避免每次都固定塞在牌堆顶/底被玩家预判。
                int insertIndex = Random.Range(0, drawPile.Count + 1);
                drawPile.Insert(insertIndex, noiseInstance);
            }
            Debug.Log("【" + enemy.name + "】往玩家的待抽程序堆里塞了 " + count + " 张【噪声数据】。");
            return;
        }

        Debug.LogWarning("未知意图没有对应的效果，specialId = \"" + action.specialId + "\"（" + enemy.name + "）。");
    }

    /// <summary>
    /// 取“噪声数据”卡牌资产：优先用 BattleManager.noiseCard 字段，没配时再从 GameManager.programPool 里找一下，
    /// 都找不到返回 null（调用方已处理，不会崩溃）。
    /// 调用时机：ExecuteEnemyUnknownAction 处理 noise 时调用。
    /// </summary>
    CardData ResolveNoiseCard()
    {
        if (noiseCard != null)
        {
            return noiseCard;
        }
        if (GameManager.Instance != null && GameManager.Instance.programPool != null)
        {
            foreach (CardData card in GameManager.Instance.programPool)
            {
                if (card != null && card.cardName == "噪声数据")
                {
                    return card;
                }
            }
        }
        return null;
    }

    /// <summary>
    /// 取出怪物当前回合配置的行动列表。没有配置行动循环或这一回合没有行动时，返回空列表。
    /// 调用时机：决定意图、执行意图时都会用到。
    /// 参数 enemy：要查询的怪物。
    /// 为什么返回空列表而不是 null：调用方不用每次判空，统一用 Count == 0 判断即可。
    /// </summary>
    List<EnemyActionData> GetCurrentActions(EnemyStatus enemy)
    {
        EnemyTurnData turn = GetCurrentTurnData(enemy);
        if (turn == null || turn.actions == null)
        {
            return new List<EnemyActionData>();
        }

        return turn.actions;
    }

    /// <summary>
    /// 攻击一次：先打最早召唤的召唤物，召唤物没了才打玩家。溢出的伤害直接消失。
    /// 调用时机：怪物每一段攻击时调用。
    /// 参数 damage：这一段的伤害值。
    /// 为什么溢出不转给下一个：规则定的是每段伤害独立结算，溢出的部分就是浪费，不会转给别人。
    /// </summary>
    /// <summary>
    /// 给玩家加护盾的统一入口：先加护盾，再触发【护盾泄压】这类“每次获得护盾”的被动。
    /// 调用时机：卡牌护盾效果、回合开始额外护盾、渗透反馈加盾等所有给玩家加护盾的卡牌效果都走这里。
    /// 参数 amount：护盾值；没有返回值。
    /// 为什么集中在一个方法：规则要求“每次获得护盾触发一次，不是每 1 点护盾触发一次”，
    /// 只要所有加护盾的地方都调这里，就不会漏触发也不会重复触发。
    /// </summary>
    void PlayerGainShield(int amount)
    {
        PlayerGainShield(amount, false);
    }

    /// <summary>
    /// 给玩家加护盾的统一入口，带“是否来自打出程序”的标记（供硬件 8 反馈线圈区分）。
    /// 调用时机：所有给玩家加护盾的卡牌效果和硬件效果都走这里。
    /// 参数 amount：护盾值；参数 fromCardEffect：true 表示这次护盾是“通过打出程序获得的护盾”。
    /// </summary>
    void PlayerGainShield(int amount, bool fromCardEffect)
    {
        int actualAmount = Mathf.Max(0, amount);
        player.GainShield(actualAmount);

        // 第 10-2 小步：硬件 8 反馈线圈——每回合首次通过打出程序获得护盾时，对随机敌人造成等同于该次护盾数值的伤害。
        if (fromCardEffect && actualAmount > 0 && HasHardware(HardwareEffect.FeedbackCoil) && !feedbackCoilUsedThisTurn)
        {
            feedbackCoilUsedThisTurn = true;
            List<EnemyStatus> aliveEnemies = new List<EnemyStatus>();
            foreach (EnemyStatus enemy in enemies)
            {
                if (enemy != null && !enemy.IsDead)
                {
                    aliveEnemies.Add(enemy);
                }
            }
            if (aliveEnemies.Count > 0)
            {
                EnemyStatus randomTarget = aliveEnemies[Random.Range(0, aliveEnemies.Count)];
                randomTarget.TakeDamage(actualAmount);
                Debug.Log("【反馈线圈】首次通过程序获得 " + actualAmount + " 点护盾，对随机敌人【" + randomTarget.name + "】造成 " + actualAmount + " 点伤害。");
                RemoveDeadEnemiesFromList();
            }
        }

        // 第 10-3 小步：硬件 23 护盾叠层器——每回合首次获得 10 点及以上护盾时，额外获得 6 点护盾（每回合限一次）。
        // 为什么直接 player.GainShield 而不递归调 PlayerGainShield：避免额外 6 盾再次触发其他“获得护盾”判定（防套娃）。
        if (actualAmount >= 10 && HasHardware(HardwareEffect.ShieldStack) && !shieldStackUsedThisTurn)
        {
            shieldStackUsedThisTurn = true;
            player.GainShield(6);
            Debug.Log("【护盾叠层器】本回合首次获得 ≥10 护盾，额外获得 6 点护盾。");
        }

        if (gainShieldDamagePassiveThisBattle > 0 && actualAmount > 0)
        {
            List<EnemyStatus> aliveEnemies = new List<EnemyStatus>();
            foreach (EnemyStatus enemy in enemies)
            {
                if (enemy != null && !enemy.IsDead)
                {
                    aliveEnemies.Add(enemy);
                }
            }
            if (aliveEnemies.Count > 0)
            {
                EnemyStatus randomTarget = aliveEnemies[Random.Range(0, aliveEnemies.Count)];
                randomTarget.TakeDamage(gainShieldDamagePassiveThisBattle);
                Debug.Log("【护盾泄压】获得护盾时对随机敌人【" + randomTarget.name + "】造成 " + gainShieldDamagePassiveThisBattle + " 点伤害。");
                RemoveDeadEnemiesFromList();
            }
        }
    }

    void AttackSummonOrPlayer(int damage)
    {
        if (summons.Count > 0)
        {
            // 第 12-9 小步：嘲讽子线程优先被攻击；没有嘲讽子线程时打最早召唤的那个。
            SummonUnit target = PickSummonTargetForAttack();
            target.health -= damage;
            Debug.Log("怪物攻击了子线程【" + target.name + "】，造成 " + damage + " 点伤害。");

            // 子线程生命归零就移除。溢出的伤害不会转给玩家。第 12-9 小步：被击毁也会触发“子线程死亡”效果（死亡回响）。
            if (target.health <= 0)
            {
                summons.Remove(target);
                Debug.Log("子线程【" + target.name + "】被击毁。");
                OnSubthreadDied(target);
            }
            return;
        }

        // 第 12-8 小步：【白名单】只对玩家生效——玩家这一段受到的伤害先减去本回合减免值（最低到 0）。
        int finalDamage = Mathf.Max(0, damage - incomingDamageReductionThisTurn);
        player.TakeDamage(finalDamage);
        Debug.Log("怪物攻击了玩家，造成 " + finalDamage + " 点伤害。");

        // 第 12-8 小步：【镜像回环】反伤——怪物每对玩家造成一次伤害，该怪物受到反伤（被护盾完全吸收也算）。
        if (reflectDamageThisBattle > 0)
        {
            EnemyStatus attacker = currentAttackingEnemy;
            if (attacker != null && enemies.Contains(attacker) && !attacker.IsDead)
            {
                attacker.TakeDamage(reflectDamageThisBattle, false);
                Debug.Log("【镜像回环】反伤【" + attacker.name + "】" + reflectDamageThisBattle + " 点伤害。");
                RemoveDeadEnemiesFromList();
            }
        }
    }

    /// <summary>
    /// 正在攻击玩家的怪物（供【镜像回环】反伤用）。
    /// 为什么用字段：AttackSummonOrPlayer 没有怪物参数，先把当前行动的怪物记在这里；
    /// 每次 ExecuteEnemyIntent 开始前设置、结束后清空。
    /// </summary>
    private EnemyStatus currentAttackingEnemy = null;

    /// <summary>
    /// 选一个被怪物攻击的子线程：有嘲讽子线程时打最早召唤的嘲讽子线程；没有时打最早召唤的子线程。
    /// 调用时机：AttackSummonOrPlayer 里子线程非空时调用。
    /// 返回值：选中的子线程（不为 null）。
    /// </summary>
    SummonUnit PickSummonTargetForAttack()
    {
        SummonUnit earliestTaunt = null;
        SummonUnit earliestAny = null;
        foreach (SummonUnit unit in summons)
        {
            if (unit == null)
            {
                continue;
            }
            if (earliestAny == null || unit.summonOrder < earliestAny.summonOrder)
            {
                earliestAny = unit;
            }
            if (unit.taunt && (earliestTaunt == null || unit.summonOrder < earliestTaunt.summonOrder))
            {
                earliestTaunt = unit;
            }
        }
        return earliestTaunt != null ? earliestTaunt : earliestAny;
    }

    /// <summary>
    /// 给界面上的“打出一张牌”调用。资源够、牌在手里，才会扣费并结算效果。
    /// 调用时机：玩家在界面上点了一张手牌按钮，由 BattleUITest 调用。
    /// 参数 card：要打出的卡牌数据。传入 null 或不在手里的牌会被拒绝。
    /// 返回值 bool：true 表示打出成功，false 表示被拒绝（阶段不对、没有这张牌、或资源不够）。
    /// 副作用：扣算力和带宽，把牌移到弃牌堆，然后按 effects 依次结算。
    /// 为什么先扣资源再结算：资源不够就不能打，先检查、扣除，确认成功后效果才生效。
    /// </summary>
    /// <summary>
    /// 用一张手牌。需要选择单体目标时，targetEnemy 就是玩家点选的那个怪物；不需要目标时传 null。
    /// 调用时机：玩家点手牌按钮或点目标怪物时，由界面调用。这是兼容旧接口（按 CardData 查找手牌）的版本。
    /// 参数 card：要打出的卡。参数 targetEnemy：单体目标，传 null 表示自动选最左边还活着的怪物。
    /// 返回值 bool：true 表示打出成功，false 表示被拒绝。
    /// 为什么保留这个重载：旧代码里还有不少地方传 CardData，统一转成“找手牌里第一张对应实例”再走实例版本。
    /// </summary>
    public bool TryPlayCard(CardData card, EnemyStatus targetEnemy)
    {
        if (currentState != BattleState.PlayerTurn)
        {
            Debug.Log("现在不能出牌。");
            return false;
        }

        if (card == null)
        {
            Debug.Log("没有传入卡牌。");
            return false;
        }

        CardInstance found = null;
        foreach (CardInstance candidate in hand)
        {
            if (candidate != null && candidate.data == card)
            {
                found = candidate;
                break;
            }
        }
        if (found == null)
        {
            Debug.Log("手里没有这张牌。");
            return false;
        }

        return TryPlayCardInstance(found, targetEnemy);
    }

    /// <summary>
    /// 用一张手牌（按“牌实例”指定）。这是第 12 步卡牌实例化后的主入口。
    /// 调用时机：界面点手牌、点目标怪物时调用（直接传 hand 里的那个 CardInstance）。
    /// 参数 cardInstance：要打出的那一张手牌实例。参数 targetEnemy：单体目标，传 null 表示自动选最左边还活着的怪物。
    /// 返回值 bool：true 表示打出成功，false 表示被拒绝。
    /// 副作用：扣算力和带宽；牌从手牌移除——普通牌进弃牌堆，一次性牌直接移出本场战斗；然后按 effects 依次结算。
    /// 为什么用实例而不是 CardData：保留/一次性/计数等状态是记在单张牌上的，同名卡有好几张时不能混。
    /// </summary>
    public bool TryPlayCardInstance(CardInstance cardInstance, EnemyStatus targetEnemy)
    {
        if (currentState != BattleState.PlayerTurn)
        {
            Debug.Log("现在不能出牌。");
            return false;
        }

        if (cardInstance == null || !cardInstance.IsValid())
        {
            Debug.Log("没有传入有效的卡牌实例。");
            return false;
        }

        if (!hand.Contains(cardInstance))
        {
            Debug.Log("手里没有这张牌。");
            return false;
        }

        CardData card = cardInstance.data;

        // 第 13 步：嘲讽规则（方案 A）——场上有带嘲讽的敌人时，需要选单体目标的程序只能以嘲讽敌人为目标。
        // 为什么放在扣资源之前：被拒绝时不扣算力和带宽、不消耗“下一张牌减费/变为 0”，玩家换一个目标就能正常打。
        if (card.targetType == CardTargetType.SingleEnemy && targetEnemy != null
            && HasAliveTauntEnemy() && !targetEnemy.HasTaunt())
        {
            Debug.Log("场上有带嘲讽的敌人，单体程序必须先选择带嘲讽的敌人为目标。");
            return false;
        }

        // 第 12-4-2 小步：真正扣费时按“有效费用”计算——如果有待触发的减费或“消耗变为 0”，就能少花甚至不花资源。
        int effectiveComputeCost = GetEffectiveComputeCost(card);
        int effectiveBandwidthCost = GetEffectiveBandwidthCost(card);
        bool hasEnoughResources = player.TryConsumeResources(effectiveComputeCost, effectiveBandwidthCost);
        if (!hasEnoughResources)
        {
            Debug.Log("资源不足。");
            return false;
        }

        // 玩家主动打出了一张牌，“下一张牌减费 / 消耗变为 0”的待触发效果就用掉了（不管这张牌实际花没花资源）。
        ClearNextCardCostModifiers();

        // 第 10-2 小步：硬件 3 零费回路——每当你打出消耗为 0 的程序时，抽 1 张程序（不限次数）。
        // “消耗为 0”按实际扣费判断：基础 0 费、或打上了减费/变为 0 后实际花 0 都算。
        if (HasHardware(HardwareEffect.ZeroCostLoop) && effectiveComputeCost == 0 && effectiveBandwidthCost == 0)
        {
            DrawCards(1);
            Debug.Log("【零费回路】打出 0 消耗程序，抽 1 张程序。");
        }

        // 第 10-3 小步：硬件 16 渗透增幅刃——战斗中每回合首次打出渗透词条程序时，该牌获得 1 层临时强化（仅这张牌本回合生效）。
        // 为什么用临时字段：只影响这张牌本次结算时每段 +1，不影响之后打出的牌；结算完立刻清零。
        if (HasHardware(HardwareEffect.ExploitBlade) && CardHasTag(card, CardTag.Exploit) && !exploitBladeUsedThisTurn)
        {
            exploitBladeUsedThisTurn = true;
            temporaryCardStrengthBonusThisCard = 1;
            Debug.Log("【渗透增幅刃】本回合首次渗透程序获得 1 层临时强化。");
        }

        // 第 10-2 小步：硬件 10 循环轮询器——每打出 6 张牌抽 1 张（触发后计数清零重新累计）；
        // 每回合首次打出渗透词条程序时，计数额外 +1。
        if (HasHardware(HardwareEffect.PollingAccelerator))
        {
            if (CardHasTag(card, CardTag.Exploit) && !pollingAcceleratorExploitBonusUsedThisTurn)
            {
                pollingAcceleratorExploitBonusUsedThisTurn = true;
                pollingAcceleratorCount++;
                Debug.Log("【循环轮询器】本回合首次打出渗透程序，计数额外 +1（当前 " + pollingAcceleratorCount + "）。");
            }
            pollingAcceleratorCount++;
            if (pollingAcceleratorCount >= 6)
            {
                pollingAcceleratorCount = 0;
                DrawCards(1);
                Debug.Log("【循环轮询器】打出 6 张牌，抽 1 张程序（计数清零）。");
            }
        }

        // 第 12-6-2 小步：【渗透反馈】这类“本回合每打出一张渗透牌获得护盾”的效果。
        // 为什么要放在效果结算之前：放在这里，正在打出的这张牌本身还没结算出“设置被动”的效果，
        // 所以【渗透反馈】自己打出时不会触发这条被动，符合“自身打出时不触发”的规则；
        // 之前已经生效的同类被动会对现在打出的这张牌正常触发。
        if (exploitShieldPerCardThisTurn > 0 && CardHasTag(card, CardTag.Exploit))
        {
            // 第 10-2 小步：渗透反馈的护盾也是“通过打出程序获得护盾”，可触发硬件 8 反馈线圈。
            PlayerGainShield(exploitShieldPerCardThisTurn, true);
            Debug.Log("打出一张渗透程序，获得 " + exploitShieldPerCardThisTurn + " 点护盾。");
        }

        // 第 12-6-3 小步：【计数打击】的统计。在手里拿着【计数打击】这类牌时，玩家每打出 1 张渗透牌（打出本张自己不算），
        // 它身上的 exploitCountInHand 就 +1。为什么放在 hand.Remove(cardInstance) 之前：
        // 这时正在打出的这张牌还在手里，遍历手牌时把 cardInstance 本身排除掉即可，保证“打出本张自己不算”。
        if (CardHasTag(card, CardTag.Exploit))
        {
            foreach (CardInstance handInstance in hand)
            {
                if (handInstance == null || handInstance == cardInstance)
                {
                    continue;
                }
                if (HandCardTracksExploitCount(handInstance))
                {
                    handInstance.exploitCountInHand++;
                }
            }
        }

        hand.Remove(cardInstance);

        // 一次性牌（实例上带的一次性，或卡牌资产自带的一次性）：打出后移出本场战斗，不进弃牌堆。
        bool isOneTime = cardInstance.oneTime || card.oneTime;
        if (!isOneTime)
        {
            discardPile.Add(cardInstance);
        }

        ApplyCardEffects(card, targetEnemy, cardInstance);
        // 第 10-3 小步：渗透增幅刃的临时强化只对这张牌生效一次，结算完清掉。
        temporaryCardStrengthBonusThisCard = 0;

        // 第 10-3 小步：硬件 24 双发执行器——每回合首次打出的程序会额外再打出一次（不消耗算力和带宽；额外这次不算“打出程序”，
        // 不触发“每打出一张牌”类效果、不计数；单体牌目标已死则随机选存活敌人；不消耗下一张牌减费/变为 0）。
        // 放在效果结算之后（原牌已经完整结算完），额外打出的这次直接调 ApplyCardEffects 而不走 TryPlayCardInstance，
        // 从而天然不触发“打出程序”类计数/减费消耗。
        if (HasHardware(HardwareEffect.TwinExecutor) && !twinExecutorUsedThisTurn)
        {
            twinExecutorUsedThisTurn = true;
            EnemyStatus twinTarget = targetEnemy;
            if (card.targetType == CardTargetType.SingleEnemy)
            {
                if (twinTarget == null || twinTarget.IsDead || !enemies.Contains(twinTarget))
                {
                    List<EnemyStatus> aliveEnemies = new List<EnemyStatus>();
                    foreach (EnemyStatus enemy in enemies)
                    {
                        if (enemy != null && !enemy.IsDead)
                        {
                            aliveEnemies.Add(enemy);
                        }
                    }
                    twinTarget = aliveEnemies.Count > 0 ? aliveEnemies[Random.Range(0, aliveEnemies.Count)] : null;
                }
            }
            Debug.Log("【双发执行器】额外再打出一次【" + card.cardName + "】。");
            ApplyCardEffects(card, twinTarget, null);
        }

        // 第 12-6-3 小步：这张牌离开手牌并结算完毕之后，按规则“离手后清零”，下次重新抽回手里从 0 开始计。
        // 为什么放在 ApplyCardEffects 之后：效果结算（例如【计数打击】读取自己的统计次数）发生在结算前，
        // 如果先清零，计数打击会读到自己被清零的 0，打不出伤害。
        if (HandCardTracksExploitCount(cardInstance))
        {
            cardInstance.exploitCountInHand = 0;
        }

        // 第 12-5-1 小步：打完牌后带宽可能因为效果变满，检查【满载编译】这类“带宽满自动入手”的牌。
        CheckAutoEnterHandWhenBandwidthFull();

        // 第 12-9 小步：【按需调度】——本场战斗每打出一张牌（不含【按需调度】自己）召唤 1 个子线程。
        // 为什么放在效果结算之后：本张牌自己打出时不会触发（规则：不包括 53 这张牌自己）；
        // 如果这张牌是【按需调度】，它在上面效果结算里才激活被动，这里再触发的话就会把“自己”算进去，所以排除它。
        if (!IsOnDemandScheduleCard(card) && !skipNextCardPlayedSummonTrigger)
        {
            TriggerSummonOnCardPlayedPassive();
        }
        skipNextCardPlayedSummonTrigger = false;

        // 如果效果导致所有怪物死亡，立即胜利，不再继续。
        RemoveDeadEnemiesFromList();
        if (enemies.Count == 0)
        {
            EnterBattleWin();
        }

        return true;
    }

    /// <summary>
    /// 用一张手牌，自动选最左边的怪物当目标。旧的界面代码还在用这个重载。
    /// 参数 card：要打出的牌。返回值：true 表示打出成功。
    /// </summary>
    public bool TryPlayCard(CardData card)
    {
        return TryPlayCard(card, null);
    }

    /// <summary>
    /// 按顺序结算一张卡的所有效果。
    /// 调用时机：TryPlayCard 扣完资源、牌进入弃牌堆之后调用；【级联执行】免费打出牌时也会调用。
    /// 参数 card：正在打出的卡。参数 targetEnemy：玩家选中的单体目标，null 表示自动选。
    /// 参数 sourceInstance：正在结算的这张牌实例，可为 null（例如测试里只传 CardData）；【计数打击】需要读它身上的统计计数。
    /// 为什么是按列表顺序：卡牌的效果有先后关系，比如先加护盾再造成伤害，和先伤害再加护盾结果不同，所以要按写的顺序来。
    /// </summary>
    void ApplyCardEffects(CardData card, EnemyStatus targetEnemy, CardInstance sourceInstance = null)
    {
        // 第 12-10 小步：所有卡牌都改用 effects 了，旧的 damage / defense 字段与兼容分支已删除。
        // 为什么还要判空并提前返回：数据异常（例如 effects 为 null/空，像【噪声数据】）时不应该报错，直接当作无效果处理。
        if (card.effects == null || card.effects.Count == 0)
        {
            return;
        }

        foreach (CardEffect effect in card.effects)
        {
            ApplySingleEffect(effect, card, targetEnemy, sourceInstance);

            // 目标可能在第一条效果里被打死了，后面的效果就要重新选“最左边还活着的怪物”。
            if (targetEnemy != null && targetEnemy.IsDead)
            {
                targetEnemy = null;
            }
        }
    }

    /// <summary>
    /// 结算一条效果。根据效果种类分派到具体的处理。
    /// 参数 effect：这一条效果的数据。参数 card：所属的卡，用来判断目标类型。参数 targetEnemy：玩家选中的单体目标。
    /// 参数 sourceInstance：这张牌的实例（可为 null），目前只有【计数打击】读取它身上的统计计数。
    /// 为什么用 switch：每种效果的处理完全不同，分开写比混在一起好读。
    /// </summary>
    void ApplySingleEffect(CardEffect effect, CardData card, EnemyStatus targetEnemy, CardInstance sourceInstance = null)
    {
        switch (effect.effectType)
        {
            // ===== 原有 5 种基础效果（第 12-4-1 小步扩展了多段、条件加成和群体伤害） =====

            case CardEffectType.Damage:
                // 单体伤害：支持多段（hitCount）以及条件加成（例如目标有护盾时 +4、【并发打击】按本场召唤过的子线程数 +2）。
                DealMultiHitDamageToTarget(effect, targetEnemy);
                break;

            case CardEffectType.DamageAll:
                // 群体伤害：对每个还活着的敌人各结算一次，每段单独吃条件的加成（例如【集群载荷】对带蠕虫的敌人 +6）。
                DealMultiHitDamageToAll(effect);
                break;

            case CardEffectType.Shield:
                // 护盾永远加给玩家自己，不看目标类型；支持条件加成（例如【隔离沙箱】打出时没护盾就 +4）。
                GainShieldWithBonus(effect);
                break;

            case CardEffectType.Poison:
                ApplyPoisonToEnemies(effect.amount, card.targetType, targetEnemy);
                break;

            case CardEffectType.Draw:
                // 抽牌也是玩家自己的动作。抽牌同样受手牌上限 10 张约束。
                DrawCards(effect.amount);
                break;

            case CardEffectType.Summon:
                SummonUnitFromEffect(effect);
                break;

            // ===== 第 12-4-1 小步：数值类基础效果 =====

            case CardEffectType.ApplyStrength:
                // 给玩家自己施加强化，持续 durationTurns 回合；durationTurns <= 0 时按不消失（-1）处理，防止误写 0 变成立刻消失。
                player.AddBuff(BuffType.Strength, effect.amount, effect.durationTurns > 0 ? effect.durationTurns : -1);
                Debug.Log("玩家获得 " + effect.amount + " 层强化，持续 " + effect.durationTurns + " 回合。");
                break;

            case CardEffectType.GainCompute:
                // 直接加算力，可以临时超过上限（规则允许回合内临时超上限）。
                player.CurrentCompute += effect.amount;
                Debug.Log("获得 " + effect.amount + " 点算力，当前算力 " + player.CurrentCompute + "。");
                break;

            case CardEffectType.GainBandwidth:
                // 直接加带宽，可以临时超过上限（例如【带宽转接】）。
                player.CurrentBandwidth += effect.amount;
                Debug.Log("获得 " + effect.amount + " 点带宽，当前带宽 " + player.CurrentBandwidth + "。");
                break;

            case CardEffectType.IncreaseMaxCompute:
                // 本场战斗算力上限 +amount。为什么当前算力不变：规则写明“不立刻恢复算力”，
                // 只是上限变大，下个回合开始算力回满时才按新上限回。
                player.MaxCompute += effect.amount;
                Debug.Log("本场战斗算力上限 +" + effect.amount + "，当前上限 " + player.MaxCompute + "。");
                break;

            case CardEffectType.TurnStartGainShield:
                // 本场战斗每回合开始时获得 amount 点护盾，可叠加，多个来源加在一起记在 BattleManager 里。
                turnStartShieldGainThisBattle += effect.amount;
                Debug.Log("本场战斗每回合开始额外获得 " + effect.amount + " 点护盾（累计 " + turnStartShieldGainThisBattle + "）。");
                break;

            case CardEffectType.KeepShieldPercent:
                // 回合开始时保留 amount% 的护盾，直接改玩家身上的 shieldKeepRatio，清零时自动按比例计算（向上取整）。
                // 为什么要用 Max：多张保留比例的牌同时存在时，按更高的比例保留，不会越叠越低。
                float newRatio = Mathf.Clamp(effect.amount / 100f, 0f, 1f);
                player.shieldKeepRatio = Mathf.Max(player.shieldKeepRatio, newRatio);
                Debug.Log("本场战斗护盾保留比例变为 " + player.shieldKeepRatio + "。");
                break;

            case CardEffectType.ExtraDrawPerTurn:
                // 本场战斗每回合多抽 amount 张，可叠加。按规则卡牌来源对首回合首次抽牌无效，在 GetTurnDrawCount 里区分。
                extraDrawPerTurnFromCards += effect.amount;
                Debug.Log("本场战斗每回合多抽 " + effect.amount + " 张程序（累计 " + extraDrawPerTurnFromCards + "）。");
                break;

            // ===== 第 12-4-2 小步：减费/免费与延迟资源 =====

            case CardEffectType.NextCardComputeDiscount:
                // 玩家打出的下一张牌算力消耗 -amount（最低 0），和已有的减费叠加。
                // 如果有“消耗变为 0”同时在，按“变为 0”覆盖，这里照常记录也不影响最终结果。
                nextCardComputeDiscountThisTurn += effect.amount;
                Debug.Log("下一张牌算力消耗 -" + effect.amount + "（本回合累计减 " + nextCardComputeDiscountThisTurn + "）。");
                break;

            case CardEffectType.NextCardCostZero:
                // 玩家打出的下一张牌消耗变为 0（算力和带宽都按 0 算），只对下一张生效，不叠加。
                nextCardCostZeroThisTurn = true;
                Debug.Log("下一张牌消耗变为 0。");
                break;

            case CardEffectType.DelayedCompute:
                // 下回合开始时获得 amount 点算力（在回合开始算力强制变上限之后结算，可临时超过上限）。
                pendingDelayedComputeNextTurn += effect.amount;
                Debug.Log("下回合开始时将获得 " + effect.amount + " 点算力（累计 " + pendingDelayedComputeNextTurn + "）。");
                break;

            case CardEffectType.DelayedBandwidth:
                // 下回合开始时获得 amount 点带宽（在回合开始带宽截断并恢复之后结算，可临时超过上限）。
                pendingDelayedBandwidthNextTurn += effect.amount;
                Debug.Log("下回合开始时将获得 " + effect.amount + " 点带宽（累计 " + pendingDelayedBandwidthNextTurn + "）。");
                break;

            // ===== 第 12-5-1 小步：保留一回合与带宽满自动入手 =====

            case CardEffectType.RetainAllHandOneTurn:
                // 【批量挂起】把当前手牌（正在打出的这张已经先从手牌移除，天然不算在内）全部标记为“保留一回合”。
                // 为什么直接改实例标记：保留是单张牌的状态，记在 CardInstance 上，回合结束弃牌时 EndPlayerTurn 会跳过它一次并清掉标记。
                foreach (CardInstance handCard in hand)
                {
                    if (handCard != null)
                    {
                        handCard.retainOneTurn = true;
                    }
                }
                Debug.Log("当前手牌全部保留一回合（共 " + hand.Count + " 张）。");
                break;

            case CardEffectType.AutoEnterHandWhenBandwidthFull:
                // 【满载编译】的额外效果：这是“当这张牌还在待抽/弃置堆、且带宽满时自动入手”的被动监测标记，
                // 打出当回合它已经在手里/刚进弃置堆，真正触发由 CheckAutoEnterHandWhenBandwidthFull 在带宽变化时检查。
                // 这里只需要主动检查一次（例如打完别的牌后带宽刚好满），不用记额外状态。
                CheckAutoEnterHandWhenBandwidthFull();
                break;

            // ===== 第 12-5-2 小步：两个选牌交互效果 =====

            case CardEffectType.DrawFromDrawPileChoice:
                // 【定向寻址】：弹出选牌弹窗，让玩家从待抽程序堆里选一张加入活动程序。
                // 待抽程序堆为空或手牌已满 10 张时无事发生（不打开弹窗）。
                OpenDrawPileChoice();
                break;

            case CardEffectType.RetainChosenHandCard:
                // 【常驻内存】：弹出选牌弹窗，让玩家从当前手牌里选一张，标记为本场战斗保留（直到被打出为止）。
                // 手牌为空时无事发生。
                OpenRetainChosenHandCardChoice();
                break;

            // ===== 第 12-6-1 小步：虚弱（Weaken） =====

            case CardEffectType.WeakenTarget:
            case CardEffectType.Weaken:
                // 给目标敌人施加虚弱（只有持续时间没有层数；最终伤害 ×75%，先算强化再乘 75%）。
                // 单体牌给选中的敌人，全体牌给所有敌人。
                ApplyWeakenToTarget(effect, card.targetType, targetEnemy);
                break;

            // ===== 第 12-6-2 小步：级联执行与渗透反馈 =====

            case CardEffectType.CascadePlayExploit:
                // 【级联执行】：随机免费打出手中 1 张渗透词条牌（不消耗资源、不消耗减费待触发效果）。
                // 被免费打出的牌先移出手牌再结算，所以如果它本身也带级联，只会继续打出手里剩下的渗透牌，不会抽到自己或死循环。
                PlayRandomExploitFromHand(targetEnemy);
                break;

            case CardEffectType.ExploitShieldThisTurn:
                // 【渗透反馈】：设置本回合“每打出一张渗透牌获得 amount 点护盾”的被动（可叠加）。
                // 自身打出时不触发——因为触发检查发生在效果结算之前（见 TryPlayCardInstance 里的顺序）。
                exploitShieldPerCardThisTurn += effect.amount;
                Debug.Log("本回合每打出一张渗透程序获得 " + effect.amount + " 点护盾（累计 " + exploitShieldPerCardThisTurn + "）。");
                break;

            // ===== 第 12-6-3 小步：溢出回灌与计数打击 =====

            case CardEffectType.AccumulatedDamageToCompute:
                // 【溢出回灌】：本场战斗每累计造成 amount 点玩家伤害，获得 bonusAmount 点算力（触发后扣掉阈值重新累计）。
                // amount 是累计伤害阈值，bonusAmount 是每次给的算力。
                accumulatedDamageToComputeActive = true;
                accumulatedDamageThreshold = effect.amount > 0 ? effect.amount : 12;
                accumulatedDamageBonusCompute = effect.bonusAmount > 0 ? effect.bonusAmount : 1;
                Debug.Log("本场战斗每累计造成 " + accumulatedDamageThreshold + " 点伤害获得 " + accumulatedDamageBonusCompute + " 点算力。");
                break;

            case CardEffectType.ExploitCountDamage:
                // 【计数打击】：按“这张牌实例在手中时累计打出的渗透牌数量”造成等量次数的 amount 点伤害。
                // 计数记在 CardInstance.exploitCountInHand 上，打出本张自己不算，随机免费打出的渗透牌也算。
                {
                    int count = sourceInstance != null ? sourceInstance.exploitCountInHand : 0;
                    if (count > 0)
                    {
                        // 复用多段伤害的结算：基础 amount 点（例如 3），段数 = 统计次数；强化对每段都生效（与多段伤害规则一致）。
                        CardEffect countHitEffect = new CardEffect
                        {
                            effectType = CardEffectType.Damage,
                            amount = effect.amount,
                            hitCount = count
                        };
                        DealMultiHitDamageToTarget(countHitEffect, targetEnemy);
                    }
                    else
                    {
                        Debug.Log("【计数打击】统计次数为 0，不造成伤害。");
                    }
                }
                break;

            // ===== 第 12-7-1 小步：蠕虫触发与翻倍 =====

            case CardEffectType.TriggerPoison:
                // 【蠕虫唤醒】【深度唤醒】【全网沦陷】：立即触发目标身上的蠕虫若干次。
                // 规则：每次按当前层数造成伤害（无视护盾，不算伤害来源）；无蠕虫时若 fallbackAmount > 0 改为造成该数值伤害。
                TriggerPoisonByEffect(effect, card.targetType, targetEnemy);
                break;

            case CardEffectType.DoublePoison:
                // 【蠕虫复制】：使目标身上的蠕虫层数翻倍（层数为 0 时无事发生）。单体牌给选中的目标，全体牌给所有敌人。
                DoublePoisonOnTargets(card.targetType, targetEnemy);
                break;

            // ===== 第 12-7-2 小步：蠕虫被动监听与源头 =====

            case CardEffectType.DrawOnPoisonTrigger:
                // 【蠕虫监听】：本场战斗每当敌人触发一次蠕虫，你抽 amount 张程序（可叠加）。
                drawOnPoisonTriggerAmount += effect.amount;
                Debug.Log("本场战斗每当敌人触发蠕虫，抽 " + effect.amount + " 张程序（累计 " + drawOnPoisonTriggerAmount + "）。");
                break;

            case CardEffectType.HealOnPoisonTrigger:
                // 【蠕虫源头】的回血部分：每当敌人触发一次蠕虫，回复“该次蠕虫层数 × amount%”的血量（向上取整）。
                healOnPoisonTriggerPercent += effect.amount;
                Debug.Log("本场战斗每当敌人触发蠕虫，回复该次层数 " + effect.amount + "% 的血量（累计 " + healOnPoisonTriggerPercent + "%）。");
                break;

            case CardEffectType.EnemiesGainPoisonAtTurnStart:
                // 【蠕虫源头】的叠虫部分：玩家回合开始时，每个敌人获得 amount 层蠕虫（可叠加）。
                enemiesGainPoisonAtTurnStart += effect.amount;
                Debug.Log("本场战斗每个敌人在玩家回合开始时获得 " + effect.amount + " 层蠕虫（累计 " + enemiesGainPoisonAtTurnStart + "）。");
                break;

            // ===== 第 12-8 小步：防火墙类 =====

            case CardEffectType.WeakenPoisonedEnemies:
                // 【防线共鸣】：所有拥有蠕虫的敌人获得虚弱，持续时间等于其当前蠕虫层数。
                // 层数为 0 或没有蠕虫的敌人不受影响。
                foreach (EnemyStatus enemy in enemies)
                {
                    if (enemy == null || enemy.IsDead)
                    {
                        continue;
                    }
                    int stacks = GetBuffStacks(enemy.buffs, BuffType.Poison);
                    if (stacks > 0)
                    {
                        enemy.AddBuff(BuffType.Weaken, 1, stacks);
                        Debug.Log("【" + enemy.name + "】有 " + stacks + " 层蠕虫，获得 " + stacks + " 回合虚弱。");
                    }
                }
                break;

            case CardEffectType.DamageEqualToShield:
                // 【护盾过载】：对单体目标造成等同于玩家当前护盾值的伤害（不消耗护盾，算玩家造成的伤害，吃强化/虚弱）。
                // 用 Damage 效果走多段结算，把伤害数值设为当前护盾值。
                DealMultiHitDamageToTarget(new CardEffect
                {
                    effectType = CardEffectType.Damage,
                    amount = Mathf.Max(0, player.CurrentShield),
                    hitCount = 1
                }, targetEnemy);
                Debug.Log("【护盾过载】按当前护盾 " + player.CurrentShield + " 点造成伤害（不消耗护盾）。");
                break;

            case CardEffectType.ShieldReflectBattleLong:
                // 【镜像回环】：本场战斗敌人每对玩家造成一次伤害，该敌人受到 amount 点伤害（多段每段都算，被盾完全吸收也算）。
                reflectDamageThisBattle += effect.amount;
                Debug.Log("本场战斗敌人每对玩家造成一次伤害将反伤 " + effect.amount + " 点（累计 " + reflectDamageThisBattle + "）。");
                break;

            case CardEffectType.IncomingDamageReductionThisTurn:
                // 【白名单】：本回合玩家受到的每段伤害 -amount（最低 0，只对玩家生效，打在子线程上不减免）。
                incomingDamageReductionThisTurn += effect.amount;
                Debug.Log("本回合玩家每段受到的伤害 -" + effect.amount + "（累计减免 " + incomingDamageReductionThisTurn + "）。");
                break;

            case CardEffectType.KeepAllShieldNextTurn:
                // 【全量快照】：下回合开始时保留所有护盾（优先级高于【护盾结转】，不叠加）。
                keepAllShieldNextTurn = true;
                Debug.Log("下回合开始时保留全部护盾。");
                break;

            case CardEffectType.GainShieldRandomDamagePassive:
                // 【护盾泄压】：本场战斗玩家每次获得护盾时，对随机敌方单位造成 amount 点伤害（每次获得护盾触发一次）。
                gainShieldDamagePassiveThisBattle += effect.amount;
                Debug.Log("本场战斗每次获得护盾将对随机敌人造成 " + effect.amount + " 点伤害（累计 " + gainShieldDamagePassiveThisBattle + "）。");
                break;

            // ===== 第 12-9 小步：多线程类 =====

            case CardEffectType.ImmediateSummonAction:
                // 【即时调度】：本回合所有子线程立即各行动一次（不消耗剩余持续回合，不加也不减 actionsLeft）。
                ImmediateSummonActionNow(Mathf.Max(1, effect.amount));
                break;

            case CardEffectType.IncreaseMaxSummonCount:
                // 【线程池扩容】：本场战斗子线程数量上限 +amount（可叠加）。
                maxSummonCountThisBattle += effect.amount;
                Debug.Log("本场战斗子线程上限 +" + effect.amount + "，当前上限 " + maxSummonCountThisBattle + "。");
                break;

            case CardEffectType.SummonDeathDamagePassive:
                // 【死亡回响】：本场战斗子线程死亡（含被顶掉）时，对随机敌人造成等同其攻击力的伤害。
                summonDeathDamagePassiveThisBattle = true;
                Debug.Log("本场战斗子线程死亡时将对随机敌人造成等同其攻击力的伤害。");
                break;

            case CardEffectType.SummonOnCardPlayedPassive:
                // 【按需调度】：本场战斗每打出一张牌（不含本张自己）召唤 1 个子线程；每回合最多触发 maxTriggersPerTurn 次。
                summonOnCardPlayedActive = true;
                summonOnCardPlayedAttack = effect.amount > 0 ? effect.amount : 2;
                summonOnCardPlayedHealth = effect.summonHealth > 0 ? effect.summonHealth : 3;
                summonOnCardPlayedActions = effect.summonActions > 0 ? effect.summonActions : 2;
                summonOnCardPlayedMaxPerTurn = effect.maxTriggersPerTurn > 0 ? effect.maxTriggersPerTurn : 3;
                Debug.Log("本场战斗每打出一张程序召唤一个子线程（攻击 " + summonOnCardPlayedAttack + "，生命 " + summonOnCardPlayedHealth
                    + "，持续 " + summonOnCardPlayedActions + " 回合，每回合最多 " + summonOnCardPlayedMaxPerTurn + " 次）。");
                // 第 12-9 小步修正：【按需调度】自己打出的这一张不触发被动，所以结算完它自己之后不能立刻触发；加一个跳过标记，
                // 在 TryPlayCardInstance 末尾判断：如果是刚打出【按需调度】本身，就不触发这次被动。
                skipNextCardPlayedSummonTrigger = true;
                break;

            default:
                // 第 12-10 小步之后若还有新效果在此追加。
                Debug.LogWarning("遇到了尚未实现的效果种类：" + effect.effectType + "（可能是后续小步要补的）。");
                break;
        }
    }

    // ===== 第 12-4-1 小步新增的伤害/护盾结算辅助方法 =====

    /// <summary>
    /// 计算一条伤害效果在命中某个敌人时的单段伤害：基础 amount + 强化层数 + 满足条件时的 bonusAmount。
    /// 调用时机：DealMultiHitDamageToTarget、DealMultiHitDamageToAll 里，每次造成伤害前调用。
    /// 参数 effect：伤害效果；参数 target：被打的敌人（用于判断“目标有护盾/有蠕虫”这类条件）。
    /// 返回值：这一段的最终伤害值（最少 0）。
    /// 为什么强化要对每段都加：规则写明多段伤害的强化对每段伤害都生效。
    /// </summary>
    int CalculateDamagePerHit(CardEffect effect, EnemyStatus target)
    {
        int damage = effect.amount + GetBuffStacks(player.buffs, BuffType.Strength) + temporaryCardStrengthBonusThisCard;

        // 条件加成：每一段命中同一个目标时都单独判断一次。
        if (effect.bonusCondition == EffectBonusCondition.TargetHasShield && target != null && target.CurrentShield > 0)
        {
            damage += effect.bonusAmount;
        }
        else if (effect.bonusCondition == EffectBonusCondition.TargetHasPoison && target != null
            && GetBuffStacks(target.buffs, BuffType.Poison) > 0)
        {
            damage += effect.bonusAmount;
        }
        else if (effect.bonusCondition == EffectBonusCondition.PerSummonedSubthread)
        {
            // 每召唤过一个子线程加一份 bonusAmount（含已经消失的）。
            damage += bonusAmountFromSummonCount(effect.bonusAmount);
        }

        // 第 12-6-1 小步：玩家自己身上有虚弱时，玩家造成的最终伤害 ×75%（先算强化和条件加成，再乘 75%，向上取整）。
        damage = ApplyWeakenToDamage(damage, player.buffs);

        return Mathf.Max(0, damage);
    }

    /// <summary>
    /// 把“虚弱”效果套用到一段已经算好强化加成的最终伤害上：如果身上有虚弱，就 ×75% 并向上取整。
    /// 调用时机：CalculateDamagePerHit（玩家打敌人）和 ExecuteEnemyIntent（敌人打玩家/子线程）都会调用。
    /// 参数 damage：已经加上强化层数、条件加成后的伤害；参数 buffs：攻击方自己身上的 buff 列表。
    /// 返回值：结算虚弱后的最终伤害（最低 0）。
    /// 为什么先加强化再乘 75%：规则明确“先算强化加成再乘 75%”，所以必须在所有加法做完之后再乘。
    /// 为什么向上取整：项目规则约定所有小数向上取整，保持一致。
    /// </summary>
    int ApplyWeakenToDamage(int damage, List<BuffEntry> buffs)
    {
        if (damage <= 0 || !HasActiveBuff(buffs, BuffType.Weaken))
        {
            return Mathf.Max(0, damage);
        }
        return Mathf.Max(0, Mathf.CeilToInt(damage * 0.75f));
    }

    /// <summary>
    /// 判断某个 buff 列表里是否有某种“还有持续时间”的有效条目。
    /// 调用时机：ApplyWeakenToDamage 判断攻击方是否有虚弱时调用。
    /// 参数 buffs：要检查的列表；参数 type：要找的 buff 种类。
    /// 返回值：存在层数大于 0 的条目就返回 true，否则 false。
    /// </summary>
    bool HasActiveBuff(List<BuffEntry> buffs, BuffType type)
    {
        if (buffs == null)
        {
            return false;
        }
        foreach (BuffEntry buff in buffs)
        {
            if (buff != null && buff.type == type && buff.stacks > 0)
            {
                return true;
            }
        }
        return false;
    }

    /// <summary>
    /// 给目标敌人施加虚弱。单体牌给玩家选中的目标（没选就给最左边活着的），全体牌给所有活着的敌人。
    /// 调用时机：ApplySingleEffect 处理 WeakenTarget / Weaken 效果时调用。
    /// 参数 effect：虚弱效果（durationTurns 为持续回合数）；参数 targetType：卡牌目标类型；参数 preferredTarget：玩家选中的单体目标。
    /// 说明：虚弱没有层数，只有持续时间，所以固定给 1 层（stacks=1 只是为了在界面上显示成一条有效 buff），
    /// 同一张牌给同一个敌人重复施加会按“有持续时间的 buff 各自独立记录”的规则新增一条，不会叠层。
    /// </summary>
    void ApplyWeakenToTarget(CardEffect effect, CardTargetType targetType, EnemyStatus preferredTarget)
    {
        int turns = effect.durationTurns > 0 ? effect.durationTurns : 1;
        if (targetType == CardTargetType.AllEnemies)
        {
            foreach (EnemyStatus enemy in enemies)
            {
                if (enemy != null && !enemy.IsDead)
                {
                    enemy.AddBuff(BuffType.Weaken, 1, turns);
                }
            }
            Debug.Log("所有敌人获得 " + turns + " 回合虚弱。");
        }
        else
        {
            EnemyStatus target = PickSingleTarget(preferredTarget);
            if (target != null)
            {
                target.AddBuff(BuffType.Weaken, 1, turns);
                Debug.Log("敌人【" + target.name + "】获得 " + turns + " 回合虚弱。");
            }
        }
    }

    /// <summary>
    /// 玩家回合结束时，结算玩家自己身上的虚弱持续时间：每条虚弱剩余回合 -1，减到 0 就移除。
    /// 调用时机：EndPlayerTurn 开始时调用。
    /// 为什么放在玩家回合结束而不是回合开始：怪物是在它的回合给玩家上虚弱的，如果玩家回合一开始就递减，
    /// “1 回合虚弱”还没等玩家出牌就消失了；放在玩家行动完之后递减，1 回合虚弱正好覆盖玩家接下来的这一回合。
    /// </summary>
    void TickWeakenOnPlayer()
    {
        TickWeakenDuration(player.buffs, "玩家");
        player.RemoveEmptyBuffs();
    }

    /// <summary>
    /// 怪物回合结束后，结算每个怪物身上的虚弱持续时间：每条虚弱剩余回合 -1，减到 0 就移除。
    /// 调用时机：EnterEnemyTurn 执行完所有怪物意图之后调用。
    /// 为什么放在怪物行动之后：玩家在出牌阶段给怪物挂的“1 回合虚弱”要覆盖怪物接下来这一次行动，
    /// 如果放在怪物回合开始就递减，虚弱还没生效就被清掉了。
    /// </summary>
    void TickWeakenOnEnemies()
    {
        foreach (EnemyStatus enemy in enemies)
        {
            if (enemy == null)
            {
                continue;
            }
            TickWeakenDuration(enemy.buffs, "怪物");
            enemy.RemoveEmptyBuffs();
        }
    }

    /// <summary>
    /// 把一组 buff 里所有虚弱条目的剩余回合数减 1，减到 0 或以下就把层数清零（之后由 RemoveEmptyBuffs 清掉）。
    /// 调用时机：TickWeakenOnPlayer、TickWeakenOnEnemies 调用。
    /// 参数 buffs：要结算的 buff 列表；参数 ownerName：日志里显示是谁身上的。
    /// </summary>
    void TickWeakenDuration(List<BuffEntry> buffs, string ownerName)
    {
        if (buffs == null)
        {
            return;
        }
        foreach (BuffEntry buff in buffs)
        {
            if (buff == null || buff.type != BuffType.Weaken)
            {
                continue;
            }
            if (buff.remainingTurns < 0)
            {
                continue;
            }
            buff.remainingTurns--;
            if (buff.remainingTurns <= 0)
            {
                buff.stacks = 0;
                Debug.Log(ownerName + "身上的虚弱已到期，移除。");
            }
        }
    }

    /// <summary>
    /// 【并发打击】类效果的加成：本场累计召唤过的子线程数 × 每份加成。
    /// 调用时机：CalculateDamagePerHit 处理 PerSummonedSubthread 条件时调用。
    /// 参数 perUnit：每召唤 1 个子线程额外加的伤害。返回值：额外伤害总数。
    /// </summary>
    int bonusAmountFromSummonCount(int perUnit)
    {
        return summonedSubthreadCountThisBattle * perUnit;
    }

    /// <summary>
    /// 单体多段伤害：按 hitCount 段逐段结算，每段独立选目标（如果玩家选的目标中途死了，后面的段自动打最左边活着的）。
    /// 调用时机：ApplySingleEffect 处理 Damage 效果时调用。
    /// 参数 effect：伤害效果；参数 preferredTarget：玩家选中的目标。
    /// 为什么每段都重新选目标：目标的护盾可能在上一段被打掉，也可能目标已经死了，需要重新判断。
    /// </summary>
    void DealMultiHitDamageToTarget(CardEffect effect, EnemyStatus preferredTarget)
    {
        int hitCount = Mathf.Max(1, effect.hitCount);
        for (int hit = 0; hit < hitCount; hit++)
        {
            EnemyStatus target = PickSingleTarget(preferredTarget);
            if (target == null)
            {
                return;
            }

            int damage = CalculateDamagePerHit(effect, target);
            target.TakeDamage(damage);
            // 第 12-6-3 小步：玩家主动造成的伤害记入【溢出回灌】的累计（打进护盾也算，所以直接记本次伤害值）。
            RecordPlayerDamage(damage);
            Debug.Log("对【" + target.name + "】造成 " + damage + " 点伤害（第 " + (hit + 1) + " / " + hitCount + " 段）。");
            RemoveDeadEnemiesFromList();
        }
    }

    /// <summary>
    /// 记录“玩家主动造成的伤害”，用于【溢出回灌】这类“本场战斗每累计造成 N 点玩家伤害”的效果。
    /// 调用时机：玩家卡牌伤害实际结算后调用（多段伤害每段调一次，群体伤害每个敌人每段调一次）。
    /// 参数 damage：本次实际打出的伤害值（即使被护盾吸收也算，所以调用方直接传伤害本身）。
    /// 说明：只统计玩家卡牌造成的伤害，不含蠕虫的持续伤害（走 TakePoisonDamage，不经过这里）和子线程伤害（走 SummonsActAtTurnEnd，也不经过这里）。
    /// 触发规则：累计数达到阈值就获得一次算力并扣掉阈值，如果一次伤害让累计数超过多倍阈值可以连续触发多次。
    /// </summary>
    void RecordPlayerDamage(int damage)
    {
        if (!accumulatedDamageToComputeActive || damage <= 0 || accumulatedDamageThreshold <= 0)
        {
            return;
        }

        accumulatedPlayerDamage += damage;
        while (accumulatedPlayerDamage >= accumulatedDamageThreshold)
        {
            accumulatedPlayerDamage -= accumulatedDamageThreshold;
            player.CurrentCompute += accumulatedDamageBonusCompute;
            Debug.Log("【溢出回灌】累计伤害达到 " + accumulatedDamageThreshold + "，获得 " + accumulatedDamageBonusCompute
                + " 点算力（当前算力 " + player.CurrentCompute + "）。");
        }
    }

    /// <summary>
    /// 群体多段伤害：对每个还活着的敌人各结算 hitCount 段，每段单独判断条件加成。
    /// 调用时机：ApplySingleEffect 处理 DamageAll 效果时调用。
    /// 参数 effect：伤害效果（amount、hitCount、bonusAmount、bonusCondition）。
    /// 为什么遍历副本再结算：敌人可能在中途死亡被移除，用副本可以避免列表被改动时下标出错。
    /// </summary>
    void DealMultiHitDamageToAll(CardEffect effect)
    {
        int hitCount = Mathf.Max(1, effect.hitCount);
        List<EnemyStatus> targets = new List<EnemyStatus>(enemies);
        foreach (EnemyStatus target in targets)
        {
            if (target == null || target.IsDead)
            {
                continue;
            }

            for (int hit = 0; hit < hitCount; hit++)
            {
                if (target.IsDead)
                {
                    break;
                }
                int damage = CalculateDamagePerHit(effect, target);
                target.TakeDamage(damage);
                // 第 12-6-3 小步：玩家主动造成的伤害记入【溢出回灌】的累计。
                RecordPlayerDamage(damage);
                Debug.Log("对所有敌人中的【" + target.name + "】造成 " + damage + " 点伤害（第 " + (hit + 1) + " / " + hitCount + " 段）。");
            }
        }
        RemoveDeadEnemiesFromList();
    }

    /// <summary>
    /// 获得护盾效果：算上条件加成后给玩家加护盾。
    /// 调用时机：ApplySingleEffect 处理 Shield 效果时调用。
    /// 参数 effect：护盾效果（amount、bonusAmount、bonusCondition）。
    /// 说明：目前只处理 SelfHasNoShield 这一种条件（例如【隔离沙箱】：打出时自己没护盾就额外 +4）。
    /// </summary>
    void GainShieldWithBonus(CardEffect effect)
    {
        int shield = effect.amount;
        if (effect.bonusCondition == EffectBonusCondition.SelfHasNoShield && player.CurrentShield <= 0)
        {
            shield += effect.bonusAmount;
        }
        // 第 10-2 小步：护盾效果属于“通过打出程序获得护盾”，触发硬件 8 反馈线圈。
        PlayerGainShield(shield, true);
    }

    /// <summary>
    /// 计算本回合应该抽几张牌：首回合 5 张、之后 3 张，再加上本场战斗的额外抽牌。
    /// 调用时机：EnterPlayerTurnStart 第 4 步抽牌前调用。
    /// 返回值：本回合要抽的总张数。
    /// 为什么卡牌来源的额外抽牌首回合不生效：规则写明【持续预取】对战斗开始时的首次抽牌无效，但硬件同类效果首回合能生效，所以分开累加。
    /// </summary>
    int GetTurnDrawCount()
    {
        int baseDraw = hasFirstTurnStarted ? NormalTurnDrawCount : FirstTurnDrawCount;
        int extra = extraDrawPerTurnFromHardware;
        if (hasFirstTurnStarted)
        {
            // 只有不是首回合时，卡牌提供的额外抽牌才算进来。
            extra += extraDrawPerTurnFromCards;
        }
        return baseDraw + extra;
    }

    /// <summary>
    /// 在玩家回合开始、强制变化（清盾/算力回满/带宽截断恢复）之后，结算卡牌的回合开始额外效果。
    /// 调用时机：EnterPlayerTurnStart 第 2 步之后调用。
    /// 目前只处理“每回合开始时获得 N 点护盾”（TurnStartGainShield）。
    /// 为什么放在清零护盾之后：如果先加护盾再清零，护盾会被清掉，等于白加。
    /// </summary>
    void ApplyTurnStartExtraEffects()
    {
        if (turnStartShieldGainThisBattle > 0)
        {
            PlayerGainShield(turnStartShieldGainThisBattle);
            Debug.Log("回合开始额外获得 " + turnStartShieldGainThisBattle + " 点护盾。");
        }

        // 第 12-4-2 小步：结算“下回合开始时获得 N 点算力/带宽”（例如【批量挂起】）。
        // 为什么放在这里：这里排在“算力强制变回上限、带宽先截断再恢复”之后，直接加当前值就能临时超过上限，符合规则。
        if (pendingDelayedComputeNextTurn > 0)
        {
            player.CurrentCompute += pendingDelayedComputeNextTurn;
            Debug.Log("下回合延迟效果生效：获得 " + pendingDelayedComputeNextTurn + " 点算力。");
            pendingDelayedComputeNextTurn = 0;
        }
        if (pendingDelayedBandwidthNextTurn > 0)
        {
            player.CurrentBandwidth += pendingDelayedBandwidthNextTurn;
            Debug.Log("下回合延迟效果生效：获得 " + pendingDelayedBandwidthNextTurn + " 点带宽。");
            pendingDelayedBandwidthNextTurn = 0;
        }

        // 第 12-7-2 小步：【蠕虫源头】的另一半——玩家回合开始时，每个敌人获得 N 层蠕虫。
        // 为什么放在这里：回合开始强制变化结算完之后，属于“回合开始时触发”的卡牌效果统一在 ApplyTurnStartExtraEffects 处理。
        if (enemiesGainPoisonAtTurnStart > 0)
        {
            foreach (EnemyStatus enemy in enemies)
            {
                if (enemy != null && !enemy.IsDead)
                {
                    enemy.AddBuff(BuffType.Poison, enemiesGainPoisonAtTurnStart);
                }
            }
            Debug.Log("【蠕虫源头】玩家回合开始，每个敌人获得 " + enemiesGainPoisonAtTurnStart + " 层蠕虫。");
        }
    }

    /// <summary>
    /// 把每场战斗里“持续累计”的效果状态全部清零。
    /// 调用时机：PrepareDrawPileFromRun 每次战斗开始装牌堆前调用一次。
    /// 副作用：召唤计数、回合开始护盾、每回合多抽、减费/免费、延迟资源全部归零。
    /// 为什么要单独集中清零：这些字段都在 BattleManager 里随战斗场景一起创建，理论上每场都是新的，
    /// 但集中重置能防止以后做“同一场景反复开打”时残留上一场的数值。
    /// </summary>
    void ResetBattlePersistentEffects()
    {
        summonedSubthreadCountThisBattle = 0;
        turnStartShieldGainThisBattle = 0;
        extraDrawPerTurnFromCards = 0;
        nextCardComputeDiscountThisTurn = 0;
        nextCardCostZeroThisTurn = false;
        pendingDelayedComputeNextTurn = 0;
        pendingDelayedBandwidthNextTurn = 0;
        exploitShieldPerCardThisTurn = 0;
        accumulatedDamageToComputeActive = false;
        accumulatedDamageThreshold = 0;
        accumulatedDamageBonusCompute = 0;
        accumulatedPlayerDamage = 0;
        drawOnPoisonTriggerAmount = 0;
        healOnPoisonTriggerPercent = 0;
        enemiesGainPoisonAtTurnStart = 0;
        reflectDamageThisBattle = 0;
        incomingDamageReductionThisTurn = 0;
        keepAllShieldNextTurn = false;
        gainShieldDamagePassiveThisBattle = 0;
        maxSummonCountThisBattle = 3;
        summonDeathDamagePassiveThisBattle = false;
        summonOnCardPlayedActive = false;
        summonOnCardPlayedAttack = 2;
        summonOnCardPlayedHealth = 3;
        summonOnCardPlayedActions = 2;
        summonOnCardPlayedMaxPerTurn = 3;
        summonOnCardPlayedUsedThisTurn = 0;
        ResetHardwareStateThisBattle();
        hardwareExtraBandwidthRecoveryPerTurn = 0;
        hardwareSubthreadAttackBonus = 0;
    }

    // ===== 第 10 步 10-2 小步：硬件系统（第一批 12 件） =====

    /// <summary>玩家当前已装备的硬件列表（运行时从 GameManager.Hardwares 复制一份）。</summary>
    private List<EquipmentData> equippedHardwares = new List<EquipmentData>();

    /// <summary>本场战斗是否已经触发过硬件 3 零费回路（注释占位：它不限次数，不需要计数）。</summary>

    /// <summary>硬件 8 反馈线圈：本回合是否已经通过打出程序获得过护盾（每回合首次触发一次，回合开始重置）。</summary>
    private bool feedbackCoilUsedThisTurn = false;

    /// <summary>硬件 10 循环轮询器：已打出牌计数（每 6 张抽 1 张，触发后清零）。</summary>
    private int pollingAcceleratorCount = 0;

    /// <summary>硬件 10 循环轮询器：本回合是否已经因为“首次打出渗透词条程序”额外 +1 计数（每回合限一次）。</summary>
    private bool pollingAcceleratorExploitBonusUsedThisTurn = false;

    /// <summary>当前战斗是第几个玩家回合（从 1 开始）。用于硬件 12 定时注入器“偶数回合开始时”。</summary>
    private int playerTurnNumberThisBattle = 0;

    /// <summary>硬件 13 预载孵化仓：进入战斗时已经召唤过子线程。</summary>
    private bool hatchPodSummonedThisBattle = false;

    // ===== 第 10 步 10-3 小步：硬件系统（第二批） =====

    /// <summary>硬件 15 状态中继器：本回合是否已经触发过（每回合最多 1 次，回合开始重置）。</summary>
    private bool stateRelayUsedThisTurn = false;

    /// <summary>硬件 16 渗透增幅刃：本回合是否已经触发过（每回合首次渗透牌，回合开始重置）。</summary>
    private bool exploitBladeUsedThisTurn = false;

    /// <summary>硬件 16 渗透增幅刃：本张牌结算时临时额外的强化层数（仅对该牌这一次结算生效）。</summary>
    private int temporaryCardStrengthBonusThisCard = 0;

    /// <summary>硬件 17 残骸回收器：本回合是否已经触发过（每回合最多 1 次，回合开始重置）。</summary>
    private bool debrisRecyclerUsedThisTurn = false;

    /// <summary>硬件 23 护盾叠层器：本回合是否已经触发过（每回合首次 ≥10 护盾，回合开始重置）。</summary>
    private bool shieldStackUsedThisTurn = false;

    /// <summary>硬件 24 双发执行器：本回合是否已经触发过（每回合首次打出的程序，回合开始重置）。</summary>
    private bool twinExecutorUsedThisTurn = false;

    /// <summary>硬件 19 热备核心：本次结算是否正在用热备复活中（防止 EnterBattleLose 递归）。</summary>
    private bool hotStandbyReviving = false;

    /// <summary>
    /// 第 10-3 小步：敌人死亡统一钩子（从 enemies 移除它之后调用）。
    /// 触发：硬件 15 状态中继器（转移负面效果）、硬件 17 残骸回收器（非玩家伤害死亡 +1 带宽）。
    /// 参数 dead：刚死亡的敌人（已不在 enemies 列表里）。
    /// </summary>
    void OnEnemyDied(EnemyStatus dead)
    {
        if (dead == null)
        {
            return;
        }

        // 硬件 17 残骸回收器：敌人因非玩家伤害死亡（蠕虫、子线程）→ 获得 1 点带宽，每回合最多 1 次。
        if (!dead.lastDamageWasPlayer && HasHardware(HardwareEffect.DebrisRecycler) && !debrisRecyclerUsedThisTurn)
        {
            debrisRecyclerUsedThisTurn = true;
            player.CurrentBandwidth += 1;
            Debug.Log("【残骸回收器】敌人因非玩家伤害死亡，获得 1 点带宽。");
        }

        // 硬件 15 状态中继器：死亡时若带有未结束的负面效果（蠕虫、虚弱）→ 全部转移给随机一个存活敌人，每回合最多 1 次。
        if (HasHardware(HardwareEffect.StateRelay) && !stateRelayUsedThisTurn)
        {
            int poisonStacks = GetBuffStacks(dead.buffs, BuffType.Poison);
            int weakenTurns = 0;
            if (dead.buffs != null)
            {
                foreach (BuffEntry buff in dead.buffs)
                {
                    if (buff != null && buff.type == BuffType.Weaken && buff.stacks > 0 && buff.remainingTurns > weakenTurns)
                    {
                        weakenTurns = buff.remainingTurns;
                    }
                }
            }
            if (poisonStacks > 0 || weakenTurns > 0)
            {
                List<EnemyStatus> aliveEnemies = new List<EnemyStatus>();
                foreach (EnemyStatus enemy in enemies)
                {
                    if (enemy != null && !enemy.IsDead)
                    {
                        aliveEnemies.Add(enemy);
                    }
                }
                if (aliveEnemies.Count > 0)
                {
                    stateRelayUsedThisTurn = true;
                    EnemyStatus receiver = aliveEnemies[Random.Range(0, aliveEnemies.Count)];
                    if (poisonStacks > 0)
                    {
                        receiver.AddBuff(BuffType.Poison, poisonStacks);
                    }
                    if (weakenTurns > 0)
                    {
                        receiver.AddBuff(BuffType.Weaken, 1, weakenTurns);
                    }
                    Debug.Log("【状态中继器】把【" + dead.name + "】的负面效果转移到【" + receiver.name + "】。");
                }
            }
        }
    }

    /// <summary>
    /// 重置硬件相关的每场战斗状态（由 ResetBattlePersistentEffects 调用）。
    /// 调用时机：每场战斗开始装牌堆前。
    /// </summary>
    void ResetHardwareStateThisBattle()
    {
        equippedHardwares = new List<EquipmentData>();
        if (GameManager.Instance != null && GameManager.Instance.Hardwares != null)
        {
            foreach (EquipmentData equipment in GameManager.Instance.Hardwares)
            {
                if (equipment != null)
                {
                    equippedHardwares.Add(equipment);
                }
            }
        }
        feedbackCoilUsedThisTurn = false;
        pollingAcceleratorCount = 0;
        pollingAcceleratorExploitBonusUsedThisTurn = false;
        playerTurnNumberThisBattle = 0;
        hatchPodSummonedThisBattle = false;
        stateRelayUsedThisTurn = false;
        exploitBladeUsedThisTurn = false;
        temporaryCardStrengthBonusThisCard = 0;
        debrisRecyclerUsedThisTurn = false;
        shieldStackUsedThisTurn = false;
        twinExecutorUsedThisTurn = false;
        hotStandbyReviving = false;
    }

    /// <summary>
    /// 判断玩家当前是否装备了指定效果类型的硬件。
    /// 调用时机：BattleManager 各硬件钩子里判断。
    /// 参数 effectType：硬件效果类型；返回值：装备了返回 true。
    /// </summary>
    bool HasHardware(HardwareEffect effectType)
    {
        for (int i = 0; i < equippedHardwares.Count; i++)
        {
            if (equippedHardwares[i] != null && equippedHardwares[i].effectType == effectType)
            {
                return true;
            }
        }
        return false;
    }

    /// <summary>
    /// 战斗开始时（Start 里）应用所有“战斗开始时”触发的硬件效果，以及需要把生命周期延长到整场战斗的硬件效果。
    /// 调用时机：Start 里 PrepareDrawPileFromRun 之后、EnterPlayerTurnStart 之前调用。
    /// 说明（10-2 第一批）：1 冲击新星、6 生命扩容核心、11 永久强化核心、20 算力扩容核心、21 带宽增益器（20/21 留下 10-3，这里接口预留）。
    /// </summary>
    void ApplyBattleStartHardwareEffects()
    {
        // 20 算力扩容核心：算力上限 +1。
        if (HasHardware(HardwareEffect.ComputeCore))
        {
            player.MaxCompute += 1;
            Debug.Log("【算力扩容核心】算力上限 +1。");
        }
        // 21 带宽增益器：每回合自然恢复的带宽 +1（用一个字段记录，回合开始恢复时加上）。
        if (HasHardware(HardwareEffect.BandwidthAmplifier))
        {
            hardwareExtraBandwidthRecoveryPerTurn = 1;
            Debug.Log("【带宽增益器】每回合自然恢复带宽 +1。");
        }
        // 1 冲击新星：战斗开始时对所有敌方单位造成 4 点伤害（无视？规则就是造成 4 点普通伤害，走 TakeDamage 吃护盾）。
        if (HasHardware(HardwareEffect.ImpactNova))
        {
            foreach (EnemyStatus enemy in new List<EnemyStatus>(enemies))
            {
                if (enemy != null && !enemy.IsDead)
                {
                    enemy.TakeDamage(4);
                }
            }
            Debug.Log("【冲击新星】战斗开始对所有敌人造成 4 点伤害。");
            RemoveDeadEnemiesFromList();
            if (enemies.Count == 0)
            {
                EnterBattleWin();
                return;
            }
        }
        // 6 生命扩容核心：生命上限 +10 且当前生命 +10（写回 GameManager 的本局数据，因为这是整局生命上限的变化）。
        if (HasHardware(HardwareEffect.LifeCore))
        {
            if (GameManager.Instance != null)
            {
                GameManager.Instance.IncreaseMaxHealth(10);
                GameManager.Instance.ApplyRunHealthToPlayer(player);
            }
            else
            {
                player.MaxHealth += 10;
                player.CurrentHealth = Mathf.Min(player.MaxHealth, player.CurrentHealth + 10);
            }
            Debug.Log("【生命扩容核心】生命上限 +10。");
        }
        // 11 永久强化核心：战斗开始时获得 1 层持续时间无限的强化（可叠加层数，所以 turns 用 -1 永久）。
        if (HasHardware(HardwareEffect.PermanentBoostCore))
        {
            player.AddBuff(BuffType.Strength, 1, -1);
            Debug.Log("【永久强化核心】获得 1 层永久强化。");
        }
        // 7 线程加速器：子线程攻击 +1 → 通过一个字段在召唤子线程时加。
        if (HasHardware(HardwareEffect.ThreadBooster))
        {
            hardwareSubthreadAttackBonus = 1;
            Debug.Log("【线程加速器】子线程攻击力 +1。");
        }
        // 13 预载孵化仓：进入战斗时立即召唤一个 6/8/3 子线程（第一回合结束时就会行动）。
        if (HasHardware(HardwareEffect.HatchPod) && !hatchPodSummonedThisBattle)
        {
            hatchPodSummonedThisBattle = true;
            SummonSubthreadByStats(6, 8, 3, false);
            Debug.Log("【预载孵化仓】进入战斗立即召唤一个 6/8/3 子线程。");
        }
    }

    /// <summary>硬件 21 带宽增益器：每回合自然恢复带宽额外加多少。</summary>
    private int hardwareExtraBandwidthRecoveryPerTurn = 0;

    /// <summary>硬件 7 线程加速器：子线程攻击力额外加多少。</summary>
    private int hardwareSubthreadAttackBonus = 0;

    /// <summary>
    /// 玩家回合开始时触发的硬件效果，在回合开始强制变化（清盾/算力回满/带宽截断恢复）之后、结算卡牌退火效果之前调用。
    /// 调用时机：EnterPlayerTurnStart 第 2 步之后（ApplyTurnStartExtraEffects 之前）。
    /// 说明（10-2 第一批）：2 冷启动核心（首个回合+1 算力）、4 自动注入器（随机敌人 +1 蠕虫）、5 应急护盾核心（首个回合 +10 护盾，在清盾后）、12 定时注入器（偶数回合给一次性蠕虫注入）。
    /// </summary>
    void ApplyTurnStartHardwareEffects()
    {
        // 第 7 步：2 冷启动核心：玩家首个回合开始时回复 1 点算力（可超上限）。
        if (playerTurnNumberThisBattle == 1 && HasHardware(HardwareEffect.ColdBootCore))
        {
            player.CurrentCompute += 1;
            Debug.Log("【冷启动核心】首个回合开始回复 1 点算力。");
        }
        // 5 应急护盾核心：进入战斗后，玩家首个回合开始时获得 10 点护盾（在清零护盾之后加）。
        if (playerTurnNumberThisBattle == 1 && HasHardware(HardwareEffect.EmergencyShield))
        {
            player.GainShield(10);
            Debug.Log("【应急护盾核心】首个回合开始获得 10 点护盾。");
        }
        // 4 自动注入器：玩家回合开始时对随机一位敌方单位施加 1 层蠕虫。
        if (HasHardware(HardwareEffect.AutoInjector))
        {
            List<EnemyStatus> aliveEnemies = new List<EnemyStatus>();
            foreach (EnemyStatus enemy in enemies)
            {
                if (enemy != null && !enemy.IsDead)
                {
                    aliveEnemies.Add(enemy);
                }
            }
            if (aliveEnemies.Count > 0)
            {
                EnemyStatus randomTarget = aliveEnemies[Random.Range(0, aliveEnemies.Count)];
                randomTarget.AddBuff(BuffType.Poison, 1);
                Debug.Log("【自动注入器】对随机敌人【" + randomTarget.name + "】施加 1 层蠕虫。");
            }
        }
        // 12 定时注入器：玩家在偶数回合开始时获得一张【一次性】的【蠕虫注入】临时版本到手里。
        if (playerTurnNumberThisBattle > 0 && playerTurnNumberThisBattle % 2 == 0 && HasHardware(HardwareEffect.TimedInjector))
        {
            CardData wormInjectCard = FindHardwareGrantCard("Card_35_WormInjection");
            if (wormInjectCard != null)
            {
                if (hand.Count < MaxHandSize)
                {
                    CardInstance tempInstance = new CardInstance(wormInjectCard);
                    tempInstance.oneTime = true;
                    hand.Add(tempInstance);
                    Debug.Log("【定时注入器】偶数回合开始获得一张一次性【蠕虫注入】。");
                }
                else
                {
                    Debug.Log("活动程序已满，【定时注入器】给的【蠕虫注入】直接进入弃置程序堆。");
                    CardInstance tempInstance = new CardInstance(wormInjectCard);
                    tempInstance.oneTime = true;
                    discardPile.Add(tempInstance);
                }
            }
        }
    }

    /// <summary>
    /// 通过资产名从 GameManager.programPool 里找一张卡牌资产（硬件 12 定时注入器要用到【蠕虫注入】的临时版本）。
    /// 为什么从 programPool 找：程序池里包含所有可获取程序，含【蠕虫注入】；这样不用给 BattleManager 额外拖引用。
    /// </summary>
    CardData FindHardwareGrantCard(string assetName)
    {
        if (GameManager.Instance == null || GameManager.Instance.programPool == null)
        {
            return null;
        }
        foreach (CardData card in GameManager.Instance.programPool)
        {
            if (card != null && card.name == assetName)
            {
                return card;
            }
        }
        return null;
    }

    /// <summary>
    /// 计算一张牌在当前状态下实际要花多少算力。
    /// 调用时机：玩家点牌/点目标判断资源够不够（BattleUITest）、TryPlayCardInstance 真正扣费时调用。
    /// 参数 card：要检查的卡牌数据。
    /// 返回值：实际算力消耗（最低 0）。如果当前有“下一张牌消耗变为 0”的待触发效果，直接返回 0；
    /// 否则返回“基础算力 - 待触发的算力减免”，最低为 0。
    /// 为什么要把这套算法集中在这里：界面显示“能不能点”和实际扣费必须用同一套规则，否则会出现按钮亮着却打不出、或按钮灰着其实能打。
    /// </summary>
    public int GetEffectiveComputeCost(CardData card)
    {
        if (card == null)
        {
            return 0;
        }
        if (nextCardCostZeroThisTurn)
        {
            return 0;
        }
        return Mathf.Max(0, card.computeCost - nextCardComputeDiscountThisTurn);
    }

    /// <summary>
    /// 计算一张牌在当前状态下实际要花多少带宽。
    /// 调用时机：和 GetEffectiveComputeCost 一样，界面判断和实际扣费共用。
    /// 参数 card：要检查的卡牌数据。返回值：实际带宽消耗（最低 0）。
    /// 说明：目前只有“下一张牌消耗变为 0”会影响带宽消耗；算力减免只减算力，不会减带宽。
    /// </summary>
    public int GetEffectiveBandwidthCost(CardData card)
    {
        if (card == null)
        {
            return 0;
        }
        if (nextCardCostZeroThisTurn)
        {
            return 0;
        }
        return Mathf.Max(0, card.bandwidthCost);
    }

    /// <summary>
    /// 玩家打出一张牌后，把“下一张牌减费 / 变为 0”这类一次性待触发效果清掉。
    /// 调用时机：TryPlayCardInstance 扣完资源后调用一次；EndPlayerTurn 回合结束时也会调用（没打出的牌不能把效果留到下回合）。
    /// 说明：随机免费打出的牌（后续 12-6 的【级联执行】）不应该调用这里，因为规则要求那种牌不消耗待触发效果。
    /// </summary>
    void ClearNextCardCostModifiers()
    {
        nextCardComputeDiscountThisTurn = 0;
        nextCardCostZeroThisTurn = false;
    }

    /// <summary>
    /// 打开【定向寻址】的选牌弹窗：从待抽程序堆里选一张加入活动程序。
    /// 调用时机：ApplySingleEffect 处理 DrawFromDrawPileChoice 效果时调用。
    /// 规则：待抽程序堆为空、手牌已满 10 张、或拿不到 Canvas 时不打开弹窗，无事发生。
    /// 注意：规则原文说“待抽程序堆为空时打出后无事发生”，手牌满 10 张同样放不进去，所以一并跳过。
    /// 为什么弹窗按牌名合并同名程序：待抽堆里同名程序可能有好几张，它们效果完全一样，选哪一个都一样。
    /// 回调里按“第一个同名实例”从待抽堆移到手牌，并保持原顺序；手牌满了就不再放（双重保险）。
    /// </summary>
    void OpenDrawPileChoice()
    {
        if (drawPile.Count == 0 || hand.Count >= MaxHandSize)
        {
            Debug.Log("待抽程序堆为空或活动程序已满，【定向寻址】无事发生。");
            return;
        }

        Canvas canvas = GetBattleCanvas();
        if (canvas == null)
        {
            Debug.LogWarning("找不到战斗 Canvas，无法打开选牌弹窗。");
            return;
        }

        // 整理候选列表（同名合并需要数量，这里用一个临时结构记名字和数量）。
        List<CardData> candidates = new List<CardData>();
        List<int> counts = new List<int>();
        foreach (CardInstance instance in drawPile)
        {
            if (instance == null || !instance.IsValid())
            {
                continue;
            }
            int foundIndex = -1;
            for (int i = 0; i < candidates.Count; i++)
            {
                if (candidates[i] == instance.data)
                {
                    foundIndex = i;
                    break;
                }
            }
            if (foundIndex >= 0)
            {
                counts[foundIndex]++;
            }
            else
            {
                candidates.Add(instance.data);
                counts.Add(1);
            }
        }

        BattleCardChoicePopupController.Open(canvas, chineseFont, "选择要加入手牌的程序", "从待抽程序堆里选一张加入活动程序。",
            candidates,
            delegate(CardData pickedCard)
            {
                if (pickedCard == null)
                {
                    return;
                }
                // 从待抽堆找到第一张同名的牌移进手牌；手牌已满时按规则直接进弃牌堆（但正常不会满，因为打开前检查过）。
                for (int i = 0; i < drawPile.Count; i++)
                {
                    CardInstance candidate = drawPile[i];
                    if (candidate != null && candidate.IsValid() && candidate.data == pickedCard)
                    {
                        drawPile.RemoveAt(i);
                        if (hand.Count < MaxHandSize)
                        {
                            hand.Add(candidate);
                            Debug.Log("从待抽程序堆获得了【" + CardTextBuilder.GetDisplayName(pickedCard) + "】。");
                        }
                        else
                        {
                            discardPile.Add(candidate);
                            Debug.Log("活动程序已满，获得的【" + CardTextBuilder.GetDisplayName(pickedCard) + "】直接进入弃置程序堆。");
                        }
                        break;
                    }
                }
            },
            null, false);
    }

    /// <summary>
    /// 打开【常驻内存】的选牌弹窗：从当前手牌里选一张，标记为本场战斗保留（直到被打出为止）。
    /// 调用时机：ApplySingleEffect 处理 RetainChosenHandCard 效果时调用。
    /// 规则：手牌为空时不打开弹窗，无事发生。
    /// 回调里给选中的牌实例设置 retainUntilPlayed = true，回合结束弃牌时会被跳过。
    /// </summary>
    void OpenRetainChosenHandCardChoice()
    {
        if (hand.Count == 0)
        {
            Debug.Log("活动程序为空，【常驻内存】无事发生。");
            return;
        }

        Canvas canvas = GetBattleCanvas();
        if (canvas == null)
        {
            Debug.LogWarning("找不到战斗 Canvas，无法打开选牌弹窗。");
            return;
        }

        // 候选列表：当前手牌（同名合并）。
        List<CardData> candidates = new List<CardData>();
        List<int> counts = new List<int>();
        foreach (CardInstance instance in hand)
        {
            if (instance == null || !instance.IsValid())
            {
                continue;
            }
            int foundIndex = -1;
            for (int i = 0; i < candidates.Count; i++)
            {
                if (candidates[i] == instance.data)
                {
                    foundIndex = i;
                    break;
                }
            }
            if (foundIndex >= 0)
            {
                counts[foundIndex]++;
            }
            else
            {
                candidates.Add(instance.data);
                counts.Add(1);
            }
        }

        BattleCardChoicePopupController.Open(canvas, chineseFont, "选择要常驻的程序", "选一张手牌，使其本场战斗保留（直到被打出为止）。",
            candidates,
            delegate(CardData pickedCard)
            {
                if (pickedCard == null)
                {
                    return;
                }
                // 找第一张还没被标记过、且同名的牌，给它加上“本场战斗保留”标记。
                for (int i = 0; i < hand.Count; i++)
                {
                    CardInstance candidate = hand[i];
                    if (candidate != null && candidate.IsValid() && candidate.data == pickedCard && !candidate.retainUntilPlayed)
                    {
                        candidate.retainUntilPlayed = true;
                        Debug.Log("【" + CardTextBuilder.GetDisplayName(pickedCard) + "】获得本场战斗保留。");
                        break;
                    }
                }
            },
            null, false);
    }

    /// <summary>
    /// 取当前战斗的 Canvas，给选牌弹窗当父物体。优先用 Inspector 拖入的 battleCanvas；没有就自己找一个。
    /// 调用时机：OpenDrawPileChoice、OpenRetainChosenHandCardChoice 调用。
    /// 返回值：场景里的 Canvas；找不到返回 null。
    /// </summary>
    Canvas GetBattleCanvas()
    {
        if (battleCanvas != null)
        {
            return battleCanvas;
        }
        battleCanvas = FindObjectOfType<Canvas>();
        return battleCanvas;
    }

    /// <summary>
    /// 判断一张手牌实例是不是“在手中时统计打出的渗透牌数量”的牌（例如【计数打击】）。
    /// 调用时机：TryPlayCardInstance 里维护 exploitCountInHand、以及卡面动态文字显示当前计数时调用。
    /// 参数 instance：牌实例。返回值：这张牌带 ExploitCountDamage 效果就返回 true，否则 false。
    /// </summary>
    bool HandCardTracksExploitCount(CardInstance instance)
    {
        if (instance == null || !instance.IsValid() || instance.data.effects == null)
        {
            return false;
        }
        foreach (CardEffect effect in instance.data.effects)
        {
            if (effect != null && effect.effectType == CardEffectType.ExploitCountDamage)
            {
                return true;
            }
        }
        return false;
    }

    /// <summary>
    /// 判断一张牌是不是【按需调度】（带 SummonOnCardPlayedPassive 效果）。
    /// 调用时机：TryPlayCardInstance 判断要不要把这张牌排除在“每打出一张牌召唤子线程”之外时调用。
    /// 返回值：是【按需调度】返回 true。
    /// </summary>
    bool IsOnDemandScheduleCard(CardData card)
    {
        if (card == null || card.effects == null)
        {
            return false;
        }
        foreach (CardEffect effect in card.effects)
        {
            if (effect != null && effect.effectType == CardEffectType.SummonOnCardPlayedPassive)
            {
                return true;
            }
        }
        return false;
    }

    /// <summary>
    /// 判断一张卡牌是否带有指定词条（例如判断是不是渗透牌）。
    /// 调用时机：【渗透反馈】的“打出一张渗透牌”检查、【计数打击】统计等需要看词条的地方。
    /// 参数 card：卡牌数据；参数 tag：要找的词条。返回值：带这个词条返回 true，否则 false。
    /// 说明：双词条牌（例如 Exploit+Firewall 的【穿透协议】）只要包含 Exploit 就算渗透牌。
    /// </summary>
    bool CardHasTag(CardData card, CardTag tag)
    {
        if (card == null || card.tags == null)
        {
            return false;
        }
        for (int i = 0; i < card.tags.Count; i++)
        {
            if (card.tags[i] == tag)
            {
                return true;
            }
        }
        return false;
    }

    /// <summary>
    /// 【级联执行】的后续效果：从手牌里随机抽一张“渗透词条”的牌，免费打出一次。
    /// 调用时机：ApplySingleEffect 处理 CascadePlayExploit 效果时调用（它前面通常还有一条造成 6 点伤害的效果）。
    /// 规则：
    ///   - 不消耗算力和带宽；
    ///   - 不消耗“下一张牌减费 / 消耗变为 0”这类待触发效果（所以这里不调用 ClearNextCardCostModifiers）；
    ///   - 需要选目标时用同一目标；目标已经死了就随机选一个存活敌人；
    ///   - 手牌里没有其他渗透牌时什么都不做（前面已经造成了 6 点伤害）；
    ///   - 被免费打出的牌先移出手牌再结算，所以它本身如果也带【级联执行】可以继续连锁，但不会抽到自己，连锁次数最多等于手牌里渗透牌的张数。
    /// 为什么不直接调 TryPlayCardInstance：它会扣资源、扣待触发减费、还会把牌放回弃牌堆，
    /// 不符合“免费、不算玩家主动打出”的规则，所以这里单独走一条免费打出的结算通道。
    /// </summary>
    void PlayRandomExploitFromHand(EnemyStatus preferredTarget)
    {
        // 收集手牌里带 Exploit 词条的牌（排除空数据）。
        List<CardInstance> exploitCandidates = new List<CardInstance>();
        foreach (CardInstance instance in hand)
        {
            if (instance != null && instance.IsValid() && CardHasTag(instance.data, CardTag.Exploit))
            {
                exploitCandidates.Add(instance);
            }
        }

        if (exploitCandidates.Count == 0)
        {
            Debug.Log("手牌里没有其他渗透程序，【级联执行】只结算前面的伤害。");
            return;
        }

        // 随机挑一张。
        CardInstance chosen = exploitCandidates[Random.Range(0, exploitCandidates.Count)];

        // 第 12-6-3 小步：随机免费打出的渗透牌同样算“打出一张渗透牌”，给手里其他【计数打击】类牌计数 +1，
        // 然后被选中的这张离手，自身计数清零（规则：随机免费打出的渗透牌也算，打出本张自己不算）。
        foreach (CardInstance handInstance in hand)
        {
            if (handInstance == null || handInstance == chosen)
            {
                continue;
            }
            if (HandCardTracksExploitCount(handInstance))
            {
                handInstance.exploitCountInHand++;
            }
        }
        if (HandCardTracksExploitCount(chosen))
        {
            chosen.exploitCountInHand = 0;
        }
        hand.Remove(chosen);

        // 被免费打出的牌按正常打出处理：普通牌进弃牌堆，一次性牌移出本场战斗。
        bool isOneTime = chosen.oneTime || chosen.data.oneTime;
        if (!isOneTime)
        {
            discardPile.Add(chosen);
        }

        // 需要选目标时：优先用原目标；原目标已经死了或没了，就随机选一个存活敌人。
        CardData chosenCard = chosen.data;
        EnemyStatus chosenTarget = null;
        if (chosenCard.targetType == CardTargetType.SingleEnemy)
        {
            if (preferredTarget != null && enemies.Contains(preferredTarget) && !preferredTarget.IsDead)
            {
                chosenTarget = preferredTarget;
            }
            else
            {
                List<EnemyStatus> aliveEnemies = new List<EnemyStatus>();
                foreach (EnemyStatus enemy in enemies)
                {
                    if (enemy != null && !enemy.IsDead)
                    {
                        aliveEnemies.Add(enemy);
                    }
                }
                if (aliveEnemies.Count > 0)
                {
                    chosenTarget = aliveEnemies[Random.Range(0, aliveEnemies.Count)];
                }
            }
        }

        Debug.Log("【级联执行】免费打出【" + CardTextBuilder.GetDisplayName(chosenCard) + "】。");

        // 第 12-6-2 小步：免费打出的这张渗透牌同样算“打出一张渗透牌”，触发【渗透反馈】的护盾被动。
        if (exploitShieldPerCardThisTurn > 0 && CardHasTag(chosenCard, CardTag.Exploit))
        {
            PlayerGainShield(exploitShieldPerCardThisTurn);
            Debug.Log("免费打出一张渗透程序，获得 " + exploitShieldPerCardThisTurn + " 点护盾。");
        }

        // 真正结算这张免费打出的牌。
        // 为什么可以放心递归（如果被免费打出的牌自己也带【级联执行】）：
        // 这张牌在结算之前已经先从手牌移出去了，所以它不可能再抽到自己；每嵌套一层手里就少一张渗透牌，
        // 连锁次数最多等于手牌里的渗透牌数量，不会死循环。且这里不调用 ClearNextCardCostModifiers，
        // 所以免费打出的牌不会消耗“下一张牌减费 / 变为 0”这类待触发效果。
        ApplyCardEffects(chosenCard, chosenTarget, chosen);

        // 第 12-9 小步：免费打出的渗透牌也算“打出一张牌”，触发【按需调度】。
        TriggerSummonOnCardPlayedPassive();

        // 免费打出的牌也可能把敌人全打死，立即判胜。
        RemoveDeadEnemiesFromList();
        if (enemies.Count == 0 && currentState != BattleState.BattleWin && currentState != BattleState.BattleLose)
        {
            EnterBattleWin();
        }
    }

    /// <summary>
    /// 检查“带宽满时自动入手”程序（例如【满载编译】的额外效果）。
    /// 调用时机：打出任意一张牌结算完之后、玩家回合开始带宽结算完之后调用（以及带宽变化的地方）。
    /// 规则：当你的带宽等于上限时，这张牌立即从待抽程序堆或弃置程序堆加入活动程序（不需要打出，自动获得）；
    ///       手牌已满 10 张时不触发；不设次数限制（只要它还在待抽/弃置堆，每次带宽达到上限都可以触发）。
    /// 为什么要把“检查”做成一个独立方法反复调用：带宽会在回合开始恢复、卡牌加带宽、回合结束自然恢复等多个地方变化，
    /// 集中在这里判断，就不会漏触发，也不用把逻辑抄好几份。
    /// 为什么先查待抽堆再查弃置堆：规则写的是“从待抽程序堆或弃置程序堆”，按固定顺序处理，结果可预测；
    /// 两张都触发时会按顺序依次入手，直到手牌满为止。
    /// </summary>
    public void CheckAutoEnterHandWhenBandwidthFull()
    {
        // 只有玩家真正“带宽等于上限”时才触发；手牌满 10 张不触发。
        // 注意：这里要求“等于上限”，但算力/带宽有可能因为卡牌效果临时超过上限（此时 CurrentBandwidth > MaxBandwidth），
        // 规则原文是“当你的带宽等于上限时”，按字面只处理 CurrentBandwidth == MaxBandwidth。
        if (player == null || player.CurrentBandwidth != player.MaxBandwidth)
        {
            return;
        }
        if (hand.Count >= MaxHandSize)
        {
            return;
        }

        // 先用一个 while 循环反复找，因为手牌可能一次能从两堆各入一张（【满载编译】有两张在堆里时）。
        // 为什么要死循环保护：正常每次循环都会把找到的牌从堆里移走，不会无限循环，但加个上限更保险。
        int safety = 0;
        while (safety < 20)
        {
            safety++;

            // 先从待抽程序堆按顺序找第一张带“带宽满自动入手”效果的牌。
            CardInstance candidate = FindAutoEnterCardIn(drawPile);
            if (candidate != null)
            {
                drawPile.Remove(candidate);
                hand.Add(candidate);
                Debug.Log("带宽已满，自动从待抽程序堆获得【" + CardTextBuilder.GetDisplayName(candidate.data) + "】。");
            }
            else
            {
                // 待抽堆里没有就找弃置程序堆。
                candidate = FindAutoEnterCardIn(discardPile);
                if (candidate != null)
                {
                    discardPile.Remove(candidate);
                    hand.Add(candidate);
                    Debug.Log("带宽已满，自动从弃置程序堆获得【" + CardTextBuilder.GetDisplayName(candidate.data) + "】。");
                }
            }

            // 这一轮没找到，或者塞进来后手牌满了，就停下。
            if (candidate == null || hand.Count >= MaxHandSize)
            {
                break;
            }
        }
    }

    /// <summary>
    /// 在一个牌堆列表里找第一张带“带宽满自动入手”效果的牌。
    /// 调用时机：CheckAutoEnterHandWhenBandwidthFull 检查待抽堆/弃置堆时调用。
    /// 参数 pile：要搜索的牌堆（待抽程序堆或弃置程序堆）。
    /// 返回值：找到的第一张牌实例；没有就返回 null。
    /// </summary>
    CardInstance FindAutoEnterCardIn(List<CardInstance> pile)
    {
        foreach (CardInstance instance in pile)
        {
            if (instance == null || !instance.IsValid())
            {
                continue;
            }
            if (instance.data.effects == null)
            {
                continue;
            }
            foreach (CardEffect effect in instance.data.effects)
            {
                if (effect != null && effect.effectType == CardEffectType.AutoEnterHandWhenBandwidthFull)
                {
                    return instance;
                }
            }
        }
        return null;
    }


    /// <summary>
    /// 对目标造成伤害。如果玩家选了单体目标，就打他选的那个；没选就自动打最左边还活着的怪物。
    /// 参数 amount：伤害值。参数 preferredTarget：玩家选中的目标，可以为 null。
    /// 为什么自动打最左边：规则里“召唤物攻击最左边的敌人”也是这个顺序，保持一致，玩家容易预测。
    /// </summary>
    void DealDamageToTarget(int amount, EnemyStatus preferredTarget)
    {
        EnemyStatus target = PickSingleTarget(preferredTarget);
        if (target == null)
        {
            return;
        }

        // 玩家打出的攻击伤害享受玩家身上强化 buff 的加成：每层让攻击伤害 +1。
        // 这里只给“伤害”效果加成，蠕虫的持续伤害走 ApplyPoisonToEnemies 不经过这里，召唤物伤害走 SummonsActAtTurnEnd 也不经过这里。
        int finalDamage = amount + GetBuffStacks(player.buffs, BuffType.Strength);
        target.TakeDamage(finalDamage);
        // 第 12-6-3 小步：老字段伤害路径也属于玩家主动造成的伤害，同样记入【溢出回灌】。
        RecordPlayerDamage(finalDamage);
        RemoveDeadEnemiesFromList();
    }

    /// <summary>
    /// 统计某个 buff 列表里指定种类的总层数（所有独立条目加在一起）。
    /// 调用时机：计算强化 buff 对攻击伤害的加成时调用。
    /// 参数 buffs：要查询的 buff 列表。参数 type：要统计的 buff 种类。返回值：该种类所有条目的层数之和，没有时返回 0。
    /// 为什么要累加所有条目：有持续时间的 buff 每次施加都会单独记一条（持续时间各自独立），
    /// 所以“当前总共有几层强化”必须把所有同种条目的层数加起来，比如 2 层（剩 2 回合）+1 层（剩 3 回合）= 3 层。
    /// </summary>
    int GetBuffStacks(List<BuffEntry> buffs, BuffType type)
    {
        if (buffs == null)
        {
            return 0;
        }

        int total = 0;
        foreach (BuffEntry buff in buffs)
        {
            if (buff != null && buff.type == type && buff.stacks > 0)
            {
                total += buff.stacks;
            }
        }
        return total;
    }

    /// <summary>
    /// 第 13 步嘲讽（方案 A）：返回场上所有存活的、身上带嘲讽 buff 的敌人（按从左到右顺序）。
    /// 调用时机：玩家单体程序选目标校验、子线程攻击选目标、界面判断能否选择某个敌人时调用。
    /// 返回值：嘲讽敌人列表；没有嘲讽敌人时返回空列表。
    /// </summary>
    public List<EnemyStatus> GetTauntEnemies()
    {
        List<EnemyStatus> result = new List<EnemyStatus>();
        foreach (EnemyStatus enemy in enemies)
        {
            if (enemy != null && !enemy.IsDead && enemy.HasTaunt())
            {
                result.Add(enemy);
            }
        }
        return result;
    }

    /// <summary>
    /// 第 13 步嘲讽：场上是否存在存活的嘲讽敌人。
    /// 调用时机：TryPlayCardInstance 校验单体目标、冒烟测试判断时调用。
    /// 返回值：存在返回 true。
    /// </summary>
    public bool HasAliveTauntEnemy()
    {
        foreach (EnemyStatus enemy in enemies)
        {
            if (enemy != null && !enemy.IsDead && enemy.HasTaunt())
            {
                return true;
            }
        }
        return false;
    }

    /// <summary>
    /// 第 13 步嘲讽：找出最左边还活着的嘲讽敌人，没有就返回 null。
    /// 调用时机：PickSingleTarget、PickSubthreadAttackTarget 里判断优先级时调用。
    /// </summary>
    EnemyStatus FindFirstAliveTaunt()
    {
        foreach (EnemyStatus enemy in enemies)
        {
            if (enemy != null && !enemy.IsDead && enemy.HasTaunt())
            {
                return enemy;
            }
        }
        return null;
    }

    /// <summary>
    /// 第 13 步嘲讽：子线程攻击的选目标规则——有嘲讽敌人就先打最左边的嘲讽敌人，没有就按老规则打最左边的敌人。
    /// 调用时机：子线程回合结束行动、即时调度、召唤加速器立即行动时调用。
    /// 返回值：要攻击的敌人；没有敌人时返回 null。
    /// 为什么和 PickAttackTarget 分开放：这是“自动攻击”（没有玩家指定目标），不需要玩家选择，
    /// 嘲讽对它只改变优先目标，不阻止攻击。
    /// </summary>
    EnemyStatus PickSubthreadAttackTarget()
    {
        EnemyStatus taunt = FindFirstAliveTaunt();
        if (taunt != null)
        {
            return taunt;
        }
        if (enemies.Count > 0)
        {
            return enemies[0];
        }
        return null;
    }

    /// <summary>
    /// 从敌人列表里选一个单体目标。嘲讽规则：场上存在存活嘲讽敌人时只能选嘲讽敌人；
    /// 优先用玩家选中的那个（它必须是嘲讽敌人，否则改选最左边的嘲讽敌人）；没选或选中的已经死了就退回最左边还活着的怪物。
    /// 调用时机：结算单体伤害、单体毒、单体虚弱等所有需要选单体敌人的效果时调用。
    /// 参数 preferredTarget：玩家选中的目标，可以为 null。
    /// 返回值：选中的怪物；没有怪物时返回 null。
    /// 为什么在这里也做嘲讽重定向：除了界面拦截，随机/脚本调用（如级联执行免费出牌）也可能传进一个非嘲讽目标，
    /// 统一在选目标入口兜底，保证规则在任何路径都生效。
    /// </summary>
    EnemyStatus PickSingleTarget(EnemyStatus preferredTarget)
    {
        EnemyStatus taunt = FindFirstAliveTaunt();
        bool hasTaunt = taunt != null;

        if (preferredTarget != null && enemies.Contains(preferredTarget) && !preferredTarget.IsDead)
        {
            if (!hasTaunt || preferredTarget.HasTaunt())
            {
                return preferredTarget;
            }
            return taunt;
        }

        if (hasTaunt)
        {
            return taunt;
        }

        if (enemies.Count > 0)
        {
            return enemies[0];
        }

        return null;
    }

    /// <summary>
    /// 对怪物施加毒。全体目标时给每个怪物都施加；单体时给玩家选中的目标，没选就给最左边的。
    /// 参数 stacks：毒的层数。参数 targetType：卡牌的目标类型，决定施加给谁。参数 preferredTarget：玩家选中的单体目标。
    /// 为什么毒要用层数：规则定的是每次触发造成等于当前层数的伤害，然后层数减 1。
    /// </summary>
    void ApplyPoisonToEnemies(int stacks, CardTargetType targetType, EnemyStatus preferredTarget)
    {
        if (targetType == CardTargetType.AllEnemies)
        {
            foreach (EnemyStatus enemy in enemies)
            {
                enemy.AddBuff(BuffType.Poison, stacks);
            }
        }
        else
        {
            EnemyStatus target = PickSingleTarget(preferredTarget);
            if (target != null)
            {
                target.AddBuff(BuffType.Poison, stacks);
            }
        }
    }

    /// <summary>
    /// 结算玩家身上的 buff。目前只有毒需要每回合结算。
    /// 调用时机：玩家回合开始时调用一次。
    /// 参数 target：玩家自己。
    /// 规则：毒每次触发造成等于当前层数的伤害，然后层数减 1，减到 0 就消失。毒无视护盾，不触发反击。
    /// 为什么按施加顺序：规则要求 buff 按施加的先后顺序触发，所以先排序再处理。
    /// </summary>
    void SettleBuffs(PlayerStatus target)
    {
        List<BuffEntry> ordered = GetBuffsInApplyOrder(target.buffs);

        foreach (BuffEntry buff in ordered)
        {
            if (buff.type == BuffType.Poison)
            {
                int damage = buff.stacks;
                target.TakePoisonDamage(damage);
                buff.stacks--;
                Debug.Log("玩家身上的毒触发，造成 " + damage + " 点伤害，剩余 " + buff.stacks + " 层。");
            }
            else if (buff.type == BuffType.Strength)
            {
                TickStrengthDuration(buff, "玩家");
            }
            // 第 12-6-1 小步：玩家身上的虚弱持续时间在玩家回合结束时统一递减（见 TickWeakenOnPlayer），这里不再处理。
        }

        target.RemoveEmptyBuffs();
    }

    /// <summary>
    /// 把一组 buff 按施加的先后顺序排好，返回一份新列表。
    /// 调用时机：结算 buff 之前调用。
    /// 参数 buffs：原始的 buff 列表。返回值：按 appliedOrder 从小到大排好的副本。
    /// 为什么返回副本：结算过程中会修改 buff 的层数，如果直接排序原列表，会打乱角色自己保存的顺序。
    /// </summary>
    List<BuffEntry> GetBuffsInApplyOrder(List<BuffEntry> buffs)
    {
        List<BuffEntry> ordered = new List<BuffEntry>(buffs);
        ordered.Sort((a, b) => a.appliedOrder.CompareTo(b.appliedOrder));
        return ordered;
    }

    /// <summary>
    /// 结算一次强化的持续时间：每次触发后剩余回合数减 1，减到 0 或以下就把层数清零，之后由 RemoveEmptyBuffs 移除。
    /// 调用时机：结算 buff 时，遇到强化类 buff 就调用。
    /// 参数 buff：要结算的强化。参数 ownerName：用于日志，显示是谁身上的。
    /// 为什么持续时间为 -1 不处理：-1 表示不按时间消失，比如永久强化，所以这种情况直接跳过。
    /// 注意：强化的具体回合数还没有定，目前只有怪物的 Buff 意图会加强化，数值以后再填。
    /// </summary>
    void TickStrengthDuration(BuffEntry buff, string ownerName)
    {
        if (buff.remainingTurns < 0)
        {
            return;
        }

        buff.remainingTurns--;
        if (buff.remainingTurns <= 0)
        {
            buff.stacks = 0;
            Debug.Log(ownerName + "身上的强化已到期，移除。");
        }
    }

    /// <summary>
    /// 触发一次敌人身上的蠕虫伤害（不改变层数），并通知所有“敌人触发蠕虫”相关的被动。
    /// 调用时机：SettleBuffs(EnemyStatus) 每回合开始结算蠕虫时、以及 TriggerPoisonByEffect 直接触发蠕虫时调用。
    /// 参数 target：敌人；参数 stacks：本次触发时蠕虫的层数（伤害等于层数）。
    /// 注意：蠕虫伤害无视护盾（走 TakePoisonDamage），不算玩家造成的伤害（不进【溢出回灌】统计），也不触发受击反击。
    /// 第 12-7-2 小步：所有“敌人触发一次蠕虫”的被动（【蠕虫监听】抽牌、【蠕虫源头】回血）都集中在这里触发，
    /// 保证回合开始结算和卡牌直接触发两种路径都会触发被动，不会漏。
    /// </summary>
    void TriggerPoisonDamage(EnemyStatus target, int stacks)
    {
        if (target == null || stacks <= 0)
        {
            return;
        }
        target.TakePoisonDamage(stacks);
        Debug.Log("【" + target.name + "】身上的蠕虫触发，造成 " + stacks + " 点伤害。");

        // 第 12-7-2 小步：通知被动（每触发一次蠕虫算一次，不是每层算一次）。
        OnEnemyPoisonTriggered(stacks);
    }

    /// <summary>
    /// 敌人触发一次蠕虫之后，统一结算“敌人触发蠕虫时”的各类被动。
    /// 调用时机：TriggerPoisonDamage 里，每次敌人蠕虫触发后调用。
    /// 参数 stacks：这次触发时的蠕虫层数（用于【蠕虫源头】按层数百分比回血）。
    /// 副作用：可能抽牌（【蠕虫监听】）、可能给玩家回血（【蠕虫源头】）。
    /// 为什么把被动集中在一个方法：以后加新的“触发蠕虫时”类效果只需改这一处。
    /// </summary>
    void OnEnemyPoisonTriggered(int stacks)
    {
        if (drawOnPoisonTriggerAmount > 0)
        {
            DrawCards(drawOnPoisonTriggerAmount);
            Debug.Log("【蠕虫监听】敌人触发蠕虫，抽 " + drawOnPoisonTriggerAmount + " 张程序。");
        }

        if (healOnPoisonTriggerPercent > 0 && player != null && stacks > 0)
        {
            // 回血量 = 该次蠕虫层数 × 百分比，向上取整（规则：所有小数向上取整）。
            int healAmount = Mathf.CeilToInt(stacks * healOnPoisonTriggerPercent / 100f);
            int healed = player.Heal(healAmount);
            Debug.Log("【蠕虫源头】敌人触发 " + stacks + " 层蠕虫，回复 " + healed + " 点生命。");
        }
    }

    /// <summary>
    /// 对目标敌人施加一次或多次蠕虫触发（【蠕虫唤醒】【深度唤醒】【全网沦陷】）。
    /// 调用时机：ApplySingleEffect 处理 TriggerPoison 效果时调用。
    /// 参数 effect：效果数据（hitCount 触发次数、secondTriggerKeepsStacks 第二次之后是否不扣层、fallbackAmount 无蠕虫时的替代伤害）；
    /// 参数 targetType：卡牌目标类型（AllEnemies 时对每个敌人分别结算）；参数 preferredTarget：玩家选中的单体目标。
    /// 规则：
    ///   - 先看目标当前有没有蠕虫；没有时若 fallbackAmount > 0，改为造成 fallbackAmount 点伤害（走普通伤害结算：吃强化/虚弱/护盾，并计入玩家伤害累计）；
    ///   - 有蠕虫时按 hitCount 次数逐次触发：每次按“当前层数”造成伤害，然后层数 -1；
    ///   - 如果 secondTriggerKeepsStacks 为 true，则从第二次起“按触发时的层数造成伤害但不扣层数”。
    ///   - 层数减到 0 时该蠕虫 buff 移除（由 RemoveEmptyBuffs 清理）。
    /// </summary>
    void TriggerPoisonByEffect(CardEffect effect, CardTargetType targetType, EnemyStatus preferredTarget)
    {
        int triggerCount = Mathf.Max(1, effect.hitCount);

        // 收集本次要结算的敌人列表。
        List<EnemyStatus> targets = new List<EnemyStatus>();
        if (targetType == CardTargetType.AllEnemies)
        {
            foreach (EnemyStatus enemy in enemies)
            {
                if (enemy != null && !enemy.IsDead)
                {
                    targets.Add(enemy);
                }
            }
        }
        else
        {
            EnemyStatus singleTarget = PickSingleTarget(preferredTarget);
            if (singleTarget != null)
            {
                targets.Add(singleTarget);
            }
        }

        foreach (EnemyStatus target in targets)
        {
            if (target == null || target.IsDead)
            {
                continue;
            }

            int currentStacks = GetBuffStacks(target.buffs, BuffType.Poison);
            if (currentStacks <= 0)
            {
                // 目标没有蠕虫：有保底伤害就造成保底伤害（例如【蠕虫唤醒】的 5 点），否则无事发生（例如【深度唤醒】）。
                if (effect.fallbackAmount > 0)
                {
                    DealMultiHitDamageToTarget(new CardEffect
                    {
                        effectType = CardEffectType.Damage,
                        amount = effect.fallbackAmount,
                        hitCount = 1
                    }, target);
                }
                else
                {
                    Debug.Log("【" + target.name + "】身上没有蠕虫，触发效果无事发生。");
                }
                continue;
            }

            for (int triggerIndex = 0; triggerIndex < triggerCount; triggerIndex++)
            {
                // 后面的触发按当前层数重新读一次（因为前面的触发可能扣了层数）。
                BuffEntry poisonEntry = target.FindBuff(BuffType.Poison);
                int stacksNow = poisonEntry != null ? poisonEntry.stacks : 0;
                if (stacksNow <= 0)
                {
                    break;
                }

                // 第 12-7-1 小步：第二次及以后如果 secondTriggerKeepsStacks 为 true，则不扣层数。
                bool keepStacks = effect.secondTriggerKeepsStacks && triggerIndex > 0;

                TriggerPoisonDamage(target, stacksNow);
                if (!keepStacks && poisonEntry != null)
                {
                    poisonEntry.stacks--;
                }
                target.RemoveEmptyBuffs();
            }
        }

        RemoveDeadEnemiesFromList();
    }

    /// <summary>
    /// 让目标敌人的蠕虫层数翻倍（【蠕虫复制】）。
    /// 调用时机：ApplySingleEffect 处理 DoublePoison 效果时调用。
    /// 参数 targetType：卡牌目标类型（AllEnemies 对所有敌人）；参数 preferredTarget：玩家选中的单体目标。
    /// 层数为 0 或没有蠕虫时什么都不做。
    /// </summary>
    void DoublePoisonOnTargets(CardTargetType targetType, EnemyStatus preferredTarget)
    {
        List<EnemyStatus> targets = new List<EnemyStatus>();
        if (targetType == CardTargetType.AllEnemies)
        {
            foreach (EnemyStatus enemy in enemies)
            {
                if (enemy != null && !enemy.IsDead)
                {
                    targets.Add(enemy);
                }
            }
        }
        else
        {
            EnemyStatus singleTarget = PickSingleTarget(preferredTarget);
            if (singleTarget != null)
            {
                targets.Add(singleTarget);
            }
        }

        foreach (EnemyStatus target in targets)
        {
            BuffEntry poisonEntry = target.FindBuff(BuffType.Poison);
            if (poisonEntry == null || poisonEntry.stacks <= 0)
            {
                continue;
            }
            int beforeStacks = poisonEntry.stacks;
            poisonEntry.stacks *= 2;
            Debug.Log("【" + target.name + "】身上的蠕虫从 " + beforeStacks + " 层翻倍到 " + poisonEntry.stacks + " 层。");
        }
    }

    /// <summary>
    /// 结算怪物身上的 buff。和玩家的版本规则相同，只是对象不同。
    /// 调用时机：怪物回合开始时，对每个怪物调用一次。
    /// 参数 target：要结算的怪物。
    /// 为什么怪物也要结算毒：玩家给怪物下的毒要在怪物回合里生效。
    /// </summary>
    void SettleBuffs(EnemyStatus target)
    {
        List<BuffEntry> ordered = GetBuffsInApplyOrder(target.buffs);

        foreach (BuffEntry buff in ordered)
        {
            if (buff.type == BuffType.Poison)
            {
                int damage = buff.stacks;
                // 第 12-7-1 小步：统一走 TriggerPoisonDamage（伤害等于层数，无视护盾，不算玩家伤害）。
                TriggerPoisonDamage(target, damage);
                buff.stacks--;
                Debug.Log("怪物身上的毒触发，造成 " + damage + " 点伤害，剩余 " + buff.stacks + " 层。");
            }
            else if (buff.type == BuffType.Strength)
            {
                TickStrengthDuration(buff, "怪物");
            }
        }

        target.RemoveEmptyBuffs();
    }

    /// <summary>
    /// 召唤一个单位。召唤物数量达到上限 3 个时，顶掉最早召唤的那个。
    /// 调用时机：卡牌效果里的召唤效果触发时，由 ApplySingleEffect 调用。
    /// 参数 effect：召唤效果的数据，包含攻击力、生命、行动次数。
    /// 为什么顶掉最早的：规则定的是上限 3 个，新召唤的会替换最旧的，保证场上总能有最新的单位。
    /// </summary>
    void SummonUnitFromEffect(CardEffect effect)
    {
        // 第 12-9 小步：上限改为使用本场战斗可增长的 maxSummonCountThisBattle，并且被顶掉的最早子线程也要触发“子线程死亡”效果。
        if (summons.Count >= maxSummonCountThisBattle)
        {
            SummonUnit oldest = summons[0];
            summons.RemoveAt(0);
            Debug.Log("子线程已达上限，最早召唤的【" + oldest.name + "】被顶掉。");
            OnSubthreadDied(oldest);
        }

        SummonUnit unit = new SummonUnit
        {
            name = "子线程",
            // 第 10-2 小步：硬件 7 线程加速器——子线程攻击力 +1。
            attack = effect.amount + hardwareSubthreadAttackBonus,
            health = effect.summonHealth,
            actionsLeft = effect.summonActions,
            summonOrder = nextSummonOrder,
            taunt = effect.summonTaunt
        };
        nextSummonOrder++;
        summons.Add(unit);
        // 第 12-4-1 小步：记录本场累计召唤过的子线程数量（含之后消失的），供【并发打击】这类按召唤次数加伤的效果使用。
        summonedSubthreadCountThisBattle++;

        Debug.Log("召唤了一个子线程，攻击 " + unit.attack + "，生命 " + unit.health + "，持续 " + unit.actionsLeft + " 回合。");

        // 第 10-3 小步：硬件 22 线程散射器——每召唤 1 个子线程，对随机一位敌方单位造成 2 点伤害。
        if (HasHardware(HardwareEffect.ThreadScatter))
        {
            List<EnemyStatus> aliveEnemies = new List<EnemyStatus>();
            foreach (EnemyStatus enemy in enemies)
            {
                if (enemy != null && !enemy.IsDead)
                {
                    aliveEnemies.Add(enemy);
                }
            }
            if (aliveEnemies.Count > 0)
            {
                EnemyStatus randomTarget = aliveEnemies[Random.Range(0, aliveEnemies.Count)];
                randomTarget.TakeDamage(2, false);
                Debug.Log("【线程散射器】召唤子线程，对随机敌人【" + randomTarget.name + "】造成 2 点伤害。");
                RemoveDeadEnemiesFromList();
            }
        }

        // 第 10-3 小步：硬件 18 召唤加速器——子线程被召唤时立刻行动 1 次（每次召唤都触发）。
        // 攻击仍然打最左边活着的敌人；第 13 步嘲讽：有嘲讽敌人时先打嘲讽敌人。这次额外行动不消耗召唤进来的持续回合。
        if (HasHardware(HardwareEffect.SummonAccelerator))
        {
            RemoveDeadEnemiesFromList();
            EnemyStatus acceleratorTarget = PickSubthreadAttackTarget();
            if (acceleratorTarget != null && summons.Contains(unit))
            {
                acceleratorTarget.TakeDamage(unit.attack, false);
                Debug.Log("【召唤加速器】子线程【" + unit.name + "】被召唤后立刻行动，攻击【" + acceleratorTarget.name + "】" + unit.attack + " 点。");
                RemoveDeadEnemiesFromList();
            }
        }
    }

    /// <summary>
    /// 召唤一个指定参数的子线程（【按需调度】等被动召唤用）。
    /// 调用时机：SummonOnCardPlayedPassive 触发、以后硬件召唤等。
    /// 参数 attack/health/actions：攻击、生命、持续回合。没有返回值。副作用：同 SummonUnitFromEffect（超上限顶掉最早的并触发死亡效果）。
    /// </summary>
    void SummonSubthreadByStats(int attack, int health, int actions, bool taunt)
    {
        SummonUnitFromEffect(new CardEffect
        {
            effectType = CardEffectType.Summon,
            amount = attack,
            summonHealth = health,
            summonActions = actions,
            summonTaunt = taunt
        });
    }

    /// <summary>
    /// 立即让所有子线程各行动 N 次（不消耗剩余持续回合）。
    /// 调用时机：ApplySingleEffect 处理 ImmediateSummonAction 时调用。
    /// 参数 times：行动次数；没有返回值。
    /// 说明：本次额外行动不扣 actionsLeft；攻击仍然打最左边活着的敌人。
    /// </summary>
    void ImmediateSummonActionNow(int times)
    {
        summons.Sort((a, b) => a.summonOrder.CompareTo(b.summonOrder));
        List<SummonUnit> snapshot = new List<SummonUnit>(summons);
        for (int t = 0; t < times; t++)
        {
            foreach (SummonUnit unit in snapshot)
            {
                RemoveDeadEnemiesFromList();
                if (enemies.Count == 0)
                {
                    break;
                }
                if (unit == null || !summons.Contains(unit))
                {
                    continue;
                }
                EnemyStatus immediateTarget = PickSubthreadAttackTarget();
                if (immediateTarget == null)
                {
                    break;
                }
                immediateTarget.TakeDamage(unit.attack, false);
                Debug.Log("【即时调度】子线程【" + unit.name + "】立即行动，攻击【" + immediateTarget.name + "】" + unit.attack + " 点。");
            }
        }
        RemoveDeadEnemiesFromList();
    }

    /// <summary>
    /// 一个子线程死亡（行动次数用完、生命归零或被顶掉）时统一调用，触发【死亡回响】等被动。
    /// 调用时机：SummonsActAtTurnEnd 移除用尽次数的子线程、被顶掉时、被击毁时。
    /// 参数 unit：死亡的子线程。没有返回值。
    /// </summary>
    void OnSubthreadDied(SummonUnit unit)
    {
        if (unit == null)
        {
            return;
        }
        if (summonDeathDamagePassiveThisBattle && unit.attack > 0)
        {
            List<EnemyStatus> aliveEnemies = new List<EnemyStatus>();
            foreach (EnemyStatus enemy in enemies)
            {
                if (enemy != null && !enemy.IsDead)
                {
                    aliveEnemies.Add(enemy);
                }
            }
            if (aliveEnemies.Count > 0)
            {
                EnemyStatus randomTarget = aliveEnemies[Random.Range(0, aliveEnemies.Count)];
                randomTarget.TakeDamage(unit.attack, false);
                Debug.Log("【死亡回响】子线程【" + unit.name + "】死亡，对随机敌人【" + randomTarget.name + "】造成 " + unit.attack + " 点伤害。");
                RemoveDeadEnemiesFromList();
            }
        }
    }

    /// <summary>
    /// 【按需调度】的触发：每打出一张牌（除【按需调度】自己）召唤 1 个子线程，每回合最多 maxPerTurn 次。
    /// 调用时机：TryPlayCardInstance 效果结算完成后、以及免费打出的牌结算后（不包含【按需调度】自身效果结算时）。
    /// 参数 wasCardPlayedBySummonOnDemandSelf：是否就是【按需调度】自己（自己打出的这一张不召唤）。
    /// 说明：免费打出的渗透牌也算“打出一张牌”，会触发。
    /// </summary>
    void TriggerSummonOnCardPlayedPassive()
    {
        if (!summonOnCardPlayedActive)
        {
            return;
        }
        if (summonOnCardPlayedUsedThisTurn >= summonOnCardPlayedMaxPerTurn)
        {
            return;
        }
        summonOnCardPlayedUsedThisTurn++;
        SummonSubthreadByStats(summonOnCardPlayedAttack, summonOnCardPlayedHealth, summonOnCardPlayedActions, false);
        Debug.Log("【按需调度】触发（本回合第 " + summonOnCardPlayedUsedThisTurn + " 次）。");
    }

    /// <summary>
    /// 玩家回合结束时，召唤物依次行动。按召唤先后，先召唤的先行动。
    /// 调用时机：玩家点结束回合，剩余手牌弃掉之后，由 EndPlayerTurn 调用。
    /// 没有参数，也没有返回值。副作用：每个召唤物攻击最左边的怪物，行动次数减 1，用完就消失。
    /// 注意：刚被召唤的单位也会在当回合结束时行动。
    /// </summary>
    void SummonsActAtTurnEnd()
    {
        // 按召唤先后排序，先召唤的先行动。
        summons.Sort((a, b) => a.summonOrder.CompareTo(b.summonOrder));

        // 复制一份再遍历，因为召唤物可能在行动中被移除。
        List<SummonUnit> snapshot = new List<SummonUnit>(summons);
        foreach (SummonUnit unit in snapshot)
        {
            RemoveDeadEnemiesFromList();
            if (enemies.Count == 0)
            {
                break;
            }

            // 子线程每次攻击都打当前最左边还活着的怪物；第 13 步嘲讽：场上有嘲讽敌人时先打最左边的嘲讽敌人。
            EnemyStatus summonAttackTarget = PickSubthreadAttackTarget();
            if (summonAttackTarget == null)
            {
                break;
            }
            summonAttackTarget.TakeDamage(unit.attack, false);
            // 第 12-9 小步：子线程攻击力为 0 时（【诱饵线程】）不造成伤害但照常消耗持续回合。
            unit.actionsLeft--;
            Debug.Log("子线程【" + unit.name + "】攻击了【" + summonAttackTarget.name + "】，造成 " + unit.attack + " 点伤害，剩余持续 " + unit.actionsLeft + " 回合。");

            if (unit.actionsLeft <= 0)
            {
                summons.Remove(unit);
                OnSubthreadDied(unit);
            }
        }

        RemoveDeadEnemiesFromList();
    }

    /// <summary>
    /// 从牌库顶抽指定张数。牌库空了就把弃牌堆洗回去。两边都空就停止，不报错。
    /// 调用时机：玩家回合开始时，以及卡牌的抽牌效果触发时调用。
    /// 参数 count：要抽的张数。
    /// 副作用：把抽牌堆最上面的牌移到手牌里。手牌已有 10 张时，抽到的牌直接进弃牌堆。
    /// 为什么一张一张抽：每抽一张前都要检查牌库是否为空，才能做到“抽完剩下的、洗牌、再接着抽”。
    /// 为什么手牌满了直接进弃牌堆：手牌上限是硬性的，超出的牌没地方放，界面也排不下，所以丢进弃牌堆。
    /// </summary>
    void DrawCards(int count)
    {
        for (int i = 0; i < count; i++)
        {
            RefillDrawPileIfEmpty();

            if (drawPile.Count == 0)
            {
                Debug.Log("牌库和弃牌堆都是空的，没牌可抽。");
                return;
            }

            CardInstance drawnCard = drawPile[0];
            drawPile.RemoveAt(0);

            // 手牌已满 10 张，这张牌直接进弃牌堆，不进手牌。
            if (hand.Count >= MaxHandSize)
            {
                discardPile.Add(drawnCard);
                Debug.Log("手牌已满 " + MaxHandSize + " 张，【" + (drawnCard != null && drawnCard.data != null ? drawnCard.data.cardName : "未知程序") + "】直接进入弃牌堆。");
                continue;
            }

            hand.Add(drawnCard);
            Debug.Log("抽到了【" + (drawnCard != null && drawnCard.data != null ? drawnCard.data.cardName : "未知程序") + "】。");
        }
    }

    /// <summary>
    /// 抽牌堆空了就把弃牌堆整体洗回抽牌堆。抽牌堆还有牌，或弃牌堆也是空的，就什么都不做。
    /// 调用时机：DrawCards 每抽一张之前调用一次。
    /// 副作用：可能把弃牌堆全部移回抽牌堆，并打乱顺序。
    /// 为什么要打乱：不打乱的话，洗回来的牌顺序和上一轮一样，玩家每次都会抽到同样的牌。
    /// </summary>
    void RefillDrawPileIfEmpty()
    {
        if (drawPile.Count > 0 || discardPile.Count == 0)
        {
            return;
        }

        drawPile.AddRange(discardPile);
        discardPile.Clear();
        ShuffleDrawPile();
        Debug.Log("弃牌堆已洗回抽牌堆。");
    }

    /// <summary>
    /// 打乱抽牌堆的顺序。用 Fisher-Yates 方法：从最后一张开始，每次和前面随机一张交换。
    /// 调用时机：两处。一是战斗开始、抽牌堆刚装好时，由 PrepareDrawPileFromRun 调用；二是抽牌堆空了、弃牌堆洗回来时，由 RefillDrawPileIfEmpty 调用。
    /// 为什么用这个方法：它能让每种排列出现的概率相等，比随便乱换更公平。
    /// </summary>
    void ShuffleDrawPile()
    {
        for (int i = drawPile.Count - 1; i > 0; i--)
        {
            int swapIndex = Random.Range(0, i + 1);
            CardInstance swappedCard = drawPile[i];
            drawPile[i] = drawPile[swapIndex];
            drawPile[swapIndex] = swappedCard;
        }
    }

    /// <summary>
    /// 为每个怪物决定本回合的意图。从它自己的行动循环里取出当前回合的第一条行动类型。
    /// 调用时机：每次进入出牌阶段时调用，让玩家能看到怪物下一步的意图。
    /// 没有参数，也没有返回值。会修改每个怪物的 intentsThisTurn。
    /// 为什么用循环：怪物的行动是按固定顺序重复的，玩家可以根据规律预测，形成策略。
    /// </summary>
    void PrepareEnemyIntents()
    {
        foreach (EnemyStatus enemy in enemies)
        {
            enemy.intentsThisTurn = GetIntentsFromCycle(enemy);
        }
    }

    /// <summary>
    /// 从怪物的行动循环里取出它本回合的意图列表，并把同种意图合并、按数值分档。
    /// 调用时机：PrepareEnemyIntents 里每个怪物调用一次；临时冒烟测试也会直接调用它做检查。
    /// 参数 enemy：要查询的怪物。返回值：本回合的意图列表，最多两个，每项都带好数值档位、攻击段数和强化目标。
    /// 规则：同一个回合里相同类型的意图合并成一个图标，比如“两次攻击”只显示一个攻击图标。
    /// 设计者补充：多段攻击的图标按“其中一段的伤害”分档，段数另外在图标上用“X段数”标出，
    /// 所以合并攻击时 value 记录单段最高伤害、hitCount 记录总段数。
    /// 强化（Buff）分成“给自己上正面强化”和“给玩家上负面削弱”两种图标，所以按 buffTarget 分开合并。
    /// 为什么没配置循环时用攻击和防御交替：这样即使还没做怪物数据，战斗也能跑起来，方便测试。
    /// </summary>
    public List<EnemyIntentInfo> GetIntentsFromCycle(EnemyStatus enemy)
    {
        List<EnemyIntentInfo> intents = new List<EnemyIntentInfo>();
        List<EnemyActionData> actions = GetCurrentActions(enemy);

        if (actions.Count == 0)
        {
            // 测试兜底：偶数回合攻击，奇数回合防御。
            int attackDamage = FallbackAttackDamage + GetBuffStacks(enemy.buffs, BuffType.Strength);
            intents.Add(new EnemyIntentInfo
            {
                intent = EnemyIntent.Attack,
                value = attackDamage,
                hitCount = 1,
                level = EnemyIntentRules.GetAttackLevel(attackDamage)
            });
            return intents;
        }

        foreach (EnemyActionData action in actions)
        {
            if (action == null)
            {
                continue;
            }

            if (action.intent == EnemyIntent.Attack)
            {
                // 多段攻击按“单段伤害”分档，不把总伤害加起来分档。
                // 和真正执行时一样，单段伤害要加上怪物身上的强化层数；段数用 hitCount 另外记下来显示。
                int hitCount = Mathf.Max(1, action.hitCount);
                int singleHitDamage = action.amount + GetBuffStacks(enemy.buffs, BuffType.Strength);

                EnemyIntentInfo existing = FindIntentInfo(intents, EnemyIntent.Attack, EnemyActionTarget.Self);
                if (existing != null)
                {
                    // 同一回合有多条攻击行动时合并成一个图标：段数相加；单段伤害取较高的一段来分档，
                    // 这样玩家至少能看到最危险的那一段大概在哪个档位。
                    existing.hitCount += hitCount;
                    existing.value = Mathf.Max(existing.value, singleHitDamage);
                    existing.level = EnemyIntentRules.GetAttackLevel(existing.value);
                }
                else if (intents.Count < 2)
                {
                    intents.Add(new EnemyIntentInfo
                    {
                        intent = EnemyIntent.Attack,
                        value = singleHitDamage,
                        hitCount = hitCount,
                        level = EnemyIntentRules.GetAttackLevel(singleHitDamage)
                    });
                }
            }
            else if (action.intent == EnemyIntent.Defend)
            {
                EnemyIntentInfo existing = FindIntentInfo(intents, EnemyIntent.Defend, EnemyActionTarget.Self);
                if (existing != null)
                {
                    existing.value += action.amount;
                    existing.level = EnemyIntentRules.GetDefendLevel(existing.value);
                }
                else if (intents.Count < 2)
                {
                    intents.Add(new EnemyIntentInfo
                    {
                        intent = EnemyIntent.Defend,
                        value = action.amount,
                        level = EnemyIntentRules.GetDefendLevel(action.amount)
                    });
                }
            }
            else if (action.intent == EnemyIntent.Buff)
            {
                // 强化类按 buffTarget 分成正面强化（给自己）和负面削弱（给玩家）两组分别合并；
                // 同一组的多条 buff 只显示一个图标，因为规则是“多个 buff 算作一个意图”。
                EnemyIntentInfo existing = FindIntentInfo(intents, EnemyIntent.Buff, action.buffTarget);
                if (existing != null)
                {
                    existing.value += action.amount;
                    continue;
                }

                if (intents.Count < 2)
                {
                    intents.Add(new EnemyIntentInfo
                    {
                        intent = EnemyIntent.Buff,
                        buffTarget = action.buffTarget,
                        value = action.amount,
                        level = EnemyIntentLevel.None
                    });
                }
            }
            else if (action.intent == EnemyIntent.Summon)
            {
                // 第 13 步：召唤意图。不分档、不显示数值，界面按未知意图的问号图标显示（设计者确认暂不做专门图标）。
                // 同一回合多次召唤也只显示一个问号图标。
                EnemyIntentInfo existing = FindIntentInfo(intents, EnemyIntent.Summon, EnemyActionTarget.Self);
                if (existing == null && intents.Count < 2)
                {
                    intents.Add(new EnemyIntentInfo
                    {
                        intent = EnemyIntent.Summon,
                        level = EnemyIntentLevel.None
                    });
                }
            }
            else
            {
                // 未知意图：不看数值，也不分档，界面只显示问号。
                EnemyIntentInfo existing = FindIntentInfo(intents, EnemyIntent.Unknown, EnemyActionTarget.Self);
                if (existing == null && intents.Count < 2)
                {
                    intents.Add(new EnemyIntentInfo
                    {
                        intent = EnemyIntent.Unknown,
                        level = EnemyIntentLevel.None
                    });
                }
            }
        }

        return intents;
    }

    /// <summary>
    /// 在已经整理好的意图列表里找同一种意图，找到就返回那一条，找不到返回 null。
    /// 调用时机：GetIntentsFromCycle 合并同一回合里多条同类行动时调用。
    /// 参数 intents：当前已经加入的意图列表。参数 intent：要查找的意图大类。参数 target：强化类用来区分正面/负面的目标。
    /// 为什么强化要按 target 区分、其他意图不用：强化自己和削弱玩家是两种不同图标，必须分开合并；其他意图没有目标区分。
    /// </summary>
    EnemyIntentInfo FindIntentInfo(List<EnemyIntentInfo> intents, EnemyIntent intent, EnemyActionTarget target)
    {
        foreach (EnemyIntentInfo info in intents)
        {
            if (info.intent == intent && (intent != EnemyIntent.Buff || info.buffTarget == target))
            {
                return info;
            }
        }

        return null;
    }

    /// <summary>
    /// 取出怪物当前回合对应的行动数据。没有配置行动循环时返回 null。
    /// 调用时机：决定意图、执行意图时都会用到。
    /// 参数 enemy：要查询的怪物。返回值是本回合的 EnemyTurnData，没有则为 null。
    /// 为什么集中在一个方法里取：攻击、防御、强化都要从同一个地方取回合数据，避免各写各的导致不一致。
    /// </summary>
    EnemyTurnData GetCurrentTurnData(EnemyStatus enemy)
    {
        if (enemy == null)
        {
            return null;
        }
        // 第 13 步：取回合数据前先检查是否该进入半血狂暴（可能在本回合被反伤/蠕虫打到半血以下）。
        UpdateEnrageState(enemy);
        List<EnemyTurnData> activeCycle = GetActiveCycleList(enemy);
        if (activeCycle == null || activeCycle.Count == 0)
        {
            return null;
        }

        int turnIndex = enemy.cycleIndex % activeCycle.Count;
        return activeCycle[turnIndex];
    }

    /// <summary>
    /// 把已经死亡的怪物从列表里移除。怪物死亡后不能再行动，也不能被选为目标。
    /// 调用时机：怪物受伤、毒伤、召唤物攻击之后都会调用一次。
    /// 没有参数，也没有返回值。副作用：enemies 列表变短。
    /// 为什么要立即移除：规则要求死亡立即移除，否则死掉的怪物还会被选为目标或行动。
    /// </summary>
    void RemoveDeadEnemiesFromList()
    {
        for (int i = enemies.Count - 1; i >= 0; i--)
        {
            if (enemies[i] == null || enemies[i].IsDead)
            {
                EnemyStatus deadEnemy = enemies[i];
                Debug.Log("怪物已被击败，从战场上移除。");
                enemies.RemoveAt(i);
                // 第 10-3 小步：敌人死亡钩子（硬件 15 状态中继器、硬件 17 残骸回收器）。
                OnEnemyDied(deadEnemy);
            }
        }
    }

    /// <summary>
    /// 在控制台预告每个怪物的意图，不写出攻击或护盾的具体数字。
    /// 调用时机：进入出牌阶段时，由 EnterPlayerTurn 调用。
    /// 为什么不写数字：规则要求怪物意图只用图标表示，数值让玩家自己判断。
    /// </summary>
    void AnnounceEnemyIntent()
    {
        for (int i = 0; i < enemies.Count; i++)
        {
            for (int intentIndex = 0; intentIndex < enemies[i].intentsThisTurn.Count; intentIndex++)
            {
                EnemyIntentInfo info = enemies[i].intentsThisTurn[intentIndex];
                string prefix = "第 " + (i + 1) + " 个怪物（意图 " + (intentIndex + 1) + "）";

                switch (info.intent)
                {
                    case EnemyIntent.Attack:
                        Debug.Log(prefix + "正在准备攻击...");
                        break;
                    case EnemyIntent.Defend:
                        Debug.Log(prefix + "正在准备防御...");
                        break;
                    case EnemyIntent.Buff:
                        // 强化意图分两种：给自己上正面强化，或者给玩家上负面削弱。
                        Debug.Log(prefix + (info.buffTarget == EnemyActionTarget.Player
                            ? "正在准备削弱玩家..." : "正在准备强化..."));
                        break;
                    case EnemyIntent.Summon:
                        // 第 13 步：召唤小怪在控制台日志里写清楚，界面上仍按问号图标显示。
                        Debug.Log(prefix + "正在准备召唤...");
                        break;
                    default:
                        Debug.Log(prefix + "的意图未知...");
                        break;
                }
            }
        }
    }

    /// <summary>
    /// 怪物全部死亡，战斗胜利。停在胜利状态；普通战斗会生成本场奖池并打开奖励主面板，第三区域的大 Boss 战则直接进入通关流程（不开奖励面板）。
    /// 调用时机：怪物列表被清空时，由 EndPlayerTurn、EnterEnemyTurn、TryPlayCard 调用。
    /// 没有参数，也没有返回值。副作用：状态变为胜利；普通战斗时奖励面板会打开，大 Boss 战时不打开，等 BattleUITest 显示通关弹窗。
    /// 为什么停在胜利而不切场景：奖励面板和通关弹窗都在这个场景里，玩家在面板里选完后再由面板负责返回地图。
    /// 为什么用 GameManager.currentBattleIsFinalBoss 判断：只有地图上点击第三区域的 Boss 节点时才会把它设为 true，避免普通战斗误显示通关。
    /// </summary>
    void EnterBattleWin()
    {
        currentState = BattleState.BattleWin;
        Debug.Log("战斗胜利！");

        // 战斗胜利说明玩家点选的这个地图节点已经完成，推进地图进度：
        // 普通节点楼层加 1；区域 Boss 打完进入下一区域；最终 Boss 打完标记这一局结束。
        // 如果这场战斗不是从地图进来的（例如直接打开 BattleScene 测试），pendingMapNode 为空，这里什么都不做。
        if (GameManager.Instance != null)
        {
            // 警戒值只在战斗胜利时增加：精英胜利 +10，一区/二区 Boss 胜利 +20，普通战斗不加。
            // 必须在 CompletePendingNode 之前判断战斗类型，因为打完 Boss 后区域会推进， currentNode 也可能变化。
            // 最终 Boss（currentBattleIsFinalBoss 为 true）打完直接通关，不加警戒。
            bool willBeFinalBoss = GameManager.Instance.currentBattleIsFinalBoss;
            if (!willBeFinalBoss)
            {
                ApplyVictoryThreat(GetCurrentBattleKind());
            }

            GameManager.Instance.CompletePendingNode();

            // 战斗胜利后把战斗结束时的生命写回本局数据，地图/事件/休息区等非战斗场景都会读取这份血量。
            // 为什么放在 CompletePendingNode 之后：节点已经算完成，血量也要跟着保存；失败时不走这里，失败会重置整局数据。
            if (player != null)
            {
                GameManager.Instance.SavePlayerHealthAfterBattle(player.CurrentHealth, player.MaxHealth);
            }
        }

        // 只有第三区域的大 Boss 被打败，才进入通关流程，不打开普通奖励面板。
        bool isFinalBoss = GameManager.Instance != null && GameManager.Instance.currentBattleIsFinalBoss;
        if (isFinalBoss)
        {
            Debug.Log("大 Boss 已被击败，进入通关流程。");
            return;
        }

        if (rewardUI == null)
        {
            Debug.LogError("BattleManager 还没接上奖励主面板 rewardUI，无法显示奖励。");
            return;
        }

        List<RewardPool> rewardPools = CreateRewardPools();

        // 把本次奖池存一份到 GameManager。如果玩家在奖励界面点“暂时退出游戏”再“继续游戏”，
        // 就用这份快照原样恢复选项，保证奖励内容和退出前一样，同时把所有奖池的领取状态重置为未领取。
        if (GameManager.Instance != null)
        {
            GameManager.Instance.savedRewardPools.Clear();
            GameManager.Instance.savedRewardPools.AddRange(rewardPools);
            GameManager.Instance.resumePoint = ResumePoint.Reward;
        }

        rewardUI.Show(rewardPools);
    }

    /// <summary>
    /// 按战斗类型给本局警戒值加上胜利奖励，并返回实际加了的值。
    /// 调用时机：战斗胜利时 EnterBattleWin 调用；也可以由测试直接调用验证数值。
    /// 参数 kind：战斗类型（Normal/Elite/Boss）。
    /// 返回值：这次增加的警戒值（普通战斗为 0，精英 +10，Boss +20）。
    /// 副作用：GameManager.Instance.threat 增加（自动夹在 0~100）。
    /// 为什么最终 Boss 不在这里处理：最终 Boss 打赢直接通关，加警戒没有后续流程会影响，所以由调用方跳过。
    /// </summary>
    public int ApplyVictoryThreat(BattleKind kind)
    {
        if (GameManager.Instance == null)
        {
            return 0;
        }

        int delta = 0;
        if (kind == BattleKind.Elite)
        {
            delta = GameManager.EliteVictoryThreat;
        }
        else if (kind == BattleKind.Boss)
        {
            delta = GameManager.BossVictoryThreat;
        }

        if (delta != 0)
        {
            GameManager.Instance.ChangeThreat(delta);
            Debug.Log("战斗胜利（" + kind + "），警戒值 +" + delta + "，当前警戒值：" + GameManager.Instance.threat);
        }

        return delta;
    }

    // ===== 第 11 步：高警戒惩罚与收益（2026-12-17 设计者确认的固定数值，不要随便改） =====

    /// <summary>高警戒惩罚：≥20 时开局在场怪物获得 6 点护盾（只挡玩家第一回合）。</summary>
    public const int HighThreatShieldThreshold = 20;
    public const int HighThreatShieldAmount = 6;

    /// <summary>高警戒惩罚：≥40 时所有怪物获得 1 层永久强化；≥80 时再追加 1 层（共 2 层）。</summary>
    public const int HighThreatBuffThreshold = 40;
    public const int HighThreatBuffExtraThreshold = 80;

    /// <summary>高警戒惩罚：≥60 时所有怪物生命 +10%（向下取整）。</summary>
    public const int HighThreatHealthThreshold = 60;

    /// <summary>高警戒惩罚：≥100 时战斗开始时所有怪物先行动。</summary>
    public const int HighThreatActFirstThreshold = 100;

    /// <summary>高警戒收益：警戒 ≥20/≥40/≥60 时，战斗胜利信用点奖励各 +15%（叠加为 +15%/+30%/+45%）。</summary>
    public const int HighThreatCreditBonusThreshold1 = 20;
    public const int HighThreatCreditBonusThreshold2 = 40;
    public const int HighThreatCreditBonusThreshold3 = 60;
    public const float HighThreatCreditBonusPerTier = 0.15f;

    /// <summary>
    /// 第 11 步：战斗开始时应用高警戒惩罚（按当前 GameManager.threat 的档位累计生效）。
    /// 调用时机：Start 里准备完牌库和单场状态之后、应用硬件战斗开始效果之前调用一次。
    /// 没有参数，也没有返回值。副作用：修改本场开局怪物（enemies 里现有的）的护盾、生命上限/当前生命、强化层数，
    /// 并在 ≥100 时把 enemyActsFirstThisRound 设为 true（让 Start 后面先跑一次怪物回合）。
    /// 规则细节（设计者确认）：
    ///   - ≥20：只有“开局就在场上的怪物”获得 6 护盾（之后召唤出来的不带），怪物回合开始护盾照常清零，所以只挡玩家第一回合；
    ///   - ≥40：所有怪物（含之后召唤的）战斗开始时获得 1 层永久强化；≥80 再额外 1 层，共 2 层（持续 -1 表示无限）；
    ///   - ≥60：所有怪物生命 +10%（向下取整，至少 +1；按当前生命上限算，上限和当前生命同步加）；
    ///   - ≥100：所有怪物先行动。和事件精英“精英先行动”共用 enemyActsFirstThisRound 标记。
    /// 为什么不在召唤新怪时补 buff/护盾：规则明确“≥20 护盾只包括开局就在场的怪物”，而永久强化是“战斗开始时”生效，
    /// 之后召唤的怪是战斗中才出现的，也不该临时补；这样最贴近规则原文且实现简单。
    /// </summary>
    void ApplyHighThreatBattleStartEffects()
    {
        if (GameManager.Instance == null)
        {
            return;
        }

        int threat = GameManager.Instance.threat;

        // ≥20：开局在场怪物获得 6 点护盾。
        if (threat >= HighThreatShieldThreshold)
        {
            foreach (EnemyStatus enemy in enemies)
            {
                if (enemy != null && !enemy.IsDead)
                {
                    enemy.GainShield(HighThreatShieldAmount);
                }
            }
            Debug.Log("【高警戒】警戒 ≥20：开局怪物获得 " + HighThreatShieldAmount + " 点护盾。");
        }

        // ≥40：1 层永久强化；≥80：再追加 1 层（共 2 层）。
        int permanentStrength = 0;
        if (threat >= HighThreatBuffThreshold)
        {
            permanentStrength = 1;
        }
        if (threat >= HighThreatBuffExtraThreshold)
        {
            permanentStrength = 2;
        }
        if (permanentStrength > 0)
        {
            foreach (EnemyStatus enemy in enemies)
            {
                if (enemy != null && !enemy.IsDead)
                {
                    // 每层单独调用一次 AddBuff，和界面说明“多条独立记录”兼容；永久强化 turns = -1。
                    for (int i = 0; i < permanentStrength; i++)
                    {
                        enemy.AddBuff(BuffType.Strength, 1, -1);
                    }
                }
            }
            Debug.Log("【高警戒】警戒 ≥" + (threat >= HighThreatBuffExtraThreshold ? HighThreatBuffExtraThreshold : HighThreatBuffThreshold)
                + "：所有怪物获得 " + permanentStrength + " 层永久强化。");
        }

        // ≥60：生命 +10%（向下取整）。
        if (threat >= HighThreatHealthThreshold)
        {
            foreach (EnemyStatus enemy in enemies)
            {
                if (enemy == null || enemy.IsDead)
                {
                    continue;
                }
                int bonus = Mathf.FloorToInt(enemy.MaxHealth * 0.1f);
                if (bonus < 1)
                {
                    bonus = 1;
                }
                enemy.MaxHealth += bonus;
                enemy.CurrentHealth += bonus;
            }
            Debug.Log("【高警戒】警戒 ≥60：所有怪物生命 +10%。");
        }

        // ≥100：所有怪物先行动。
        if (threat >= HighThreatActFirstThreshold)
        {
            enemyActsFirstThisRound = true;
            Debug.Log("【高警戒】警戒 ≥100：战斗开始时所有怪物先行动。");
        }
    }

    /// <summary>
    /// 第 11 步：按当前警戒值计算战斗胜利信用点的加成倍数（1.0 / 1.15 / 1.30 / 1.45）。
    /// 调用时机：CreateRewardPools 生成信用点奖池时调用；冒烟测试直接检查分档时也会调用。
    /// 参数 threat：要判断的警戒值。返回值：加成后信用点的倍数。
    /// 规则：≥20 +15%，≥40 再 +15%（共 +30%），≥60 再 +15%（共 +45%）；加成后数值向上取整。
    /// 为什么只在这里算：规则写明“只作用于战斗胜利的信用点奖励，事件/商店等其他信用点来源不享受”。
    /// </summary>
    public static float GetHighThreatCreditMultiplier(int threat)
    {
        float multiplier = 1f;
        if (threat >= HighThreatCreditBonusThreshold1)
        {
            multiplier += HighThreatCreditBonusPerTier;
        }
        if (threat >= HighThreatCreditBonusThreshold2)
        {
            multiplier += HighThreatCreditBonusPerTier;
        }
        if (threat >= HighThreatCreditBonusThreshold3)
        {
            multiplier += HighThreatCreditBonusPerTier;
        }
        return multiplier;
    }

    /// <summary>
    /// 第 11 步：把战斗胜利信用点按当前警戒值加成并向上取整。
    /// 调用时机：CreateRewardPools 生成基础信用点后调用。
    /// 参数 baseCredit：基础信用点（随机得到的 18~28 / 40~60 / 80~110 之一）。返回值：加成后的信用点。
    /// 为什么用 CeilToInt：规则明确“加成后数值向上取整”；浮点误差例如 20 × 1.15 = 22.999998 会被向上取整到 23 而不是 22，
    /// 所以先用 double 计算再 Math.Ceiling，避免 float 精度误差把整倍数算成少 1。
    /// </summary>
    public int ApplyHighThreatCreditBonus(int baseCredit)
    {
        if (GameManager.Instance == null || baseCredit <= 0)
        {
            return baseCredit;
        }
        float multiplier = GetHighThreatCreditMultiplier(GameManager.Instance.threat);
        if (multiplier <= 1f)
        {
            return baseCredit;
        }
        return Mathf.CeilToInt((float)(baseCredit * (double)multiplier));
    }

    /// <summary>
    /// 玩家死亡，战斗失败。停在失败状态，不再开始下一回合。
    /// 调用时机：玩家生命归零的任何时刻，由调用方立即调用。
    /// 没有参数，也没有返回值。副作用：状态变为失败。
    /// 为什么立即停下：规则要求玩家死亡立即结束，后面的流程不能再执行。
    /// </summary>
    void EnterBattleLose()
    {
        // 第 10-3 小步：硬件 19 热备核心——玩家在非 Boss 战斗中死亡时，按战斗胜利结算，生命变为上限的 30%；
        // 每场游戏（整局）限 1 次（已用标记存 GameManager.hotStandbyUsed）。
        // 为什么先判断非 Boss：Boss 战（含最终 Boss，currentBattleIsFinalBoss 或 currentNode 为 Boss 或当前战斗类型为 Boss）不触发。
        // 注意：当前战斗类型用 GetCurrentBattleKind() 判断（普通/精英/Boss）；直接进战斗场景测试时通常是普通战斗。
        if (!hotStandbyReviving && HasHardware(HardwareEffect.HotStandby)
            && GameManager.Instance != null && !GameManager.Instance.hotStandbyUsed
            && GetCurrentBattleKind() != BattleKind.Boss && !GameManager.Instance.currentBattleIsFinalBoss)
        {
            hotStandbyReviving = true;
            GameManager.Instance.hotStandbyUsed = true;
            int reviveHealth = Mathf.Max(1, Mathf.CeilToInt(player.MaxHealth * 0.3f));
            player.CurrentHealth = reviveHealth;
            Debug.Log("【热备核心】玩家在非 Boss 战斗死亡，按胜利结算并恢复 " + reviveHealth + " 点生命（整局仅一次）。");
            EnterBattleWin();
            hotStandbyReviving = false;
            return;
        }

        currentState = BattleState.BattleLose;
        Debug.Log("战斗失败。");
    }

    /// <summary>
    /// 按设计者确认的奖励系统生成本场战斗的全部奖励项：
    /// - 普通战斗：1 次信用点奖励 + 1 次程序三选一；
    /// - 一区/二区 Boss：1 次信用点奖励 + 1 次程序三选一（必定全是高级程序）+ 1 次硬件三选一；
    /// - 硬件奖励只会在 Boss 战胜利后出现。
    /// 每个奖励项生成后就固定下来，之后不会再变（暂时退出再继续游戏也是同一批）。
    /// 调用时机：战斗胜利时，由 EnterBattleWin 调用。
    /// 返回值：所有奖励项（奖池）的列表。
    /// 为什么奖池要固定：如果每次打开面板都重新抽，玩家可以一直刷到想要的卡，奖励就没有意义了。
    /// </summary>
    public List<RewardPool> CreateRewardPools()
    {
        List<RewardPool> rewardPools = new List<RewardPool>();

        BattleKind kind = GetCurrentBattleKind();
        int sector = GetCurrentBattleSector();

        // 第 1 项：信用点奖励（直接领取，不进三选一）。金额按战斗类型随机一次后固定。
        // 第 11 步：高警戒收益——警戒 ≥20/≥40/≥60 时，这份战斗胜利信用点各 +15%（叠加 +15%/+30%/+45%），加成后向上取整。
        int creditAmount = Random.Range(GetCreditMin(kind), GetCreditMax(kind) + 1);
        creditAmount = ApplyHighThreatCreditBonus(creditAmount);
        rewardPools.Add(RewardPool.CreateCreditPool(creditAmount));

        // 第 2 项：程序奖励三选一。品质规则按“区域 + 战斗类型”决定。
        List<CardData> cardOptions = PickProgramRewardCards(kind, sector);
        rewardPools.Add(RewardPool.CreateProgramPool(cardOptions));

        // 只有区域 Boss（一区、二区）才额外给 1 次硬件三选一。最终 Boss 不会走到这里（直接通关）。
        // 第 10 步硬件唯一规则：Boss 硬件三选一只抽顶级，抽光后依次往强力、普通补；玩家本局已拥有的不再出现。
        if (kind == BattleKind.Boss)
        {
            EquipmentTier[] bossTierPriority = { EquipmentTier.Top, EquipmentTier.Strong, EquipmentTier.Normal };
            List<EquipmentData> equipmentOptions;
            if (GameManager.Instance != null)
            {
                equipmentOptions = GameManager.Instance.PickUniqueUnownedEquipments(allEquipments, bossTierPriority, OptionsPerPool);
            }
            else
            {
                equipmentOptions = PickRandomUniqueItems(allEquipments, OptionsPerPool);
            }
            rewardPools.Add(RewardPool.CreateHardwarePool(equipmentOptions));
        }

        // 第 13-6 步：事件战斗的额外奖励。
        if (GameManager.Instance != null && GameManager.Instance.inEventBattle)
        {
            EventBattleVariant variant = GameManager.Instance.eventBattleVariant;
            if (variant == EventBattleVariant.Enhanced)
            {
                // 增强战斗：额外多 1 次程序三选一（按当前区域 + 普通战斗的品质规则抽）。
                rewardPools.Add(RewardPool.CreateProgramPool(PickProgramRewardCards(kind, sector)));
            }
            else if (variant == EventBattleVariant.EliteFirst)
            {
                // H4 精英战斗：额外 120 信用点，叠加成额外信用点奖励项。
                rewardPools.Add(RewardPool.CreateCreditPool(120));
            }
        }

        return rewardPools;
    }

    /// <summary>
    /// 根据战斗类型返回信用点奖励的最小值。
    /// 调用时机：CreateRewardPools 里随机信用点金额时调用。
    /// 参数 kind：战斗类型。返回值：该类型信用点范围的下限。
    /// </summary>
    int GetCreditMin(BattleKind kind)
    {
        if (kind == BattleKind.Boss)
        {
            return BossBattleCreditMin;
        }
        if (kind == BattleKind.Elite)
        {
            return EliteBattleCreditMin;
        }
        return NormalBattleCreditMin;
    }

    /// <summary>
    /// 根据战斗类型返回信用点奖励的最大值。
    /// 调用时机：CreateRewardPools 里随机信用点金额时调用。
    /// 参数 kind：战斗类型。返回值：该类型信用点范围的上限。
    /// </summary>
    int GetCreditMax(BattleKind kind)
    {
        if (kind == BattleKind.Boss)
        {
            return BossBattleCreditMax;
        }
        if (kind == BattleKind.Elite)
        {
            return EliteBattleCreditMax;
        }
        return NormalBattleCreditMax;
    }

    /// <summary>
    /// 按“区域 + 战斗类型”的品质规则，为一次程序三选一抽出 3 张不重复的程序。
    /// 规则（设计者 2026-12-17 确认）：
    ///   一区普通：3 张低级程序；一区精英：2 张低级 + 1 张中级；
    ///   二区普通：每张 80% 低级 / 20% 中级；二区精英：3 张中级；
    ///   三区普通：每张 40% 低级 / 60% 中级；三区精英：2 张中级 + 1 张高级；
    ///   一区/二区 Boss：3 张高级程序。
    /// 调用时机：CreateRewardPools 生成程序奖池时调用。
    /// 参数 kind：战斗类型；参数 sector：所在区域。
    /// 返回值：3 个不重复的程序选项（就近候补保证尽量凑够 3 张）。
    /// 为什么池子不足要候补：第 12 步之前卡池还不完整（比如目前没有中级、高级程序），
    /// 硬按品质抽会抽不到 3 张，所以某个品质池空了就按“同品质优先、邻近品质其次”的方式补足。
    /// </summary>
    public List<CardData> PickProgramRewardCards(BattleKind kind, int sector)
    {
        // 先按规则决定 3 个位置各自的品质。
        List<CardRarity> qualities = new List<CardRarity>();
        if (kind == BattleKind.Boss)
        {
            qualities.Add(CardRarity.Legendary);
            qualities.Add(CardRarity.Legendary);
            qualities.Add(CardRarity.Legendary);
        }
        else if (sector == 1)
        {
            if (kind == BattleKind.Elite)
            {
                qualities.Add(CardRarity.Common);
                qualities.Add(CardRarity.Common);
                qualities.Add(CardRarity.Rare);
            }
            else
            {
                qualities.Add(CardRarity.Common);
                qualities.Add(CardRarity.Common);
                qualities.Add(CardRarity.Common);
            }
        }
        else if (sector == 2)
        {
            if (kind == BattleKind.Elite)
            {
                qualities.Add(CardRarity.Rare);
                qualities.Add(CardRarity.Rare);
                qualities.Add(CardRarity.Rare);
            }
            else
            {
                for (int i = 0; i < OptionsPerPool; i++)
                {
                    qualities.Add(Random.Range(0, 100) < Sector2NormalLowWeight ? CardRarity.Common : CardRarity.Rare);
                }
            }
        }
        else
        {
            if (kind == BattleKind.Elite)
            {
                qualities.Add(CardRarity.Rare);
                qualities.Add(CardRarity.Rare);
                qualities.Add(CardRarity.Legendary);
            }
            else
            {
                for (int i = 0; i < OptionsPerPool; i++)
                {
                    qualities.Add(Random.Range(0, 100) < Sector3NormalLowWeight ? CardRarity.Common : CardRarity.Rare);
                }
            }
        }

        // 把 allCards 按品质分桶，方便按品质抽。
        List<CardData> commonPool = new List<CardData>();
        List<CardData> rarePool = new List<CardData>();
        List<CardData> legendaryPool = new List<CardData>();
        foreach (CardData card in allCards)
        {
            if (card == null)
            {
                continue;
            }
            // 第 12-10 小步：按 Ban 词条规则和不可获取标记过滤卡池。
            if (GameManager.Instance != null && !GameManager.Instance.IsCardAllowedByBan(card))
            {
                continue;
            }
            if (card.rarity == CardRarity.Legendary)
            {
                legendaryPool.Add(card);
            }
            else if (card.rarity == CardRarity.Rare)
            {
                rarePool.Add(card);
            }
            else
            {
                commonPool.Add(card);
            }
        }

        // 已抽出的程序，用来保证 3 个选项不重复。
        List<CardData> picked = new List<CardData>();
        // 顺序：先按要求的品质抽；该品质池不够就去别的品质池补。
        CardRarity[] fallbackOrder = { CardRarity.Common, CardRarity.Rare, CardRarity.Legendary };
        foreach (CardRarity wanted in qualities)
        {
            CardData chosen = PickUnusedFromPool(GetRarityPool(wanted, commonPool, rarePool, legendaryPool), picked);
            if (chosen == null)
            {
                // 要求的品质池不够了：按 低级→中级→高级 的顺序找还有剩的程序补上。
                foreach (CardRarity fallbackRarity in fallbackOrder)
                {
                    chosen = PickUnusedFromPool(GetRarityPool(fallbackRarity, commonPool, rarePool, legendaryPool), picked);
                    if (chosen != null)
                    {
                        break;
                    }
                }
            }
            if (chosen != null)
            {
                picked.Add(chosen);
            }
        }

        // 打乱选项顺序，避免“固定二低一中”的固定顺序让玩家觉得死板。
        for (int i = 0; i < picked.Count; i++)
        {
            int swapIndex = Random.Range(i, picked.Count);
            CardData temp = picked[i];
            picked[i] = picked[swapIndex];
            picked[swapIndex] = temp;
        }

        return picked;
    }

    /// <summary>
    /// 根据品质取出对应的程序池。
    /// 调用时机：PickProgramRewardCards 里按品质抽卡时调用。
    /// </summary>
    List<CardData> GetRarityPool(CardRarity rarity, List<CardData> commonPool, List<CardData> rarePool, List<CardData> legendaryPool)
    {
        if (rarity == CardRarity.Legendary)
        {
            return legendaryPool;
        }
        if (rarity == CardRarity.Rare)
        {
            return rarePool;
        }
        return commonPool;
    }

    /// <summary>
    /// 从指定池子里随机挑一个还没被选过的程序。
    /// 调用时机：PickProgramRewardCards 里为每个位置抽程序时调用。
    /// 参数 pool：候选池；参数 picked：已经选过的程序（要排除）。
    /// 返回值：挑中的程序；池子里没有可用的就返回 null。
    /// </summary>
    CardData PickUnusedFromPool(List<CardData> pool, List<CardData> picked)
    {
        List<CardData> available = new List<CardData>();
        foreach (CardData card in pool)
        {
            if (!picked.Contains(card))
            {
                available.Add(card);
            }
        }
        if (available.Count == 0)
        {
            return null;
        }
        return available[Random.Range(0, available.Count)];
    }

    /// <summary>
    /// 从一个列表里随机抽出 count 个不重复的项目。列表不够时，能抽多少就返回多少。
    /// 做法是复制一份列表，每次随机挑一个，挑中后从副本里删掉，保证不会抽到重复的。
    /// 参数 source：要抽的来源列表。参数 count：要抽几个。返回值：抽出来的新列表。
    /// 为什么要复制：直接从原列表删会改掉 Inspector 里的数据，复制一份才安全。
    /// </summary>
    List<T> PickRandomUniqueItems<T>(List<T> source, int count)
    {
        List<T> remainingItems = new List<T>(source);
        List<T> pickedItems = new List<T>();

        while (pickedItems.Count < count && remainingItems.Count > 0)
        {
            // Random.Range(0, 数量) 得到 0 到 “数量减 1” 的整数，正好对应列表的每个下标。
            int randomIndex = Random.Range(0, remainingItems.Count);
            pickedItems.Add(remainingItems[randomIndex]);
            remainingItems.RemoveAt(randomIndex);
        }

        return pickedItems;
    }
}
