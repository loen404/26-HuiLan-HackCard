using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 战斗进行到哪一步。同一时间只会处于下面一种状态。
/// 切换进某个状态时，做完该状态该做的事，再进入下一步。
/// </summary>
public enum BattleState
{
    PlayerTurnStart, // 玩家回合开始：算力回满、带宽恢复 1 点、抽 5 张牌
    PlayerTurn,      // 玩家出牌阶段，可以打牌或结束回合
    EnemyTurn,       // 敌人回合，执行已经预告过的意图
    BattleWin,       // 敌人生命归零，战斗胜利
    BattleLose       // 玩家生命归零，战斗失败
}

/// <summary>
/// 怪物准备做的动作类型。只表示攻击、防御或强化，不携带具体数值。
/// 同一意图的不同数值，以后再用略有差别的图标区分。测试怪目前只在攻击和防御之间轮换。
/// </summary>
public enum EnemyIntent
{
    Attack, // 攻击
    Defend, // 防御
    Buff    // 强化，例如给自己加攻击、加护盾以外的增益
}

/// <summary>
/// 一场战斗的流程控制。挂在场景里一个单独的空物体上，不要挂在玩家或敌人身上。
///
/// 状态按这个顺序循环：
/// 玩家回合开始 → 玩家出牌 → 玩家结束回合 → 敌人执行意图 → 再回到玩家回合开始。
/// 任意一方生命归零时，循环停在胜利或失败。
/// </summary>
public class BattleManager : MonoBehaviour
{
    [Header("战斗双方")]

    [Tooltip("场景里挂着 PlayerStatus 的玩家物体。")]
    public PlayerStatus player;

    [Tooltip("场景里挂着 EnemyStatus 的敌人物体。")]
    public EnemyStatus enemy;

    [Header("当前状态")]

    [Tooltip("战斗现在处于哪一步。运行时由状态机自己改，一般不用手动点。")]
    public BattleState currentState;

    [Tooltip("怪物下一回合准备做的事。玩家出牌期间就能看到。")]
    public EnemyIntent currentIntent = EnemyIntent.Attack;

    [Header("牌堆")]

    [Tooltip("还没抽到的牌。战斗开始前，把这局要用的卡牌数据拖进这个列表。")]
    public List<CardData> drawPile = new List<CardData>();

    [Tooltip("玩家现在手里的牌。回合开始时抽进来，打出或结束回合时离开。")]
    public List<CardData> hand = new List<CardData>();

    [Tooltip("已经打出、或回合结束时没打出的牌。牌库空了之后会洗回牌库。")]
    public List<CardData> discardPile = new List<CardData>();

    [Header("胜利奖励")]

    [Tooltip("程序奖池的卡牌来源。每个程序奖池会从这里随机抽 3 张不重复的卡。")]
    public List<CardData> allCards = new List<CardData>();

    [Tooltip("硬件奖池的装备来源。每个硬件奖池会从这里随机抽 3 件不重复的装备。")]
    public List<EquipmentData> allEquipments = new List<EquipmentData>();

    [Tooltip("本场战斗胜利后生成几个程序奖池。")]
    public int programPoolCount = 2;

    [Tooltip("本场战斗胜利后生成几个硬件奖池。")]
    public int hardwarePoolCount = 1;

    [Tooltip("奖励主面板，场景里挂着 RewardUIController 的物体。胜利时打开它。")]
    public RewardUIController rewardUI;

    const int CardsDrawnEachTurn = 5;
    const int BandwidthRecoveredEachTurn = 1;
    const int TestEnemyAttackDamage = 5;
    const int TestEnemyShieldGain = 5;

    // 每个奖池里有几个可选项，玩家从中三选一。
    const int OptionsPerPool = 3;

    /// <summary>
    /// 游戏开始时 Unity 会自动调用一次。这里检查引用，然后进入第一回合。
    /// </summary>
    void Start()
    {
        if (player == null || enemy == null)
        {
            Debug.LogError("BattleManager 还没接上玩家或敌人。");
            return;
        }

        EnterPlayerTurnStart();
    }

    /// <summary>
    /// 进入玩家回合开始：算力回满，带宽加 1（不超过上限），抽 5 张牌，然后进入出牌阶段。
    /// </summary>
    void EnterPlayerTurnStart()
    {
        currentState = BattleState.PlayerTurnStart;

        player.CurrentCompute = player.MaxCompute;
        player.RestoreBandwidth(BandwidthRecoveredEachTurn);
        DrawCards(CardsDrawnEachTurn);

        Debug.Log("玩家回合开始。算力已回满，带宽恢复 1 点，抽了 " + CardsDrawnEachTurn + " 张牌。");
        EnterPlayerTurn();
    }

    /// <summary>
    /// 进入出牌阶段，并预告怪物这一轮准备做什么。预告里不写具体数值。
    /// </summary>
    void EnterPlayerTurn()
    {
        currentState = BattleState.PlayerTurn;
        AnnounceEnemyIntent();
    }

    /// <summary>
    /// 给界面上的“结束回合”按钮调用。只有出牌阶段可以结束回合。
    /// 没打出的手牌送入弃牌堆，然后轮到敌人行动。
    /// 大纲还没规定手牌要不要保留；先弃掉，下一回合的 5 张牌才抽得出来。
    /// </summary>
    public void EndPlayerTurn()
    {
        if (currentState != BattleState.PlayerTurn)
        {
            return;
        }

        discardPile.AddRange(hand);
        hand.Clear();
        EnterEnemyTurn();
    }

    /// <summary>
    /// 敌人执行当前意图。攻击打玩家 5 点，防御给自己加 5 点护盾。
    /// 执行完换成另一种意图，再交回玩家回合开始。玩家被击败则停在失败。
    /// </summary>
    void EnterEnemyTurn()
    {
        currentState = BattleState.EnemyTurn;

        if (currentIntent == EnemyIntent.Attack)
        {
            player.TakeDamage(TestEnemyAttackDamage);
            Debug.Log("怪物发动攻击，造成 " + TestEnemyAttackDamage + " 点伤害。");

            if (player.IsDead)
            {
                EnterBattleLose();
                return;
            }
        }
        else
        {
            enemy.GainShield(TestEnemyShieldGain);
            Debug.Log("怪物进行防御，获得 " + TestEnemyShieldGain + " 点护盾。");
        }

        currentIntent = currentIntent == EnemyIntent.Attack ? EnemyIntent.Defend : EnemyIntent.Attack;
        EnterPlayerTurnStart();
    }

    /// <summary>
    /// 尝试打出一张牌。资源够、而且这张牌在手里，才会扣费并结算。
    /// 返回 true 表示已经打出；返回 false 表示这次出牌被拒绝。
    /// </summary>
    public bool TryPlayCard(CardData card)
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
            Debug.Log("资源不足");
            return false;
        }

        hand.Remove(card);
        discardPile.Add(card);

        if (card.damage > 0)
        {
            enemy.TakeDamage(card.damage);
        }

        if (card.defense > 0)
        {
            player.GainShield(card.defense);
        }

        Debug.Log(BuildPlayLog(card));

        if (enemy.IsDead)
        {
            EnterBattleWin();
        }

        return true;
    }

    /// <summary>
    /// 拼出打牌日志。伤害句式固定为“打出了【卡名】，造成 6 点伤害”。
    /// 只有防御时写获得护盾；两种都有时两句都写。
    /// </summary>
    string BuildPlayLog(CardData card)
    {
        string text = "打出了【" + card.cardName + "】";

        if (card.damage > 0 && card.defense > 0)
        {
            return text + "，造成 " + card.damage + " 点伤害，获得 " + card.defense + " 点护盾";
        }

        if (card.damage > 0)
        {
            return text + "，造成 " + card.damage + " 点伤害";
        }

        if (card.defense > 0)
        {
            return text + "，获得 " + card.defense + " 点护盾";
        }

        return text;
    }

    /// <summary>
    /// 从牌库顶抽指定张数。牌库空了就把弃牌堆洗回去。两边都空就停止。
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
            hand.Add(drawnCard);
            Debug.Log("抽到了【" + drawnCard.cardName + "】。");
        }
    }

    /// <summary>
    /// 牌库还有牌，或者弃牌堆也是空的，就什么都不做。
    /// 只有牌库空了且弃牌堆有牌时，才把弃牌全部移回牌库并打乱。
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
        Debug.Log("弃牌堆已洗回牌库。");
    }

    /// <summary>
    /// 打乱牌库顺序。从最后一张开始，每次和前面的随机一张交换。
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
    /// 在控制台预告怪物意图，不写出攻击或护盾的具体数字。
    /// </summary>
    void AnnounceEnemyIntent()
    {
        if (currentIntent == EnemyIntent.Attack)
        {
            Debug.Log("怪物正在准备攻击...");
        }
        else
        {
            Debug.Log("怪物正在准备防御...");
        }
    }

    /// <summary>
    /// 敌人被击败。停在胜利状态，打印提示，生成本场的全部奖池，然后打开奖励主面板。
    /// 不切换场景，玩家在面板里选择奖池、做出选择后，由奖励面板负责返回地图。
    /// </summary>
    void EnterBattleWin()
    {
        currentState = BattleState.BattleWin;
        Debug.Log("战斗胜利！");

        if (rewardUI == null)
        {
            Debug.LogError("BattleManager 还没接上奖励主面板 rewardUI，无法显示奖励。");
            return;
        }

        List<RewardPool> rewardPools = CreateRewardPools();
        rewardUI.Show(rewardPools);
    }

    /// <summary>
    /// 按配置生成本场战斗的全部奖池。程序奖池从 allCards 抽卡，硬件奖池从 allEquipments 抽装备。
    /// 每个奖池独立抽 3 个选项，生成后就固定下来，之后不会再变。
    /// </summary>
    List<RewardPool> CreateRewardPools()
    {
        List<RewardPool> rewardPools = new List<RewardPool>();

        for (int programIndex = 0; programIndex < programPoolCount; programIndex++)
        {
            List<CardData> cardOptions = PickRandomUniqueItems(allCards, OptionsPerPool);
            rewardPools.Add(RewardPool.CreateProgramPool(cardOptions));
        }

        for (int hardwareIndex = 0; hardwareIndex < hardwarePoolCount; hardwareIndex++)
        {
            List<EquipmentData> equipmentOptions = PickRandomUniqueItems(allEquipments, OptionsPerPool);
            rewardPools.Add(RewardPool.CreateHardwarePool(equipmentOptions));
        }

        return rewardPools;
    }

    /// <summary>
    /// 从一个列表里随机抽出 count 个不重复的项目。列表不够时，能抽多少就返回多少。
    /// 做法是复制一份列表，每次随机挑一个，挑中后从副本里删掉，保证不会抽到重复的。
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

    /// <summary>
    /// 玩家被击败。停在失败，不再开始下一回合。
    /// </summary>
    void EnterBattleLose()
    {
        currentState = BattleState.BattleLose;
        Debug.Log("战斗失败。");
    }
}
