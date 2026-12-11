using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 爬塔地图生成器。挂在场景里的一个空物体上，游戏开始时自动生成一整张地图，
/// 并把每一层的节点类型打印到控制台，方便检查生成结果。
/// </summary>
public class MapGenerator : MonoBehaviour
{
    [Header("地图大小")]

    [Tooltip("地图一共有多少层，包括第一层和最后一层的 Boss 层。")]
    public int totalFloors = 15;

    [Tooltip("每一层有多少个节点。最后一层固定只有 1 个 Boss，不受这个数值影响。")]
    public int nodesPerFloor = 4;

    [Header("中间层节点权重")]

    [Tooltip("中间层出现普通战斗的权重。四个权重加起来是总权重，某种节点的概率等于它的权重除以总权重。默认 70。")]
    public int battleWeight = 70;

    [Tooltip("中间层出现精英战斗的权重。默认 15。")]
    public int eliteWeight = 15;

    [Tooltip("中间层出现未知事件的权重。默认 15。")]
    public int eventWeight = 15;

    [Tooltip("中间层出现休息区的权重。默认 10。")]
    public int restWeight = 10;

    // 生成好的整张地图。外层列表是每一层，内层列表是这一层的所有节点。
    // 只在脚本内部使用，所以设为 private，不暴露给 Inspector。
    private List<List<MapNode>> mapFloors = new List<List<MapNode>>();

    /// <summary>
    /// 游戏开始时 Unity 自动调用一次。直接生成地图，运行后马上能在控制台看到结果。
    /// </summary>
    void Start()
    {
        GenerateMap();
    }

    /// <summary>
    /// 生成整张地图。每次调用都会先清空旧地图，再从第一层开始逐层生成。
    /// 生成完成后，把每一层的节点类型打印到控制台。
    /// </summary>
    public void GenerateMap()
    {
        mapFloors.Clear();

        for (int floorNumber = 1; floorNumber <= totalFloors; floorNumber++)
        {
            List<MapNode> floorNodes = CreateFloor(floorNumber);
            mapFloors.Add(floorNodes);
        }

        PrintMapToConsole();
    }

    /// <summary>
    /// 计算某一层应该生成几个节点。最后一层固定只有 1 个 Boss，其余层使用 nodesPerFloor。
    /// </summary>
    int GetNodeCountForFloor(int floorNumber)
    {
        if (floorNumber == totalFloors)
        {
            return 1;
        }

        return nodesPerFloor;
    }

    /// <summary>
    /// 生成指定层的全部节点。节点数量由 GetNodeCountForFloor 决定，每个节点的类型由 ChooseNodeType 决定，序号从 1 开始排。
    /// </summary>
    List<MapNode> CreateFloor(int floorNumber)
    {
        List<MapNode> floorNodes = new List<MapNode>();
        int nodeCount = GetNodeCountForFloor(floorNumber);

        for (int indexInFloor = 1; indexInFloor <= nodeCount; indexInFloor++)
        {
            NodeType nodeType = ChooseNodeType(floorNumber);
            floorNodes.Add(new MapNode(nodeType, floorNumber, indexInFloor));
        }

        return floorNodes;
    }

    /// <summary>
    /// 决定某一层的节点类型。第一层固定为普通战斗，最后一层固定为 Boss，
    /// 其余层用权重随机抽取。
    /// </summary>
    NodeType ChooseNodeType(int floorNumber)
    {
        if (floorNumber == 1)
        {
            return NodeType.Battle;
        }

        if (floorNumber == totalFloors)
        {
            return NodeType.Boss;
        }

        return PickRandomMiddleNodeType();
    }

    /// <summary>
    /// 按权重随机挑出中间层的节点类型。
    /// 做法是把四种权重首尾相接排成一条线段，掷一个随机数，落在哪一段就选哪种类型。
    /// 例如权重是 70、15、15、10 时，总权重是 110。
    /// 0 到 69 是普通战斗，70 到 84 是精英，85 到 99 是事件，100 到 109 是休息区。
    /// </summary>
    NodeType PickRandomMiddleNodeType()
    {
        int totalWeight = battleWeight + eliteWeight + eventWeight + restWeight;

        if (totalWeight <= 0)
        {
            Debug.LogWarning("中间层的权重总和不能为 0，本次先改用普通战斗。");
            return NodeType.Battle;
        }

        // Random.Range(0, 数字) 的结果是 0 到 “数字减 1” 之间的整数，
        // 正好对应线段上的每一格。
        int roll = Random.Range(0, totalWeight);

        if (roll < battleWeight)
        {
            return NodeType.Battle;
        }

        if (roll < battleWeight + eliteWeight)
        {
            return NodeType.Elite;
        }

        if (roll < battleWeight + eliteWeight + eventWeight)
        {
            return NodeType.Event;
        }

        return NodeType.Rest;
    }

    /// <summary>
    /// 把每一层的节点类型按层打印到控制台。
    /// 输出格式例如：Floor 1: [Battle, Battle, Battle, Battle]
    /// </summary>
    void PrintMapToConsole()
    {
        for (int floorIndex = 0; floorIndex < mapFloors.Count; floorIndex++)
        {
            List<string> typeNames = new List<string>();

            foreach (MapNode node in mapFloors[floorIndex])
            {
                typeNames.Add(node.type.ToString());
            }

            // 列表下标从 0 开始，层数从 1 开始，所以显示时要加 1。
            int displayFloorNumber = floorIndex + 1;
            Debug.Log("Floor " + displayFloorNumber + ": [" + string.Join(", ", typeNames) + "]");
        }
    }
}
