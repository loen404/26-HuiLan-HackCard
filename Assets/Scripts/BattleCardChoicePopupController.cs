// ============================================================================
// 文件名：BattleCardChoicePopupController.cs
// 所在目录：Assets/Scripts/
// 负责什么：战斗内的“从一组程序里选一张”弹窗（不依赖 GameManager，只显示调用方传进来的候选程序）。
//           第 12-5-2 小步用于两个效果：
//             - 【定向寻址】从待抽程序堆里选一张加入活动程序；
//             - 【常驻内存】从活动程序里选一张，使其本场战斗保留。
// 挂在哪里：不挂在场景里，第一次打开时由 Open 在指定 Canvas 下面动态生成，之后复用同一个物体。
// 和哪些脚本配合：BattleManager（效果结算时调用 Open，并在回调里真正搬牌/打保留标记）、
//                 CardTextBuilder（生成卡牌名字、费用和效果描述文字）、
//                 BattleUITest（通过 IsOpen 在弹窗打开时隐藏手牌悬停放大预览）。
// 界面结构（全部代码动态生成）：
//   BattleCardChoicePopup（整屏半透明遮罩，挡住底下所有点击）
//   └─ Box（居中深色面板 1100x860）
//       ├─ Title（标题）
//       ├─ Hint（提示文字）
//       ├─ ScrollView → Viewport → Content（3 列网格，每格 250x375，2:3 卡牌比例）
//       └─ CancelButton（取消按钮，默认隐藏，调用方只有允许取消时才显示）
// 字体规则：所有文字统一走 GameFonts.GetFont，保证是 SIMHEI。
// ============================================================================

using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// 战斗内通用的“选一张程序”弹窗。每格显示程序名字、费用和效果说明，点击某一格后把该 CardData 交给回调。
/// </summary>
public class BattleCardChoicePopupController : MonoBehaviour
{
    // 面板和按钮颜色，和 CardPickerPopupController、背包面板保持一致风格。
    private static readonly Color PanelColor = new Color(0.05f, 0.07f, 0.1f, 0.98f);
    private static readonly Color ButtonColor = new Color(0.12f, 0.2f, 0.28f, 1f);
    private static readonly Color CommonColor = new Color(0.92f, 0.92f, 0.92f, 1f);
    private static readonly Color RareColor = new Color(0.22f, 0.5f, 0.9f, 1f);
    private static readonly Color LegendaryColor = new Color(0.95f, 0.78f, 0.25f, 1f);

    // 卡牌格尺寸：按卡牌底板 512x768 的 2:3 比例缩到 250x375，和选牌弹窗保持一致。
    private const float CardCellWidth = 250f;
    private const float CardCellHeight = 375f;
    private const float CardCellSpacing = 16f;

    // 当前场景里已经创建出来的弹窗实例。复用同一个物体，避免每次打开都新建一堆物体。
    // 场景切换后旧物体会被销毁，OnDestroy 里把它清空，下次在新场景里重新创建。
    private static BattleCardChoicePopupController currentInstance;

    // 玩家选中后要执行的回调，参数是选中的那张程序数据。
    private Action<CardData> onPickedCallback;

    // 取消时的回调，可以为空。
    private Action onCancelledCallback;

    // 本次打开时传入的候选程序列表（按传入顺序生成卡片，点击第 i 行就拿第 i 个）。
    private List<CardData> candidateCards = new List<CardData>();

    // 列表区域的父物体（ScrollView 里的 Content）、滚动组件、标题、提示、取消按钮。
    private Transform contentParent;
    private ScrollRect scrollRect;
    private Text titleText;
    private Text hintText;
    private Button cancelButton;

    /// <summary>只读属性：返回“取消”按钮，供测试检查它是否显示。</summary>
    public Button CancelButton
    {
        get { return cancelButton; }
    }

    /// <summary>
    /// 只读属性：当前是否有选择弹窗正开着。
    /// 调用时机：BattleUITest 刷新手牌悬停预览时用它判断是否要暂时藏起预览，避免预览压在弹窗上。
    /// </summary>
    public static bool IsOpen
    {
        get { return currentInstance != null && currentInstance.gameObject.activeInHierarchy; }
    }

    /// <summary>
    /// 打开弹窗，让玩家从候选列表里选一张程序。
    /// 调用时机：BattleManager 结算【定向寻址】【常驻内存】效果时调用。
    /// 参数 canvas：弹窗挂在哪个 Canvas 下；font：中文字体，可为 null（走 GameFonts 兜底）；
    /// 参数 title：标题；参数 hint：提示文字（可为空）；参数 candidates：可选程序列表；
    /// 参数 onPicked：选中后的回调；参数 onCancelled：取消时的回调（可为 null）；
    /// 参数 allowCancel：是否显示取消按钮，默认 false（必须选一张）。
    /// 没有返回值。副作用：可能新建整套弹窗物体；重建候选卡片；把弹窗放到 Canvas 最上层。
    /// </summary>
    public static void Open(Canvas canvas, Font font, string title, string hint, List<CardData> candidates,
        Action<CardData> onPicked, Action onCancelled = null, bool allowCancel = false)
    {
        if (canvas == null)
        {
            Debug.LogError("战斗选牌弹窗需要 Canvas 才能显示，但传入的 Canvas 为空。");
            return;
        }

        if (currentInstance == null)
        {
            currentInstance = Create(canvas.transform, font);
        }

        currentInstance.titleText.text = string.IsNullOrEmpty(title) ? "选择一张程序" : title;
        currentInstance.hintText.text = string.IsNullOrEmpty(hint) ? "" : hint;
        currentInstance.hintText.gameObject.SetActive(!string.IsNullOrEmpty(hint));
        currentInstance.onPickedCallback = onPicked;
        currentInstance.onCancelledCallback = onCancelled;

        // 复制一份候选列表，防止调用方之后改动原列表影响弹窗。
        currentInstance.candidateCards = new List<CardData>();
        if (candidates != null)
        {
            foreach (CardData card in candidates)
            {
                if (card != null)
                {
                    currentInstance.candidateCards.Add(card);
                }
            }
        }

        if (currentInstance.cancelButton != null)
        {
            currentInstance.cancelButton.gameObject.SetActive(allowCancel);
        }

        currentInstance.RefreshList();
        currentInstance.gameObject.SetActive(true);
        if (currentInstance.scrollRect != null)
        {
            currentInstance.scrollRect.verticalNormalizedPosition = 1f;
        }
        currentInstance.transform.SetAsLastSibling();
    }

    /// <summary>
    /// 关闭弹窗且不触发任何回调。供外部（例如场景切换、测试清理）强制关闭用。
    /// 调用时机：调用方需要主动关掉弹窗时调用。
    /// 没有参数，也没有返回值。副作用：清空两个回调并隐藏弹窗。
    /// </summary>
    public static void Close()
    {
        if (currentInstance != null)
        {
            currentInstance.onPickedCallback = null;
            currentInstance.onCancelledCallback = null;
            currentInstance.gameObject.SetActive(false);
        }
    }

    /// <summary>
    /// 动态搭出整个弹窗界面结构（只做一次）。
    /// 参数 parent：挂在哪个 Transform 下（Canvas 的 Transform）；参数 font：字体，可为 null。
    /// 返回值：新建好的控制器组件。副作用：在 parent 下新增遮罩、面板、标题、提示、滚动列表和取消按钮，并绑定取消按钮。
    /// </summary>
    static BattleCardChoicePopupController Create(Transform parent, Font font)
    {
        // 整屏半透明遮罩：raycastTarget 默认开启，挡住底下的点击，防止弹窗开着还能点到生命按钮或手牌。
        GameObject root = new GameObject("BattleCardChoicePopup", typeof(RectTransform), typeof(Image));
        root.transform.SetParent(parent, false);
        RectTransform rootRect = root.GetComponent<RectTransform>();
        StretchFull(rootRect);
        root.GetComponent<Image>().color = new Color(0f, 0f, 0f, 0.7f);

        // 居中面板 1100x860，参考分辨率 1920x1080 下四周仍留足空间。
        GameObject box = new GameObject("Box", typeof(RectTransform), typeof(Image));
        box.transform.SetParent(root.transform, false);
        RectTransform boxRect = box.GetComponent<RectTransform>();
        boxRect.anchorMin = new Vector2(0.5f, 0.5f);
        boxRect.anchorMax = new Vector2(0.5f, 0.5f);
        boxRect.pivot = new Vector2(0.5f, 0.5f);
        boxRect.sizeDelta = new Vector2(1100f, 860f);
        boxRect.anchoredPosition = Vector2.zero;
        box.GetComponent<Image>().color = PanelColor;

        // 标题：面板顶部居中。
        Text title = CreateText("Title", box.transform, "选择一张程序", font, 42, TextAnchor.MiddleCenter);
        RectTransform titleRect = title.rectTransform;
        titleRect.anchorMin = new Vector2(0.5f, 1f);
        titleRect.anchorMax = new Vector2(0.5f, 1f);
        titleRect.pivot = new Vector2(0.5f, 1f);
        titleRect.sizeDelta = new Vector2(900f, 64f);
        titleRect.anchoredPosition = new Vector2(0f, -24f);
        title.color = new Color(0.95f, 0.85f, 0.2f, 1f);

        // 提示文字：标题下面一行。
        Text hint = CreateText("Hint", box.transform, "", font, 26, TextAnchor.MiddleCenter);
        RectTransform hintRect = hint.rectTransform;
        hintRect.anchorMin = new Vector2(0.5f, 1f);
        hintRect.anchorMax = new Vector2(0.5f, 1f);
        hintRect.pivot = new Vector2(0.5f, 1f);
        hintRect.sizeDelta = new Vector2(940f, 44f);
        hintRect.anchoredPosition = new Vector2(0f, -96f);
        hint.color = new Color(0.78f, 0.82f, 0.9f, 1f);

        // 滚动区域：提示下方到面板底部，左右各留 40，底部留 110 给取消按钮。
        GameObject scrollObject = new GameObject("ScrollView", typeof(RectTransform), typeof(ScrollRect));
        scrollObject.transform.SetParent(box.transform, false);
        RectTransform scrollRectTransform = scrollObject.GetComponent<RectTransform>();
        scrollRectTransform.anchorMin = Vector2.zero;
        scrollRectTransform.anchorMax = Vector2.one;
        scrollRectTransform.pivot = new Vector2(0.5f, 0.5f);
        scrollRectTransform.offsetMin = new Vector2(40f, 110f);
        scrollRectTransform.offsetMax = new Vector2(-40f, -150f);

        // Viewport：RectMask2D 裁掉滚出窗口的行；全透明 Image 并开启 raycastTarget，保证滚轮在空白处也能滚动。
        GameObject viewport = new GameObject("Viewport", typeof(RectTransform), typeof(RectMask2D), typeof(Image));
        viewport.transform.SetParent(scrollObject.transform, false);
        RectTransform viewportRect = viewport.GetComponent<RectTransform>();
        StretchFull(viewportRect);
        Image viewportImage = viewport.GetComponent<Image>();
        viewportImage.color = new Color(0f, 0f, 0f, 0f);
        viewportImage.raycastTarget = true;

        // Content：卡牌按网格排（一行 3 张 250x375 的卡牌按钮），高度由 ContentSizeFitter 自动撑开。
        GameObject content = new GameObject("Content", typeof(RectTransform), typeof(GridLayoutGroup), typeof(ContentSizeFitter));
        content.transform.SetParent(viewport.transform, false);
        RectTransform contentRect = content.GetComponent<RectTransform>();
        contentRect.anchorMin = new Vector2(0f, 1f);
        contentRect.anchorMax = new Vector2(1f, 1f);
        contentRect.pivot = new Vector2(0.5f, 1f);
        contentRect.anchoredPosition = Vector2.zero;
        contentRect.sizeDelta = new Vector2(0f, 0f);

        GridLayoutGroup grid = content.GetComponent<GridLayoutGroup>();
        grid.padding = new RectOffset(10, 10, 10, 10);
        grid.spacing = new Vector2(CardCellSpacing, CardCellSpacing);
        grid.cellSize = new Vector2(CardCellWidth, CardCellHeight);
        grid.constraint = GridLayoutGroup.Constraint.FixedColumnCount;
        grid.constraintCount = 3;
        grid.childAlignment = TextAnchor.UpperCenter;

        ContentSizeFitter fitter = content.GetComponent<ContentSizeFitter>();
        fitter.verticalFit = ContentSizeFitter.FitMode.PreferredSize;
        fitter.horizontalFit = ContentSizeFitter.FitMode.Unconstrained;

        ScrollRect scroll = scrollObject.GetComponent<ScrollRect>();
        scroll.viewport = viewportRect;
        scroll.content = contentRect;
        scroll.horizontal = false;
        scroll.vertical = true;
        scroll.movementType = ScrollRect.MovementType.Clamped;
        scroll.scrollSensitivity = 30f;

        // 取消按钮：面板底部居中（默认隐藏，由 Open 按 allowCancel 决定是否显示）。
        Button cancel = CreateButton("CancelButton", box.transform, "取消", font, 300f, 64f);
        RectTransform cancelRect = cancel.GetComponent<RectTransform>();
        cancelRect.anchorMin = new Vector2(0.5f, 0f);
        cancelRect.anchorMax = new Vector2(0.5f, 0f);
        cancelRect.pivot = new Vector2(0.5f, 0f);
        cancelRect.anchoredPosition = new Vector2(0f, 30f);

        BattleCardChoicePopupController controller = root.AddComponent<BattleCardChoicePopupController>();
        controller.contentParent = content.transform;
        controller.scrollRect = scroll;
        controller.titleText = title;
        controller.hintText = hint;
        controller.cancelButton = cancel;
        cancel.onClick.AddListener(controller.OnCancelClicked);
        return controller;
    }

    /// <summary>
    /// 按本次候选列表重新生成卡片。
    /// 调用时机：每次 Open 时调用。
    /// 没有参数，也没有返回值。副作用：销毁 contentParent 下旧的子物体，再按候选顺序生成新的 PickRow 卡片按钮。
    /// </summary>
    void RefreshList()
    {
        if (contentParent == null)
        {
            return;
        }

        for (int childIndex = contentParent.childCount - 1; childIndex >= 0; childIndex--)
        {
            GameObject oldChild = contentParent.GetChild(childIndex).gameObject;
            oldChild.SetActive(false);
            Destroy(oldChild);
        }

        if (candidateCards == null || candidateCards.Count == 0)
        {
            CreateInfoRow("没有可选的程序。");
            return;
        }

        for (int i = 0; i < candidateCards.Count; i++)
        {
            CreatePickableRow(candidateCards[i]);
        }
    }

    /// <summary>
    /// 生成一张可点击的候选程序卡片：大小 250x375（2:3），背景按品质上色，文字写名字、费用和效果说明。
    /// 调用时机：RefreshList 对每个候选程序调用一次。
    /// 参数 card：候选程序数据。没有返回值。副作用：在 contentParent 下新增一个带 Button 的卡牌物体并绑定点击事件。
    /// </summary>
    void CreatePickableRow(CardData card)
    {
        // 透明底卡格（接收点击），卡面由 CardFaceBuilder 画在子物体 CardFace 里。
        GameObject row = new GameObject("PickRow", typeof(RectTransform), typeof(Image), typeof(Button));
        row.transform.SetParent(contentParent, false);
        Image rowImage = row.GetComponent<Image>();
        rowImage.color = new Color(1f, 1f, 1f, 0f);

        Button button = row.GetComponent<Button>();
        button.targetGraphic = rowImage;
        ColorBlock colors = ColorBlock.defaultColorBlock;
        colors.normalColor = Color.white;
        colors.highlightedColor = new Color(0.86f, 0.9f, 1f, 1f);
        colors.pressedColor = new Color(0.72f, 0.76f, 0.86f, 1f);
        colors.selectedColor = Color.white;
        colors.disabledColor = new Color(0.6f, 0.6f, 0.65f, 1f);
        colors.colorMultiplier = 1f;
        colors.fadeDuration = 0.1f;
        button.colors = colors;

        CardFaceBuilder.BuildCardFace(row.transform, card, CardCellWidth, CardCellHeight, GetFont(), true, null, null, null);

        // 记住这张程序：点击时把它交给打开弹窗的人处理。
        CardData pickedCard = card;
        button.onClick.AddListener(() => OnRowClicked(pickedCard));
    }

    /// <summary>
    /// 生成一行纯提示文字（候选为空时用）。
    /// 调用时机：RefreshList 里候选列表为空时调用。
    /// 参数 text：提示内容。没有返回值。副作用：在 contentParent 下新增一行文字。
    /// </summary>
    void CreateInfoRow(string text)
    {
        Text infoText = CreateText("InfoText", contentParent, text, GetFont(), 26, TextAnchor.MiddleCenter);
        infoText.color = new Color(0.75f, 0.78f, 0.85f, 1f);
        RectTransform rect = infoText.rectTransform;
        if (rect != null)
        {
            rect.sizeDelta = new Vector2(0f, 60f);
        }
    }

    /// <summary>
    /// 玩家点了一张候选程序。
    /// 调用时机：候选卡片按钮被点击时调用。
    /// 参数 card：被选中的程序。没有返回值。
    /// 副作用：先取出回调并清空，隐藏弹窗，再把程序交给调用方（先关弹窗再回调，避免回调里再做别的事情时层级打架）。
    /// </summary>
    void OnRowClicked(CardData card)
    {
        Action<CardData> callback = onPickedCallback;
        onPickedCallback = null;
        onCancelledCallback = null;

        gameObject.SetActive(false);

        if (callback != null)
        {
            callback(card);
        }
    }

    /// <summary>
    /// 玩家点了“取消”。
    /// 调用时机：取消按钮被点击时调用（只有 allowCancel 为 true 时才可能点到）。
    /// 没有参数，也没有返回值。副作用：取取消回调、清空两个回调、隐藏弹窗，再执行取消回调。
    /// </summary>
    void OnCancelClicked()
    {
        Action cancelCallback = onCancelledCallback;
        onPickedCallback = null;
        onCancelledCallback = null;

        gameObject.SetActive(false);

        if (cancelCallback != null)
        {
            cancelCallback();
        }
    }

    /// <summary>
    /// 物体销毁时清空静态实例引用，避免下次打开拿到已销毁对象。
    /// 调用时机：场景切换或物体被销毁时，Unity 自动调用。
    /// </summary>
    void OnDestroy()
    {
        if (currentInstance == this)
        {
            currentInstance = null;
        }
    }

    /// <summary>
    /// 根据程序品质返回卡片背景颜色。
    /// 参数 rarity：程序品质。返回值：低级偏白、中级偏蓝、高级偏金。
    /// </summary>
    Color GetRarityColor(CardRarity rarity)
    {
        switch (rarity)
        {
            case CardRarity.Rare:
                return RareColor;
            case CardRarity.Legendary:
                return LegendaryColor;
            default:
                return CommonColor;
        }
    }

    /// <summary>
    /// 取面板统一字体：从面板里任意一个文字上取回，再走 GameFonts 确保是 SIMHEI。
    /// 调用时机：Create 以及生成行文字时调用。
    /// </summary>
    Font GetFont()
    {
        Text anyText = GetComponentInChildren<Text>(true);
        return GameFonts.GetFont(anyText != null ? anyText.font : null);
    }

    /// <summary>
    /// 创建一个 Legacy Text 子物体，设好字体、字号、对齐和溢出方式。
    /// 参数 objectName：物体名字；parent：挂载父物体；content：文字内容；font：字体（可为 null）；fontSize：字号；alignment：对齐方式。
    /// 返回值：生成好的 Text。raycastTarget 设为 false，文字不挡鼠标。
    /// </summary>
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

    /// <summary>
    /// 创建一个深色按钮：根物体带 Image 和 Button，子物体是铺满按钮的居中文字。
    /// 参数 objectName：物体名字；parent：挂载父物体；label：按钮文字；font：字体（可为 null）；width、height：尺寸。
    /// 返回值：生成好的 Button。为什么颜色同时写进 Image 和 Button.colors：Button 会用 ColorBlock 覆盖 Image 颜色。
    /// </summary>
    static Button CreateButton(string objectName, Transform parent, string label, Font font, float width, float height)
    {
        GameObject buttonObject = new GameObject(objectName, typeof(RectTransform), typeof(Image), typeof(Button));
        buttonObject.transform.SetParent(parent, false);

        RectTransform rect = buttonObject.GetComponent<RectTransform>();
        rect.anchorMin = new Vector2(0.5f, 0.5f);
        rect.anchorMax = new Vector2(0.5f, 0.5f);
        rect.pivot = new Vector2(0.5f, 0.5f);
        rect.sizeDelta = new Vector2(width, height);

        Image image = buttonObject.GetComponent<Image>();
        image.color = ButtonColor;

        Button button = buttonObject.GetComponent<Button>();
        button.targetGraphic = image;
        ColorBlock colors = ColorBlock.defaultColorBlock;
        colors.normalColor = ButtonColor;
        colors.highlightedColor = Color.Lerp(ButtonColor, Color.white, 0.2f);
        colors.pressedColor = Color.Lerp(ButtonColor, Color.black, 0.2f);
        colors.selectedColor = ButtonColor;
        colors.disabledColor = ButtonColor;
        colors.colorMultiplier = 1f;
        colors.fadeDuration = 0.1f;
        button.colors = colors;

        Text text = CreateText("Text", buttonObject.transform, label, font, 28, TextAnchor.MiddleCenter);
        StretchFull(text.rectTransform);
        return button;
    }

    /// <summary>
    /// 让 RectTransform 铺满父物体，四边不留空隙。
    /// 调用时机：创建遮罩、Viewport、行文字、按钮文字时调用。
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
