// ============================================================================
// 文件名：CardPoolData_Worm.cs
// 所在目录：Assets/Editor/
// 负责什么：第 12 步卡池里“蠕虫（Worm）”词条程序的数据表。按规则文件“蠕虫牌（Worm）定稿”章节，
//           把编号 35~43 共 9 张蠕虫相关牌逐张写成蓝图。
//           其中 35 蠕虫注入是原有卡（会从旧目录搬过来并更新带宽为 1），41 集群载荷是 Exploit+Worm 双词条。
//           这里只写数据，不生成资产；真正创建资产由 CardPoolBuilder 负责。
// 和哪些脚本配合：CardPoolBlueprint（蓝图类型）、CardPoolBuilder（读取本表批量生成资产）。
// ============================================================================

using System.Collections.Generic;

/// <summary>
/// 蠕虫（Worm）程序数据表。只提供 Append 方法往列表里追加蓝图。
/// </summary>
public static class CardPoolData_Worm
{
    /// <summary>
    /// 把蠕虫牌的蓝图追加到给定列表里。
    /// 调用时机：CardPoolBuilder.CollectAllBlueprints 汇总所有分组数据时调用。
    /// 参数 list：要追加进来的蓝图列表。
    /// 没有返回值。副作用：往 list 里加入新蓝图对象。
    /// </summary>
    public static void Append(List<CardBlueprint> list)
    {
        // ===== 编号 35：蠕虫注入（低级 Worm，带宽 1，单体，施加 5 层蠕虫） =====
        // 原有卡，2026-12-17 规则调整：带宽从 2 改为 1。资产会从 Assets/Data/Card_Poison.asset 迁移过来。
        list.Add(new CardBlueprint
        {
            number = 35,
            assetName = "Card_35_WormInjection",
            cardName = "蠕虫注入",
            description = "对一名敌人施加 5 层蠕虫。",
            rarity = CardRarity.Common,
            computeCost = 0,
            bandwidthCost = 1,
            targetType = CardTargetType.SingleEnemy,
            tags = new[] { CardTag.Worm },
            effects = new[] { CardBlueprint.Fx(CardEffectType.Poison, 5) }
        });

        // ===== 编号 36：广播注入（低级 Worm，带宽 2，无目标，对所有敌人施加 3 层蠕虫） =====
        // 注意：Poison 效果按 targetType 分派是给单体还是全体，所以这里 targetType 写 AllEnemies，效果数值填 3。
        list.Add(new CardBlueprint
        {
            number = 36,
            assetName = "Card_36_BroadcastInject",
            cardName = "广播注入",
            description = "对所有敌人施加 3 层蠕虫。",
            rarity = CardRarity.Common,
            computeCost = 0,
            bandwidthCost = 2,
            targetType = CardTargetType.AllEnemies,
            tags = new[] { CardTag.Worm },
            effects = new[] { CardBlueprint.Fx(CardEffectType.Poison, 3) }
        });

        // ===== 编号 37：蠕虫唤醒（低级 Worm，带宽 1，单体，立即触发目标蠕虫一次；无蠕虫则造成 5 点伤害） =====
        // TriggerPoison：hitCount = 1 触发一次（按当前层数造成伤害并扣 1 层），fallbackAmount = 5 是目标没有蠕虫时的保底伤害。
        list.Add(new CardBlueprint
        {
            number = 37,
            assetName = "Card_37_WormWake",
            cardName = "蠕虫唤醒",
            description = "立即触发目标身上的蠕虫一次（按当前层数造成伤害，然后层数 -1）；若目标没有蠕虫，则改为造成 5 点伤害。",
            rarity = CardRarity.Common,
            computeCost = 0,
            bandwidthCost = 1,
            targetType = CardTargetType.SingleEnemy,
            tags = new[] { CardTag.Worm },
            effects = new[]
            {
                new CardEffect
                {
                    effectType = CardEffectType.TriggerPoison,
                    hitCount = 1,
                    fallbackAmount = 5
                }
            }
        });

        // ===== 编号 38：深度唤醒（中级 Worm，带宽 2，单体，立即触发目标蠕虫两次：第一次正常扣层，第二次按层数伤害但不扣层） =====
        // secondTriggerKeepsStacks = true 表示第二次触发不扣层（规则已确认）。
        list.Add(new CardBlueprint
        {
            number = 38,
            assetName = "Card_38_DeepWake",
            cardName = "深度唤醒",
            description = "立即触发目标身上的蠕虫两次：第一次按层数造成伤害并扣 1 层；第二次按触发时的层数造成伤害但不扣层。",
            rarity = CardRarity.Rare,
            computeCost = 0,
            bandwidthCost = 2,
            targetType = CardTargetType.SingleEnemy,
            tags = new[] { CardTag.Worm },
            effects = new[]
            {
                new CardEffect
                {
                    effectType = CardEffectType.TriggerPoison,
                    hitCount = 2,
                    secondTriggerKeepsStacks = true
                }
            }
        });

        // ===== 编号 39：蠕虫复制（中级 Worm，带宽 2，单体，使目标身上的蠕虫层数翻倍；层数为 0 时无事发生） =====
        list.Add(new CardBlueprint
        {
            number = 39,
            assetName = "Card_39_WormReplicate",
            cardName = "蠕虫复制",
            description = "使目标身上的蠕虫层数翻倍（层数为 0 时无事发生）。",
            rarity = CardRarity.Rare,
            computeCost = 0,
            bandwidthCost = 2,
            targetType = CardTargetType.SingleEnemy,
            tags = new[] { CardTag.Worm },
            effects = new[] { CardBlueprint.Fx(CardEffectType.DoublePoison, 0) }
        });

        // ===== 编号 40：蠕虫监听（中级 Worm，带宽 2，无目标，本场战斗每当敌人触发一次蠕虫，你抽 1 张程序） =====
        list.Add(new CardBlueprint
        {
            number = 40,
            assetName = "Card_40_WormListener",
            cardName = "蠕虫监听",
            description = "本场战斗每当敌人触发一次蠕虫，你抽 1 张程序。",
            rarity = CardRarity.Rare,
            computeCost = 0,
            bandwidthCost = 2,
            targetType = CardTargetType.None,
            tags = new[] { CardTag.Worm },
            effects = new[] { CardBlueprint.Fx(CardEffectType.DrawOnPoisonTrigger, 1) }
        });

        // ===== 编号 41：集群载荷（中级 Exploit+Worm，算力 2，无目标，全体 8 点伤害；有蠕虫的敌人改为 14 点） =====
        // DamageAll：amount = 8 是基础伤害，bonusAmount = 6、bonusCondition = TargetHasPoison
        // 表示“每个拥有蠕虫的敌人”各自多受 6 点（即 8 + 6 = 14）。双词条 Exploit + Worm。
        list.Add(new CardBlueprint
        {
            number = 41,
            assetName = "Card_41_ClusterPayload",
            cardName = "集群载荷",
            description = "对所有敌方单位造成 8 点伤害；对拥有蠕虫的敌方单位改为造成 14 点伤害。",
            rarity = CardRarity.Rare,
            computeCost = 2,
            bandwidthCost = 0,
            targetType = CardTargetType.AllEnemies,
            tags = new[] { CardTag.Exploit, CardTag.Worm },
            effects = new[]
            {
                new CardEffect
                {
                    effectType = CardEffectType.DamageAll,
                    amount = 8,
                    bonusAmount = 6,
                    bonusCondition = EffectBonusCondition.TargetHasPoison
                }
            }
        });

        // ===== 编号 42：蠕虫源头（高级 Worm，带宽 2，无目标，本场战斗敌方触发蠕虫时回复该次层数 20% 血量；且玩家回合开始时每个敌人获得 1 层蠕虫，一次性） =====
        // HealOnPoisonTrigger：amount = 20 表示 20%（比例向上取整）。
        // EnemiesGainPoisonAtTurnStart：amount = 1 表示每个敌人在玩家回合开始时 +1 层蠕虫。
        list.Add(new CardBlueprint
        {
            number = 42,
            assetName = "Card_42_WormSource",
            cardName = "蠕虫源头",
            description = "本场战斗敌方单位每次触发蠕虫时，你回复等同于该次蠕虫层数 20% 的血量；并且本场战斗每个敌人在你的回合开始时获得 1 层蠕虫。【一次性】",
            rarity = CardRarity.Legendary,
            computeCost = 0,
            bandwidthCost = 2,
            targetType = CardTargetType.None,
            tags = new[] { CardTag.Worm },
            effects = new[]
            {
                CardBlueprint.Fx(CardEffectType.HealOnPoisonTrigger, 20),
                CardBlueprint.Fx(CardEffectType.EnemiesGainPoisonAtTurnStart, 1)
            },
            oneTime = true
        });

        // ===== 编号 43：全网沦陷（高级 Worm，带宽 2，无目标，先对所有敌人施加 5 层蠕虫，再立即触发所有敌人身上的蠕虫一次；无一次性） =====
        list.Add(new CardBlueprint
        {
            number = 43,
            assetName = "Card_43_TotalCollapse",
            cardName = "全网沦陷",
            description = "先对所有敌人施加 5 层蠕虫，再立即触发所有敌人身上的蠕虫一次。",
            rarity = CardRarity.Legendary,
            computeCost = 0,
            bandwidthCost = 2,
            targetType = CardTargetType.AllEnemies,
            tags = new[] { CardTag.Worm },
            effects = new[]
            {
                CardBlueprint.Fx(CardEffectType.Poison, 5),
                new CardEffect { effectType = CardEffectType.TriggerPoison, hitCount = 1 }
            }
        });
    }
}
