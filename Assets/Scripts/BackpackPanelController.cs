using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// 只读背包面板控制器。在地图、战斗、奖励、事件、休息这些界面里，点顶栏的“背包”按钮都会弹出这个面板。
/// 面板标题显示“背包”，只用来查看，不能修改、出售或丢弃任何东西：
///   - 卡组区：按卡牌名字合并同名卡并显示数量，每张卡显示算力/带宽消耗和效果描述，背景图片颜色区分品质（白卡/蓝卡/金卡）。
///   - 硬件区：列出玩家已经拿到的硬件，显示名字、效果短句和背景描述。
/// 这个脚本不需要挂在场景里：第一次点背包时由 TopBarController 调用静态方法 Open 在 Canvas 下动态搭出整个面板。
///
/// 和哪些脚本配合：
///   TopBarController（点背包按钮时创建/打开本面板）；
///   GameManager（读取 Deck 卡组和 Hardwares 硬件列表，本面板只读不写）；
///   CardData / EquipmentData（读取卡牌和硬件的显示数据）。
/// 为什么和设置弹窗一样用动态生成：背包在所有界面都要能用，动态生成不用每个场景都手动摆一份界面，
/// 也不会出现某个场景忘接引用导致点按钮没反应的情况。
/// </summary>
public class BackpackPanelController : MonoBehaviour
{
    // 面板和按钮的颜色，尽量和共享设置弹窗保持一致，让玩家觉得是同一套界面。
    private static readonly Color PanelColor = new Color(0.05f, 0.07f, 0.1f, 0.98f);
    private static readonly Color ButtonColor = new Color(0.12f, 0.2f, 0.28f, 1f);
    private static readonly Color HardwareRowColor = new Color(0.14f, 0.2f, 0.28f, 1f);

    // 三种卡牌品质对应的背景颜色：普通是白卡，稀有是蓝卡，传说是金卡。
    // 规则要求“品质靠图片颜色区分”，这里用每一行卡牌的背景 Image 颜色来体现。
    private static readonly Color CommonColor = new Color(0.92f, 0.92f, 0.92f, 1f);
    private static readonly Color RareColor = new Color(0.22f, 0.5f, 0.9f, 1f);
    private static readonly Color LegendaryColor = new Color(0.95f, 0.78f, 0.25f, 1f);

    [Header("界面引用")]

    [Tooltip("“关闭”按钮。只把面板藏起来，不做任何数据修改。")]
    public Button closeButton;

    [Tooltip("滚动列表的内容父物体。卡组和硬件的每一行都会生成在它下面。")]
    public Transform contentParent;

    [Tooltip("背包列表的滚动组件。每次打开面板时把滚动位置归零（回到最上面），避免上次滚到底后再次打开看不到卡组开头。")]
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
    /// 没有返回值。副作用：可能新增一整套面板物体，刷新列表内容，并把面板放到 Canvas 最上层。
    /// 为什么每次打开都刷新：玩家可能在战斗中途拿到了新卡或新奖励，下次打开背包要看到最新内容。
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

        // 先刷新内容再显示，保证看到的是 GameManager 里当前最新的卡组和硬件。
        currentInstance.RefreshContent();
        currentInstance.gameObject.SetActive(true);
        // 每次打开都把列表滚回最上面，玩家第一眼看到的是卡组标题和第 1 张卡。
        if (currentInstance.scrollRect != null)
        {
            currentInstance.scrollRect.verticalNormalizedPosition = 1f;
        }
        // 面板应该盖住顶栏和底下的界面，所以放到 Canvas 的最上层。
        currentInstance.transform.SetAsLastSibling();
    }

    /// <summary>
    /// 动态搭出只读背包面板的整个界面。
    /// 参数 parent：面板挂在谁下面（Canvas 的 Transform）。参数 font：字体，可以为 null。
    /// 返回值：新建好的 BackpackPanelController。
    /// 副作用：在 parent 下新增半透明遮罩、居中面板、标题、滚动列表和关闭按钮，并绑定关闭按钮的点击事件。
    /// 界面层级：BackpackPopup（遮罩）→ Box（面板）→ Title / ScrollView / CloseButton。
    /// </summary>
    static BackpackPanelController Create(Transform parent, Font font)
    {
        // 整屏半透明遮罩。raycastTarget 保持默认开启，能挡住后面界面的点击，防止看背包时误出牌或误点地图节点。
        GameObject root = new GameObject("BackpackPopup", typeof(RectTransform), typeof(Image));
        root.transform.SetParent(parent, false);
        RectTransform rootRect = root.GetComponent<RectTransform>();
        StretchFull(rootRect);
        root.GetComponent<Image>().color = new Color(0f, 0f, 0f, 0.65f);

        // 居中面板：1100x760，参考分辨率 1920x1080 下四周留有足够空间。
        GameObject box = new GameObject("Box", typeof(RectTransform), typeof(Image));
        box.transform.SetParent(root.transform, false);
        RectTransform boxRect = box.GetComponent<RectTransform>();
        boxRect.anchorMin = new Vector2(0.5f, 0.5f);
        boxRect.anchorMax = new Vector2(0.5f, 0.5f);
        boxRect.pivot = new Vector2(0.5f, 0.5f);
        boxRect.sizeDelta = new Vector2(1100f, 760f);
        boxRect.anchoredPosition = Vector2.zero;
        box.GetComponent<Image>().color = PanelColor;

        // 标题“背包”。按设计者要求不写“只读”字样，但面板依然只提供查看功能，没有任何修改、出售或丢弃入口。
        Text title = CreateText("Title", box.transform, "背包", font, 44, TextAnchor.MiddleCenter);
        RectTransform titleRect = title.rectTransform;
        titleRect.anchorMin = new Vector2(0.5f, 1f);
        titleRect.anchorMax = new Vector2(0.5f, 1f);
        titleRect.pivot = new Vector2(0.5f, 1f);
        titleRect.sizeDelta = new Vector2(800f, 70f);
        titleRect.anchoredPosition = new Vector2(0f, -25f);
        title.color = Color.white;

        // 滚动区域：贴在标题下面、面板底部上方，左右各留 40px、底部留 30px。
        GameObject scrollObject = new GameObject("ScrollView", typeof(RectTransform), typeof(ScrollRect));
        scrollObject.transform.SetParent(box.transform, false);
        RectTransform scrollRectTransform = scrollObject.GetComponent<RectTransform>();
        scrollRectTransform.anchorMin = Vector2.zero;
        scrollRectTransform.anchorMax = Vector2.one;
        scrollRectTransform.pivot = new Vector2(0.5f, 0.5f);
        scrollRectTransform.offsetMin = new Vector2(40f, 30f);
        scrollRectTransform.offsetMax = new Vector2(-40f, -110f);

        // Viewport 是滚动窗口，RectMask2D 会把滚出窗口的内容裁掉，不会显示到标题或按钮上。
        // 同时给 Viewport 挂一张全透明的 Image 并开启 raycastTarget：鼠标滚轮事件必须有能接收射线的图形才会触发，
        // 否则鼠标停在行与行之间的空白处滚动时，滚轮没有反应。全透明颜色看不见，只用来接鼠标。
        GameObject viewport = new GameObject("Viewport", typeof(RectTransform), typeof(RectMask2D), typeof(Image));
        viewport.transform.SetParent(scrollObject.transform, false);
        RectTransform viewportRect = viewport.GetComponent<RectTransform>();
        StretchFull(viewportRect);
        Image viewportImage = viewport.GetComponent<Image>();
        viewportImage.color = new Color(0f, 0f, 0f, 0f);
        viewportImage.raycastTarget = true;

        // Content 是所有列表行的父物体：顶端对齐，宽度跟随 Viewport，高度由 ContentSizeFitter 根据行数自动撑开。
        GameObject content = new GameObject("Content", typeof(RectTransform), typeof(VerticalLayoutGroup), typeof(ContentSizeFitter));
        content.transform.SetParent(viewport.transform, false);
        RectTransform contentRect = content.GetComponent<RectTransform>();
        contentRect.anchorMin = new Vector2(0f, 1f);
        contentRect.anchorMax = new Vector2(1f, 1f);
        contentRect.pivot = new Vector2(0.5f, 1f);
        contentRect.anchoredPosition = Vector2.zero;
        contentRect.sizeDelta = new Vector2(0f, 0f);

        VerticalLayoutGroup layout = content.GetComponent<VerticalLayoutGroup>();
        layout.padding = new RectOffset(10, 10, 10, 10); // 内容四周留 10px 内边距
        layout.spacing = 12f;                            // 每一行之间留 12px 间隔
        layout.childAlignment = TextAnchor.UpperCenter;
        layout.childControlWidth = true;   // 行宽度由布局组按 Content 宽度自动设置，跟随面板宽度
        layout.childControlHeight = true;  // 行高度由每行的 LayoutElement 指定
        layout.childForceExpandWidth = true;
        layout.childForceExpandHeight = false;

        ContentSizeFitter fitter = content.GetComponent<ContentSizeFitter>();
        fitter.verticalFit = ContentSizeFitter.FitMode.PreferredSize; // 根据子物体总高度自动调整 Content 高度，滚动范围才会正确
        fitter.horizontalFit = ContentSizeFitter.FitMode.Unconstrained;

        // 滚动组件接上 Viewport 和 Content：只允许上下滚（鼠标滚轮可以滑）。
        ScrollRect scroll = scrollObject.GetComponent<ScrollRect>();
        scroll.viewport = viewportRect;
        scroll.content = contentRect;
        scroll.horizontal = false;
        scroll.vertical = true;
        scroll.movementType = ScrollRect.MovementType.Clamped; // 滚到顶/底就停住，不回弹
        scroll.scrollSensitivity = 30f;                        // 默认 1 太慢，调到 30 鼠标滚轮滑起来比较顺

        // “关闭”按钮：和标题“背包”同一行，放在面板右上角，不遮挡下面的列表内容。
        Button closeButton = CreateButton("CloseButton", box.transform, "关闭", font, 170f, 52f, Vector2.zero);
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
        controller.contentParent = content.transform;
        controller.scrollRect = scroll;
        closeButton.onClick.AddListener(controller.OnCloseClicked);

        return controller;
    }

    /// <summary>
    /// 清空列表并重新生成卡组区和硬件区的内容。
    /// 调用时机：每次 Open 打开面板之前调用一次。
    /// 没有参数，也没有返回值。副作用：销毁 contentParent 下旧的列表行，再按 GameManager 当前数据生成新行。
    /// 为什么每次都重建而不是做增量刷新：背包是只读查看界面，行数不多，重建最简单也不容易残留旧数据。
    /// </summary>
    void RefreshContent()
    {
        if (contentParent == null)
        {
            return;
        }

        // 先销毁旧行。先 SetActive(false) 让布局组立即可忽略它们，再 Destroy 真正删除。
        for (int childIndex = contentParent.childCount - 1; childIndex >= 0; childIndex--)
        {
            GameObject oldChild = contentParent.GetChild(childIndex).gameObject;
            oldChild.SetActive(false);
            Destroy(oldChild);
        }

        if (GameManager.Instance == null)
        {
            CreateInfoRow("场景里没有 GameManager，无法读取背包内容。");
            return;
        }

        // ===== 卡组区 =====
        CreateSectionTitle("卡组（" + GameManager.Instance.Deck.Count + " 张）");

        // 合并同名卡：卡牌名字相同的只生成一行，并记录数量。
        // 为什么按名字合并：开局就有 5 张“运行指令”和 5 张“沙盒隔离”，不合并会刷出十行一样的卡，看不清卡组构成。
        List<CardData> mergedCards = new List<CardData>(); // 每种卡的代表数据（第一张遇到的那张）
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
            CardData card = mergedCards[i];
            CreateCardRow(card, mergedCounts[i]);
        }

        if (mergedCards.Count == 0)
        {
            CreateInfoRow("还没有任何卡牌。");
        }

        // ===== 硬件区 =====
        CreateSectionTitle("硬件（" + GameManager.Instance.Hardwares.Count + " 件）");

        foreach (EquipmentData equipment in GameManager.Instance.Hardwares)
        {
            if (equipment == null)
            {
                continue;
            }
            CreateHardwareRow(equipment);
        }

        if (GameManager.Instance.Hardwares.Count == 0)
        {
            CreateInfoRow("还没有任何硬件。");
        }
    }

    /// <summary>
    /// 生成一个分区小标题，例如“卡组（10 张）”。
    /// 参数 text：标题文字。没有返回值。副作用：在 contentParent 下新增一行文字。
    /// </summary>
    void CreateSectionTitle(string text)
    {
        Text titleText = CreateText("SectionTitle", contentParent, text, GetFont(), 32, TextAnchor.MiddleLeft);
        titleText.color = new Color(0.7f, 0.9f, 1f, 1f);
        SetRowHeight(titleText.gameObject, 50f);
    }

    /// <summary>
    /// 生成一行纯提示文字，例如“还没有任何硬件。”或“场景里没有 GameManager”。
    /// 参数 text：要显示的文字。没有返回值。副作用：在 contentParent 下新增一行文字。
    /// </summary>
    void CreateInfoRow(string text)
    {
        Text infoText = CreateText("InfoText", contentParent, text, GetFont(), 26, TextAnchor.MiddleLeft);
        infoText.color = new Color(0.75f, 0.78f, 0.85f, 1f);
        SetRowHeight(infoText.gameObject, 44f);
    }

    /// <summary>
    /// 生成一行卡牌显示：背景 Image 用品质颜色，文字写名字、数量、消耗和效果描述。
    /// 参数 card：卡牌数据。参数 count：同名卡合并后的数量。
    /// 没有返回值。副作用：在 contentParent 下新增一行带背景 Image 的卡牌条目。
    /// 注意：这里只读取 card 的数据，不会修改卡牌本身，保证整个背包是只读的。
    /// </summary>
    void CreateCardRow(CardData card, int count)
    {
        Color qualityColor = GetRarityColor(card.rarity);

        GameObject row = new GameObject("CardRow", typeof(RectTransform), typeof(Image));
        row.transform.SetParent(contentParent, false);
        row.GetComponent<Image>().color = qualityColor;
        SetRowHeight(row, 92f);

        // 品质颜色偏亮的背景（白卡、金卡）用深色字，蓝卡背景偏暗用白字，保证文字看得清。
        Color textColor = card.rarity == CardRarity.Rare ? Color.white : new Color(0.08f, 0.08f, 0.1f, 1f);

        string nameLine = GetCardDisplayName(card) + " ×" + count + "     " + BuildCardCostText(card);
        string effectLine = BuildCardEffectText(card);

        // 同一个文本里换行显示两行：第一行名字+数量+消耗，第二行效果描述。
        Text text = CreateText("Text", row.transform, nameLine + "\n" + effectLine, GetFont(), 26, TextAnchor.MiddleLeft);
        text.color = textColor;
        RectTransform textRect = text.rectTransform;
        StretchFull(textRect);
        textRect.offsetMin = new Vector2(24f, 6f);
        textRect.offsetMax = new Vector2(-24f, -6f);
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
    /// 拼出卡牌的效果描述文字。
    /// 参数 card：要显示效果的卡牌。返回值：效果说明文字。
    /// 为什么优先用 description：设计者在卡牌资产里手动填好的描述通常更贴近玩法；
    /// 目前 4 张基础/占位卡的 description 还是空的，所以为空时根据 effects 列表自动拼一句兜底说明，
    /// 避免背包里效果一栏空着。等第 12 步补全卡牌描述后会自然优先显示描述。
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
                    parts.Add("抽 " + effect.amount + " 张牌");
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
    /// 根据卡牌品质返回行的背景颜色。
    /// 参数 rarity：卡牌品质。返回值：普通白色、稀有蓝色、传说金色。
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
    /// 取面板使用的字体。因为字体是在创建面板时传进来的，树上所有文字都共用同一个字体，
    /// 这里从标题或任意文字上取回即可；实在找不到就用 Unity 自带字体兜底。
    /// </summary>
    Font GetFont()
    {
        Text anyText = GetComponentInChildren<Text>(true);
        if (anyText != null && anyText.font != null)
        {
            return anyText.font;
        }
        return Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
    }

    /// <summary>
    /// “关闭”按钮被点击时调用。只把整个背包面板隐藏，不改任何数据。
    /// 调用时机：玩家点面板底部的“关闭”按钮时，由按钮事件调用。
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
        text.font = font;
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
    /// 参数 font：字体，可以为 null。参数 width、height：尺寸。参数 anchoredPosition：中心相对父物体中心的偏移。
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

        Text text = CreateText("Text", buttonObject.transform, label, font, 28, TextAnchor.MiddleCenter);
        StretchFull(text.rectTransform);
        return button;
    }

    /// <summary>
    /// 根据基础色生成一套按钮颜色配置：正常用基础色，悬停变亮，按下变暗，禁用保持原色。
    /// 参数 baseColor：按钮基础颜色。返回值：填好的 ColorBlock。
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
    /// 调用时机：创建遮罩、Viewport、卡牌行文字、按钮文字时调用。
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
