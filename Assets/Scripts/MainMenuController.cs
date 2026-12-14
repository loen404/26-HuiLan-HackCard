using UnityEngine;
using UnityEngine.Events;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

/// <summary>
/// 主菜单的按钮逻辑，挂在 MainMenu 场景的 Canvas 上。
/// 负责四件事：开始游戏进入地图场景；打开和关闭规则书、设置面板；退出游戏。
/// 入场动画由 IntroController 负责，这里不处理动画，也不控制 MenuRoot 的显示。
/// </summary>
public class MainMenuController : MonoBehaviour
{
    // 点击“开始游戏”后进入的地图场景名字，必须和 Build Settings 里的场景名一致。
    private const string MapSceneName = "MapScene";

    [Header("主菜单按钮")]

    [Tooltip("开始游戏按钮，点击后进入地图场景。")]
    public Button startButton;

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
    /// </summary>
    void Start()
    {
        BindButton(startButton, OnStartButtonClicked, "开始游戏");
        BindButton(rulesButton, ShowRulesPanel, "规则书");
        BindButton(settingsButton, ShowSettingsPanel, "设置");
        BindButton(quitButton, OnQuitButtonClicked, "退出");
        BindButton(rulesBackButton, HideRulesPanel, "规则书返回");
        BindButton(settingsBackButton, HideSettingsPanel, "设置返回");

        HideRulesPanel();
        HideSettingsPanel();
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
    /// 点击“开始游戏”，切换到地图场景。
    /// </summary>
    void OnStartButtonClicked()
    {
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
