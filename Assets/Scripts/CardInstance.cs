// ============================================================================
// 文件名：CardInstance.cs
// 所在目录：Assets/Scripts/
// 负责什么：表示“战斗里的一张具体的牌”。CardData 是卡牌的设计数据（所有同名卡共用一份），
//           而 CardInstance 是某一场战斗里那“一张”牌，除了指向 CardData，还自带只属于这一张牌的状态：
//           比如它现在有没有带“保留”、是不是一次性的临时牌、在手里累计打出了几张渗透牌等。
// 挂在哪里：不挂任何物体，不是 MonoBehaviour，只是普通 C# 类，由 BattleManager 的牌堆列表保存。
// 和哪些脚本配合：BattleManager（抽牌堆、手牌、弃牌堆都存 CardInstance）、BattleUITest（读 instance.data 显示手牌）、
//                 CardData（设计数据）、CardTextBuilder（拼卡面文字）。
// ============================================================================

/// <summary>
/// 战斗中的一张牌实例。
/// 为什么要单独建这个类，而不是继续直接用 CardData：
/// 1. 同名卡可能有好几张，每张的状态不一样（比如只有其中一张被【常驻内存】标记了“本场战斗保留”）；
/// 2. “保留一回合”“一次性”“临时生成”这些状态只在一场战斗里有效，不能写到 CardData 资产上（否则会影响下一局）；
/// 3. 以后【计数打击】这类牌还需要在“这一张牌”上记录累计打出的渗透牌数，也需要实例状态。
/// </summary>
public class CardInstance
{
    /// <summary>
    /// 这张牌对应的卡牌设计数据（名字、费用、效果、品质等都在它里面）。
    /// 每个实例都必须指向一个有效的 CardData，界面和结算都靠它读取数值。
    /// </summary>
    public CardData data;

    /// <summary>
    /// 是否“保留到打出为止”（本场战斗保留）：为 true 时，回合结束弃牌会跳过这张牌，它会一直留在手牌里，直到被打出。
    /// 来源：卡牌自带的“保留”效果、或【常驻内存】这类指定一张手牌本场保留的效果。
    /// </summary>
    public bool retainUntilPlayed = false;

    /// <summary>
    /// 是否“保留一回合”：为 true 时，跳过下一次回合结束的弃牌，并在这个回合结束时把标记清掉，再下一个回合结束正常弃掉。
    /// 来源：【批量挂起】这类让手牌保留一回合的效果。
    /// </summary>
    public bool retainOneTurn = false;

    /// <summary>
    /// 是否是一次性临时牌：打出后移出本场战斗，不进弃牌堆。
    /// 来源：【带宽信贷】生成的临时【带宽转接】、怪物塞进来的【噪声数据】等。
    /// 正常从卡组来的牌，这个值由 CardData.oneTime 决定（打出时判断）。
    /// </summary>
    public bool oneTime = false;

    /// <summary>
    /// 这张牌在手里时累计打出的渗透词条牌数量（给【计数打击】这类统计类牌用）。
    /// 目前先预留，等 12-6 小步实现计数打击时再用。
    /// </summary>
    public int exploitCountInHand = 0;

    /// <summary>
    /// 创建一个牌实例，指向某张卡牌数据，并把卡牌资产自带的“保留/一次性”标记复制到实例上。
    /// 调用时机：战斗开始从卡组装填抽牌堆、从待抽程序堆生成临时牌、怪物往抽牌堆塞垃圾牌时调用。
    /// 参数 cardData：卡牌设计数据，传 null 也能创建，但结算时会跳过（建议不要传 null）。
    /// 没有返回值，直接创建一个新实例。
    /// </summary>
    public CardInstance(CardData cardData)
    {
        data = cardData;

        // 把卡牌资产上的标记复制一份到实例上，之后战斗中只改实例，不改资产。
        if (cardData != null)
        {
            retainUntilPlayed = cardData.selfRetain;
            oneTime = cardData.oneTime;
        }
    }

    /// <summary>
    /// 判断这张牌是否能被打出（通常用来跳过 data 为空的不合法实例）。
    /// 调用时机：BattleManager 出牌检查、BattleUITest 刷新手牌按钮时调用。
    /// 返回值：data 不为空返回 true，否则返回 false。
    /// </summary>
    public bool IsValid()
    {
        return data != null;
    }
}
