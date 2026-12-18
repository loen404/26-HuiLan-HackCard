// ============================================================================
// 文件名：CardPoolData_Firewall.cs
// 所在目录：Assets/Editor/
// 负责什么：第 12 步卡池里“防火墙（Firewall）”词条程序的数据表。按规则文件“防火墙牌（Firewall）定稿”章节，
//           把编号 25~34 共 10 张防火墙相关牌逐张写成蓝图。
//           其中 31（防线共鸣）是 Firewall+Worm 双词条；其余 9 张都是单 Firewall 词条。
//           这里只写数据，不生成资产；真正创建资产由 CardPoolBuilder 负责。
// 和哪些脚本配合：CardPoolBlueprint（蓝图类型）、CardPoolBuilder（读取本表批量生成资产）。
// ============================================================================

using System.Collections.Generic;

/// <summary>
/// 防火墙（Firewall）程序数据表。只提供 Append 方法往列表里追加蓝图。
/// </summary>
public static class CardPoolData_Firewall
{
    /// <summary>
    /// 把防火墙牌的蓝图追加到给定列表里。
    /// 调用时机：CardPoolBuilder.CollectAllBlueprints 汇总所有分组数据时调用。
    /// 参数 list：要追加进来的蓝图列表。
    /// 没有返回值。副作用：往 list 里加入新蓝图对象。
    /// </summary>
    public static void Append(List<CardBlueprint> list)
    {
        // ===== 编号 25：边界加固（低级 Firewall，算力 1，无目标，获得 5 护盾并抽 1 张程序） =====
        list.Add(new CardBlueprint
        {
            number = 25,
            assetName = "Card_25_BoundaryReinforce",
            cardName = "边界加固",
            description = "获得 5 点护盾，抽 1 张程序。",
            rarity = CardRarity.Common,
            computeCost = 1,
            bandwidthCost = 0,
            targetType = CardTargetType.None,
            tags = new[] { CardTag.Firewall },
            effects = new[]
            {
                CardBlueprint.Fx(CardEffectType.Shield, 5),
                CardBlueprint.Fx(CardEffectType.Draw, 1)
            }
        });

        // ===== 编号 26：白名单（低级 Firewall，算力 1，无目标，本回合玩家每段受到的伤害 -2） =====
        // IncomingDamageReductionThisTurn：只对玩家生效，多段伤害的每一段都各减 2，最低到 0；
        // 打在子线程上的伤害不受影响（规则已确认）。
        list.Add(new CardBlueprint
        {
            number = 26,
            assetName = "Card_26_Whitelist",
            cardName = "白名单",
            description = "本回合你受到的每段伤害 -2（多段伤害每段各减 2，最低到 0；只对你生效）。",
            rarity = CardRarity.Common,
            computeCost = 1,
            bandwidthCost = 0,
            targetType = CardTargetType.None,
            tags = new[] { CardTag.Firewall },
            effects = new[] { CardBlueprint.Fx(CardEffectType.IncomingDamageReductionThisTurn, 2) }
        });

        // ===== 编号 27：镜像回环（低级 Firewall，算力 1，无目标，本场战斗敌人每对玩家造成一次伤害，敌人受到 2 点伤害） =====
        // ShieldReflectBattleLong：受击反击，本场战斗持续生效；被护盾完全吸收的伤害也算触发，多段每段都算；
        // 只对玩家生效，打在子线程上的伤害不触发反击。
        list.Add(new CardBlueprint
        {
            number = 27,
            assetName = "Card_27_MirrorLoop",
            cardName = "镜像回环",
            description = "本场战斗敌人每对你造成一次伤害，该敌人受到 2 点伤害（多段伤害每段都算；被护盾完全吸收的伤害也算触发；只对你生效）。",
            rarity = CardRarity.Common,
            computeCost = 1,
            bandwidthCost = 0,
            targetType = CardTargetType.None,
            tags = new[] { CardTag.Firewall },
            effects = new[] { CardBlueprint.Fx(CardEffectType.ShieldReflectBattleLong, 2) }
        });

        // ===== 编号 28：隔离沙箱（中级 Firewall，算力 2，无目标，获得 12 护盾；若打出时自己没有护盾，额外 +4 共 16） =====
        // bonusCondition = SelfHasNoShield：打出这张牌的那一刻玩家护盾为 0，才把 bonusAmount(4) 加进护盾里。
        list.Add(new CardBlueprint
        {
            number = 28,
            assetName = "Card_28_IsolationSandbox",
            cardName = "隔离沙箱",
            description = "获得 12 点护盾；若打出时你没有护盾，额外获得 4 点护盾（共 16 点）。",
            rarity = CardRarity.Rare,
            computeCost = 2,
            bandwidthCost = 0,
            targetType = CardTargetType.None,
            tags = new[] { CardTag.Firewall },
            effects = new[]
            {
                new CardEffect
                {
                    effectType = CardEffectType.Shield,
                    amount = 12,
                    bonusAmount = 4,
                    bonusCondition = EffectBonusCondition.SelfHasNoShield
                }
            }
        });

        // ===== 编号 29：漏洞修补（中级 Firewall，算力 1，无目标，获得 6 护盾，下回合开始时回复 1 点算力） =====
        // DelayedCompute：下回合开始时获得 1 点算力（排在“算力强制变为上限”之后结算，所以可临时超过上限）。
        list.Add(new CardBlueprint
        {
            number = 29,
            assetName = "Card_29_PatchVulnerability",
            cardName = "漏洞修补",
            description = "获得 6 点护盾，下一回合开始时回复 1 点算力。",
            rarity = CardRarity.Rare,
            computeCost = 1,
            bandwidthCost = 0,
            targetType = CardTargetType.None,
            tags = new[] { CardTag.Firewall },
            effects = new[]
            {
                CardBlueprint.Fx(CardEffectType.Shield, 6),
                CardBlueprint.Fx(CardEffectType.DelayedCompute, 1)
            }
        });

        // ===== 编号 30：护盾过载（中级 Firewall，算力 1 + 带宽 1，单体，造成等同于自己当前护盾的伤害，不消耗护盾；自带保留） =====
        // DamageEqualToShield：伤害值在结算时现场读玩家当前护盾，所以 amount 留 0。
        // 自带保留（selfRetain = true）：回合结束不会进弃牌堆，可以跨回合等护盾叠高了再打。
        list.Add(new CardBlueprint
        {
            number = 30,
            assetName = "Card_30_ShieldOverload",
            cardName = "护盾过载",
            description = "对一个敌方单位造成等同于你当前护盾值的伤害（不消耗护盾）。自带保留。",
            rarity = CardRarity.Rare,
            computeCost = 1,
            bandwidthCost = 1,
            targetType = CardTargetType.SingleEnemy,
            tags = new[] { CardTag.Firewall },
            effects = new[] { CardBlueprint.Fx(CardEffectType.DamageEqualToShield, 0) },
            selfRetain = true
        });

        // ===== 编号 31：防线共鸣（中级 Firewall+Worm，算力 1 + 带宽 1，无目标，获得 6 护盾，使所有拥有蠕虫的敌人获得虚弱，持续回合=其当前蠕虫层数） =====
        // 双词条 Firewall + Worm。WeakenPoisonedEnemies 不需要额外参数：
        // 结算时遍历所有敌人，谁身上有蠕虫，就给它挂多少回合的虚弱（如图层数与虚弱回合数一致，在 12-8 实现）。
        list.Add(new CardBlueprint
        {
            number = 31,
            assetName = "Card_31_DefenseResonance",
            cardName = "防线共鸣",
            description = "获得 6 点护盾，使所有拥有蠕虫的敌人获得虚弱，持续时间等于其当前蠕虫层数。",
            rarity = CardRarity.Rare,
            computeCost = 1,
            bandwidthCost = 1,
            targetType = CardTargetType.None,
            tags = new[] { CardTag.Firewall, CardTag.Worm },
            effects = new[]
            {
                CardBlueprint.Fx(CardEffectType.Shield, 6),
                CardBlueprint.Fx(CardEffectType.WeakenPoisonedEnemies, 0)
            }
        });

        // ===== 编号 32：护盾结转（高级 Firewall，算力 2，无目标，每回合开始时获得 3 护盾；本场战斗回合开始时保留 40% 护盾，一次性） =====
        // TurnStartGainShield：每回合开始（在清零护盾之后）获得 3 点护盾。
        // KeepShieldPercent：amount = 40 表示保留 40%（按 shieldKeepRatio 实现，保留量向上取整）。
        // 卡牌本身带 oneTime = true（【一次性】：打出后移出本场战斗，不进弃牌堆）；效果本身打出生效后整场战斗一直有效。
        list.Add(new CardBlueprint
        {
            number = 32,
            assetName = "Card_32_ShieldCarryover",
            cardName = "护盾结转",
            description = "每回合开始时获得 3 点护盾；本场战斗回合开始时保留 40% 的护盾（保留量向上取整）。【一次性】",
            rarity = CardRarity.Legendary,
            computeCost = 2,
            bandwidthCost = 0,
            targetType = CardTargetType.None,
            tags = new[] { CardTag.Firewall },
            effects = new[]
            {
                CardBlueprint.Fx(CardEffectType.TurnStartGainShield, 3),
                CardBlueprint.Fx(CardEffectType.KeepShieldPercent, 40)
            },
            oneTime = true
        });

        // ===== 编号 33：护盾泄压（高级 Firewall，算力 1 + 带宽 1，无目标，本场战斗你每次获得护盾时，对随机敌方单位造成 3 点伤害） =====
        // GainShieldRandomDamagePassive：amount = 3 是每次获得护盾（每次触发一次，不是每 1 点护盾触发一次）对随机敌人的伤害。
        list.Add(new CardBlueprint
        {
            number = 33,
            assetName = "Card_33_ShieldVent",
            cardName = "护盾泄压",
            description = "本场战斗你每次获得护盾时，对随机敌方单位造成 3 点伤害（每次获得护盾触发一次）。",
            rarity = CardRarity.Legendary,
            computeCost = 1,
            bandwidthCost = 1,
            targetType = CardTargetType.None,
            tags = new[] { CardTag.Firewall },
            effects = new[] { CardBlueprint.Fx(CardEffectType.GainShieldRandomDamagePassive, 3) }
        });

        // ===== 编号 34：全量快照（中级 Firewall，算力 1 + 带宽 1，无目标，获得 5 护盾，下回合开始时保留所有护盾） =====
        // KeepAllShieldNextTurn：只对“下一回合开始”生效一次，优先级高于【护盾结转】（不叠加，按本牌保留全部结算）。
        list.Add(new CardBlueprint
        {
            number = 34,
            assetName = "Card_34_FullSnapshot",
            cardName = "全量快照",
            description = "获得 5 点护盾，下回合开始时保留所有护盾（优先级高于【护盾结转】，二者不叠加）。",
            rarity = CardRarity.Rare,
            computeCost = 1,
            bandwidthCost = 1,
            targetType = CardTargetType.None,
            tags = new[] { CardTag.Firewall },
            effects = new[]
            {
                CardBlueprint.Fx(CardEffectType.Shield, 5),
                CardBlueprint.Fx(CardEffectType.KeepAllShieldNextTurn, 0)
            }
        });
    }
}
