using UnityEngine;

/// <summary>
/// 敌人的战斗状态。把这个脚本拖到敌人物体上即可。
///
/// 敌人目前只记录生命和护盾，不使用算力、带宽。
/// 默认生命上限和当前生命都是 20，护盾从 0 开始。
/// 受伤时先扣护盾，护盾扣完再扣生命。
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

    /// <summary>
    /// 当前生命小于等于 0 时为 true。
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
}
