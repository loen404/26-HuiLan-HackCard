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

    [Tooltip("还没抽到的牌。战斗开始时从 GameManager.Deck 复制一份进来。")]
    public List<CardData> drawPile = new List<CardData>();

    [Tooltip("玩家现在手里的牌。回合开始时抽进来，打出或结束回合时离开。上限 10 张，是硬性上限。")]
    public List<CardData> hand = new List<CardData>();

    [Tooltip("已经打出、或回合结束时没打出的牌。抽牌堆不够时，这里的牌会被洗回抽牌堆。")]
    public List<CardData> discardPile = new List<CardData>();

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

        RemoveDeadEnemiesFromList();
        if (enemies.Count == 0)
        {
            Debug.LogError("BattleManager 没有接上任何怪物。请在 Inspector 的 enemies 里拖入怪物。");
            return;
        }

        PrepareDrawPileFromRun();
        EnterPlayerTurnStart();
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
                drawPile.Add(card);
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

        // 第 1 步：清零玩家护盾。保留比例默认为 0，所以会全部清零。
        player.ClearShieldForNewTurn();

        // 第 2 步：算力回满。
        player.CurrentCompute = player.MaxCompute;

        // 带宽先截断到上限，超出的部分直接消失，然后再恢复 1 点。
        // 为什么先截断：规则要求超出上限的带宽不能留到下一回合，否则带宽会一直攒着超过上限。
        player.CurrentBandwidth = Mathf.Min(player.CurrentBandwidth, player.MaxBandwidth);
        player.RestoreBandwidth(BandwidthRecoveredEachTurn);

        // 第 3 步：结算玩家身上的 buff 和毒，按施加顺序依次触发。
        SettleBuffs(player);

        // 玩家可能在毒伤中死亡，这时要立即判负，不继续后面的流程。
        if (player.IsDead)
        {
            EnterBattleLose();
            return;
        }

        // 第 4 步：抽牌。首回合 5 张，之后每回合 3 张。
        int drawCount = hasFirstTurnStarted ? NormalTurnDrawCount : FirstTurnDrawCount;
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

        // 第 6 步：回合结束。先把剩余手牌全部弃掉。
        // 目前没有“保留”效果，所以全部弃掉。保留效果以后加入时，会在这里跳过被保留的牌。
        discardPile.AddRange(hand);
        hand.Clear();

        // 召唤物依次行动。
        SummonsActAtTurnEnd();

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

        // 如果行动循环里配置了多条行动，就按顺序逐条执行；没配置时用测试兜底：攻击和防御交替。
        if (actions.Count == 0)
        {
            if (enemy.cycleIndex % 2 == 0)
            {
                // 测试兜底攻击：每层强化让自己的攻击伤害 +1。
                AttackSummonOrPlayer(FallbackAttackDamage + GetBuffStacks(enemy.buffs, BuffType.Strength));
            }
            else
            {
                enemy.GainShield(FallbackShieldGain);
            }

            enemy.cycleIndex++;
            return;
        }

        foreach (EnemyActionData action in actions)
        {
            if (action.intent == EnemyIntent.Attack)
            {
                // 每一段伤害都单独选目标：先打最早召唤的召唤物，召唤物没了再打玩家。
                // 溢出的伤害不会转给下一个召唤物，也不会转给玩家。
                // 强化 buff 只给怪物自己的攻击加伤害；召唤物伤害和蠕虫伤害都不受它影响。
                int hitCount = Mathf.Max(1, action.hitCount);
                int damage = action.amount + GetBuffStacks(enemy.buffs, BuffType.Strength);
                for (int hit = 0; hit < hitCount; hit++)
                {
                    AttackSummonOrPlayer(damage);
                }
            }
            else if (action.intent == EnemyIntent.Defend)
            {
                enemy.GainShield(action.amount);
            }
            else if (action.intent == EnemyIntent.Buff)
            {
                // 强化类意图按配置分派：给自己上正面强化，或者给玩家上负面削弱（只锁定玩家，不对召唤物施放）。
                // amount 填层数（没填时按旧行为给 1 层），durationTurns 填持续回合数，-1 表示不按时间消失（例如蠕虫）。
                int stacks = action.amount > 0 ? action.amount : 1;
                if (action.buffTarget == EnemyActionTarget.Player)
                {
                    player.AddBuff(action.buffType, stacks, action.durationTurns);
                    Debug.Log("怪物对玩家施加了 " + action.buffType + " " + stacks + " 层。");
                }
                else
                {
                    enemy.AddBuff(action.buffType, stacks, action.durationTurns);
                    Debug.Log("怪物给自己施加了 " + action.buffType + " " + stacks + " 层，持续 " + action.durationTurns + " 回合。");
                }
            }
            else
            {
                // 未知意图：具体效果按 specialId 分派。目前还没有分派表，先打印提示，不做任何事。
                Debug.LogWarning("未知意图还没有对应的效果，specialId = \"" + action.specialId + "\"。");
            }
        }

        // 行动循环向后移动一格，下回合就是下一个意图。
        enemy.cycleIndex++;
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
    void AttackSummonOrPlayer(int damage)
    {
        if (summons.Count > 0)
        {
            SummonUnit target = summons[0];
            target.health -= damage;
            Debug.Log("怪物攻击了召唤物【" + target.name + "】，造成 " + damage + " 点伤害。");

            // 召唤物生命归零就移除。溢出的伤害不会转给玩家。
            if (target.health <= 0)
            {
                summons.RemoveAt(0);
                Debug.Log("召唤物【" + target.name + "】被击毁。");
            }
            return;
        }

        player.TakeDamage(damage);
        Debug.Log("怪物攻击了玩家，造成 " + damage + " 点伤害。");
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
    /// 调用时机：玩家点手牌按钮或点目标怪物时，由界面调用。旧接口 TryPlayCard(card) 会转到这里，目标传 null。
    /// 参数 card：要打出的牌。参数 targetEnemy：单体目标，传 null 表示自动选最左边还活着的怪物。
    /// 返回值 bool：true 表示打出成功，false 表示被拒绝。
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

        if (!hand.Contains(card))
        {
            Debug.Log("手里没有这张牌。");
            return false;
        }

        bool hasEnoughResources = player.TryConsumeResources(card.computeCost, card.bandwidthCost);
        if (!hasEnoughResources)
        {
            Debug.Log("资源不足。");
            return false;
        }

        hand.Remove(card);
        discardPile.Add(card);

        ApplyCardEffects(card, targetEnemy);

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
    /// 调用时机：TryPlayCard 扣完资源、牌进入弃牌堆之后调用。
    /// 参数 card：正在打出的卡。参数 targetEnemy：玩家选中的单体目标，null 表示自动选。
    /// 为什么是按列表顺序：卡牌的效果有先后关系，比如先加护盾再造成伤害，和先伤害再加护盾结果不同，所以要按写的顺序来。
    /// </summary>
    void ApplyCardEffects(CardData card, EnemyStatus targetEnemy)
    {
        // 迁移过渡：如果卡还在用旧的 damage 和 defense 字段，没有 effects，就按旧字段结算。
        // 4 张卡迁移到 effects 之后，这段兼容代码会删掉。
        if (card.effects.Count == 0)
        {
            if (card.damage > 0)
            {
                DealDamageToTarget(card.damage, targetEnemy);
            }
            if (card.defense > 0)
            {
                player.GainShield(card.defense);
            }
            return;
        }

        foreach (CardEffect effect in card.effects)
        {
            ApplySingleEffect(effect, card, targetEnemy);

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
    /// 为什么用 switch：每种效果的处理完全不同，分开写比混在一起好读。
    /// </summary>
    void ApplySingleEffect(CardEffect effect, CardData card, EnemyStatus targetEnemy)
    {
        switch (effect.effectType)
        {
            case CardEffectType.Damage:
                DealDamageToTarget(effect.amount, targetEnemy);
                break;

            case CardEffectType.Shield:
                // 护盾永远加给玩家自己，不看目标类型。
                player.GainShield(effect.amount);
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

            default:
                Debug.LogWarning("遇到了未知的效果种类：" + effect.effectType);
                break;
        }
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
    /// 从敌人列表里选一个单体目标。优先用玩家选中的那个；它没选、或者选中的已经死了，就退回最左边还活着的怪物。
    /// 调用时机：结算单体伤害、单体毒时调用。
    /// 参数 preferredTarget：玩家选中的目标，可以为 null。
    /// 返回值：选中的怪物；没有怪物时返回 null。
    /// </summary>
    EnemyStatus PickSingleTarget(EnemyStatus preferredTarget)
    {
        if (preferredTarget != null && enemies.Contains(preferredTarget) && !preferredTarget.IsDead)
        {
            return preferredTarget;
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
                target.TakePoisonDamage(damage);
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
        if (summons.Count >= MaxSummonCount)
        {
            summons.RemoveAt(0);
            Debug.Log("召唤物已达上限，最早的召唤物被顶掉。");
        }

        SummonUnit unit = new SummonUnit
        {
            name = "召唤物",
            attack = effect.amount,
            health = effect.summonHealth,
            actionsLeft = effect.summonActions,
            summonOrder = nextSummonOrder
        };
        nextSummonOrder++;
        summons.Add(unit);

        Debug.Log("召唤了一个召唤物，攻击 " + unit.attack + "，生命 " + unit.health + "，可行动 " + unit.actionsLeft + " 次。");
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

            // 召唤物每次攻击都打当前最左边还活着的怪物。
            enemies[0].TakeDamage(unit.attack);
            unit.actionsLeft--;
            Debug.Log("召唤物【" + unit.name + "】攻击了最左边的怪物，造成 " + unit.attack + " 点伤害。");

            if (unit.actionsLeft <= 0)
            {
                summons.Remove(unit);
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

            CardData drawnCard = drawPile[0];
            drawPile.RemoveAt(0);

            // 手牌已满 10 张，这张牌直接进弃牌堆，不进手牌。
            if (hand.Count >= MaxHandSize)
            {
                discardPile.Add(drawnCard);
                Debug.Log("手牌已满 " + MaxHandSize + " 张，【" + drawnCard.cardName + "】直接进入弃牌堆。");
                continue;
            }

            hand.Add(drawnCard);
            Debug.Log("抽到了【" + drawnCard.cardName + "】。");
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
            CardData swappedCard = drawPile[i];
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
        if (enemy.patternCycle == null || enemy.patternCycle.Count == 0)
        {
            return null;
        }

        int turnIndex = enemy.cycleIndex % enemy.patternCycle.Count;
        return enemy.patternCycle[turnIndex];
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
                Debug.Log("怪物已被击败，从战场上移除。");
                enemies.RemoveAt(i);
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

    /// <summary>
    /// 玩家死亡，战斗失败。停在失败状态，不再开始下一回合。
    /// 调用时机：玩家生命归零的任何时刻，由调用方立即调用。
    /// 没有参数，也没有返回值。副作用：状态变为失败。
    /// 为什么立即停下：规则要求玩家死亡立即结束，后面的流程不能再执行。
    /// </summary>
    void EnterBattleLose()
    {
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
        int creditAmount = Random.Range(GetCreditMin(kind), GetCreditMax(kind) + 1);
        rewardPools.Add(RewardPool.CreateCreditPool(creditAmount));

        // 第 2 项：程序奖励三选一。品质规则按“区域 + 战斗类型”决定。
        List<CardData> cardOptions = PickProgramRewardCards(kind, sector);
        rewardPools.Add(RewardPool.CreateProgramPool(cardOptions));

        // 只有区域 Boss（一区、二区）才额外给 1 次硬件三选一。最终 Boss 不会走到这里（直接通关）。
        if (kind == BattleKind.Boss)
        {
            List<EquipmentData> equipmentOptions = PickRandomUniqueItems(allEquipments, OptionsPerPool);
            rewardPools.Add(RewardPool.CreateHardwarePool(equipmentOptions));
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
