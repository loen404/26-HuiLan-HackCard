using UnityEngine;
using UnityEngine.Playables;
using UnityEngine.UI;

/// <summary>
/// 入场动画控制器，挂在 MainMenu 场景的 Canvas 上。
/// 第一次启动游戏时播放 IntroRoot 里的 Timeline，播完或点击跳过后显示主菜单。
/// 结束时在 PlayerPrefs 里记下“已经播过”，之后启动直接显示主菜单，不再播放。
///
/// 和哪些脚本配合：MainMenuController（同一个 Canvas 下，主菜单按钮放在 MenuRoot 里），
/// IntroTimeline（Assets/Timelines 里的动画资产，由 introDirector 播放）。
/// </summary>
public class IntroController : MonoBehaviour
{
    // PlayerPrefs 里记录“入场动画已经播过”的键名，值为 1 表示播过。
    private const string IntroPlayedKey = "IntroPlayed";

    [Header("动画引用")]

    [Tooltip("入场动画的容器 IntroRoot。播放时显示，结束后隐藏。")]
    public GameObject introRoot;

    [Tooltip("IntroRoot 上的 PlayableDirector，用来播放 Timeline。")]
    public PlayableDirector introDirector;

    [Tooltip("入场动画右上角的跳过按钮。")]
    public Button skipButton;

    [Header("主菜单引用")]

    [Tooltip("主菜单按钮所在的根物体 MenuRoot。动画播放时隐藏，结束后显示。")]
    public GameObject menuRoot;

    [Header("测试用")]

    [Tooltip("勾选后每次启动都播放入场动画，不看记录。发布前必须取消勾选。")]
    public bool alwaysPlayForTesting = false;

    // 本次运行里动画是否已经结束。自然播完和点击跳过都会走到结束流程，用它保证只执行一次。
    private bool hasFinished;

    /// <summary>
    /// 场景开始时调用一次。先检查引用，再判断要不要播放动画。
    /// 播过且不是测试模式，就直接显示主菜单；否则从头播放入场动画。
    /// 注意：IntroRoot 上的 PlayableDirector 必须关闭 Play On Awake，否则 Timeline 会抢先播放，
    /// 而这里的 stopped 订阅还没生效，播完不会进入主菜单。
    /// </summary>
    void Start()
    {
        if (!AreReferencesReady())
        {
            return;
        }

        if (skipButton != null)
        {
            skipButton.onClick.AddListener(OnSkipButtonClicked);
        }

        bool hasPlayedBefore = PlayerPrefs.GetInt(IntroPlayedKey, 0) == 1;

        if (hasPlayedBefore && !alwaysPlayForTesting)
        {
            // 如果 Timeline 开了 Play On Awake，它可能已经在播放，这里先停掉，老玩家不会再看到动画。
            StopDirectorIfPlaying();
            ShowMenu();
            return;
        }

        // 先订阅停止事件，再开始播放，这样播完的通知不会漏掉。
        introDirector.stopped += OnIntroStopped;
        PlayIntro();
    }

    /// <summary>
    /// 开始播放入场动画：隐藏主菜单，显示动画容器，然后从头播放 Timeline。
    /// 动画容器要先激活，PlayableDirector 只能在激活的物体上播放。
    /// </summary>
    void PlayIntro()
    {
        menuRoot.SetActive(false);
        introRoot.SetActive(true);
        introDirector.Play();
    }

    /// <summary>
    /// 动画结束的统一入口。自然播完、点击跳过、测试时被停止，都会走到这里。
    /// 第一次结束时写入“已播过”记录，然后显示主菜单。
    /// </summary>
    void FinishIntro()
    {
        // 先设置标记。下面调用 Stop 时会再次触发停止事件，有了这个标记就不会重复执行。
        if (hasFinished)
        {
            return;
        }

        hasFinished = true;
        StopDirectorIfPlaying();

        PlayerPrefs.SetInt(IntroPlayedKey, 1);
        PlayerPrefs.Save();

        ShowMenu();
    }

    /// <summary>
    /// 隐藏动画容器，显示主菜单按钮。
    /// </summary>
    void ShowMenu()
    {
        introRoot.SetActive(false);
        menuRoot.SetActive(true);
    }

    /// <summary>
    /// Timeline 还在播放时才停止。自然播完时它已经停了，不需要再停。
    /// </summary>
    void StopDirectorIfPlaying()
    {
        if (introDirector.state == PlayState.Playing)
        {
            introDirector.Stop();
        }
    }

    /// <summary>
    /// Timeline 播完或被停止时由 PlayableDirector 调用。director 参数这里用不到，但事件签名必须包含它。
    /// </summary>
    void OnIntroStopped(PlayableDirector director)
    {
        FinishIntro();
    }

    /// <summary>
    /// 点击“跳过”按钮，立刻结束动画。
    /// </summary>
    void OnSkipButtonClicked()
    {
        FinishIntro();
    }

    /// <summary>
    /// 检查必需的引用是否都已经接上。缺任何一个就报错，并返回 false。
    /// </summary>
    bool AreReferencesReady()
    {
        if (introRoot == null || introDirector == null || menuRoot == null)
        {
            Debug.LogError("IntroController 还没接上 IntroRoot、PlayableDirector 或 MenuRoot，请在 Inspector 里拖入。");
            return false;
        }

        return true;
    }

    /// <summary>
    /// 清除“已经播过”的记录。在 Inspector 里点组件右上角的菜单即可执行，用来测试后重新播放。
    /// </summary>
    [ContextMenu("清除入场动画记录")]
    void ClearIntroRecord()
    {
        PlayerPrefs.DeleteKey(IntroPlayedKey);
        PlayerPrefs.Save();
        Debug.Log("已清除入场动画记录，下次启动会重新播放。");
    }

    /// <summary>
    /// 物体被销毁时取消订阅，避免事件还指向已经销毁的对象。
    /// </summary>
    void OnDestroy()
    {
        if (introDirector != null)
        {
            introDirector.stopped -= OnIntroStopped;
        }
    }
}
