using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

/// <summary>
/// 战斗胜利后的奖励主面板，挂在主面板物体上。
/// 根据本场战斗生成的奖池，动态创建每个奖池的按钮（程序奖励 1、硬件奖励 1 之类）。
/// 点击按钮会隐藏主面板，打开子面板 RewardSelectionController 处理这个奖池。
/// 主面板上的“跳过并返回地图”会放弃本场剩下的所有奖励，直接切回地图场景。
///
/// 和哪些脚本配合：BattleManager（胜利后调用 Show 并传入奖池），RewardSelectionController（子面板，处理选中的奖池），
/// RewardPool（奖池数据）。
/// </summary>
public class RewardUIController : MonoBehaviour
{
    // 跳过奖励后返回的地图场景名字，必须和 Build Settings 里的场景名一致。
    private const string MapSceneName = "MapScene";

    [Header("界面引用")]

    [Tooltip("奖励按钮的模板 Prefab。根物体上要有 Button，子物体上要有一个 Text。")]
    public Button rewardButtonPrefab;

    [Tooltip("奖励按钮的父物体。它上面要挂 Vertical Layout Group，按钮才会自动竖着排列。")]
    public Transform buttonContainer;

    [Tooltip("子面板，也就是三选一的界面。点击奖励按钮时打开它。")]
    public RewardSelectionController selectionPanel;

    [Tooltip("主面板上的“跳过并返回地图”按钮。")]
    public Button skipButton;

    // 本场战斗生成的所有奖池。生成后不再修改，玩家反复进出子面板看到的都是同样的选项。
    private readonly List<RewardPool> rewardPools = new List<RewardPool>();

    // 每个奖池对应一个按钮和一个标题，两个列表的下标一一对应。
    private readonly List<Button> poolButtons = new List<Button>();
    private readonly List<string> poolTitles = new List<string>();

    /// <summary>
    /// 物体第一次激活时调用。主面板平时是隐藏的，第一次 Show 激活它时，这里会先执行，给跳过按钮绑定点击。
    /// </summary>
    void Awake()
    {
        if (skipButton != null)
        {
            skipButton.onClick.AddListener(OnSkipClicked);
        }
    }

    /// <summary>
    /// 把一组奖池里每个奖池的“已处理”状态重置为未处理，并刷新按钮。
    /// 调用时机：从奖励界面暂时退出后点继续游戏回来时，由 BattleManager.Start 间接触发重新 Show 之前，
    /// 在 RewardUIController.Show 里统一调用。
    /// 为什么要重置：规则要求奖励内容不变，但领取状态回到“都没领取”，让玩家可以重新选择。
    /// 注意：这里只重置 isFinished，不改奖池里的选项列表，所以选项内容保持和退出前完全一致。
    /// </summary>
    void ResetPoolFinishedFlags()
    {
        for (int i = 0; i < rewardPools.Count; i++)
        {
            if (rewardPools[i] != null)
            {
                rewardPools[i].isFinished = false;
            }
        }
    }

    /// <summary>
    /// 打开主面板，并用传入的奖池生成按钮。
    /// 每次调用都会先清掉上一场战斗留下的按钮，再重新生成。
    /// </summary>
    public void Show(List<RewardPool> pools)
    {
        if (rewardButtonPrefab == null || buttonContainer == null)
        {
            Debug.LogError("RewardUIController 还没接上按钮 Prefab 或按钮容器。");
            return;
        }

        gameObject.SetActive(true);

        // 子面板在主面板打开时应该是关着的，防止它残留在画面上。
        if (selectionPanel != null)
        {
            selectionPanel.gameObject.SetActive(false);
        }

        ClearOldButtons();
        rewardPools.Clear();
        rewardPools.AddRange(pools);

        // 每次打开奖励主面板都把奖池的领取状态重置为未领取，
        // 这样从奖励界面暂时退出再继续游戏时，选项不变但可以重新领取。
        ResetPoolFinishedFlags();

        CreatePoolButtons();
        RefreshPoolButtons();
    }

    /// <summary>
    /// 子面板处理完或点击“返回”后调用。重新显示主面板，并刷新按钮状态。
    /// 已处理的奖池会变成灰色不可点，没处理的保持可点。
    /// </summary>
    public void ReturnToMainPanel()
    {
        gameObject.SetActive(true);
        RefreshPoolButtons();
    }

    /// <summary>
    /// 清空上一次生成的奖池按钮，并把两个记录列表也清空。
    /// </summary>
    void ClearOldButtons()
    {
        foreach (Button oldButton in poolButtons)
        {
            if (oldButton != null)
            {
                Destroy(oldButton.gameObject);
            }
        }

        poolButtons.Clear();
        poolTitles.Clear();
    }

    /// <summary>
    /// 为每个奖池生成一个按钮。程序奖池和硬件奖池分别从 1 开始编号，例如“程序奖励 1”“硬件奖励 1”；
    /// 信用点奖池直接显示“领取 X 信用点”。按钮数量随本场奖励项动态变化，不是固定写死的。
    /// </summary>
    void CreatePoolButtons()
    {
        int programNumber = 0;
        int hardwareNumber = 0;

        for (int poolIndex = 0; poolIndex < rewardPools.Count; poolIndex++)
        {
            // 在循环体内声明 pool，每个按钮的点击回调都会记住自己对应的那个奖池。
            RewardPool pool = rewardPools[poolIndex];

            string title;
            if (pool.poolType == RewardPoolType.Program)
            {
                programNumber++;
                title = pool.GetMainButtonTitle("程序奖励 " + programNumber);
            }
            else if (pool.poolType == RewardPoolType.Hardware)
            {
                hardwareNumber++;
                title = pool.GetMainButtonTitle("硬件奖励 " + hardwareNumber);
            }
            else
            {
                // 信用点奖池：按钮文字直接写成“领取 X 信用点”，点一下就直接领取，不进入三选一子面板。
                title = pool.GetMainButtonTitle("");
            }

            Button poolButton = Instantiate(rewardButtonPrefab, buttonContainer);
            poolButton.onClick.AddListener(() => OnPoolButtonClicked(pool));

            poolButtons.Add(poolButton);
            poolTitles.Add(title);
        }
    }

    /// <summary>
    /// 根据奖池是否已处理，更新每个按钮的文字和可点击状态。
    /// 已处理的奖池显示“（已处理）”，并且不能再点。
    /// </summary>
    void RefreshPoolButtons()
    {
        for (int poolIndex = 0; poolIndex < poolButtons.Count; poolIndex++)
        {
            RewardPool pool = rewardPools[poolIndex];
            Button poolButton = poolButtons[poolIndex];

            string text = poolTitles[poolIndex];
            if (pool.isFinished)
            {
                text += "（已处理）";
            }

            poolButton.interactable = !pool.isFinished;

            Text label = poolButton.GetComponentInChildren<Text>();
            if (label != null)
            {
                label.text = text;
            }
        }
    }

    /// <summary>
    /// 玩家点了某个奖池的按钮。
    /// 信用点奖池：直接把信用点加到 GameManager.Credits，并把奖池标记为已处理，不打开子面板（设计者确认直接领不用子面板）。
    /// 程序/硬件奖池：隐藏主面板，打开子面板显示这个奖池的三选一选项。
    /// 调用时机：玩家点主面板上某个奖池按钮时，由 CreatePoolButtons 里绑定的事件调用。
    /// 参数 pool：被点击的那个奖池，由事件绑定时记住，不会和别的奖池串。
    /// 没有返回值。副作用：信用点奖池会改 GameManager.Credits 并刷新按钮；其他奖池隐藏主面板、打开子面板。
    /// 为什么已处理的奖池直接返回：按钮虽然会变灰，但这里再判断一次，防止别的途径误调用。
    /// </summary>
    void OnPoolButtonClicked(RewardPool pool)
    {
        if (pool == null || pool.isFinished)
        {
            return;
        }

        // 信用点奖池：点一下直接领取，不走三选一子面板。
        if (pool.poolType == RewardPoolType.Credit)
        {
            if (GameManager.Instance == null)
            {
                Debug.LogError("场景里没有 GameManager，信用点奖励没有保存。");
                return;
            }

            GameManager.Instance.Credits += pool.creditAmount;
            pool.Finish();
            Debug.Log("领取信用点：" + pool.creditAmount + "，当前信用点：" + GameManager.Instance.Credits);
            RefreshPoolButtons();
            return;
        }

        if (selectionPanel == null)
        {
            Debug.LogError("RewardUIController 还没接上子面板 selectionPanel。");
            return;
        }

        gameObject.SetActive(false);
        selectionPanel.OpenPool(pool, this);
    }

    /// <summary>
    /// 点击“跳过并返回地图”。放弃本场剩下的所有奖励，直接切回地图场景。
    /// 调用时机：玩家点主面板的“跳过并返回地图”按钮时，由按钮事件调用。
    /// 没有参数，也没有返回值。副作用：切换到 MapScene，未选的奖池全部作废（不会保存）。
    /// 为什么直接切场景：跳过就是不要奖励了，没有必要再停留在奖励界面，直接回地图能让玩家继续走下一步。
    /// </summary>
    void OnSkipClicked()
    {
        Debug.Log("跳过本次战斗奖励，返回地图。");

        if (GameManager.Instance != null)
        {
            // 奖励界面已经离开，回到地图界面；清空奖励快照和当前节点记录。
            GameManager.Instance.resumePoint = ResumePoint.Map;
            GameManager.Instance.savedRewardPools.Clear();
            GameManager.Instance.currentNode = null;
            // 第 13-6 步：离开奖励界面回到地图，事件战斗的上下文一起清掉。
            GameManager.Instance.ClearEventBattleContext();
        }

        SceneManager.LoadScene(MapSceneName);
    }
}
