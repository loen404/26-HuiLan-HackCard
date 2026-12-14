using System.Collections.Generic;

/// <summary>
/// 奖池的类型。程序奖池装的是卡牌，硬件奖池装的是装备。
/// </summary>
public enum RewardPoolType
{
    Program,  // 程序奖池：3 张卡牌可选
    Hardware  // 硬件奖池：3 件装备可选
}

/// <summary>
/// 一个奖池。战斗胜利时生成，生成后里面的选项就固定下来，不会再刷新。
/// 它只保存数据，不是场景里的物体，所以不继承 MonoBehaviour。
/// 同一个奖池只能处理一次：选中一个选项，或者放弃，都会把它标记为已处理。
///
/// 和哪些脚本配合：BattleManager（战斗胜利时创建奖池），RewardUIController（显示奖池按钮），
/// RewardSelectionController（处理选择，并把奖池标记为已处理）。
/// </summary>
public class RewardPool
{
    public RewardPoolType poolType;

    // 程序奖池的卡牌选项。硬件奖池这个列表是空的。
    public List<CardData> cardOptions = new List<CardData>();

    // 硬件奖池的装备选项。程序奖池这个列表是空的。
    public List<EquipmentData> equipmentOptions = new List<EquipmentData>();

    // 这个奖池是否已经处理过（选了一个，或者放弃了）。处理过的奖池不能再选。
    public bool isFinished;

    /// <summary>
    /// 当前奖池里有几个可选项。程序奖池数卡牌，硬件奖池数装备。
    /// </summary>
    public int OptionCount
    {
        get
        {
            return poolType == RewardPoolType.Program ? cardOptions.Count : equipmentOptions.Count;
        }
    }

    /// <summary>
    /// 返回第 index 个选项的名字，用来显示在按钮上。index 从 0 开始。
    /// </summary>
    public string GetOptionName(int index)
    {
        if (poolType == RewardPoolType.Program)
        {
            return cardOptions[index].cardName;
        }

        return equipmentOptions[index].equipmentName;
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
}
