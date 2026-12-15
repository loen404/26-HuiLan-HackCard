using UnityEngine;

/// <summary>
/// 硬件装备的设计数据。和 CardData 一样是 ScriptableObject，在 Project 窗口里新建成资产。
/// 目前只搭好了显示用的数据字段（名字、效果短句、背景描述），真正的属性加成和战斗效果留到第 10 步再补。
/// 在 Unity 菜单选择 Assets → Create → Hack Card Game → Equipment Data 即可新建一件装备。
///
/// 和哪些脚本配合：GameManager（Hardwares 列表保存玩家已拿到的装备），BattleManager（allEquipments 列表用来抽硬件奖池），
/// RewardSelectionController（玩家选中后加入 GameManager），BackpackPanelController（只读背包里显示名字、效果、描述）。
/// </summary>
[CreateAssetMenu(fileName = "NewEquipment", menuName = "Hack Card Game/Equipment Data")]
public class EquipmentData : ScriptableObject
{
    [Tooltip("显示给玩家看的硬件名字，例如“散热风扇”。")]
    public string equipmentName = "新硬件";

    [Tooltip("效果短句，用一句话说清这件硬件有什么用，例如“每回合开始时算力上限 +1”。只读背包会显示在“效果：”后面。")]
    public string effectText = "";

    [Tooltip("背景描述，可以写这件硬件的外观、来历或风味文字，只读背包会显示在效果下面。")]
    public string description = "";
}
