using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 敌人的战斗状态。把这个脚本拖到敌人物体上即可。
///
/// 敌人目前只记录生命、护盾和行动循环，不使用算力、带宽。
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

    [Header("行动循环")]

    [Tooltip("怪物的行动循环。每一项是一个回合，回合里最多两条行动。打完最后一个回合后从头循环。留空时使用测试用的攻击与防御交替。")]
    public List<EnemyTurnData> patternCycle = new List<EnemyTurnData>();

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

    /// <summary>
    /// 怪物回合开始时清零护盾。怪物没有护盾保留效果，所以直接清零。
    /// </summary>
    public void ClearShieldForNewTurn()
    {
        CurrentShield = 0;
    }

    /// <summary>
    /// 毒造成的伤害。毒无视护盾，直接扣生命。和玩家的 TakePoisonDamage 规则一致。
    /// </summary>
    public void TakePoisonDamage(int amount)
    {
        if (amount <= 0)
        {
            return;
        }

        CurrentHealth = Mathf.Max(0, CurrentHealth - amount);
    }
}
