using System.Collections.Generic;
using UnityEngine;

// 这个脚本只放战斗用的“名词定义”，包括效果、目标、意图、buff 和怪物行动的数据结构。
// 它不挂在任何物体上，也不是 MonoBehaviour，只被其他脚本引用。
// 和哪些脚本配合：CardData（用 CardEffect 和 CardTargetType）、BattleManager（结算效果、执行怪物意图），
// PlayerStatus 和 EnemyStatus（用 BuffEntry 记录毒和强化），EnemyIntentUI（根据 EnemyIntent 显示图标）。

/// <summary>
/// 卡牌效果的种类。一张卡可以有多个效果，按列表顺序依次结算。
/// 原有 5 种（Damage、Shield、Poison、Draw、Summon）保留在最前面，保证旧卡牌资产里存的数字序号不变；
/// 第 12 步卡池扩充新增的效果类型全部追加在后面。
/// 第 12-1 小步只把类型和字段定义好，具体结算逻辑在后面的小步里逐个实现。
/// </summary>
public enum CardEffectType
{
    Damage,  // 造成伤害，数值是伤害量（默认单体；可用 hitCount 设为多段，每段各自吃强化加成）
    Shield,  // 获得护盾，数值是护盾量
    Poison,  // 施加毒，数值是层数。每次触发伤害等于层数，然后层数减 1，毒无视护盾
    Draw,    // 抽牌，数值是张数
    Summon,  // 召唤单位，数值是召唤物攻击力，生命和行动次数见 CardEffect 的其他字段

    // ===== 以下为第 12 步新增（追加在原有 5 种后面，序号不能改动） =====

    DamageAll,                        // 对所有敌人造成 amount 点伤害（支持 bonusAmount + bonusCondition 条件加成）
    GainCompute,                      // 立即获得 amount 点算力（可临时超过上限）
    GainBandwidth,                    // 立即获得 amount 点带宽（可临时超过上限）
    IncreaseMaxCompute,               // 本场战斗算力上限 +amount（不立刻恢复算力）
    TurnStartGainShield,              // 本场战斗每回合开始时获得 amount 点护盾（在回合开始强制清零护盾之后结算）
    KeepShieldPercent,                // 本场战斗回合开始时保留 amount% 的护盾（按 shieldKeepRatio 实现，向上取整）
    ExtraDrawPerTurn,                 // 本场战斗每回合多抽 amount 张程序
    NextCardComputeDiscount,          // 玩家打出的下一张牌算力消耗 -amount（最低 0）
    NextCardCostZero,                 // 玩家打出的下一张牌消耗变为 0（不叠加，覆盖减费）
    ApplyStrength,                    // 给玩家施加 amount 层强化，持续 durationTurns 回合
    DelayedCompute,                   // 下回合开始时获得 amount 点算力（在回合开始算力强制变上限之后结算）
    DelayedBandwidth,                 // 下回合开始时获得 amount 点带宽（在回合开始带宽结算之后结算）
    RetainAllHandOneTurn,             // 当前所有手牌（除正在打出的这张）保留一回合
    RetainChosenHandCard,             // 选择一张手牌，使其本场战斗保留（直到打出为止）
    DrawFromDrawPileChoice,           // 从待抽程序堆里指定获得 amount 张程序（加入手牌）
    CascadePlayExploit,               // 随机免费打出手牌中 1 张渗透词条牌（不消耗资源、不触发减费类效果）
    ExploitShieldThisTurn,            // 本回合每打出一张渗透牌，获得 amount 点护盾（自身打出时不触发）
    WeakenPoisonedEnemies,            // 所有拥有蠕虫的敌人获得虚弱，持续回合数等于其当前蠕虫层数
    DamageEqualToShield,              // 对目标造成等同于玩家当前护盾值的伤害（不消耗护盾）
    ShieldReflectBattleLong,          // 本场战斗敌人每对玩家造成一次伤害，敌人受到 amount 点伤害（多段每段都算）
    IncomingDamageReductionThisTurn,  // 本回合玩家受到的每段伤害 -amount（最低 0，只对玩家生效）
    KeepAllShieldNextTurn,            // 下回合开始时保留所有护盾（优先级高于 KeepShieldPercent）
    GainShieldRandomDamagePassive,    // 本场战斗玩家每次获得护盾时，对随机敌人造成 amount 点伤害
    TriggerPoison,                    // 立即触发目标蠕虫 hitCount 次；无蠕虫时改为造成 fallbackDamage 点伤害；secondTriggerKeepsStacks 决定第二次是否不扣层
    DoublePoison,                     // 使目标蠕虫层数翻倍
    DrawOnPoisonTrigger,              // 本场战斗每当敌人触发一次蠕虫，抽 amount 张程序
    HealOnPoisonTrigger,              // 本场战斗每当敌人触发一次蠕虫，回复该次蠕虫层数 amount% 的血量（向上取整）
    EnemiesGainPoisonAtTurnStart,     // 本场战斗玩家回合开始时，每个敌人获得 amount 层蠕虫
    ImmediateSummonAction,            // 本回合玩家所有子线程立即各行动 amount 次（不消耗剩余持续回合）
    IncreaseMaxSummonCount,           // 本场战斗子线程数量上限 +amount
    SummonDeathDamagePassive,         // 本场战斗子线程死亡（含被顶掉）时，对随机敌人造成等同于其攻击力的伤害
    SummonOnCardPlayedPassive,        // 本场战斗每打出一张牌召唤 1 个子线程（amount=攻击力，summonHealth、summonActions；maxTriggersPerTurn 每回合上限）
    AccumulatedDamageToCompute,       // 本场战斗每累计造成 amount 点玩家伤害，获得 bonusAmount 点算力（触发后扣掉阈值重新累计）
    ExploitCountDamage,               // 在手中累计打出的渗透牌数 × amount 点伤害（打出本张自己不算）
    Weaken,                           // 对目标施加持续 durationTurns 回合的虚弱（最终伤害 ×75%）
    GrantCardToHand,                  // 立即或定期把一张临时牌加入手牌（grantCard 指定卡牌；grantCardOneTime 指定是否带一次性；everyTurns 为 0 立即，>0 每 N 回合）
    WeakenTarget,                     // 对单体目标施加持续 durationTurns 回合的虚弱（同 Weaken，保留给单体虚弱牌使用）
    AutoEnterHandWhenBandwidthFull,   // 当你的带宽等于上限时，这张牌立即从待抽堆或弃置堆加入手牌（手牌满 10 张时不触发；不设次数限制）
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
/// 第 13 步新增 Summon（召唤小怪），放在枚举最后，保证旧枚举序号不变；塞垃圾牌、蓄力等走 Unknown + specialId。
/// </summary>
public enum EnemyIntent
{
    Attack,  // 攻击：对召唤物或玩家造成伤害
    Defend,  // 防御：给自己或友方加护盾
    Buff,    // 强化：给自己、友方或玩家施加 buff
    Unknown, // 未知：特殊效果（蓄力、塞垃圾牌等），界面显示问号，不显示具体数值
    Summon   // 召唤：在场上召唤一只小怪（第 13 步新增，放在最后以保持旧枚举序号不变）
}

/// <summary>
/// 第 13 步新增：给“友方”加护盾 / 加强化时，作用范围是哪些怪物。
/// 规则里精英和 Boss 有“给所有友方加护盾”“给携带的小怪加强化”两种队友辅助。
/// 为什么单独做这个枚举，而不是复用 buffTarget：buffTarget 只有“给自己/给玩家”，
/// 队友辅助需要指向同一阵营里的其他怪物，含义完全不同，混用容易配错。
/// </summary>
public enum EnemySupportScope
{
    None,         // 不作用于友方（普通攻击/防御/给自己或给玩家上 buff 时的默认值）
    AllAllies,    // 给场上所有存活怪物（包括自己），例如审计官狂暴后“给所有友方加护盾 4”
    OtherAllies   // 给场上除自己以外的所有存活怪物，例如看门狗“给携带的小怪加护盾 3”、核心加密锁“给携带的小怪加强化”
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
    Strength, // 强化：每层让自己打出的攻击伤害 +1，持续若干回合；不影响蠕虫伤害和召唤物伤害
    Weaken,   // 虚弱：没有层数、只有持续时间；最终伤害 ×75%（先算强化加成，再乘 75%）
    Taunt     // 嘲讽（第 13 步新增）：出场自带、永久、无层数；场上存在嘲讽敌人时，玩家单体程序只能选嘲讽敌人，子线程也优先攻击嘲讽敌人
}

/// <summary>
/// 伤害/护盾效果的条件加成类型（第 12 步新增）。
/// 用在 CardEffect.bonusCondition 上：满足条件时，这次效果额外加上 bonusAmount。
/// 例如【暴力拆解】打有护盾的目标多 4 点伤害、【隔离沙箱】在没有护盾时多 4 点护盾。
/// </summary>
public enum EffectBonusCondition
{
    None,                  // 无条件
    TargetHasShield,       // 目标是敌人且当前有护盾（或护盾值大于 0）
    TargetHasPoison,       // 目标敌人身上有蠕虫层数（>0）
    SelfHasNoShield,       // 玩家自己当前没有护盾（0）
    PerSummonedSubthread   // 本场战斗每召唤过一个子线程就加一份 bonusAmount（含已消失的）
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

    [Tooltip("仅召唤用：召唤物能行动（攻击）的次数，用完后消失。新规则里显示为“持续回合”。")]
    public int summonActions = 0;

    // ===== 以下为第 12 步新增（都带默认值，旧卡不受影响） =====

    [Tooltip("持续回合数。用于 ApplyStrength（强化持续几回合）、Weaken/WeakenTarget（虚弱持续几回合）、DelayedX（延迟 N 回合）等。0 表示用卡牌默认规则或不适用。")]
    public int durationTurns = 0;

    [Tooltip("段数 / 次数。用于 Damage 多段伤害（如 2 次 3 点）、TriggerPoison 触发次数、ImmediateSummonAction 行动次数等。1 表示一次。")]
    public int hitCount = 1;

    [Tooltip("条件加成数值。配合 bonusCondition 使用，满足条件时额外加上这个数值。")]
    public int bonusAmount = 0;

    [Tooltip("条件加成的触发条件。None 表示无条件。")]
    public EffectBonusCondition bonusCondition = EffectBonusCondition.None;

    [Tooltip("无蠕虫时的保底伤害 / 触发失败时的替代数值（用于 TriggerPoison、DrawFromDrawPileChoice 为空等情况）。")]
    public int fallbackAmount = 0;

    [Tooltip("第二次触发是否不扣层数（用于 TriggerPoison：深度唤醒第二次触发不扣层）。")]
    public bool secondTriggerKeepsStacks = false;

    [Tooltip("每回合最多触发次数（用于 SummonOnCardPlayedPassive、DrawOnPoisonTrigger 等带次数上限的持续效果）。0 表示不限。")]
    public int maxTriggersPerTurn = 0;

    [Tooltip("一次性牌标记（配合 GrantCardToHand 生成的临时牌）：打出后移出战斗。")]
    public bool oneTime = false;

    [Tooltip("定期授予的间隔回合数（用于 GrantCardToHand）：0 立即获得 1 张，>0 每 N 回合获得 1 张。")]
    public int everyTurns = 0;

    [Tooltip("通过 GrantCardToHand 授予的临时牌资产（例如带宽转接的一次性版本）。")]
    public CardData grantCard = null;

    [Tooltip("是否保留（用于带有“保留”的卡牌效果，或 GrantCardToHand 生成的牌是否带保留）。")]
    public bool retain = false;

    [Tooltip("仅 TriggerPoison 等用：无蠕虫目标时的行为说明或复用字段。")]
    public bool triggerOnlyOnPoison = false;

    [Tooltip("仅 Summon 用：召唤出的子线程是否带嘲讽（为 true 时怪物的攻击必须先打它）。")]
    public bool summonTaunt = false;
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
    public bool taunt = false; // 是否嘲讽：为 true 时，怪物的攻击必须先打在带嘲讽的子线程上（第 12 步新增，默认 false）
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

    [Tooltip("仅未知行动用：特殊效果的名字，例如 charge（蓄力，本回合什么都不做）、noise（往玩家待抽程序堆塞垃圾牌）。代码里按这个名字决定具体做什么。")]
    public string specialId = "";

    // ===== 第 13 步新增字段（都有默认值，旧怪物配置不受影响） =====

    [Tooltip("第 13 步新增：队友辅助范围。Defend 时给谁加护盾、Buff 时给谁加强化。None=按老规则（Defend 给自己，Buff 看 buffTarget）；AllAllies=所有存活怪物（含自己）；OtherAllies=除自己外的所有存活怪物。")]
    public EnemySupportScope supportScope = EnemySupportScope.None;

    [Tooltip("第 13 步新增：Summon 意图要召唤的怪物编号（和怪物数据表里的 id 对应，例如 \"counter_program\"）。")]
    public string summonEnemyId = "";

    [Tooltip("第 13 步新增：Summon 意图生效时，场上最多允许同时存在几只这种召唤出来的小怪（0 表示不限制）。")]
    public int summonMaxAlive = 0;

    [Tooltip("第 13 步新增：Summon 意图因为场上小怪已满而无法召唤时，改为给所有友方加多少护盾（0 表示不兜底，直接跳过这次召唤）。例如最终 Boss 狂暴后“场上小怪已满时改为给所有友方加护盾 6”。")]
    public int summonFallbackAllyShield = 0;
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
