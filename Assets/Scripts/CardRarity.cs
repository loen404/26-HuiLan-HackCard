/// <summary>
/// 卡牌品质。每张牌只能有一种品质，用来区分普通牌、稀有牌和传说牌。
///
/// 这是枚举，不是挂在物体上的组件。CardData 会用一个字段记下这张牌的品质，
/// 目前只有 CardData 记录品质，还没有脚本根据品质做判断。以后做掉落或界面颜色时再用。
///
/// 和哪些脚本配合：CardData（rarity 字段）。
/// </summary>
public enum CardRarity
{
    Common,    // 普通（白卡）
    Rare,      // 稀有（蓝卡）
    Legendary  // 传说（金卡）
}
