using UnityEngine;
using UnityEngine.Events;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

/// <summary>
/// 主菜单的按钮逻辑，挂在 MainMenu 场景的 Canvas 上。
/// 负责四件事：开始游戏进入地图场景；打开和关闭规则书、设置面板；退出游戏。
/// 入场动画由 IntroController 负责，这里不处理动画，也不控制 MenuRoot 的显示。
///
/// 和哪些脚本配合：IntroController（和本脚本挂在同一个 Canvas 上，负责入场动画和 MenuRoot 的显示）。
/// 按钮和面板的引用由 Tools/搭建主界面和入场动画 自动接好，一般不用手动拖。
/// </summary>
public class MainMenuController : MonoBehaviour
{
    // 点击“开始游戏”后进入的地图场景名字，必须和 Build Settings 里的场景名一致。
    private const string MapSceneName = "MapScene";
    // 继续游戏时可能回到的其他场景名字，同样必须和 Build Settings 里的场景名一致。
    private const string BattleSceneName = "BattleScene";
    private const string RestSceneName = "RestScene";

    [Header("主菜单按钮")]

    [Tooltip("开始游戏按钮，点击后进入地图场景，开始新的一局。")]
    public Button startButton;

    [Tooltip("继续游戏按钮。只有存在进行中的一局（暂时退出后）才显示，点击后根据 resumePoint 回到对应界面。")]
    public Button continueButton;

    [Tooltip("规则书按钮，点击后打开规则书面板。")]
    public Button rulesButton;

    [Tooltip("设置按钮，点击后打开设置面板。")]
    public Button settingsButton;

    [Tooltip("退出按钮，点击后退出游戏。")]
    public Button quitButton;

    [Header("面板")]

    [Tooltip("规则书面板，默认隐藏。")]
    public GameObject rulesPanel;

    [Tooltip("设置面板，默认隐藏。")]
    public GameObject settingsPanel;

    [Tooltip("规则书面板里的返回按钮。点击后关闭规则书面板。")]
    public Button rulesBackButton;

    [Tooltip("设置面板里的返回按钮。点击后关闭设置面板。")]
    public Button settingsBackButton;

    /// <summary>
    /// 场景开始时调用一次。给每个按钮绑定点击事件，并把两个面板关掉。
    /// 面板即使在 Inspector 里忘了取消勾选，这里也会关上，避免挡住主菜单按钮。
    /// 调用时机：MainMenu 场景加载后，由 Unity 自动调用一次。
    /// 没有参数，也没有返回值。副作用：给按钮添加点击事件，把两个面板设为隐藏。
    /// 为什么在代码里绑定按钮：这样换按钮或增加按钮时，只改这一个文件，不用在 Inspector 里一个个拖。
    /// </summary>
    void Start()
    {
        // 第 14 步美术接入：在主菜单 Canvas 最底层铺一张全屏主菜单背景图（bg_mainmenu）。
        Canvas mainCanvas = GetComponentInParent<Canvas>();
        if (mainCanvas == null)
        {
            mainCanvas = FindObjectOfType<Canvas>();
        }
        GameBackgrounds.CreateFullScreenBackground(mainCanvas, GameBackgrounds.MainMenu, 0);

        BindButton(startButton, OnStartButtonClicked, "开始游戏");
        BindButton(rulesButton, ShowRulesPanel, "规则书");
        BindButton(settingsButton, ShowSettingsPanel, "设置");
        BindButton(quitButton, OnQuitButtonClicked, "退出");
        BindButton(rulesBackButton, HideRulesPanel, "规则书返回");
        BindButton(settingsBackButton, HideSettingsPanel, "设置返回");

        // 给“继续游戏”按钮绑定点击，并根据有没有进行中的一局决定它显示还是隐藏。
        BindButton(continueButton, OnContinueButtonClicked, "继续游戏");
        RefreshContinueButton();

        HideRulesPanel();
        HideSettingsPanel();
    }

    /// <summary>
    /// 根据 GameManager 里是否有一局进行中，决定主菜单是否显示“继续游戏”按钮。
    /// 调用时机：主菜单 Start 时调用一次；场景里允许随时再调用刷新。
    /// 没有参数，也没有返回值。副作用：把 continueButton 所在的物体设为显示或隐藏。
    /// 为什么没接上按钮时也跳过：按钮可能还没在场景里搭（旧场景），这时只跳过隐藏逻辑，不报错中断。
    /// </summary>
    public void RefreshContinueButton()
    {
        if (continueButton == null)
        {
            return;
        }

        bool hasRun = GameManager.Instance != null && GameManager.Instance.hasActiveRun;
        continueButton.gameObject.SetActive(hasRun);
    }

    /// <summary>
    /// 点击“继续游戏”。读取 GameManager 里记下的 resumePoint，切回对应的界面。
    /// 调用时机：玩家在主菜单点击“继续游戏”按钮时，由按钮事件调用。
    /// 没有参数，也没有返回值。副作用：加载对应场景。
    /// 为什么按 resumePoint 分发：
    ///   Map / Event → MapScene（Event 会由 MapUIController 自动重新弹出同一个事件面板）；
    ///   RewardNode → MapScene（MapUIController 会自动重新弹出同一个奖励节点弹窗，奖池不刷新）；
    ///   Battle → BattleScene（重新开始同一个战斗节点）；
    ///   Reward → BattleScene（BattleManager 会恢复奖池并直接打开奖励界面，不再开打）；
    ///   Rest → RestScene。
    /// 如果没有进行中的一局，直接忽略点击。
    /// </summary>
    void OnContinueButtonClicked()
    {
        if (GameManager.Instance == null || !GameManager.Instance.hasActiveRun)
        {
            return;
        }

        ResumePoint point = GameManager.Instance.resumePoint;
        Debug.Log("继续游戏，恢复点：" + point.ToString());

        switch (point)
        {
            case ResumePoint.Battle:
            case ResumePoint.Reward:
                SceneManager.LoadScene(BattleSceneName);
                break;
            case ResumePoint.Rest:
                SceneManager.LoadScene(RestSceneName);
                break;
            case ResumePoint.Map:
            case ResumePoint.Event:
            case ResumePoint.RewardNode:
            default:
                SceneManager.LoadScene(MapSceneName);
                break;
        }
    }

    /// <summary>
    /// 给按钮登记点击事件。按钮没有拖进来时，在控制台报错并跳过，不会因为空引用直接崩溃。
    /// buttonName 只用于报错信息，告诉你是哪个按钮没接上。
    /// </summary>
    void BindButton(Button button, UnityAction clickAction, string buttonName)
    {
        if (button == null)
        {
            Debug.LogError("主菜单的“" + buttonName + "”按钮没有接上，请在 Inspector 里拖入。");
            return;
        }

        button.onClick.AddListener(clickAction);
    }

    /// <summary>
    /// 点击“开始游戏”：先弹出开局禁用词条（Ban）选择弹窗，玩家选定一个词条（或选“不禁用”）后再真正开一局。
    /// 调用时机：玩家在主菜单点“开始游戏”按钮时，由按钮事件调用。
    /// 没有参数，也没有返回值。副作用：打开 BanTagPopupController 弹窗。
    /// 为什么拆成弹窗确认：规则要求“开局只 Ban 一个词条”，需要玩家在进入地图前选定。
    /// </summary>
    void OnStartButtonClicked()
    {
        if (GameManager.Instance == null)
        {
            Debug.LogError("主菜单场景里没有 GameManager，无法开始新一局。请在 MainMenu 场景里放一个挂着 GameManager 的物体。");
            return;
        }

        Canvas canvas = GetComponentInParent<Canvas>();
        if (canvas == null)
        {
            canvas = FindObjectOfType<Canvas>();
        }
        if (canvas == null)
        {
            Debug.LogError("主菜单里找不到 Canvas，无法打开禁用词条选择弹窗。");
            return;
        }

        Font font = GameFonts.GetFont(null);
        BanTagPopupController.Open(canvas, font, OnBanTagConfirmed);
    }

    /// <summary>
    /// 开局禁用词条弹窗里玩家确认后的回调：写入禁用词条、开始新一局并切到地图场景。
    /// 调用时机：BanTagPopupController 里玩家点“确认禁用并开始”或“不禁用，直接开始”后调用。
    /// 参数 bannedTag：玩家选中的词条；(CardTag)(-1) 表示不禁用。
    /// 没有参数返回值。副作用：写 GameManager.bannedTag、调用 StartNewRun、加载 MapScene。
    /// </summary>
    void OnBanTagConfirmed(CardTag bannedTag)
    {
        if (GameManager.Instance == null)
        {
            return;
        }

        GameManager.Instance.StartNewRun();
        GameManager.Instance.SetBannedTag(bannedTag);
        Debug.Log("开局禁用词条：" + (bannedTag == (CardTag)(-1) ? "不禁用" : bannedTag.ToString()));
        SceneManager.LoadScene(MapSceneName);
    }

    /// <summary>
    /// 打开规则书面板。
    /// </summary>
    void ShowRulesPanel()
    {
        SetPanelVisible(rulesPanel, true);
        // 规则书内容改成纯文本并带滚动区域，交给 RulesBookPopup 构建（首次构建之后复用）。
        RulesBookPopup.Build(rulesPanel);
    }

    /// <summary>
    /// 关闭规则书面板，回到主菜单按钮界面。
    /// </summary>
    void HideRulesPanel()
    {
        SetPanelVisible(rulesPanel, false);
    }

    /// <summary>
    /// 打开设置面板。音量滑块暂时没有接入音频，面板里只保留界面。
    /// </summary>
    void ShowSettingsPanel()
    {
        SetPanelVisible(settingsPanel, true);
    }

    /// <summary>
    /// 关闭设置面板，回到主菜单按钮界面。
    /// </summary>
    void HideSettingsPanel()
    {
        SetPanelVisible(settingsPanel, false);
    }

    /// <summary>
    /// 点击“退出”，关闭游戏。
    /// 编辑器里 Application.Quit 不会生效，所以编辑器下改为停止运行，方便测试。
    /// 打包后的版本才会真正调用 Application.Quit。
    /// </summary>
    void OnQuitButtonClicked()
    {
#if UNITY_EDITOR
        UnityEditor.EditorApplication.isPlaying = false;
#else
        Application.Quit();
#endif
    }

    /// <summary>
    /// 统一设置面板的显示和隐藏。面板没接上时报错并跳过，不会空引用。
    /// </summary>
    void SetPanelVisible(GameObject panel, bool isVisible)
    {
        if (panel == null)
        {
            Debug.LogError("主菜单有一个面板没有接上，请在 Inspector 里拖入。");
            return;
        }

        panel.SetActive(isVisible);
    }
}
