// ============================================================================
// 这个脚本负责战斗界面右上角“召唤物小图标”的说明面板。召唤物图标本身由 BattleUITest 生成，
// 鼠标悬停或点击某个召唤物图标时，由 SummonIconTrigger 调用这里，弹出攻击、生命、剩余行动次数详情。
// 不挂在场景物体上：第一次需要显示时由 SummonIconTrigger 调用静态方法 Show 动态创建，
// 挂在当前战斗场景 Canvas 的最上层，全场景只复用同一块面板。
// 和哪些脚本配合：SummonIconTrigger（触发显示/隐藏），BattleUITest（生成召唤物图标并挂触发器）。
// ============================================================================

using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// 召唤物详情说明面板控制器。显示模板是代码现场搭出来的，不依赖场景预制体。
/// 注意：这是第 6 步召唤物小图标的配套说明面板，图标美术资源后续由设计者提供，没有时用占位。
/// </summary>
public class SummonTooltipController : MonoBehaviour
{
    // 面板背景色，和 buff 悬停说明保持同一套深色风格。
    private static readonly Color PanelColor = new Color(0.05f, 0.07f, 0.1f, 0.96f);

    // 当前场景里已经创建好的说明面板。没有时为空；场景切换后旧物体会被销毁，OnDestroy 会清空它。
    private static SummonTooltipController currentInstance;

    [Header("界面引用")]

    [Tooltip("说明面板里的正文文字组件，显示召唤物的攻击、生命和剩余行动次数。")]
    public Text contentText;

    /// <summary>
    /// 显示或更新召唤物详情面板，并把面板摆到指定屏幕位置附近。
    /// 调用时机：SummonIconTrigger 在鼠标移入召唤物图标、或点击固定显示时调用。
    /// 参数 canvas：面板挂在哪个 Canvas 下；为空时直接不显示，避免报错。
    /// 参数 font：中文文字使用的字体，可以为 null。
    /// 参数 unit：要显示详情的召唤物，可以为 null（显示“没有召唤物”兜底）。
    /// 参数 screenPosition：鼠标屏幕坐标（Input.mousePosition），用来决定面板出现在哪里。
    /// 没有返回值。副作用：第一次调用会创建面板物体；之后复用并放到 Canvas 最上层。
    /// </summary>
    public static void Show(Canvas canvas, Font font, SummonUnit unit, Vector2 screenPosition)
    {
        if (canvas == null)
        {
            return;
        }

        if (currentInstance == null)
        {
            currentInstance = Create(canvas.transform, font);
        }

        if (currentInstance.contentText != null)
        {
            currentInstance.contentText.text = BuildDescription(unit);
        }

        currentInstance.gameObject.SetActive(true);
        currentInstance.transform.SetAsLastSibling();
        currentInstance.PlaceNearMouse(canvas, screenPosition);
    }

    /// <summary>
    /// 隐藏召唤物详情面板。
    /// 调用时机：鼠标离开召唤物图标、取消点击固定、或者战斗界面被弹窗/奖励界面盖住时调用。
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
    /// 拼出召唤物详情文字：名字、攻击、当前生命、剩余行动次数。
    /// 调用时机：SummonTooltipController.Show 每次刷新说明时调用。
    /// 参数 unit：要显示的召唤物。返回值：多行说明文字。
    /// 为什么每次显示都实时读取 unit 的字段：召唤物行动或被攻击后生命和剩余次数会变，悬停/固定显示时要看到最新数值。
    /// </summary>
    public static string BuildDescription(SummonUnit unit)
    {
        if (unit == null)
        {
            return "没有子线程。";
        }

        string displayName = string.IsNullOrEmpty(unit.name) ? "子线程" : unit.name;
        string tauntText = unit.taunt ? "\n嘲讽：怪物的攻击必须先打在这个子线程上" : "";
        return "子线程：" + displayName
            + "\n攻击：" + unit.attack
            + "\n生命：" + unit.health
            + "\n剩余持续回合：" + unit.actionsLeft + " 回合"
            + tauntText;
    }

    /// <summary>
    /// 第一次需要显示时现场搭出面板：一块深色背景 + 一段自动换行的正文文字。
    /// 参数 parent：挂在哪个物体下面（应为 Canvas 的 Transform）。参数 font：中文字体，可以为 null。
    /// 返回值：新建好的 SummonTooltipController。
    /// 副作用：在 parent 下新增面板根物体和正文文字，并挂上本脚本。
    /// 为什么面板不接收鼠标射线：说明面板只负责显示，不接收鼠标射线可以避免它挡住下面的图标或产生悬停抖动。
    /// </summary>
    static SummonTooltipController Create(Transform parent, Font font)
    {
        GameObject root = new GameObject("SummonTooltip", typeof(RectTransform), typeof(Image));
        root.transform.SetParent(parent, false);

        RectTransform rootRect = root.GetComponent<RectTransform>();
        // 锚点放在 Canvas 正中央，和 ScreenPointToLocalPointInRectangle 返回的本地坐标原点一致；
        // 中心点放在面板左下角，方便把 anchoredPosition 夹在屏幕范围内。
        rootRect.anchorMin = new Vector2(0.5f, 0.5f);
        rootRect.anchorMax = new Vector2(0.5f, 0.5f);
        rootRect.pivot = Vector2.zero;
        rootRect.sizeDelta = new Vector2(420f, 170f);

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

        SummonTooltipController controller = root.AddComponent<SummonTooltipController>();
        controller.contentText = content;
        root.SetActive(false);
        return controller;
    }

    /// <summary>
    /// 把说明面板摆到指定屏幕位置附近，并保证面板不会跑出 Canvas 边界。
    /// 调用时机：Show 里每次刷新说明时调用。
    /// 参数 canvas：面板所在的 Canvas。参数 screenPosition：鼠标的屏幕坐标。
    /// 没有返回值，直接修改面板的 anchoredPosition。
    /// 为什么用 ScreenPointToLocalPointInRectangle 再夹紧：不同分辨率下 Canvas 缩放不同，直接拿屏幕像素当 UI 坐标会错位。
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
