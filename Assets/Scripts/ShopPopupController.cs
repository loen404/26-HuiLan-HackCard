// ============================================================================
// 文件名：ShopPopupController.cs
// 所在目录：Assets/Scripts/
// 负责什么：线上黑市（商店）弹窗（第 10 步 10-5 小步）。全代码动态生成，挂在传入 Canvas 的最上层：
//   - 半透明深色面板 1400x860，水平居中、在顶栏（80px）下方居中，四周露出背景，顶栏不遮挡；
//   - 第一行从左到右：3 张低级（白）程序卡 + 2 张中级（蓝）程序卡（每张 220x330，间距 24，整行居中）；
//   - 第二行：最左是一张高级（金）程序卡（左边缘对齐第一行左端）；最右是“移除程序”服务按钮（220x330，右边缘对齐第一行右端）；
//     中间 4 件硬件图标按 2x2 小方阵（每格 160x160、间距 12）居中、竖直与卡牌中线对齐；
//   - 程序卡：卡面显示名字、消耗、效果、价格（实时，买不起置灰、已购显示已购），悬停在上方弹出放大预览（330x495）；
//   - 硬件图标：只显示图标 + 悬停小窗（名字/档位/效果/描述/价格），点击购买；已购/买不起置灰并显示状态；
//   - 移除程序服务：按钮图（GameManager.shopRemoveServiceSprite，未拖则占位）+ 下方实时价格，悬停小窗显示效果与当前价格；
//     点击后价格够就弹出程序库选牌弹窗（CardPickerPopupController），选一张移除，价格 +20；
//   - 商品快照存 GameManager（EnsureShopSnapshot）：同一商店会话重新打开内容不变、只重置已购状态；每次进场删牌价格从 60 重新算。
// 和哪些脚本配合：GameManager（商品快照、信用点、程序库、硬件唯一规则、服务价格）、
//                 EquipmentTooltipController / EquipmentTooltipTrigger（硬件悬停小窗）、
//                 ShopServiceHoverTrigger（服务按钮悬停文字）、CardPickerPopupController（选要移除的程序）、
//                 CardTextBuilder（卡面文字）。
// 字体规则：所有文字统一走 GameFonts.GetFont（SIMHEI）。
// ============================================================================

using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// 线上黑市商店弹窗控制器。
/// </summary>
public class ShopPopupController : MonoBehaviour
{
    // ===== 布局常量（参考分辨率 1920x1080） =====
    private const float PanelWidth = 1400f;
    private const float PanelHeight = 860f;
    // 面板中心相对 Canvas 中心的 y 偏移：可用区是顶栏下方 80~1080，中线是 y=-40。
    private const float PanelCenterY = -40f;
    // 程序卡与服务按钮尺寸（2:3 比例）。
    private const float CardWidth = 220f;
    private const float CardHeight = 330f;
    private const float CardSpacing = 24f;
    // 硬件图标格子与间距（2x2 小方阵）。
    private const float HardwareCellSize = 160f;
    private const float HardwareCellSpacing = 12f;
    // 悬停放大预览尺寸。
    private const float PreviewWidth = 330f;
    private const float PreviewHeight = 495f;

    // 颜色。
    private static readonly Color PanelColor = new Color(0.05f, 0.07f, 0.1f, 0.82f); // 半透明深色，露出背景
    private static readonly Color CommonColor = new Color(0.92f, 0.92f, 0.92f, 1f);
    private static readonly Color RareColor = new Color(0.22f, 0.5f, 0.9f, 1f);
    private static readonly Color LegendaryColor = new Color(0.95f, 0.78f, 0.25f, 1f);
    private static readonly Color PriceColor = new Color(1f, 0.95f, 0.55f, 1f);     // 浅黄，和顶栏信用点一致
    private static readonly Color SoldColor = new Color(0.45f, 0.5f, 0.55f, 1f);
    private static readonly Color DisabledOverlay = new Color(0f, 0f, 0f, 0.55f);

    // 当前场景里的商店实例（复用同一个物体；场景切换销毁后自动清空）。
    private static ShopPopupController currentInstance;

    // 当前 Canvas 与字体。
    private Canvas shopCanvas;
    private Font shopFont;

    // 面板与内容容器。
    private RectTransform panelRoot;

    // 悬停放大预览（程序卡用），默认隐藏。
    private GameObject previewRoot;
    private Text previewTitle;
    private Text previewCost;
    private Text previewDesc;

    // 程序卡项（6 个）与硬件图标项（4 个），刷新时可重画状态。
    private class ProgramCardView
    {
        public int offerIndex;      // 对应 GameManager.shopProgramOffers 下标
        public Button button;       // 卡片按钮
        public Image background;    // 背景图（品质色）
        public Text label;          // 卡面文字
        public Text priceText;      // 价格文字（卡面底部）
        public GameObject soldOverlay; // 已购遮罩
        public Text soldText;       // 已购文字
    }
    private readonly List<ProgramCardView> programViews = new List<ProgramCardView>();

    private class HardwareCellView
    {
        public int offerIndex;      // 对应 GameManager.shopHardwareOffers 下标
        public Button button;       // 图标按钮
        public Image iconImage;     // 图标 Image
        public Text priceText;      // 底部价格文字
        public GameObject soldOverlay; // 已购/不可买遮罩
        public Text soldText;       // 遮罩文字
    }
    private readonly List<HardwareCellView> hardwareViews = new List<HardwareCellView>();

    // 移除程序服务按钮和它的价格文字。
    private Button removeServiceButton;
    private Text removeServicePriceText;
    private Text removeServiceLabel;

    // 本次商店会话标识（用于快照判断）。
    private string currentShopKey = "";

    /// <summary>
    /// 打开线上黑市商店弹窗。
    /// 调用时机：休息区点“进入线上黑市”、事件 N7 选“打开一次商店”，以及各自场景“继续游戏”恢复时调用。
    /// 参数 canvas：挂载 Canvas；参数 font：中文字体可为 null；参数 shopKey：本次商店会话标识（同一节点同一个 key）；
    /// 参数 sector：当前区域（决定硬件栏位档位）。
    /// 没有返回值。副作用：可能创建弹窗物体；生成/复用商店快照；刷新界面并显示在最上层。
    /// </summary>
    public static void Open(Canvas canvas, Font font, string shopKey, int sector)
    {
        if (canvas == null)
        {
            Debug.LogError("商店弹窗需要 Canvas 才能显示，但传入的 Canvas 为空。");
            return;
        }
        if (GameManager.Instance == null)
        {
            Debug.LogError("商店弹窗需要 GameManager 数据，但场景里没有 GameManager。");
            return;
        }

        if (currentInstance == null || currentInstance.gameObject == null)
        {
            currentInstance = Create(canvas.transform, font);
        }

        currentInstance.shopCanvas = canvas;
        currentInstance.shopFont = font;
        currentInstance.currentShopKey = shopKey;

        // 确保本次商店的快照存在（同 key 则只重置已购/删牌次数，换 key 才重新抽商品）。
        GameManager.Instance.EnsureShopSnapshot(shopKey, sector);

        currentInstance.RefreshAll();
        currentInstance.gameObject.SetActive(true);
        currentInstance.transform.SetAsLastSibling();
        // 顶栏放到最上面，保证露出且信用点可见。
        TopBarController topBar = GameObject.FindObjectOfType<TopBarController>();
        if (topBar != null)
        {
            topBar.transform.SetAsLastSibling();
        }
    }

    /// <summary>
    /// 关闭商店弹窗（不修改任何数据）。
    /// 调用时机：点关闭按钮、点面板外空白处，或进入战斗等场景切换前调用。
    /// </summary>
    public static void Close()
    {
        if (currentInstance != null)
        {
            EquipmentTooltipController.Hide();
            currentInstance.HidePreview();
            currentInstance.gameObject.SetActive(false);
        }
    }

    /// <summary>
    /// 判断当前商店是否正在显示。
    /// </summary>
    public static bool IsOpen
    {
        get { return currentInstance != null && currentInstance.gameObject.activeInHierarchy; }
    }

    /// <summary>
    /// 把正在显示的商店弹窗重新提到 Canvas 最上层（顶栏仍在最上面）。
    /// 调用时机：事件里选“打开商店”后，事件面板会刷新到结果阶段并可能把自己提到最上层，
    /// 这里在事件结果刷新完之后调用一次，保证商店盖在事件面板之上、顶栏露在最上面。
    /// 没有参数，也没有返回值。副作用：修改层级顺序。
    /// </summary>
    public static void BringToFront()
    {
        if (currentInstance == null || !currentInstance.gameObject.activeInHierarchy)
        {
            return;
        }
        currentInstance.transform.SetAsLastSibling();
        TopBarController topBar = GameObject.FindObjectOfType<TopBarController>();
        if (topBar != null)
        {
            topBar.transform.SetAsLastSibling();
        }
    }

    /// <summary>
    /// 动态搭出整个商店弹窗（只做一次）：全屏透明关闭层（不遮背景）+ 半透明面板 + 标题/关闭按钮 + 内容 + 悬停预览。
    /// 参数 parent：挂载父物体（Canvas Transform）；参数 font：中文字体。
    /// 返回值：创建好的控制器。
    /// </summary>
    static ShopPopupController Create(Transform parent, Font font)
    {
        // 根物体：整屏透明点击层（用来点击面板外部关闭商店；透明不遮住背景）。
        GameObject root = new GameObject("ShopPopup", typeof(RectTransform), typeof(Image));
        root.transform.SetParent(parent, false);
        RectTransform rootRect = root.GetComponent<RectTransform>();
        StretchFull(rootRect);
        Image rootImage = root.GetComponent<Image>();
        rootImage.color = new Color(0f, 0f, 0f, 0f);
        rootImage.raycastTarget = true;

        // 第 14 步美术接入：在黑市弹窗最底层铺一张全屏黑市背景图（bg_shop），铺满整屏，上面再盖半透明面板和商品。
        GameBackgrounds.CreateFullScreenBackground(root.GetComponentInParent<Canvas>(), GameBackgrounds.Shop, 0);
        // 由于背景是挂在 Canvas 下的独立物体，层级要放到商店根物体下面（也就是被商店根物体挡住/在它之下），
        // 这里改为直接把背景挂到 root 下作为第一个子物体，保证背景只在商店打开时显示。
        Transform sceneBg = root.transform.parent != null ? root.transform.parent.Find("SceneBackgroundImage") : null;
        if (sceneBg != null)
        {
            sceneBg.SetParent(root.transform, false);
            sceneBg.SetAsFirstSibling();
        }

        ShopPopupController controller = root.AddComponent<ShopPopupController>();
        Button outerCloseButton = root.AddComponent<Button>();
        outerCloseButton.transition = Selectable.Transition.None;
        outerCloseButton.onClick.AddListener(Close);

        // 半透明面板：1400x860，居中偏下（让出顶栏）。
        GameObject panel = new GameObject("Panel", typeof(RectTransform), typeof(Image));
        panel.transform.SetParent(root.transform, false);
        RectTransform panelRect = panel.GetComponent<RectTransform>();
        panelRect.anchorMin = new Vector2(0.5f, 0.5f);
        panelRect.anchorMax = new Vector2(0.5f, 0.5f);
        panelRect.pivot = new Vector2(0.5f, 0.5f);
        panelRect.sizeDelta = new Vector2(PanelWidth, PanelHeight);
        panelRect.anchoredPosition = new Vector2(0f, PanelCenterY);
        Image panelImage = panel.GetComponent<Image>();
        panelImage.color = PanelColor;
        panelImage.raycastTarget = true; // 挡住点击，避免点面板穿透到外层关闭层
        // 给面板挂一个不响应点击的 Button 做“点击拦截”：Unity 的点击事件只会交给层级中第一个能处理的物体，
        // 这样点在面板上不会冒泡到外层关闭层把商店关掉。
        Button panelClickBlocker = panel.AddComponent<Button>();
        panelClickBlocker.targetGraphic = panelImage;
        panelClickBlocker.transition = Selectable.Transition.None;
        controller.panelRoot = panelRect;

        // 标题。
        Text title = CreateText("Title", panel.transform, "线上黑市", font, 40, TextAnchor.MiddleCenter);
        RectTransform titleRect = title.rectTransform;
        titleRect.anchorMin = new Vector2(0.5f, 1f);
        titleRect.anchorMax = new Vector2(0.5f, 1f);
        titleRect.pivot = new Vector2(0.5f, 1f);
        titleRect.sizeDelta = new Vector2(600f, 56f);
        titleRect.anchoredPosition = new Vector2(0f, -12f);
        title.color = new Color(0.95f, 0.98f, 1f, 1f);

        // 右上角“离开黑市”按钮。
        Button closeButton = CreateButton("CloseButton", panel.transform, "离开黑市", font, 170f, 48f);
        RectTransform closeRect = closeButton.GetComponent<RectTransform>();
        closeRect.anchorMin = new Vector2(1f, 1f);
        closeRect.anchorMax = new Vector2(1f, 1f);
        closeRect.pivot = new Vector2(1f, 1f);
        closeRect.anchoredPosition = new Vector2(-20f, -14f);
        Text closeLabel = closeButton.GetComponentInChildren<Text>();
        if (closeLabel != null) { closeLabel.fontSize = 24; }
        closeButton.onClick.AddListener(Close);

        // 内容区（第一行 5 张程序卡，第二行 金卡 + 硬件 2x2 + 服务按钮）。
        controller.BuildProgramRow(panel.transform, font);
        controller.BuildSecondRow(panel.transform, font);
        controller.BuildPreview(root.transform, font);

        return controller;
    }

    /// <summary>
    /// 构建第一行：3 张低级 + 2 张中级程序卡，整行宽 5*220+4*24=1196，水平居中，中心 y=+170（面板本地坐标）。
    /// </summary>
    void BuildProgramRow(Transform panel, Font font)
    {
        float rowWidth = 5f * CardWidth + 4f * CardSpacing;
        float startX = -rowWidth / 2f;
        for (int i = 0; i < 5; i++)
        {
            float x = startX + CardWidth / 2f + i * (CardWidth + CardSpacing);
            CreateProgramCard(panel, font, i, new Vector2(x, 170f));
        }
    }

    /// <summary>
    /// 构建第二行：金卡（offerIndex=5）左对齐第一行左端；服务按钮右对齐第一行右端；中间 4 硬件 2x2 居中。
    /// 第一行左端 x = -1196/2 = -598，右端 x = +598；第二行中心 y = -190。
    /// </summary>
    void BuildSecondRow(Transform panel, Font font)
    {
        float rowWidth = 5f * CardWidth + 4f * CardSpacing;
        float leftEdge = -rowWidth / 2f;
        float rightEdge = rowWidth / 2f;

        // 高级程序（下标 5）。
        float goldX = leftEdge + CardWidth / 2f;
        CreateProgramCard(panel, font, 5, new Vector2(goldX, -190f));

        // 服务按钮：右边缘对齐第一行最后一张卡的右边缘。
        float serviceX = rightEdge - CardWidth / 2f;
        BuildRemoveServiceButton(panel, font, new Vector2(serviceX, -190f));

        // 中间空间：从 leftEdge+CardWidth+CardSpacing 到 rightEdge-CardWidth-CardSpacing，居中放 2x2 硬件。
        float hardwareBlockWidth = 2f * HardwareCellSize + HardwareCellSpacing;
        float hardwareCenterY = -190f;
        for (int i = 0; i < 4; i++)
        {
            int col = i % 2;
            int row = i / 2;
            float x = (col - 0.5f) * (HardwareCellSize + HardwareCellSpacing);
            float y = hardwareCenterY + (0.5f - row) * (HardwareCellSize + HardwareCellSpacing);
            CreateHardwareCell(panel, font, i, new Vector2(x, y));
        }
    }

    /// <summary>
    /// 创建一张程序商品卡（220x330）：背景按品质上色，文字显示名字/消耗/效果/价格，点击购买，悬停在上方显示放大预览。
    /// 参数 offerIndex：对应 GameManager.shopProgramOffers 下标；参数 pos：面板内位置。
    /// </summary>
    void CreateProgramCard(Transform panel, Font font, int offerIndex, Vector2 pos)
    {
        GameObject card = new GameObject("ProgramOffer" + offerIndex, typeof(RectTransform), typeof(Image), typeof(Button));
        card.transform.SetParent(panel, false);
        RectTransform rect = card.GetComponent<RectTransform>();
        rect.anchorMin = new Vector2(0.5f, 0.5f);
        rect.anchorMax = new Vector2(0.5f, 0.5f);
        rect.pivot = new Vector2(0.5f, 0.5f);
        rect.sizeDelta = new Vector2(CardWidth, CardHeight);
        rect.anchoredPosition = pos;

        Image bg = card.GetComponent<Image>();
        // 卡面接入方案 B 后，按钮底板设为透明（只接收点击），实际卡面由 RefreshAll 里调用 CardFaceBuilder 画成子物体 CardFace。
        bg.color = new Color(1f, 1f, 1f, 0f);

        Button button = card.GetComponent<Button>();
        button.targetGraphic = bg;
        int capturedIndex = offerIndex;
        button.onClick.AddListener(() => OnProgramCardClicked(capturedIndex));

        // 旧的纯文字 Label 不再使用（保留物体但隐藏，避免影响 layout/测试查找）。
        Text label = CreateText("Label", card.transform, "", font, 18, TextAnchor.MiddleCenter);
        StretchFull(label.rectTransform);
        label.rectTransform.offsetMin = new Vector2(12f, 40f);
        label.rectTransform.offsetMax = new Vector2(-12f, -12f);
        label.horizontalOverflow = HorizontalWrapMode.Wrap;
        label.verticalOverflow = VerticalWrapMode.Truncate;
        label.gameObject.SetActive(false);

        // 卡面底部价格文字（用浅黄色，因为改卡面后底部是深色面板）。
        Text priceText = CreateText("PriceText", card.transform, "", font, 20, TextAnchor.MiddleCenter);
        RectTransform priceRect = priceText.rectTransform;
        priceRect.anchorMin = new Vector2(0f, 0f);
        priceRect.anchorMax = new Vector2(1f, 0f);
        priceRect.pivot = new Vector2(0.5f, 0f);
        priceRect.sizeDelta = new Vector2(0f, 32f);
        priceRect.anchoredPosition = new Vector2(0f, 6f);
        priceText.color = PriceColor;

        // 已购/买不起遮罩。
        GameObject overlay = new GameObject("SoldOverlay", typeof(RectTransform), typeof(Image));
        overlay.transform.SetParent(card.transform, false);
        StretchFull(overlay.GetComponent<RectTransform>());
        overlay.GetComponent<Image>().color = DisabledOverlay;
        overlay.GetComponent<Image>().raycastTarget = false;
        Text soldText = CreateText("SoldText", overlay.transform, "", font, 26, TextAnchor.MiddleCenter);
        StretchFull(soldText.rectTransform);
        soldText.color = Color.white;
        overlay.SetActive(false);

        // 悬停预览触发器（用一个简单结构：独立小组件复用 HandCardHoverTrigger？这里直接绑在按钮上的监听器不够，
        // 所以用 EquipmentTooltipTrigger 不合适；改为在卡片上挂 EventTrigger 太重，使用小内联组件由本文件提供）。
        // 这里使用 ShopCardHoverTrigger（在本文件底部定义）来通知预览。
        ShopCardHoverTrigger hover = card.AddComponent<ShopCardHoverTrigger>();
        hover.Bind(offerIndex, this);

        ProgramCardView view = new ProgramCardView
        {
            offerIndex = offerIndex,
            button = button,
            background = bg,
            label = label,
            priceText = priceText,
            soldOverlay = overlay,
            soldText = soldText
        };
        programViews.Add(view);
    }

    /// <summary>
    /// 创建一个硬件商品图标格（160x160）：只显示图标（或占位“硬”），底部小字价格，点击购买，悬停显示 EquipmentTooltipController 小窗。
    /// 参数 offerIndex：对应 GameManager.shopHardwareOffers 下标；参数 pos：面板内位置。
    /// </summary>
    void CreateHardwareCell(Transform panel, Font font, int offerIndex, Vector2 pos)
    {
        GameObject cell = new GameObject("HardwareOffer" + offerIndex, typeof(RectTransform), typeof(Image), typeof(Button));
        cell.transform.SetParent(panel, false);
        RectTransform rect = cell.GetComponent<RectTransform>();
        rect.anchorMin = new Vector2(0.5f, 0.5f);
        rect.anchorMax = new Vector2(0.5f, 0.5f);
        rect.pivot = new Vector2(0.5f, 0.5f);
        rect.sizeDelta = new Vector2(HardwareCellSize, HardwareCellSize);
        rect.anchoredPosition = pos;

        Image bg = cell.GetComponent<Image>();
        bg.color = new Color(0.14f, 0.2f, 0.28f, 0.9f);

        Button button = cell.GetComponent<Button>();
        button.targetGraphic = bg;
        int capturedIndex = offerIndex;
        button.onClick.AddListener(() => OnHardwareCellClicked(capturedIndex));

        // 图标 Image（有图用图，无图显示“硬”字占位）。
        GameObject iconObj = new GameObject("Icon", typeof(RectTransform), typeof(Image));
        iconObj.transform.SetParent(cell.transform, false);
        RectTransform iconRect = iconObj.GetComponent<RectTransform>();
        StretchFull(iconRect);
        iconRect.offsetMin = new Vector2(6f, 24f);
        iconRect.offsetMax = new Vector2(-6f, -6f);
        Image iconImage = iconObj.GetComponent<Image>();
        iconImage.raycastTarget = false;
        iconImage.preserveAspect = true;
        Text placeholder = CreateText("Placeholder", iconObj.transform, "硬", font, 44, TextAnchor.MiddleCenter);
        StretchFull(placeholder.rectTransform);
        placeholder.color = new Color(0.7f, 0.85f, 0.95f, 1f);

        // 底部价格文字。
        Text priceText = CreateText("PriceText", cell.transform, "", font, 18, TextAnchor.MiddleCenter);
        RectTransform priceRect = priceText.rectTransform;
        priceRect.anchorMin = new Vector2(0f, 0f);
        priceRect.anchorMax = new Vector2(1f, 0f);
        priceRect.pivot = new Vector2(0.5f, 0f);
        priceRect.sizeDelta = new Vector2(0f, 24f);
        priceRect.anchoredPosition = new Vector2(0f, 2f);
        priceText.color = PriceColor;

        // 已购/买不起遮罩。
        GameObject overlay = new GameObject("SoldOverlay", typeof(RectTransform), typeof(Image));
        overlay.transform.SetParent(cell.transform, false);
        StretchFull(overlay.GetComponent<RectTransform>());
        overlay.GetComponent<Image>().color = DisabledOverlay;
        overlay.GetComponent<Image>().raycastTarget = false;
        Text soldText = CreateText("SoldText", overlay.transform, "", font, 24, TextAnchor.MiddleCenter);
        StretchFull(soldText.rectTransform);
        soldText.color = Color.white;
        overlay.SetActive(false);

        // 悬停说明小窗（绑定当前硬件，显示价格）。
        EquipmentTooltipTrigger tooltip = cell.AddComponent<EquipmentTooltipTrigger>();
        tooltip.Bind(null, null, true);
        tooltip.enabled = false; // 等刷新时再绑定真实数据

        HardwareCellView view = new HardwareCellView
        {
            offerIndex = offerIndex,
            button = button,
            iconImage = iconImage,
            priceText = priceText,
            soldOverlay = overlay,
            soldText = soldText
        };
        // 把占位文字、tooltip 存在 iconImage 的父子关系里，刷新时按数据更新。
        view.iconImage.gameObject.name = "Icon";
        hardwareViews.Add(view);
        // 暂存 placeholder 以便刷新时显隐（用名字找）。
    }

    /// <summary>
    /// 创建“移除程序”服务按钮（220x330，2:3）：按钮图用 GameManager.shopRemoveServiceSprite（无图则深色占位 + 文字），
    /// 下方显示实时价格；悬停小窗显示效果和当前价格；点击弹出程序库选牌弹窗。
    /// </summary>
    void BuildRemoveServiceButton(Transform panel, Font font, Vector2 pos)
    {
        GameObject buttonObj = new GameObject("RemoveServiceButton", typeof(RectTransform), typeof(Image), typeof(Button));
        buttonObj.transform.SetParent(panel, false);
        RectTransform rect = buttonObj.GetComponent<RectTransform>();
        rect.anchorMin = new Vector2(0.5f, 0.5f);
        rect.anchorMax = new Vector2(0.5f, 0.5f);
        rect.pivot = new Vector2(0.5f, 0.5f);
        rect.sizeDelta = new Vector2(CardWidth, CardHeight);
        rect.anchoredPosition = pos;

        Image image = buttonObj.GetComponent<Image>();
        image.color = Color.white;
        if (GameManager.Instance != null && GameManager.Instance.shopRemoveServiceSprite != null)
        {
            image.sprite = GameManager.Instance.shopRemoveServiceSprite;
            image.preserveAspect = true;
            removeServiceLabel = null;
        }
        else
        {
            image.color = new Color(0.2f, 0.3f, 0.4f, 0.95f);
            removeServiceLabel = CreateText("Label", buttonObj.transform, "移除程序\n服务", font, 30, TextAnchor.MiddleCenter);
            StretchFull(removeServiceLabel.rectTransform);
            removeServiceLabel.color = Color.white;
        }

        Button button = buttonObj.GetComponent<Button>();
        button.targetGraphic = image;
        button.onClick.AddListener(OnRemoveServiceClicked);
        removeServiceButton = button;

        // 下方实时价格。
        removeServicePriceText = CreateText("PriceText", panel, "", font, 22, TextAnchor.MiddleCenter);
        RectTransform priceRect = removeServicePriceText.rectTransform;
        priceRect.anchorMin = new Vector2(0.5f, 0.5f);
        priceRect.anchorMax = new Vector2(0.5f, 0.5f);
        priceRect.pivot = new Vector2(0.5f, 0.5f);
        priceRect.sizeDelta = new Vector2(260f, 32f);
        priceRect.anchoredPosition = new Vector2(pos.x, pos.y - CardHeight / 2f - 22f);
        removeServicePriceText.color = PriceColor;

        // 悬停说明小窗。
        ShopServiceHoverTrigger hover = buttonObj.AddComponent<ShopServiceHoverTrigger>();
        hover.Bind(() =>
            "移除程序服务\n效果：从程序库里永久移除一张程序。\n当前价格："
            + (GameManager.Instance != null ? GameManager.Instance.GetRemoveServicePrice() : 0) + " 信用点",
            GetComponentInParent<Canvas>());
    }

    /// <summary>
    /// 创建悬停放大预览面板（330x495，默认隐藏，放在 Canvas 最上层）。
    /// </summary>
    void BuildPreview(Transform root, Font font)
    {
        previewRoot = new GameObject("ShopCardPreview", typeof(RectTransform), typeof(Image));
        previewRoot.transform.SetParent(root, false);
        RectTransform rect = previewRoot.GetComponent<RectTransform>();
        rect.anchorMin = new Vector2(0.5f, 0.5f);
        rect.anchorMax = new Vector2(0.5f, 0.5f);
        rect.pivot = new Vector2(0.5f, 0.5f);
        rect.sizeDelta = new Vector2(PreviewWidth, PreviewHeight);
        rect.anchoredPosition = new Vector2(0f, 80f);
        Image bg = previewRoot.GetComponent<Image>();
        // 透明底板 + 卡面（方案 B 由 CardFaceBuilder 在 ShowPreviewForOffer 里画成子物体 CardFace）。
        bg.color = new Color(1f, 1f, 1f, 0f);
        bg.raycastTarget = false;

        previewRoot.SetActive(false);
    }

    /// <summary>
    /// 刷新整个商店界面（6 张程序卡、4 个硬件格、服务按钮价格/可点状态）。
    /// 调用时机：Open 打开时、每次购买成功后、删牌成功后。
    /// </summary>
    public void RefreshAll()
    {
        GameManager gm = GameManager.Instance;
        if (gm == null)
        {
            return;
        }

        // ---- 程序卡 ----
        for (int i = 0; i < programViews.Count; i++)
        {
            ProgramCardView view = programViews[i];
            int idx = view.offerIndex;
            CardData card = idx < gm.shopProgramOffers.Count ? gm.shopProgramOffers[idx] : null;
            bool sold = idx < gm.shopProgramSold.Count && gm.shopProgramSold[idx];
            if (card == null)
            {
                view.button.gameObject.SetActive(false);
                continue;
            }
            view.button.gameObject.SetActive(true);
            // 卡片接入方案 B：用 CardFaceBuilder 画完整卡面（卡图 + 品质基底 + 名字 + 两颗菱形费用 + 描述）。
            CardFaceBuilder.BuildCardFace(view.button.transform, card, CardWidth, CardHeight, shopFont, true, null, null, null);
            // 把价格文字和已购/买不起遮罩重新提到最上层，保证它们盖在卡面之上。
            if (view.priceText != null) { view.priceText.transform.SetAsLastSibling(); }
            if (view.soldOverlay != null) { view.soldOverlay.transform.SetAsLastSibling(); }

            int price = GetProgramPrice(card.rarity);
            view.priceText.text = "价格 " + price;
            view.priceText.color = PriceColor;

            if (sold)
            {
                view.soldOverlay.SetActive(true);
                view.soldText.text = "已购";
                view.button.interactable = false;
            }
            else if (gm.Credits < price)
            {
                view.soldOverlay.SetActive(true);
                view.soldText.text = "信用点不足";
                view.button.interactable = false;
            }
            else
            {
                view.soldOverlay.SetActive(false);
                view.button.interactable = true;
            }
        }

        // ---- 硬件格 ----
        for (int i = 0; i < hardwareViews.Count; i++)
        {
            HardwareCellView view = hardwareViews[i];
            int idx = view.offerIndex;
            EquipmentData equipment = idx < gm.shopHardwareOffers.Count ? gm.shopHardwareOffers[idx] : null;
            bool sold = idx < gm.shopHardwareSold.Count && gm.shopHardwareSold[idx];
            if (equipment == null)
            {
                // 该栏位抽光了：留空（隐藏格子）。
                view.button.gameObject.SetActive(false);
                continue;
            }
            view.button.gameObject.SetActive(true);

            // 图标：有图用图，无图显示“硬”字占位。
            Text placeholder = view.iconImage.GetComponentInChildren<Text>(true);
            if (equipment.iconSprite != null)
            {
                view.iconImage.sprite = equipment.iconSprite;
                view.iconImage.color = Color.white;
                if (placeholder != null) { placeholder.gameObject.SetActive(false); }
            }
            else
            {
                view.iconImage.sprite = null;
                view.iconImage.color = new Color(0f, 0f, 0f, 0f);
                if (placeholder != null) { placeholder.gameObject.SetActive(true); }
            }

            view.priceText.text = equipment.price + " 信用点";
            view.priceText.color = PriceColor;

            if (sold)
            {
                view.soldOverlay.SetActive(true);
                view.soldText.text = "已购";
                view.button.interactable = false;
            }
            else if (gm.Credits < equipment.price)
            {
                view.soldOverlay.SetActive(true);
                view.soldText.text = "信用点不足";
                view.button.interactable = false;
            }
            else
            {
                view.soldOverlay.SetActive(false);
                view.button.interactable = true;
            }

            // 重新绑定悬停说明（内容可能变化）。
            EquipmentTooltipTrigger trigger = view.button.GetComponent<EquipmentTooltipTrigger>();
            if (trigger != null)
            {
                trigger.enabled = true;
                trigger.Bind(equipment, shopCanvas != null ? shopCanvas : GetComponentInParent<Canvas>(), true);
            }
        }

        // ---- 移除程序服务 ----
        if (removeServiceButton != null && removeServicePriceText != null)
        {
            int servicePrice = gm.GetRemoveServicePrice();
            removeServicePriceText.text = "移除程序  " + servicePrice + " 信用点";
            bool canAfford = gm.Credits >= servicePrice;
            bool hasDeck = gm.Deck != null && gm.Deck.Count > 0;
            removeServiceButton.interactable = canAfford && hasDeck;
            if (!canAfford)
            {
                removeServicePriceText.color = new Color(0.85f, 0.45f, 0.45f, 1f);
            }
            else if (!hasDeck)
            {
                removeServicePriceText.color = new Color(0.85f, 0.65f, 0.45f, 1f);
            }
            else
            {
                removeServicePriceText.color = PriceColor;
            }
        }
    }

    /// <summary>程序卡价格（按品质固定：低级 60 / 中级 120 / 高级 180）。</summary>
    static int GetProgramPrice(CardRarity rarity)
    {
        if (rarity == CardRarity.Legendary) { return 180; }
        if (rarity == CardRarity.Rare) { return 120; }
        return 60;
    }

    /// <summary>品质颜色。</summary>
    static Color GetRarityColor(CardRarity rarity)
    {
        if (rarity == CardRarity.Legendary) { return LegendaryColor; }
        if (rarity == CardRarity.Rare) { return RareColor; }
        return CommonColor;
    }

    /// <summary>点击一张程序卡：信用点够且未购买则扣钱并加入程序库。</summary>
    void OnProgramCardClicked(int offerIndex)
    {
        GameManager gm = GameManager.Instance;
        if (gm == null || offerIndex < 0 || offerIndex >= gm.shopProgramOffers.Count) { return; }
        if (gm.shopProgramSold[offerIndex]) { return; }
        CardData card = gm.shopProgramOffers[offerIndex];
        if (card == null) { return; }
        int price = GetProgramPrice(card.rarity);
        if (gm.Credits < price)
        {
            return;
        }
        gm.Credits -= price;
        gm.Deck.Add(card);
        gm.shopProgramSold[offerIndex] = true;
        Debug.Log("商店购买程序【" + card.cardName + "】，花费 " + price + " 信用点。");
        RefreshAll();
    }

    /// <summary>点击一个硬件格：信用点够、未购买且未拥有则扣钱并加入硬件列表。</summary>
    void OnHardwareCellClicked(int offerIndex)
    {
        GameManager gm = GameManager.Instance;
        if (gm == null || offerIndex < 0 || offerIndex >= gm.shopHardwareOffers.Count) { return; }
        if (gm.shopHardwareSold[offerIndex]) { return; }
        EquipmentData equipment = gm.shopHardwareOffers[offerIndex];
        if (equipment == null || gm.HasHardware(equipment)) { return; }
        if (gm.Credits < equipment.price)
        {
            return;
        }
        gm.Credits -= equipment.price;
        gm.Hardwares.Add(equipment);
        gm.shopHardwareSold[offerIndex] = true;
        Debug.Log("商店购买硬件【" + equipment.equipmentName + "】，花费 " + equipment.price + " 信用点。");
        RefreshAll();
    }

    /// <summary>
    /// 点击“移除程序”服务：扣当前价格，弹出程序库选牌弹窗（允许取消），选一张后从程序库移除，删牌次数 +1（下次价格 +20）。
    /// </summary>
    void OnRemoveServiceClicked()
    {
        GameManager gm = GameManager.Instance;
        if (gm == null || gm.Deck == null || gm.Deck.Count == 0)
        {
            return;
        }
        int price = gm.GetRemoveServicePrice();
        if (gm.Credits < price)
        {
            return;
        }
        Canvas canvas = shopCanvas != null ? shopCanvas : GetComponentInParent<Canvas>();
        CardPickerPopupController.Open(canvas, shopFont, "选择要移除的程序", "花 " + price + " 信用点移除一张程序。",
            (CardData picked) =>
            {
                if (picked == null || GameManager.Instance == null) { return; }
                if (GameManager.Instance.Deck.Remove(picked))
                {
                    GameManager.Instance.Credits -= price;
                    GameManager.Instance.shopRemoveServiceUsedCount++;
                    Debug.Log("商店移除程序【" + picked.cardName + "】，花费 " + price + " 信用点。");
                    RefreshAll();
                }
            },
            null, true);
    }

    // ===== 悬停预览（由 ShopCardHoverTrigger 调用） =====

    /// <summary>鼠标进入某张程序卡：在卡片上方显示放大预览（330x495）。</summary>
    public void ShowPreviewForOffer(int offerIndex)
    {
        GameManager gm = GameManager.Instance;
        if (gm == null || previewRoot == null || offerIndex < 0 || offerIndex >= gm.shopProgramOffers.Count) { return; }
        CardData card = gm.shopProgramOffers[offerIndex];
        if (card == null) { return; }

        // 卡片接入方案 B：悬停预览用 CardFaceBuilder 画完整卡面，并在卡面底部补一行价格。
        RectTransform previewRect = previewRoot.GetComponent<RectTransform>();
        CardFaceBuilder.BuildCardFace(previewRoot.transform, card, PreviewWidth, PreviewHeight, shopFont, true, null, null, null);
        // 每次显示前先清掉上一次的价格文字，避免预览面板里越积越多。
        Transform oldPrice = previewRoot.transform.Find("PreviewPrice");
        if (oldPrice != null)
        {
            oldPrice.name = "PreviewPrice_Old";
            oldPrice.gameObject.SetActive(false);
            Destroy(oldPrice.gameObject);
        }
        // 在预览面板底部加一行价格文字（放在 CardFace 之上）。
        Text previewPrice = CreateText("PreviewPrice", previewRoot.transform, "价格 " + GetProgramPrice(card.rarity) + " 信用点", shopFont, 24, TextAnchor.MiddleCenter);
        RectTransform priceRect = previewPrice.rectTransform;
        priceRect.anchorMin = new Vector2(0f, 0f);
        priceRect.anchorMax = new Vector2(1f, 0f);
        priceRect.pivot = new Vector2(0.5f, 0f);
        priceRect.sizeDelta = new Vector2(0f, 36f);
        priceRect.anchoredPosition = new Vector2(0f, 36f);
        previewPrice.color = PriceColor;

        // 把预览摆到对应卡片的正上方（按卡片在面板内的本地 x 换算到 Canvas 本地坐标）。
        if (offerIndex < programViews.Count)
        {
            RectTransform canvasRect = GetComponentInParent<Canvas>().GetComponent<RectTransform>();
            RectTransform cardRect = programViews[offerIndex].button.GetComponent<RectTransform>();
            if (canvasRect != null && cardRect != null)
            {
                Vector3 world = cardRect.TransformPoint(cardRect.rect.center);
                Vector3 local = canvasRect.InverseTransformPoint(world);
                float x = Mathf.Clamp(local.x, canvasRect.rect.xMin + PreviewWidth / 2f + 10f, canvasRect.rect.xMax - PreviewWidth / 2f - 10f);
                float y = Mathf.Clamp(local.y + CardHeight / 2f + PreviewHeight / 2f + 12f,
                    canvasRect.rect.yMin + PreviewHeight / 2f + 10f, canvasRect.rect.yMax - PreviewHeight / 2f - 10f);
                previewRect.anchoredPosition = new Vector2(x, y);
            }
        }

        previewRoot.SetActive(true);
        previewRoot.transform.SetAsLastSibling();
    }

    /// <summary>隐藏程序卡放大预览。</summary>
    public void HidePreview()
    {
        if (previewRoot != null)
        {
            previewRoot.SetActive(false);
        }
    }

    /// <summary>物体销毁时清空静态引用。</summary>
    void OnDestroy()
    {
        if (currentInstance == this)
        {
            currentInstance = null;
        }
        EquipmentTooltipController.Hide();
    }

    // ===== 界面构建辅助 =====

    /// <summary>创建一个 Legacy Text 子物体（SIMHEI 字体，不挡鼠标）。</summary>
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

    /// <summary>创建一个深色按钮（带居中文字）。</summary>
    static Button CreateButton(string objectName, Transform parent, string label, Font font, float width, float height)
    {
        GameObject buttonObject = new GameObject(objectName, typeof(RectTransform), typeof(Image), typeof(Button));
        buttonObject.transform.SetParent(parent, false);
        RectTransform rect = buttonObject.GetComponent<RectTransform>();
        rect.sizeDelta = new Vector2(width, height);
        Image image = buttonObject.GetComponent<Image>();
        image.color = new Color(0.12f, 0.2f, 0.28f, 0.95f);
        Button button = buttonObject.GetComponent<Button>();
        button.targetGraphic = image;
        Text text = CreateText("Text", buttonObject.transform, label, font, 26, TextAnchor.MiddleCenter);
        StretchFull(text.rectTransform);
        return button;
    }

    /// <summary>让 RectTransform 铺满父物体。</summary>
    static void StretchFull(RectTransform rect)
    {
        rect.anchorMin = Vector2.zero;
        rect.anchorMax = Vector2.one;
        rect.pivot = new Vector2(0.5f, 0.5f);
        rect.offsetMin = Vector2.zero;
        rect.offsetMax = Vector2.zero;
    }
}

/// <summary>
/// 商店程序卡的鼠标悬停触发器：进入/每帧/移出时通知 ShopPopupController 显示/隐藏放大预览。
/// </summary>
public class ShopCardHoverTrigger : MonoBehaviour, UnityEngine.EventSystems.IPointerEnterHandler, UnityEngine.EventSystems.IPointerExitHandler
{
    private int offerIndex;
    private ShopPopupController owner;
    private bool hovering;

    public void Bind(int index, ShopPopupController controller)
    {
        offerIndex = index;
        owner = controller;
        hovering = false;
    }

    public void OnPointerEnter(UnityEngine.EventSystems.PointerEventData eventData)
    {
        hovering = true;
        if (owner != null) { owner.ShowPreviewForOffer(offerIndex); }
    }

    public void OnPointerExit(UnityEngine.EventSystems.PointerEventData eventData)
    {
        hovering = false;
        if (owner != null) { owner.HidePreview(); }
    }

    void Update()
    {
        if (hovering && owner != null)
        {
            owner.ShowPreviewForOffer(offerIndex);
        }
    }

    void OnDisable()
    {
        if (hovering && owner != null)
        {
            hovering = false;
            owner.HidePreview();
        }
    }
}
