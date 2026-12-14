using UnityEngine;

/// <summary>
/// 玩家的战斗状态。把这个脚本拖到玩家物体上，它就会成为该物体的一个组件。
///
/// 生命、算力、带宽都分成“上限”和“当前值”：
/// 上限是这一局的最大值，当前值是现在还剩多少。
/// 默认上限：生命 75，算力 3，带宽 5。游戏开始时当前值等于上限。
/// 算力每回合回满；带宽上限更高，但每回合只恢复 1 点。
///
/// 护盾 CurrentShield 没有写在最初的字段清单里，但 GainShield 必须有地方记下护盾，
/// 所以这里补上它。护盾没有上限，受到伤害时先扣护盾，护盾扣完再扣生命。
/// </summary>
public class PlayerStatus : MonoBehaviour
{
    [Header("生命")]

    [Tooltip("生命上限。")]
    public int MaxHealth = 75;

    [Tooltip("当前生命。降到 0 时玩家死亡。")]
    public int CurrentHealth = 75;

    [Header("护盾")]

    [Tooltip("当前护盾。受伤时优先扣除，不会变成负数。")]
    public int CurrentShield = 0;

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
    /// </summary>
    public void ClearShieldForNewTurn()
    {
        int keptShield = Mathf.CeilToInt(CurrentShield * shieldKeepRatio);
        CurrentShield = Mathf.Min(CurrentShield, keptShield);
    }

    /// <summary>
    /// 毒造成的伤害。毒无视护盾，直接扣生命，也不会触发任何反击类效果。
    /// 和普通的 TakeDamage 分开写，就是为了让这两种伤害在代码里不会混用。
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
    /// 打出一张卡时用这个方法，避免只扣掉其中一种资源。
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
    /// </summary>
    public void RestoreAllResources()
    {
        CurrentCompute = MaxCompute;
        CurrentBandwidth = MaxBandwidth;
    }
}
