// ============================================================================
// 这个脚本负责战斗界面里的 buff 悬停说明小面板。它不做图标，只在鼠标停在 buff 文字上时
// 弹出一块说明文字（毒、强化等效果的具体规则），鼠标移开就隐藏。
// 不挂在场景物体上：第一次需要显示时由 BuffHoverTrigger 调用静态方法 Show 动态创建，
// 挂在当前战斗场景 Canvas 的最上层。
// 和哪些脚本配合：BuffHoverTrigger（触发显示/隐藏并传入当前 buff 列表），
// BattleUITest（创建玩家和怪物的 buff 文字时把 BuffHoverTrigger 挂上去）。
// ============================================================================

using System.Collections.Generic;
using System.Text;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// buff 悬停说明面板控制器。全场景同一时间只保留一块说明面板，反复悬停不同 buff 时复用同一个物体。
/// 为什么动态生成：说明面板只在悬停时临时出现，不需要在场景里预先摆一份；动态生成也不用美术额外拖引用。
/// </summary>
public class BuffTooltipController : MonoBehaviour
{
    // 说明面板背景色和文字色，和共享设置/背包面板保持同一套深色风格。
    private static readonly Color PanelColor = new Color(0.05f, 0.07f, 0.1f, 0.96f);

    // 当前场景里已经创建好的说明面板。没有时为空；场景切换后旧物体会被销毁，OnDestroy 会清空它。
    private static BuffTooltipController currentInstance;

    [Header("界面引用")]

    // 说明面板里的正文文字组件。显示毒、强化等 buff 的详细规则。
    public Text contentText;

    // 上一次显示的文字。只有文字真的变了才重新测量高度并调整面板大小，避免每帧悬停刷新时白白重建布局。
    private string lastDisplayedText;

    /// <summary>
    /// 显示或更新 buff 说明面板，并把面板摆到鼠标旁边。
    /// 调用时机：BuffHoverTrigger 在鼠标进入 buff 文字时每帧调用（Update 里保持跟随并实时刷新层数）。
    /// 参数 canvas：说明面板挂在哪个 Canvas 下；为空时直接不显示，避免报错。
    /// 参数 font：中文文字使用的字体，可以为 null。
    /// 参数 text：要显示的说明文字，由 BuildDescription 生成。
    /// 参数 screenPosition：当前鼠标屏幕坐标（Input.mousePosition），用来决定面板出现在哪里。
    /// 没有返回值。副作用：第一次调用会创建面板物体；之后复用并放到 Canvas 最上层。
    /// </summary>
    public static void Show(Canvas canvas, Font font, string text, Vector2 screenPosition)
    {
        if (canvas == null)
        {
            return;
        }

        if (currentInstance == null)
        {
            currentInstance = Create(canvas.transform, font);
        }

        RectTransform canvasRect = canvas.GetComponent<RectTransform>();
        RectTransform rootRect = currentInstance.GetComponent<RectTransform>();

        if (currentInstance.contentText != null)
        {
            currentInstance.contentText.text = text;

            // 每次换文字后重新测量这段文字需要多高，并把面板底板拉到刚好装下它，
            // 避免像之前那样固定 200 高、文字一多就溢出到黑框外面。
            // preferredHeight 会按当前宽度自动算上换行后的总高度，所以必须在设置好 text 之后再取。
            float textHeight = currentInstance.contentText.preferredHeight;
            float panelHeight = Mathf.Max(80f, textHeight + 24f);
            if (canvasRect != null)
            {
                // 防止文字极端长时面板高过整个屏幕：最多贴着屏幕上下各留 10px。
                panelHeight = Mathf.Min(panelHeight, Mathf.Max(80f, canvasRect.rect.height - 20f));
            }
            if (rootRect != null)
            {
                rootRect.sizeDelta = new Vector2(760f, panelHeight);
            }
        }

        currentInstance.gameObject.SetActive(true);
        currentInstance.transform.SetAsLastSibling();
        currentInstance.PlaceNearMouse(canvas, screenPosition);
    }

    /// <summary>
    /// 隐藏 buff 说明面板。
    /// 调用时机：鼠标离开 buff 文字、或者战斗界面整体隐藏/弹窗盖住时由 BuffHoverTrigger / BattleUITest 调用。
    /// 没有参数，也没有返回值。副作用：把面板物体设为隐藏，下次 Show 会复用。
    /// </summary>
    public static void Hide()
    {
        if (currentInstance != null)
        {
            currentInstance.gameObject.SetActive(false);
        }
    }

    /// <summary>
    /// 根据一组 buff 拼出悬停说明文字。
    /// 调用时机：BuffHoverTrigger 每次刷新说明时调用。
    /// 参数 buffs：要说明的 buff 列表（玩家或怪物身上的都行）。
    /// 返回值：拼好的多行说明文字；没有 buff 时返回“当前没有 buff。”。
    /// 为什么层数小于等于 0 的条目不显示：规则要求毒层数降到 0 立即消失，
    /// 这里过滤掉能保证悬停说明里不会出现已经是 0 层却还挂着的旧条目。
    /// </summary>
    public static string BuildDescription(List<BuffEntry> buffs)
    {
        if (buffs == null || buffs.Count == 0)
        {
            return "当前没有 buff。";
        }

        // 先把同种 buff 的独立条目归到一起：有持续时间的 buff 每次施加都是单独一条（各自倒计时），
        // 说明面板里要把总层数、每批层数和各自剩余回合都讲清楚，玩家才看得懂为什么“3 层强化”会分批消失。
        List<BuffType> typeOrder = new List<BuffType>();
        Dictionary<BuffType, List<BuffEntry>> grouped = new Dictionary<BuffType, List<BuffEntry>>();
        foreach (BuffEntry buff in buffs)
        {
            if (buff == null || buff.stacks <= 0)
            {
                continue;
            }

            if (!grouped.ContainsKey(buff.type))
            {
                grouped[buff.type] = new List<BuffEntry>();
                typeOrder.Add(buff.type);
            }
            grouped[buff.type].Add(buff);
        }

        if (typeOrder.Count == 0)
        {
            return "当前没有 buff。";
        }

        StringBuilder builder = new StringBuilder();
        for (int typeIndex = 0; typeIndex < typeOrder.Count; typeIndex++)
        {
            if (typeIndex > 0)
            {
                builder.AppendLine();
                builder.AppendLine();
            }
            builder.Append(BuildTypeDescriptionText(typeOrder[typeIndex], grouped[typeOrder[typeIndex]]));
        }

        return builder.ToString();
    }

    /// <summary>
    /// 只拼出某一种 buff 的悬停说明文字（鼠标停在哪个 buff 上就只显示那一种）。
    /// 调用时机：BuffHoverTrigger 绑定了具体 buff 种类时调用。
    /// 参数 buffs：玩家或怪物身上的全部 buff 列表。参数 type：鼠标指着的那种 buff。
    /// 返回值：只包含这种 buff 的说明文字；如果这种 buff 已经没有有效条目，返回“当前没有这种 buff。”。
    /// 为什么只过滤不合并其他种类：设计者要求“放在什么 buff 上就显示对应的效果”，避免大段说明混在一起看不清。
    /// </summary>
    public static string BuildTypeDescription(List<BuffEntry> buffs, BuffType type)
    {
        List<BuffEntry> entries = new List<BuffEntry>();
        if (buffs != null)
        {
            foreach (BuffEntry buff in buffs)
            {
                if (buff != null && buff.type == type && buff.stacks > 0)
                {
                    entries.Add(buff);
                }
            }
        }

        if (entries.Count == 0)
        {
            return "当前没有这种 buff。";
        }

        return BuildTypeDescriptionText(type, entries);
    }

    /// <summary>
    /// 拼出某一种 buff 的说明正文（不带其他种类）。BuildDescription 和 BuildTypeDescription 共用它，避免说明写两遍。
    /// 参数 type：buff 种类。参数 entries：这种 buff 已经过滤好的所有独立条目。
    /// 返回值：多行说明文字。副作用：无。
    /// </summary>
    static string BuildTypeDescriptionText(BuffType type, List<BuffEntry> entries)
    {
        // 计算这种 buff 的总层数，把各条独立记录加起来。
        int totalStacks = 0;
        foreach (BuffEntry entry in entries)
        {
            totalStacks += entry.stacks;
        }

        StringBuilder builder = new StringBuilder();

        if (type == BuffType.Poison)
        {
            // 毒的说明严格按已定规则写：没有持续时间、层数降到 0 立即消失、
            // 每次触发伤害等于当前层数、然后层数减 1；毒不算伤害来源，无视护盾，不触发反击。
            // 展示名字按设计者要求叫“蠕虫”，符合赛博网络世界观；内部枚举仍叫 Poison，避免大范围改动代码。
            builder.AppendLine("蠕虫（当前 " + totalStacks + " 层）");
            builder.AppendLine("没有持续时间，只看层数；层数降到 0 立即消失。");
            builder.Append("每次触发造成等于当前层数的伤害（现在是 " + totalStacks + " 点），然后层数减 1。\n蠕虫不算伤害来源，无视护盾，也不会触发反击。");
        }
        else if (type == BuffType.Strength)
        {
            builder.AppendLine("强化（共 " + totalStacks + " 层）");
            builder.Append("每层让自己打出的攻击伤害 +1（当前 +" + totalStacks + "），不影响蠕虫伤害和召唤物伤害。");

            // 如果有多条独立记录（例如不同回合施加的强化），逐条列出各批层数和剩余回合，说明它们各自倒计时。
            bool hasAnyRemaining = false;
            foreach (BuffEntry entry in entries)
            {
                if (entry.remainingTurns >= 0)
                {
                    hasAnyRemaining = true;
                    break;
                }
            }

            if (entries.Count > 1)
            {
                builder.Append("\n各批持续时间独立计算，互不刷新：");
                foreach (BuffEntry entry in entries)
                {
                    builder.Append("\n· " + entry.stacks + " 层，");
                    if (entry.remainingTurns >= 0)
                    {
                        builder.Append("剩余 " + entry.remainingTurns + " 回合");
                    }
                    else
                    {
                        builder.Append("没有持续时间限制");
                    }
                }
            }
            else if (hasAnyRemaining)
            {
                builder.Append("\n剩余 " + entries[0].remainingTurns + " 回合；每次触发后持续时间减 1，减到 0 就消失。");
            }
            else
            {
                builder.Append("\n没有持续时间限制。");
            }
        }
        else if (type == BuffType.Weaken)
        {
            // 第 12-6-1 小步：虚弱只有持续时间、没有层数。说明里写明效果和剩余回合。
            builder.AppendLine("虚弱");
            builder.Append("最终伤害 ×75%（先算强化加成，再乘 75%），没有层数，只看持续时间。");
            foreach (BuffEntry entry in entries)
            {
                if (entry.remainingTurns >= 0)
                {
                    builder.Append("\n剩余 " + entry.remainingTurns + " 回合。");
                    break;
                }
            }
        }
        else if (type == BuffType.Taunt)
        {
            // 第 13 步：嘲讽（永久、无层数）。写明对玩家选目标和子线程攻击的约束。
            builder.AppendLine("嘲讽");
            builder.Append("出场自带，永久有效、没有层数。场上存在带嘲讽的敌人时，玩家需要选择单体目标的程序只能选它，子线程的攻击也会优先打它。");
        }
        else
        {
            builder.AppendLine(type.ToString() + "（当前 " + totalStacks + " 层）");
            builder.Append("暂时没有更详细的说明。");
        }

        return builder.ToString();
    }

    /// <summary>
    /// 第一次需要显示说明时现场搭出面板：一块深色背景 + 一段自动换行的正文文字。
    /// 参数 parent：挂在哪个物体下面（应为 Canvas 的 Transform）。参数 font：中文字体，可以为 null。
    /// 返回值：新建好的 BuffTooltipController。
    /// 副作用：在 parent 下新增面板根物体和正文文字，并挂上本脚本。
    /// 为什么面板不接收鼠标射线：如果说明面板挡住鼠标，会产生“鼠标一移过去就被面板挡住、触发离开”的抖动，
    /// 所以背景和文字都关掉 raycastTarget，让它只负责显示。
    /// </summary>
    static BuffTooltipController Create(Transform parent, Font font)
    {
        GameObject root = new GameObject("BuffTooltip", typeof(RectTransform), typeof(Image));
        root.transform.SetParent(parent, false);

        RectTransform rootRect = root.GetComponent<RectTransform>();
        // 锚点放在 Canvas 正中央，和 ScreenPointToLocalPointInRectangle 返回的本地坐标原点一致；
        // 中心点放在面板左下角，这样 anchoredPosition 就是面板左下角相对 Canvas 中心的位置，方便夹在屏幕范围内。
        rootRect.anchorMin = new Vector2(0.5f, 0.5f);
        rootRect.anchorMax = new Vector2(0.5f, 0.5f);
        rootRect.pivot = Vector2.zero;
        rootRect.sizeDelta = new Vector2(760f, 200f);

        Image background = root.GetComponent<Image>();
        background.color = PanelColor;
        background.raycastTarget = false;

        GameObject textObject = new GameObject("Text", typeof(RectTransform));
        textObject.transform.SetParent(root.transform, false);
        RectTransform textRect = textObject.GetComponent<RectTransform>();
        textRect.anchorMin = Vector2.zero;
        textRect.anchorMax = Vector2.one;
        textRect.pivot = new Vector2(0.5f, 0.5f);
        textRect.offsetMin = new Vector2(16f, 12f);
        textRect.offsetMax = new Vector2(-16f, -12f);

        Text content = textObject.AddComponent<Text>();
        // 项目永久规则：说明面板文字必须用 SIMHEI 字体，交给 GameFonts 统一处理，不再使用内置字体兜底。
        content.font = GameFonts.GetFont(font);
        content.text = "";
        content.fontSize = 22;
        content.alignment = TextAnchor.UpperLeft;
        content.color = new Color(0.92f, 0.95f, 1f, 1f);
        content.horizontalOverflow = HorizontalWrapMode.Wrap;
        content.verticalOverflow = VerticalWrapMode.Overflow;
        content.raycastTarget = false;

        BuffTooltipController controller = root.AddComponent<BuffTooltipController>();
        controller.contentText = content;
        root.SetActive(false);
        return controller;
    }

    /// <summary>
    /// 把说明面板摆到鼠标附近，并保证面板不会跑出 Canvas 边界。
    /// 调用时机：Show 里每次刷新说明时调用。
    /// 参数 canvas：面板所在的 Canvas。参数 screenPosition：鼠标的屏幕坐标。
    /// 没有参数返回值要求，直接修改面板的 anchoredPosition。
    /// 为什么用 ScreenToLocal 再夹紧：不同分辨率下 Canvas 缩放不同，直接拿屏幕像素当 UI 坐标会错位；
    /// 换算成 Canvas 内部坐标后再限制范围，面板始终完整显示在屏幕里。
    /// </summary>
    void PlaceNearMouse(Canvas canvas, Vector2 screenPosition)
    {
        RectTransform canvasRect = canvas.GetComponent<RectTransform>();
        RectTransform selfRect = GetComponent<RectTransform>();
        if (canvasRect == null || selfRect == null)
        {
            return;
        }

        Vector2 localPoint;
        if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(canvasRect, screenPosition, null, out localPoint))
        {
            return;
        }

        // 面板默认放在鼠标右下方一点；如果超出屏幕右边/上边，就自动往左/往下收回来。
        float panelWidth = selfRect.rect.width;
        float panelHeight = selfRect.rect.height;
        Rect canvasBounds = canvasRect.rect;

        Vector2 position = localPoint + new Vector2(20f, -20f);
        float maxX = canvasBounds.xMax - panelWidth - 10f;
        float minX = canvasBounds.xMin + 10f;
        float maxY = canvasBounds.yMax - panelHeight - 10f;
        float minY = canvasBounds.yMin + 10f;
        position.x = Mathf.Clamp(position.x, minX, maxX);
        position.y = Mathf.Clamp(position.y, minY, maxY);

        selfRect.anchoredPosition = position;
    }

    /// <summary>
    /// 物体销毁时清掉静态引用，避免切换场景后下次悬停拿到已经销毁的旧面板。
    /// 调用时机：场景切换或面板被销毁时，Unity 自动调用。
    /// </summary>
    void OnDestroy()
    {
        if (currentInstance == this)
        {
            currentInstance = null;
        }
    }
}
