using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 一个区域的地图设置。每个区域的层数、开头保护层数、各类节点的权重和数量约束都可能不同，所以单独放在这个类里。
/// [System.Serializable] 让 Unity 在 Inspector 里显示这些字段。这个类不继承 MonoBehaviour，只保存数据。
/// 修改规则和权重后，要同步修改 MapScene 里 MapManager 上 MapGenerator 组件保存的数值，否则运行时还是用场景里保存的旧数据。
/// </summary>
[System.Serializable]
public class SectorSettings
{
    [Tooltip("这个区域一共有多少层，包括最后一层 Boss。普通层每层左右两个节点，Boss 层只有一个节点；第一、第二区域的第 1 层是单节点奖励层。")]
    public int nodeCount;

    [Tooltip("开头有几层只能出普通战斗或未知事件。区域 1 设为 3，其他区域设为 1。第 1 层被固定规则单独处理，不受这个字段影响。")]
    public int safeOpeningNodeCount;

    [Tooltip("普通战斗的权重。四种权重加起来是总权重，某种节点的概率等于它的权重除以总权重。")]
    public int battleWeight;

    [Tooltip("精英战斗的权重。开头保护的层会把它当作 0，该层不会抽到精英。")]
    public int eliteWeight;

    [Tooltip("未知事件的权重。")]
    public int eventWeight;

    [Tooltip("事件节点内部抽出“普通事件”的权重。和下面两个权重相加应为 100。这份分类只在开发内部使用，不显示给玩家。")]
    public int normalEventWeight = 80;

    [Tooltip("事件节点内部抽出“高风险事件”的权重（只在开发内部使用，不显示给玩家）。")]
    public int highRiskEventWeight = 10;

    [Tooltip("事件节点内部抽出“高收益事件”的权重（只在开发内部使用，不显示给玩家）。")]
    public int highRewardEventWeight = 10;

    [Tooltip("休息区的权重。开头保护的层会把它当作 0，该层不会抽到休息。")]
    public int restWeight;

    [Tooltip("这个区域休息区的数量下限（固定层里的休息也算在内）。生成时会保底至少这么多休息。")]
    public int minRestCount;

    [Tooltip("这个区域休息区的数量上限（固定层里的休息也算在内）。到达上限后，其余层不会再随机出休息。")]
    public int maxRestCount;

    [Tooltip("这个区域精英战斗的数量下限。生成时会保底至少这么多精英。")]
    public int minEliteCount;

    [Tooltip("这个区域精英战斗的数量上限。到达上限后，其余层不会再随机出精英。")]
    public int maxEliteCount;

    [Tooltip("这个区域里至少出现一种普通战斗。0 和 1 都表示至少要有 1 个普通战斗。")]
    public int minBattleCount;

    [Tooltip("这个区域里至少出现一次未知事件。0 和 1 都表示至少要有 1 个未知事件。")]
    public int minEventCount;

    [Tooltip("保底休息要落在哪一层到哪一层之间（用于第三区域“第 6 到第 9 层之间至少再出现一个休息”）。填 0 和 0 表示不使用这个保底范围，只看 minRestCount。")]
    public int guaranteedRestMinFloor;

    [Tooltip("保底休息范围的上限层。和 guaranteedRestMinFloor 一起使用，填 0 和 0 表示不使用这个保底范围。")]
    public int guaranteedRestMaxFloor;
}

/// <summary>
/// 爬塔地图生成器。挂在 MapManager 空物体上，为本局的三个区域生成双线路地图（每层左右各一个节点，Boss 层只有一个节点），
/// 并把生成好的节点写进 GameManager.mapNodes 跨场景保存。
///
/// 生成规则（设计者已确认）：
/// 0. 第一、第二区域的第 1 层只有一个奖励节点（Reward）；原来的生成规则整体往后顺延 1 层（第 2 层等于原来的第 1 层，以此类推）；
///    第三区域没有奖励节点，规则不变。
/// 1. 第 1 层固定：一区是“普通战斗 + 未知事件”；二区、三区是“休息 + 非休息”，非休息只会是普通战斗或未知事件。
/// 2. 同一层左右两个节点类型不能相同（同层不能重复）。
/// 3. 休息不能连续出现：同一层不能两个都是休息；前一层有休息时，下一层两路都不能是休息。
/// 4. 不能连续三层的所有节点全是普通战斗或精英战斗（Boss 层、奖励层不算）。
/// 5. 各区休息数量：一区只能 1 个；二区 2~3 个；三区 2~3 个。
/// 6. 各区精英数量：一区 1~2 个；二区 2~5 个；三区 3~6 个。
/// 7. 三区除首层休息外，第 6~9 层之间至少再出现一个休息。
/// 8. 每个区域（除 Boss 层外）至少各出现一个普通战斗、未知事件、精英战斗。
/// 9. 一区原第 2~3 层（顺延后为第 3~4 层）受开头保护，只出普通战斗或未知事件。
///
/// 做法是“逐层生成 + 当场遵守能当场判断的约束 + 生成完整区域后统一校验，不满足就整区重抽”，
/// 重抽次数有上限 MaxGenerateAttempts，避免死循环。
///
/// 和哪些脚本配合：SectorSettings（同文件，每个区域的设置），MapNode（每个节点的数据），
/// MapUIController（同一个物体上，读取 GameManager.mapNodes 生成按钮），
/// GameManager（保存整张地图和当前进度；只有它说“还没生成过地图”时这里才会重新生成）。
/// </summary>
public class MapGenerator : MonoBehaviour
{
    // 整张地图一共有几个区域。区域数量固定为 3，所以用常量，不放进 Inspector。
    public const int TotalSectorCount = 3;

    // 单个区域最多尝试生成多少次。约束比较紧时随机可能连续失败，重抽有限次数就够了，避免卡死游戏。
    const int MaxGenerateAttempts = 2000;

    [Header("区域 1：8 层（含 Boss），第 1 层为奖励节点，原规则顺延，前 3 个规则层只出普通战斗或事件，休息只能是 1 个，精英 1~2 个")]
    public SectorSettings sector1Settings = new SectorSettings
    {
        nodeCount = 8,
        safeOpeningNodeCount = 3,
        battleWeight = 55,
        eliteWeight = 10,
        eventWeight = 25,
        normalEventWeight = 80,
        highRiskEventWeight = 10,
        highRewardEventWeight = 10,
        restWeight = 10,
        minRestCount = 1,
        maxRestCount = 1,
        minEliteCount = 1,
        maxEliteCount = 2,
        minBattleCount = 0,
        minEventCount = 0,
        guaranteedRestMinFloor = 0,
        guaranteedRestMaxFloor = 0
    };

    [Header("区域 2：10 层（含 Boss），第 1 层为奖励节点，原规则顺延，休息 2~3 个，精英 2~5 个")]
    public SectorSettings sector2Settings = new SectorSettings
    {
        nodeCount = 10,
        safeOpeningNodeCount = 1,
        battleWeight = 45,
        eliteWeight = 20,
        eventWeight = 20,
        normalEventWeight = 60,
        highRiskEventWeight = 20,
        highRewardEventWeight = 20,
        restWeight = 15,
        minRestCount = 2,
        maxRestCount = 3,
        minEliteCount = 2,
        maxEliteCount = 5,
        minBattleCount = 0,
        minEventCount = 0,
        guaranteedRestMinFloor = 0,
        guaranteedRestMaxFloor = 0
    };

    [Header("区域 3：10 层（含 Boss），休息 2~3 个且第 6~9 层至少再有 1 个，精英 3~6 个")]
    public SectorSettings sector3Settings = new SectorSettings
    {
        nodeCount = 10,
        safeOpeningNodeCount = 1,
        battleWeight = 40,
        eliteWeight = 25,
        eventWeight = 20,
        normalEventWeight = 50,
        highRiskEventWeight = 25,
        highRewardEventWeight = 25,
        restWeight = 15,
        minRestCount = 2,
        maxRestCount = 3,
        minEliteCount = 3,
        maxEliteCount = 6,
        minBattleCount = 0,
        minEventCount = 0,
        guaranteedRestMinFloor = 6,
        guaranteedRestMaxFloor = 9
    };

    // 整张地图的节点，顺序是从区域 1 第 1 层开始，到区域 3 的最终 Boss 结束。
    // 只在脚本内部修改，外部通过 GetAllNodes() 读取。
    private List<MapNode> allNodes = new List<MapNode>();

    /// <summary>
    /// 物体初始化时 Unity 自动调用一次。如果此时 GameManager 已经存在，就提前生成地图，
    /// 让 MapUIController 的 Start 拿到现成的数据；如果 GameManager 还没执行 Awake（例如直接运行 MapScene 时
    /// Unity 先执行了 MapManager 的 Awake），这里先不报错，交给 MapUIController.Start 里再调用 EnsureMapGenerated 兜底。
    /// 为什么先判断 GameManager 是否存在：场景里多个物体的 Awake 顺序不固定，等 Start 时所有 Awake 都已经执行完，
    /// 那边再生成一定能拿到 GameManager，也不会在控制台留下误导性的报错。
    /// </summary>
    void Awake()
    {
        if (GameManager.Instance != null)
        {
            EnsureMapGenerated();
        }
    }

    /// <summary>
    /// 确保本局地图已经生成。第一次进入地图场景（或新开一局）时生成三个区域并写进 GameManager；
    /// 本局已经生成过就直接沿用旧地图，不重新随机。
    /// 调用时机：Awake 时调用；MapUIController 需要时也可以调用一次做兜底。
    /// 没有参数，也没有返回值。副作用：GameManager.mapGenerated 变为 true，GameManager.mapNodes 写入全部节点。
    /// 为什么要把地图存进 GameManager 而不是留在本脚本的字段里：MapScene 每次从战斗回来都会重新加载，
    /// MapManager 上的脚本也会重新创建；只有 GameManager 是跨场景保留的，存在它那里节点才不会刷新。
    /// </summary>
    public void EnsureMapGenerated()
    {
        if (GameManager.Instance == null)
        {
            Debug.LogError("MapScene 里没有 GameManager，无法保存地图进度。请在场景里放一个挂着 GameManager 的物体。");
            return;
        }

        if (GameManager.Instance.mapGenerated && GameManager.Instance.mapNodes.Count > 0)
        {
            // 把 GameManager 里的整张地图同步回本脚本的 allNodes，保证 GetAllNodes 也能拿到和界面一致的数据。
            allNodes.Clear();
            allNodes.AddRange(GameManager.Instance.mapNodes);
            Debug.Log("本局地图已经生成过，直接沿用，不刷新。");
            return;
        }

        GenerateMap();
    }

    /// <summary>
    /// 生成整张地图。每次调用都会先清空 GameManager 里的旧节点，再依次生成三个区域，写入 GameManager 并打印到控制台。
    /// 调用时机：只有本局还没生成过地图时，由 EnsureMapGenerated 调用。
    /// 没有参数，也没有返回值。副作用：GameManager.mapNodes 被整张地图覆盖，mapGenerated 设为 true。
    /// </summary>
    public void GenerateMap()
    {
        if (GameManager.Instance == null)
        {
            Debug.LogError("MapGenerator 找不到 GameManager，地图没有保存。");
            return;
        }

        allNodes.Clear();

        // 按固定顺序 1、2、3 生成，后面的区域不会影响前面的区域，三个区域各自独立满足自己的约束。
        for (int sectorNumber = 1; sectorNumber <= TotalSectorCount; sectorNumber++)
        {
            List<MapNode> sectorNodes = GenerateSectorWithRetry(sectorNumber);
            allNodes.AddRange(sectorNodes);
        }

        // 先清空再整份复制，避免和 GameManager 里的列表变成同一个引用而互相影响。
        GameManager.Instance.mapNodes.Clear();
        GameManager.Instance.mapNodes.AddRange(allNodes);
        GameManager.Instance.mapGenerated = true;

        PrintMapToConsole();
    }

    /// <summary>
    /// 生成一个区域，如果生成结果没通过全部约束就整区重抽，最多重试 MaxGenerateAttempts 次。
    /// 调用时机：GenerateMap 里对每个区域调用一次。
    /// 参数 sectorNumber：区域编号 1 到 3。返回值：这个区域按层数从低到高排好的节点列表。
    /// 为什么用重抽而不是逐层强行修补：数量保底（休息下限、精英下限、三类各至少一个）要整区生成后才知道有没有满足，
    /// 重抽代码直观，也不会因为硬塞节点破坏“同层不重复”“连续休息”等其他规则。
    /// </summary>
    List<MapNode> GenerateSectorWithRetry(int sectorNumber)
    {
        SectorSettings settings = GetSectorSettings(sectorNumber);
        List<MapNode> lastAttempt = null;

        for (int attempt = 0; attempt < MaxGenerateAttempts; attempt++)
        {
            lastAttempt = CreateSectorOnce(sectorNumber, settings);
            if (IsSectorValid(sectorNumber, settings, lastAttempt))
            {
                return lastAttempt;
            }
        }

        Debug.LogError("区域 " + sectorNumber + " 在 " + MaxGenerateAttempts + " 次尝试后仍未满足全部地图约束，已使用最后一次生成结果。请检查 SectorSettings 的权重和 min/max 约束是否互相冲突。");
        return lastAttempt;
    }

    /// <summary>
    /// 一次性逐层生成一个区域的全部节点。生成过程中会遵守所有能当场判断的约束：
    /// 首层固定、开头保护、同层不重复、休息不连续、休息/精英上限、连续三层全战斗时强制打断、三区 6~9 层保底休息。
    /// 数量下限（休息保底、精英保底、三类至少各一个）交给 IsSectorValid 统一校验，不满足就让外层重抽。
    /// 调用时机：GenerateSectorWithRetry 每次尝试时调用。
    /// 参数 sectorNumber：区域编号。参数 settings：这个区域的设置。返回值：按层数从低到高排好的节点列表。
    /// </summary>
    List<MapNode> CreateSectorOnce(int sectorNumber, SectorSettings settings)
    {
        List<MapNode> sectorNodes = new List<MapNode>();

        if (settings.nodeCount < 2)
        {
            Debug.LogWarning("区域 " + sectorNumber + " 的节点数至少要是 2：第 1 层是普通节点，最后一个是 Boss。");
        }

        // 先决定“保底休息”落在哪一层（只有配置了 guaranteedRestMinFloor/MaxFloor 的区域才启用，目前是三区 6~9 层）。
        // 在范围内随机挑一层，再随机决定休息放在左路还是右路，让每局保底休息的位置不完全固定。
        int guaranteedRestFloor = PickGuaranteedRestFloor(settings);
        int guaranteedRestLane = Random.Range(0, 2);

        int restCount = 0;                    // 已经放下的休息数量（包含首层固定休息）
        int eliteCount = 0;                   // 已经放下的精英数量
        bool previousFloorHadRest = false;    // 上一层是否有休息，用来防止连续两层出现休息
        int consecutiveCombatFloors = 0;      // 连续多少层的所有节点都是普通战斗/精英，到 2 时下一层必须打断

        // 第 10 步奖励节点：第一、第二区域第 1 层只有一个奖励节点（lane 固定为 0）。
        // 为什么用单独的分支而不是混进左右两路：这一层没有左右分路，只有一个节点，其余层规则整体往后顺延 1 层。
        bool hasRewardFloor = sectorNumber == 1 || sectorNumber == 2;

        for (int floorInSector = 1; floorInSector <= settings.nodeCount; floorInSector++)
        {
            if (floorInSector == settings.nodeCount)
            {
                // Boss 层只有一个 Boss 节点，lane 固定为 0，不做左右分路，也不算战斗/精英层。
                sectorNodes.Add(new MapNode(NodeType.Boss, sectorNumber, floorInSector, 0));
                break;
            }

            if (hasRewardFloor && floorInSector == 1)
            {
                // 奖励节点层：只生成一个奖励节点，不算休息/精英/战斗层，也不影响后面的连续规则计数。
                sectorNodes.Add(new MapNode(NodeType.Reward, sectorNumber, floorInSector, 0));
                continue;
            }

            // 原来的层号：第一、第二区域因为第 1 层插入了奖励节点，后续所有层顺延 1 层，
            // 所以“原来的第 1 层”现在是第 2 层，“原来的第 2 层”现在是第 3 层，以此类推。
            // 第三区域没有奖励节点，层号保持不变。
            int originalFloor = hasRewardFloor ? floorInSector - 1 : floorInSector;

            NodeType leftType;
            NodeType rightType;

            // 原来的第 1 层是固定规则层，按区域直接决定（顺延后：一区/二区是第 2 层，三区仍是第 1 层）。
            if (originalFloor == 1)
            {
                if (sectorNumber == 1)
                {
                    // 一区首层：一个普通战斗、一个未知事件，左右随机。
                    if (Random.Range(0, 2) == 0)
                    {
                        leftType = NodeType.Battle;
                        rightType = NodeType.Event;
                    }
                    else
                    {
                        leftType = NodeType.Event;
                        rightType = NodeType.Battle;
                    }
                }
                else
                {
                    // 二区、三区首层：一个休息、一个非休息（非休息只会是普通战斗或未知事件），左右随机。
                    NodeType nonRestType = PickBattleOrEvent(settings);
                    if (Random.Range(0, 2) == 0)
                    {
                        leftType = NodeType.Rest;
                        rightType = nonRestType;
                    }
                    else
                    {
                        leftType = nonRestType;
                        rightType = NodeType.Rest;
                    }
                }
            }
            else if (floorInSector == guaranteedRestFloor)
            {
                // 三区保底休息层：一路强制是休息，另一路从普通战斗/精英/事件里抽（不抽休息，也就不会同层重复）。
                NodeType otherType = PickNonRestType(settings, eliteCount);
                if (guaranteedRestLane == 0)
                {
                    leftType = NodeType.Rest;
                    rightType = otherType;
                }
                else
                {
                    leftType = otherType;
                    rightType = NodeType.Rest;
                }
            }
            else
            {
                // 普通层：先算清楚这一层哪些类型允许出现，再分别抽左右两路，并保证左右不同。
                // 开头保护按“原来的层号”判断，顺延后跟着一起往后挪 1 层。
                bool isSafeOpening = originalFloor <= settings.safeOpeningNodeCount;

                // 如果保底层在下一层，本层不能出休息，否则会和下一层的强制休息连在一起。
                bool nextFloorIsGuaranteedRest = guaranteedRestFloor > 0 && floorInSector == guaranteedRestFloor - 1;

                // 如果设置了保底休息，且现在还没走到保底层，要给保底层预留一个休息名额，
                // 避免前面随机把 maxRestCount 名额用完，保底层再加一个就超过上限。
                int reservedRestSlot = (guaranteedRestFloor > 0 && floorInSector < guaranteedRestFloor) ? 1 : 0;

                bool canRest = !isSafeOpening
                    && !previousFloorHadRest
                    && !nextFloorIsGuaranteedRest
                    && restCount < settings.maxRestCount - reservedRestSlot;

                bool canElite = !isSafeOpening && eliteCount < settings.maxEliteCount;
                bool canBattle = true;
                bool canEvent = true;

                // 如果前两层每层所有节点都是战斗/精英，这一层必须至少有一路不是战斗/精英，否则会出现连续三层全战斗。
                bool mustBreakCombatChain = consecutiveCombatFloors >= 2;
                if (mustBreakCombatChain)
                {
                    // 先抽一路“非战斗类”（事件或休息），另一路再从所有允许类型里抽，并且不能和这一路相同。
                    NodeType nonCombatType = PickNonCombatType(settings, canRest);
                    NodeType otherType = PickWeightedType(
                        settings,
                        canBattle && nonCombatType != NodeType.Battle,
                        canElite && nonCombatType != NodeType.Elite,
                        nonCombatType != NodeType.Event,
                        canRest && nonCombatType != NodeType.Rest);

                    if (Random.Range(0, 2) == 0)
                    {
                        leftType = nonCombatType;
                        rightType = otherType;
                    }
                    else
                    {
                        leftType = otherType;
                        rightType = nonCombatType;
                    }
                }
                else
                {
                    // 普通情况：先抽左路，再在排除左路类型后抽右路，保证同层不重复。
                    leftType = PickWeightedType(settings, canBattle, canElite, canEvent, canRest);
                    rightType = PickWeightedType(
                        settings,
                        canBattle && leftType != NodeType.Battle,
                        canElite && leftType != NodeType.Elite,
                        leftType != NodeType.Event,
                        canRest && leftType != NodeType.Rest);
                }
            }

            // 这一层确定后，更新休息/精英数量以及连续休息、连续全战斗的标记，供后面的层使用。
            if (leftType == NodeType.Rest) restCount++;
            if (rightType == NodeType.Rest) restCount++;
            if (leftType == NodeType.Elite) eliteCount++;
            if (rightType == NodeType.Elite) eliteCount++;

            bool currentFloorHasRest = leftType == NodeType.Rest || rightType == NodeType.Rest;
            bool currentFloorAllCombat = IsCombatType(leftType) && IsCombatType(rightType);
            if (currentFloorAllCombat)
            {
                consecutiveCombatFloors++;
            }
            else
            {
                consecutiveCombatFloors = 0;
            }
            previousFloorHadRest = currentFloorHasRest;

            // 事件节点：在地图生成时就把内部层级随机好并写进节点，之后进入事件只读不改，
            // 这样“暂时退出再继续游戏”回到事件时层级不会变，符合奖池固定不刷新的设计原则。
            // 一区第 1 层的固定事件强制为普通事件，避免开局第一次就撞上高风险或高收益，破坏新手引导。
            MapNode leftNode = new MapNode(leftType, sectorNumber, floorInSector, 0);
            MapNode rightNode = new MapNode(rightType, sectorNumber, floorInSector, 1);
            AssignEventTier(leftNode, settings);
            AssignEventTier(rightNode, settings);
            sectorNodes.Add(leftNode);
            sectorNodes.Add(rightNode);
        }

        // 整个区域的事件层级都定好后，再给每个事件节点抽一个具体事件编号（同区域同档不重复，池子不够才允许重复）。
        // 放在区域生成最后统一抽：这样能看到本区域已经用过哪些事件，保证同一区域内的事件内容不重复。
        AssignEventIds(sectorNodes);

        return sectorNodes;
    }

    /// <summary>
    /// 给一个区域里所有事件节点抽好具体事件编号，写进 node.eventId。
    /// 调用时机：CreateSectorOnce 在区域节点全部生成后调用一次。
    /// 参数 sectorNodes：这个区域的节点列表。副作用：修改其中事件节点的 eventId。
    /// 规则：同一区域内尽量不重复（同一个事件编号只用一次）；如果某个层级的事件池已经用完，才允许在这个层级里重复抽。
    /// 不同区域之间允许重复（池子只有 16 个，而三个区域可能有 20 多个事件节点）。
    /// 为什么在这里抽而不是进入事件时再抽：地图生成时就定好并写进 MapNode，暂时退出再继续游戏时不会重新抽，
    /// 也不会因为随机导致“地图上两个事件是同一个”。
    /// </summary>
    void AssignEventIds(List<MapNode> sectorNodes)
    {
        if (sectorNodes == null)
        {
            return;
        }

        // 记录本区域已经用过的事件编号。
        HashSet<string> usedIds = new HashSet<string>();

        foreach (MapNode node in sectorNodes)
        {
            if (node == null || node.type != NodeType.Event)
            {
                continue;
            }

            List<EventDefinition> pool = EventCatalog.GetEventsByTier(node.eventTier);
            if (pool == null || pool.Count == 0)
            {
                node.eventId = "";
                continue;
            }

            // 先挑本区域还没用过的事件。
            List<EventDefinition> available = new List<EventDefinition>();
            foreach (EventDefinition definition in pool)
            {
                if (definition != null && !usedIds.Contains(definition.id))
                {
                    available.Add(definition);
                }
            }

            // 池子用完了就退回到整个层级池里抽（允许重复）。
            List<EventDefinition> candidates = available.Count > 0 ? available : pool;
            EventDefinition picked = candidates[Random.Range(0, candidates.Count)];
            node.eventId = picked.id;
            usedIds.Add(picked.id);
        }
    }

    /// <summary>
    /// 给一个事件节点随机（或强制）内部层级并写进 node.eventTier。
    /// 调用时机：CreateSectorOnce 每生成一层左右两个节点后，对每个节点调用一次。
    /// 参数 node：刚创建好的节点（非事件节点会被直接跳过，eventTier 保持默认 Normal）。
    /// 参数 settings：这个区域的设置（三档事件权重）。
    /// 副作用：修改 node.eventTier。非事件节点不做任何处理。
    /// 为什么一区第 1 层要强制普通：设计者要求新手区第一个事件一定是普通事件，避免开局就出高风险/高收益。
    /// </summary>
    void AssignEventTier(MapNode node, SectorSettings settings)
    {
        if (node == null || node.type != NodeType.Event)
        {
            return;
        }

        // 一区原来的第 1 层（顺延后现在是第 2 层）的固定事件强制普通。
        // 为什么是第 2 层：第一区域第 1 层现在是奖励节点，原来的首层规则整体顺延了 1 层。
        if (node.sector == 1 && node.floorInSector == 2)
        {
            node.eventTier = EventTier.Normal;
            return;
        }

        node.eventTier = RollEventTier(settings);
    }

    /// <summary>
    /// 按区域的三档权重随机一个事件层级。
    /// 调用时机：AssignEventTier 里需要随机时调用。
    /// 参数 settings：区域设置（normalEventWeight / highRiskEventWeight / highRewardEventWeight）。
    /// 返回值：抽中的层级。
    /// 为什么三个权重都按总和算：它们不一定要严格等于 100，总和为 0 时退回普通事件，避免除零或抽不出东西。
    /// </summary>
    EventTier RollEventTier(SectorSettings settings)
    {
        int normalWeight = Mathf.Max(0, settings.normalEventWeight);
        int highRiskWeight = Mathf.Max(0, settings.highRiskEventWeight);
        int highRewardWeight = Mathf.Max(0, settings.highRewardEventWeight);
        int totalWeight = normalWeight + highRiskWeight + highRewardWeight;

        if (totalWeight <= 0)
        {
            return EventTier.Normal;
        }

        int roll = Random.Range(0, totalWeight);
        if (roll < normalWeight)
        {
            return EventTier.Normal;
        }

        roll -= normalWeight;
        if (roll < highRiskWeight)
        {
            return EventTier.HighRisk;
        }

        return EventTier.HighReward;
    }

    /// <summary>
    /// 决定保底休息要落在哪一层。只有设置了 guaranteedRestMinFloor 和 guaranteedRestMaxFloor 且范围有效时才启用。
    /// 调用时机：CreateSectorOnce 开始生成前调用一次。
    /// 参数 settings：区域设置。返回值：随机选中的保底层数；没有配置范围或范围无效时返回 -1。
    /// 为什么在范围内随机：三区保底休息规定在第 6~9 层，随机位置让每局地图不一样。
    /// </summary>
    int PickGuaranteedRestFloor(SectorSettings settings)
    {
        int minFloor = Mathf.Max(2, settings.guaranteedRestMinFloor);
        int maxFloor = Mathf.Min(settings.nodeCount - 1, settings.guaranteedRestMaxFloor);
        if (settings.guaranteedRestMinFloor <= 0 || settings.guaranteedRestMaxFloor <= 0 || minFloor > maxFloor)
        {
            return -1;
        }

        return Random.Range(minFloor, maxFloor + 1);
    }

    /// <summary>
    /// 按权重从“当前允许的类型”里抽一个节点类型。不允许的类型权重按 0 处理，所以不会被抽到。
    /// 调用时机：普通层生成左路、右路，以及打断连续战斗链时生成另一路。
    /// 参数 settings：区域设置。参数 allowBattle/allowElite/allowEvent/allowRest：这一路是否允许出现对应类型。
    /// 返回值：抽中的节点类型。如果所有允许类型的权重加起来是 0，就按 事件 > 普通战斗 > 精英 的顺序挑一个允许的类型兜底。
    /// </summary>
    NodeType PickWeightedType(SectorSettings settings, bool allowBattle, bool allowElite, bool allowEvent, bool allowRest)
    {
        int battleWeight = allowBattle ? settings.battleWeight : 0;
        int eliteWeight = allowElite ? settings.eliteWeight : 0;
        int eventWeight = allowEvent ? settings.eventWeight : 0;
        int restWeight = allowRest ? settings.restWeight : 0;

        int totalWeight = battleWeight + eliteWeight + eventWeight + restWeight;
        if (totalWeight <= 0)
        {
            if (allowEvent) return NodeType.Event;
            if (allowBattle) return NodeType.Battle;
            if (allowElite) return NodeType.Elite;
            return NodeType.Rest;
        }

        int roll = Random.Range(0, totalWeight);
        if (roll < battleWeight)
        {
            return NodeType.Battle;
        }

        roll -= battleWeight;
        if (roll < eliteWeight)
        {
            return NodeType.Elite;
        }

        roll -= eliteWeight;
        if (roll < eventWeight)
        {
            return NodeType.Event;
        }

        return NodeType.Rest;
    }

    /// <summary>
    /// 从“非战斗类”里抽一个类型，用于打断连续三层全战斗：只会在未知事件和休息里选。
    /// 调用时机：连续两层全是战斗/精英时，当前层先抽一路非战斗类型。
    /// 参数 canRest：当前是否允许出现休息（受开头保护、上一层的休息、数量上限、下一层保底休息影响）。
    /// 返回值：未知事件或休息；不允许休息时固定返回未知事件。
    /// </summary>
    NodeType PickNonCombatType(SectorSettings settings, bool canRest)
    {
        if (!canRest)
        {
            return NodeType.Event;
        }

        int total = settings.eventWeight + settings.restWeight;
        if (total <= 0)
        {
            return NodeType.Event;
        }

        return Random.Range(0, total) < settings.eventWeight ? NodeType.Event : NodeType.Rest;
    }

    /// <summary>
    /// 从普通战斗或未知事件里抽一个。用于二、三区首层的“非休息”节点。
    /// 调用时机：二、三区第 1 层生成非休息那一路时调用。
    /// 返回值：普通战斗或未知事件。
    /// </summary>
    NodeType PickBattleOrEvent(SectorSettings settings)
    {
        int total = settings.battleWeight + settings.eventWeight;
        if (total <= 0)
        {
            return NodeType.Battle;
        }

        return Random.Range(0, total) < settings.battleWeight ? NodeType.Battle : NodeType.Event;
    }

    /// <summary>
    /// 从一个不含休息的类型里抽，用于三区保底休息层的另一路。按普通战斗/精英/事件的权重抽，但不会抽到休息，
    /// 所以和强制的那一路休息肯定不同，满足“同层不重复”。
    /// 调用时机：三区保底休息层生成另一路时调用。
    /// 参数 settings：区域设置。参数 eliteCount：当前已放下的精英数量，用来判断是否已经达到精英上限。
    /// 返回值：普通战斗、精英战斗或未知事件。
    /// </summary>
    NodeType PickNonRestType(SectorSettings settings, int eliteCount)
    {
        bool canElite = eliteCount < settings.maxEliteCount;
        int battleWeight = settings.battleWeight;
        int eliteWeight = canElite ? settings.eliteWeight : 0;
        int eventWeight = settings.eventWeight;

        int total = battleWeight + eliteWeight + eventWeight;
        if (total <= 0)
        {
            return NodeType.Battle;
        }

        int roll = Random.Range(0, total);
        if (roll < battleWeight)
        {
            return NodeType.Battle;
        }

        if (roll < battleWeight + eliteWeight)
        {
            return NodeType.Elite;
        }

        return NodeType.Event;
    }

    /// <summary>
    /// 判断一个节点类型是否属于“战斗类”（普通战斗或精英战斗）。用于连续三层全战斗的判定。
    /// 调用时机：每层两个类型确定后更新连续战斗层数时、以及全图校验时调用。
    /// </summary>
    bool IsCombatType(NodeType type)
    {
        return type == NodeType.Battle || type == NodeType.Elite;
    }

    /// <summary>
    /// 对生成好的一个区域做全图校验，确保所有硬性规则都满足。
    /// 调用时机：GenerateSectorWithRetry 每生成一次就校验一次。
    /// 参数 sectorNumber：区域编号。参数 settings：区域设置。参数 sectorNodes：这个区域的节点。
    /// 返回值：全部满足返回 true，任何一条不满足返回 false（外层会重抽）。
    /// 为什么既有逐层约束又要全图校验：逐层约束只能看当前层，数量保底（精英下限、休息下限、三类至少各一个）
    /// 必须在整张区域生成后才能确认；校验不通过就重抽，代码更简单，也不会漏规则。
    /// </summary>
    bool IsSectorValid(int sectorNumber, SectorSettings settings, List<MapNode> sectorNodes)
    {
        if (sectorNodes == null || sectorNodes.Count == 0)
        {
            return false;
        }

        int restCount = 0;
        int eliteCount = 0;
        int battleCount = 0;
        int eventCount = 0;
        int guaranteedRangeRestCount = 0;

        // 按层级统计事件节点数量、记录用过的编号，用来校验“同一区域的事件内容尽量不重复”。
        Dictionary<EventTier, int> eventTierCounts = new Dictionary<EventTier, int>();
        HashSet<string> seenEventIds = new HashSet<string>();

        // 每层的节点类型收集起来，方便逐层检查。
        Dictionary<int, NodeType> leftByFloor = new Dictionary<int, NodeType>();
        Dictionary<int, NodeType> rightByFloor = new Dictionary<int, NodeType>();
        int maxFloor = 0;

        foreach (MapNode node in sectorNodes)
        {
            if (node == null)
            {
                return false;
            }

            if (node.floorInSector > maxFloor) maxFloor = node.floorInSector;

            if (node.type == NodeType.Boss)
            {
                continue;
            }

            if (node.lane == 0) leftByFloor[node.floorInSector] = node.type;
            else rightByFloor[node.floorInSector] = node.type;

            if (node.type == NodeType.Rest) restCount++;
            if (node.type == NodeType.Elite) eliteCount++;
            if (node.type == NodeType.Battle) battleCount++;
            if (node.type == NodeType.Event) eventCount++;

            // 规则 10：一区原第 1 层（顺延后是第 2 层）的固定事件节点必须是普通事件层级，避免新手第一个事件就出高风险/高收益。
            // 层级是生成时已经随机好写进节点的，这里只做校验；不满足就让外层重抽整个区域，保证存进 MapNode 的结果一定合规。
            if (node.type == NodeType.Event
                && node.sector == 1
                && node.floorInSector == 2
                && node.eventTier != EventTier.Normal)
            {
                return false;
            }

            // 规则 11：事件节点必须已经抽好具体事件编号，而且编号存在、层级和节点上的 eventTier 一致。
            if (node.type == NodeType.Event)
            {
                EventDefinition definition = EventCatalog.GetById(node.eventId);
                if (definition == null || definition.tier != node.eventTier)
                {
                    return false;
                }

                // 统计各层级事件数量，并检查重复。
                int tierCount;
                eventTierCounts.TryGetValue(node.eventTier, out tierCount);
                eventTierCounts[node.eventTier] = tierCount + 1;

                // 如果同一个编号在这个区域里已经出现过，只有当这个层级的事件池数量少于本区域该层级的事件数量时才允许（池子不够）。
                if (seenEventIds.Contains(node.eventId))
                {
                    List<EventDefinition> tierPool = EventCatalog.GetEventsByTier(node.eventTier);
                    int countForThisTier = eventTierCounts[node.eventTier];
                    if (countForThisTier <= tierPool.Count)
                    {
                        return false;
                    }
                }
                seenEventIds.Add(node.eventId);
            }

            if (settings.guaranteedRestMinFloor > 0
                && node.type == NodeType.Rest
                && node.floorInSector >= settings.guaranteedRestMinFloor
                && node.floorInSector <= settings.guaranteedRestMaxFloor)
            {
                guaranteedRangeRestCount++;
            }
        }

        // 规则 8：每个区域至少各有普通战斗、未知事件、精英战斗。
        if (battleCount < Mathf.Max(1, settings.minBattleCount)) return false;
        if (eventCount < Mathf.Max(1, settings.minEventCount)) return false;
        if (eliteCount < settings.minEliteCount) return false;

        // 规则 5、6：休息和精英数量不能超过上限，休息不能低于下限。
        if (eliteCount > settings.maxEliteCount) return false;
        if (restCount > settings.maxRestCount) return false;
        if (restCount < settings.minRestCount) return false;

        // 规则 7：三区除首层休息外，第 6~9 层之间至少再出现一个休息。
        if (settings.guaranteedRestMinFloor > 0 && settings.guaranteedRestMaxFloor > 0 && guaranteedRangeRestCount < 1)
        {
            return false;
        }

        // 第 10 步奖励节点：第一、第二区域第 1 层只有一个奖励节点，其余规则按“原层号”顺延 1 层。
        // 所以下面的逐层检查里，判断“首层固定 / 开头保护 / 一区事件强制普通”都用 originalFloor（原层号）而不是实际层号。
        bool hasRewardFloor = sectorNumber == 1 || sectorNumber == 2;

        // 逐层检查：首层固定、开头保护、同层不重复、连续三层全战斗。
        int consecutiveAllCombatFloors = 0;
        for (int floor = 1; floor <= maxFloor; floor++)
        {
            bool hasLeft = leftByFloor.ContainsKey(floor);
            bool hasRight = rightByFloor.ContainsKey(floor);

            // Boss 层没有左右路，跳过逐层规则，并把连续全战斗计数清零（Boss 层不算战斗/精英层）。
            if (!hasLeft && !hasRight)
            {
                consecutiveAllCombatFloors = 0;
                continue;
            }

            if (floor == settings.nodeCount)
            {
                consecutiveAllCombatFloors = 0;
                continue;
            }

            // 奖励节点层（第一、第二区域第 1 层）：只能有一个 lane 0 的 Reward 节点，不算左右双路层，也不影响连续全战斗计数。
            if (hasRewardFloor && floor == 1)
            {
                if (!hasLeft || hasRight || leftByFloor[floor] != NodeType.Reward)
                {
                    return false;
                }
                consecutiveAllCombatFloors = 0;
                continue;
            }

            // 普通层必须正好有左右两个节点。
            if (!hasLeft || !hasRight) return false;

            NodeType left = leftByFloor[floor];
            NodeType right = rightByFloor[floor];

            // 实际层号换算成原来的层号：第一、第二区域由于第 1 层插入了奖励节点，后续层全部顺延 1 层。
            int originalFloor = hasRewardFloor ? floor - 1 : floor;

            // 规则 2：同层两个节点不能相同（同时也就避免了同层两个都是休息）。
            if (left == right) return false;

            // 规则 1：原来的首层固定规则（顺延到实际第 2 层，三区不变仍是第 1 层）。
            if (originalFloor == 1)
            {
                if (sectorNumber == 1)
                {
                    bool isBattleAndEvent = (left == NodeType.Battle && right == NodeType.Event)
                        || (left == NodeType.Event && right == NodeType.Battle);
                    if (!isBattleAndEvent) return false;
                }
                else
                {
                    bool hasRest = left == NodeType.Rest || right == NodeType.Rest;
                    NodeType other = left == NodeType.Rest ? right : left;
                    bool otherIsNonRest = other == NodeType.Battle || other == NodeType.Event;
                    if (!hasRest || !otherIsNonRest) return false;
                }
            }
            else
            {
                // 规则 9：开头保护层只出普通战斗或未知事件（按原层号判断，顺延后一起往后挪）。
                bool isSafeOpening = originalFloor <= settings.safeOpeningNodeCount;
                if (isSafeOpening)
                {
                    bool leftOk = left == NodeType.Battle || left == NodeType.Event;
                    bool rightOk = right == NodeType.Battle || right == NodeType.Event;
                    if (!leftOk || !rightOk) return false;
                }
            }

            // 规则 4：不能连续三层所有节点全是战斗/精英。
            bool allCombat = IsCombatType(left) && IsCombatType(right);
            if (allCombat)
            {
                consecutiveAllCombatFloors++;
                if (consecutiveAllCombatFloors >= 3) return false;
            }
            else
            {
                consecutiveAllCombatFloors = 0;
            }
        }

        // 规则 3 的跨层部分：相邻两层不能都有休息。
        for (int floor = 2; floor <= maxFloor; floor++)
        {
            NodeType prevLeft, prevRight;
            bool hasPrevLeft = leftByFloor.TryGetValue(floor - 1, out prevLeft);
            bool hasPrevRight = rightByFloor.TryGetValue(floor - 1, out prevRight);
            bool prevHasRest = (hasPrevLeft && prevLeft == NodeType.Rest) || (hasPrevRight && prevRight == NodeType.Rest);
            if (!prevHasRest) continue;

            NodeType curLeft, curRight;
            bool hasCurLeft = leftByFloor.TryGetValue(floor, out curLeft);
            bool hasCurRight = rightByFloor.TryGetValue(floor, out curRight);
            bool curHasRest = (hasCurLeft && curLeft == NodeType.Rest) || (hasCurRight && curRight == NodeType.Rest);
            if (curHasRest) return false;
        }

        return true;
    }

    /// <summary>
    /// 返回本脚本生成的地图节点列表（整张地图，包含三个区域）。
    /// 调用时机：需要按顺序查看整张地图时使用；地图界面显示的是 GameManager.mapNodes 里过滤后的当前区域节点。
    /// 返回值：节点列表。
    /// </summary>
    public List<MapNode> GetAllNodes()
    {
        return allNodes;
    }

    /// <summary>
    /// 根据区域编号取出对应的设置。编号 1、2、3 分别对应三组 Inspector 字段。
    /// </summary>
    SectorSettings GetSectorSettings(int sectorNumber)
    {
        if (sectorNumber == 1)
        {
            return sector1Settings;
        }

        if (sectorNumber == 2)
        {
            return sector2Settings;
        }

        return sector3Settings;
    }

    /// <summary>
    /// 把每个区域的节点类型打印到控制台。同一层的两个节点按“左路/右路”写在一起，方便检查双线路生成结果。
    /// 输出格式例如：Sector 1: [F1 左=Battle 右=Event, ..., Boss]
    /// 调用时机：GenerateMap 生成完地图后调用。
    /// </summary>
    void PrintMapToConsole()
    {
        for (int sectorNumber = 1; sectorNumber <= TotalSectorCount; sectorNumber++)
        {
            List<string> typeNames = new List<string>();

            for (int floorInSector = 1; floorInSector < GetSectorSettings(sectorNumber).nodeCount; floorInSector++)
            {
                string leftName = "?";
                string rightName = "?";
                foreach (MapNode node in allNodes)
                {
                    if (node.sector != sectorNumber || node.floorInSector != floorInSector)
                    {
                        continue;
                    }

                    if (node.lane == 0)
                    {
                        leftName = FormatNodeForLog(node);
                    }
                    else
                    {
                        rightName = FormatNodeForLog(node);
                    }
                }

                // 奖励节点层只有一个节点（没有右路），单独按单节点格式打印，避免出现“右=?”的误导信息。
                if (leftName == "Reward" || rightName == "Reward")
                {
                    string singleName = leftName == "Reward" ? leftName : rightName;
                    typeNames.Add("F" + floorInSector + " " + singleName);
                }
                else
                {
                    typeNames.Add("F" + floorInSector + " 左=" + leftName + " 右=" + rightName);
                }
            }

            typeNames.Add("Boss");
            Debug.Log("Sector " + sectorNumber + ": [" + string.Join(", ", typeNames) + "]");
        }
    }

    /// <summary>
    /// 把节点转成控制台打印用的短文字。事件节点额外带上内部层级，方便开发时核对随机结果。
    /// 调用时机：PrintMapToConsole 里打印地图时调用。
    /// 参数 node：要打印的节点。返回值：例如“Battle”或“Event(HighRisk)”。
    /// 为什么只在控制台日志里带层级：层级只是内部开发分类，玩家界面上不显示。
    /// </summary>
    string FormatNodeForLog(MapNode node)
    {
        if (node == null)
        {
            return "?";
        }

        if (node.type == NodeType.Event)
        {
            return "Event(" + node.eventTier + ":" + node.eventId + ")";
        }

        return node.type.ToString();
    }
}
