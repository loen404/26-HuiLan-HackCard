using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

/// <summary>
/// 共享设置弹窗控制器。在地图、战斗、奖励、事件、休息这些界面里，点顶栏的“设置”按钮都会弹出这个面板。
/// 面板样式照着主菜单的设置弹窗做：音效滑块、音乐滑块（暂时不接音频，只保留界面），再加两个“这一局”的操作按钮：
///   - 返回：只关掉面板，什么都不改，继续当前游戏。
///   - 放弃这场游戏：清空本局数据，直接切到 BattleScene 并显示失败界面（不重新开打）。
///   - 暂时退出游戏：保留当前进度和全部数据，切回主菜单；主菜单会出现“继续游戏”按钮。
/// 这个脚本不需要挂在场景里：第一次点设置时由 TopBarController 调用静态方法 Create 在 Canvas 下动态搭出整个面板。
///
/// 和哪些脚本配合：TopBarController（点设置按钮时创建/打开本面板），GameManager（读取/清理本局数据、设置继续点），
/// MainMenuController（暂时退出后回主菜单点“继续游戏”恢复），BattleManager/BattleUITest（放弃后显示失败界面）。
/// </summary>
public class SettingsPopupController : MonoBehaviour
{
    // 按钮和滑块的颜色，尽量和主菜单设置弹窗保持一致。
    private static readonly Color PanelColor = new Color(0.05f, 0.07f, 0.1f, 0.98f);
    private static readonly Color ButtonColor = new Color(0.12f, 0.2f, 0.28f, 1f);
    private static readonly Color SliderBackgroundColor = new Color(0.25f, 0.25f, 0.3f, 1f);
    private static readonly Color SliderFillColor = new Color(0.2f, 0.7f, 0.9f, 1f);

    [Header("界面引用")]

    [Tooltip("音效滑块。暂时只保留界面，没有接音频系统。")]
    public Slider soundSlider;

    [Tooltip("音乐滑块。暂时只保留界面，没有接音频系统。")]
    public Slider musicSlider;

    [Tooltip("“返回”按钮，只关闭面板，继续当前游戏。")]
    public Button backButton;

    [Tooltip("“放弃这场游戏”按钮，清空本局数据并直接进入失败界面。")]
    public Button abandonButton;

    [Tooltip("“暂时退出游戏”按钮，保留全部进度和数据返回主菜单。")]
    public Button tempExitButton;

    // 当前场景里已经创建的面板实例。没有时为空，第一次点设置时创建。
    private static SettingsPopupController currentInstance;

    /// <summary>
    /// 在指定 Canvas 下创建（或复用）设置弹窗并显示出来。
    /// 调用时机：任何界面里点顶栏的“设置”按钮时，由 TopBarController 调用。
    /// 参数 canvas：弹窗挂在哪个画布下（通常是本地图/战斗/休息场景的 Canvas）。
    /// 参数 font：中文文字使用的字体，可以为 null（那样中文可能显示成方块）。
    /// 没有返回值。副作用：可能新增一整套面板物体，并把面板放到 Canvas 最上层。
    /// 为什么复用：同一个场景里反复开关设置不应该每次都重建界面；场景切换后旧实例被销毁，静态引用也清空，下次会用新 Canvas 重建。
    /// </summary>
    public static void Open(Canvas canvas, Font font)
    {
        if (canvas == null)
        {
            Debug.LogError("设置弹窗需要 Canvas 才能显示，但传入的 Canvas 为空。");
            return;
        }

        // 场景切换或面板被销毁后，静态引用会变成 null 或已销毁对象，这里重新创建。
        if (currentInstance == null)
        {
            currentInstance = Create(canvas.transform, font);
        }

        currentInstance.gameObject.SetActive(true);
        // 弹窗应该盖住顶栏和底下的界面，所以放到 Canvas 的最上层。
        currentInstance.transform.SetAsLastSibling();
    }

    /// <summary>
    /// 动态搭出设置弹窗的整个界面。
    /// 参数 parent：弹窗挂在谁下面（Canvas 的 Transform）。参数 font：字体，可以为 null。
    /// 返回值：新建好的 SettingsPopupController。
    /// 副作用：在 parent 下新增半透明遮罩、居中面板、标题、两行滑块、三个操作按钮，并绑定按钮点击事件。
    /// 为什么用动态生成而不是单独预制体：这个弹窗只在设置按钮被点时才用，动态生成省得再维护一个预制体，
    /// 也避免各个场景手动拖引用时漏掉。
    /// </summary>
    static SettingsPopupController Create(Transform parent, Font font)
    {
        // 整屏半透明遮罩。raycastTarget 默认开启，能挡住后面界面的点击；alpha 0.65 还能隐约看到游戏。
        GameObject root = new GameObject("SettingsPopup", typeof(RectTransform), typeof(Image));
        root.transform.SetParent(parent, false);
        RectTransform rootRect = root.GetComponent<RectTransform>();
        StretchFull(rootRect);
        root.GetComponent<Image>().color = new Color(0f, 0f, 0f, 0.65f);

        // 居中面板：680x620，参考分辨率 1920x1080 下居中显示。
        GameObject box = new GameObject("Box", typeof(RectTransform), typeof(Image));
        box.transform.SetParent(root.transform, false);
        RectTransform boxRect = box.GetComponent<RectTransform>();
        boxRect.anchorMin = new Vector2(0.5f, 0.5f);
        boxRect.anchorMax = new Vector2(0.5f, 0.5f);
        boxRect.pivot = new Vector2(0.5f, 0.5f);
        boxRect.sizeDelta = new Vector2(680f, 620f);
        boxRect.anchoredPosition = Vector2.zero;
        box.GetComponent<Image>().color = PanelColor;

        // 标题“设置”。
        Text title = CreateText("Title", box.transform, "设置", font, 50, TextAnchor.MiddleCenter);
        RectTransform titleRect = title.rectTransform;
        titleRect.anchorMin = new Vector2(0.5f, 1f);
        titleRect.anchorMax = new Vector2(0.5f, 1f);
        titleRect.pivot = new Vector2(0.5f, 1f);
        titleRect.sizeDelta = new Vector2(500f, 80f);
        titleRect.anchoredPosition = new Vector2(0f, -30f);
        title.color = Color.white;

        // 音效一行：左边标签，右边滑块。
        CreateSliderRow(box.transform, font, "音效", 220f, out Slider soundSlider);
        // 音乐一行：在音效下面 70px。
        CreateSliderRow(box.transform, font, "音乐", 150f, out Slider musicSlider);

        // 三个操作按钮竖着排在面板下半部分。
        Button backButton = CreateButton("BackButton", box.transform, "返回", font, 300f, 64f, new Vector2(0f, -70f));
        Button abandonButton = CreateButton("AbandonButton", box.transform, "放弃这场游戏", font, 300f, 64f, new Vector2(0f, -150f));
        Button tempExitButton = CreateButton("TempExitButton", box.transform, "暂时退出游戏", font, 300f, 64f, new Vector2(0f, -230f));

        // “放弃”按钮偏红一些，和普通按钮区分开，减少误点的概率。
        Image abandonImage = abandonButton.GetComponent<Image>();
        Image abandonTarget = abandonButton.targetGraphic as Image;
        Color abandonColor = new Color(0.55f, 0.16f, 0.16f, 1f);
        abandonButton.colors = BuildColorBlock(abandonColor);
        if (abandonImage != null)
        {
            abandonImage.color = abandonColor;
        }
        if (abandonTarget != null)
        {
            abandonTarget.color = abandonColor;
        }

        // 挂控制器并接好引用。
        SettingsPopupController controller = root.AddComponent<SettingsPopupController>();
        controller.soundSlider = soundSlider;
        controller.musicSlider = musicSlider;
        controller.backButton = backButton;
        controller.abandonButton = abandonButton;
        controller.tempExitButton = tempExitButton;

        backButton.onClick.AddListener(controller.OnBackClicked);
        abandonButton.onClick.AddListener(controller.OnAbandonClicked);
        tempExitButton.onClick.AddListener(controller.OnTempExitClicked);

        return controller;
    }

    /// <summary>
    /// 生成一行滑块：左边一个文字标签，右边一个水平滑块（带背景、填充和滑块手柄）。
    /// 参数 parent：这一行挂在谁下面。参数 font：字体，可以为 null。参数 label：左侧文字（“音效”/“音乐”）。
    /// 参数 rowY：这一行中心相对于面板顶部的向下偏移（正数表示往下）。参数 slider：输出参数，返回生成好的滑块。
    /// 没有返回值以外的副作用：在 parent 下新增标签和滑块物体。
    /// 为什么先用局部 y 变量再取负：调用时传正数更直观，这里的坐标系向上为正，所以实际位置要取负。
    /// </summary>
    static void CreateSliderRow(Transform parent, Font font, string label, float rowY, out Slider slider)
    {
        Text labelText = CreateText(label + "Label", parent, label, font, 34, TextAnchor.MiddleLeft);
        RectTransform labelRect = labelText.rectTransform;
        labelRect.anchorMin = new Vector2(0.5f, 1f);
        labelRect.anchorMax = new Vector2(0.5f, 1f);
        labelRect.pivot = new Vector2(0.5f, 0.5f);
        labelRect.sizeDelta = new Vector2(140f, 60f);
        labelRect.anchoredPosition = new Vector2(-210f, -rowY);
        labelText.color = Color.white;

        // 滑块本体。
        GameObject sliderObject = new GameObject(label + "Slider", typeof(RectTransform));
        sliderObject.transform.SetParent(parent, false);
        RectTransform sliderRect = sliderObject.GetComponent<RectTransform>();
        sliderRect.anchorMin = new Vector2(0.5f, 1f);
        sliderRect.anchorMax = new Vector2(0.5f, 1f);
        sliderRect.pivot = new Vector2(0.5f, 0.5f);
        sliderRect.sizeDelta = new Vector2(360f, 28f);
        sliderRect.anchoredPosition = new Vector2(70f, -rowY);

        Slider newSlider = sliderObject.AddComponent<Slider>();

        // 背景条。
        GameObject background = new GameObject("Background", typeof(RectTransform), typeof(Image));
        background.transform.SetParent(sliderObject.transform, false);
        StretchFull(background.GetComponent<RectTransform>());
        background.GetComponent<Image>().color = SliderBackgroundColor;
        background.GetComponent<Image>().raycastTarget = false;

        // 填充区域：左右各缩进一点，看起来更像一条进度条。
        GameObject fillArea = new GameObject("Fill Area", typeof(RectTransform));
        fillArea.transform.SetParent(sliderObject.transform, false);
        RectTransform fillAreaRect = fillArea.GetComponent<RectTransform>();
        StretchFull(fillAreaRect);
        fillAreaRect.offsetMin = new Vector2(5f, 5f);
        fillAreaRect.offsetMax = new Vector2(-15f, -5f);

        GameObject fill = new GameObject("Fill", typeof(RectTransform), typeof(Image));
        fill.transform.SetParent(fillArea.transform, false);
        RectTransform fillRect = fill.GetComponent<RectTransform>();
        StretchFull(fillRect);
        fill.GetComponent<Image>().color = SliderFillColor;
        fill.GetComponent<Image>().raycastTarget = false;

        // 手柄活动区域和手柄。手柄宽 20 高 34，比背景条高一点，好拖动。
        GameObject handleArea = new GameObject("Handle Slide Area", typeof(RectTransform));
        handleArea.transform.SetParent(sliderObject.transform, false);
        RectTransform handleAreaRect = handleArea.GetComponent<RectTransform>();
        StretchFull(handleAreaRect);
        handleAreaRect.offsetMin = new Vector2(10f, 0f);
        handleAreaRect.offsetMax = new Vector2(-10f, 0f);

        GameObject handle = new GameObject("Handle", typeof(RectTransform), typeof(Image));
        handle.transform.SetParent(handleArea.transform, false);
        RectTransform handleRect = handle.GetComponent<RectTransform>();
        handleRect.anchorMin = new Vector2(0.5f, 0.5f);
        handleRect.anchorMax = new Vector2(0.5f, 0.5f);
        handleRect.sizeDelta = new Vector2(20f, 34f);
        Image handleImage = handle.GetComponent<Image>();
        handleImage.color = Color.white;

        newSlider.fillRect = fillRect;
        newSlider.handleRect = handleRect;
        newSlider.targetGraphic = handleImage;
        newSlider.direction = Slider.Direction.LeftToRight;
        newSlider.minValue = 0f;
        newSlider.maxValue = 1f;
        newSlider.value = 1f;
        newSlider.wholeNumbers = false;

        slider = newSlider;
    }

    /// <summary>
    /// “返回”按钮：只把面板关掉，继续当前游戏，不改任何数据。
    /// 调用时机：玩家点设置弹窗里的“返回”按钮时，由按钮事件调用。
    /// 没有参数，也没有返回值。副作用：隐藏整个设置弹窗面板。
    /// </summary>
    void OnBackClicked()
    {
        gameObject.SetActive(false);
    }

    /// <summary>
    /// “放弃这场游戏”按钮：按规则清空本局数据并直接进入失败界面，不再重新打这一场。
    /// 调用时机：玩家点设置弹窗里的“放弃这场游戏”按钮时，由按钮事件调用。
    /// 没有参数，也没有返回值。副作用：
    ///   1. 调用 GameManager.ResetRun 清空卡组、硬件、信用点、地图进度，并关闭“继续游戏”；
    ///   2. 把 showDefeatOnStart 设为 true，告诉 BattleScene 的 BattleManager 进来后不要开打、直接进入失败状态；
    ///   3. 切到 BattleScene，由 BattleUITest 显示失败弹窗（沿用现有失败界面）。
    /// 为什么先 ResetRun 再设 showDefeatOnStart：ResetRun 会把这个标记清掉，所以必须在它之后设置。
    /// 为什么要切到 BattleScene 显示失败：失败界面就在 BattleScene 里，不用为放弃再单独做一套界面。
    /// </summary>
    void OnAbandonClicked()
    {
        if (GameManager.Instance != null)
        {
            GameManager.Instance.ResetRun();
            GameManager.Instance.showDefeatOnStart = true;
        }

        Debug.Log("玩家放弃了这场游戏，直接进入失败界面。");
        SceneManager.LoadScene("BattleScene");
    }

    /// <summary>
    /// “暂时退出游戏”按钮：保留当前全部进度和数据，切回主菜单。
    /// 调用时机：玩家点设置弹窗里的“暂时退出游戏”按钮时，由按钮事件调用。
    /// 没有参数，也没有返回值。副作用：加载 MainMenu 场景；GameManager 跨场景保留，所以数据不会丢，
    /// 各界面自己维护的 resumePoint 会让主菜单的“继续游戏”知道该回到哪里。
    /// 为什么不在这里重置数据：规则要求保留进度，下次点继续游戏能接着玩。
    /// </summary>
    void OnTempExitClicked()
    {
        Debug.Log("暂时退出游戏，保留当前进度并返回主菜单。");
        SceneManager.LoadScene("MainMenu");
    }

    /// <summary>
    /// 物体销毁时清掉静态实例引用，避免下次点设置拿到已经销毁的对象。
    /// 调用时机：场景切换或面板被销毁时，Unity 自动调用。
    /// </summary>
    void OnDestroy()
    {
        if (currentInstance == this)
        {
            currentInstance = null;
        }
    }

    /// <summary>
    /// 创建一段 Legacy Text 子物体，设好字体、字号、对齐和溢出方式。
    /// 参数 objectName：物体名字。参数 parent：挂在谁下面。参数 content：文字内容。
    /// 参数 font：字体，可以为 null。参数 fontSize：字号。参数 alignment：对齐方式。
    /// 返回值：生成好的文字组件。raycastTarget 设为 false，文字不挡鼠标。
    /// </summary>
    static Text CreateText(string objectName, Transform parent, string content, Font font, int fontSize, TextAnchor alignment)
    {
        GameObject textObject = new GameObject(objectName, typeof(RectTransform));
        textObject.transform.SetParent(parent, false);

        Text text = textObject.AddComponent<Text>();
        // 项目永久规则：所有文字统一使用 SIMHEI 字体，交给 GameFonts 兜底检查。
        text.font = GameFonts.GetFont(font);
        text.text = content;
        text.fontSize = fontSize;
        text.alignment = alignment;
        text.color = Color.white;
        text.horizontalOverflow = HorizontalWrapMode.Wrap;
        text.verticalOverflow = VerticalWrapMode.Overflow;
        text.raycastTarget = false;
        return text;
    }

    /// <summary>
    /// 创建一个深色按钮：根物体带 Image 和 Button，子物体是铺满按钮的居中文字。
    /// 参数 objectName：物体名字。参数 parent：挂在谁下面。参数 label：按钮文字。
    /// 参数 font：字体，可以为 null。参数 width、height：尺寸。参数 anchoredPosition：中心相对面板中心的偏移。
    /// 返回值：生成好的按钮组件。
    /// 为什么颜色同时写进 Image 和 Button.colors：Button 启动后会用自己的 ColorBlock 覆盖 Image 颜色，只写一边会不对。
    /// </summary>
    static Button CreateButton(string objectName, Transform parent, string label, Font font, float width, float height, Vector2 anchoredPosition)
    {
        GameObject buttonObject = new GameObject(objectName, typeof(RectTransform), typeof(Image), typeof(Button));
        buttonObject.transform.SetParent(parent, false);

        RectTransform rect = buttonObject.GetComponent<RectTransform>();
        rect.anchorMin = new Vector2(0.5f, 0.5f);
        rect.anchorMax = new Vector2(0.5f, 0.5f);
        rect.pivot = new Vector2(0.5f, 0.5f);
        rect.sizeDelta = new Vector2(width, height);
        rect.anchoredPosition = anchoredPosition;

        Image image = buttonObject.GetComponent<Image>();
        image.color = ButtonColor;

        Button button = buttonObject.GetComponent<Button>();
        button.targetGraphic = image;
        button.colors = BuildColorBlock(ButtonColor);

        Text text = CreateText("Text", buttonObject.transform, label, font, 30, TextAnchor.MiddleCenter);
        StretchFull(text.rectTransform);
        return button;
    }

    /// <summary>
    /// 根据基础色生成一套按钮颜色配置：正常用基础色，悬停变亮一点，按下变暗一点，禁用保持原色。
    /// 参数 baseColor：按钮的基础颜色。返回值：填好的 ColorBlock。
    /// 为什么单独抽成方法：“放弃”按钮要换成红色，和普通蓝色按钮用同一套悬停/按下规则，抽出来不用写两遍。
    /// </summary>
    static ColorBlock BuildColorBlock(Color baseColor)
    {
        ColorBlock colors = ColorBlock.defaultColorBlock;
        colors.normalColor = baseColor;
        colors.highlightedColor = Color.Lerp(baseColor, Color.white, 0.2f);
        colors.pressedColor = Color.Lerp(baseColor, Color.black, 0.2f);
        colors.selectedColor = baseColor;
        colors.disabledColor = baseColor;
        colors.colorMultiplier = 1f;
        colors.fadeDuration = 0.1f;
        return colors;
    }

    /// <summary>
    /// 让 RectTransform 铺满父物体，四边不留空隙。
    /// 调用时机：创建遮罩、滑块背景、按钮文字时调用。
    /// </summary>
    static void StretchFull(RectTransform rect)
    {
        rect.anchorMin = Vector2.zero;
        rect.anchorMax = Vector2.one;
        rect.pivot = new Vector2(0.5f, 0.5f);
        rect.offsetMin = Vector2.zero;
        rect.offsetMax = Vector2.zero;
    }
}
