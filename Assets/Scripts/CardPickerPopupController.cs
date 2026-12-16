using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// 程序库选牌弹窗（通用）。给“指定移除 / 指定变化 / 指定复制 / 指定交出”这类需要玩家自己从程序库里挑一张程序的效果使用。
/// 以后商店里的“移除程序”服务也复用它，所以这个弹窗不依赖当前是哪个场景：
/// 调用时传入当前场景的 Canvas、字体，以及选中一张程序之后的回调，谁打开它、选完后由谁处理结果。
///
/// 界面（全部由代码动态生成，不挂在场景里）：
///   根物体 CardPickerPopup（整屏半透明遮罩，挡住底下的点击）
///   └─ Box（居中深色面板）
///       ├─ Title（标题，例如“选择要移除的程序”）
///       ├─ Hint（一行说明文字，可以没有）
///       ├─ ScrollView（可滚动列表：程序库里的每张程序一行，按名字合并同名并显示数量，背景色按品质区分，写清消耗和效果）
///       └─ CancelButton（“取消”按钮，点了不选，弹窗关闭，回调不会被调用）
///
/// 和哪些脚本配合：GameManager（读取 Deck 程序库列表，本弹窗只读不改，真正删/改由调用方的回调负责），
/// CardData（读取程序名字、品质、消耗、效果），
/// 事件系统（第 9-E 步：指定移除 / 指定复制 / 指定交出 / 指定变化）和商店（第 10 步：移除程序服务）。
/// 字体规则：所有文字统一走 GameFonts.GetFont，保证是 SIMHEI。
/// </summary>
public class CardPickerPopupController : MonoBehaviour
{
    // 面板、按钮、品质颜色，和背包面板、设置弹窗保持一致，让玩家觉得是同一套界面。
    private static readonly Color PanelColor = new Color(0.05f, 0.07f, 0.1f, 0.98f);
    private static readonly Color ButtonColor = new Color(0.12f, 0.2f, 0.28f, 1f);
    private static readonly Color CommonColor = new Color(0.92f, 0.92f, 0.92f, 1f);
    private static readonly Color RareColor = new Color(0.22f, 0.5f, 0.9f, 1f);
    private static readonly Color LegendaryColor = new Color(0.95f, 0.78f, 0.25f, 1f);

    // 列表里每张卡牌按钮的占位尺寸：按卡牌底板 512x768 的 2:3 比例缩放为 250x375。
    // 以后导入卡牌图片时，网格单元保持这个 2:3 尺寸即可套图，不用再改布局。
    private const float CardCellWidth = 250f;
    private const float CardCellHeight = 375f;
    private const float CardCellSpacing = 16f;

    // 当前场景里已经创建出来的弹窗实例。复用同一个物体，避免每次打开都新建一堆物体。
    // 场景切换后旧物体会被销毁，OnDestroy 里把它清空，下次在新场景里重新创建。
    private static CardPickerPopupController currentInstance;

    // 选中一张程序后要执行的回调。由调用方传入，参数是被选中的那张程序。
    // 为什么用 Action<CardData>：弹窗只负责“让玩家选一张”，选完干什么（移除/复制/变化/交出）完全由调用方决定，
    // 这样商店、事件、未来任何地方都能用同一个弹窗，不用给弹窗加一堆模式分支。
    private Action<CardData> onPickedCallback;

    // 取消时的回调，可以为空。调用方想在被取消时做点事（例如恢复界面）时可以传。
    private Action onCancelledCallback;

    // 列表区域的父物体（ScrollView 里的 Content）。
    private Transform contentParent;

    // 列表的滚动组件，每次打开时滚回顶部。
    private ScrollRect scrollRect;

    // 标题文字和提示文字。
    private Text titleText;
    private Text hintText;

    // “取消”按钮。事件里不允许取消时会隐藏它。
    private Button cancelButton;

    /// <summary>
    /// 只读属性：返回选牌弹窗的“取消”按钮，供测试检查它是否可见。
    /// </summary>
    public Button CancelButton
    {
        get { return cancelButton; }
    }

    // 是否已经创建好界面结构（界面只搭一次，之后只换标题、提示和列表内容）。
    private bool built = false;

    /// <summary>
    /// 打开选牌弹窗，让玩家从程序库里选一张程序。
    /// 调用时机：事件里选了“指定移除 / 指定复制 / 指定交出 / 指定变化”的选项时（第 9-E 步），
    /// 或者第 10 步商店里买“移除程序”服务时，由调用方调用。
    /// 参数 canvas：弹窗挂在哪个 Canvas 下（当前场景的画布）。
    /// 参数 font：中文字体，可以为 null（会走 GameFonts 兜底）。
    /// 参数 title：标题，例如“选择要移除的程序”。
    /// 参数 hint：标题下面的一行说明，可以是空字符串。
    /// 参数 onPicked：玩家选中一张程序后执行的回调，参数是被选中的程序。
    /// 参数 onCancelled：玩家点取消时执行的回调，可以为 null。
    /// 参数 allowCancel：是否显示“取消”按钮并允许取消。默认 true；事件里“指定移除/指定复制”传 false，
    /// 表示选了这个选项就必须选一张程序完成操作，不能反悔退出。
    /// 没有返回值。副作用：可能新建整套弹窗物体；刷新列表；把弹窗放到 Canvas 最上层，盖住顶栏和商店等其他界面。
    /// 为什么要放到最上层：商店本身是弹窗，商店里再开选牌弹窗时，选牌弹窗必须盖在商店上面。
    /// 为什么程序库为空时也允许打开：显示“程序库是空的”提示，并把列表留空，玩家只能点取消；
    /// 调用方也可以在打开前自己检查并禁用选项，双重保险。
    /// </summary>
    public static void Open(Canvas canvas, Font font, string title, string hint, Action<CardData> onPicked, Action onCancelled = null, bool allowCancel = true)
    {
        if (canvas == null)
        {
            Debug.LogError("选牌弹窗需要 Canvas 才能显示，但传入的 Canvas 为空。");
            return;
        }

        // 旧实例被销毁或场景切换后要重新创建。
        if (currentInstance == null)
        {
            currentInstance = Create(canvas.transform, font);
        }

        currentInstance.titleText.text = string.IsNullOrEmpty(title) ? "选择一张程序" : title;
        currentInstance.hintText.text = string.IsNullOrEmpty(hint) ? "" : hint;
        currentInstance.hintText.gameObject.SetActive(!string.IsNullOrEmpty(hint));
        currentInstance.onPickedCallback = onPicked;
        currentInstance.onCancelledCallback = onCancelled;
        // 不允许取消时隐藏取消按钮，玩家只能选一张程序。
        if (currentInstance.cancelButton != null)
        {
            currentInstance.cancelButton.gameObject.SetActive(allowCancel);
        }

        currentInstance.RefreshList();
        currentInstance.gameObject.SetActive(true);
        // 滚动列表回到最上面。
        if (currentInstance.scrollRect != null)
        {
            currentInstance.scrollRect.verticalNormalizedPosition = 1f;
        }
        // 放到 Canvas 最上层，盖住顶栏、商店等所有别的界面。
        currentInstance.transform.SetAsLastSibling();
    }

    /// <summary>
    /// 关闭选牌弹窗，不触发任何回调。供外部（例如场景切换前）强制关闭用。
    /// 调用时机：调用方需要主动关掉弹窗时调用；玩家点取消也会走这里（但会先触发取消回调）。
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
    /// 动态搭出整个选牌弹窗界面结构（只做一次）。
    /// 参数 parent：挂在哪个 Transform 下（Canvas 的 Transform）。参数 font：字体，可以为 null。
    /// 返回值：新建好的 CardPickerPopupController。
    /// 副作用：在 parent 下新增遮罩、面板、标题、提示、滚动列表和取消按钮，并绑定取消按钮点击事件。
    /// 界面层级：CardPickerPopup（遮罩）→ Box（面板）→ Title / Hint / ScrollView / CancelButton。
    /// </summary>
    static CardPickerPopupController Create(Transform parent, Font font)
    {
        // 整屏半透明遮罩：raycastTarget 默认开启，挡住后面的点击，防止弹窗开着还能点到底下的按钮。
        GameObject root = new GameObject("CardPickerPopup", typeof(RectTransform), typeof(Image));
        root.transform.SetParent(parent, false);
        RectTransform rootRect = root.GetComponent<RectTransform>();
        StretchFull(rootRect);
        root.GetComponent<Image>().color = new Color(0f, 0f, 0f, 0.7f);

        // 居中面板 1100x860，能完整装下一整排 375 高的卡牌按钮，参考分辨率 1920x1080 下四周仍留足空间。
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

        // 提示文字：标题下面一行，说明这次选牌是干什么的（没有提示时由 Open 隐藏）。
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
        grid.childAlignment = TextAnchor.UpperCenter; // 一行不满 3 张时整体居中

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

        // 取消按钮：面板底部居中，点了不选任何程序，触发取消回调并关闭弹窗。
        Button cancelButton = CreateButton("CancelButton", box.transform, "取消", font, 300f, 64f);
        RectTransform cancelRect = cancelButton.GetComponent<RectTransform>();
        cancelRect.anchorMin = new Vector2(0.5f, 0f);
        cancelRect.anchorMax = new Vector2(0.5f, 0f);
        cancelRect.pivot = new Vector2(0.5f, 0f);
        cancelRect.anchoredPosition = new Vector2(0f, 30f);

        CardPickerPopupController controller = root.AddComponent<CardPickerPopupController>();
        controller.contentParent = content.transform;
        controller.scrollRect = scroll;
        controller.titleText = title;
        controller.hintText = hint;
        controller.cancelButton = cancelButton;
        cancelButton.onClick.AddListener(controller.OnCancelClicked);
        controller.built = true;
        return controller;
    }

    /// <summary>
    /// 按 GameManager 当前程序库重新生成可选项列表。
    /// 调用时机：每次 Open 打开弹窗前调用。
    /// 没有参数，也没有返回值。副作用：销毁 contentParent 下的旧行，按程序库内容生成新行。
    /// 为什么按名字合并同名程序：开局就有好几张同名基础程序，合并成一行显示数量，列表才不会太长；
    /// 玩家点这一行时，回调拿到的是这一种程序（同名程序在效果上完全一样，移除/复制/变化时用哪一张都一样）。
    /// </summary>
    void RefreshList()
    {
        if (contentParent == null)
        {
            return;
        }

        // 先销毁旧行：先隐藏再销毁，让布局组立刻忽略它们。
        for (int childIndex = contentParent.childCount - 1; childIndex >= 0; childIndex--)
        {
            GameObject oldChild = contentParent.GetChild(childIndex).gameObject;
            oldChild.SetActive(false);
            Destroy(oldChild);
        }

        if (GameManager.Instance == null)
        {
            CreateInfoRow("当前场景没有程序库数据。");
            return;
        }

        List<CardData> deck = GameManager.Instance.Deck;
        if (deck == null || deck.Count == 0)
        {
            CreateInfoRow("程序库是空的。");
            return;
        }

        // 合并同名程序：名字相同的只生成一行，并记录数量。
        List<CardData> mergedCards = new List<CardData>();
        List<int> mergedCounts = new List<int>();
        foreach (CardData card in deck)
        {
            if (card == null)
            {
                continue;
            }

            string key = GetCardDisplayName(card);
            int foundIndex = -1;
            for (int i = 0; i < mergedCards.Count; i++)
            {
                if (GetCardDisplayName(mergedCards[i]) == key)
                {
                    foundIndex = i;
                    break;
                }
            }

            if (foundIndex >= 0)
            {
                mergedCounts[foundIndex]++;
            }
            else
            {
                mergedCards.Add(card);
                mergedCounts.Add(1);
            }
        }

        for (int i = 0; i < mergedCards.Count; i++)
        {
            CreatePickableRow(mergedCards[i], mergedCounts[i]);
        }
    }

    /// <summary>
    /// 生成一张可以点击的卡牌选项：大小按卡牌底板 512x768 的 2:3 比例缩到 250x375，背景按品质上色，
    /// 文字写名字、数量、消耗和效果，点击后把这张程序交给回调。
    /// 调用时机：RefreshList 对每种程序调用一次。
    /// 参数 card：这种程序的数据；参数 count：同名程序的数量。
    /// 没有返回值。副作用：在 contentParent 下新增一个带 Button 的卡牌物体，并绑定点击事件。
    /// 为什么不再手动 SetRowHeight：网格由 GridLayoutGroup 统一控制 cellSize（CardCellWidth x CardCellHeight），
    /// 每一格都是 2:3 的卡牌比例，以后换成图片只要把背景 Image 换成卡牌底板图即可。
    /// </summary>
    void CreatePickableRow(CardData card, int count)
    {
        Color qualityColor = GetRarityColor(card.rarity);

        // 卡牌根物体：Image 用品质色，Button 用同一个 Image 当目标图形，这样整张卡都可以点。
        GameObject row = new GameObject("PickRow", typeof(RectTransform), typeof(Image), typeof(Button));
        row.transform.SetParent(contentParent, false);
        Image rowImage = row.GetComponent<Image>();
        rowImage.color = qualityColor;

        // 品质色偏亮的背景（白、金）用深色字，蓝背景用白字。
        Color textColor = card.rarity == CardRarity.Rare ? Color.white : new Color(0.08f, 0.08f, 0.1f, 1f);

        Button button = row.GetComponent<Button>();
        button.targetGraphic = rowImage;
        ColorBlock colors = ColorBlock.defaultColorBlock;
        colors.normalColor = qualityColor;
        colors.highlightedColor = Color.Lerp(qualityColor, Color.white, 0.25f);
        colors.pressedColor = Color.Lerp(qualityColor, Color.black, 0.2f);
        colors.selectedColor = qualityColor;
        colors.disabledColor = qualityColor;
        colors.colorMultiplier = 1f;
        colors.fadeDuration = 0.1f;
        button.colors = colors;

        // 卡牌里显示三行信息：名字+数量、消耗、效果描述（竖版卡面从上往下排，字号适当放大方便阅读）。
        string nameLine = GetCardDisplayName(card) + " ×" + count;
        string costLine = BuildCardCostText(card);
        string effectLine = BuildCardEffectText(card);

        Text text = CreateText("Text", row.transform, nameLine + "\n" + costLine + "\n\n" + effectLine, GetFont(), 22, TextAnchor.MiddleCenter);
        text.color = textColor;
        RectTransform textRect = text.rectTransform;
        StretchFull(textRect);
        textRect.offsetMin = new Vector2(16f, 16f);
        textRect.offsetMax = new Vector2(-16f, -16f);

        // 记住这张程序：点击时把它交给打开弹窗的人处理。
        CardData pickedCard = card;
        button.onClick.AddListener(() => OnRowClicked(pickedCard));
    }

    /// <summary>
    /// 生成一行纯提示文字，例如“程序库是空的。”。
    /// 调用时机：RefreshList 里程序库为空或没有 GameManager 时调用。
    /// 参数 text：提示内容。没有返回值。副作用：在 contentParent 下新增一行文字。
    /// </summary>
    void CreateInfoRow(string text)
    {
        Text infoText = CreateText("InfoText", contentParent, text, GetFont(), 26, TextAnchor.MiddleCenter);
        infoText.color = new Color(0.75f, 0.78f, 0.85f, 1f);
        SetRowHeight(infoText.gameObject, 60f);
    }

    /// <summary>
    /// 玩家点了一行程序。
    /// 调用时机：程序行按钮被点击时由按钮事件调用。
    /// 参数 card：被点中的程序。没有返回值。
    /// 副作用：先取出回调并清空（防止回调里再次触发重复选择），隐藏弹窗，再执行回调把程序交给调用方。
    /// 为什么先关弹窗再回调：调用方可能在回调里打开别的界面（例如移除后的结果说明），先关掉弹窗避免层级打架。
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
    /// 调用时机：取消按钮被点击时由按钮事件调用。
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
    /// 取程序显示用名字：优先用 cardName，空的话退回资产名，避免列表出现空白名字。
    /// 参数 card：程序数据。返回值：显示和合并用的名字。
    /// </summary>
    string GetCardDisplayName(CardData card)
    {
        if (card == null)
        {
            return "";
        }
        return string.IsNullOrEmpty(card.cardName) ? card.name : card.cardName;
    }

    /// <summary>
    /// 把程序的算力/带宽消耗拼成一行文字。
    /// 参数 card：要显示消耗的程序。返回值：例如“算力 1”“算力 1 / 带宽 1”“无消耗”。
    /// </summary>
    string BuildCardCostText(CardData card)
    {
        List<string> parts = new List<string>();
        if (card.computeCost > 0)
        {
            parts.Add("算力 " + card.computeCost);
        }
        if (card.bandwidthCost > 0)
        {
            parts.Add("带宽 " + card.bandwidthCost);
        }
        if (parts.Count == 0)
        {
            return "无消耗";
        }
        return string.Join(" / ", parts);
    }

    /// <summary>
    /// 拼出程序的效果描述文字：优先用 description，空的时候按 effects 自动拼一句兜底。
    /// 参数 card：要显示效果的程序。返回值：效果说明文字。
    /// </summary>
    string BuildCardEffectText(CardData card)
    {
        if (!string.IsNullOrEmpty(card.description))
        {
            return card.description;
        }

        if (card.effects == null || card.effects.Count == 0)
        {
            return "暂无效果说明";
        }

        List<string> parts = new List<string>();
        foreach (CardEffect effect in card.effects)
        {
            switch (effect.effectType)
            {
                case CardEffectType.Damage:
                    parts.Add("造成 " + effect.amount + " 点伤害");
                    break;
                case CardEffectType.Shield:
                    parts.Add("获得 " + effect.amount + " 点护盾");
                    break;
                case CardEffectType.Poison:
                    // 玩家可见的“毒”buff 显示为“蠕虫”。
                    parts.Add("施加 " + effect.amount + " 层蠕虫");
                    break;
                case CardEffectType.Draw:
                    parts.Add("抽 " + effect.amount + " 张程序");
                    break;
                case CardEffectType.Summon:
                    parts.Add("召唤单位（攻击 " + effect.amount + "，生命 " + effect.summonHealth + "，行动 " + effect.summonActions + " 次）");
                    break;
            }
        }

        if (parts.Count == 0)
        {
            return "暂无效果说明";
        }
        return string.Join("，", parts);
    }

    /// <summary>
    /// 根据程序品质返回行的背景颜色。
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
    /// 给列表行指定固定高度并设置 LayoutElement，让 VerticalLayoutGroup 按这个高度排版。
    /// 参数 rowObject：行物体；参数 height：高度（像素）。没有返回值。
    /// </summary>
    void SetRowHeight(GameObject rowObject, float height)
    {
        RectTransform rect = rowObject.GetComponent<RectTransform>();
        if (rect != null)
        {
            rect.sizeDelta = new Vector2(0f, height);
        }

        LayoutElement layoutElement = rowObject.GetComponent<LayoutElement>();
        if (layoutElement == null)
        {
            layoutElement = rowObject.AddComponent<LayoutElement>();
        }
        layoutElement.preferredHeight = height;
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
    /// 参数 objectName：物体名字；parent：挂在哪；content：文字内容；font：字体（可为 null）；fontSize：字号；alignment：对齐方式。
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
    /// 参数 objectName：物体名字；parent：挂在哪；label：按钮文字；font：字体（可为 null）；width、height：尺寸。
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
