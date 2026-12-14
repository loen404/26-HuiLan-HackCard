using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 全局数据管理器（单例）。保存需要跨场景保留的数据：信用点、卡组（程序）、硬件装备。
/// 挂在场景根目录的一个空物体上。它会调用 DontDestroyOnLoad，切换场景时不会被销毁。
/// 所有场景读写这些数据都通过 GameManager.Instance，不要在别处再复制一份。
///
/// 和哪些脚本配合：RewardSelectionController（把奖励写入 Deck 和 Hardwares），BattleManager（读取 Deck 组成战斗牌库），
/// MapUIController 和 RewardUIController（切换场景，数据靠 DontDestroyOnLoad 保留）。
/// MapScene 和 BattleScene 里各放了一个，靠 Awake 里的判断只留下一份。
/// </summary>
public class GameManager : MonoBehaviour
{
    /// <summary>
    /// 全局唯一的实例。任何脚本都可以通过 GameManager.Instance 拿到它。
    /// </summary>
    public static GameManager Instance { get; private set; }

    [Header("全局数据")]

    [Tooltip("信用点，玩家的货币。目前还没有获得途径，先保持 0。")]
    public int Credits = 0;

    [Tooltip("玩家的卡组，也就是已经选入的程序卡牌。奖励面板选中卡牌后会加进这里。")]
    public List<CardData> Deck = new List<CardData>();

    [Tooltip("玩家已经获得的硬件装备。奖励面板选中硬件后会加进这里。")]
    public List<EquipmentData> Hardwares = new List<EquipmentData>();

    [Header("开局卡组")]

    [Tooltip("一局开始时放进卡组的 10 张基础牌：5 张运行指令、5 张沙盒隔离。点开始游戏时复制一份进 Deck，这里的列表本身不会被改动。")]
    public List<CardData> startingDeck = new List<CardData>();

    /// <summary>
    /// 物体第一次被创建时调用。如果场景里已经有一个 GameManager 留下来，就销毁这个重复的，保证全局只有一份数据。
    /// 调用时机：物体激活时 Unity 自动调用一次，早于 Start。
    /// 没有参数，也没有返回值。副作用：设置静态的 Instance，并让物体跨场景保留。
    /// 为什么要判断重复：每个场景都可能自带一个 GameManager，如果不删掉重复的，数据就会分裂成几份，
    /// 玩家在地图上拿到的卡在战斗场景里就找不到了。
    /// </summary>
    void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(gameObject);
            return;
        }

        Instance = this;

        // DontDestroyOnLoad 只能用在场景根目录的物体上。切换场景时这个物体会保留下来。
        DontDestroyOnLoad(gameObject);
    }

    /// <summary>
    /// 开始新的一局。清空上一局留下的卡组和硬件，然后把 startingDeck 里的 10 张基础牌复制进卡组。
    /// 调用时机：玩家在主菜单点“开始游戏”时，由 MainMenuController 调用。
    /// 没有参数，也没有返回值。副作用：Deck 被重新填充，Hardwares 被清空。
    /// 为什么要复制而不是直接引用 startingDeck：奖励卡会往 Deck 里加东西，如果 Deck 和 startingDeck 是同一个列表，
    /// 原始的开局卡组就被改掉了，下一局就不对了。
    /// 为什么放在开始游戏而不是第一场战斗：如果放在战斗开始，第一场赢了选了奖励，卡组就只剩奖励卡，
    /// 第二场就没有基础牌了。在一局开头放一次，之后奖励只会往里加。
    /// </summary>
    public void StartNewRun()
    {
        Deck.Clear();
        Hardwares.Clear();

        // 逐张复制，而不是 Deck = startingDeck。这样两个列表互不影响。
        foreach (CardData card in startingDeck)
        {
            if (card != null)
            {
                Deck.Add(card);
            }
        }

        if (Deck.Count != 10)
        {
            Debug.LogWarning("开局卡组应该是 10 张，目前是 " + Deck.Count + " 张。请检查 GameManager 的 startingDeck。");
        }
    }

    /// <summary>
    /// 清空整局的数据：卡组和硬件都清空。用于放弃本局、失败、重新入侵。
    /// 调用时机：玩家选择放弃本局、战斗失败、或通关后选择重新入侵时调用。
    /// 没有参数，也没有返回值。副作用：Deck 和 Hardwares 变为空。
    /// 注意：这个方法只清空，不会再放入 10 张基础牌。下次点“开始游戏”时由 StartNewRun 放入。
    /// 为什么清空后不立刻放卡：规则定的是“下次开始游戏再放进 10 张”，这样玩家在主菜单时卡组是空的，不会误以为还有旧卡。
    /// </summary>
    public void ResetRun()
    {
        Deck.Clear();
        Hardwares.Clear();
        Credits = 0;
    }

    /// <summary>
    /// 物体被销毁时调用。如果销毁的正是当前实例，就把静态引用清空，避免之后访问到已经销毁的对象。
    /// 调用时机：游戏结束或物体被删除时，Unity 自动调用。
    /// 为什么要判断 Instance == this：重复的那个 GameManager 在 Awake 里就被销毁了，它不能把正在使用的实例清空。
    /// </summary>
    void OnDestroy()
    {
        if (Instance == this)
        {
            Instance = null;
        }
    }
}
