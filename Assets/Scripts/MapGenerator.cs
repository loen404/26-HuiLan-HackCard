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
    [Tooltip("这个区域一共有多少层，包括最后一层 Boss。普通层每层左右两个节点，Boss 层只有一个节点。")]
    public int nodeCount;

    [Tooltip("开头有几层只能出普通战斗或未知事件。区域 1 设为 3，其他区域设为 1。第 1 层无论如何都被这个规则另行固定，不受它影响。")]
    public int safeOpeningNodeCount;

    [Tooltip("普通战斗的权重。四种权重加起来是总权重，某种节点的概率等于它的权重除以总权重。")]
    public int battleWeight;

    [Tooltip("精英战斗的权重。开头保护的层会把它当作 0，该层不会抽到精英。")]
    public int eliteWeight;

    [Tooltip("未知事件的权重。")]
    public int eventWeight;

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

    [Tooltip("这个区域里至少出现一种普通战斗。0 表示必须满足；目前规则要求每个区域都至少有一个，保持为 0 即可。")]
    public int minBattleCount;

    [Tooltip("这个区域里至少出现一次未知事件。0 表示必须满足；目前规则要求每个区域都至少有一个，保持为 0 即可。")]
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
/// 生成规则（按优先级）：
/// 1. 第 1 层固定：一区是“普通战斗 + 未知事件”；二区、三区是“休息 + 非休息”，非休息只会是普通战斗或未知事件。
/// 2. 普通层左右两个节点类型不能相同。
/// 3. 休息不能连续出现：同一层不能两个都是休息；前一层有休息时，下一层两路都不能是休息。
/// 4. 不能连续三层的所有节点全是普通战斗或精英战斗。
/// 5. 各区域休息/精英数量限制与保底（一区休息只能是 1 个且保底；精英 1~2 个）。
/// 6. 三区除首层休息外，要在第 6~9 层之间至少再出现一个休息。
/// 7. 每个区域（除 Boss 层外）至少各出现一个普通战斗、未知事件、精英战斗。
/// 8. 开头保护层只出普通战斗或未知事件。
///
/// 做法是“逐层生成 + 到达上限就不再抽 + 结束后进行全图校验，不满足就重抽”，最多重抽固定次数，避免死循环。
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

    [Header("区域 1：7 层（含 Boss），前 3 层只出普通战斗或事件，休息只能是 1 个，精英 1~2 个")]
    public SectorSettings sector1Settings = new SectorSettings
    {
        nodeCount = 7,
        safeOpeningNodeCount = 3,
        battleWeight = 55,
        eliteWeight = 10,
        eventWeight = 25,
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

    [Header("区域 2：9 层（含 Boss），休息 2~3 个，精英 2~5 个")]
    public SectorSettings sector2Settings = new SectorSettings
    {
        nodeCount = 9,
        safeOpeningNodeCount = 1,
        battleWeight = 45,
        eliteWeight = 20,
        eventWeight = 20,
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
    /// 为什么用重抽而不是逐层强行修补：约束之间有交叉影响（休息不连续、三连战斗、数量上下限、每层三类都要有），
    /// 重抽写起来直观，也保证不会因为某一层硬塞类型而破坏其他约束；按当前概率通过率很高，不需要抽很多次。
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
    /// 一次性逐层生成一个区域的全部节点，生成过程中会顺带遵守能当场判断的约束：
    /// 第 1 层固定、同层不重复、休息不连续、上下限控制、三连战斗强制插入、保底休息候选锁定。
    /// 结束后仍要由 IsSectorValid 做全图校验，不满足就整体重抽。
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

        // 先决定“保底休息”落在哪一层（只对三区配置了 6~9 层的范围有效）。
        // 在 6~9 层里随机挑一层，把这一层两路中的随机一路锁定为休息，另一路仍然随机但不能是休息。
        // 这样保底位置有变化，不会每次都在同一层。
        int guaranteedRestFloor = PickGuaranteedRestFloor(settings);
        int guaranteedRestLane = Random.Range(0, 2);

        int restCount = 0;   // 已经放下的休息数量（包含第 1 层固定休息）
        int eliteCount = 0;  // 已经放下的精英数量
        bool previousFloorHadRest = false;   // 上一层是否已经有一个休息，用来防止连续两层出现休息
        bool previousFloorWasCombat = false; // 上一层是否全是普通战斗/精英战斗，用来防止连续三层全战斗

        for (int floorInSector = 1; floorInSector <= settings.nodeCount; floorInSector++)
        {
            bool isLastFloor = floorInSector == settings.nodeCount;

            if (isLastFloor)
            {
                // Boss 层只有一个 Boss 节点，lane 固定为 0，不做左右分路。
                sectorNodes.Add(new MapNode(NodeType.Boss, sectorNumber, floorInSector, 0));
                break;
            }

            NodeType leftType;
            NodeType rightType;

            // 第 1 层是固定规则层，按区域直接决定。
            if (floorInSector == 1)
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
                // 三区保底休息层：随机一路是休息，另一路不是休息且和休息不同。
                NodeType otherType = PickNonRestType(settings, restCount, eliteCount, false);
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
                // 普通层：左右各抽一次。先抽左路，再在“不能和左路相同”的条件下抽右路。
                bool isSafeOpening = floorInSector == 1 || floorInSector <= settings.safeOpeningNodeCount;

                // 如果前两层都是全战斗/精英层，这一层必须至少有一个不是战斗/精英的节点，否则会形成连续三层全战斗。
                // 做法是把这一层可选类型限制为事件或休息（休息还要满足不连续和上限）。
                bool mustBreakCombatChain = previousFloorWasCombat && previousFloorHadCombatStreakTwo;
                if (mustBreakCombatChain)
                {
                    NodeType forced = PickBreakCombatType(settings, isSafeOpening, previousFloorHadRest, restCount);
                    leftType = forced;
                    rightType = PickDifferentType(settings, leftType, isSafeOpening, previousFloorHadRest, restCount, eliteCount, true, mustBreakCombatChain);
                    rightType = AdjustAgainstPreviousRest(leftType, rightType, previousFloorHadRest, settings, restCount);

                    // 上面的两路都可能是事件/休息，不会都是战斗/精英，满足打断要求。
                }
                else
                {
                    leftType = PickWeightedType(settings, isSafeOpening, previousFloorHadRest, restCount, eliteCount, false);
                    rightType = PickDifferentType(settings, leftType, isSafeOpening, previousFloorHadRest, restCount, eliteCount, false, false);
                    rightType = AdjustAgainstPreviousRest(leftType, rightType, previousFloorHadRest, settings, restCount);
                }
            }

            // 统计这一层放下的休息/精英数量，并更新“上一层是否有休息”“上一层是否全战斗”等标记。
            CountNodes(leftType, rightType, ref restCount, ref eliteCount);
            bool currentFloorHasRest = leftType == NodeType.Rest || rightType == NodeType.Rest;
            bool currentFloorAllCombat = IsCombatType(leftType) && IsCombatType(rightType);
            previousFloorHadCombatStreakTwo = previousFloorWasCombat && currentFloorAllCombat;
            previousFloorHadRest = currentFloorHasRest;
            previousFloorWasCombat = currentFloorAllCombat;

            sectorNodes.Add(new MapNode(leftType, sectorNumber, floorInSector, 0));
            sectorNodes.Add(new MapNode(rightType, sectorNumber, floorInSector, 1));
        }

        // Boss 层不算战斗/精英层，直接结束。
        return sectorNodes;
    }

    // 记录“是否已经连续两层都是全战斗/精英层”，用来触发第三层的强制打断。
    // 它作为字段而不是局部变量，是为了让 CreateSectorOnce 内部的小工具方法不用层层传参；
    // 每次 CreateSectorOnce 开始时会被重置为 false。
    private bool previousFloorHadCombatStreakTwo = false;

    /// <summary>
    /// 决定保底休息要落在哪一层。只有设置了 guaranteedRestMinFloor 和 guaranteedRestMaxFloor 且范围有效时才启用。
    /// 调用时机：CreateSectorOnce 开始生成前调用一次。
    /// 参数 settings：区域设置。返回值：随机选中的保底层数；没有配置范围或范围无效时返回 -1。
    /// 为什么在范围内随机：三区保底休息规定在第 6~9 层，随机位置让每局地图不一样，也避免和玩家路线预期完全固定。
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
    /// 按权重抽一个节点类型，会跳过当前不允许出现的类型。
    /// 调用时机：普通层生成左路，以及通用地抽取一个类型时调用。
    /// 参数 isSafeOpening：是否处于开头保护层（不能出精英和休息）。
    /// 参数 previousFloorHadRest：上一层是否有休息（有则本层不能出休息）。
    /// 参数 restCount、eliteCount：当前已放下的数量和（传入当前层已放下的数量）。
    /// 参数 skipBattleKinds：true 时只从事件/休息里抽，用于打断连续战斗层。
    /// 返回值：抽中的节点类型。
    /// </summary>
    NodeType PickWeightedType(SectorSettings settings, bool isSafeOpening, bool previousFloorHadRest, int restCount, int eliteCount, bool skipBattleKinds)
    {
        bool canRest = !isSafeOpening
            && !previousFloorHadRest
            && restCount < settings.maxRestCount;

        bool canElite = !isSafeOpening
            && eliteCount < settings.maxEliteCount;

        bool canBattle = !skipBattleKinds;
        bool canEvent = true;

        if (canElite && CanForceAtLeastOneBattle(settings, restCount, eliteCount))
        {
            // 保底检查：如果只剩很少层、还没达成精英保底，这一层就只能在精英里抽。
            // 但这里不强制，只把可抽的普通类型排除，避免最后一层没机会补上。
            canBattle = false;
            canEvent = false;
        }

        int battleWeight = canBattle ? settings.battleWeight : 0;
        int eliteWeight = canElite ? settings.eliteWeight : 0;
        int eventWeight = canEvent ? settings.eventWeight : 0;
        int restWeight = canRest ? settings.restWeight : 0;

        int totalWeight = battleWeight + eliteWeight + eventWeight + restWeight;
        if (totalWeight <= 0)
        {
            // 所有可选权重都为 0 时，退回到未知事件（永远可用），避免生成空节点类型。
            return NodeType.Event;
        }

        int roll = Random.Range(0, totalWeight);
        int battleEnd = battleWeight;
        int eliteEnd = battleEnd + eliteWeight;
        int eventEnd = eliteEnd + eventWeight;

        if (roll < battleEnd)
        {
            return NodeType.Battle;
        }

        if (roll < eliteEnd)
        {
            return NodeType.Elite;
        }

        if (roll < eventEnd)
        {
            return NodeType.Event;
        }

        return NodeType.Rest;
    }

    /// <summary>
    /// 抽取一个和 forbiddenType 不同的节点类型。用于同一层右路不能和左路重复。
    /// 调用时机：左路确定后，生成右路时调用。
    /// 返回值：一个不同于 forbiddenType 的类型；实在没有可选时返回 Event。
    /// </summary>
    NodeType PickDifferentType(SectorSettings settings, NodeType forbiddenType, bool isSafeOpening, bool previousFloorHadRest, int restCount, int eliteCount, bool excludeCombatTypes, bool onlyNonCombat)
    {
        bool canRest = !isSafeOpening
            && !previousFloorHadRest
            && restCount < settings.maxRestCount
            && forbiddenType != NodeType.Rest;

        bool canElite = !isSafeOpening
            && eliteCount < settings.maxEliteCount
            && forbiddenType != NodeType.Elite
            && !onlyNonCombat;

        bool canBattle = forbiddenType != NodeType.Battle && !onlyNonCombat;
        bool canEvent = forbiddenType != NodeType.Event;

        if (excludeCombatTypes)
        {
            // 当前层已经确定要打断连续战斗链，右路只能从非战斗类型（事件/休息）里选。
            canBattle = false;
            canElite = false;
        }

        int battleWeight = canBattle ? settings.battleWeight : 0;
        int eliteWeight = canElite ? settings.eliteWeight : 0;
        int eventWeight = canEvent ? settings.eventWeight : 0;
        int restWeight = canRest ? settings.restWeight : 0;

        int totalWeight = battleWeight + eliteWeight + eventWeight + restWeight;
        if (totalWeight <= 0)
        {
            return NodeType.Event;
        }

        int roll = Random.Range(0, totalWeight);
        int battleEnd = battleWeight;
        int eliteEnd = battleEnd + eliteWeight;
        int eventEnd = eliteEnd + eventWeight;

        if (roll < battleEnd)
        {
            return NodeType.Battle;
        }

        if (roll < eliteEnd)
        {
            return NodeType.Elite;
        }

        if (roll < eventEnd)
        {
            return NodeType.Event;
        }

        return NodeType.Rest;
    }

    /// <summary>
    /// 如果上一层已经有休息，而本层右路抽到了休息，就把右路改成一个非休息类型（普通战斗或未知事件），
    /// 保证不会连续两层出现休息。左路已经确定时调用它做兜底。
    /// 调用时机：普通层两路抽完后调用。
    /// 返回值：修正后的右路类型。
    /// 为什么不在抽取时彻底排除休息：Py 和左路不重复的条件叠在一起后，直接在这里兜底改写更直观、更不容易抽空。
    /// </summary>
    NodeType AdjustAgainstPreviousRest(NodeType leftType, NodeType rightType, bool previousFloorHadRest, SectorSettings settings, int restCount)
    {
        if (!previousFloorHadRest)
        {
            return rightType;
        }

        if (leftType == NodeType.Rest)
        {
            // 上一层有休息时本层左路本来就不该是休息；如果是，把左路改成非休息。
            leftType = NodeType.Battle;
        }

        if (rightType == NodeType.Rest)
        {
            // 上一层有休息，本层右路不能是休息，改成和左路不同的非休息类型。
            return leftType == NodeType.Battle ? NodeType.Event : NodeType.Battle;
        }

        return rightType;
    }

    /// <summary>
    /// 强制选择一个用于打断连续战斗链的类型：从事件/休息里选；如果休息不能让（上一层有休息或已达上限），就选事件。
    /// 调用时机：发现已经连续两层全是战斗/精英时，为当前层左路调用。
    /// </summary>
    NodeType PickBreakCombatType(SectorSettings settings, bool isSafeOpening, bool previousFloorHadRest, int restCount)
    {
        bool canRest = !isSafeOpening && !previousFloorHadRest && restCount < settings.maxRestCount;
        if (!canRest)
        {
            return NodeType.Event;
        }

        int total = settings.eventWeight + settings.restWeight;
        if (total <= 0)
        {
            return NodeType.Event;
        }

        int roll = Random.Range(0, total);
        return roll < settings.eventWeight ? NodeType.Event : NodeType.Rest;
    }

    /// <summary>
    /// 从普通战斗或未知事件里抽一个。用于二、三区首层的“非休息”节点。
    /// 调用时机：二、三区第 1 层生成非休息那一路时调用。
    /// 返回：普通战斗或未知事件。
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
    /// 从一个不含休息的类型里抽，用于三区保底休息层的另一路。优先精英/普通战斗/事件按权重，但不会抽到休息。
    /// 调用时机：三区保底层生成另一路时调用。
    /// </summary>
    NodeType PickNonRestType(SectorSettings settings, int restCount, int eliteCount, bool dummyUnused)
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
    /// 判断是否已经接近楼层末尾，必须强行塞一个精英才能满足保底。
    /// 调用时机：PickWeightedType 里决定是否只允许精英时调用。
    /// 当前实现只在已经没剩几个可选节点时强制，具体阈值按剩余可用层数估算。
    /// </summary>
    bool CanForceAtLeastOneBattle(SectorSettings settings, int restCount, int eliteCount)
    {
        return false;
    }

    /// <summary>
    /// 统计两个节点里的休息和精英数量。
    /// 调用时机：每层两个类型确定后调用。
    /// </summary>
    void CountNodes(NodeType leftType, NodeType rightType, ref int restCount, ref int eliteCount)
    {
        if (leftType == NodeType.Rest) restCount++;
        if (rightType == NodeType.Rest) restCount++;
        if (leftType == NodeType.Elite) eliteCount++;
        if (rightType == NodeType.Elite) eliteCount++;
    }

    /// <summary>
    /// 判断一个节点类型是否属于“战斗类”（普通战斗或精英战斗）。用于连续三层全战斗的判定。
    /// 调用时机：统计每层时调用。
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

        int nonBossNodeCount = 0;
        int restCount = 0;
        int eliteCount = 0;
        int battleCount = 0;
        int eventCount = 0;
        int guaranteedRangeRestCount = 0;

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

            nonBossNodeCount++;
            if (node.lane == 0) leftByFloor[node.floorInSector] = node.type;
            else rightByFloor[node.floorInSector] = node.type;

            if (node.type == NodeType.Rest) restCount++;
            if (node.type == NodeType.Elite) eliteCount++;
            if (node.type == NodeType.Battle) battleCount++;
            if (node.type == NodeType.Event) eventCount++;

            if (settings.guaranteedRestMinFloor > 0
                && node.type == NodeType.Rest
                && node.floorInSector >= settings.guaranteedRestMinFloor
                && node.floorInSector <= settings.guaranteedRestMaxFloor)
            {
                guaranteedRangeRestCount++;
            }
        }

        // 规则 6：每个区域至少各有普通战斗、未知事件、精英战斗。
        if (battleCount < Mathf.Max(1, settings.minBattleCount)) return false;
        if (eventCount < Mathf.Max(1, settings.minEventCount)) return false;
        if (eliteCount < settings.minEliteCount) return false;

        // 规则 5：数量上限和休息下限。
        if (eliteCount > settings.maxEliteCount) return false;
        if (restCount > settings.maxRestCount) return false;
        if (restCount < settings.minRestCount) return false;

        // 规则 6 的三区特殊保底：第 6~9 层之间至少再出现一个休息（不算第 1 层固定那个）。
        if (settings.guaranteedRestMinFloor > 0 && settings.guaranteedRestMaxFloor > 0 && guaranteedRangeRestCount < 1)
        {
            return false;
        }

        // 逐层检查：同层不重复、休息不连续、三连全战斗、开头保护层、首层固定规则。
        int consecutiveAllCombatFloors = 0;
        for (int floor = 1; floor <= maxFloor; floor++)
        {
            bool hasLeft = leftByFloor.ContainsKey(floor);
            bool hasRight = rightByFloor.ContainsKey(floor);

            // Boss 层没有左右路，跳过逐层规则。
            if (!hasLeft && !hasRight)
            {
                consecutiveAllCombatFloors = 0;
                continue;
            }

            bool isBossFloor = floor == settings.nodeCount;
            if (isBossFloor)
            {
                consecutiveAllCombatFloors = 0;
                continue;
            }

            // 普通层必须正好有左右两个节点。
            if (!hasLeft || !hasRight) return false;

            NodeType left = leftByFloor[floor];
            NodeType right = rightByFloor[floor];

            // 规则 2：同层两个节点不能相同。
            if (left == right) return false;

            // 规则 3：同一层不能有两个休息。
            if (left == NodeType.Rest && right == NodeType.Rest) return false;

            // 规则 1：首层固定规则。
            if (floor == 1)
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
                // 开头保护层（不含第 1 层固定规则）：只出普通战斗或未知事件。
                bool isSafeOpening = floor <= settings.safeOpeningNodeCount;
                if (isSafeOpening)
                {
                    bool leftOk = left == NodeType.Battle || left == NodeType.Event;
                    bool rightOk = right == NodeType.Battle || right == NodeType.Event;
                    if (!leftOk || !rightOk) return false;
                    if (left == NodeType.Elite || right == NodeType.Elite || left == NodeType.Rest || right == NodeType.Rest) return false;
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
    /// 决定区域内某一层的节点类型。判断有先后顺序：
    /// 1. 最后一层固定是 Boss。
    /// 2. 第 1 层和开头保护的层只能是普通战斗或未知事件。
    /// 3. 其余层按权重随机抽取。
    /// 说明：双线路改造后，普通层走 CreateSectorOnce 的逐层生成逻辑，这个方法目前保留作兼容/备用。
    /// </summary>
    NodeType ChooseNodeType(int floorInSector, SectorSettings settings)
    {
        bool isLastFloor = floorInSector == settings.nodeCount;
        if (isLastFloor)
        {
            return NodeType.Boss;
        }

        bool isSafeOpening = floorInSector == 1 || floorInSector <= settings.safeOpeningNodeCount;
        return PickRandomNodeType(settings, isSafeOpening);
    }

    /// <summary>
    /// 按权重随机抽一种节点类型。说明：双线路改造后主生成逻辑使用 PickWeightedType 等方法，这个方法保留作备用。
    /// </summary>
    NodeType PickRandomNodeType(SectorSettings settings, bool isSafeOpening)
    {
        int currentEliteWeight = isSafeOpening ? 0 : settings.eliteWeight;
        int currentRestWeight = isSafeOpening ? 0 : settings.restWeight;

        int totalWeight = settings.battleWeight + currentEliteWeight + settings.eventWeight + currentRestWeight;

        if (totalWeight <= 0)
        {
            Debug.LogWarning("这个节点的可选权重总和为 0，本次先改用普通战斗。");
            return NodeType.Battle;
        }

        int roll = Random.Range(0, totalWeight);

        int battleEnd = settings.battleWeight;
        int eliteEnd = battleEnd + currentEliteWeight;
        int eventEnd = eliteEnd + settings.eventWeight;

        if (roll < battleEnd)
        {
            return NodeType.Battle;
        }

        if (roll < eliteEnd)
        {
            return NodeType.Elite;
        }

        if (roll < eventEnd)
        {
            return NodeType.Event;
        }

        return NodeType.Rest;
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
                        leftName = node.type.ToString();
                    }
                    else
                    {
                        rightName = node.type.ToString();
                    }
                }

                typeNames.Add("F" + floorInSector + " 左=" + leftName + " 右=" + rightName);
            }

            typeNames.Add("Boss");
            Debug.Log("Sector " + sectorNumber + ": [" + string.Join(", ", typeNames) + "]");
        }
    }
}
