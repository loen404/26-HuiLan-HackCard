using UnityEngine;

/// <summary>
/// 硬件装备的设计数据（占位版）。和 CardData 一样是 ScriptableObject，在 Project 窗口里新建成资产。
/// 目前只有名字，因为奖励按钮要显示名字。效果、属性等字段以后再补。
/// 在 Unity 菜单选择 Assets → Create → Hack Card Game → Equipment Data 即可新建一件装备。
///
/// 和哪些脚本配合：GameManager（Hardwares 列表保存玩家已拿到的装备），BattleManager（allEquipments 列表用来抽硬件奖池），
/// RewardSelectionController（玩家选中后加入 GameManager）。
/// </summary>
[CreateAssetMenu(fileName = "NewEquipment", menuName = "Hack Card Game/Equipment Data")]
public class EquipmentData : ScriptableObject
{
    [Tooltip("显示给玩家看的硬件名字，例如“散热风扇”。")]
    public string equipmentName = "新硬件";
}
