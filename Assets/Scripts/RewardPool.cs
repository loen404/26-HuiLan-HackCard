using System.Collections.Generic;

/// <summary>
/// 奖池的类型。程序奖池装的是程序卡，硬件奖池装的是装备，信用点奖池是直接领取的信用点奖励。
/// </summary>
public enum RewardPoolType
{
    Program,  // 程序奖池：3 张程序可选
    Hardware, // 硬件奖池：3 件装备可选
    Credit    // 信用点奖池：点一下直接领取信用点，不需要三选一
}

/// <summary>
/// 一个奖池。战斗胜利时生成，生成后里面的选项就固定下来，不会再刷新。
/// 它只保存数据，不是场景里的物体，所以不继承 MonoBehaviour。
/// 同一个奖池只能处理一次：选中一个选项，或者放弃，都会把它标记为已处理。
///
/// 和哪些脚本配合：BattleManager（战斗胜利时创建奖池），RewardUIController（显示奖池按钮，信用点奖池点一下直接领取），
/// RewardSelectionController（处理程序/硬件三选一，并把奖池标记为已处理）。
/// </summary>
public class RewardPool
{
    public RewardPoolType poolType;

    // 程序奖池的程序选项。硬件/信用点奖池这个列表是空的。
    public List<CardData> cardOptions = new List<CardData>();

    // 硬件奖池的装备选项。程序/信用点奖池这个列表是空的。
    public List<EquipmentData> equipmentOptions = new List<EquipmentData>();

    // 信用点奖池要发给玩家的信用点数量。只有信用点奖池有意义，其他类型保持 0。
    public int creditAmount = 0;

    // 这个奖池是否已经处理过（选了一个，或者放弃了，或者信用点已领取）。处理过的奖池不能再选。
    public bool isFinished;

    /// <summary>
    /// 当前奖池里有几个可选项。程序奖池数程序，硬件奖池数装备，信用点奖池固定算 1 个可领取项。
    /// 为什么信用点也算 1 个选项：主面板按钮和刷新逻辑都按“选项数”循环显示，信用点只有一个可领取项，写 1 最统一。
    /// </summary>
    public int OptionCount
    {
        get
        {
            if (poolType == RewardPoolType.Program)
            {
                return cardOptions.Count;
            }
            if (poolType == RewardPoolType.Hardware)
            {
                return equipmentOptions.Count;
            }
            return 1;
        }
    }

    /// <summary>
    /// 返回第 index 个选项的名字，用来显示在按钮上（程序/硬件三选一子面板用）。index 从 0 开始。
    /// 信用点奖池不走三选一子面板，所以这里返回“信用点”兜底，正常不会用到。
    /// </summary>
    public string GetOptionName(int index)
    {
        if (poolType == RewardPoolType.Program)
        {
            return cardOptions[index].cardName;
        }
        if (poolType == RewardPoolType.Hardware)
        {
            return equipmentOptions[index].equipmentName;
        }
        return "信用点";
    }

    /// <summary>
    /// 返回主面板上这个奖池按钮要显示的文字。
    /// 程序/硬件奖池显示“程序奖励 N”“硬件奖励 N”（编号由 RewardUIController 传进来），
    /// 信用点奖池直接显示“领取 X 信用点”，让玩家知道点一下能拿多少钱。
    /// 参数 defaultTitle：程序/硬件用的按钮文字，例如“程序奖励 1”。
    /// 为什么信用点要单独拼：金额存在 creditAmount 里，按钮上写清楚数字，玩家不用点进去才知道拿多少。
    /// </summary>
    public string GetMainButtonTitle(string defaultTitle)
    {
        if (poolType == RewardPoolType.Credit)
        {
            return "领取 " + creditAmount + " 信用点";
        }
        return defaultTitle;
    }

    /// <summary>
    /// 把奖池标记为已处理。之后玩家在主面板上就不能再点它。
    /// </summary>
    public void Finish()
    {
        isFinished = true;
    }

    /// <summary>
    /// 创建一个程序奖池。传入的卡牌列表就是这个奖池的固定选项。
    /// </summary>
    public static RewardPool CreateProgramPool(List<CardData> cards)
    {
        RewardPool pool = new RewardPool();
        pool.poolType = RewardPoolType.Program;
        pool.cardOptions = cards;
        return pool;
    }

    /// <summary>
    /// 创建一个硬件奖池。传入的装备列表就是这个奖池的固定选项。
    /// </summary>
    public static RewardPool CreateHardwarePool(List<EquipmentData> equipments)
    {
        RewardPool pool = new RewardPool();
        pool.poolType = RewardPoolType.Hardware;
        pool.equipmentOptions = equipments;
        return pool;
    }

    /// <summary>
    /// 创建一个信用点奖池。传入的 amount 就是玩家点“领取”后能拿到的信用点数。
    /// 调用时机：战斗胜利时由 BattleManager 按战斗类型随机出金额后调用。
    /// </summary>
    public static RewardPool CreateCreditPool(int amount)
    {
        RewardPool pool = new RewardPool();
        pool.poolType = RewardPoolType.Credit;
        pool.creditAmount = amount;
        return pool;
    }
}
