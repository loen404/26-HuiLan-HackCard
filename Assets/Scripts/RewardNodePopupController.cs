using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// 奖励节点弹窗控制器（紧急插入·奖励节点第 2 小步）。
/// 挂载方式：不手动挂场景，由 MapUIController 第一次点奖励节点时调用静态方法 Create 在 MapCanvas 下动态生成，
/// 之后一直复用同一个弹窗实例。
///
/// 界面布局（全部代码生成，参考分辨率 1920x1080，顶栏高 80）：
///   根物体 RewardNodePopup：覆盖除顶栏外整屏的不透明深色底，挡住底下的地图点击。
///   ├─ TitleText：顶部居中大字“奖励节点”。
///   ├─ BodyText：标题下方的一行剧情提示文字。
///   ├─ PoolButtonsRoot：竖排容器，按 node.rewardPools 动态生成按钮：
///   │     · 信用点奖池 → “领取 50 信用点”（一区）/ “领取 75 信用点”（二区），点一下直接加信用点；
///   │     · 硬件奖池 → “硬件奖励 1”，点进去打开硬件三选一子面板。
///   ├─ ContinueButton：底部居中“继续”按钮，点一下完成奖励节点并推进地图。
///   └─ SelectionPanel：硬件三选一子面板（平时隐藏），三个 250x375 的硬件图标按钮 + “返回”按钮。
///        按钮只显示图标，鼠标悬停通过 EquipmentTooltipTrigger 弹出硬件说明小窗（不显示价格）。
///
/// 奖池固定不刷新：第一次打开时由 GameManager.EnsureRewardNodePools 生成并存在 MapNode.rewardPools 里；
/// 暂时退出再继续游戏时原样恢复，已领取（isFinished）的状态也保留，不能重复领取。
/// 所有玩家可见文字都按剧情口吻写，数值只出现在“领取 X 信用点”按钮上（设计者确认照战斗奖励样式写具体数值）。
/// 字体规则：所有文字统一走 GameFonts.GetFont（SIMHEI）。
///
/// 和哪些脚本配合：MapUIController（创建、Show、Hide、点继续时回调它推进节点），
/// GameManager（读写信用点和 Hardwares、生成奖池快照），RewardPool（奖池数据），
/// EquipmentTooltipTrigger / EquipmentTooltipController（硬件悬停说明）。
/// </summary>
public class RewardNodePopupController : MonoBehaviour
{
    // ===== 配色（和事件弹窗、战斗奖励弹窗保持同一套暗色风格） =====

    // 整个弹窗的不透明深色底，挡住地图。
    private static readonly Color RootColor = new Color(0.05f, 0.07f, 0.1f, 1f);
    // 标题条底色，比底色更深一点。
    private static readonly Color TitleBarColor = new Color(0.03f, 0.04f, 0.07f, 1f);
    // 奖池按钮的普通底色（蓝绿色）。
    private static readonly Color PoolButtonColor = new Color(0.16f, 0.32f, 0.45f, 1f);
    // 玩家不可点（已领取/已处理）时的灰色。
    private static readonly Color DisabledButtonColor = new Color(0.28f, 0.3f, 0.34f, 1f);
    // “继续”按钮的绿色。
    private static readonly Color ContinueButtonColor = new Color(0.18f, 0.45f, 0.32f, 1f);
    // 硬件三选一子面板的底色，比主面板更深，形成“盖在上面”的层次。
    private static readonly Color SelectionPanelColor = new Color(0.03f, 0.04f, 0.07f, 1f);
    // 硬件选项没有图标时的占位方块颜色（和 RewardSelectionController 一致）。
    private static readonly Color HardwarePlaceholderColor = new Color(0.16f, 0.3f, 0.4f, 1f);

    // ===== 布局尺寸（参考分辨率 1920x1080） =====

    // 顶栏高度：弹窗顶部让出这么多，保证顶栏（设置/背包）可以点。
    private const float TopBarHeight = 80f;
    // 顶部标题条高度。
    private const float TitleBarHeight = 110f;
    // 标题字号。
    private const int TitleFontSize = 56;
    // 剧情提示文字字号。
    private const int BodyFontSize = 28;
    // 奖池按钮字号。
    private const int PoolButtonFontSize = 32;
    // 奖池按钮宽高。
    private const float PoolButtonWidth = 560f;
    private const float PoolButtonHeight = 84f;
    // 奖池按钮之间的竖直间距。
    private const float PoolButtonSpacing = 22f;
    // “继续”按钮宽高。
    private const float ContinueButtonWidth = 320f;
    private const float ContinueButtonHeight = 76f;
    // 硬件三选一选项卡牌占位尺寸（和奖励三选一的 250x375 保持一致，2:3 比例）。
    private const float HardwareOptionWidth = 250f;
    private const float HardwareOptionHeight = 375f;
    // 三个硬件选项之间的水平间距。
    private const float HardwareOptionSpacing = 36f;
    // 硬件三选一子面板里“返回”按钮的尺寸。
    private const float BackButtonWidth = 240f;
    private const float BackButtonHeight = 70f;

    [Header("界面引用（全部在 Create 里自动生成并接好）")]

    [Tooltip("顶部的大标题文字。")]
    public Text titleText;

    [Tooltip("标题下方的剧情提示文字。")]
    public Text bodyText;

    [Tooltip("奖池按钮的竖排父物体。")]
    public RectTransform poolButtonsRoot;

    [Tooltip("底部居中的“继续”按钮：点击后完成奖励节点并推进地图。")]
    public Button continueButton;

    [Tooltip("硬件三选一子面板（盖在主面板上面，平时隐藏）。")]
    public GameObject selectionPanel;

    [Tooltip("硬件三选一子面板里三个选项按钮的父物体。")]
    public RectTransform hardwareOptionsRoot;

    [Tooltip("硬件三选一子面板里的“返回”按钮：不选硬件，回到主面板。")]
    public Button backButton;

    // 当前打开的是哪个奖励节点。Show 时记下，用来读节点上的奖池。
    private MapNode currentNode;

    // 玩家点“继续”后的回调：由 MapUIController 传入，负责完成节点、关闭弹窗并刷新地图。
    private Action onContinueCallback;

    // 动态生成出来的奖池按钮，下标和 node.rewardPools 一一对应，方便刷新文字和销毁。
    private readonly List<Button> poolButtons = new List<Button>();
    // 每个奖池按钮的初始标题（不含“（已处理）”后缀）。
    private readonly List<string> poolTitles = new List<string>();
    // 每个奖池按钮对应的奖池引用，下标和 poolButtons 对应。
    private readonly List<RewardPool> poolRefs = new List<RewardPool>();

    // 硬件三选一子面板里动态生成的选项按钮（最多 3 个，和三选一规则一致）。
    private readonly List<Button> optionButtons = new List<Button>();

    // 当前正在三选一的是哪个硬件奖池。没有打开子面板时为 null。
    private RewardPool activeHardwarePool;

    // 是否正显示硬件三选一子面板。供临时冒烟测试判断界面状态。
    private bool showingSelection;

    /// <summary>只读属性：当前是不是停在硬件三选一子面板。供临时冒烟测试判断。</summary>
    public bool IsShowingSelection
    {
        get { return showingSelection; }
    }

    /// <summary>只读属性：主面板当前动态生成的奖池按钮列表。供临时冒烟测试点击和检查。</summary>
    public List<Button> PoolButtons
    {
        get { return poolButtons; }
    }

    /// <summary>只读属性：硬件三选一子面板当前生成的选项按钮列表。供临时冒烟测试点击和检查。</summary>
    public List<Button> OptionButtons
    {
        get { return optionButtons; }
    }

    /// <summary>
    /// 在指定的地图 Canvas 下动态创建整套奖励节点弹窗，返回控制器。
    /// 调用时机：MapUIController 第一次打开奖励节点时调用一次，之后复用同一个弹窗实例。
    /// 参数 canvasTransform：弹窗挂在哪个 Transform 下（应为 MapCanvas）。
    /// 参数 font：中文字体，可以为 null（内部统一走 GameFonts 兜底找 SIMHEI）。
    /// 返回值：新建好的 RewardNodePopupController。
    /// 副作用：在 canvasTransform 下新增整套 UI 物体、挂好组件并绑定按钮事件。
    /// </summary>
    public static RewardNodePopupController Create(Transform canvasTransform, Font font)
    {
        // 根物体：覆盖除顶栏外的整屏，不透明深色底 + raycastTarget=true，挡住底下的地图节点点击。
        GameObject root = new GameObject("RewardNodePopup", typeof(RectTransform), typeof(Image));
        root.transform.SetParent(canvasTransform, false);
        RectTransform rootRect = root.GetComponent<RectTransform>();
        rootRect.anchorMin = Vector2.zero;
        rootRect.anchorMax = Vector2.one;
        rootRect.pivot = new Vector2(0.5f, 0.5f);
        rootRect.offsetMin = Vector2.zero;
        rootRect.offsetMax = new Vector2(0f, -TopBarHeight);
        root.GetComponent<Image>().color = RootColor;

        // 顶部标题条。
        GameObject titleBar = new GameObject("TitleBar", typeof(RectTransform), typeof(Image));
        titleBar.transform.SetParent(root.transform, false);
        RectTransform titleBarRect = titleBar.GetComponent<RectTransform>();
        titleBarRect.anchorMin = new Vector2(0f, 1f);
        titleBarRect.anchorMax = new Vector2(1f, 1f);
        titleBarRect.pivot = new Vector2(0.5f, 1f);
        titleBarRect.sizeDelta = new Vector2(0f, TitleBarHeight);
        titleBarRect.anchoredPosition = Vector2.zero;
        titleBar.GetComponent<Image>().color = TitleBarColor;

        Text title = CreateText("Title", titleBar.transform, "奖励节点", font, TitleFontSize, TextAnchor.MiddleCenter);
        title.color = new Color(0.95f, 0.85f, 0.2f, 1f);
        StretchFull(title.rectTransform);
        title.rectTransform.offsetMin = new Vector2(20f, 0f);
        title.rectTransform.offsetMax = new Vector2(-20f, 0f);

        // 剧情提示文字：标题下方居中一行，按黑客截获数据包的剧情写，不重复写生命/警戒等数值。
        Text body = CreateText("Body", root.transform, "你在数据流里截获了一个未加密的缓存包，先看看里面有什么。", font, BodyFontSize, TextAnchor.MiddleCenter);
        RectTransform bodyRect = body.rectTransform;
        bodyRect.anchorMin = new Vector2(0.5f, 1f);
        bodyRect.anchorMax = new Vector2(0.5f, 1f);
        bodyRect.pivot = new Vector2(0.5f, 1f);
        bodyRect.sizeDelta = new Vector2(1400f, 60f);
        bodyRect.anchoredPosition = new Vector2(0f, -TitleBarHeight - 30f);
        body.color = new Color(0.92f, 0.94f, 0.98f, 1f);

        // 奖池按钮容器：屏幕中间竖排，按钮动态生成。
        GameObject poolButtonsObject = new GameObject("PoolButtonsRoot", typeof(RectTransform), typeof(VerticalLayoutGroup));
        poolButtonsObject.transform.SetParent(root.transform, false);
        RectTransform poolButtonsRect = poolButtonsObject.GetComponent<RectTransform>();
        poolButtonsRect.anchorMin = new Vector2(0.5f, 0.5f);
        poolButtonsRect.anchorMax = new Vector2(0.5f, 0.5f);
        poolButtonsRect.pivot = new Vector2(0.5f, 0.5f);
        poolButtonsRect.sizeDelta = new Vector2(PoolButtonWidth, 300f);
        poolButtonsRect.anchoredPosition = new Vector2(0f, -20f);
        VerticalLayoutGroup poolLayout = poolButtonsObject.GetComponent<VerticalLayoutGroup>();
        poolLayout.spacing = PoolButtonSpacing;
        poolLayout.childAlignment = TextAnchor.MiddleCenter;
        poolLayout.childControlWidth = false;
        poolLayout.childControlHeight = false;
        poolLayout.childForceExpandWidth = false;
        poolLayout.childForceExpandHeight = false;

        // “继续”按钮：底部居中，点一下完成奖励节点。
        Button continueBtn = CreateButton("ContinueButton", root.transform, "继续", font, ContinueButtonWidth, ContinueButtonHeight, ContinueButtonColor, 32);
        RectTransform continueRect = continueBtn.GetComponent<RectTransform>();
        continueRect.anchorMin = new Vector2(0.5f, 0f);
        continueRect.anchorMax = new Vector2(0.5f, 0f);
        continueRect.pivot = new Vector2(0.5f, 0f);
        continueRect.anchoredPosition = new Vector2(0f, 70f);

        // 硬件三选一子面板：盖在根物体整个区域上面，平时隐藏。
        GameObject selection = new GameObject("SelectionPanel", typeof(RectTransform), typeof(Image));
        selection.transform.SetParent(root.transform, false);
        RectTransform selectionRect = selection.GetComponent<RectTransform>();
        selectionRect.anchorMin = Vector2.zero;
        selectionRect.anchorMax = Vector2.one;
        selectionRect.offsetMin = Vector2.zero;
        selectionRect.offsetMax = Vector2.zero;
        selection.GetComponent<Image>().color = SelectionPanelColor;

        Text selectionTitle = CreateText("SelectionTitle", selection.transform, "选择一件硬件", font, 44, TextAnchor.MiddleCenter);
        selectionTitle.color = new Color(0.95f, 0.85f, 0.2f, 1f);
        RectTransform selectionTitleRect = selectionTitle.rectTransform;
        selectionTitleRect.anchorMin = new Vector2(0.5f, 1f);
        selectionTitleRect.anchorMax = new Vector2(0.5f, 1f);
        selectionTitleRect.pivot = new Vector2(0.5f, 1f);
        selectionTitleRect.sizeDelta = new Vector2(1000f, 80f);
        selectionTitleRect.anchoredPosition = new Vector2(0f, -90f);

        // 三个硬件选项横向排在中间。
        GameObject hardwareOptionsObject = new GameObject("HardwareOptionsRoot", typeof(RectTransform), typeof(HorizontalLayoutGroup));
        hardwareOptionsObject.transform.SetParent(selection.transform, false);
        RectTransform hardwareOptionsRect = hardwareOptionsObject.GetComponent<RectTransform>();
        hardwareOptionsRect.anchorMin = new Vector2(0.5f, 0.5f);
        hardwareOptionsRect.anchorMax = new Vector2(0.5f, 0.5f);
        hardwareOptionsRect.pivot = new Vector2(0.5f, 0.5f);
        hardwareOptionsRect.sizeDelta = new Vector2(HardwareOptionWidth * 3f + HardwareOptionSpacing * 2f, HardwareOptionHeight);
        hardwareOptionsRect.anchoredPosition = new Vector2(0f, 20f);
        HorizontalLayoutGroup hardwareLayout = hardwareOptionsObject.GetComponent<HorizontalLayoutGroup>();
        hardwareLayout.spacing = HardwareOptionSpacing;
        hardwareLayout.childAlignment = TextAnchor.MiddleCenter;
        hardwareLayout.childControlWidth = false;
        hardwareLayout.childControlHeight = false;
        hardwareLayout.childForceExpandWidth = false;
        hardwareLayout.childForceExpandHeight = false;

        // 子面板底部的“返回”按钮：不选硬件，回到主面板（奖池不作废）。
        Button backBtn = CreateButton("BackButton", selection.transform, "返回", font, BackButtonWidth, BackButtonHeight, PoolButtonColor, 30);
        RectTransform backRect = backBtn.GetComponent<RectTransform>();
        backRect.anchorMin = new Vector2(0.5f, 0f);
        backRect.anchorMax = new Vector2(0.5f, 0f);
        backRect.pivot = new Vector2(0.5f, 0f);
        backRect.anchoredPosition = new Vector2(0f, 70f);

        // 挂上控制器并接好引用。
        RewardNodePopupController controller = root.AddComponent<RewardNodePopupController>();
        controller.titleText = title;
        controller.bodyText = body;
        controller.poolButtonsRoot = poolButtonsRect;
        controller.continueButton = continueBtn;
        controller.selectionPanel = selection;
        controller.hardwareOptionsRoot = hardwareOptionsRect;
        controller.backButton = backBtn;

        continueBtn.onClick.AddListener(controller.OnContinueClicked);
        backBtn.onClick.AddListener(controller.OnBackClicked);

        selection.SetActive(false);
        root.SetActive(false);
        return controller;
    }

    /// <summary>
    /// 打开弹窗，按节点上保存的固定奖池生成主面板按钮。
    /// 调用时机：MapUIController 点奖励节点时、以及暂时退出再继续游戏回到地图重新打开同一个奖励节点时调用。
    /// 参数 node：奖励节点（读 rewardPools）；参数 onContinue：玩家点“继续”后的回调，由 MapUIController 负责推进节点。
    /// 没有参数返回值。副作用：重建奖池按钮、刷新已领取状态、隐藏子面板并把弹窗激活置顶。
    /// 为什么每次都要重建按钮：暂时退出回来后旧按钮已经随场景销毁，重建最省事，内容仍然读节点上存好的奖池。
    /// </summary>
    public void Show(MapNode node, Action onContinue)
    {
        currentNode = node;
        onContinueCallback = onContinue;
        activeHardwarePool = null;

        // 子面板默认收起，先显示主面板。
        CloseSelectionPanel();

        gameObject.SetActive(true);
        ClearPoolButtons();
        CreatePoolButtons();
        RefreshPoolButtons();

        // 放到最上层，但顶栏要保留在最上面，方便玩家随时点设置/背包。
        transform.SetAsLastSibling();
        TopBarController topBar = FindObjectOfType<TopBarController>();
        if (topBar != null)
        {
            topBar.transform.SetAsLastSibling();
        }
    }

    /// <summary>
    /// 关闭并隐藏弹窗以及里面的硬件子面板。
    /// 调用时机：玩家点“继续”完成奖励节点后，由 MapUIController 回调调用。
    /// 没有参数，也没有返回值。副作用：清空临时引用，隐藏物体。
    /// </summary>
    public void Hide()
    {
        CloseSelectionPanel();
        currentNode = null;
        activeHardwarePool = null;
        gameObject.SetActive(false);
    }

    /// <summary>
    /// 清空上一次动态生成的奖池按钮和记录列表。
    /// 调用时机：Show 里重建主面板按钮前调用。
    /// </summary>
    void ClearPoolButtons()
    {
        foreach (Button oldButton in poolButtons)
        {
            if (oldButton != null)
            {
                oldButton.gameObject.SetActive(false);
                Destroy(oldButton.gameObject);
            }
        }
        poolButtons.Clear();
        poolTitles.Clear();
        poolRefs.Clear();

        // 兜底：容器下如果还有残留子物体也一并清掉。
        if (poolButtonsRoot != null)
        {
            for (int i = poolButtonsRoot.childCount - 1; i >= 0; i--)
            {
                GameObject child = poolButtonsRoot.GetChild(i).gameObject;
                child.SetActive(false);
                Destroy(child);
            }
        }
    }

    /// <summary>
    /// 按节点上的奖池列表生成主面板按钮：
    /// 信用点奖池按钮文字为“领取 50 信用点”/“领取 75 信用点”；硬件奖池按“硬件奖励 1”编号。
    /// 调用时机：Show 里清空旧按钮后调用。
    /// </summary>
    void CreatePoolButtons()
    {
        if (currentNode == null || currentNode.rewardPools == null)
        {
            return;
        }

        int hardwareNumber = 0;
        for (int poolIndex = 0; poolIndex < currentNode.rewardPools.Count; poolIndex++)
        {
            // 在循环里把 pool 存到局部变量，每个按钮的回调都记住自己对应的那个奖池。
            RewardPool pool = currentNode.rewardPools[poolIndex];
            if (pool == null)
            {
                continue;
            }

            string title;
            if (pool.poolType == RewardPoolType.Credit)
            {
                // 设计者确认：照战斗奖励样式写出具体数值，例如“领取 50 信用点”。
                title = pool.GetMainButtonTitle("");
            }
            else if (pool.poolType == RewardPoolType.Hardware)
            {
                hardwareNumber++;
                title = pool.GetMainButtonTitle("硬件奖励 " + hardwareNumber);
            }
            else
            {
                // 奖励节点里不会出现程序奖池，这里只是兜底，避免以后误配导致空标题。
                title = "奖励 " + (poolIndex + 1);
            }

            Button poolButton = CreateButton("PoolButton" + poolIndex, poolButtonsRoot, title, GetFont(), PoolButtonWidth, PoolButtonHeight, PoolButtonColor, PoolButtonFontSize);
            poolButton.onClick.AddListener(() => OnPoolButtonClicked(pool));

            poolButtons.Add(poolButton);
            poolTitles.Add(title);
            poolRefs.Add(pool);
        }
    }

    /// <summary>
    /// 刷新主面板按钮的文字和可点状态：
    /// 已处理的奖池追加“（已处理）”并变灰不可点；硬件奖池如果没有可领取的硬件（全拿光了）也变灰并说明。
    /// 调用时机：Show 生成按钮后、领取信用点后、从硬件三选一返回后调用。
    /// </summary>
    void RefreshPoolButtons()
    {
        for (int i = 0; i < poolButtons.Count; i++)
        {
            RewardPool pool = poolRefs[i];
            Button poolButton = poolButtons[i];
            if (pool == null || poolButton == null)
            {
                continue;
            }

            string text = poolTitles[i];
            bool interactable = !pool.isFinished;

            if (pool.isFinished)
            {
                text += "（已处理）";
            }
            else if (pool.poolType == RewardPoolType.Hardware && pool.OptionCount == 0)
            {
                // 硬件全部拿光时，三选一抽出来是空的：按钮保留但不可点，明写原因。
                text = poolTitles[i] + "（已无可用硬件）";
                interactable = false;
            }

            poolButton.interactable = interactable;
            Text label = poolButton.GetComponentInChildren<Text>();
            if (label != null)
            {
                label.text = text;
            }
        }
    }

    /// <summary>
    /// 玩家点了主面板上的某个奖池按钮。
    /// 信用点奖池：直接把信用点加到 GameManager.Credits，标记已处理，不打开子面板。
    /// 硬件奖池：打开硬件三选一子面板。
    /// 调用时机：按钮 onClick 触发。
    /// 参数 pool：被点的奖池，由创建按钮时的闭包记住。
    /// </summary>
    void OnPoolButtonClicked(RewardPool pool)
    {
        if (pool == null || pool.isFinished)
        {
            return;
        }

        if (pool.poolType == RewardPoolType.Credit)
        {
            if (GameManager.Instance == null)
            {
                Debug.LogError("场景里没有 GameManager，奖励节点的信用点没有保存。");
                return;
            }

            GameManager.Instance.Credits += pool.creditAmount;
            pool.Finish();
            Debug.Log("奖励节点领取信用点：" + pool.creditAmount + "，当前信用点：" + GameManager.Instance.Credits);
            RefreshPoolButtons();
            return;
        }

        if (pool.poolType == RewardPoolType.Hardware)
        {
            if (pool.OptionCount <= 0)
            {
                // 没有可选硬件时（抽光），按钮本来就被置灰，这里再保护一次。
                return;
            }
            OpenSelectionPanel(pool);
        }
    }

    /// <summary>
    /// 打开硬件三选一子面板，按奖池里固定的硬件选项生成最多 3 个图标按钮。
    /// 调用时机：玩家点硬件奖池按钮时由 OnPoolButtonClicked 调用。
    /// 参数 pool：硬件奖池（equipmentOptions 是固定选项）。
    /// 副作用：重建选项按钮、挂硬件悬停触发器、显示子面板。
    /// </summary>
    void OpenSelectionPanel(RewardPool pool)
    {
        activeHardwarePool = pool;
        showingSelection = true;
        ClearOptionButtons();

        Canvas canvas = GetComponentInParent<Canvas>();
        int count = Mathf.Min(3, pool.equipmentOptions.Count);
        for (int i = 0; i < count; i++)
        {
            int capturedIndex = i;
            EquipmentData equipment = pool.equipmentOptions[i];

            // 选项按钮：250x375（和卡牌底板 2:3 比例一致），背景用硬件图标，不显示名字，悬停显示说明。
            Button optionButton = CreateButton("HardwareOption" + i, hardwareOptionsRoot, "", GetFont(), HardwareOptionWidth, HardwareOptionHeight, HardwarePlaceholderColor, 24);
            optionButton.gameObject.name = "HardwareOption" + i;

            Text label = optionButton.GetComponentInChildren<Text>();
            Image buttonImage = optionButton.GetComponent<Image>();
            if (equipment != null && equipment.iconSprite != null)
            {
                label.text = "";
                buttonImage.sprite = equipment.iconSprite;
                buttonImage.preserveAspect = true;
                buttonImage.color = Color.white;
            }
            else
            {
                // 没有图标时用“硬”字占位，至少能看清是个硬件选项。
                label.text = "硬";
            }

            // 挂硬件悬停小窗：奖励里不显示价格。
            EquipmentTooltipTrigger trigger = optionButton.gameObject.AddComponent<EquipmentTooltipTrigger>();
            trigger.Bind(equipment, canvas, false);

            optionButton.onClick.AddListener(() => OnHardwareOptionClicked(capturedIndex));
            optionButtons.Add(optionButton);
        }

        selectionPanel.SetActive(true);
        selectionPanel.transform.SetAsLastSibling();
    }

    /// <summary>
    /// 玩家在硬件三选一子面板里选了一件硬件：放进 GameManager.Hardwares（唯一规则兜底，已拥有不重复加），
    /// 标记奖池已处理，关闭子面板并刷新主面板按钮。
    /// 调用时机：硬件选项按钮的 onClick 触发。
    /// 参数 optionIndex：选中的选项下标。
    /// </summary>
    void OnHardwareOptionClicked(int optionIndex)
    {
        if (activeHardwarePool == null || activeHardwarePool.isFinished)
        {
            return;
        }
        if (optionIndex < 0 || optionIndex >= activeHardwarePool.equipmentOptions.Count)
        {
            return;
        }
        if (GameManager.Instance == null)
        {
            Debug.LogError("场景里没有 GameManager，奖励节点的硬件没有保存。");
            return;
        }

        EquipmentData equipment = activeHardwarePool.equipmentOptions[optionIndex];
        // 硬件唯一规则：正常情况下抽取时已排除已拥有，这里再做一次防御性判断。
        if (!GameManager.Instance.HasHardware(equipment))
        {
            GameManager.Instance.Hardwares.Add(equipment);
            Debug.Log("奖励节点获得硬件：" + (equipment != null ? equipment.equipmentName : "null"));
        }
        else
        {
            Debug.Log("已经拥有该硬件，不再重复加入：" + (equipment != null ? equipment.equipmentName : "null"));
        }

        activeHardwarePool.Finish();
        CloseSelectionPanel();
        RefreshPoolButtons();
    }

    /// <summary>
    /// 玩家点硬件子面板的“返回”：不选硬件，关闭子面板回到主面板，奖池保持未处理。
    /// 调用时机：“返回”按钮的 onClick 触发。
    /// </summary>
    void OnBackClicked()
    {
        CloseSelectionPanel();
    }

    /// <summary>
    /// 收起硬件三选一面板并清空临时选项按钮。
    /// 调用时机：Show 打开主面板时、选完硬件后、点返回时、Hide 关闭弹窗时调用。
    /// </summary>
    void CloseSelectionPanel()
    {
        showingSelection = false;
        activeHardwarePool = null;
        ClearOptionButtons();
        if (selectionPanel != null)
        {
            selectionPanel.SetActive(false);
        }
    }

    /// <summary>
    /// 销毁当前硬件选项按钮并清空列表。
    /// 调用时机：OpenSelectionPanel 重建选项前、CloseSelectionPanel 收起子面板时调用。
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

        if (hardwareOptionsRoot != null)
        {
            for (int i = hardwareOptionsRoot.childCount - 1; i >= 0; i--)
            {
                GameObject child = hardwareOptionsRoot.GetChild(i).gameObject;
                child.SetActive(false);
                Destroy(child);
            }
        }
    }

    /// <summary>
    /// 玩家点了底部“继续”：把回调取出来清空后执行，由 MapUIController 负责完成节点、关闭弹窗、刷新地图。
    /// 调用时机：“继续”按钮的 onClick 触发。
    /// 为什么先清空回调再执行：和事件弹窗一样，防止回调里再次触发导致同一回调执行两次。
    /// </summary>
    void OnContinueClicked()
    {
        Action callback = onContinueCallback;
        onContinueCallback = null;
        if (callback != null)
        {
            callback();
        }
    }

    /// <summary>
    /// 取面板统一字体：从面板里任意一个文字组件取回字体，再交给 GameFonts 确保是 SIMHEI。
    /// 调用时机：CreatePoolButtons / OpenSelectionPanel 生成按钮时调用。
    /// </summary>
    Font GetFont()
    {
        Text anyText = GetComponentInChildren<Text>(true);
        return GameFonts.GetFont(anyText != null ? anyText.font : null);
    }

    /// <summary>
    /// 创建一个 Legacy Text 子物体，设好字体、字号、对齐和溢出方式。
    /// 参数 objectName：物体名字；parent：挂在哪个父物体下；content：文字内容；font：字体（可为 null，走 SIMHEI 兜底）；
    /// fontSize：字号；alignment：对齐方式。
    /// 返回值：生成好的 Text。raycastTarget 固定为 false，文字不挡鼠标点击。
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
    /// 参数 objectName：物体名字；parent：挂在哪个父物体下；label：按钮文字；font：字体（可为 null）；
    /// width、height：尺寸；baseColor：按钮普通底色；fontSize：文字字号。
    /// 返回值：生成好的 Button（颜色块里把禁用色设成灰色，已领取时一眼能看出不能点）。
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
        colors.disabledColor = DisabledButtonColor;
        colors.colorMultiplier = 1f;
        colors.fadeDuration = 0.1f;
        button.colors = colors;

        // 文字子物体铺满按钮；没有文字时（硬件图标选项）留空，后面由调用方决定写占位字还是留白。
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
