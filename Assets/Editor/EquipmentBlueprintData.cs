// ============================================================================
// 文件名：EquipmentBlueprintData.cs
// 所在目录：Assets/Editor/
// 负责什么：第 10 步 24 件硬件的蓝图数据表。按规则文件“硬件规划”章节（2026-12-17 改名后的中文名与英文短名），
//           把 1~24 号硬件的编号、资产名、中文名、档位、价格、效果类型、效果短句和风味描述写成蓝图。
//           这里只写数据，真正生成资产由 EquipmentPoolBuilder 负责。
// 和哪些脚本配合：HardwareBlueprint（蓝图类型）、EquipmentPoolBuilder（读取本表批量生成资产）。
// ============================================================================

using System.Collections.Generic;

/// <summary>
/// 24 件硬件的数据表。只提供 Append 方法往列表里追加蓝图。
/// </summary>
public static class EquipmentBlueprintData
{
    /// <summary>
    /// 把 24 件硬件的蓝图追加到给定列表里。
    /// 调用时机：EquipmentPoolBuilder.GenerateEquipmentPool 汇总硬件数据时调用。
    /// 参数 list：要追加的蓝图列表。没有返回值。副作用：往 list 里加入新蓝图。
    /// </summary>
    public static void Append(List<HardwareBlueprint> list)
    {
        // ===== 普通档 1~8 =====
        list.Add(new HardwareBlueprint
        {
            number = 1, assetName = "equip_01_impact_nova", equipmentName = "冲击新星",
            tier = EquipmentTier.Normal, price = 80, effectType = HardwareEffect.ImpactNova,
            effectText = "战斗开始时对所有敌方单位造成 4 点伤害。",
            description = "一枚带过载电容的震荡弹头，接入防火墙的瞬间就会释放一圈冲击波。"
        });
        list.Add(new HardwareBlueprint
        {
            number = 2, assetName = "equip_02_cold_boot_core", equipmentName = "冷启动核心",
            tier = EquipmentTier.Normal, price = 65, effectType = HardwareEffect.ColdBootCore,
            effectText = "玩家首个回合开始时回复 1 点算力（可临时超过上限）。",
            description = "冷启动时第一口算力的来源，让黑客在开局就多一次出手机会。"
        });
        list.Add(new HardwareBlueprint
        {
            number = 3, assetName = "equip_03_zero_cost_loop", equipmentName = "零费回路",
            tier = EquipmentTier.Normal, price = 60, effectType = HardwareEffect.ZeroCostLoop,
            effectText = "每当你打出消耗为 0 的程序时，抽 1 张程序（不限次数）。",
            description = "一条不花算力的反馈回路，把白嫖的指令再转成新的数据包。"
        });
        list.Add(new HardwareBlueprint
        {
            number = 4, assetName = "equip_04_auto_injector", equipmentName = "自动注入器",
            tier = EquipmentTier.Normal, price = 75, effectType = HardwareEffect.AutoInjector,
            effectText = "玩家回合开始时对随机一位敌方单位施加 1 层蠕虫。",
            description = "会自动寻找最松动的端口，每回合定时往里面塞一小段蠕虫代码。"
        });
        list.Add(new HardwareBlueprint
        {
            number = 5, assetName = "equip_05_emergency_shield", equipmentName = "应急护盾核心",
            tier = EquipmentTier.Normal, price = 70, effectType = HardwareEffect.EmergencyShield,
            effectText = "进入战斗后，玩家首个回合开始时获得 10 点护盾。",
            description = "断线重连时的第一层临时屏障，先挡住对面第一波扫描再说。"
        });
        list.Add(new HardwareBlueprint
        {
            number = 6, assetName = "equip_06_life_core", equipmentName = "生命扩容核心",
            tier = EquipmentTier.Normal, price = 70, effectType = HardwareEffect.LifeCore,
            effectText = "生命上限 +10（同时当前生命 +10，不会超过新上限）。",
            description = "给身体外挂一块缓冲数据仓，多出来的冗余能替你多挨几下。"
        });
        list.Add(new HardwareBlueprint
        {
            number = 7, assetName = "equip_07_thread_booster", equipmentName = "线程加速器",
            tier = EquipmentTier.Normal, price = 65, effectType = HardwareEffect.ThreadBooster,
            effectText = "你的子线程攻击力 +1。",
            description = "插在每个子线程上的提速芯片，让它们的每次行动都更狠一点。"
        });
        list.Add(new HardwareBlueprint
        {
            number = 8, assetName = "equip_08_feedback_coil", equipmentName = "反馈线圈",
            tier = EquipmentTier.Normal, price = 90, effectType = HardwareEffect.FeedbackCoil,
            effectText = "每回合首次通过打出程序获得护盾时，对随机一位敌方单位造成等同于该次护盾数值的伤害。",
            description = "护盾吸收的冲击会被这圈线圈转成反噬数据，回敬给对面。"
        });

        // ===== 强力档 9~16 =====
        list.Add(new HardwareBlueprint
        {
            number = 9, assetName = "equip_09_zero_bw_compensator", equipmentName = "零带宽补偿器",
            tier = EquipmentTier.Strong, price = 110, effectType = HardwareEffect.ZeroBandwidthCompensator,
            effectText = "带宽为 0 时，自然恢复带宽 +1。",
            description = "带宽见底时自动接管信道的备用管线，不然只能干等下一回合。"
        });
        list.Add(new HardwareBlueprint
        {
            number = 10, assetName = "equip_10_polling_accelerator", equipmentName = "循环轮询器",
            tier = EquipmentTier.Strong, price = 115, effectType = HardwareEffect.PollingAccelerator,
            effectText = "每打出 6 张牌，抽 1 张程序（触发后计数清零重新累计）；每回合首次打出渗透词条程序时，计数额外 +1。",
            description = "不停轮询牌堆的协处理器，程序打得越快，它回传的数据包越多。"
        });
        list.Add(new HardwareBlueprint
        {
            number = 11, assetName = "equip_11_perm_boost_core", equipmentName = "永久强化核心",
            tier = EquipmentTier.Strong, price = 115, effectType = HardwareEffect.PermanentBoostCore,
            effectText = "战斗开始时获得 1 层持续时间无限的强化。",
            description = "开战前就烧进固件的强化指令，整场战斗都不会过期。"
        });
        list.Add(new HardwareBlueprint
        {
            number = 12, assetName = "equip_12_timed_injector", equipmentName = "定时注入器",
            tier = EquipmentTier.Strong, price = 125, effectType = HardwareEffect.TimedInjector,
            effectText = "玩家在偶数回合开始时获得一张【一次性】的【蠕虫注入】（#35 的临时版本）。",
            description = "设定好节拍的注入泵，每隔一个回合就自动往对面塞一份蠕虫样本。"
        });
        list.Add(new HardwareBlueprint
        {
            number = 13, assetName = "equip_13_hatch_pod", equipmentName = "预载孵化仓",
            tier = EquipmentTier.Strong, price = 120, effectType = HardwareEffect.HatchPod,
            effectText = "进入战斗时立即召唤一个攻击 6、生命 8、持续 3 回合的子线程（等同【守护进程】召唤的子线程）。",
            description = "战斗一打响就自动弹出一个已经预热好的子线程。"
        });
        list.Add(new HardwareBlueprint
        {
            number = 14, assetName = "equip_14_shield_deflector", equipmentName = "护盾偏转器",
            tier = EquipmentTier.Strong, price = 125, effectType = HardwareEffect.ShieldDeflector,
            effectText = "回合结束时若你有至少 10 点护盾，对所有敌方单位造成 3 点伤害；若场上只剩一个敌方单位，伤害翻倍（6 点）。",
            description = "把攒下来的护盾能量在回合末一次性偏转出去。"
        });
        list.Add(new HardwareBlueprint
        {
            number = 15, assetName = "equip_15_state_relay", equipmentName = "状态中继器",
            tier = EquipmentTier.Strong, price = 105, effectType = HardwareEffect.StateRelay,
            effectText = "敌方单位死亡时，若其拥有未结束的负面效果（蠕虫、虚弱等），将其全部转移到随机一位其他存活的敌人身上（每回合最多触发 1 次）。",
            description = "一台会自动接力的中继机，把倒下的目标的残余数据流转给下一个倒霉蛋。"
        });
        list.Add(new HardwareBlueprint
        {
            number = 16, assetName = "equip_16_exploit_blade", equipmentName = "渗透增幅刃",
            tier = EquipmentTier.Strong, price = 105, effectType = HardwareEffect.ExploitBlade,
            effectText = "战斗中每回合首次打出渗透词条程序时，该程序获得 1 层临时强化（仅对这张程序本身生效，持续到本回合结束）。",
            description = "细长的数据利刃，每回合第一次拔刀时刃身会亮起过载光纹。"
        });

        // ===== 顶级档 17~24 =====
        list.Add(new HardwareBlueprint
        {
            number = 17, assetName = "equip_17_debris_recycler", equipmentName = "残骸回收器",
            tier = EquipmentTier.Top, price = 145, effectType = HardwareEffect.DebrisRecycler,
            effectText = "敌人因非玩家伤害死亡时，你获得 1 点带宽（每回合最多触发 1 次）。",
            description = "从崩溃目标的残骸里回收残余带宽，蠕虫和子线程清场时尤其好用。"
        });
        list.Add(new HardwareBlueprint
        {
            number = 18, assetName = "equip_18_summon_accelerator", equipmentName = "召唤加速器",
            tier = EquipmentTier.Top, price = 155, effectType = HardwareEffect.SummonAccelerator,
            effectText = "子线程被召唤时立刻行动 1 次（每次召唤都触发）。",
            description = "新线程刚上线就会被它推着先打一轮，部署即输出。"
        });
        list.Add(new HardwareBlueprint
        {
            number = 19, assetName = "equip_19_hot_standby", equipmentName = "热备核心",
            tier = EquipmentTier.Top, price = 160, effectType = HardwareEffect.HotStandby,
            effectText = "玩家在非 Boss 战斗中死亡时，按战斗胜利结算，生命变为上限的 30%（每场游戏整局限 1 次）。",
            description = "断网前最后一刻接管的备用容灾核心，替你保留了一口气和整场战果。"
        });
        list.Add(new HardwareBlueprint
        {
            number = 20, assetName = "equip_20_compute_core", equipmentName = "算力扩容核心",
            tier = EquipmentTier.Top, price = 150, effectType = HardwareEffect.ComputeCore,
            effectText = "算力上限 +1。",
            description = "大一号的蓝色算力核心，每回合能多压榨出一格算力。"
        });
        list.Add(new HardwareBlueprint
        {
            number = 21, assetName = "equip_21_bandwidth_amplifier", equipmentName = "带宽增益器",
            tier = EquipmentTier.Top, price = 150, effectType = HardwareEffect.BandwidthAmplifier,
            effectText = "每回合自然恢复的带宽 +1。",
            description = "加粗的信道增强管，把每回合的自然恢复流量直接拉高一档。"
        });
        list.Add(new HardwareBlueprint
        {
            number = 22, assetName = "equip_22_thread_scatter", equipmentName = "线程散射器",
            tier = EquipmentTier.Top, price = 150, effectType = HardwareEffect.ThreadScatter,
            effectText = "每召唤 1 个子线程，对随机一位敌方单位造成 2 点伤害。",
            description = "子线程上线瞬间向外散射的引导光束，顺便刮对面一层皮。"
        });
        list.Add(new HardwareBlueprint
        {
            number = 23, assetName = "equip_23_shield_stack", equipmentName = "护盾叠层器",
            tier = EquipmentTier.Top, price = 150, effectType = HardwareEffect.ShieldStack,
            effectText = "每回合首次获得 10 点及以上护盾时，额外获得 6 点护盾（每回合限一次）。",
            description = "外层镀金能量膜，让一次大额护盾叠得更厚。"
        });
        list.Add(new HardwareBlueprint
        {
            number = 24, assetName = "equip_24_twin_executor", equipmentName = "双发执行器",
            tier = EquipmentTier.Top, price = 160, effectType = HardwareEffect.TwinExecutor,
            effectText = "每回合首次打出的程序会额外再打出一次（不消耗算力和带宽；额外这次不算“打出程序”，不触发“每打出一张牌”类效果、不计数；单体牌目标已死则随机选存活敌人；不消耗下一张牌减费/变为 0）。",
            description = "镜像执行单元，把每回合第一份指令复制一份再跑一遍。"
        });
    }
}
