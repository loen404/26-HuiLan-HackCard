// ============================================================================
// 文件名：CardPoolData_Common.cs
// 所在目录：Assets/Editor/
// 负责什么：第 12 步卡池里“无词条通用程序”的数据表。按规则文件“通用牌定稿”章节，
//           把编号 1~10、12、13、15 的 13 张通用牌，外加垃圾牌【噪声数据】、
//           以及【带宽信贷】要临时生成的“一次性版带宽转接”辅助牌，逐张写成蓝图。
//           这里只写数据，不生成资产；真正创建资产由 CardPoolBuilder 负责。
// 和哪些脚本配合：CardPoolBlueprint（蓝图类型）、CardPoolBuilder（读取本表批量生成资产）。
// ============================================================================

using System.Collections.Generic;

/// <summary>
/// 通用程序（无词条）数据表。只提供 Append 方法往列表里追加蓝图。
/// </summary>
public static class CardPoolData_Common
{
    /// <summary>
    /// 把通用程序的蓝图追加到给定列表里。
    /// 调用时机：CardPoolBuilder.GenerateCardPool 汇总所有分组数据时调用。
    /// 参数 list：要追加进来的蓝图列表。
    /// 没有返回值。副作用：往 list 里加入新蓝图对象。
    /// </summary>
    public static void Append(List<CardBlueprint> list)
    {
        // ===== 编号 1：运行指令（原有基础牌，开局卡组里有，禁止通过奖励/事件/商店获得） =====
        list.Add(new CardBlueprint
        {
            number = 1,
            assetName = "Card_01_RunCommand",
            cardName = "运行指令",
            description = "对一名敌人造成 6 点伤害。",
            rarity = CardRarity.Common,
            computeCost = 1,
            bandwidthCost = 0,
            targetType = CardTargetType.SingleEnemy,
            effects = new[] { CardBlueprint.Fx(CardEffectType.Damage, 6) },
            notObtainable = true
        });

        // ===== 编号 2：沙盒隔离（原有基础牌，开局卡组里有，禁止获取） =====
        list.Add(new CardBlueprint
        {
            number = 2,
            assetName = "Card_02_SandboxIsolation",
            cardName = "沙盒隔离",
            description = "获得 5 点护盾。",
            rarity = CardRarity.Common,
            computeCost = 1,
            bandwidthCost = 0,
            targetType = CardTargetType.None,
            effects = new[] { CardBlueprint.Fx(CardEffectType.Shield, 5) },
            notObtainable = true
        });

        // ===== 编号 3：缓存预取（1 费抽 2） =====
        list.Add(new CardBlueprint
        {
            number = 3,
            assetName = "Card_03_CachePrefetch",
            cardName = "缓存预取",
            description = "抽 2 张程序。",
            rarity = CardRarity.Common,
            computeCost = 1,
            bandwidthCost = 0,
            targetType = CardTargetType.None,
            effects = new[] { CardBlueprint.Fx(CardEffectType.Draw, 2) }
        });

        // ===== 编号 4：定向寻址（带宽 2，从待抽程序堆挑一张；自带保留） =====
        list.Add(new CardBlueprint
        {
            number = 4,
            assetName = "Card_04_TargetedAddressing",
            cardName = "定向寻址",
            description = "从待抽程序堆里指定获得 1 张程序，加入活动程序；待抽程序堆为空时无事发生。自带保留。",
            rarity = CardRarity.Common,
            computeCost = 0,
            bandwidthCost = 2,
            targetType = CardTargetType.None,
            effects = new[] { CardBlueprint.Fx(CardEffectType.DrawFromDrawPileChoice, 1) },
            selfRetain = true
        });

        // ===== 编号 5：满载编译（带宽 1，下一张牌算力消耗 -1；带宽满时自动入手） =====
        // 效果顺序：先挂“下一张牌减费”，再挂“带宽满时自动入手”的持续监测标记（具体结算在 12-4/12-5 实现）。
        list.Add(new CardBlueprint
        {
            number = 5,
            assetName = "Card_05_FullCapacityCompile",
            cardName = "满载编译",
            description = "玩家打出的下一张牌算力消耗 -1（最低 0），回合结束未打出则作废。当你的带宽等于上限时，这张程序自动从待抽程序堆或弃置程序堆加入活动程序（手牌已满时不触发，不设次数限制）。",
            rarity = CardRarity.Common,
            computeCost = 0,
            bandwidthCost = 1,
            targetType = CardTargetType.None,
            effects = new[]
            {
                CardBlueprint.Fx(CardEffectType.NextCardComputeDiscount, 1),
                CardBlueprint.Fx(CardEffectType.AutoEnterHandWhenBandwidthFull, 1)
            }
        });

        // ===== 编号 6：带宽转接（1 费获得 2 带宽，可临时超上限；自带保留） =====
        list.Add(new CardBlueprint
        {
            number = 6,
            assetName = "Card_06_BandwidthTransfer",
            cardName = "带宽转接",
            description = "获得 2 点带宽（可临时超过上限）。自带保留。",
            rarity = CardRarity.Common,
            computeCost = 1,
            bandwidthCost = 0,
            targetType = CardTargetType.None,
            effects = new[] { CardBlueprint.Fx(CardEffectType.GainBandwidth, 2) },
            selfRetain = true
        });

        // ===== 编号 7：临时提权（中级，算力 1 + 带宽 1，下一张牌消耗变为 0，并抽 2） =====
        list.Add(new CardBlueprint
        {
            number = 7,
            assetName = "Card_07_TemporaryEscalation",
            cardName = "临时提权",
            description = "玩家打出的下一张牌消耗变为 0，并抽 2 张程序；回合结束未打出则作废。",
            rarity = CardRarity.Rare,
            computeCost = 1,
            bandwidthCost = 1,
            targetType = CardTargetType.None,
            effects = new[]
            {
                CardBlueprint.Fx(CardEffectType.NextCardCostZero, 1),
                CardBlueprint.Fx(CardEffectType.Draw, 2)
            }
        });

        // ===== 编号 8：持续预取（中级，带宽 2，本场战斗每回合多抽 1 张，可叠加） =====
        list.Add(new CardBlueprint
        {
            number = 8,
            assetName = "Card_08_SustainedPrefetch",
            cardName = "持续预取",
            description = "本场战斗每回合多抽 1 张程序（可叠加；对战斗开始时的首次抽牌无效）。",
            rarity = CardRarity.Rare,
            computeCost = 0,
            bandwidthCost = 2,
            targetType = CardTargetType.None,
            effects = new[] { CardBlueprint.Fx(CardEffectType.ExtraDrawPerTurn, 1) }
        });

        // ===== 编号 9：算力扩容（高级，带宽 3，算力上限 +1，一次性） =====
        list.Add(new CardBlueprint
        {
            number = 9,
            assetName = "Card_09_ComputeExpansion",
            cardName = "算力扩容",
            description = "本场战斗算力上限 +1（不立刻恢复算力）。【一次性】",
            rarity = CardRarity.Legendary,
            computeCost = 0,
            bandwidthCost = 3,
            targetType = CardTargetType.None,
            effects = new[] { CardBlueprint.Fx(CardEffectType.IncreaseMaxCompute, 1) },
            oneTime = true
        });

        // ===== 编号 10：带宽信贷（高级，算力 2，一次性；立即给一张临时带宽转接，之后每 2 回合开始时再给一张） =====
        // 两条 GrantCardToHand：everyTurns=0 表示立即给，everyTurns=2 表示从打出回合起每 2 回合给一次；
        // 生成的临时牌都是“一次性版带宽转接”（资产名 Card_TempBandwidthTransfer），由 grantCardAssetName 指定。
        list.Add(new CardBlueprint
        {
            number = 10,
            assetName = "Card_10_BandwidthCredit",
            cardName = "带宽信贷",
            description = "立即获得一张带【一次性】的【带宽转接】，并且本场战斗每 2 回合开始时（从打出这张程序的回合起算，第 X 回合打出则第 X+2、X+4…回合开始时）获得一张带【一次性】的【带宽转接】；准备获得时如果活动程序已满 10 张，它直接进入弃置程序堆。【一次性】",
            rarity = CardRarity.Legendary,
            computeCost = 2,
            bandwidthCost = 0,
            targetType = CardTargetType.None,
            effects = new[]
            {
                new CardEffect { effectType = CardEffectType.GrantCardToHand, amount = 1, everyTurns = 0, oneTime = true },
                new CardEffect { effectType = CardEffectType.GrantCardToHand, amount = 1, everyTurns = 2, oneTime = true }
            },
            oneTime = true,
            grantCardAssetName = "Card_TempBandwidthTransfer"
        });

        // ===== 编号 12：批量挂起（中级，算力 1 + 带宽 1，其余手牌保留一回合，下回合算力/带宽各 +1） =====
        list.Add(new CardBlueprint
        {
            number = 12,
            assetName = "Card_12_BatchSuspend",
            cardName = "批量挂起",
            description = "使当前所有手牌（除正在打出的这张）保留一回合，且下回合开始时算力 +1、带宽 +1。",
            rarity = CardRarity.Rare,
            computeCost = 1,
            bandwidthCost = 1,
            targetType = CardTargetType.None,
            effects = new[]
            {
                CardBlueprint.Fx(CardEffectType.RetainAllHandOneTurn, 1),
                CardBlueprint.Fx(CardEffectType.DelayedCompute, 1),
                CardBlueprint.Fx(CardEffectType.DelayedBandwidth, 1)
            }
        });

        // ===== 编号 13：常驻内存（中级，带宽 1，指定一张手牌本场战斗保留） =====
        list.Add(new CardBlueprint
        {
            number = 13,
            assetName = "Card_13_ResidentMemory",
            cardName = "常驻内存",
            description = "指定一张手牌，使其本场战斗保留（直到被打出为止）。",
            rarity = CardRarity.Rare,
            computeCost = 0,
            bandwidthCost = 1,
            targetType = CardTargetType.None,
            effects = new[] { CardBlueprint.Fx(CardEffectType.RetainChosenHandCard, 1) }
        });

        // ===== 编号 15：强制超频（通用牌，算力 1，自身，获得 1 层强化持续 3 回合） =====
        list.Add(new CardBlueprint
        {
            number = 15,
            assetName = "Card_15_ForcedOverclock",
            cardName = "强制超频",
            description = "获得 1 层强化，持续 3 回合。",
            rarity = CardRarity.Common,
            computeCost = 1,
            bandwidthCost = 0,
            targetType = CardTargetType.Self,
            effects = new[]
            {
                new CardEffect { effectType = CardEffectType.ApplyStrength, amount = 1, durationTurns = 3 }
            }
        });

        // ===== 垃圾牌：噪声数据（白卡基底、0 费、无效果、带一次性、无词条；只能被怪物塞入，禁止获取） =====
        // 不放进任何可获取池（notObtainable=true），也不在开局程序库。
        list.Add(new CardBlueprint
        {
            number = 54,
            assetName = "Card_Noise",
            cardName = "噪声数据",
            description = "一段无用的噪声数据。打出后不产生任何效果。【一次性】",
            rarity = CardRarity.Common,
            computeCost = 0,
            bandwidthCost = 0,
            targetType = CardTargetType.None,
            effects = new CardEffect[0],
            oneTime = true,
            notObtainable = true
        });

        // ===== 辅助牌：一次性版带宽转接（只由【带宽信贷】临时生成，禁止获取，不计入 53+1 张卡池统计） =====
        list.Add(new CardBlueprint
        {
            number = 0,
            assetName = "Card_TempBandwidthTransfer",
            cardName = "带宽转接",
            description = "获得 2 点带宽（可临时超过上限）。自带保留。【一次性】",
            rarity = CardRarity.Common,
            computeCost = 1,
            bandwidthCost = 0,
            targetType = CardTargetType.None,
            effects = new[] { CardBlueprint.Fx(CardEffectType.GainBandwidth, 2) },
            selfRetain = true,
            oneTime = true,
            notObtainable = true
        });
    }
}
