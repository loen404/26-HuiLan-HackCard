using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 卡面文字统一生成器。把手牌小牌上的简短文字，以及悬停放大预览里的完整名称、费用、动态描述都集中在这里生成，
/// 避免手牌、背包、奖励三选一、选牌弹窗各自拼一套文字导致同一个数值在不同界面显示不一致。
/// 这是纯静态工具类，不挂在任何物体上，也不改任何游戏数据。
///
/// 为什么要动态拼接描述：美术卡图上不写任何字，卡面的描述、费用、数值全由游戏实时画出来；
/// 数值要跟着战斗里的 buff 变化（例如玩家每有 1 层“强化”，攻击牌卡面显示的伤害数字就要 +1），
/// 所以这里按 CardData.effects 现场计算，而不是直接用卡牌资产里手填的死文本。
///
/// 和哪些脚本配合：BattleUITest（手牌小牌和悬停预览调用它）、PlayerStatus（读取玩家身上的强化层数）、
/// CardData / CardEffect / CardEffectType（读取卡牌效果数据）。
/// </summary>
public static class CardTextBuilder
{
    /// <summary>
    /// 取卡牌的显示名字：优先用 cardName，空的话退回资产名，保证不会出现空白名字。
    /// 调用时机：生成手牌小牌文字、预览标题时调用。
    /// 参数 card：卡牌数据，可以为 null。返回值：显示用名字；为空时返回“空程序”。
    /// </summary>
    public static string GetDisplayName(CardData card)
    {
        if (card == null)
        {
            return "空程序";
        }
        return string.IsNullOrEmpty(card.cardName) ? card.name : card.cardName;
    }

    /// <summary>
    /// 拼出卡牌的费用一行文字，例如“算力 1”“带宽 2”“算力 1 / 带宽 1”。
    /// 调用时机：手牌小牌文字、悬停预览费用行调用。
    /// 参数 card：卡牌数据。返回值：费用文字；两种费用都是 0 时返回“无消耗”。
    /// 为什么只写大于 0 的费用：和背包面板的写法保持一致，避免出现“带宽 0”这种多余的字。
    /// </summary>
    public static string BuildCostLine(CardData card)
    {
        if (card == null)
        {
            return "无消耗";
        }

        List<string> parts = new List<string>();
        if (card.computeCost > 0)
        {
            parts.Add("算力 " + card.computeCost);
        }
        if (card.bandwidthCost > 0)
        {
            parts.Add("带宽 " + card.bandwidthCost);
        }
        if (parts.Count == 0)
        {
            return "无消耗";
        }
        return string.Join(" / ", parts);
    }

    /// <summary>
    /// 拼出手牌小牌（平时不放大时）显示的文字：只有程序名字和费用，没有描述。
    /// 调用时机：BattleUITest.RebuildHandIfChanged 生成每张手牌按钮时调用。
    /// 参数 card：卡牌数据。返回值：两行文字，第一行名字，第二行费用。
    /// 为什么平时不显示描述：手牌只有 150x225，字太小看不清；完整描述放在鼠标悬停放大后的预览里显示。
    /// </summary>
    public static string BuildShortLabel(CardData card)
    {
        return GetDisplayName(card) + "\n" + BuildCostLine(card);
    }

    /// <summary>
    /// 统计玩家身上“强化”buff 的总层数。强化每层让攻击伤害 +1（不影响蠕虫伤害和召唤物伤害）。
    /// 调用时机：BuildDynamicDescription 拼攻击牌描述时调用。
    /// 参数 player：战斗里的玩家状态，可以为 null（为空时按 0 层算）。
    /// 返回值：所有强化条目层数之和。为什么要累加所有条目：强化的持续时间各自独立分成多条记录，总层数要把它们加起来。
    /// </summary>
    public static int GetStrengthStacks(PlayerStatus player)
    {
        if (player == null || player.buffs == null)
        {
            return 0;
        }

        int total = 0;
        foreach (BuffEntry buff in player.buffs)
        {
            if (buff != null && buff.type == BuffType.Strength && buff.stacks > 0)
            {
                total += buff.stacks;
            }
        }
        return total;
    }

    /// <summary>
    /// 根据卡牌的 effects 列表，现场拼出带实时数值的完整描述文字（每行一条效果）。
    /// 调用时机：手牌悬停放大预览、以后奖励/选牌/背包显示卡面描述时调用。
    /// 参数 card：卡牌数据；参数 player：战斗里的玩家状态（用来算强化加成），在非战斗界面可以传 null。
    /// 参数 instance：这张牌的实例（可为 null）；传给战斗中的手牌时，【计数打击】会显示它当前已经统计的次数。
    /// 返回值：描述文字；没有 effects 时优先用 card.description，仍然空就返回“暂无效果说明”。
    /// 为什么不用 card.description：卡牌资产里的描述是固定数字，强化 buff 改变攻击伤害后不会跟着变；
    /// 这里按效果逐条现算：伤害 = 基础伤害 + 强化层数，护盾、蠕虫层数、抽牌数、召唤物属性保持基础值。
    /// </summary>
    public static string BuildDynamicDescription(CardData card, PlayerStatus player, CardInstance instance = null)
    {
        if (card == null)
        {
            return "暂无效果说明";
        }

        if (card.effects == null || card.effects.Count == 0)
        {
            return string.IsNullOrEmpty(card.description) ? "暂无效果说明" : card.description;
        }

        int strength = GetStrengthStacks(player);
        List<string> lines = new List<string>();
        foreach (CardEffect effect in card.effects)
        {
            if (effect == null)
            {
                continue;
            }

            switch (effect.effectType)
            {
                case CardEffectType.Damage:
                    // 伤害牌享受强化加成，和 BattleManager 结算时保持一致：基础伤害 + 强化层数。
                    // 多段伤害用“X 次 Y 点伤害”表达；有额外条件加成时补一句条件说明（实际数值等结算时才确定）。
                    {
                        int perHit = effect.amount + strength;
                        if (effect.hitCount > 1)
                        {
                            lines.Add("造成 " + effect.hitCount + " 次 " + perHit + " 点伤害" + BuildBonusConditionSuffix(effect, strength));
                        }
                        else
                        {
                            lines.Add("造成 " + perHit + " 点伤害" + BuildBonusConditionSuffix(effect, strength));
                        }
                    }
                    break;
                case CardEffectType.DamageAll:
                    {
                        int perHit = effect.amount + strength;
                        if (effect.hitCount > 1)
                        {
                            lines.Add("对所有敌人造成 " + effect.hitCount + " 次 " + perHit + " 点伤害" + BuildBonusConditionSuffix(effect, strength));
                        }
                        else
                        {
                            lines.Add("对所有敌人造成 " + perHit + " 点伤害" + BuildBonusConditionSuffix(effect, strength));
                        }
                    }
                    break;
                case CardEffectType.Shield:
                    lines.Add("获得 " + effect.amount + " 点护盾" + BuildBonusConditionSuffix(effect, 0));
                    break;
                case CardEffectType.Poison:
                    // 玩家可见的“毒”叫“蠕虫”，强化不影响蠕虫层数。
                    lines.Add("施加 " + effect.amount + " 层蠕虫");
                    break;
                case CardEffectType.Draw:
                    lines.Add("抽 " + effect.amount + " 张程序");
                    break;
                case CardEffectType.Summon:
                    // 召唤物的攻击力不受强化影响，显示基础值。玩家可见名称统一叫“子线程”。
                    lines.Add("召唤子线程（攻击 " + effect.amount + "，生命 " + effect.summonHealth + "，持续 " + effect.summonActions + " 回合）");
                    break;
                case CardEffectType.ApplyStrength:
                    lines.Add("获得 " + effect.amount + " 层强化" + (effect.durationTurns > 0 ? "，持续 " + effect.durationTurns + " 回合" : ""));
                    break;
                case CardEffectType.GainCompute:
                    lines.Add("获得 " + effect.amount + " 点算力");
                    break;
                case CardEffectType.GainBandwidth:
                    lines.Add("获得 " + effect.amount + " 点带宽");
                    break;
                case CardEffectType.IncreaseMaxCompute:
                    lines.Add("本场战斗算力上限 +" + effect.amount);
                    break;
                case CardEffectType.TurnStartGainShield:
                    lines.Add("本场战斗每回合开始时获得 " + effect.amount + " 点护盾");
                    break;
                case CardEffectType.KeepShieldPercent:
                    lines.Add("本场战斗回合开始时保留 " + effect.amount + "% 的护盾");
                    break;
                case CardEffectType.ExtraDrawPerTurn:
                    lines.Add("本场战斗每回合多抽 " + effect.amount + " 张程序");
                    break;
                case CardEffectType.NextCardComputeDiscount:
                    lines.Add("玩家打出的下一张牌算力消耗 -" + effect.amount + "（最低 0）");
                    break;
                case CardEffectType.NextCardCostZero:
                    lines.Add("玩家打出的下一张牌消耗变为 0");
                    break;
                case CardEffectType.DelayedCompute:
                    lines.Add("下回合开始时获得 " + effect.amount + " 点算力");
                    break;
                case CardEffectType.DelayedBandwidth:
                    lines.Add("下回合开始时获得 " + effect.amount + " 点带宽");
                    break;
                case CardEffectType.RetainAllHandOneTurn:
                    lines.Add("使当前其余手牌保留一回合");
                    break;
                case CardEffectType.AutoEnterHandWhenBandwidthFull:
                    lines.Add("当你的带宽等于上限时，自动从待抽程序堆或弃置程序堆加入活动程序（手牌满 10 张时不触发）");
                    break;
                case CardEffectType.DrawFromDrawPileChoice:
                    lines.Add("从待抽程序堆里指定获得 " + effect.amount + " 张程序加入手牌");
                    break;
                case CardEffectType.RetainChosenHandCard:
                    lines.Add("指定一张手牌，使其本场战斗保留");
                    break;
                case CardEffectType.CascadePlayExploit:
                    lines.Add("随机免费打出手牌中 1 张渗透程序（不消耗资源）");
                    break;
                case CardEffectType.ExploitShieldThisTurn:
                    lines.Add("本回合每打出一张渗透程序获得 " + effect.amount + " 点护盾（自身不触发）");
                    break;
                case CardEffectType.WeakenTarget:
                    lines.Add("使目标获得 " + effect.durationTurns + " 回合的虚弱");
                    break;
                case CardEffectType.Weaken:
                    lines.Add("使目标获得 " + effect.durationTurns + " 回合的虚弱");
                    break;
                case CardEffectType.AccumulatedDamageToCompute:
                    // 【溢出回灌】：amount 是累计伤害阈值，bonusAmount 是每次给的算力。
                    lines.Add("本场战斗每累计造成 " + effect.amount + " 点伤害获得 " + effect.bonusAmount + " 点算力（只统计你造成的伤害，触发后重新累计）");
                    break;
                case CardEffectType.ExploitCountDamage:
                    // 【计数打击】：战斗中有实例时显示当前已统计的次数（“造成 X 次 3 点伤害”），没有实例时显示静态说明。
                    if (instance != null)
                    {
                        lines.Add("造成 " + instance.exploitCountInHand + " 次 " + effect.amount + " 点伤害");
                    }
                    else
                    {
                        lines.Add("在手中时记录你打出的渗透程序数量；打出时对目标造成等量次数的 " + effect.amount + " 点伤害。");
                    }
                    break;
                case CardEffectType.TriggerPoison:
                    // 【蠕虫唤醒】【深度唤醒】等：立即触发目标蠕虫若干次。
                    if (effect.secondTriggerKeepsStacks && effect.hitCount > 1)
                    {
                        lines.Add("立即触发目标身上的蠕虫 " + effect.hitCount + " 次（第一次扣 1 层，之后不扣层）");
                    }
                    else if (effect.fallbackAmount > 0)
                    {
                        lines.Add("立即触发目标身上的蠕虫 " + effect.hitCount + " 次；若目标没有蠕虫，则改为造成 " + effect.fallbackAmount + " 点伤害");
                    }
                    else
                    {
                        lines.Add("立即触发目标身上的蠕虫 " + effect.hitCount + " 次");
                    }
                    break;
                case CardEffectType.DoublePoison:
                    lines.Add("使目标身上的蠕虫层数翻倍");
                    break;
                case CardEffectType.DrawOnPoisonTrigger:
                    lines.Add("本场战斗每当敌人触发一次蠕虫，你抽 " + effect.amount + " 张程序");
                    break;
                case CardEffectType.HealOnPoisonTrigger:
                    lines.Add("本场战斗每当敌人触发一次蠕虫，你回复等同于该次层数 " + effect.amount + "% 的血量");
                    break;
                case CardEffectType.EnemiesGainPoisonAtTurnStart:
                    lines.Add("本场战斗每个敌人在你的回合开始时获得 " + effect.amount + " 层蠕虫");
                    break;
                case CardEffectType.WeakenPoisonedEnemies:
                    lines.Add("使所有拥有蠕虫的敌人获得虚弱，持续时间等于其当前蠕虫层数");
                    break;
                case CardEffectType.DamageEqualToShield:
                    lines.Add("对一个敌方单位造成等同于你当前护盾值的伤害（不消耗护盾）");
                    break;
                case CardEffectType.ShieldReflectBattleLong:
                    lines.Add("本场战斗敌人每对你造成一次伤害，该敌人受到 " + effect.amount + " 点伤害");
                    break;
                case CardEffectType.IncomingDamageReductionThisTurn:
                    lines.Add("本回合你受到的每段伤害 -" + effect.amount);
                    break;
                case CardEffectType.KeepAllShieldNextTurn:
                    lines.Add("下回合开始时保留所有护盾");
                    break;
                case CardEffectType.GainShieldRandomDamagePassive:
                    lines.Add("本场战斗你每次获得护盾时，对随机敌方单位造成 " + effect.amount + " 点伤害");
                    break;
                case CardEffectType.ImmediateSummonAction:
                    lines.Add("本回合你的所有子线程立即各行动 " + effect.amount + " 次（不消耗剩余持续回合）");
                    break;
                case CardEffectType.IncreaseMaxSummonCount:
                    lines.Add("本场战斗你的子线程数量上限 +" + effect.amount);
                    break;
                case CardEffectType.SummonDeathDamagePassive:
                    lines.Add("本场战斗你的子线程死亡（含被顶掉）时，对随机敌方单位造成等同于该子线程攻击力的伤害");
                    break;
                case CardEffectType.SummonOnCardPlayedPassive:
                    lines.Add("本场战斗你每打出一张程序，召唤一个攻击 " + effect.amount + "、生命 " + effect.summonHealth
                        + "、持续 " + effect.summonActions + " 回合的子线程（每回合最多 " + effect.maxTriggersPerTurn + " 次）");
                    break;
                default:
                    // 第 12-10 小步之后若还有新描述在此追加。
                    break;
            }
        }

        if (lines.Count == 0)
        {
            return string.IsNullOrEmpty(card.description) ? "暂无效果说明" : card.description;
        }
        return string.Join("\n", lines);
    }

    /// <summary>
    /// 把一条效果的条件加成拼成说明后缀（例如“（目标有护盾时 +4）”），没有条件加成时返回空字符串。
    /// 调用时机：BuildDynamicDescription 处理 Damage / DamageAll / Shield 时调用。
    /// 参数 effect：效果数据；参数 strength：玩家当前强化层数（用于每召唤一个子线程的加成计算暂不涉及强化）。
    /// 返回值：可直接拼在句子后面的中文说明，或者空串。
    /// 为什么只拼文字不算最终值：条件是否满足要看战斗里的真实目标，静态卡面只能写清楚条件。
    /// </summary>
    static string BuildBonusConditionSuffix(CardEffect effect, int strength)
    {
        if (effect.bonusCondition == EffectBonusCondition.None || effect.bonusAmount <= 0)
        {
            return "";
        }

        switch (effect.bonusCondition)
        {
            case EffectBonusCondition.TargetHasShield:
                return "（若目标有护盾，伤害 +" + effect.bonusAmount + "）";
            case EffectBonusCondition.TargetHasPoison:
                return "（若目标有蠕虫，伤害 +" + effect.bonusAmount + "）";
            case EffectBonusCondition.SelfHasNoShield:
                return "（若打出时你没有护盾，额外 +" + effect.bonusAmount + "）";
            case EffectBonusCondition.PerSummonedSubthread:
                return "（本场每召唤过一个子线程，伤害 +" + effect.bonusAmount + "）";
            default:
                return "";
        }
    }
}
