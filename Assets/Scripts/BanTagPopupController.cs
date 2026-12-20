// ============================================================================
// 文件名：BanTagPopupController.cs
// 所在目录：Assets/Scripts/
// 负责什么：主菜单点“开始游戏”后弹出的“开局禁用词条（Ban）”选择弹窗。
//           全部界面由代码动态生成，列出四个词条（渗透 / 防火墙 / 多线程 / 蠕虫），
//           玩家选一个词条点“开始游戏”后，由 MainMenuController 把它写进 GameManager.bannedTag 再进地图。
// 挂在哪里：不手动挂在场景里，由 MainMenuController 点开始游戏时调用静态方法 Open 在 Canvas 下动态生成。
// 和哪些脚本配合：MainMenuController（打开弹窗、收到选定结果后启动新一局并切场景）、
//                 GameManager（写入 bannedTag、按词条过滤卡池）、GameFonts（统一 SIMHEI 字体）。
// 字体规则：所有文字统一走 GameFonts.GetFont。
// ============================================================================

using System;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// 开局禁用词条选择弹窗。一次只 Ban 一个词条；也可以选择“不禁用”直接开始。
/// </summary>
public class BanTagPopupController : MonoBehaviour
{
    // 配色：沿用设置弹窗/背包弹窗的深色风格。
    private static readonly Color OverlayColor = new Color(0f, 0f, 0f, 0.7f);
    private static readonly Color PanelColor = new Color(0.05f, 0.07f, 0.1f, 0.98f);
    private static readonly Color TagButtonColor = new Color(0.13f, 0.22f, 0.32f, 1f);
    private static readonly Color TagSelectedColor = new Color(0.95f, 0.65f, 0.15f, 1f);
    private static readonly Color ConfirmButtonColor = new Color(0.18f, 0.45f, 0.32f, 1f);
    private static readonly Color CancelButtonColor = new Color(0.22f, 0.24f, 0.28f, 1f);

    // 四个词条在界面上的中文名和一句话说明（玩家可见文案，使用“程序”等世界观叫法）。
    private static readonly CardTag[] AllTags =
    {
        CardTag.Exploit,
        CardTag.Firewall,
        CardTag.MultiThread,
        CardTag.Worm
    };

    // 当前在弹窗里选中的词条；-1 表示“不禁用”。
    private int selectedIndex = -1;

    // 玩家点“开始游戏”后的回调，参数是选中的词条；传 (CardTag)(-1) 表示不禁用。
    private Action<CardTag> onConfirmCallback;

    // 四个词条按钮，下标和 AllTags 一一对应。
    private readonly Button[] tagButtons = new Button[4];
    // 四个按钮的底色 Image，用来画选中高亮。
    private readonly Image[] tagButtonImages = new Image[4];
    // 四个按钮下面的提示文字（选中时显示“已禁用”）。
    private readonly Text[] tagButtonHints = new Text[4];
    // “不禁用词条”按钮。
    private Button noBanButton;
    // “开始游戏”按钮（选了词条或选了不禁用后都点它确认）。
    private Button confirmButton;

    // 当前场景里已经创建的弹窗实例，避免重复创建。
    private static BanTagPopupController currentInstance;

    /// <summary>只读属性：当前选中的词条下标（-1 表示不禁用）。供临时冒烟测试检查。</summary>
    public int SelectedIndex { get { return selectedIndex; } }

    /// <summary>只读属性：当前选中的具体词条（-1 时返回 (CardTag)(-1)）。</summary>
    public CardTag SelectedTag
    {
        get
        {
            if (selectedIndex >= 0 && selectedIndex < AllTags.Length)
            {
                return AllTags[selectedIndex];
            }
            return (CardTag)(-1);
        }
    }

    /// <summary>只读属性：四个词条按钮列表。供临时冒烟测试点击。</summary>
    public Button[] TagButtons { get { return tagButtons; } }

    /// <summary>只读属性：“开始游戏”确认按钮。供临时冒烟测试点击。</summary>
    public Button ConfirmButton { get { return confirmButton; } }

    /// <summary>
    /// 打开开局 Ban 词条选择弹窗。
    /// 调用时机：主菜单点“开始游戏”时由 MainMenuController 调用。
    /// 参数 canvas：弹窗挂在哪个画布下（主菜单 Canvas）；参数 font：中文字体，可为 null（走 SIMHEI 兜底）；
    /// 参数 onConfirm：玩家选好并点“开始游戏”后的回调，参数是把要禁用的词条（-1 表示不禁用）。
    /// 没有返回值。副作用：可能创建整套弹窗 UI，显示并放到 Canvas 最上层。
    /// </summary>
    public static void Open(Canvas canvas, Font font, Action<CardTag> onConfirm)
    {
        if (canvas == null)
        {
            Debug.LogError("Ban 词条弹窗需要 Canvas 才能显示，但传入的 Canvas 为空。");
            return;
        }

        // 场景切换或弹窗被销毁后静态引用会失效，重新创建。
        if (currentInstance == null)
        {
            currentInstance = Create(canvas.transform, font);
        }

        currentInstance.onConfirmCallback = onConfirm;
        currentInstance.selectedIndex = -1;
        currentInstance.RefreshSelection();
        currentInstance.gameObject.SetActive(true);
        currentInstance.transform.SetAsLastSibling();
    }

    /// <summary>关闭并隐藏弹窗（默认不触发确认回调）。</summary>
    public void Close()
    {
        onConfirmCallback = null;
        gameObject.SetActive(false);
    }

    /// <summary>
    /// 物体被销毁时清掉静态实例引用。
    /// </summary>
    void OnDestroy()
    {
        if (currentInstance == this)
        {
            currentInstance = null;
        }
    }

    /// <summary>
    /// 动态搭出整套开局 Ban 词条弹窗。
    /// 参数 parent：挂在主菜单 Canvas 下；参数 font：字体。
    /// 返回值：新建好的 BanTagPopupController。
    /// </summary>
    static BanTagPopupController Create(Transform parent, Font font)
    {
        // 整屏半透明遮罩，挡住主菜单按钮。
        GameObject root = new GameObject("BanTagPopup", typeof(RectTransform), typeof(Image));
        root.transform.SetParent(parent, false);
        RectTransform rootRect = root.GetComponent<RectTransform>();
        rootRect.anchorMin = Vector2.zero;
        rootRect.anchorMax = Vector2.one;
        rootRect.offsetMin = Vector2.zero;
        rootRect.offsetMax = Vector2.zero;
        root.GetComponent<Image>().color = OverlayColor;

        // 居中面板 1100x680。
        GameObject panel = new GameObject("Panel", typeof(RectTransform), typeof(Image));
        panel.transform.SetParent(root.transform, false);
        RectTransform panelRect = panel.GetComponent<RectTransform>();
        panelRect.anchorMin = new Vector2(0.5f, 0.5f);
        panelRect.anchorMax = new Vector2(0.5f, 0.5f);
        panelRect.pivot = new Vector2(0.5f, 0.5f);
        panelRect.sizeDelta = new Vector2(1100f, 680f);
        panelRect.anchoredPosition = Vector2.zero;
        panel.GetComponent<Image>().color = PanelColor;

        // 标题。
        Text title = CreateText("Title", panel.transform, "开局：禁用一个词条", font, 44, TextAnchor.MiddleCenter);
        title.color = new Color(0.95f, 0.85f, 0.2f, 1f);
        RectTransform titleRect = title.rectTransform;
        titleRect.anchorMin = new Vector2(0.5f, 1f);
        titleRect.anchorMax = new Vector2(0.5f, 1f);
        titleRect.pivot = new Vector2(0.5f, 1f);
        titleRect.sizeDelta = new Vector2(1000f, 70f);
        titleRect.anchoredPosition = new Vector2(0f, -30f);

        // 说明文字。
        Text hint = CreateText("Hint", panel.transform, "被禁用的词条会从奖励、事件、商店等卡池中过滤；只有全部词条都被禁用的程序才会消失，通用程序不受影响。", font, 24, TextAnchor.MiddleCenter);
        hint.color = new Color(0.85f, 0.88f, 0.95f, 1f);
        RectTransform hintRect = hint.rectTransform;
        hintRect.anchorMin = new Vector2(0.5f, 1f);
        hintRect.anchorMax = new Vector2(0.5f, 1f);
        hintRect.pivot = new Vector2(0.5f, 1f);
        hintRect.sizeDelta = new Vector2(1000f, 45f);
        hintRect.anchoredPosition = new Vector2(0f, -110f);

        // 创建控制器并挂上，然后逐个创建四个词条按钮。
        BanTagPopupController controller = root.AddComponent<BanTagPopupController>();

        float buttonWidth = 240f;
        float buttonHeight = 190f;
        float spacing = 28f;
        float totalWidth = buttonWidth * 4f + spacing * 3f;
        float startX = -totalWidth / 2f + buttonWidth / 2f;

        string[] displayNames = { "渗透 Exploit", "防火墙 Firewall", "多线程 MultiThread", "蠕虫 Worm" };
        string[] descriptions =
        {
            "算力爆发与单体输出",
            "算力防御与护盾",
            "带宽铺场与子线程",
            "带宽蠕虫与持续伤害"
        };

        for (int i = 0; i < AllTags.Length; i++)
        {
            int capturedIndex = i;
            Button button = CreateButton("TagButton" + i, panel.transform, "", font, buttonWidth, buttonHeight, TagButtonColor);
            RectTransform rect = button.GetComponent<RectTransform>();
            rect.anchorMin = new Vector2(0.5f, 0.5f);
            rect.anchorMax = new Vector2(0.5f, 0.5f);
            rect.pivot = new Vector2(0.5f, 0.5f);
            rect.anchoredPosition = new Vector2(startX + i * (buttonWidth + spacing), 20f);

            // 按钮内部文字：词条名 + 简短说明 + 选中提示。
            Text nameText = CreateText("Name", button.transform, displayNames[i], font, 26, TextAnchor.MiddleCenter);
            RectTransform nameRect = nameText.rectTransform;
            nameRect.anchorMin = new Vector2(0.5f, 1f);
            nameRect.anchorMax = new Vector2(0.5f, 1f);
            nameRect.pivot = new Vector2(0.5f, 1f);
            nameRect.sizeDelta = new Vector2(buttonWidth - 16f, 44f);
            nameRect.anchoredPosition = new Vector2(0f, -24f);
            nameText.color = Color.white;

            Text descText = CreateText("Desc", button.transform, descriptions[i], font, 20, TextAnchor.MiddleCenter);
            RectTransform descRect = descText.rectTransform;
            descRect.anchorMin = new Vector2(0.5f, 0.5f);
            descRect.anchorMax = new Vector2(0.5f, 0.5f);
            descRect.pivot = new Vector2(0.5f, 0.5f);
            descRect.sizeDelta = new Vector2(buttonWidth - 20f, 60f);
            descRect.anchoredPosition = new Vector2(0f, -12f);
            descText.color = new Color(0.85f, 0.9f, 0.95f, 1f);

            Text hintText = CreateText("SelectedHint", button.transform, "", font, 22, TextAnchor.MiddleCenter);
            RectTransform hintTextRect = hintText.rectTransform;
            hintTextRect.anchorMin = new Vector2(0.5f, 0f);
            hintTextRect.anchorMax = new Vector2(0.5f, 0f);
            hintTextRect.pivot = new Vector2(0.5f, 0f);
            hintTextRect.sizeDelta = new Vector2(buttonWidth - 16f, 36f);
            hintTextRect.anchoredPosition = new Vector2(0f, 14f);
            hintText.color = new Color(1f, 0.85f, 0.3f, 1f);

            button.onClick.AddListener(() => controller.OnTagClicked(capturedIndex));

            controller.tagButtons[i] = button;
            controller.tagButtonImages[i] = button.GetComponent<Image>();
            controller.tagButtonHints[i] = hintText;
        }

        // “不禁用词条”按钮：不 Ban 任何词条直接开始。
        Button noBan = CreateButton("NoBanButton", panel.transform, "不禁用，直接开始", font, 320f, 70f, CancelButtonColor);
        RectTransform noBanRect = noBan.GetComponent<RectTransform>();
        noBanRect.anchorMin = new Vector2(0.5f, 0f);
        noBanRect.anchorMax = new Vector2(0.5f, 0f);
        noBanRect.pivot = new Vector2(0.5f, 0f);
        noBanRect.anchoredPosition = new Vector2(-200f, 40f);
        noBan.onClick.AddListener(controller.OnNoBanClicked);
        controller.noBanButton = noBan;

        // “开始游戏”确认按钮：只有选了词条后才可点。
        Button confirm = CreateButton("ConfirmButton", panel.transform, "确认禁用并开始", font, 360f, 70f, ConfirmButtonColor);
        RectTransform confirmRect = confirm.GetComponent<RectTransform>();
        confirmRect.anchorMin = new Vector2(0.5f, 0f);
        confirmRect.anchorMax = new Vector2(0.5f, 0f);
        confirmRect.pivot = new Vector2(0.5f, 0f);
        confirmRect.anchoredPosition = new Vector2(200f, 40f);
        confirm.onClick.AddListener(controller.OnConfirmClicked);
        controller.confirmButton = confirm;

        controller.RefreshSelection();
        root.SetActive(false);
        return controller;
    }

    /// <summary>
    /// 点击某个词条卡：选中它（再点一次同一个保持选中），刷新高亮。
    /// </summary>
    void OnTagClicked(int index)
    {
        selectedIndex = index;
        RefreshSelection();
    }

    /// <summary>
    /// 点击“不禁用，直接开始”：直接以 (CardTag)(-1) 确认，不 Ban 任何词条。
    /// </summary>
    void OnNoBanClicked()
    {
        Action<CardTag> callback = onConfirmCallback;
        onConfirmCallback = null;
        gameObject.SetActive(false);
        if (callback != null)
        {
            callback((CardTag)(-1));
        }
    }

    /// <summary>
    /// 点击“确认禁用并开始”：没选词条时不响应。
    /// </summary>
    void OnConfirmClicked()
    {
        if (selectedIndex < 0 || selectedIndex >= AllTags.Length)
        {
            return;
        }
        Action<CardTag> callback = onConfirmCallback;
        onConfirmCallback = null;
        gameObject.SetActive(false);
        if (callback != null)
        {
            callback(AllTags[selectedIndex]);
        }
    }

    /// <summary>
    /// 根据 selectedIndex 刷新四个词条按钮的高亮、提示文字和确认按钮可点状态。
    /// </summary>
    void RefreshSelection()
    {
        for (int i = 0; i < tagButtons.Length; i++)
        {
            if (tagButtons[i] == null)
            {
                continue;
            }
            bool selected = i == selectedIndex;
            Color baseColor = selected ? TagSelectedColor : TagButtonColor;
            if (tagButtonImages[i] != null)
            {
                tagButtonImages[i].color = baseColor;
            }
            tagButtons[i].colors = BuildColorBlock(baseColor);
            if (tagButtonHints[i] != null)
            {
                tagButtonHints[i].text = selected ? "已选中" : "";
            }
        }
        if (confirmButton != null)
        {
            confirmButton.interactable = selectedIndex >= 0;
        }
    }

    /// <summary>创建 Legacy Text 子物体，字体统一走 GameFonts（SIMHEI）。</summary>
    static Text CreateText(string objectName, Transform parent, string content, Font font, int fontSize, TextAnchor alignment)
    {
        GameObject textObject = new GameObject(objectName, typeof(RectTransform));
        textObject.transform.SetParent(parent, false);
        Text text = textObject.AddComponent<Text>();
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

    /// <summary>创建一个深色按钮（Image + Button + 铺满的居中文字）。</summary>
    static Button CreateButton(string objectName, Transform parent, string label, Font font, float width, float height, Color baseColor)
    {
        GameObject buttonObject = new GameObject(objectName, typeof(RectTransform), typeof(Image), typeof(Button));
        buttonObject.transform.SetParent(parent, false);
        RectTransform rect = buttonObject.GetComponent<RectTransform>();
        rect.sizeDelta = new Vector2(width, height);

        Image image = buttonObject.GetComponent<Image>();
        image.color = baseColor;

        Button button = buttonObject.GetComponent<Button>();
        button.targetGraphic = image;
        button.colors = BuildColorBlock(baseColor);

        if (!string.IsNullOrEmpty(label))
        {
            Text text = CreateText("Text", buttonObject.transform, label, font, 28, TextAnchor.MiddleCenter);
            text.rectTransform.anchorMin = Vector2.zero;
            text.rectTransform.anchorMax = Vector2.one;
            text.rectTransform.offsetMin = new Vector2(10f, 4f);
            text.rectTransform.offsetMax = new Vector2(-10f, -4f);
        }
        return button;
    }

    /// <summary>根据基础色生成按钮颜色配置（悬停变亮、按下变暗）。</summary>
    static ColorBlock BuildColorBlock(Color baseColor)
    {
        ColorBlock colors = ColorBlock.defaultColorBlock;
        colors.normalColor = baseColor;
        colors.highlightedColor = Color.Lerp(baseColor, Color.white, 0.2f);
        colors.pressedColor = Color.Lerp(baseColor, Color.black, 0.2f);
        colors.selectedColor = baseColor;
        colors.disabledColor = new Color(0.28f, 0.3f, 0.34f, 1f);
        colors.colorMultiplier = 1f;
        colors.fadeDuration = 0.1f;
        return colors;
    }
}
