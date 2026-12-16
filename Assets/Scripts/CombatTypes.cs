using System.Collections.Generic;
using UnityEngine;

// 这个脚本只放战斗用的“名词定义”，包括效果、目标、意图、buff 和怪物行动的数据结构。
// 它不挂在任何物体上，也不是 MonoBehaviour，只被其他脚本引用。
// 和哪些脚本配合：CardData（用 CardEffect 和 CardTargetType）、BattleManager（结算效果、执行怪物意图），
// PlayerStatus 和 EnemyStatus（用 BuffEntry 记录毒和强化），EnemyIntentUI（根据 EnemyIntent 显示图标）。

/// <summary>
/// 卡牌效果的种类。一张卡可以有多个效果，按列表顺序依次结算。
/// 目前支持：伤害、护盾、毒、抽牌、召唤。
/// </summary>
public enum CardEffectType
{
    Damage,  // 造成伤害，数值是伤害量
    Shield,  // 获得护盾，数值是护盾量
    Poison,  // 施加毒，数值是层数。每次触发伤害等于层数，然后层数减 1，毒无视护盾
    Draw,    // 抽牌，数值是张数
    Summon   // 召唤单位，数值是召唤物攻击力，生命和行动次数见 CardEffect 的其他字段
}

/// <summary>
/// 卡牌的目标类型。决定出牌时是否需要玩家先选目标。
/// </summary>
public enum CardTargetType
{
    None,        // 不需要目标，例如护盾、抽牌
    SingleEnemy, // 单体敌人，玩家先点卡，再点目标
    AllEnemies,  // 全体敌人，直接结算
    Self         // 自己，直接结算
}

/// <summary>
/// 怪物准备做的动作类型。
/// Unknown（未知）专门用来放很难归类的特殊效果，具体做什么由 EnemyActionData 的 specialId 决定。
/// </summary>
public enum EnemyIntent
{
    Attack,  // 攻击：对召唤物或玩家造成伤害
    Defend,  // 防御：给自己加护盾
    Buff,    // 强化：给自己加攻击加成，持续若干回合
    Unknown  // 未知：特殊效果，界面显示问号，不显示具体数值
}

/// <summary>
/// 怪物强化类行动要施加给谁。
/// Self 表示给怪物自己上正面强化；Player 表示给玩家上负面削弱（规则：负面效果只锁定玩家，不会对召唤物施放）。
/// </summary>
public enum EnemyActionTarget
{
    Self,   // 给怪物自己
    Player  // 给玩家
}

/// <summary>
/// 意图图标的数值档位。规则要求不显示数字，只用图标细微差别区分强弱。
/// None 表示不需要分档（例如未知意图）；Low 低档、Mid 中档、High 高档。
/// </summary>
public enum EnemyIntentLevel
{
    None,  // 不分档，例如未知意图
    Low,   // 低档
    Mid,   // 中档
    High   // 高档
}

/// <summary>
/// 界面上显示的一个怪物意图。BattleManager 在进入出牌阶段时把怪物本回合的行动整理成这个结构，
/// 界面只读它来画图标：用 intent 决定攻击/防御/强化/未知，用 level 决定同种意图的细微差别，
/// 用 buffTarget 区分“强化自己”和“削弱玩家”。
/// 为什么要把分档结果提前算好：界面不该自己判断规则，数值怎么分档统一放在 EnemyIntentRules 里，改规则只改一处。
/// </summary>
public class EnemyIntentInfo
{
    public EnemyIntent intent = EnemyIntent.Attack;       // 意图大类：攻击/防御/强化/未知
    public int value = 0;                                 // 攻击：单段伤害（用来分档）；防御：总护盾；其他暂不使用
    public int hitCount = 1;                              // 仅攻击用：这一回合该类攻击的总段数。多段攻击时界面显示“X段数”
    public EnemyActionTarget buffTarget = EnemyActionTarget.Self; // 仅强化意图用：区分正面强化（给自己）和负面削弱（给玩家）
    public EnemyIntentLevel level = EnemyIntentLevel.None; // 数值档位，决定图标用低/中/高档的占位颜色和圆点数量
}

/// <summary>
/// 意图数值分档规则。只做纯计算，不碰任何游戏状态，方便界面和测试共用。
/// 规则（设计者已确认）：
///   攻击：1~9 低档，10~19 中档，20 及以上高档；
///   防御：1~9 低档，10 及以上高档；
///   强化：不分数值档位，只用 buffTarget 区分正面/负面。
/// </summary>
public static class EnemyIntentRules
{
    /// <summary>
    /// 把攻击总伤害换算成档位。
    /// 调用时机：BattleManager 整理怪物意图、或测试检查分档时调用。
    /// 参数 damage：这一回合该类攻击的总伤害（多次攻击已经加在一起）。返回值：Low / Mid / High。
    /// 为什么小于等于 9 都算低档：规则写的是 1~9 低档，0 或负数属于异常数据，归到低档不会让图标消失。
    /// </summary>
    public static EnemyIntentLevel GetAttackLevel(int damage)
    {
        if (damage >= 20)
        {
            return EnemyIntentLevel.High;
        }
        if (damage >= 10)
        {
            return EnemyIntentLevel.Mid;
        }
        return EnemyIntentLevel.Low;
    }

    /// <summary>
    /// 把防御总护盾换算成档位。
    /// 调用时机：BattleManager 整理怪物意图、或测试检查分档时调用。
    /// 参数 shield：这一回合该类防御的总护盾。返回值：Low / High。
    /// </summary>
    public static EnemyIntentLevel GetDefendLevel(int shield)
    {
        return shield >= 10 ? EnemyIntentLevel.High : EnemyIntentLevel.Low;
    }
}

/// <summary>
/// buff 的种类。
/// </summary>
public enum BuffType
{
    Poison,   // 毒（界面显示为“蠕虫”）：层数决定每次触发的伤害，每次触发后层数减 1
    Strength  // 强化：每层让自己打出的攻击伤害 +1，持续若干回合；不影响蠕虫伤害和召唤物伤害
}

/// <summary>
/// 卡牌里的一条效果。CardData 里放一个列表，每项是一条效果。
/// 声明为 [System.Serializable]，Unity 才会在 Inspector 里显示它。
/// </summary>
[System.Serializable]
public class CardEffect
{
    [Tooltip("效果种类。")]
    public CardEffectType effectType = CardEffectType.Damage;

    [Tooltip("效果数值。伤害填伤害量，护盾填护盾量，蠕虫填层数，抽牌填张数，召唤填召唤物攻击力。")]
    public int amount = 0;

    [Tooltip("仅召唤用：召唤物的生命。被怪物攻击时先扣这里。")]
    public int summonHealth = 0;

    [Tooltip("仅召唤用：召唤物能行动（攻击）的次数，用完后消失。")]
    public int summonActions = 0;
}

/// <summary>
/// 身上的一个 buff（毒、强化等）。只在战斗中存在，不在 Inspector 里配置，所以不加 Serializable。
/// 毒没有持续时间，只看层数，所以 remainingTurns 保持 -1，表示不按时间消失。
/// 强化有持续时间，每次触发后 remainingTurns 减 1，减到 0 就移除。
/// </summary>
public class BuffEntry
{
    public BuffType type;           // buff 种类
    public int stacks;              // 层数或数值：毒是层数，强化是攻击加成
    public int remainingTurns = -1; // 剩余回合数，-1 表示不会按时间消失

    // 施加的先后顺序。结算 buff 时按这个数字从小到大处理，保证先施加的先触发。
    public int appliedOrder;
}

/// <summary>
/// 一个召唤物。玩家的召唤物最多 3 个，存放在 BattleManager 的召唤列表里。
/// 它有自己的生命和剩余行动次数，行动次数用完或生命归零就消失。
/// </summary>
public class SummonUnit
{
    public string name;        // 召唤物名字，界面上显示用
    public int attack;         // 每次行动造成的伤害
    public int health;         // 当前生命，被怪物攻击时先扣这里
    public int actionsLeft;    // 还能行动（攻击）几次
    public int summonOrder;    // 召唤的先后顺序，用来决定谁先行动、谁先被攻击
    public Sprite iconSprite;  // 召唤物图标（预留给美术资源用）。现在所有召唤物共用 BattleUITest 上的一个图标字段；这里留空时界面显示占位方块
}

/// <summary>
/// 怪物的一条行动，在 Inspector 里配置。
/// </summary>
[System.Serializable]
public class EnemyActionData
{
    [Tooltip("行动类型：攻击、防御、强化、未知。")]
    public EnemyIntent intent = EnemyIntent.Attack;

    [Tooltip("数值：攻击填每次的伤害，防御填护盾量，强化填攻击加成。未知行动可以不填。")]
    public int amount = 0;

    [Tooltip("攻击次数。每一次都单独选目标：有召唤物就先打最早的，溢出的伤害不转移。")]
    public int hitCount = 1;

    [Tooltip("仅 Buff 意图用：要施加的 buff 种类。给自己默认用强化（Strength），给玩家负面默认用毒/蠕虫（Poison）。")]
    public BuffType buffType = BuffType.Strength;

    [Tooltip("仅 Buff 意图用：强化类效果施加给谁。Self 给自己上正面强化，Player 给玩家上负面削弱（只锁定玩家，不对召唤物施放）。")]
    public EnemyActionTarget buffTarget = EnemyActionTarget.Self;

    [Tooltip("仅 Buff 意图用：buff 持续的回合数。填 -1 表示不会按回合数消失（例如蠕虫）。")]
    public int durationTurns = -1;

    [Tooltip("仅未知行动用：特殊效果的名字，例如 reflect。代码里按这个名字决定具体做什么。")]
    public string specialId = "";
}

/// <summary>
/// 怪物的一个回合，里面最多两条行动。同类意图在界面上只显示一个图标。
/// </summary>
[System.Serializable]
public class EnemyTurnData
{
    [Tooltip("这个回合的全部行动，按顺序执行。")]
    public List<EnemyActionData> actions = new List<EnemyActionData>();
}
