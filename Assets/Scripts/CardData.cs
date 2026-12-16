using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 一张卡牌的“设计数据”，不是战斗中那张被打出去的牌。
///
/// ScriptableObject 是 Unity 的数据资产：它不挂在场景物体上，
/// 而是在 Project 窗口里变成一个可以点开编辑的文件。
/// 例如“端口扫描”只需要一份数据，很多地方都可以引用同一份。
///
/// 在 Unity 菜单选择 Assets → Create → Hack Card Game → Card Data 即可新建一张卡。
///
/// 和哪些脚本配合：BattleManager（出牌时读取费用和数值，抽牌时取牌），GameManager（Deck 列表保存这局的卡），
/// RewardPool（奖励选项就是这种卡），BattleUITest（按钮上显示卡名和费用）。
/// </summary>
[CreateAssetMenu(fileName = "NewCard", menuName = "Hack Card Game/Card Data")]
public class CardData : ScriptableObject
{
    [Header("基础信息")]

    [Tooltip("显示给玩家看的程序名字，例如“端口扫描”。")]
    public string cardName = "新程序";

    [TextArea(2, 5)]
    [Tooltip("显示给玩家看的效果说明。")]
    public string description = "";

    [Tooltip("卡牌品质（内部叫白卡/蓝卡/金卡；玩家界面显示为低级程序/中级程序/高级程序）。新建卡牌时默认是普通。")]
    public CardRarity rarity = CardRarity.Common;

    [Header("打出消耗")]

    [Tooltip("打出这张牌需要消耗的算力。")]
    public int computeCost = 1;

    [Tooltip("打出这张牌需要消耗的带宽。")]
    public int bandwidthCost = 1;

    [Header("数值")]

    [Tooltip("这张牌造成的伤害。0 表示这张牌不造成伤害。旧字段，保留到战斗改造完成后删除，新卡请用 effects。")]
    public int damage = 0;

    [Tooltip("这张牌提供的防御（护盾）。0 表示这张牌不加护盾。旧字段，保留到战斗改造完成后删除，新卡请用 effects。")]
    public int defense = 0;

    [Header("效果")]

    [Tooltip("出牌时目标类型。需要选目标的卡，玩家先点卡再点目标。")]
    public CardTargetType targetType = CardTargetType.None;

    [Tooltip("卡牌效果列表，按顺序依次结算。新卡只用这个列表。")]
    public List<CardEffect> effects = new List<CardEffect>();

    [Header("词条")]

    [Tooltip("这张牌带有的词条。可以空着，也可以选多个。")]
    public List<CardTag> tags = new List<CardTag>();
}
