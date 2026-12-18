using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// 主菜单“规则书”弹窗的滚动文本内容构建工具。
/// 负责什么：把场景里已有的 RulesPanel 改造成“标题 + 可滚动规则正文 + 返回按钮”的纯文本弹窗。
/// 挂在哪里：纯静态类，不需要挂在任何物体上。
/// 和哪些脚本配合：MainMenuController.ShowRulesPanel 在本脚本里调用 Build 来把规则正文填进 RulesPanel。
/// 为什么这么做：规则文字较长，单屏放不下，所以放一个 ScrollRect 让玩家用鼠标滚轮上下翻看。
/// </summary>
public static class RulesBookPopup
{
    // 滚动区域宽高（放在 1920x1080 的 Canvas 中间，上方留标题，下方留返回按钮）。
    private const float ScrollViewWidth = 1400f;
    private const float ScrollViewHeight = 680f;
    // 滚动区域中心向下偏移一点，让标题（y=420）和返回按钮（y=-420）都不被压住。
    private const float ScrollViewCenterY = -10f;
    // 鼠标滚轮听到一格时滚动的像素数，调大一点滚起来更顺。
    private const float WheelSensitivity = 40f;
    // 正文内边距，左右各留一点，避免文字贴边；上下也留一点，让第一行和最后一行不贴边。
    private const float ContentPaddingX = 30f;
    private const float ContentPaddingY = 16f;

    /// <summary>
    /// 把规则正文注入 RulesPanel，并生成可滚动的文本区域（只生成一次，重复打开不会重复创建）。
    /// 调用时机：MainMenuController.ShowRulesPanel 打开规则书面板时调用。
    /// 参数 rulesPanel：主菜单场景里的 RulesPanel 物体。
    /// 没有返回值。副作用：隐藏旧的 RulesBody，在其位置创建一个带 ScrollRect 的滚动文本区域。
    /// </summary>
    public static void Build(GameObject rulesPanel)
    {
        if (rulesPanel == null)
        {
            return;
        }

        // 已经建过滚动区域就直接复用，避免每次打开都叠加一层。
        Transform existing = rulesPanel.transform.Find("RulesScrollView");
        if (existing != null)
        {
            existing.gameObject.SetActive(true);
            ScrollRect existingScroll = existing.GetComponent<ScrollRect>();
            if (existingScroll != null)
            {
                existingScroll.verticalNormalizedPosition = 1f;
            }
            return;
        }

        // 旧的静态正文文字隐藏掉，改由滚动区域里的文字显示。
        Transform oldBody = rulesPanel.transform.Find("RulesBody");
        if (oldBody != null)
        {
            oldBody.gameObject.SetActive(false);
        }

        Font font = GameFonts.GetFont(null);

        // 滚动区域根物体（带 ScrollRect）。
        GameObject scrollObj = new GameObject("RulesScrollView", typeof(RectTransform), typeof(ScrollRect));
        scrollObj.transform.SetParent(rulesPanel.transform, false);
        RectTransform scrollRectTransform = scrollObj.GetComponent<RectTransform>();
        scrollRectTransform.anchorMin = new Vector2(0.5f, 0.5f);
        scrollRectTransform.anchorMax = new Vector2(0.5f, 0.5f);
        scrollRectTransform.pivot = new Vector2(0.5f, 0.5f);
        scrollRectTransform.sizeDelta = new Vector2(ScrollViewWidth, ScrollViewHeight);
        scrollRectTransform.anchoredPosition = new Vector2(0f, ScrollViewCenterY);

        ScrollRect scrollRect = scrollObj.GetComponent<ScrollRect>();
        scrollRect.horizontal = false;
        scrollRect.vertical = true;
        scrollRect.movementType = ScrollRect.MovementType.Clamped;
        scrollRect.inertia = false;
        scrollRect.scrollSensitivity = WheelSensitivity;
        // 注意：ScrollRect 本身不是 Graphic，没有 raycastTarget 属性；滚轮射线由下面 Viewport 的透明 Image 接收，
        // 命中后 Unity 会沿父链向上找到挂在 RulesScrollView 上的 ScrollRect 来处理滚轮事件。

        // 视口：裁剪超出区域的内容，并挂一张几乎透明的 Image 接收滚轮射线。
        GameObject viewportObj = new GameObject("Viewport", typeof(RectTransform), typeof(Image), typeof(RectMask2D));
        viewportObj.transform.SetParent(scrollObj.transform, false);
        RectTransform viewportRect = viewportObj.GetComponent<RectTransform>();
        viewportRect.anchorMin = Vector2.zero;
        viewportRect.anchorMax = Vector2.one;
        viewportRect.offsetMin = Vector2.zero;
        viewportRect.offsetMax = Vector2.zero;
        viewportRect.pivot = new Vector2(0.5f, 0.5f);
        Image viewportImage = viewportObj.GetComponent<Image>();
        // 颜色几乎透明但保留一点 alpha，保证能被鼠标射线检测到，滚轮才能滚动。
        viewportImage.color = new Color(0f, 0f, 0f, 0.002f);
        viewportImage.raycastTarget = true;
        scrollRect.viewport = viewportRect;

        // 内容容器：顶部对齐、宽度铺满视口，高度在下面根据文字实际高度手动设置。
        // 为什么不用 ContentSizeFitter：Content 下没有 LayoutGroup，Fitter 算不出子文字的高度，会把 Content 压成 0 导致滚不动。
        GameObject contentObj = new GameObject("Content", typeof(RectTransform));
        contentObj.transform.SetParent(viewportObj.transform, false);
        RectTransform contentRect = contentObj.GetComponent<RectTransform>();
        contentRect.anchorMin = new Vector2(0f, 1f);
        contentRect.anchorMax = new Vector2(1f, 1f);
        contentRect.pivot = new Vector2(0.5f, 1f);
        contentRect.anchoredPosition = Vector2.zero;
        contentRect.sizeDelta = new Vector2(0f, 0f);
        scrollRect.content = contentRect;

        // 正文文字：SIMHEI 字体、自动换行、从左上开始排版。
        GameObject textObj = new GameObject("RulesText", typeof(RectTransform), typeof(Text));
        textObj.transform.SetParent(contentObj.transform, false);
        RectTransform textRect = textObj.GetComponent<RectTransform>();
        textRect.anchorMin = new Vector2(0f, 1f);
        textRect.anchorMax = new Vector2(1f, 1f);
        textRect.pivot = new Vector2(0.5f, 1f);
        // 左右各收一点内边距（宽度减 2 倍内边距），顶部往下留一点。
        textRect.anchoredPosition = new Vector2(0f, -ContentPaddingY);
        textRect.sizeDelta = new Vector2(-ContentPaddingX * 2f, 0f);

        Text text = textObj.GetComponent<Text>();
        text.font = font;
        text.fontSize = 26;
        text.color = new Color(0.92f, 0.96f, 1f, 1f);
        text.alignment = TextAnchor.UpperLeft;
        text.horizontalOverflow = HorizontalWrapMode.Wrap;
        text.verticalOverflow = VerticalWrapMode.Overflow;
        text.lineSpacing = 1.25f;
        text.supportRichText = true;
        text.text = BuildRulesText();
        // 文字本身也接收射线，鼠标停在文字上也能把滚轮事件冒泡给 ScrollRect。
        text.raycastTarget = true;

        // 手动按文字实际排版高度设置 Content 和 Text 的高度（多留一点上下边距）。
        Canvas.ForceUpdateCanvases();
        float textHeight = text.preferredHeight;
        if (textHeight <= 1f)
        {
            // 兜底：某些情况下 preferredHeight 还没算出来，就用布局工具按当前宽度再算一次。
            textHeight = LayoutUtility.GetPreferredHeight(textRect);
        }
        float contentHeight = textHeight + ContentPaddingY * 2f;
        contentRect.sizeDelta = new Vector2(0f, contentHeight);
        textRect.sizeDelta = new Vector2(-ContentPaddingX * 2f, textHeight);

        LayoutRebuilder.ForceRebuildLayoutImmediate(contentRect);
        Canvas.ForceUpdateCanvases();
        scrollRect.verticalNormalizedPosition = 1f;
    }

    /// <summary>
    /// 拼接规则书正文。玩家可见文字统一用“程序/程序库/子线程/蠕虫”等赛博世界观叫法。
    /// 调用时机：Build 创建文字时调用一次。
    /// 返回值：完整规则文本（含换行）。
    /// </summary>
    static string BuildRulesText()
    {
        return
"【入侵目标】\n" +
"你是一名黑客，要一路侵入中央数据防火墙。整座防火墙分 3 个数据扇区，每个扇区有一张随机路线图（6~8 个节点，终点是该扇区的 Boss）。节点类型：普通战斗、精英战斗、未知事件、休息区、奖励节点。\n\n" +
"【双资源：算力与带宽】\n" +
"· 算力（蓝色菱形）：本地计算资源，每回合回满，初始上限 3，用于爆发、单体攻击与防御。\n" +
"· 带宽（紫色菱形）：网络传输资源，上限较高但每回合只恢复 1 点，初始上限 5，用于群体攻击、召唤子线程、蠕虫。\n\n" +
"【程序与程序库】\n" +
"· 程序分为低级、中级、高级三档；品质越高越强。\n" +
"· 每个程序带有词条：渗透（爆发伤害）、防火墙（护盾防御）、多线程（召唤子线程）、蠕虫（持续伤害与群体手段）。\n" +
"· 开局可以禁用一个词条（Ban）：只有当一个程序的全部词条都被禁用时，它才会从奖励与商店里消失。\n" +
"· 开局程序库为 8 张：3 张【运行指令】、3 张【沙盒隔离】、1 张【穿透协议】、1 张【注入载荷】。\n" +
"· 活动程序上限为 10 张，超过上限时抽到的程序直接进入弃置程序堆。\n" +
"· 本场战斗结束后，程序库会恢复原样；【一次性】程序在一场战斗中打出一次后就移出战斗，不会进入弃置程序堆。\n" +
"· 部分程序自带“保留”：回合结束弃牌时不会进入弃置程序堆，会留在活动程序里。\n\n" +
"【战斗流程】\n" +
"· 先手默认是玩家。\n" +
"· 玩家回合顺序：1 清零护盾；2 算力恢复到上限、带宽截断到上限后恢复 1 点；3 结算增益与蠕虫；4 抽程序（首回合 5 张，之后每回合 3 张）；5 出牌；6 回合结束，剩余程序进入弃置程序堆，子线程依次行动。\n" +
"· 出牌方式：先点活动程序，再点目标。\n" +
"· 护盾默认每回合开始时清零；若程序或效果带有“护盾保留”，则按比例保留（向上取整）。\n" +
"· 抽牌堆抽空时，会把弃置程序堆打乱后洗回待抽程序堆继续抽。\n\n" +
"【怪物与意图】\n" +
"· 怪物会在头像上方显示下回合意图（攻击、防御、强化、未知等图标），不显示具体数值。\n" +
"· 同一意图按数值分档，图标会有细微差别；多段攻击会用“×段数”角标标出。\n" +
"· 未知意图显示问号，可能是蓄力等特殊行动。\n" +
"· 部分怪物会在生命降到一半以下后进入狂暴状态，换用更强的行动循环。\n" +
"· 精英与 Boss 会携带小怪，或召唤小怪、给你塞入【噪声数据】。\n\n" +
"【子线程（原召唤物）】\n" +
"· 子线程初始上限 3 个，可通过程序提升上限；超出上限时会顶掉最早召唤的那个。\n" +
"· 子线程每回合结束时行动一次，攻击当前最左边还活着的敌人；被攻击时先打最早召唤的子线程，溢出的伤害不会转移。\n" +
"· “持续回合”指子线程能行动几次；持续回合用完或生命归零就会消失。\n" +
"· 带“嘲讽”的子线程会优先吸引怪物的攻击。\n\n" +
"【蠕虫与增益】\n" +
"· 蠕虫：没有持续时间，只看层数。每次触发造成等于当前层数的伤害（无视护盾、不触发反击），随后层数减 1，减到 0 消失。\n" +
"· 虚弱：没有层数，只有持续时间。携带虚弱的单位造成的最终伤害 ×75%（先算强化加成再乘 75%，向上取整）。\n" +
"· 强化：每层让携带者的攻击伤害 +1，不影响蠕虫伤害和子线程伤害；部分强化有持续时间。\n" +
"· 怪物与玩家都可以拥有这些效果。\n\n" +
"【警戒值（Threat）】\n" +
"· 警戒值范围 0~100，开局为 0；它只与地图行为（战斗胜利、事件、休息区等）有关，与打出程序无关。\n" +
"· 精英战斗胜利 +10，一区/二区 Boss 胜利 +20，普通战斗不加，最终 Boss 不加。\n" +
"· 高警戒会带来惩罚：≥20 战斗开局怪物获得 6 点护盾；≥40 怪物获得 1 层永久强化；≥60 怪物生命 +10%；≥80 再额外 1 层永久强化；≥100 怪物先行动。\n" +
"· 高警戒同时带来收益：战斗胜利的信用点奖励在 ≥20 时 +15%，≥40 时共 +30%，≥60 时共 +45%（向上取整）。\n\n" +
"【信用点与商店】\n" +
"· 信用点（浅黄色显示）是局内货币，来自战斗胜利、事件与奖励节点。\n" +
"· 战斗奖励：普通战斗给 1 次程序三选一与信用点；一区/二区 Boss 额外给高级程序三选一与顶级硬件三选一；最终 Boss 打完直接通关，没有奖励面板。\n" +
"· 程序奖励的品质按区域和战斗类型决定（低级/中级/高级不同概率）。\n" +
"· 线上黑市（商店）：6 个程序栏位（3 低级 + 2 中级 + 1 高级）+ 4 个硬件栏位 + 1 个移除程序服务（首次 60 信用点，之后每删一次 +20）。\n" +
"· 休息区：进入自动恢复生命上限 25% 的生命；随后在“进入线上黑市”与“更换跳板节点（警戒 -20）”之间二选一。\n\n" +
"【硬件】\n" +
"· 硬件分为普通（60~90）、强力（100~130）、顶级（140~160）三档，一局内同一种硬件只会获得一次。\n" +
"· Boss 奖励三选一只会掉落顶级硬件；商店四栏位按区域配置档位。\n" +
"· 硬件在界面上只显示图标，鼠标悬停可查看效果。\n\n" +
"【未知事件与奖励节点】\n" +
"· 未知事件分普通 / 高风险 / 高收益三档（界面统一显示“未知事件”），不同区域概率不同；事件可能带来信用点、程序、硬件或生命上限变化，也可能进入战斗。\n" +
"· 每个扇区第 1 层是奖励节点：一区给 50 信用点 + 普通硬件三选一，二区给 75 信用点 + 强力硬件三选一。\n\n" +
"【胜负与通关】\n" +
"· 所有怪物死亡即胜利；玩家生命归零即失败，本局结束并清空程序库与硬件。\n" +
"· 击败第三扇区的最终 Boss 即通关。\n" +
"· 可以随时从设置里暂时退出，之后从主菜单点“继续游戏”回到原来的位置。\n";
    }
}
