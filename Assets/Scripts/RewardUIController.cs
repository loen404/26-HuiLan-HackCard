using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

/// <summary>
/// 战斗胜利后的奖励主面板，挂在主面板物体上。
/// 根据本场战斗生成的奖池，动态创建每个奖池的按钮（程序奖励 1、硬件奖励 1 之类）。
/// 点击按钮会隐藏主面板，打开子面板 RewardSelectionController 处理这个奖池。
/// 主面板上的“跳过并返回地图”会放弃本场剩下的所有奖励，直接切回地图场景。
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
    /// 为每个奖池生成一个按钮。程序奖池和硬件奖池分别从 1 开始编号，例如“程序奖励 1”“硬件奖励 1”。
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
                title = "程序奖励 " + programNumber;
            }
            else
            {
                hardwareNumber++;
                title = "硬件奖励 " + hardwareNumber;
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
    /// 玩家点了某个奖池的按钮。隐藏主面板，打开子面板显示这个奖池的选项。
    /// </summary>
    void OnPoolButtonClicked(RewardPool pool)
    {
        if (pool.isFinished)
        {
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
    /// </summary>
    void OnSkipClicked()
    {
        Debug.Log("跳过本次战斗奖励，返回地图。");
        SceneManager.LoadScene(MapSceneName);
    }
}
