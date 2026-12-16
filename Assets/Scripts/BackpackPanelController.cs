using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// 只读背包面板控制器。在地图、战斗、奖励、事件、休息这些界面里，点顶栏的“背包”按钮都会弹出这个面板。
/// 面板标题显示“背包”，只用来查看，不能修改、出售或丢弃任何东西。
/// 面板分成两个栏目，用顶部的“程序（N 张）”“硬件（N 件）”两个按钮切换：
///   - 程序栏目：以卡牌形式展示程序库里的程序（按名字合并同名程序显示数量），卡牌按底板 512x768 的 2:3 比例缩成 250x375，
///     背景颜色区分品质（低级程序/中级程序/高级程序），卡面上写名字、数量、消耗和效果描述。
///   - 硬件栏目：以列表行展示玩家已经拿到的硬件，显示名字、效果短句和背景描述。
/// 进入背包时默认显示程序栏目；已经选中的那个栏目按钮会变成不可点击并且变灰，另一个栏目按钮保持可点。
/// 这个脚本不需要挂在场景里：第一次点背包时由 TopBarController 调用静态方法 Open 在 Canvas 下动态搭出整个面板。
///
/// 和哪些脚本配合：
///   TopBarController（点背包按钮时创建/打开本面板）；
///   GameManager（读取 Deck 程序库和 Hardwares 硬件列表，本面板只读不写）；
///   CardData / EquipmentData（读取程序和硬件的显示数据）。
/// 为什么和设置弹窗一样用动态生成：背包在所有界面都要能用，动态生成不用每个场景都手动摆一份界面，
/// 也不会出现某个场景忘接引用导致点按钮没反应的情况。
/// </summary>
public class BackpackPanelController : MonoBehaviour
{
    // 面板和按钮的颜色，尽量和共享设置弹窗保持一致，让玩家觉得是同一套界面。
    private static readonly Color PanelColor = new Color(0.05f, 0.07f, 0.1f, 0.98f);
    private static readonly Color ButtonColor = new Color(0.12f, 0.2f, 0.28f, 1f);
    private static readonly Color HardwareRowColor = new Color(0.14f, 0.2f, 0.28f, 1f);

    // 已经选中的栏目按钮会变成不可点击并变灰，这个颜色就是按钮变灰后的样子。
    private static readonly Color TabDisabledColor = new Color(0.32f, 0.34f, 0.38f, 1f);

    // 三种程序品质对应的背景颜色：低级程序（Common）偏白，中级程序（Rare）偏蓝，高级程序（Legendary）偏金。
    // 规则要求“品质靠图片颜色区分”，这里用每一张程序卡牌的背景 Image 颜色来体现。
    private static readonly Color CommonColor = new Color(0.92f, 0.92f, 0.92f, 1f);
    private static readonly Color RareColor = new Color(0.22f, 0.5f, 0.9f, 1f);
    private static readonly Color LegendaryColor = new Color(0.95f, 0.78f, 0.25f, 1f);

    // 程序栏目卡牌的占位尺寸：按卡牌底板 512x768 的 2:3 比例缩成 250x375，3 列网格排布。
    // 以后导入卡牌图片时，卡牌背景换成底板图即可，尺寸不用再改。
    private const float CardWidth = 250f;
    private const float CardHeight = 375f;
    private const float CardSpacing = 16f;
    private const int CardColumnCount = 3;

    // 背包当前显示哪个栏目。
    public enum BackpackTab
    {
        Program,  // 程序栏目（默认）
        Hardware  // 硬件栏目
    }

    // 当前在哪个栏目。进入背包时默认是程序栏目。
    private BackpackTab currentTab = BackpackTab.Program;

    /// <summary>
    /// 只读属性：当前是不是在程序栏目。给临时冒烟测试等外部判断用。
    /// </summary>
    public bool IsShowingProgramTab
    {
        get { return currentTab == BackpackTab.Program; }
    }

    [Header("界面引用")]

    [Tooltip("“关闭”按钮。只把面板藏起来，不做任何数据修改。")]
    public Button closeButton;

    [Tooltip("“程序”栏目按钮。点击后显示程序栏目；已经在程序栏目时它不可点击并变灰。")]
    public Button programTabButton;

    [Tooltip("“硬件”栏目按钮。点击后显示硬件栏目；已经在硬件栏目时它不可点击并变灰。")]
    public Button hardwareTabButton;

    [Tooltip("滚动列表的内容父物体。每一张程序卡牌或每一行硬件都会生成在它下面；切换栏目时会整体重建。")]
    public Transform contentParent;

    [Tooltip("背包列表的滚动组件。每次打开面板时把滚动位置归零（回到最上面），避免上次滚到底后再次打开看不到开头。")]
    public ScrollRect scrollRect;

    // 当前场景里已经创建的面板实例。没有时为空，第一次点背包时创建。
    // 为什么用静态字段：面板在同一个场景里反复开关时复用同一个物体，不用每次重建；
    // 场景切换后旧物体被销毁，OnDestroy 会把它清空，下次在新场景里再创建。
    private static BackpackPanelController currentInstance;

    /// <summary>
    /// 在指定 Canvas 下创建（或复用）只读背包面板并显示出来。
    /// 调用时机：任何界面里点顶栏的“背包”按钮时，由 TopBarController 调用。
    /// 参数 canvas：面板挂在哪个画布下（通常是当前场景的 Canvas）。
    /// 参数 font：中文文字使用的字体，可以为 null（那样中文可能显示成方块）。
    /// 没有返回值。副作用：可能新增一整套面板物体，切回程序栏目并刷新列表，把面板放到 Canvas 最上层。
    /// 为什么每次打开都刷新且回到程序栏目：玩家可能在战斗中途拿到了新程序或新奖励，下次打开要看到最新内容；
    /// 规则要求进入背包默认显示程序栏目。
    /// </summary>
    public static void Open(Canvas canvas, Font font)
    {
        if (canvas == null)
        {
            Debug.LogError("背包弹窗需要 Canvas 才能显示，但传入的 Canvas 为空。");
            return;
        }

        // 场景切换或面板被销毁后，静态引用会变成 null 或已销毁对象，这里重新创建。
        if (currentInstance == null)
        {
            currentInstance = Create(canvas.transform, font);
        }

        // 每次打开默认回到程序栏目。
        currentInstance.currentTab = BackpackTab.Program;
        currentInstance.RefreshContent();
        currentInstance.RefreshTabButtons();
        currentInstance.gameObject.SetActive(true);
        // 每次打开都把列表滚回最上面。
        if (currentInstance.scrollRect != null)
        {
            currentInstance.scrollRect.verticalNormalizedPosition = 1f;
        }
        // 面板应该盖住顶栏和底下的界面，所以放到 Canvas 的最上层。
        currentInstance.transform.SetAsLastSibling();
    }

    /// <summary>
    /// 动态搭出只读背包面板的整个界面（界面结构只搭一次，之后切换栏目只重建列表内容）。
    /// 参数 parent：面板挂在谁下面（Canvas 的 Transform）。参数 font：字体，可以为 null。
    /// 返回值：新建好的 BackpackPanelController。
    /// 副作用：在 parent 下新增半透明遮罩、居中面板、标题、两个栏目按钮、滚动列表和关闭按钮，并绑定点击事件。
    /// 界面层级：BackpackPopup（遮罩）→ Box（面板）→ Title / CloseButton / TabRow（程序、硬件按钮）/ ScrollView。
    /// </summary>
    static BackpackPanelController Create(Transform parent, Font font)
    {
        // 整屏半透明遮罩。raycastTarget 保持默认开启，能挡住后面界面的点击，防止看背包时误出牌或误点地图节点。
        GameObject root = new GameObject("BackpackPopup", typeof(RectTransform), typeof(Image));
        root.transform.SetParent(parent, false);
        RectTransform rootRect = root.GetComponent<RectTransform>();
        StretchFull(rootRect);
        root.GetComponent<Image>().color = new Color(0f, 0f, 0f, 0.65f);

        // 居中面板：1100x880，参考分辨率 1920x1080 下四周留有足够空间，也能完整装下一整排 375 高的卡牌。
        GameObject box = new GameObject("Box", typeof(RectTransform), typeof(Image));
        box.transform.SetParent(root.transform, false);
        RectTransform boxRect = box.GetComponent<RectTransform>();
        boxRect.anchorMin = new Vector2(0.5f, 0.5f);
        boxRect.anchorMax = new Vector2(0.5f, 0.5f);
        boxRect.pivot = new Vector2(0.5f, 0.5f);
        boxRect.sizeDelta = new Vector2(1100f, 880f);
        boxRect.anchoredPosition = Vector2.zero;
        box.GetComponent<Image>().color = PanelColor;

        // 标题“背包”。按设计者要求不写“只读”字样，但面板依然只提供查看功能。
        Text title = CreateText("Title", box.transform, "背包", font, 44, TextAnchor.MiddleCenter);
        RectTransform titleRect = title.rectTransform;
        titleRect.anchorMin = new Vector2(0.5f, 1f);
        titleRect.anchorMax = new Vector2(0.5f, 1f);
        titleRect.pivot = new Vector2(0.5f, 1f);
        titleRect.sizeDelta = new Vector2(800f, 70f);
        titleRect.anchoredPosition = new Vector2(0f, -25f);
        title.color = Color.white;

        // 栏目按钮所在的一行：贴在标题下方靠左，横向排列“程序”“硬件”两个按钮。
        GameObject tabRow = new GameObject("TabRow", typeof(RectTransform), typeof(HorizontalLayoutGroup));
        tabRow.transform.SetParent(box.transform, false);
        RectTransform tabRowRect = tabRow.GetComponent<RectTransform>();
        tabRowRect.anchorMin = new Vector2(0f, 1f);
        tabRowRect.anchorMax = new Vector2(0f, 1f);
        tabRowRect.pivot = new Vector2(0f, 1f);
        tabRowRect.sizeDelta = new Vector2(600f, 60f);
        tabRowRect.anchoredPosition = new Vector2(40f, -108f);
        HorizontalLayoutGroup tabLayout = tabRow.GetComponent<HorizontalLayoutGroup>();
        tabLayout.spacing = 14f;
        tabLayout.childAlignment = TextAnchor.MiddleLeft;
        tabLayout.childControlWidth = false;
        tabLayout.childControlHeight = false;
        tabLayout.childForceExpandWidth = false;
        tabLayout.childForceExpandHeight = false;

        // “程序”栏目按钮和“硬件”栏目按钮。文字里的数量在 RefreshTabButtons 里按当前数据刷新。
        Button programTab = CreateButton("ProgramTabButton", tabRow.transform, "程序", font, 250f, 56f);
        Button hardwareTab = CreateButton("HardwareTabButton", tabRow.transform, "硬件", font, 250f, 56f);
        Text programLabel = programTab.GetComponentInChildren<Text>();
        if (programLabel != null) { programLabel.fontSize = 26; }
        Text hardwareLabel = hardwareTab.GetComponentInChildren<Text>();
        if (hardwareLabel != null) { hardwareLabel.fontSize = 26; }

        // 滚动区域：贴在栏目按钮下方、面板底部上方，左右各留 40px、底部留 30px、顶部让出标题和栏目按钮。
        GameObject scrollObject = new GameObject("ScrollView", typeof(RectTransform), typeof(ScrollRect));
        scrollObject.transform.SetParent(box.transform, false);
        RectTransform scrollRectTransform = scrollObject.GetComponent<RectTransform>();
        scrollRectTransform.anchorMin = Vector2.zero;
        scrollRectTransform.anchorMax = Vector2.one;
        scrollRectTransform.pivot = new Vector2(0.5f, 0.5f);
        scrollRectTransform.offsetMin = new Vector2(40f, 30f);
        scrollRectTransform.offsetMax = new Vector2(-40f, -180f);

        // Viewport 是滚动窗口，RectMask2D 会把滚出窗口的内容裁掉，不会显示到标题或按钮上。
        // 同时给 Viewport 挂一张全透明的 Image 并开启 raycastTarget：鼠标滚轮事件必须有能接收射线的图形才会触发，
        // 否则鼠标停在卡牌与卡牌之间的空白处滚动时，滚轮没有反应。全透明颜色看不见，只用来接鼠标。
        GameObject viewport = new GameObject("Viewport", typeof(RectTransform), typeof(RectMask2D), typeof(Image));
        viewport.transform.SetParent(scrollObject.transform, false);
        RectTransform viewportRect = viewport.GetComponent<RectTransform>();
        StretchFull(viewportRect);
        Image viewportImage = viewport.GetComponent<Image>();
        viewportImage.color = new Color(0f, 0f, 0f, 0f);
        viewportImage.raycastTarget = true;

        // 滚动组件接上 Viewport；Content 在 RefreshContent 里按当前栏目重新创建（程序栏目是网格，硬件栏目是竖排列表）。
        ScrollRect scroll = scrollObject.GetComponent<ScrollRect>();
        scroll.viewport = viewportRect;
        scroll.horizontal = false;
        scroll.vertical = true;
        scroll.movementType = ScrollRect.MovementType.Clamped; // 滚到顶/底就停住，不回弹
        scroll.scrollSensitivity = 30f;                        // 默认 1 太慢，调到 30 鼠标滚轮滑起来比较顺

        // “关闭”按钮：和标题“背包”同一行，放在面板右上角，不遮挡下面的列表内容。
        Button closeButton = CreateButton("CloseButton", box.transform, "关闭", font, 170f, 52f);
        RectTransform closeRect = closeButton.GetComponent<RectTransform>();
        closeRect.anchorMin = new Vector2(1f, 1f);
        closeRect.anchorMax = new Vector2(1f, 1f);
        closeRect.pivot = new Vector2(1f, 1f);
        closeRect.anchoredPosition = new Vector2(-30f, -25f);
        // 字号改小一点，适应 52px 高的按钮。
        Text closeLabel = closeButton.GetComponentInChildren<Text>();
        if (closeLabel != null)
        {
            closeLabel.fontSize = 26;
        }

        // 挂控制器并接好引用。
        BackpackPanelController controller = root.AddComponent<BackpackPanelController>();
        controller.closeButton = closeButton;
        controller.programTabButton = programTab;
        controller.hardwareTabButton = hardwareTab;
        controller.scrollRect = scroll;
        controller.currentTab = BackpackTab.Program;
        closeButton.onClick.AddListener(controller.OnCloseClicked);
        programTab.onClick.AddListener(controller.OnProgramTabClicked);
        hardwareTab.onClick.AddListener(controller.OnHardwareTabClicked);

        return controller;
    }

    /// <summary>
    /// 按当前栏目重建滚动列表的 Content 并生成对应内容。
    /// 调用时机：Open 打开面板前、玩家点击栏目按钮切换栏目时调用。
    /// 没有参数，也没有返回值。
    /// 副作用：销毁旧 Content，按栏目创建新的 Content（程序栏目用 3 列卡牌网格，硬件栏目用竖排列表），
    /// 并把 scrollRect.content 指向新 Content。
    /// 为什么要重建整个 Content 而不是只换子物体：程序栏目和硬件栏目需要的布局组件不同
    /// （GridLayoutGroup 网格 vs VerticalLayoutGroup 竖排），重建一个带对应布局的 Content 最干净，不会残留旧布局。
    /// </summary>
    void RefreshContent()
    {
        if (scrollRect == null)
        {
            return;
        }

        // 先销毁旧的 Content：先隐藏再销毁，布局组立刻就不会再管它。
        if (contentParent != null)
        {
            contentParent.gameObject.SetActive(false);
            Destroy(contentParent.gameObject);
            contentParent = null;
        }

        RectTransform viewportRect = scrollRect.viewport;
        if (viewportRect == null)
        {
            return;
        }

        GameObject content = new GameObject("Content", typeof(RectTransform));
        content.transform.SetParent(viewportRect, false);
        RectTransform contentRect = content.GetComponent<RectTransform>();
        contentRect.anchorMin = new Vector2(0f, 1f);
        contentRect.anchorMax = new Vector2(1f, 1f);
        contentRect.pivot = new Vector2(0.5f, 1f);
        contentRect.anchoredPosition = Vector2.zero;
        contentRect.sizeDelta = new Vector2(0f, 0f);

        // 根据栏目加对应的布局组件和自动撑高组件。
        ContentSizeFitter fitter = content.AddComponent<ContentSizeFitter>();
        fitter.verticalFit = ContentSizeFitter.FitMode.PreferredSize;
        fitter.horizontalFit = ContentSizeFitter.FitMode.Unconstrained;

        if (currentTab == BackpackTab.Program)
        {
            GridLayoutGroup grid = content.AddComponent<GridLayoutGroup>();
            grid.padding = new RectOffset(10, 10, 10, 10);
            grid.spacing = new Vector2(CardSpacing, CardSpacing);
            grid.cellSize = new Vector2(CardWidth, CardHeight);
            grid.constraint = GridLayoutGroup.Constraint.FixedColumnCount;
            grid.constraintCount = CardColumnCount;
            grid.childAlignment = TextAnchor.UpperCenter; // 一行不满 3 张时整体居中
        }
        else
        {
            VerticalLayoutGroup list = content.AddComponent<VerticalLayoutGroup>();
            list.padding = new RectOffset(10, 10, 10, 10);
            list.spacing = 12f;
            list.childAlignment = TextAnchor.UpperCenter;
            list.childControlWidth = true;   // 行宽度由布局组按 Content 宽度自动设置
            list.childControlHeight = true;  // 行高度由每行的 LayoutElement 指定
            list.childForceExpandWidth = true;
            list.childForceExpandHeight = false;
        }

        contentParent = content.transform;
        scrollRect.content = contentRect;

        // 按栏目生成具体内容。
        if (currentTab == BackpackTab.Program)
        {
            FillProgramTab();
        }
        else
        {
            FillHardwareTab();
        }
    }

    /// <summary>
    /// 生成程序栏目的内容：把程序库里的程序按名字合并，每种程序生成一张 250x375 的卡牌。
    /// 调用时机：RefreshContent 里当前栏目是程序栏目时调用。
    /// 没有参数，也没有返回值。副作用：在 contentParent 下新增若干卡牌和文字组件；程序库为空时生成一行提示。
    /// 为什么按名字合并同名程序：开局就有 5 张“运行指令”和 3 张“沙盒隔离”，合并成一张卡显示数量，卡面才不重复。
    /// </summary>
    void FillProgramTab()
    {
        if (GameManager.Instance == null)
        {
            CreateInfoRow("场景里没有 GameManager，无法读取背包内容。");
            return;
        }

        // 合并同名程序：名字相同的只生成一张卡，并记录数量。
        List<CardData> mergedCards = new List<CardData>(); // 每种程序的代表数据（第一张遇到的那张）
        List<int> mergedCounts = new List<int>();          // 和 mergedCards 下标一一对应的数量

        foreach (CardData card in GameManager.Instance.Deck)
        {
            if (card == null)
            {
                continue;
            }

            string cardKey = GetCardDisplayName(card);
            int foundIndex = -1;
            for (int i = 0; i < mergedCards.Count; i++)
            {
                if (GetCardDisplayName(mergedCards[i]) == cardKey)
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
            CreateCardItem(mergedCards[i], mergedCounts[i]);
        }

        if (mergedCards.Count == 0)
        {
            CreateInfoRow("还没有任何程序。");
        }
    }

    /// <summary>
    /// 生成一张只读的程序卡牌：背景 Image 用品质颜色，文字写名字×数量、消耗和效果描述。
    /// 调用时机：FillProgramTab 对每种程序调用一次。
    /// 参数 card：程序数据；参数 count：同名程序合并后的数量。
    /// 没有返回值。副作用：在 contentParent 下新增一张卡牌物体（不挂 Button，所以不可点击，保持只读）。
    /// </summary>
    void CreateCardItem(CardData card, int count)
    {
        Color qualityColor = GetRarityColor(card.rarity);

        GameObject cardObject = new GameObject("ProgramCard", typeof(RectTransform), typeof(Image));
        cardObject.transform.SetParent(contentParent, false);
        cardObject.GetComponent<Image>().color = qualityColor;

        // 品质颜色偏亮的背景（白卡、金卡）用深色字，蓝卡背景偏暗用白字，保证文字看得清。
        Color textColor = card.rarity == CardRarity.Rare ? Color.white : new Color(0.08f, 0.08f, 0.1f, 1f);

        string nameLine = GetCardDisplayName(card) + " ×" + count;
        string costLine = BuildCardCostText(card);
        string effectLine = BuildCardEffectText(card);

        Text text = CreateText("Text", cardObject.transform, nameLine + "\n" + costLine + "\n\n" + effectLine, GetFont(), 22, TextAnchor.MiddleCenter);
        text.color = textColor;
        RectTransform textRect = text.rectTransform;
        StretchFull(textRect);
        textRect.offsetMin = new Vector2(16f, 16f);
        textRect.offsetMax = new Vector2(-16f, -16f);
    }

    /// <summary>
    /// 生成硬件栏目的内容：把已获得的硬件逐行列出。
    /// 调用时机：RefreshContent 里当前栏目是硬件栏目时调用。
    /// 没有参数，也没有返回值。副作用：在 contentParent 下新增若干硬件行；没有硬件时生成一行提示。
    /// </summary>
    void FillHardwareTab()
    {
        if (GameManager.Instance == null)
        {
            CreateInfoRow("场景里没有 GameManager，无法读取背包内容。");
            return;
        }

        if (GameManager.Instance.Hardwares.Count == 0)
        {
            CreateInfoRow("还没有任何硬件。");
            return;
        }

        foreach (EquipmentData equipment in GameManager.Instance.Hardwares)
        {
            if (equipment == null)
            {
                continue;
            }
            CreateHardwareRow(equipment);
        }
    }

    /// <summary>
    /// 生成一行只读的纯提示文字，例如“还没有任何硬件。”或“场景里没有 GameManager”。
    /// 参数 text：要显示的文字。没有返回值。副作用：在 contentParent 下新增一行文字，行高 60。
    /// </summary>
    void CreateInfoRow(string text)
    {
        Text infoText = CreateText("InfoText", contentParent, text, GetFont(), 26, TextAnchor.MiddleCenter);
        infoText.color = new Color(0.75f, 0.78f, 0.85f, 1f);
        SetRowHeight(infoText.gameObject, 60f);
    }

    /// <summary>
    /// 生成一行硬件显示：显示名字、效果短句和背景描述。
    /// 参数 equipment：硬件数据。没有返回值。副作用：在 contentParent 下新增一行硬件条目。
    /// 注意：这里只读取 equipment 的数据，不修改，保证背包只读。
    /// </summary>
    void CreateHardwareRow(EquipmentData equipment)
    {
        GameObject row = new GameObject("HardwareRow", typeof(RectTransform), typeof(Image));
        row.transform.SetParent(contentParent, false);
        row.GetComponent<Image>().color = HardwareRowColor;
        SetRowHeight(row, 140f);

        string name = string.IsNullOrEmpty(equipment.equipmentName) ? "未命名硬件" : equipment.equipmentName;
        string effect = string.IsNullOrEmpty(equipment.effectText) ? "暂无效果说明" : equipment.effectText;
        string description = string.IsNullOrEmpty(equipment.description) ? "" : "\n" + equipment.description;

        string content = name + "（" + equipment.name + "）" + "\n效果：" + effect + description;
        Text text = CreateText("Text", row.transform, content, GetFont(), 26, TextAnchor.MiddleLeft);
        text.color = Color.white;
        RectTransform textRect = text.rectTransform;
        StretchFull(textRect);
        textRect.offsetMin = new Vector2(24f, 8f);
        textRect.offsetMax = new Vector2(-24f, -8f);
    }

    /// <summary>
    /// 刷新两个栏目按钮的文字数量和可点击状态：当前所在的栏目按钮不可点击并变灰，另一个按钮保持可点。
    /// 调用时机：Open 打开面板时、玩家点击栏目按钮切换后调用。
    /// 没有参数，也没有返回值。副作用：修改两个按钮的文字和 interactable，按钮的禁用色在 CreateButton 里已设为灰色。
    /// </summary>
    void RefreshTabButtons()
    {
        bool onProgram = currentTab == BackpackTab.Program;

        if (programTabButton != null)
        {
            int programCount = GameManager.Instance != null && GameManager.Instance.Deck != null ? GameManager.Instance.Deck.Count : 0;
            Text label = programTabButton.GetComponentInChildren<Text>();
            if (label != null)
            {
                label.text = "程序（" + programCount + " 张）";
            }
            programTabButton.interactable = !onProgram;
        }

        if (hardwareTabButton != null)
        {
            int hardwareCount = GameManager.Instance != null && GameManager.Instance.Hardwares != null ? GameManager.Instance.Hardwares.Count : 0;
            Text label = hardwareTabButton.GetComponentInChildren<Text>();
            if (label != null)
            {
                label.text = "硬件（" + hardwareCount + " 件）";
            }
            hardwareTabButton.interactable = onProgram;
        }
    }

    /// <summary>
    /// 点“程序”栏目按钮时调用。切到程序栏目并重建列表。
    /// 调用时机：玩家点击“程序（N 张）”按钮时由按钮事件调用；已经在程序栏目时按钮不可点所以不会走到这里。
    /// 没有参数，也没有返回值。副作用：currentTab 变 Program，列表重建为程序卡牌，按钮状态刷新。
    /// </summary>
    void OnProgramTabClicked()
    {
        if (currentTab == BackpackTab.Program)
        {
            return;
        }

        currentTab = BackpackTab.Program;
        RefreshContent();
        RefreshTabButtons();
        if (scrollRect != null)
        {
            scrollRect.verticalNormalizedPosition = 1f;
        }
    }

    /// <summary>
    /// 点“硬件”栏目按钮时调用。切到硬件栏目并重建列表。
    /// 调用时机：玩家点击“硬件（N 件）”按钮时由按钮事件调用；已经在硬件栏目时按钮不可点所以不会走到这里。
    /// 没有参数，也没有返回值。副作用：currentTab 变 Hardware，列表重建为硬件列表，按钮状态刷新。
    /// </summary>
    void OnHardwareTabClicked()
    {
        if (currentTab == BackpackTab.Hardware)
        {
            return;
        }

        currentTab = BackpackTab.Hardware;
        RefreshContent();
        RefreshTabButtons();
        if (scrollRect != null)
        {
            scrollRect.verticalNormalizedPosition = 1f;
        }
    }

    /// <summary>
    /// 把卡牌的算力/带宽消耗拼成一行文字。
    /// 参数 card：要显示消耗的卡牌。返回值：例如“算力 1”“算力 1 / 带宽 1”“无消耗”。
    /// 为什么把 0 费的资源省掉：比如“沙盒隔离”只花算力不花带宽，写“算力 1”比“算力 1 / 带宽 0”更清楚。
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
    /// 拼出程序的效果描述文字。
    /// 参数 card：要显示效果的程序。返回值：效果说明文字。
    /// 为什么优先用 description：设计者在卡牌资产里手动填好的描述通常更贴近玩法；
    /// description 为空时根据 effects 列表自动拼一句兜底说明，避免卡面上效果一栏空着。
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
                    // 设计者要求“毒”这个 buff 在界面上显示为“蠕虫”，所以这里也写“层蠕虫”。
                    parts.Add("施加 " + effect.amount + " 层蠕虫");
                    break;
                case CardEffectType.Draw:
                    // 玩家可见文字按命名规则统一用“程序”，所以这里写“抽 X 张程序”。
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
    /// 取卡牌显示用名字：优先用 cardName，空的话退回资产名，保证列表里不会出现空白名字。
    /// 参数 card：卡牌数据。返回值：用于显示和合并的名字。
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
    /// 根据程序品质返回卡牌背景颜色。
    /// 参数 rarity：程序品质。返回值：低级偏白、中级偏蓝、高级偏金。
    /// 为什么品质只靠背景图片的颜色区分：规则要求品质靠图片颜色区分，第 14 步接入卡牌外观后可以再换成美术图。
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
    /// 给列表行指定固定高度，并加上 LayoutElement 让 VerticalLayoutGroup 按这个高度排版。
    /// 参数 rowObject：要设置高度的行物体。参数 height：行高度（像素）。
    /// 没有返回值。副作用：修改行的 RectTransform 高度并添加/修改 LayoutElement。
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
    /// 取面板使用的统一字体。因为字体是在创建面板时传进来的，树上所有文字都共用同一个字体，
    /// 这里从标题或任意文字上取回即可；然后交给 GameFonts 确保拿到的是 SIMHEI，
    /// 如果场景里完全没有 SIMHEI 会打红色错误日志，而不是悄悄用内置字体。
    /// </summary>
    Font GetFont()
    {
        Text anyText = GetComponentInChildren<Text>(true);
        return GameFonts.GetFont(anyText != null ? anyText.font : null);
    }

    /// <summary>
    /// “关闭”按钮被点击时调用。只把整个背包面板隐藏，不改任何数据。
    /// 调用时机：玩家点面板右上角的“关闭”按钮时，由按钮事件调用。
    /// 没有参数，也没有返回值。副作用：面板物体隐藏，下次点背包时复用并刷新内容。
    /// </summary>
    void OnCloseClicked()
    {
        gameObject.SetActive(false);
    }

    /// <summary>
    /// 物体销毁时清掉静态实例引用，避免下次点背包拿到已经销毁的对象。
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
    /// 创建一个 Legacy Text 子物体，设好字体、字号、对齐和溢出方式。
    /// 参数 objectName：物体名字。参数 parent：挂在谁下面。参数 content：文字内容。
    /// 参数 font：字体，可以为 null。参数 fontSize：字号。参数 alignment：对齐方式。
    /// 返回值：生成好的文字组件。raycastTarget 设为 false，文字不挡鼠标。
    /// </summary>
    static Text CreateText(string objectName, Transform parent, string content, Font font, int fontSize, TextAnchor alignment)
    {
        GameObject textObject = new GameObject(objectName, typeof(RectTransform));
        textObject.transform.SetParent(parent, false);

        Text text = textObject.AddComponent<Text>();
        // 项目永久规则：所有文字统一使用 SIMHEI 字体，避免调用方传入 null 或旧字体。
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
    /// 参数 font：字体，可以为 null。参数 width、height：尺寸（锚点在按钮中心）。
    /// 返回值：生成好的按钮组件。
    /// 为什么颜色同时写进 Image 和 Button.colors：Button 启动后会用自己的 ColorBlock 覆盖 Image 颜色，只写一边会不对。
    /// 禁用色设为灰色：栏目按钮在当前栏目时会 interactable=false，这里让它在不可点时显示成灰色。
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
        // 不可点击时（当前所在的栏目按钮、或关闭按钮以外的禁用状态）显示成灰色。
        colors.disabledColor = TabDisabledColor;
        colors.fadeDuration = 0.1f;
        button.colors = colors;

        Text text = CreateText("Text", buttonObject.transform, label, font, 28, TextAnchor.MiddleCenter);
        StretchFull(text.rectTransform);
        return button;
    }

    /// <summary>
    /// 让 RectTransform 铺满父物体，四边不留空隙。
    /// 调用时机：创建遮罩、Viewport、卡牌文字、按钮文字时调用。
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
