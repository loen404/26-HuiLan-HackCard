using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 敌人的战斗状态。把这个脚本拖到敌人物体上即可。
///
/// 敌人目前只记录生命、护盾和行动循环，不使用算力、带宽。
/// 默认生命上限和当前生命都是 20，护盾从 0 开始。
/// 受伤时先扣护盾，护盾扣完再扣生命。
///
/// 和哪些脚本配合：BattleManager（怪物受伤、回合开始清零护盾、毒伤、怪物行动都经过它），
/// BattleUITest 和 EnemyIntentUI（读取生命和护盾来显示）。
/// </summary>
public class EnemyStatus : MonoBehaviour
{
    [Header("生命")]

    [Tooltip("生命上限。")]
    public int MaxHealth = 20;

    [Tooltip("当前生命。降到 0 时敌人死亡。")]
    public int CurrentHealth = 20;

    [Header("护盾")]

    [Tooltip("当前护盾。受伤时优先扣除，不会变成负数。")]
    public int CurrentShield = 0;

    [Header("行动循环")]

    [Tooltip("怪物的行动循环。每一项是一个回合，回合里最多两条行动。打完最后一个回合后从头循环。留空时使用测试用的攻击与防御交替。")]
    public List<EnemyTurnData> patternCycle = new List<EnemyTurnData>();

    // 怪物身上的 buff 列表，结构和玩家一样。毒和强化都记在这里。
    public List<BuffEntry> buffs = new List<BuffEntry>();

    // 下一个 buff 要用的施加编号，保证先施加的先结算。
    private int nextBuffOrder = 0;

    // 这个怪物本回合要做的所有意图（界面上最多显示两个图标）。
    // 由 BattleManager 在进入出牌阶段时写入：同一个回合里同一种意图只留一个，比如两次攻击合成一个攻击图标。
    // 每项是 EnemyIntentInfo，除了意图大类还带着数值档位（低/中/高）和强化目标（强化自己/削弱玩家），界面靠它画图标差别。
    // 放在怪物自己身上，而不是 BattleManager 的平行列表里，这样怪物中途死亡被移除，意图也跟着走，不会错位。
    public List<EnemyIntentInfo> intentsThisTurn = new List<EnemyIntentInfo>();

    // 这个怪物已经行动到行动循环的第几个回合。从 0 开始，每执行一次意图就加 1。
    // 同样放在怪物自己身上，避免怪物列表变动后下标对不上。
    public int cycleIndex = 0;

    /// <summary>
    /// 当前生命小于等于 0 时为 true。
    /// 为什么用只读属性：死亡状态完全由生命决定，外面只读不写，避免有人直接改 IsDead 造成状态不一致。
    /// </summary>
    public bool IsDead => CurrentHealth <= 0;

    /// <summary>
    /// 受到伤害。amount 是伤害数值。
    /// 先扣护盾；护盾不够时，剩下的伤害再扣生命。生命最低为 0。
    /// 调用时机：玩家打出攻击卡、或玩家召唤物攻击敌人时，由 BattleManager 调用。
    /// 参数 amount：伤害值，小于等于 0 时什么都不做。
    /// 为什么先扣护盾：护盾是为了挡伤害而存在的，所以伤害先被护盾吸收，吸收不完才真正掉血。
    /// 注意：这个方法会受护盾影响。毒伤害要用 TakePoisonDamage，不要用这个。
    /// </summary>
    public void TakeDamage(int amount)
    {
        if (amount <= 0)
        {
            return;
        }

        // 还没受伤的部分，先拿来抵消护盾，剩下的才会扣血。
        int damageLeft = amount;

        if (CurrentShield > 0)
        {
            // 护盾能挡多少，就挡多少：取“护盾”和“剩余伤害”的较小值。
            int absorbed = Mathf.Min(CurrentShield, damageLeft);
            CurrentShield -= absorbed;
            damageLeft -= absorbed;
        }

        // 护盾挡完后，剩下的伤害才扣生命。Mathf.Max(0, …) 保证生命不会变成负数。
        CurrentHealth = Mathf.Max(0, CurrentHealth - damageLeft);
    }

    /// <summary>
    /// 获得护盾。amount 是增加的护盾值，会累加到现有护盾上。
    /// 调用时机：怪物执行防御意图、或怪物的护盾类效果触发时，由 BattleManager 调用。
    /// 参数 amount：护盾增加的数值，小于等于 0 时什么都不做。
    /// 为什么是累加：同一回合多次防御应该叠加，而不是只保留最后一次的数值。
    /// </summary>
    public void GainShield(int amount)
    {
        if (amount <= 0)
        {
            return;
        }

        CurrentShield += amount;
    }

    /// <summary>
    /// 怪物回合开始时清零护盾。怪物没有护盾保留效果，所以直接清零。
    /// 调用时机：怪物回合的第一步（规则：清零怪物护盾），由 BattleManager 调用。
    /// 没有参数，直接修改 CurrentShield。
    /// 为什么怪物护盾要每回合清零：这样怪物的防御只在它自己的回合里有用，符合“防御挡住玩家接下来的攻击”的设计。
    /// </summary>
    public void ClearShieldForNewTurn()
    {
        CurrentShield = 0;
    }

    /// <summary>
    /// 毒造成的伤害。毒无视护盾，直接扣生命。和玩家的 TakePoisonDamage 规则一致。
    /// 调用时机：怪物身上的毒结算时（怪物回合开始），由 BattleManager 调用。
    /// 参数 amount：毒的伤害值，也就是当前层数。小于等于 0 时什么都不做。
    /// 为什么不走 TakeDamage：规则要求毒无视护盾，所以单独一个入口，避免两种伤害混在一起。
    /// </summary>
    public void TakePoisonDamage(int amount)
    {
        if (amount <= 0)
        {
            return;
        }

        CurrentHealth = Mathf.Max(0, CurrentHealth - amount);
    }

    /// <summary>
    /// 给怪物施加一个没有持续时间的 buff（例如蠕虫）。同种 buff 合并层数，不新建。
    /// 调用时机：玩家的毒卡打中怪物时由 BattleManager 调用。
    /// 参数 type：buff 种类。参数 stacks：要加的层数，小于等于 0 时什么都不做。
    /// 为什么同种合并：蠕虫没有持续时间，只看总层数，叠加成一摞才不会拆成多条各跳一次。
    /// </summary>
    public void AddBuff(BuffType type, int stacks)
    {
        AddBuff(type, stacks, -1);
    }

    /// <summary>
    /// 给怪物施加一个 buff。有持续时间的 buff（turns >= 0，例如强化）每次施加都会新建一条独立记录，
    /// 各条记录的剩余回合数分开计算、互不刷新；没有持续时间的 buff（turns = -1，例如蠕虫）仍然合并层数。
    /// 调用时机：怪物执行 Buff 意图时调用（例如给自己加强化并指定持续 3 回合）。
    /// 参数 type：buff 种类。参数 stacks：要加的层数，小于等于 0 时什么都不做。参数 turns：持续回合数，-1 表示不按回合消失。
    /// 为什么有持续时间的 buff 要分开记：设计者要求每次施加的持续时间各自独立计算，
    /// 比如上回合施加的 2 层强化剩 2 回合、这回合施加的 1 层强化剩 3 回合，旧的那份不会被新的刷新延长。
    /// </summary>
    public void AddBuff(BuffType type, int stacks, int turns)
    {
        if (stacks <= 0)
        {
            return;
        }

        // 只有没有持续时间的 buff 才合并（例如蠕虫）。有持续时间的 buff 要走下面的新建分支，保证持续时间各自独立。
        if (turns < 0)
        {
            BuffEntry existing = FindBuff(type);
            if (existing != null)
            {
                existing.stacks += stacks;
                return;
            }
        }

        buffs.Add(new BuffEntry
        {
            type = type,
            stacks = stacks,
            remainingTurns = turns,
            appliedOrder = nextBuffOrder
        });
        nextBuffOrder++;
    }

    /// <summary>
    /// 按种类查找 buff。找到返回那一条，找不到返回 null。
    /// 调用时机：施加和结算 buff 时使用。
    /// 为什么返回 null：没有这个 buff 是正常情况，由调用方判断。
    /// </summary>
    public BuffEntry FindBuff(BuffType type)
    {
        foreach (BuffEntry entry in buffs)
        {
            if (entry.type == type)
            {
                return entry;
            }
        }

        return null;
    }

    /// <summary>
    /// 移除层数已经降到 0 或以下的 buff。结算后调用，让耗尽的毒消失。
    /// 调用时机：每次结算 buff 之后调用一次。
    /// 为什么要做这一步：层数为 0 的 buff 留着会让界面显示空图标。
    /// </summary>
    public void RemoveEmptyBuffs()
    {
        buffs.RemoveAll(entry => entry.stacks <= 0);
    }
}
