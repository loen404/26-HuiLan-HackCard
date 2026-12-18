using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 玩家的战斗状态。把这个脚本拖到玩家物体上，它就会成为该物体的一个组件。
///
/// 生命、算力、带宽都分成“上限”和“当前值”：
/// 上限是这一局的最大值，当前值是现在还剩多少。
/// 默认上限：生命 90，算力 3，带宽 5。游戏开始时当前值等于上限。
/// 算力每回合回满；带宽上限更高，但每回合只恢复 1 点。
///
/// 护盾 CurrentShield 记录玩家现在有多少护盾。获得护盾时数值加上去，受到伤害时先扣护盾，护盾扣完再扣生命。
/// 护盾没有上限。
///
/// 和哪些脚本配合：BattleManager（回合开始清零护盾、出牌加护盾、受到攻击时扣血），BattleUITest（界面显示数值）。
/// </summary>
public class PlayerStatus : MonoBehaviour
{
    [Header("生命")]

    [Tooltip("生命上限。")]
    public int MaxHealth = 90;

    [Tooltip("当前生命。降到 0 时玩家死亡。")]
    public int CurrentHealth = 90;

    [Header("护盾")]

    [Tooltip("当前护盾。受伤时优先扣除，不会变成负数。")]
    public int CurrentShield = 0;

    // 回合开始时护盾保留多少比例。0 表示全部清零，1 表示全部保留，0.5 表示保留一半。
    // 默认 0 是因为大部分卡都不保留护盾，每回合从零开始算更公平。护盾结转卡会把它改成 0.5。
    [Tooltip("回合开始时护盾保留的比例。0 表示全部清零，0.5 表示保留一半（向上取整）。护盾结转卡会改它。")]
    [Range(0f, 1f)]
    public float shieldKeepRatio = 0f;

    [Header("算力")]

    [Tooltip("算力上限。回合开始时通常会恢复到这个数。")]
    public int MaxCompute = 3;

    [Tooltip("当前剩余算力。打出卡牌时消耗。")]
    public int CurrentCompute = 3;

    [Header("带宽")]

    [Tooltip("带宽上限。初始是 5，高于算力，但每回合恢复很慢。")]
    public int MaxBandwidth = 5;

    [Tooltip("当前剩余带宽。打出卡牌时消耗。")]
    public int CurrentBandwidth = 5;

    // 玩家身上的 buff 列表，主要是毒和强化。
    // 每个 buff 带有施加顺序编号，结算时按编号从小到大，保证先施加的先触发。
    // 之所以放在状态脚本里而不是 BattleManager，是为了让每个角色自己记录自己的 buff。
    public List<BuffEntry> buffs = new List<BuffEntry>();

    // 下一个 buff 要用的施加编号。每次添加 buff 就加 1，保证编号不重复。
    private int nextBuffOrder = 0;

    /// <summary>
    /// 当前生命小于等于 0 时为 true。
    /// 这是一个只读属性：外面可以读，不能直接给它赋值。
    /// </summary>
    public bool IsDead => CurrentHealth <= 0;

    /// <summary>
    /// 受到伤害。amount 是伤害数值。
    /// 先扣护盾；护盾不够时，剩下的伤害再扣生命。生命最低为 0。
    /// </summary>
    public void TakeDamage(int amount)
    {
        if (amount <= 0)
        {
            return;
        }

        int damageLeft = amount;

        if (CurrentShield > 0)
        {
            int absorbed = Mathf.Min(CurrentShield, damageLeft);
            CurrentShield -= absorbed;
            damageLeft -= absorbed;
        }

        CurrentHealth = Mathf.Max(0, CurrentHealth - damageLeft);
    }

    /// <summary>
    /// 回合开始时调用，按保留比例清掉护盾。保留量向上取整，所以护盾为奇数时，多保留的那一点留在护盾里。
    /// 例如 5 点护盾、保留比例 0.5，保留 ceil(2.5) = 3 点，清掉 2 点。
    /// 调用时机：玩家回合开始的第一步（规则第 1 步：清零自己的护盾）。
    /// 没有参数，直接修改 CurrentShield。
    /// 为什么用“保留比例”而不是直接清零：护盾结转这类卡只要改比例，清零的代码不用知道卡是否存在，逻辑更简单。
    /// 默认比例是 0，所以护盾会全部清零。
    /// </summary>
    public void ClearShieldForNewTurn()
    {
        int keptShield = Mathf.CeilToInt(CurrentShield * shieldKeepRatio);
        CurrentShield = Mathf.Min(CurrentShield, keptShield);
    }

    /// <summary>
    /// 毒造成的伤害。毒无视护盾，直接扣生命，也不会触发任何反击类效果。
    /// 和普通的 TakeDamage 分开写，就是为了让这两种伤害在代码里不会混用。
    /// 调用时机：玩家身上的毒结算时（回合开始等），由 BattleManager 调用。
    /// 参数 amount：毒的伤害值，也就是当前层数。小于等于 0 时什么都不做。
    /// 为什么不走 TakeDamage：TakeDamage 会先扣护盾，而规则要求毒无视护盾，所以必须单独一个入口。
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
    /// 回复生命，最多回到生命上限，不会超过上限，也不会变成负数。
    /// 调用时机：第 12-7-2 小步【蠕虫源头】的“敌人触发蠕虫时回复血量”效果、以后卡牌/事件里的回血效果调用。
    /// 参数 amount：要回复多少点生命，小于等于 0 时什么都不做。
    /// 返回值：实际回复了多少点生命（快满血时可能少于 amount）。
    /// 为什么和 GameManager.HealPlayer 分开：战斗中改的是 PlayerStatus.CurrentHealth，
    /// 战斗结束后由 BattleManager 写回 GameManager；非战斗场景走 GameManager.HealPlayer。
    /// </summary>
    public int Heal(int amount)
    {
        if (amount <= 0)
        {
            return 0;
        }

        int before = Mathf.Clamp(CurrentHealth, 0, MaxHealth);
        int after = Mathf.Clamp(before + amount, 0, MaxHealth);
        CurrentHealth = after;
        return after - before;
    }

    /// <summary>
    /// 获得护盾。amount 是增加的护盾值，会累加到现有护盾上。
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
    /// 尝试消耗算力。资源够就扣除并返回 true；不够则什么都不扣，返回 false。
    /// 调用时机：只在单独消耗算力的地方用（目前主要是测试）。打出卡牌时用 TryConsumeResources，两样一起检查。
    /// 参数 amount：要消耗的算力点数，负数会被拒绝。
    /// 为什么“不够就什么都不扣”：如果先扣一半再发现不够，玩家的资源会被白白吃掉，所以先检查，够了才扣。
    /// </summary>
    public bool TryConsumeCompute(int amount)
    {
        if (amount < 0 || CurrentCompute < amount)
        {
            return false;
        }

        CurrentCompute -= amount;
        return true;
    }

    /// <summary>
    /// 尝试消耗带宽。资源够就扣除并返回 true；不够则什么都不扣，返回 false。
    /// 调用时机：只在单独消耗带宽的地方用（目前主要是测试）。打出卡牌时用 TryConsumeResources。
    /// 参数 amount：要消耗的带宽点数，负数会被拒绝。
    /// 为什么“不够就什么都不扣”：和 TryConsumeCompute 相同，避免只扣掉一部分。
    /// </summary>
    public bool TryConsumeBandwidth(int amount)
    {
        if (amount < 0 || CurrentBandwidth < amount)
        {
            return false;
        }

        CurrentBandwidth -= amount;
        return true;
    }

    /// <summary>
    /// 尝试同时消耗算力和带宽。两样都够才一起扣；任意一样不够就都不扣。
    /// 调用时机：玩家在出牌阶段点卡时，BattleManager.TryPlayCard 会调用它。
    /// 参数 computeAmount 是这张卡要的算力，bandwidthAmount 是这张卡要的带宽。
    /// 返回 true 表示扣除成功，返回 false 表示资源不够、什么都没变。
    /// 为什么要两样一起检查：如果只扣了算力、带宽不够，卡就打不出去，但玩家的算力已经没了。
    /// </summary>
    public bool TryConsumeResources(int computeAmount, int bandwidthAmount)
    {
        if (computeAmount < 0 || bandwidthAmount < 0)
        {
            return false;
        }

        if (CurrentCompute < computeAmount || CurrentBandwidth < bandwidthAmount)
        {
            return false;
        }

        CurrentCompute -= computeAmount;
        CurrentBandwidth -= bandwidthAmount;
        return true;
    }

    /// <summary>
    /// 恢复算力。恢复后不会超过算力上限。
    /// 调用时机：目前没有单独调用；回合开始时用 RestoreAllResources 整体回满。保留这个方法是为了以后有“少量恢复算力”的卡。
    /// 参数 amount：恢复的点数，小于等于 0 时什么都不做。
    /// 为什么要用 Mathf.Min 限制上限：恢复的目的是补满，超过上限没有意义，也会让算力数字大于界面的上限显示。
    /// </summary>
    public void RestoreCompute(int amount)
    {
        if (amount <= 0)
        {
            return;
        }

        CurrentCompute = Mathf.Min(MaxCompute, CurrentCompute + amount);
    }

    /// <summary>
    /// 恢复带宽。恢复后不会超过带宽上限。
    /// 调用时机：玩家回合开始时，BattleManager 会调用它恢复每回合的 1 点带宽。
    /// 参数 amount：恢复的点数，小于等于 0 时什么都不做。
    /// 为什么要用 Mathf.Min 限制上限：带宽上限是 5，如果带宽已经是 5，再恢复 1 点也不能变成 6。
    /// 注意：规则要求“先截断到上限、超出的消失，再恢复 1 点”。这个方法只负责最后那一步，截断由调用方先做。
    /// </summary>
    public void RestoreBandwidth(int amount)
    {
        if (amount <= 0)
        {
            return;
        }

        CurrentBandwidth = Mathf.Min(MaxBandwidth, CurrentBandwidth + amount);
    }

    /// <summary>
    /// 把算力和带宽都恢复到上限。适合放在回合开始时调用。
    /// 调用时机：旧版 BattleManager 没有调用它，新的回合流程会用它处理算力的回满。
    /// 注意：这个方法会把带宽直接设为上限，和“带宽每回合只恢复 1 点”的规则不一样，不能用来代替带宽恢复。
    /// </summary>
    public void RestoreAllResources()
    {
        CurrentCompute = MaxCompute;
        CurrentBandwidth = MaxBandwidth;
    }

    /// <summary>
    /// 给玩家施加一个没有持续时间的 buff（例如蠕虫）。同种 buff 会把层数累加到原来的那条上。
    /// 调用时机：卡牌效果施加蠕虫、或不需要持续回合的 buff 效果触发时，由 BattleManager 调用。
    /// 参数 type：buff 种类（蠕虫或强化）。参数 stacks：要加的层数，小于等于 0 时什么都不做。
    /// 为什么蠕虫这类要合并：蠕虫没有持续时间，只看总层数，两次施毒应该叠加成一摞，不能拆成两条各跳一次。
    /// </summary>
    public void AddBuff(BuffType type, int stacks)
    {
        AddBuff(type, stacks, -1);
    }

    /// <summary>
    /// 给玩家施加一个 buff。有持续时间的 buff（turns >= 0，例如强化）每次施加都会新建一条独立记录，
    /// 各条记录的剩余回合数分开计算、互不刷新；没有持续时间的 buff（turns = -1，例如蠕虫）仍然合并层数。
    /// 调用时机：怪物对玩家施放负面效果时调用（例如给玩家施加 3 层蠕虫），或卡牌效果需要指定持续时间时调用。
    /// 参数 type：buff 种类（蠕虫或强化）。参数 stacks：要加的层数，小于等于 0 时什么都不做。参数 turns：持续回合数，-1 表示不按回合消失。
    /// 为什么有持续时间的 buff 要分开记：设计者要求“上回合加的 2 层强化剩 2 回合、这回合加的 1 层强化剩 3 回合，
    /// 它们各自独立计算，旧的不会因为新的施加而被刷新延长”，所以每次施加都单独建一条，各自倒数。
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
    /// 调用时机：施加 buff、结算 buff 时都会用它。
    /// 为什么返回 null 而不是抛异常：没有这个 buff 是正常情况，调用方自己判断即可。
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
    /// 移除层数已经降到 0 或以下的 buff。毒层数减完后调用，让它彻底消失。
    /// 调用时机：每次结算 buff 之后调用一次。
    /// 为什么要单独做这一步：层数为 0 的 buff 留在列表里，界面会显示一个空图标。
    /// </summary>
    public void RemoveEmptyBuffs()
    {
        buffs.RemoveAll(entry => entry.stacks <= 0);
    }
}
