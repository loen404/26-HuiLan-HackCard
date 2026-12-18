using System.Collections.Generic;

/// <summary>
/// 地图上节点的类型。普通战斗、精英战斗、未知事件、休息区、Boss，外加一区/二区首层专属的奖励节点。
/// 枚举只是一组固定名字，代码里写 NodeType.Battle 即可，不用手打字符串。
/// </summary>
public enum NodeType
{
    Battle, // 普通战斗（界面显示为红色）
    Elite,  // 精英战斗，比普通战斗更难，奖励更好（界面显示为紫色）
    Event,  // 未知事件，会随机发生一件事（界面显示为黄色）
    Rest,   // 休息区，可以在这里买装备、回血（界面显示为绿色）
    Boss,   // 区域最后一关的首领（界面显示为黑色）。区域 3 的 Boss 是最终大 Boss
    Reward  // 奖励节点：只出现在第一、第二区域的首层，进入后直接领取信用点和硬件三选一
}

/// <summary>
/// 事件节点的内部层级。只用于开发时分类（决定从哪个事件池抽事件、数值写多大），
/// 不在地图或事件面板上显示给玩家，玩家看到的仍然统一是“未知事件”。
/// 层级在地图生成时就随机好并写进 MapNode.eventTier，进入事件时直接读取，不再重新随机。
/// </summary>
public enum EventTier
{
    Normal,      // 普通事件：稳定、小幅得失
    HighRisk,    // 高风险事件：代价大，但可能有高回报
    HighReward   // 高收益事件：门槛或代价换较大收益
}

/// <summary>
/// 地图上一个节点的数据。它只记录类型、所在区域、区域内的层数、左路还是右路、是否已经进入过，
/// 以及事件节点的内部层级（eventTier）。不挂在任何场景物体上，只作为数据保存在 GameManager 里，跨场景保留。
///
/// 和哪些脚本配合：MapGenerator（创建节点并写入 GameManager），MapUIController（读取节点生成按钮，决定能否进入和点击后做什么），
/// GameManager（保存整张地图和进度，并负责节点完成后的推进）。
/// </summary>
public class MapNode
{
    public NodeType type;       // 节点类型，例如普通战斗或 Boss
    public int sector;          // 所在区域，1 到 3
    public int floorInSector;   // 在所在区域内的第几层，从 1 开始计数
    public int lane;            // 这一层的第几条路：0 是左路，1 是右路；Boss 层只有一个节点，固定为 0
    public bool isVisited;      // 是否已经进入过这个节点。进入过的节点不能再重复进入，界面会灰化
    public EventTier eventTier; // 仅事件节点有意义：这个事件属于普通/高风险/高收益哪一档。地图生成时随机写入并一直保存，进入事件时只读不改；非事件节点保持默认值 Normal
    public string eventId;      // 仅事件节点有意义：地图生成时抽好的具体事件编号（EventCatalog 里的 id，例如 "N1"）。进入事件时按这个编号查事件内容，暂时退出再继续也不会变；非事件节点为空字符串
    public CardData[] resolvedOptionCards; // 仅事件节点有意义：进入事件时给“获得【XXX】”这类选项抽定的具体程序，下标和选项下标一一对应，没有抽定具体程序的选项对应位置为 null。进入事件后只确定一次，暂时退出再继续也不会重新抽
    public int eventChosenOption; // 仅事件节点有意义：已经选了第几个选项，-1 表示还没选。暂时退出再继续时用它恢复“结果显示阶段”，不会让玩家重新选
    public string eventResultText; // 仅事件节点有意义：选完选项后的结果文本（含实际发生的摘要）。暂时退出再继续时显示同一份结果
    public List<RewardPool> rewardPools; // 仅奖励节点有意义：进入奖励节点时生成并保存的固定奖池（信用点 + 硬件三选一）。第一次进入时生成，之后暂时退出再继续都沿用这一份，不会重新抽；非奖励节点为 null

    /// <summary>
    /// 创建一个新节点，并把类型、区域、层数、左右路记录下来。
    /// 参数 laneNumber 默认是 0，Boss 节点不需要单独传。
    /// 事件层级 eventTier 不在这里传，由 MapGenerator 生成事件节点时用 RollEventTier 随机后写入。
    /// 事件编号 eventId 同样由 MapGenerator 在生成地图时抽好写入，初始为空字符串。
    /// </summary>
    public MapNode(NodeType nodeType, int sectorNumber, int floorNumberInSector, int laneNumber = 0)
    {
        type = nodeType;
        sector = sectorNumber;
        floorInSector = floorNumberInSector;
        lane = laneNumber;
        eventTier = EventTier.Normal;
        eventId = "";
        resolvedOptionCards = null;
        eventChosenOption = -1;
        eventResultText = "";
    }
}
