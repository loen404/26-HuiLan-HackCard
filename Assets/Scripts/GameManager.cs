using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 全局数据管理器（单例）。保存需要跨场景保留的数据：信用点、卡组（程序）、硬件装备。
/// 挂在场景根目录的一个空物体上。它会调用 DontDestroyOnLoad，切换场景时不会被销毁。
/// 所有场景读写这些数据都通过 GameManager.Instance，不要在别处再复制一份。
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

    /// <summary>
    /// 物体第一次被创建时调用。如果场景里已经有一个 GameManager 留下来，就销毁这个重复的，保证全局只有一份数据。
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
    /// 物体被销毁时调用。如果销毁的正是当前实例，就把静态引用清空，避免之后访问到已经销毁的对象。
    /// </summary>
    void OnDestroy()
    {
        if (Instance == this)
        {
            Instance = null;
        }
    }
}
