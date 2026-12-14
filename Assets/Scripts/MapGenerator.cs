using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 一个区域的地图设置。每个区域的节点数、开头保护的节点数、各类节点的权重都可能不同，所以单独放在这个类里。
/// [System.Serializable] 让 Unity 在 Inspector 里显示这些字段。这个类不继承 MonoBehaviour，只保存数据。
/// </summary>
[System.Serializable]
public class SectorSettings
{
    [Tooltip("这个区域一共有多少个节点，包括最后一个 Boss。")]
    public int nodeCount;

    [Tooltip("开头有几个节点只能是普通战斗或未知事件。区域 1 设为 3，其他区域设为 1。第 1 个节点无论如何都受这个限制。")]
    public int safeOpeningNodeCount;

    [Tooltip("普通战斗的权重。四种权重加起来是总权重，某种节点的概率等于它的权重除以总权重。")]
    public int battleWeight;

    [Tooltip("精英战斗的权重。开头保护的节点会把它当作 0，不会被抽到。")]
    public int eliteWeight;

    [Tooltip("未知事件的权重。")]
    public int eventWeight;

    [Tooltip("休息区的权重。开头保护的节点会把它当作 0，不会被抽到。")]
    public int restWeight;
}

/// <summary>
/// 爬塔地图生成器。挂在 MapManager 空物体上，游戏开始时生成整张地图（三个区域，共 26 个节点），
/// 并把每个区域的节点类型打印到控制台。
///
/// 和哪些脚本配合：SectorSettings（同文件，每个区域的设置），MapNode（每个节点的数据），
/// MapUIController（同一个物体上，读取节点并生成按钮）。
/// </summary>
public class MapGenerator : MonoBehaviour
{
    // 整张地图一共有几个区域。区域数量固定为 3，所以用常量，不放进 Inspector。
    public const int TotalSectorCount = 3;

    [Header("区域 1：7 个节点，前 3 个节点不会是精英或休息区")]
    public SectorSettings sector1Settings = new SectorSettings
    {
        nodeCount = 7,
        safeOpeningNodeCount = 3,
        battleWeight = 60,
        eliteWeight = 10,
        eventWeight = 20,
        restWeight = 10
    };

    [Header("区域 2：9 个节点")]
    public SectorSettings sector2Settings = new SectorSettings
    {
        nodeCount = 9,
        safeOpeningNodeCount = 1,
        battleWeight = 50,
        eliteWeight = 20,
        eventWeight = 20,
        restWeight = 10
    };

    [Header("区域 3：10 个节点，最后一个是大 Boss")]
    public SectorSettings sector3Settings = new SectorSettings
    {
        nodeCount = 10,
        safeOpeningNodeCount = 1,
        battleWeight = 40,
        eliteWeight = 30,
        eventWeight = 20,
        restWeight = 10
    };

    // 整张地图的节点，顺序是从区域 1 第 1 层开始，到区域 3 的最终 Boss 结束。
    // 只在脚本内部修改，外部通过 GetAllNodes() 读取。
    private List<MapNode> allNodes = new List<MapNode>();

    /// <summary>
    /// 物体初始化时 Unity 自动调用一次。
    /// 放在 Awake 而不是 Start，是为了保证 MapUIController 的 Start 执行时，地图已经生成好。
    /// </summary>
    void Awake()
    {
        GenerateMap();
    }

    /// <summary>
    /// 生成整张地图。每次调用都会先清空旧地图，再依次生成三个区域，最后打印到控制台。
    /// </summary>
    public void GenerateMap()
    {
        allNodes.Clear();

        for (int sectorNumber = 1; sectorNumber <= TotalSectorCount; sectorNumber++)
        {
            SectorSettings settings = GetSectorSettings(sectorNumber);
            List<MapNode> sectorNodes = CreateSector(sectorNumber, settings);
            allNodes.AddRange(sectorNodes);
        }

        PrintMapToConsole();
    }

    /// <summary>
    /// 返回整张地图的节点列表。界面脚本通过它读取地图。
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
    /// 生成一个区域的全部节点。第 1 个节点在区域最下面，最后一个节点是这个区域的 Boss。
    /// </summary>
    List<MapNode> CreateSector(int sectorNumber, SectorSettings settings)
    {
        List<MapNode> sectorNodes = new List<MapNode>();

        if (settings.nodeCount < 2)
        {
            Debug.LogWarning("区域 " + sectorNumber + " 的节点数至少要是 2：第 1 个是普通战斗或事件，最后一个是 Boss。");
        }

        for (int floorInSector = 1; floorInSector <= settings.nodeCount; floorInSector++)
        {
            NodeType nodeType = ChooseNodeType(floorInSector, settings);
            sectorNodes.Add(new MapNode(nodeType, sectorNumber, floorInSector));
        }

        return sectorNodes;
    }

    /// <summary>
    /// 决定区域内某一层的节点类型。判断有先后顺序：
    /// 1. 最后一层固定是 Boss。
    /// 2. 第 1 层和开头保护的层只能是普通战斗或未知事件。
    /// 3. 其余层按权重随机抽取。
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
    /// 按权重随机抽一种节点类型。普通战斗、精英、事件、休息区首尾相接排成一条线段，
    /// 掷一个随机数，落在哪一段就选哪种。开头保护的节点不能是精英或休息区，
    /// 所以把这两种的权重临时当作 0，它们就不会被抽到。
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

        // Random.Range(0, 总权重) 得到 0 到 “总权重减 1” 之间的整数，正好对应线段上的每一格。
        int roll = Random.Range(0, totalWeight);

        // 每个分界点都是前面所有权重的累加，用来划分线段。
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
    /// 把每个区域的节点类型打印到控制台。
    /// 输出格式例如：Sector 1: [Battle, Battle, Event, Elite, Rest, Battle, Boss]
    /// </summary>
    void PrintMapToConsole()
    {
        for (int sectorNumber = 1; sectorNumber <= TotalSectorCount; sectorNumber++)
        {
            List<string> typeNames = new List<string>();

            foreach (MapNode node in allNodes)
            {
                if (node.sector == sectorNumber)
                {
                    typeNames.Add(node.type.ToString());
                }
            }

            Debug.Log("Sector " + sectorNumber + ": [" + string.Join(", ", typeNames) + "]");
        }
    }
}
