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
    Rest,   // 休息区场景中
    Reward  // 战斗已经胜利、停在奖励界面（回到战斗场景直接打开奖励界面，不重新开打）
}

/// <summary>
/// 全局数据管理器（单例）。保存需要跨场景保留的数据：信用点、卡组（程序）、硬件装备。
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

    [Header("全局数据")]

    [Tooltip("信用点，玩家的货币。目前还没有获得途径，先保持 0。")]
    public int Credits = 0;

    [Tooltip("玩家的卡组，也就是已经选入的程序卡牌。奖励面板选中卡牌后会加进这里。")]
    public List<CardData> Deck = new List<CardData>();

    [Tooltip("玩家已经获得的硬件装备。奖励面板选中硬件后会加进这里。")]
    public List<EquipmentData> Hardwares = new List<EquipmentData>();

    [Header("开局卡组")]

    [Tooltip("一局开始时放进卡组的 10 张基础牌：5 张运行指令、5 张沙盒隔离。点开始游戏时复制一份进 Deck，这里的列表本身不会被改动。")]
    public List<CardData> startingDeck = new List<CardData>();

    [Header("当前战斗")]

    [Tooltip("当前这一场战斗是不是第三区域的大 Boss。由地图节点按钮在进入战斗前设置，战斗胜利时用来判断是否显示通关界面。")]
    public bool currentBattleIsFinalBoss = false;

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
    /// 开始新的一局。清空上一局留下的卡组和硬件，然后把 startingDeck 里的 10 张基础牌复制进卡组。
    /// 调用时机：玩家在主菜单点“开始游戏”时，由 MainMenuController 调用。
    /// 没有参数，也没有返回值。副作用：Deck 被重新填充，Hardwares 被清空。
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
        currentBattleIsFinalBoss = false;
        // 开始新一局：主菜单要显示“继续游戏”，并且记录从地图界面开始。
        hasActiveRun = true;
        resumePoint = ResumePoint.Map;
        savedRewardPools.Clear();
        showDefeatOnStart = false;
        ResetMapProgress();

        // 逐张复制，而不是 Deck = startingDeck。这样两个列表互不影响。
        foreach (CardData card in startingDeck)
        {
            if (card != null)
            {
                Deck.Add(card);
            }
        }

        if (Deck.Count != 10)
        {
            Debug.LogWarning("开局卡组应该是 10 张，目前是 " + Deck.Count + " 张。请检查 GameManager 的 startingDeck。");
        }
    }

    /// <summary>
    /// 清空整局的数据：卡组和硬件都清空。用于放弃本局、失败、重新入侵。
    /// 调用时机：玩家选择放弃本局、战斗失败、或通关后选择重新入侵时调用。
    /// 没有参数，也没有返回值。副作用：Deck 和 Hardwares 变为空。
    /// 注意：这个方法只清空，不会再放入 10 张基础牌。下次点“开始游戏”时由 StartNewRun 放入。
    /// 为什么清空后不立刻放卡：规则定的是“下次开始游戏再放进 10 张”，这样玩家在主菜单时卡组是空的，不会误以为还有旧卡。
    /// </summary>
    public void ResetRun()
    {
        Deck.Clear();
        Hardwares.Clear();
        Credits = 0;
        currentBattleIsFinalBoss = false;
        // 这一局结束了：不再有“继续游戏”，清楚记住的界面和奖励快照。
        hasActiveRun = false;
        resumePoint = ResumePoint.None;
        savedRewardPools.Clear();
        showDefeatOnStart = false;
        // 失败、放弃本局或通关后，地图进度也要一起清掉，下一局会重新生成一张新地图。
        ResetMapProgress();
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
        CompleteNode(completedNode);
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
