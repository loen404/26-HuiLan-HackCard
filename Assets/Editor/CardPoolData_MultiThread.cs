// ============================================================================
// 文件名：CardPoolData_MultiThread.cs
// 所在目录：Assets/Editor/
// 负责什么：第 12 步卡池里“多线程（MultiThread）”词条程序的数据表。按规则文件“多线程牌（MultiThread）定稿”章节，
//           把编号 44~53 共 10 张多线程相关牌逐张写成蓝图。
//           其中 44 守护进程是原有卡（会从旧目录搬过来并更新为生命 8、持续 3 回合），
//           49 并发打击是 Exploit+MultiThread 双词条，其余都是单 MultiThread 词条。
//           这里只写数据，不生成资产；真正创建资产由 CardPoolBuilder 负责。
// 和哪些脚本配合：CardPoolBlueprint（蓝图类型）、CardPoolBuilder（读取本表批量生成资产）。
// ============================================================================

using System.Collections.Generic;

/// <summary>
/// 多线程（MultiThread）程序数据表。只提供 Append 方法往列表里追加蓝图。
/// </summary>
public static class CardPoolData_MultiThread
{
    /// <summary>
    /// 把多线程牌的蓝图追加到给定列表里。
    /// 调用时机：CardPoolBuilder.CollectAllBlueprints 汇总所有分组数据时调用。
    /// 参数 list：要追加进来的蓝图列表。
    /// 没有返回值。副作用：往 list 里加入新蓝图对象。
    /// </summary>
    public static void Append(List<CardBlueprint> list)
    {
        // ===== 编号 44：守护进程（低级 MultiThread，带宽 2，无目标，召唤攻击 6、生命 8、持续 3 回合的子线程） =====
        // Summon 效果：amount = 攻击力，summonHealth = 生命，summonActions = 持续回合（每回合结束行动一次，共 N 次）。
        // 原有卡，2026-12-17 规则调整：生命从 5 改为 8，召唤物名称改为“子线程”。资产会从 Assets/Data/Card_Summon.asset 迁来。
        list.Add(new CardBlueprint
        {
            number = 44,
            assetName = "Card_44_GuardDaemon",
            cardName = "守护进程",
            description = "召唤一个子线程：攻击 6、生命 8、持续 3 回合。",
            rarity = CardRarity.Common,
            computeCost = 0,
            bandwidthCost = 2,
            targetType = CardTargetType.None,
            tags = new[] { CardTag.MultiThread },
            effects = new[]
            {
                new CardEffect
                {
                    effectType = CardEffectType.Summon,
                    amount = 6,
                    summonHealth = 8,
                    summonActions = 3
                }
            }
        });

        // ===== 编号 45：爆裂线程（低级 MultiThread，带宽 1，无目标，召唤高攻低血子线程：攻击 7、生命 4、持续 2 回合） =====
        list.Add(new CardBlueprint
        {
            number = 45,
            assetName = "Card_45_BurstThread",
            cardName = "爆裂线程",
            description = "召唤一个子线程：攻击 7、生命 4、持续 2 回合。",
            rarity = CardRarity.Common,
            computeCost = 0,
            bandwidthCost = 1,
            targetType = CardTargetType.None,
            tags = new[] { CardTag.MultiThread },
            effects = new[]
            {
                new CardEffect
                {
                    effectType = CardEffectType.Summon,
                    amount = 7,
                    summonHealth = 4,
                    summonActions = 2
                }
            }
        });

        // ===== 编号 46：诱饵线程（中级 MultiThread，带宽 2，无目标，召唤高血 0 攻带嘲讽子线程：攻击 0、生命 16、持续 3 回合） =====
        // summonTaunt = true 表示嘲讽：场上有嘲讽子线程时，怪物的攻击必须先打在嘲讽子线程上（多个时按最早召唤优先）。
        list.Add(new CardBlueprint
        {
            number = 46,
            assetName = "Card_46_DecoyThread",
            cardName = "诱饵线程",
            description = "召唤一个嘲讽子线程：攻击 0、生命 16、持续 3 回合；场上有嘲讽子线程时，怪物的攻击必须先打在嘲讽子线程上。",
            rarity = CardRarity.Rare,
            computeCost = 0,
            bandwidthCost = 2,
            targetType = CardTargetType.None,
            tags = new[] { CardTag.MultiThread },
            effects = new[]
            {
                new CardEffect
                {
                    effectType = CardEffectType.Summon,
                    amount = 0,
                    summonHealth = 16,
                    summonActions = 3,
                    summonTaunt = true
                }
            }
        });

        // ===== 编号 47：并行孵化（低级 MultiThread，带宽 2，无目标，一次召唤 2 个攻击 2、生命 3、持续 2 回合的子线程） =====
        // 两条 Summon 效果各召唤 1 个子线程，从而一次召唤 2 个（超出上限时按“顶掉最早召唤”规则处理）。
        list.Add(new CardBlueprint
        {
            number = 47,
            assetName = "Card_47_ParallelHatch",
            cardName = "并行孵化",
            description = "一次召唤 2 个子线程：攻击 2、生命 3、持续 2 回合。",
            rarity = CardRarity.Common,
            computeCost = 0,
            bandwidthCost = 2,
            targetType = CardTargetType.None,
            tags = new[] { CardTag.MultiThread },
            effects = new[]
            {
                new CardEffect { effectType = CardEffectType.Summon, amount = 2, summonHealth = 3, summonActions = 2 },
                new CardEffect { effectType = CardEffectType.Summon, amount = 2, summonHealth = 3, summonActions = 2 }
            }
        });

        // ===== 编号 48：即时调度（中级 MultiThread，带宽 1，无目标，本回合你的所有子线程立即各行动一次，不消耗剩余持续回合） =====
        list.Add(new CardBlueprint
        {
            number = 48,
            assetName = "Card_48_InstantSchedule",
            cardName = "即时调度",
            description = "本回合你的所有子线程立即各行动一次（本次额外行动不消耗它们剩余的持续回合）。",
            rarity = CardRarity.Rare,
            computeCost = 0,
            bandwidthCost = 1,
            targetType = CardTargetType.None,
            tags = new[] { CardTag.MultiThread },
            effects = new[] { CardBlueprint.Fx(CardEffectType.ImmediateSummonAction, 1) }
        });

        // ===== 编号 49：并发打击（中级 Exploit+MultiThread，算力 1，单体，造成 4 点伤害；本场每召唤过一个子线程伤害 +2） =====
        // Damage：amount = 4 是基础伤害，bonusAmount = 2、bonusCondition = PerSummonedSubthread
        // 表示按“本场战斗累计召唤过的子线程数（含已消失的）”每 1 个 +2 伤害。
        list.Add(new CardBlueprint
        {
            number = 49,
            assetName = "Card_49_ConcurrentStrike",
            cardName = "并发打击",
            description = "对一名敌人造成 4 点伤害；本场战斗你每召唤过一个子线程，伤害 +2（累计统计含已消失的）。",
            rarity = CardRarity.Rare,
            computeCost = 1,
            bandwidthCost = 0,
            targetType = CardTargetType.SingleEnemy,
            tags = new[] { CardTag.Exploit, CardTag.MultiThread },
            effects = new[]
            {
                new CardEffect
                {
                    effectType = CardEffectType.Damage,
                    amount = 4,
                    bonusAmount = 2,
                    bonusCondition = EffectBonusCondition.PerSummonedSubthread
                }
            }
        });

        // ===== 编号 50：线程池扩容（中级 MultiThread，带宽 2，无目标，本场战斗子线程数量上限 +1，可叠加） =====
        list.Add(new CardBlueprint
        {
            number = 50,
            assetName = "Card_50_ThreadPoolExpand",
            cardName = "线程池扩容",
            description = "本场战斗你的子线程数量上限 +1（可叠加）。",
            rarity = CardRarity.Rare,
            computeCost = 0,
            bandwidthCost = 2,
            targetType = CardTargetType.None,
            tags = new[] { CardTag.MultiThread },
            effects = new[] { CardBlueprint.Fx(CardEffectType.IncreaseMaxSummonCount, 1) }
        });

        // ===== 编号 51：三线程孵化（中级 MultiThread，带宽 2，无目标，一次召唤 3 个攻击 2、生命 3、持续 2 回合的子线程） =====
        list.Add(new CardBlueprint
        {
            number = 51,
            assetName = "Card_51_TripleThreadHatch",
            cardName = "三线程孵化",
            description = "一次召唤 3 个子线程：攻击 2、生命 3、持续 2 回合。",
            rarity = CardRarity.Rare,
            computeCost = 0,
            bandwidthCost = 2,
            targetType = CardTargetType.None,
            tags = new[] { CardTag.MultiThread },
            effects = new[]
            {
                new CardEffect { effectType = CardEffectType.Summon, amount = 2, summonHealth = 3, summonActions = 2 },
                new CardEffect { effectType = CardEffectType.Summon, amount = 2, summonHealth = 3, summonActions = 2 },
                new CardEffect { effectType = CardEffectType.Summon, amount = 2, summonHealth = 3, summonActions = 2 }
            }
        });

        // ===== 编号 52：死亡回响（高级 MultiThread，带宽 3，无目标，本场战斗你的子线程死亡时（含被顶掉）对随机敌人造成等同于该子线程攻击力的伤害） =====
        // SummonDeathDamagePassive：amount 留 0，结算时读取死亡子线程自己的攻击力。
        list.Add(new CardBlueprint
        {
            number = 52,
            assetName = "Card_52_DeathEcho",
            cardName = "死亡回响",
            description = "本场战斗你的子线程死亡时（包括因超过上限被顶掉消失的），对随机敌方单位造成等同于该子线程攻击力的伤害。",
            rarity = CardRarity.Legendary,
            computeCost = 0,
            bandwidthCost = 3,
            targetType = CardTargetType.None,
            tags = new[] { CardTag.MultiThread },
            effects = new[] { CardBlueprint.Fx(CardEffectType.SummonDeathDamagePassive, 0) }
        });

        // ===== 编号 53：按需调度（高级 MultiThread，带宽 2，无目标，本场战斗每打出一张牌召唤一个 2/3/2 子线程；每回合最多触发 3 次，一次性） =====
        // SummonOnCardPlayedPassive：amount = 攻击力 2，summonHealth = 3、summonActions = 2，maxTriggersPerTurn = 3。
        // 卡牌自带 oneTime = true（这张牌本身打一次就移出战斗，效果整场持续生效）。
        list.Add(new CardBlueprint
        {
            number = 53,
            assetName = "Card_53_OnDemandSchedule",
            cardName = "按需调度",
            description = "本场战斗你每打出一张程序（不包括这张程序自己），召唤一个攻击 2、生命 3、持续 2 回合的子线程；每回合最多触发 3 次。【一次性】",
            rarity = CardRarity.Legendary,
            computeCost = 0,
            bandwidthCost = 2,
            targetType = CardTargetType.None,
            tags = new[] { CardTag.MultiThread },
            effects = new[]
            {
                new CardEffect
                {
                    effectType = CardEffectType.SummonOnCardPlayedPassive,
                    amount = 2,
                    summonHealth = 3,
                    summonActions = 2,
                    maxTriggersPerTurn = 3
                }
            },
            oneTime = true
        });
    }
}
