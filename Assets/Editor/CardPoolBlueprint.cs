// ============================================================================
// 文件名：CardPoolBlueprint.cs
// 所在目录：Assets/Editor/
// 负责什么：定义“一张卡牌的生成蓝图”（CardBlueprint）。它只是编辑器里用来描述
//           “这张牌叫什么、几费、什么品质、有哪些效果”的普通数据类，不挂任何物体。
//           各分组的数据文件（CardPoolData_Common 等）用蓝图把规则表里的牌一张张列出来，
//           CardPoolBuilder 再照着蓝图去创建或更新 Assets/Data/Cards/ 里的 CardData 资产。
// 和哪些脚本配合：CardPoolBuilder（读取蓝图生成资产）、CardPoolData_*（填写蓝图数据）、
//                 CardData / CardEffect / CardRarity / CardTag（蓝图里引用的数据类型）。
// 为什么单独建蓝图而不是直接用 CardData：
//   1. CardData 是 Unity 资产，直接 new 出来再填字段太绕，蓝图是纯 C# 对象，写数据表最直观；
//   2. 有些效果需要引用“另一张临时牌资产”（例如【带宽信贷】要生成一次性的【带宽转接】），
//      这时蓝图里先记下目标资产的英文文件名（grantCardAssetName），等所有资产都建好后再统一接引用。
// ============================================================================

using System.Collections.Generic;

/// <summary>
/// 一张卡牌的生成蓝图。只描述“这张牌长什么样”，不涉及任何运行时逻辑。
/// 调用时机：由各 CardPoolData_* 数据文件填写，CardPoolBuilder 遍历这些蓝图去实际操作资产。
/// </summary>
public class CardBlueprint
{
    /// <summary>卡牌编号（和规则文件里的 1~54 对应）。0 表示临时生成的辅助牌（不进可获取卡池）。</summary>
    public int number = 0;

    /// <summary>资产文件名（不含 .asset 后缀），例如 "Card_01_RunCommand"。生成后路径为 Assets/Data/Cards/资产文件名.asset。</summary>
    public string assetName = "";

    /// <summary>玩家可见的程序名字，例如“运行指令”。</summary>
    public string cardName = "";

    /// <summary>玩家可见的效果说明文字（不会出现在静态卡图上，用于背包/选牌弹窗等显示）。</summary>
    public string description = "";

    /// <summary>品质：Common 低级程序 / Rare 中级程序 / Legendary 高级程序。</summary>
    public CardRarity rarity = CardRarity.Common;

    /// <summary>打出消耗的算力。</summary>
    public int computeCost = 0;

    /// <summary>打出消耗的带宽。</summary>
    public int bandwidthCost = 0;

    /// <summary>目标类型：None 无目标 / SingleEnemy 单体敌人 / AllEnemies 全体敌人 / Self 自己。</summary>
    public CardTargetType targetType = CardTargetType.None;

    /// <summary>词条列表。可以空着，也可以有多个（双词条牌）。</summary>
    public CardTag[] tags = new CardTag[0];

    /// <summary>效果列表（蓝图里写好的模板效果），生成资产时会逐个复制成新的 CardEffect 实例。</summary>
    public CardEffect[] effects = new CardEffect[0];

    /// <summary>是否自带“保留”（回合结束不会进弃牌堆，直到被打出为止）。</summary>
    public bool selfRetain = false;

    /// <summary>是否自带【一次性】（打出后移出本场战斗，不进弃牌堆）。</summary>
    public bool oneTime = false;

    /// <summary>是否不能通过奖励、商店、事件、变化等途径获得（例如运行指令、沙盒隔离、噪声数据、临时牌）。</summary>
    public bool notObtainable = false;

    /// <summary>
    /// 需要给 GrantCardToHand 类效果绑定的“被授予临时牌”的资产文件名（不含扩展名）。
    /// 为空表示不需要绑定。为什么要单独存成名字而不是直接引用资产：
    /// 写蓝图的时候资产还没创建，只能先记名字，等 CardPoolBuilder 把所有资产建好后再按名字查到并填进效果里。
    /// </summary>
    public string grantCardAssetName = null;

    /// <summary>
    /// 创建一个效果的快捷方法，避免数据表里每次都要写一大串 new CardEffect { ... }。
    /// 调用时机：各 CardPoolData_* 数据文件列效果时调用。
    /// 参数 effectType：效果种类；参数 amount：效果数值（含义见 CardEffectType 注释）。
    /// 返回值：填好种类和数值的新 CardEffect。
    /// </summary>
    public static CardEffect Fx(CardEffectType effectType, int amount = 0)
    {
        CardEffect effect = new CardEffect();
        effect.effectType = effectType;
        effect.amount = amount;
        return effect;
    }
}
