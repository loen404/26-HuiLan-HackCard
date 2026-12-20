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

    [Header("效果")]

    [Tooltip("出牌时目标类型。需要选目标的卡，玩家先点卡再点目标。")]
    public CardTargetType targetType = CardTargetType.None;

    [Tooltip("卡牌效果列表，按顺序依次结算。新卡只用这个列表。")]
    public List<CardEffect> effects = new List<CardEffect>();

    [Header("词条")]

    [Tooltip("这张牌带有的词条。可以空着，也可以选多个。")]
    public List<CardTag> tags = new List<CardTag>();

    [Header("第 12 步新增标记")]

    [Tooltip("这张牌是否自带“保留”：回合结束时不会进弃牌堆，留在手牌里（直到被打出为止）。")]
    public bool selfRetain = false;

    [Tooltip("这张牌是否为【一次性】：打出后移出本场战斗，不进弃牌堆。")]
    public bool oneTime = false;

    [Tooltip("这张牌是否不能通过奖励、商店、事件、变化等途径获得（例如运行指令、沙盒隔离、噪声数据）。")]
    public bool notObtainable = false;

    [Header("卡面美术（方案 B）")]

    [Tooltip("底层卡图（512x768，铺满整张，只画图案不写字）。显示时叠在品质基底下面，透过基底上半部分的透明窗口露出来；留空时窗口里显示品质底色占位。")]
    public Sprite cardArt;
}
