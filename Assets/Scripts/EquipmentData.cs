using UnityEngine;

/// <summary>
/// 每件硬件的战斗效果类型。编号与规则文件“硬件规划”1~24 一一对应；
/// 具体结算逻辑在 BattleManager 里按这个枚举分派（第 10 步 10-2/10-3 小步逐个实现）。
/// 0（None）表示还没实装效果，方便测试占位资产使用。
/// </summary>
public enum HardwareEffect
{
    None = 0,
    ImpactNova = 1,              // 1 冲击新星：战斗开始全体 4 伤
    ColdBootCore = 2,            // 2 冷启动核心：首个回合开始 +1 算力（可超上限）
    ZeroCostLoop = 3,            // 3 零费回路：打出 0 费牌抽 1 张（不限次数）
    AutoInjector = 4,            // 4 自动注入器：玩家回合开始随机敌人 +1 层蠕虫
    EmergencyShield = 5,         // 5 应急护盾核心：首回合开始获得 10 护盾
    LifeCore = 6,                // 6 生命扩容核心：生命上限 +10（当前生命同步 +10）
    ThreadBooster = 7,           // 7 线程加速器：子线程攻击 +1
    FeedbackCoil = 8,            // 8 反馈线圈：每回合首次打出程序获得护盾时对随机敌人造成等量伤害
    ZeroBandwidthCompensator = 9,// 9 零带宽补偿器：带宽为 0 时自然恢复 +1
    PollingAccelerator = 10,     // 10 循环轮询器：每打出 6 张牌抽 1 张；每回合首次渗透牌计数额外 +1
    PermanentBoostCore = 11,     // 11 永久强化核心：战斗开始 1 层永久强化
    TimedInjector = 12,          // 12 定时注入器：偶数回合开始获得一次性蠕虫注入
    HatchPod = 13,               // 13 预载孵化仓：进战斗立刻召唤 6/8/3 子线程
    ShieldDeflector = 14,        // 14 护盾偏转器：回合结束 ≥10 护盾时全体 3 伤（单敌翻倍）
    StateRelay = 15,             // 15 状态中继器：敌人死亡时负面效果转移给随机存活敌人（每回合 1 次）
    ExploitBlade = 16,           // 16 渗透增幅刃：每回合首次渗透牌获得 1 层临时强化（仅该牌本回合生效）
    DebrisRecycler = 17,         // 17 残骸回收器：敌人因非玩家伤害死亡时 +1 带宽（每回合 1 次）
    SummonAccelerator = 18,      // 18 召唤加速器：子线程被召唤时立刻行动 1 次
    HotStandby = 19,             // 19 热备核心：非 Boss 死亡时按胜利结算并恢复 30% 生命（整局 1 次）
    ComputeCore = 20,            // 20 算力扩容核心：算力上限 +1
    BandwidthAmplifier = 21,     // 21 带宽增益器：每回合自然恢复带宽 +1
    ThreadScatter = 22,          // 22 线程散射器：每召唤 1 个子线程对随机敌人 2 伤
    ShieldStack = 23,            // 23 护盾叠层器：每回合首次获得 ≥10 护盾时额外 +6 护盾
    TwinExecutor = 24            // 24 双发执行器：每回合首次打出的程序免费再打出一次
}

/// <summary>
/// 硬件装备的设计数据。和 CardData 一样是 ScriptableObject，在 Project 窗口里新建成资产。
///
/// 10-1 小步新增了战斗系统需要的字段：编号、档位、价格、图标、效果类型；
/// 真正让硬件生效的结算逻辑在 BattleManager（10-2/10-3 小步逐步接入）。
/// 在 Unity 菜单选择 Assets → Create → Hack Card Game → Equipment Data 即可新建一件装备。
///
/// 和哪些脚本配合：GameManager（Hardwares 保存玩家已拿到的硬件，equipmentPool 是事件抽硬件的池），
/// BattleManager（allEquipments 抽 Boss 硬件奖池，战斗时读取 Hardwares 里的硬件效果），
/// RewardSelectionController（玩家选中后加入 GameManager），
/// BackpackPanelController（只读背包里显示硬件）、商店（ShopPopupController 上架）。
/// </summary>
[CreateAssetMenu(fileName = "NewEquipment", menuName = "Hack Card Game/Equipment Data")]
public class EquipmentData : ScriptableObject
{
    [Header("基础信息")]

    [Tooltip("硬件编号（1~24），与规则文件“硬件规划”和图标文件名 equip_NN 对应。")]
    public int number = 0;

    [Tooltip("显示给玩家看的硬件名字，例如“冲击新星”。")]
    public string equipmentName = "新硬件";

    [Tooltip("硬件档位：普通（1~8）、强力（9~16）、顶级（17~24）。决定商店出现规则和 Boss 掉落。")]
    public EquipmentTier tier = EquipmentTier.Normal;

    [Tooltip("商店/事件里这件硬件的价格（信用点），按规则表每件单独定价。")]
    public int price = 60;

    [Header("表现")]

    [Tooltip("硬件图标（1:1 方形、透明 PNG）。界面上只显示这个图标，鼠标悬停才弹出名称和效果说明。")]
    public Sprite iconSprite;

    [Header("效果")]

    [Tooltip("这件硬件的战斗效果类型。BattleManager 按它分派具体的战斗结算逻辑。")]
    public HardwareEffect effectType = HardwareEffect.None;

    [Tooltip("效果短句，用一句话说清这件硬件有什么用，例如“战斗开始时对所有敌方单位造成 4 点伤害”。悬停小窗和只读背包显示在“效果：”后面。")]
    public string effectText = "";

    [Tooltip("背景描述，可以写这件硬件的外观、来历或风味文字，悬停小窗和只读背包会显示在效果下面。")]
    public string description = "";
}
