/// <summary>
/// 地图上节点的类型。节点只有这五种：普通战斗、精英战斗、未知事件、休息区、Boss。
/// 枚举只是一组固定名字，代码里写 NodeType.Battle 即可，不用手打字符串。
/// </summary>
public enum NodeType
{
    Battle, // 普通战斗（界面显示为红色）
    Elite,  // 精英战斗，比普通战斗更难，奖励更好（界面显示为紫色）
    Event,  // 未知事件，会随机发生一件事（界面显示为黄色）
    Rest,   // 休息区，可以在这里买装备、回血（界面显示为绿色）
    Boss    // 区域最后一关的首领（界面显示为黑色）。区域 3 的 Boss 是最终大 Boss
}

/// <summary>
/// 地图上一个节点的数据。它只记录类型、所在区域和区域内的层数，不挂在任何场景物体上。
/// 地图没有分叉，每一层只有一个节点，所以不再记录同层序号。
///
/// 和哪些脚本配合：MapGenerator（创建节点），MapUIController（读取节点生成按钮，决定点击后做什么）。
/// </summary>
public class MapNode
{
    public NodeType type;       // 节点类型，例如普通战斗或 Boss
    public int sector;          // 所在区域，1 到 3
    public int floorInSector;   // 在所在区域内的第几层，从 1 开始计数

    /// <summary>
    /// 创建一个新节点，并把类型、区域和区域内的层数记录下来。
    /// </summary>
    public MapNode(NodeType nodeType, int sectorNumber, int floorNumberInSector)
    {
        type = nodeType;
        sector = sectorNumber;
        floorInSector = floorNumberInSector;
    }
}
