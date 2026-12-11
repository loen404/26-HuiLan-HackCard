/// <summary>
/// 地图上节点的类型。节点只有这五种：普通战斗、精英战斗、未知事件、休息区、Boss。
/// 枚举只是一组固定名字，代码里写 NodeType.Battle 即可，不用手打字符串。
/// </summary>
public enum NodeType
{
    Battle, // 普通战斗
    Elite,  // 精英战斗，比普通战斗更难，奖励更好
    Event,  // 未知事件，会随机发生一件事
    Rest,   // 休息区，可以在这里买装备、回血
    Boss    // 楼层首领，每层的最后一关
}

/// <summary>
/// 地图上一个节点的数据。它只记录类型、所在层和同层序号，不挂在任何场景物体上。
/// 地图生成器会创建很多个这样的对象，之后界面和战斗逻辑都可以读取它们。
/// </summary>
public class MapNode
{
    public NodeType type;  // 节点类型，例如普通战斗或 Boss
    public int floor;      // 节点所在的层数，从 1 开始计数，和控制台日志的编号一致
    public int index;      // 节点在同一层里的序号，从 1 开始计数

    /// <summary>
    /// 创建一个新节点，并把类型、层数和序号记录下来。
    /// </summary>
    public MapNode(NodeType nodeType, int floorNumber, int indexInFloor)
    {
        type = nodeType;
        floor = floorNumber;
        index = indexInFloor;
    }
}
