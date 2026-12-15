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
    /// 点击“开始游戏”，先开一局新的卡组，再切换到地图场景。
    /// 调用时机：玩家在主菜单点“开始游戏”按钮时，由按钮事件调用。
    /// 没有参数，也没有返回值。副作用：GameManager 的卡组被重新填入 10 张基础牌，然后切到 MapScene。
    /// 为什么没找到 GameManager 就不切场景：没有卡组的局是坏的，战斗里会没有牌可抽。
    /// 与其静默进入地图，不如现在报错停下来，让问题暴露在开局时。
    /// </summary>
    void OnStartButtonClicked()
    {
        if (GameManager.Instance == null)
        {
            Debug.LogError("主菜单场景里没有 GameManager，无法开始新一局。请在 MainMenu 场景里放一个挂着 GameManager 的物体。");
            return;
        }

        GameManager.Instance.StartNewRun();
        SceneManager.LoadScene(MapSceneName);
    }

    /// <summary>
    /// 打开规则书面板。
    /// </summary>
    void ShowRulesPanel()
    {
        SetPanelVisible(rulesPanel, true);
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
