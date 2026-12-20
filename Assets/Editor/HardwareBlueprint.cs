// ============================================================================
// 文件名：HardwareBlueprint.cs
// 所在目录：Assets/Editor/
// 负责什么：定义“一件硬件装备的生成蓝图”（HardwareBlueprint）。它只是编辑器里用来描述
//           “这件硬件叫什么、几号、什么档位、多少钱、什么效果类型”的普通数据类，不挂任何物体。
//           数据表文件（EquipmentBlueprintData.cs）用蓝图把 24 件硬件列出来，
//           EquipmentPoolBuilder 再照着蓝图去创建或更新 Assets/Data/Equipments/ 里的 EquipmentData 资产。
// 和哪些脚本配合：EquipmentPoolBuilder（读取蓝图生成资产）、EquipmentData（最终生成的资产类型）、
//                 EquipmentTier / HardwareEffect（档位与效果类型枚举，定义在 EquipmentData.cs）。
// ============================================================================

/// <summary>
/// 一件硬件装备的生成蓝图。只描述数据，不涉及运行时逻辑。
/// </summary>
public class HardwareBlueprint
{
    /// <summary>硬件编号（1~24），与规则表、图标文件名对应。</summary>
    public int number = 0;

    /// <summary>资产文件名（不含 .asset），例如 "equip_01_impact_nova"。</summary>
    public string assetName = "";

    /// <summary>玩家可见的硬件中文名，例如“冲击新星”。</summary>
    public string equipmentName = "";

    /// <summary>档位：普通 / 强力 / 顶级。</summary>
    public EquipmentTier tier = EquipmentTier.Normal;

    /// <summary>价格（信用点），按规则表每件单独定价。</summary>
    public int price = 60;

    /// <summary>战斗效果类型枚举。</summary>
    public HardwareEffect effectType = HardwareEffect.None;

    /// <summary>悬停小窗/背包显示的效果短句。</summary>
    public string effectText = "";

    /// <summary>悬停小窗/背包显示的背景风味描述。</summary>
    public string description = "";
}
