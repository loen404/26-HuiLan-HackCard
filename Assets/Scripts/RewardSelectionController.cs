using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// 三选一的子面板，挂在子面板物体上。它和主面板 RewardUIController 是同级物体，不是子物体。
/// 平时隐藏，由主面板调用 OpenPool 打开，显示当前奖池固定的选项。玩家可以做三件事：
/// 1. 点一个选项：把卡牌或装备放进 GameManager，并作废这个奖池。
/// 2. 点“放弃本次奖励”：什么都不拿，直接作废这个奖池。
/// 3. 点“返回”：什么都不改，回到主面板。奖池保留，下次点开还是同样的选项。
///
/// 和哪些脚本配合：RewardUIController（主面板，打开子面板时把奖池和自己传进来），GameManager（选中的卡牌或硬件写入这里），
/// RewardPool（奖池数据，负责标记已处理）。
/// </summary>
public class RewardSelectionController : MonoBehaviour
{
    [Header("界面引用")]

    [Tooltip("三个选项按钮，按顺序拖进来。奖池选项不足 3 个时，多余的按钮会自动隐藏。")]
    public Button[] optionButtons = new Button[3];

    [Tooltip("“放弃本次奖励”按钮。点击后作废当前奖池，什么都不拿。")]
    public Button discardButton;

    [Tooltip("“返回”按钮。不选，回到主面板，当前奖池保留。")]
    public Button backButton;

    // 当前正在显示的奖池。没有打开时为空。
    private RewardPool currentPool;

    // 打开子面板的主面板。处理完或返回时，要通过它回到主面板。
    private RewardUIController mainPanel;

    /// <summary>
    /// 物体第一次激活时调用。子面板平时是隐藏的，第一次 OpenPool 激活它时，这里会先执行，
    /// 给所有按钮绑定点击事件。
    /// </summary>
    void Awake()
    {
        for (int optionIndex = 0; optionIndex < optionButtons.Length; optionIndex++)
        {
            if (optionButtons[optionIndex] == null)
            {
                Debug.LogError("子面板的第 " + (optionIndex + 1) + " 个选项按钮没有接上，请在 Inspector 里拖入。");
                continue;
            }

            // 把下标复制到一个新变量里，否则所有按钮的回调都会拿到循环结束时的同一个值。
            int capturedIndex = optionIndex;
            optionButtons[optionIndex].onClick.AddListener(() => OnOptionClicked(capturedIndex));
        }

        if (discardButton != null)
        {
            discardButton.onClick.AddListener(OnDiscardClicked);
        }

        if (backButton != null)
        {
            backButton.onClick.AddListener(OnBackClicked);
        }
    }

    /// <summary>
    /// 由主面板调用，打开子面板并显示这个奖池的选项。
    /// owner 是主面板本身，玩家处理完或返回后，要靠它回到主面板。
    /// </summary>
    public void OpenPool(RewardPool pool, RewardUIController owner)
    {
        currentPool = pool;
        mainPanel = owner;

        gameObject.SetActive(true);

        for (int optionIndex = 0; optionIndex < optionButtons.Length; optionIndex++)
        {
            Button optionButton = optionButtons[optionIndex];
            if (optionButton == null)
            {
                continue;
            }

            // 奖池的选项少于按钮数量时，多余的按钮隐藏起来，玩家点不到空选项。
            if (optionIndex >= pool.OptionCount)
            {
                optionButton.gameObject.SetActive(false);
                continue;
            }

            optionButton.gameObject.SetActive(true);

            Text label = optionButton.GetComponentInChildren<Text>();
            if (label != null)
            {
                label.text = pool.GetOptionName(optionIndex);
            }
        }
    }

    /// <summary>
    /// 玩家点了一个选项。把对应的卡牌或装备放进 GameManager，然后作废这个奖池。
    /// </summary>
    void OnOptionClicked(int optionIndex)
    {
        if (currentPool == null || currentPool.isFinished)
        {
            return;
        }

        if (optionIndex >= currentPool.OptionCount)
        {
            return;
        }

        if (GameManager.Instance == null)
        {
            Debug.LogError("场景里没有 GameManager，奖励没有保存。");
            return;
        }

        if (currentPool.poolType == RewardPoolType.Program)
        {
            CardData card = currentPool.cardOptions[optionIndex];
            GameManager.Instance.Deck.Add(card);
            // 玩家可见文案按命名规则把“卡牌”叫“程序”，日志也跟着叫程序。
            Debug.Log("获得程序：" + card.cardName);
        }
        else
        {
            EquipmentData equipment = currentPool.equipmentOptions[optionIndex];
            GameManager.Instance.Hardwares.Add(equipment);
            Debug.Log("获得硬件：" + equipment.equipmentName);
        }

        FinishPoolAndReturn();
    }

    /// <summary>
    /// 玩家点了“放弃本次奖励”。什么都不拿，直接作废这个奖池，回到主面板。
    /// 调用时机：玩家点子面板的“放弃本次奖励”按钮时，由按钮事件调用。
    /// 没有参数，也没有返回值。副作用：奖池标记为已处理，不往 GameManager 里加任何东西。
    /// 为什么要单独做“放弃”：玩家可能一个都不想要，允许放弃，不会被迫选一个不要的卡。
    /// </summary>
    void OnDiscardClicked()
    {
        if (currentPool == null || currentPool.isFinished)
        {
            return;
        }

        Debug.Log("放弃了本次奖励，该奖池已作废。");
        FinishPoolAndReturn();
    }

    /// <summary>
    /// 玩家点了“返回”。不作废奖池，只关掉子面板，回到主面板。
    /// 奖池的选项没有被改动，下次点开还是同样的选项。
    /// 调用时机：玩家点击子面板的“返回”按钮时，由按钮事件调用。
    /// 没有参数，也没有返回值。副作用：把 currentPool 清空、隐藏子面板，并让主面板重新显示。
    /// 为什么返回不作废奖池：玩家可能只是想看看选项，后悔了想回去选别的，奖池应该保持原样。
    /// 为什么先保存 owner 再清空 currentPool：清空后就找不到要回去的主面板了，所以先记下来。
    /// </summary>
    void OnBackClicked()
    {
        RewardUIController owner = mainPanel;
        currentPool = null;
        gameObject.SetActive(false);

        if (owner != null)
        {
            owner.ReturnToMainPanel();
        }
    }

    /// <summary>
    /// 把当前奖池标记为已处理，关掉子面板，回到主面板。
    /// 先保存主面板的引用，再清空 currentPool，保证回到主面板时仍然能找到它。
    /// 调用时机：玩家选中一个选项，或点“放弃本次奖励”之后。
    /// 没有参数，也没有返回值。副作用：奖池变为已处理（之后不能再点），子面板隐藏，主面板刷新按钮状态。
    /// 为什么要标记已处理：奖池固定不刷新，选过或放弃过的奖池不能再拿一次，否则玩家可以无限刷奖励。
    /// </summary>
    void FinishPoolAndReturn()
    {
        RewardUIController owner = mainPanel;
        currentPool.Finish();
        currentPool = null;
        gameObject.SetActive(false);

        if (owner != null)
        {
            owner.ReturnToMainPanel();
        }
    }
}
