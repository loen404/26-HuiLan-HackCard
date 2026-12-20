// ============================================================================
// 文件名：CardFaceBuilder.cs
// 所在目录：Assets/Scripts/
// 负责什么：按方案 B 动态拼出一张程序卡面：底层卡图（可选）+ 品质基底（三张 512x768 透明 PNG）+ 最上层的动态文字
//           （左上蓝色菱形里的算力消耗、右上紫色菱形里的带宽消耗、程序名、描述）。
// 挂在哪里：静态工具类，不挂任何物体，由各个界面（战斗手牌、悬停预览、背包、选牌弹窗、商店等）调用。
// 和哪些脚本配合：CardData（读取名称/品质/费用/效果/底层卡图 cardArt）、
//                 CardTextBuilder（动态描述文字，受战斗中的强化层数影响）、GameFonts（统一 SIMHEI 字体）、
//                 Resources/CardBases 下的三张品质基底（card_base_common / card_base_rare / card_base_legendary）。
// 版式依据（512x768 归一化坐标，从左上角起算）：
//   左上蓝色菱形（算力槽）中心 x≈0.211、距顶≈0.089；右上紫色菱形（带宽槽）中心 x≈0.787、距顶≈0.089；
//   下半不透明描述面板从距顶≈0.582 开始，标题放面板上部、描述放下部。
// ============================================================================

using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// 程序卡面动态绘制工具。把卡图、品质基底、费用数字、名字、描述按统一比例叠在一起。
/// </summary>
public static class CardFaceBuilder
{
    // ===== 与三张品质基底对应的版式比例（全部按 512x768 量出来后换算成 0~1 比例） =====

    // 左上蓝色菱形（算力消耗槽）中心横向比例（从左边起算，按抠好后的 512x768 基底实测值 89.5/512）。
    private const float LeftSlotCenterX = 0.175f;
    // 右上紫色菱形（带宽消耗槽）中心横向比例（从左边起算，按抠好后的 512x768 基底实测值 424/512）。
    private const float RightSlotCenterX = 0.828f;
    // 两个菱形中心距离卡片顶部的比例（按抠好后基底实测值约 0.106）。
    private const float SlotCenterYFromTop = 0.106f;

    // 下半描述面板里，程序名文字块中心距离顶部的比例。
    private const float TitleCenterYFromTop = 0.628f;
    // 程序名文字块高度占整张卡高度的比例。
    private const float TitleHeightRatio = 0.075f;
    // 描述文字块中心距离顶部的比例。
    private const float DescCenterYFromTop = 0.812f;
    // 描述文字块高度占整张卡高度的比例。
    private const float DescHeightRatio = 0.255f;
    // 标题/描述块宽度占整张卡宽度的比例（左右各留一点边距）。
    private const float PanelInnerWidthRatio = 0.80f;

    // 三张品质基底的缓存，避免每次都 Resources.Load。
    private static readonly Dictionary<CardRarity, Sprite> baseSpriteCache = new Dictionary<CardRarity, Sprite>();

    // 找不到品质基底时的警告只打一次，避免刷屏。
    private static bool warnedMissingBase = false;

    /// <summary>
    /// 根据品质读取对应的品质基底 Sprite（从 Resources/CardBases 加载），加载失败返回 null。
    /// 调用时机：BuildCardFace 每次构建卡面时调用。
    /// 参数 rarity：程序品质。返回值：基底 Sprite 或 null。
    /// </summary>
    public static Sprite GetBaseSprite(CardRarity rarity)
    {
        Sprite cached;
        if (baseSpriteCache.TryGetValue(rarity, out cached))
        {
            return cached;
        }

        string assetName;
        if (rarity == CardRarity.Legendary)
        {
            assetName = "card_base_legendary";
        }
        else if (rarity == CardRarity.Rare)
        {
            assetName = "card_base_rare";
        }
        else
        {
            assetName = "card_base_common";
        }

        Sprite loaded = Resources.Load<Sprite>("CardBases/" + assetName);
        if (loaded == null && !warnedMissingBase)
        {
            warnedMissingBase = true;
            Debug.LogWarning("[CardFaceBuilder] 找不到品质基底 Resources/CardBases/" + assetName + "，卡面先用品质底色占位。");
        }
        baseSpriteCache[rarity] = loaded;
        return loaded;
    }

    /// <summary>
    /// 场景重新加载后清空基底缓存（Resources 加载的 Sprite 在场景切换后仍然可用，这里只是稳妥起见）。
    /// </summary>
    public static void ResetCache()
    {
        baseSpriteCache.Clear();
        warnedMissingBase = false;
    }

    /// <summary>
    /// 在 parent 下构建一张完整的卡面（名为 CardFace 的子物体），返回它的 RectTransform。
    /// 调用时机：战斗手牌、悬停预览、背包、选牌弹窗、商店等需要显示卡牌的地方调用。
    /// 参数 parent：卡牌根物体（通常是按钮或卡格）；参数 card：卡牌数据；
    /// 参数 width/height：卡片宽高（应保持 2:3，与 512x768 一致）；参数 font：中文字体（可为 null）；
    /// 参数 showDescription：是否在下方描述面板显示效果描述（手牌小牌传 false）；
    /// 参数 player：战斗里的玩家状态（用于计算强化后的动态数值，非战斗界面传 null）；
    /// 参数 instance：战斗里的牌实例（计数打击用，非战斗传 null）；
    /// 参数 titleOverride：覆盖标题文字（例如背包/选牌弹窗要显示“名字 ×数量”）。
    /// 返回值：新建的 CardFace RectTransform；失败返回 null。
    /// 副作用：在 parent 下新增一层 CardFace 物体；如果已存在旧的 CardFace 会先停用并销毁。
    /// </summary>
    public static RectTransform BuildCardFace(
        Transform parent,
        CardData card,
        float width,
        float height,
        Font font,
        bool showDescription,
        PlayerStatus player = null,
        CardInstance instance = null,
        string titleOverride = null)
    {
        if (parent == null || card == null)
        {
            return null;
        }

        // 先移除旧的卡面（改名字再销毁，避免同一帧里按名字 Find 又找到旧的）。
        Transform oldFace = parent.Find("CardFace");
        if (oldFace != null)
        {
            oldFace.name = "CardFace_Old";
            oldFace.gameObject.SetActive(false);
            Object.Destroy(oldFace.gameObject);
        }

        GameObject faceObject = new GameObject("CardFace", typeof(RectTransform));
        faceObject.transform.SetParent(parent, false);
        RectTransform faceRect = faceObject.GetComponent<RectTransform>();
        StretchFull(faceRect);

        // ---- 第 1 层：底层卡图（可选）；没有卡图时用品质底色占位，避免透明窗口里露出场景背景 ----
        Image artImage = CreateChildImage("ArtImage", faceObject.transform, Vector2.zero, new Vector2(width, height), GetArtPlaceholderColor(card.rarity));
        if (card.cardArt != null)
        {
            artImage.sprite = card.cardArt;
            artImage.preserveAspect = false;
            artImage.color = Color.white;
        }

        // ---- 第 2 层：品质基底（中间上半部分透明，透出底层卡图；下半部分不透明放文字） ----
        Image baseImage = CreateChildImage("BaseImage", faceObject.transform, Vector2.zero, new Vector2(width, height), Color.white);
        Sprite baseSprite = GetBaseSprite(card.rarity);
        if (baseSprite != null)
        {
            baseImage.sprite = baseSprite;
            baseImage.preserveAspect = false;
            baseImage.color = Color.white;
        }
        else
        {
            // 基底缺失时的兜底：只画一个品质色底块，文字仍然正常显示。
            baseImage.color = GetArtPlaceholderColor(card.rarity);
        }

        // 字号按卡片高度比例算，保证 150x225、250x375、300x450 等不同尺寸下观感一致。
        int slotFontSize = Mathf.Clamp(Mathf.RoundToInt(height * 0.080f), 15, 40);
        int titleFontSize = Mathf.Clamp(Mathf.RoundToInt(height * 0.060f), 12, 34);
        int descFontSize = Mathf.Clamp(Mathf.RoundToInt(height * 0.045f), 9, 24);

        // ---- 第 3 层：左上蓝色菱形里的算力消耗数字（0 也显示“0”） ----
        Vector2 leftSlotPos = new Vector2(-width * 0.5f + width * LeftSlotCenterX, height * 0.5f - height * SlotCenterYFromTop);
        Text computeCostText = CreateChildText("ComputeCostText", faceObject.transform, card.computeCost.ToString(), font,
            slotFontSize, TextAnchor.MiddleCenter, leftSlotPos, new Vector2(width * 0.16f, height * 0.10f));
        computeCostText.color = new Color(0.92f, 0.98f, 1f, 1f);
        computeCostText.fontStyle = FontStyle.Bold;

        // ---- 第 3 层：右上紫色菱形里的带宽消耗数字（0 也显示“0”） ----
        Vector2 rightSlotPos = new Vector2(-width * 0.5f + width * RightSlotCenterX, height * 0.5f - height * SlotCenterYFromTop);
        Text bandwidthCostText = CreateChildText("BandwidthCostText", faceObject.transform, card.bandwidthCost.ToString(), font,
            slotFontSize, TextAnchor.MiddleCenter, rightSlotPos, new Vector2(width * 0.16f, height * 0.10f));
        bandwidthCostText.color = new Color(1f, 0.94f, 1f, 1f);
        bandwidthCostText.fontStyle = FontStyle.Bold;

        // ---- 第 3 层：程序名（下半面板上部，黄色字） ----
        string title = !string.IsNullOrEmpty(titleOverride) ? titleOverride : CardTextBuilder.GetDisplayName(card);
        Vector2 titlePos = new Vector2(0f, height * 0.5f - height * TitleCenterYFromTop);
        Text titleText = CreateChildText("TitleText", faceObject.transform, title, font,
            titleFontSize, TextAnchor.MiddleCenter, titlePos, new Vector2(width * PanelInnerWidthRatio, height * TitleHeightRatio));
        titleText.color = new Color(1f, 0.94f, 0.72f, 1f);
        titleText.resizeTextForBestFit = true;
        titleText.resizeTextMinSize = 8;
        titleText.resizeTextMaxSize = titleFontSize;

        // ---- 第 3 层：描述文字（手牌小牌不显示，悬停预览/背包/选牌等显示） ----
        if (showDescription)
        {
            string description = CardTextBuilder.BuildDynamicDescription(card, player, instance);
            Vector2 descPos = new Vector2(0f, height * 0.5f - height * DescCenterYFromTop);
            Text descText = CreateChildText("DescriptionText", faceObject.transform, description, font,
                descFontSize, TextAnchor.MiddleCenter, descPos, new Vector2(width * PanelInnerWidthRatio, height * DescHeightRatio));
            descText.color = new Color(0.92f, 0.95f, 1f, 1f);
            descText.horizontalOverflow = HorizontalWrapMode.Wrap;
            descText.verticalOverflow = VerticalWrapMode.Truncate;
            descText.resizeTextForBestFit = true;
            descText.resizeTextMinSize = 7;
            descText.resizeTextMaxSize = descFontSize;
        }

        // ---- 第 4 层：不可出牌压暗遮罩（默认隐藏，由界面根据按钮可点状态开关） ----
        Image dimOverlay = CreateChildImage("CardDimOverlay", faceObject.transform, Vector2.zero, new Vector2(width, height), new Color(0f, 0f, 0f, 0.55f));
        dimOverlay.gameObject.SetActive(false);

        // ---- 第 5 层：选中/待选目标高亮（默认隐藏） ----
        Image highlightOverlay = CreateChildImage("CardHighlight", faceObject.transform, Vector2.zero, new Vector2(width, height), new Color(1f, 0.85f, 0.25f, 0.35f));
        highlightOverlay.gameObject.SetActive(false);

        return faceRect;
    }

    /// <summary>
    /// 刷新已构建卡面上的动态文字（主要是描述文字，会随玩家强化层数变化）。
    /// 调用时机：悬停预览每帧刷新时调用；若卡面不存在返回。
    /// 参数 faceRoot：BuildCardFace 返回的 CardFace 根；参数 card/player/instance：同 BuildCardFace。
    /// 没有返回值。
    /// </summary>
    public static void RefreshDynamicTexts(RectTransform faceRoot, CardData card, PlayerStatus player, CardInstance instance)
    {
        if (faceRoot == null || card == null)
        {
            return;
        }
        Transform desc = faceRoot.Find("DescriptionText");
        if (desc != null)
        {
            Text descText = desc.GetComponent<Text>();
            if (descText != null)
            {
                descText.text = CardTextBuilder.BuildDynamicDescription(card, player, instance);
            }
        }
    }

    /// <summary>取没有卡图时卡片窗口里的占位底色（按品质给一点区分，但保持深色不抢眼）。</summary>
    private static Color GetArtPlaceholderColor(CardRarity rarity)
    {
        if (rarity == CardRarity.Legendary)
        {
            return new Color(0.24f, 0.17f, 0.08f, 1f);
        }
        if (rarity == CardRarity.Rare)
        {
            return new Color(0.08f, 0.13f, 0.28f, 1f);
        }
        return new Color(0.10f, 0.16f, 0.20f, 1f);
    }

    /// <summary>
    /// 创建一个铺满卡面的子 Image（不接收鼠标射线，避免挡住卡牌按钮点击）。
    /// 参数 objectName：物体名；parent：父物体；centerOffset：相对父物体中心偏移；size：宽高；color：颜色。
    /// 返回值：Image 组件。
    /// </summary>
    private static Image CreateChildImage(string objectName, Transform parent, Vector2 centerOffset, Vector2 size, Color color)
    {
        GameObject obj = new GameObject(objectName, typeof(RectTransform), typeof(Image));
        obj.transform.SetParent(parent, false);
        RectTransform rect = obj.GetComponent<RectTransform>();
        rect.anchorMin = new Vector2(0.5f, 0.5f);
        rect.anchorMax = new Vector2(0.5f, 0.5f);
        rect.pivot = new Vector2(0.5f, 0.5f);
        rect.sizeDelta = size;
        rect.anchoredPosition = centerOffset;
        Image image = obj.GetComponent<Image>();
        image.color = color;
        image.raycastTarget = false;
        return image;
    }

    /// <summary>
    /// 创建一个卡面文字子物体，字体统一走 GameFonts（SIMHEI），不接收鼠标射线。
    /// 参数依次为：物体名、父物体、内容、字体、字号、对齐、中心偏移、宽高。
    /// 返回值：Text 组件。
    /// </summary>
    private static Text CreateChildText(string objectName, Transform parent, string content, Font font, int fontSize, TextAnchor alignment, Vector2 centerOffset, Vector2 size)
    {
        GameObject obj = new GameObject(objectName, typeof(RectTransform));
        obj.transform.SetParent(parent, false);
        RectTransform rect = obj.GetComponent<RectTransform>();
        rect.anchorMin = new Vector2(0.5f, 0.5f);
        rect.anchorMax = new Vector2(0.5f, 0.5f);
        rect.pivot = new Vector2(0.5f, 0.5f);
        rect.sizeDelta = size;
        rect.anchoredPosition = centerOffset;

        Text text = obj.AddComponent<Text>();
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

    /// <summary>让 RectTransform 铺满父物体。</summary>
    private static void StretchFull(RectTransform rect)
    {
        rect.anchorMin = Vector2.zero;
        rect.anchorMax = Vector2.one;
        rect.pivot = new Vector2(0.5f, 0.5f);
        rect.offsetMin = Vector2.zero;
        rect.offsetMax = Vector2.zero;
    }
}
