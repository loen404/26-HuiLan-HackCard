using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// 未知事件弹窗控制器（第 9-E 步重做）。挂在 MapScene 的 MapCanvas 下，由 MapUIController 第一次点事件节点时
/// 调用静态方法 Create 动态生成，之后重复打开同一个弹窗实例。
///
/// 界面布局（全部由代码生成，参考分辨率 1920x1080）：
///   根物体 EventPopup：覆盖除顶栏（顶部 80px）以外的整屏，不透明深色底，挡住底下的地图点击。
///   ├─ LeftPane（左半区 960x1000）
///   │   ├─ TitleBar：顶部 120px 的标题区（深色底），中间用大字显示事件名称（字号 64）
///   │   └─ EventArt：标题下方 960x880 的事件背景图区域（以后导入统一 960x880 的背景图，按比例铺满）
///   └─ RightPane（右半区 960x1000）
///       ├─ BodyText：正文 / 结果文本（宽 840，高 320，字号 32，左对齐自动换行）
///       ├─ OptionsRoot：选项按钮竖排容器（最多 4 个选项，每个 840x76，间距 16）
///       └─ ContinueButton：底部居中的“继续”按钮（320x76，选完选项后才显示）
///
/// 两个阶段：
///   选择阶段：显示事件标题、正文、选项按钮。点选项后由 MapUIController 结算效果，再调用 ShowResultPhase。
///   结果阶段：正文变为该选项的结果文本，选项按钮隐藏，显示“继续”按钮；点“继续”触发完成回调推进地图。
/// 暂时退出再继续游戏时，如果节点上记录了 eventChosenOption（已经选过），Show 会直接进入结果阶段。
///
/// 和哪些脚本配合：MapUIController（创建、Show、ShowResultPhase、点继续时回调它推进节点），
/// GameManager（读程序库/信用点判断选项能不能选），EventCatalog / EventDefinition（事件数据）。
/// 字体规则：所有文字统一走 GameFonts.GetFont。
/// </summary>
public class EventPanelController : MonoBehaviour
{
    // 配色：整体不透明深色底，和背包/设置弹窗风格一致但更暗一些，避免透出地图干扰阅读。
    private static readonly Color RootColor = new Color(0.05f, 0.07f, 0.1f, 1f);
    private static readonly Color TitleBarColor = new Color(0.03f, 0.04f, 0.07f, 1f);
    private static readonly Color ArtPlaceholderColor = new Color(0.12f, 0.15f, 0.22f, 1f);
    private static readonly Color OptionButtonColor = new Color(0.16f, 0.32f, 0.45f, 1f);
    private static readonly Color OptionDisabledColor = new Color(0.28f, 0.3f, 0.34f, 1f);
    private static readonly Color ContinueButtonColor = new Color(0.18f, 0.45f, 0.32f, 1f);

    // 布局尺寸（参考分辨率 1920x1080，顶栏高 80）。
    private const float TopBarHeight = 80f;
    private const float SidePaneWidth = 960f;
    private const float TitleBarHeight = 120f;
    private const int TitleFontSize = 64;
    private const int BodyFontSize = 32;
    private const int OptionFontSize = 28;
    private const float BodyHeight = 340f;
    private const float OptionsTopOffset = 420f;
    private const float OptionButtonHeight = 76f;
    private const float OptionsSpacing = 16f;
    private const float ContinueButtonWidth = 320f;
    private const float ContinueButtonHeight = 76f;

    [Header("界面引用")]

    [Tooltip("左半区顶部的事件名称文字。")]
    public Text titleText;

    [Tooltip("右半区的正文 / 结果文本。")]
    public Text bodyText;

    [Tooltip("左半区标题下方的事件背景图。美术接入前先用深色占位，第 14 步拖入统一 960x880 的图。")]
    public Image eventArtImage;

    [Tooltip("选项按钮的父物体。每次打开选择阶段时先清空它再动态生成按钮。")]
    public RectTransform optionsRoot;

    [Tooltip("结果阶段的“继续”按钮。点击后触发完成回调，由地图控制器推进节点并关闭弹窗。")]
    public Button confirmButton;

    [Tooltip("事件背景图（统一尺寸 960x880）。不拖入时用深色占位。")]
    public Sprite eventBackgroundSprite;

    // 当前显示阶段：true 表示正在显示结果阶段（选项已隐藏，显示继续按钮）。
    private bool showingResult;

    // 点选项后的回调：参数是选项下标。由 MapUIController 在 Show 时传入，它负责结算效果。
    private Action<int> onOptionPickedCallback;

    // 点“继续”后的回调：由 MapUIController 在 Show 时传入，它负责推进地图节点。
    private Action onContinueCallback;

    // 当前动态生成出来的选项按钮，供测试点击和清理使用。
    private readonly List<Button> optionButtons = new List<Button>();

    /// <summary>
    /// 只读属性：当前是否处于结果阶段（选项已隐藏、显示继续按钮）。供临时冒烟测试判断。
    /// </summary>
    public bool IsShowingResult
    {
        get { return showingResult; }
    }

    /// <summary>
    /// 只读属性：当前生成的选项按钮列表（只读使用）。
    /// </summary>
    public List<Button> OptionButtons
    {
        get { return optionButtons; }
    }

    /// <summary>
    /// 在指定父物体（地图 Canvas）下动态创建整个事件弹窗，返回控制器。
    /// 调用时机：MapUIController 第一次打开事件节点时调用一次，之后复用同一个弹窗实例。
    /// 参数 canvasTransform：弹窗挂在哪个 Transform 下（应为 MapCanvas）。
    /// 参数 font：中文字体，可以为 null（走 GameFonts 兜底）。
    /// 返回值：新建好的 EventPanelController。
    /// 副作用：在 canvasTransform 下新增整套 UI 物体并绑好按钮事件。
    /// </summary>
    public static EventPanelController Create(Transform canvasTransform, Font font)
    {
        // 根物体：覆盖除顶栏以外的整屏（offsetMax.y = -80 让顶部空出顶栏），不透明深色底，raycastTarget 开启挡住地图点击。
        GameObject root = new GameObject("EventPopup", typeof(RectTransform), typeof(Image));
        root.transform.SetParent(canvasTransform, false);
        RectTransform rootRect = root.GetComponent<RectTransform>();
        rootRect.anchorMin = Vector2.zero;
        rootRect.anchorMax = Vector2.one;
        rootRect.pivot = new Vector2(0.5f, 0.5f);
        rootRect.offsetMin = Vector2.zero;
        rootRect.offsetMax = new Vector2(0f, -TopBarHeight);
        root.GetComponent<Image>().color = RootColor;

        // 左半区：960 宽，从屏幕底到顶栏下方。
        GameObject leftPane = new GameObject("LeftPane", typeof(RectTransform));
        leftPane.transform.SetParent(root.transform, false);
        RectTransform leftRect = leftPane.GetComponent<RectTransform>();
        leftRect.anchorMin = new Vector2(0f, 0f);
        leftRect.anchorMax = new Vector2(0.5f, 1f);
        leftRect.offsetMin = Vector2.zero;
        leftRect.offsetMax = Vector2.zero;

        // 标题区：左半区顶部 120px 的深色条，事件名称用大字居中显示（不压在背景图上）。
        GameObject titleBar = new GameObject("TitleBar", typeof(RectTransform), typeof(Image));
        titleBar.transform.SetParent(leftPane.transform, false);
        RectTransform titleBarRect = titleBar.GetComponent<RectTransform>();
        titleBarRect.anchorMin = new Vector2(0f, 1f);
        titleBarRect.anchorMax = new Vector2(1f, 1f);
        titleBarRect.pivot = new Vector2(0.5f, 1f);
        titleBarRect.sizeDelta = new Vector2(0f, TitleBarHeight);
        titleBarRect.anchoredPosition = Vector2.zero;
        titleBar.GetComponent<Image>().color = TitleBarColor;

        Text title = CreateText("Title", titleBar.transform, "未知事件", font, TitleFontSize, TextAnchor.MiddleCenter);
        title.color = new Color(0.95f, 0.85f, 0.2f, 1f);
        StretchFull(title.rectTransform);
        title.rectTransform.offsetMin = new Vector2(20f, 0f);
        title.rectTransform.offsetMax = new Vector2(-20f, 0f);

        // 事件背景图区域：标题下方，960x880（以后导入同一尺寸的背景图）。现在用深色占位，按比例显示不拉伸。
        GameObject art = new GameObject("EventArt", typeof(RectTransform), typeof(Image));
        art.transform.SetParent(leftPane.transform, false);
        RectTransform artRect = art.GetComponent<RectTransform>();
        artRect.anchorMin = Vector2.zero;
        artRect.anchorMax = Vector2.one;
        artRect.pivot = new Vector2(0.5f, 0.5f);
        artRect.offsetMin = Vector2.zero;
        artRect.offsetMax = new Vector2(0f, -TitleBarHeight);
        Image artImage = art.GetComponent<Image>();
        artImage.color = ArtPlaceholderColor;
        artImage.preserveAspect = true;

        // 右半区：960 宽，从屏幕底到顶栏下方。
        GameObject rightPane = new GameObject("RightPane", typeof(RectTransform));
        rightPane.transform.SetParent(root.transform, false);
        RectTransform rightRect = rightPane.GetComponent<RectTransform>();
        rightRect.anchorMin = new Vector2(0.5f, 0f);
        rightRect.anchorMax = new Vector2(1f, 1f);
        rightRect.offsetMin = Vector2.zero;
        rightRect.offsetMax = Vector2.zero;

        // 正文 / 结果文本：右半区顶部，左右各留 60，高 340，字号 32，左对齐自动换行。
        Text body = CreateText("Body", rightPane.transform, "", font, BodyFontSize, TextAnchor.UpperLeft);
        RectTransform bodyRect = body.rectTransform;
        bodyRect.anchorMin = new Vector2(0f, 1f);
        bodyRect.anchorMax = new Vector2(1f, 1f);
        bodyRect.pivot = new Vector2(0.5f, 1f);
        bodyRect.sizeDelta = new Vector2(-120f, BodyHeight);
        bodyRect.anchoredPosition = new Vector2(0f, -50f);
        body.color = new Color(0.92f, 0.94f, 0.98f, 1f);

        // 选项按钮容器：正文下方竖排，最多 4 个。每个子按钮宽度跟随容器、高度固定 76。
        GameObject optionsObject = new GameObject("OptionsRoot", typeof(RectTransform), typeof(VerticalLayoutGroup));
        optionsObject.transform.SetParent(rightPane.transform, false);
        RectTransform optionsRect = optionsObject.GetComponent<RectTransform>();
        optionsRect.anchorMin = new Vector2(0f, 1f);
        optionsRect.anchorMax = new Vector2(1f, 1f);
        optionsRect.pivot = new Vector2(0.5f, 1f);
        optionsRect.sizeDelta = new Vector2(-120f, 360f);
        optionsRect.anchoredPosition = new Vector2(0f, -OptionsTopOffset);
        VerticalLayoutGroup optionsLayout = optionsObject.GetComponent<VerticalLayoutGroup>();
        optionsLayout.spacing = OptionsSpacing;
        optionsLayout.childAlignment = TextAnchor.UpperCenter;
        optionsLayout.childControlWidth = true;
        optionsLayout.childControlHeight = false;
        optionsLayout.childForceExpandWidth = true;
        optionsLayout.childForceExpandHeight = false;

        // “继续”按钮：右半区底部居中，结果阶段才显示。
        Button confirm = CreateButton("ContinueButton", rightPane.transform, "继续", font, ContinueButtonWidth, ContinueButtonHeight, ContinueButtonColor);
        RectTransform confirmRect = confirm.GetComponent<RectTransform>();
        confirmRect.anchorMin = new Vector2(0.5f, 0f);
        confirmRect.anchorMax = new Vector2(0.5f, 0f);
        confirmRect.pivot = new Vector2(0.5f, 0f);
        confirmRect.anchoredPosition = new Vector2(0f, 70f);

        // 挂上控制器并接好引用。
        EventPanelController controller = root.AddComponent<EventPanelController>();
        controller.titleText = title;
        controller.bodyText = body;
        controller.eventArtImage = artImage;
        controller.optionsRoot = optionsRect;
        controller.confirmButton = confirm;
        confirm.onClick.AddListener(controller.OnConfirmClicked);
        confirm.gameObject.SetActive(false);

        return controller;
    }

    /// <summary>
    /// 打开弹窗并显示事件。根据节点上的 eventChosenOption 决定显示选择阶段还是结果阶段。
    /// 调用时机：MapUIController 点事件节点时、以及暂时退出再继续游戏回到地图重新打开事件时调用。
    /// 参数 node：事件节点（读 eventId、eventChosenOption、eventResultText、resolvedOptionCards）。
    /// 参数 definition：事件数据（EventCatalog.GetById(node.eventId)）。
    /// 参数 onOptionPicked：玩家点了某个可选选项后的回调，参数是选项下标，由 MapUIController 负责结算效果。
    /// 参数 onContinue：玩家点“继续”后的回调，由 MapUIController 负责推进节点并关闭弹窗。
    /// 没有参数返回值。副作用：记录回调、刷新标题/背景图，并按阶段生成界面。
    /// </summary>
    public void Show(MapNode node, EventDefinition definition, Action<int> onOptionPicked, Action onContinue)
    {
        onOptionPickedCallback = onOptionPicked;
        onContinueCallback = onContinue;

        if (definition == null)
        {
            // 事件数据缺失时用兜底显示，不让界面空白卡死。
            if (titleText != null) { titleText.text = "未知事件"; }
            if (bodyText != null) { bodyText.text = "这段数据已经损坏，无法读取。"; }
            ClearOptionButtons();
            if (confirmButton != null) { confirmButton.gameObject.SetActive(true); }
            showingResult = true;
            gameObject.SetActive(true);
            transform.SetAsLastSibling();
            return;
        }

        if (titleText != null)
        {
            titleText.text = definition.title;
        }
        if (eventArtImage != null)
        {
            // 背景图统一 960x880；没有图时保留占位深色。
            eventArtImage.sprite = eventBackgroundSprite;
            eventArtImage.color = eventBackgroundSprite != null ? Color.white : ArtPlaceholderColor;
        }

        // 已经选过（暂时退出再继续的情况）：直接进入结果阶段，不再生成选项，避免重新选。
        if (node != null && node.eventChosenOption >= 0)
        {
            ShowResultPhase(node.eventResultText);
        }
        else
        {
            ShowChoicePhase(node, definition);
        }

        gameObject.SetActive(true);
        transform.SetAsLastSibling();
    }

    /// <summary>
    /// 显示选择阶段：正文写事件正文，动态生成选项按钮，隐藏“继续”按钮。
    /// 调用时机：Show 里节点还没有选过选项时调用。
    /// 参数 node：事件节点（读 resolvedOptionCards 替换【XXX】牌名）；参数 definition：事件数据。
    /// 没有参数返回值。副作用：重建选项按钮、改正文文字、切换继续按钮显隐。
    /// 选项能不能选在这里判断：花费信用点不够、或需要从空程序库里移除/复制/变化时，按钮变灰不可点并写上原因。
    /// </summary>
    void ShowChoicePhase(MapNode node, EventDefinition definition)
    {
        showingResult = false;
        if (bodyText != null)
        {
            bodyText.text = definition != null ? definition.body : "";
        }
        if (confirmButton != null)
        {
            confirmButton.gameObject.SetActive(false);
        }
        ClearOptionButtons();

        if (definition == null || definition.options == null)
        {
            return;
        }

        for (int i = 0; i < definition.options.Count; i++)
        {
            EventOption option = definition.options[i];
            if (option == null)
            {
                continue;
            }

            // 拼选项文字：把【XXX】替换成进入事件时抽定的具体程序名（没有抽定时保持原样）。
            string label = BuildOptionLabel(option, node, i);

            // 判断这个选项现在能不能选，不能选的原因拼在小括号里。
            string unavailableReason = GetUnavailableReason(option);
            if (!string.IsNullOrEmpty(unavailableReason))
            {
                label += "（" + unavailableReason + "）";
            }

            Button button = CreateButton("OptionButton" + i, optionsRoot, label, GetFont(), 0f, OptionButtonHeight, OptionButtonColor, OptionFontSize);
            // 选项按钮高度固定，宽度由 VerticalLayoutGroup 拉满。
            LayoutElement layoutElement = button.gameObject.AddComponent<LayoutElement>();
            layoutElement.preferredHeight = OptionButtonHeight;
            button.gameObject.SetActive(true);

            int capturedIndex = i;
            button.interactable = string.IsNullOrEmpty(unavailableReason);
            button.onClick.AddListener(() => OnOptionButtonClicked(capturedIndex));
            optionButtons.Add(button);
        }
    }

    /// <summary>
    /// 显示结果阶段：正文换成结果文本，清空并隐藏选项按钮，显示“继续”按钮。
    /// 调用时机：MapUIController 结算完选项效果后调用；以及暂时退出再继续时 Show 里直接调用。
    /// 参数 resultText：要显示的结果文本（剧情结果 + 实际效果摘要）。
    /// 没有参数返回值。副作用：改正文文字、清空选项按钮、显示继续按钮。
    /// </summary>
    public void ShowResultPhase(string resultText)
    {
        showingResult = true;
        if (bodyText != null)
        {
            bodyText.text = string.IsNullOrEmpty(resultText) ? "" : resultText;
        }
        ClearOptionButtons();
        if (confirmButton != null)
        {
            confirmButton.gameObject.SetActive(true);
        }
        // 结果阶段弹窗要保持显示，并且放到最上层，但顶栏要留在它上面方便玩家点设置。
        gameObject.SetActive(true);
        transform.SetAsLastSibling();
    }

    /// <summary>
    /// 关闭并隐藏弹窗。
    /// 调用时机：玩家点“继续”完成事件后，由 MapUIController 在本回调里调用。
    /// 没有参数，也没有返回值。副作用：弹窗物体隐藏。
    /// </summary>
    public void Hide()
    {
        gameObject.SetActive(false);
    }

    /// <summary>
    /// 拼出选项按钮上的文字：把选项文本里的【XXX】换成进入事件时抽定的具体程序名。
    /// 调用时机：ShowChoicePhase 生成每个选项按钮时调用。
    /// 参数 option：事件选项；参数 node：事件节点；参数 optionIndex：选项下标。
    /// 返回值：显示给玩家的选项文字（不含不可选原因，原因由调用方另外拼接）。
    /// </summary>
    string BuildOptionLabel(EventOption option, MapNode node, int optionIndex)
    {
        string label = option.text;
        if (node != null && node.resolvedOptionCards != null
            && optionIndex >= 0 && optionIndex < node.resolvedOptionCards.Length
            && node.resolvedOptionCards[optionIndex] != null)
        {
            CardData card = node.resolvedOptionCards[optionIndex];
            string cardName = string.IsNullOrEmpty(card.cardName) ? card.name : card.cardName;
            label = label.Replace("【XXX】", "【" + cardName + "】");
        }
        return label;
    }

    /// <summary>
    /// 判断一个选项现在能不能选，返回不能选的原因；能选返回 null。
    /// 调用时机：ShowChoicePhase 生成选项按钮时调用。
    /// 参数 option：事件选项。
    /// 返回值：例如“信用点不足”“程序库为空”；能选返回 null。
    /// 规则：选项里如果有花费信用点的效果（Credits 负数），信用点不够就不能选；
    /// 选项里如果要从程序库移除/复制/变化（需要至少 1 张程序），程序库为空就不能选。
    /// </summary>
    string GetUnavailableReason(EventOption option)
    {
        if (option == null || option.effects == null)
        {
            return null;
        }

        int availableCredits = GameManager.Instance != null ? GameManager.Instance.Credits : 0;
        int deckCount = GameManager.Instance != null && GameManager.Instance.Deck != null ? GameManager.Instance.Deck.Count : 0;

        foreach (EventEffect effect in option.effects)
        {
            if (effect == null)
            {
                continue;
            }
            if (effect.type == EventEffectType.Credits && effect.amount < 0 && availableCredits < -effect.amount)
            {
                return "信用点不足";
            }
            if ((effect.type == EventEffectType.RemoveRandomCard
                || effect.type == EventEffectType.LoseRandomCard
                || effect.type == EventEffectType.RemoveSpecificCard
                || effect.type == EventEffectType.CopyRandomCard
                || effect.type == EventEffectType.CopySpecificCard
                || effect.type == EventEffectType.ChangeRandomCard)
                && deckCount <= 0)
            {
                return "程序库为空";
            }
        }
        return null;
    }

    /// <summary>
    /// 玩家点击某个选项按钮时调用。把下标交给 MapUIController 去结算效果。
    /// 调用时机：选项按钮被点击时由按钮事件调用。
    /// 参数 optionIndex：选项下标。没有返回值。副作用：执行 onOptionPickedCallback。
    /// </summary>
    void OnOptionButtonClicked(int optionIndex)
    {
        if (showingResult)
        {
            return;
        }
        if (onOptionPickedCallback != null)
        {
            onOptionPickedCallback(optionIndex);
        }
    }

    /// <summary>
    /// 清空并销毁当前所有选项按钮，清空列表。
    /// 调用时机：ShowChoicePhase 重新生成选项前、ShowResultPhase 隐藏选项时调用。
    /// 没有参数，也没有返回值。副作用：销毁 optionsRoot 下的选项按钮物体，清空 optionButtons。
    /// </summary>
    void ClearOptionButtons()
    {
        foreach (Button oldButton in optionButtons)
        {
            if (oldButton != null)
            {
                oldButton.gameObject.SetActive(false);
                Destroy(oldButton.gameObject);
            }
        }
        optionButtons.Clear();

        // 兜底：optionsRoot 下面如果还有别的残留子物体也清掉。
        if (optionsRoot != null)
        {
            for (int i = optionsRoot.childCount - 1; i >= 0; i--)
            {
                GameObject child = optionsRoot.GetChild(i).gameObject;
                child.SetActive(false);
                Destroy(child);
            }
        }
    }

    /// <summary>
    /// “继续”按钮点击处理。把回调取出来清空后执行，由 MapUIController 负责推进节点和关闭弹窗。
    /// 调用时机：玩家在结果阶段点“继续”按钮时由按钮事件调用。
    /// 没有参数，也没有返回值。副作用：执行 onContinueCallback。
    /// 为什么先清空回调再执行：防止回调里又触发别的事件导致同一个回调被调用两次。
    /// </summary>
    void OnConfirmClicked()
    {
        Action callback = onContinueCallback;
        onContinueCallback = null;
        onOptionPickedCallback = null;

        if (callback != null)
        {
            callback();
        }
    }

    /// <summary>
    /// 取面板统一字体：从面板里任意一个文字上取回，再走 GameFonts 确保是 SIMHEI。
    /// </summary>
    Font GetFont()
    {
        Text anyText = GetComponentInChildren<Text>(true);
        return GameFonts.GetFont(anyText != null ? anyText.font : null);
    }

    /// <summary>
    /// 创建一个 Legacy Text 子物体，设好字体、字号、对齐和溢出方式。
    /// 参数 objectName：物体名字；parent：挂在哪；content：文字内容；font：字体（可为 null）；
    /// fontSize：字号；alignment：对齐方式。返回值：生成好的 Text。raycastTarget 设为 false，文字不挡鼠标。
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
    /// 参数 objectName：物体名字；parent：挂在哪；label：按钮文字；font：字体（可为 null）；
    /// width、height：尺寸（宽度传 0 表示靠布局组拉满）；baseColor：按钮底色；fontSize：文字字号（不传用 30）。
    /// 返回值：生成好的 Button。
    /// 为什么禁用色单独设成灰色：信用点不足/程序库为空的选项要变灰不可点，玩家一眼能看出不能选。
    /// </summary>
    static Button CreateButton(string objectName, Transform parent, string label, Font font, float width, float height, Color baseColor, int fontSize = 30)
    {
        GameObject buttonObject = new GameObject(objectName, typeof(RectTransform), typeof(Image), typeof(Button));
        buttonObject.transform.SetParent(parent, false);

        RectTransform rect = buttonObject.GetComponent<RectTransform>();
        rect.sizeDelta = new Vector2(width, height);

        Image image = buttonObject.GetComponent<Image>();
        image.color = baseColor;

        Button button = buttonObject.GetComponent<Button>();
        button.targetGraphic = image;
        ColorBlock colors = ColorBlock.defaultColorBlock;
        colors.normalColor = baseColor;
        colors.highlightedColor = Color.Lerp(baseColor, Color.white, 0.2f);
        colors.pressedColor = Color.Lerp(baseColor, Color.black, 0.2f);
        colors.selectedColor = baseColor;
        colors.disabledColor = OptionDisabledColor;
        colors.colorMultiplier = 1f;
        colors.fadeDuration = 0.1f;
        button.colors = colors;

        Text text = CreateText("Text", buttonObject.transform, label, font, fontSize, TextAnchor.MiddleCenter);
        StretchFull(text.rectTransform);
        text.rectTransform.offsetMin = new Vector2(20f, 4f);
        text.rectTransform.offsetMax = new Vector2(-20f, -4f);
        return button;
    }

    /// <summary>
    /// 让 RectTransform 铺满父物体，四边不留空隙。
    /// 调用时机：创建标题文字、按钮文字时调用。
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
