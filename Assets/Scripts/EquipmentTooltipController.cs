// ============================================================================
// 文件名：EquipmentTooltipController.cs
// 所在目录：Assets/Scripts/
// 负责什么：硬件图标的悬停说明小窗。硬件在界面上只显示图标（不显示名字），鼠标移到图标上时
//           弹出小窗显示：名字、档位、效果短句、背景描述、价格（可选）。
//           全场景同一时间只保留一块说明面板，复用同一个物体，不接收鼠标射线（避免挡鼠标造成抖动）。
// 不挂在场景物体上：第一次需要显示时由 EquipmentTooltipTrigger 调用静态方法 Show 动态创建，
// 挂在传入 Canvas 的最上层，跟随鼠标位置并自动夹在 Canvas 边界内。
// 和哪些脚本配合：EquipmentTooltipTrigger（挂在硬件图标上，鼠标移入移出时调用 Show/Hide）、
//                 BackpackPanelController（背包硬件栏）、RewardSelectionController（奖励三选一硬件选项）、
//                 以后的商店弹窗也会复用。
// 字体规则：所有文字统一走 GameFonts.GetFont，保证是 SIMHEI。
// ============================================================================

using System.Text;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// 硬件悬停说明小窗。和 BuffTooltipController 采用同一套思路（动态创建、鼠标跟随、按文字高度自适应面板高度）。
/// </summary>
public class EquipmentTooltipController : MonoBehaviour
{
    // 说明面板背景色，和共享设置/背包/buff 说明保持同一套深色风格。
    private static readonly Color PanelColor = new Color(0.05f, 0.07f, 0.1f, 0.96f);

    // 当前场景里已经创建好的说明面板。场景切换后旧物体会被销毁，OnDestroy 会清空它。
    private static EquipmentTooltipController currentInstance;

    [Header("界面引用")]

    [Tooltip("说明面板里的正文文字组件，显示硬件的名字、效果和描述。")]
    public Text contentText;

    /// <summary>
    /// 显示或更新硬件说明面板，并把面板摆到鼠标附近。
    /// 调用时机：EquipmentTooltipTrigger 在鼠标移入硬件图标时调用。
    /// 参数 canvas：面板挂在哪个 Canvas 下；为空时不显示，避免报错。
    /// 参数 font：中文字体，可以为 null（走 GameFonts 兜底）。
    /// 参数 equipment：要显示说明的硬件数据（可为 null，显示兜底提示）。
    /// 参数 showPrice：是否在说明里附带价格（奖励/背包不显示价格，商店显示价格）。
    /// 参数 screenPosition：鼠标屏幕坐标，决定面板出现在哪里。
    /// 没有返回值。副作用：第一次调用会创建面板物体；之后复用并放到 Canvas 最上层。
    /// </summary>
    public static void Show(Canvas canvas, Font font, EquipmentData equipment, bool showPrice, Vector2 screenPosition)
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
            currentInstance.contentText.text = BuildDescription(equipment, showPrice);

            // 每次换文字后按 preferredHeight 重新计算面板高度，避免文字多时溢出。
            float textHeight = currentInstance.contentText.preferredHeight;
            float panelHeight = Mathf.Max(90f, textHeight + 24f);
            if (canvasRect != null)
            {
                panelHeight = Mathf.Min(panelHeight, Mathf.Max(90f, canvasRect.rect.height - 20f));
            }
            if (rootRect != null)
            {
                rootRect.sizeDelta = new Vector2(520f, panelHeight);
            }
        }

        currentInstance.gameObject.SetActive(true);
        currentInstance.transform.SetAsLastSibling();
        currentInstance.PlaceNearMouse(canvas, screenPosition);
    }

    /// <summary>
    /// 显示任意自定义文本的说明小窗（第 10-5 小步：商店里“移除程序”服务按钮悬停时使用，显示效果说明和当前价格）。
    /// 调用时机：商店服务按钮的悬停触发器鼠标移入/每帧刷新时调用。
    /// 参数 canvas：面板所在 Canvas；参数 font：中文字体可为 null；参数 text：说明文字；参数 screenPosition：鼠标屏幕坐标。
    /// 没有返回值。副作用：创建/复用面板并放到 Canvas 最上层。
    /// </summary>
    public static void ShowText(Canvas canvas, Font font, string text, Vector2 screenPosition)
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
            currentInstance.contentText.text = text == null ? "" : text;
            float textHeight = currentInstance.contentText.preferredHeight;
            float panelHeight = Mathf.Max(90f, textHeight + 24f);
            if (canvasRect != null)
            {
                panelHeight = Mathf.Min(panelHeight, Mathf.Max(90f, canvasRect.rect.height - 20f));
            }
            if (rootRect != null)
            {
                rootRect.sizeDelta = new Vector2(520f, panelHeight);
            }
        }

        currentInstance.gameObject.SetActive(true);
        currentInstance.transform.SetAsLastSibling();
        currentInstance.PlaceNearMouse(canvas, screenPosition);
    }

    /// <summary>
    /// 隐藏硬件说明面板。调用时机：鼠标移出硬件图标、面板/界面关闭、场景切换时调用。
    /// 没有参数，也没有返回值。副作用：把面板隐藏，下次 Show 会复用。
    /// </summary>
    public static void Hide()
    {
        if (currentInstance != null)
        {
            currentInstance.gameObject.SetActive(false);
        }
    }

    /// <summary>
    /// 拼出硬件说明文字。规则要求界面上硬件只显示图标、悬停才显示效果/描述，所以这里包含名字、档位、效果和背景描述。
    /// 参数 equipment：硬件数据；参数 showPrice：是否附带价格。
    /// 返回值：多行说明文字；equipment 为空时返回兜底提示。
    /// </summary>
    public static string BuildDescription(EquipmentData equipment, bool showPrice)
    {
        if (equipment == null)
        {
            return "未知硬件";
        }

        StringBuilder builder = new StringBuilder();
        string name = string.IsNullOrEmpty(equipment.equipmentName) ? "未命名硬件" : equipment.equipmentName;
        builder.Append(name);
        // 档位文字只作为说明小窗信息展示（界面主区域仍只显示图标）。
        string tierText = equipment.tier == EquipmentTier.Top ? "顶级" : (equipment.tier == EquipmentTier.Strong ? "强力" : "普通");
        builder.Append("（").Append(tierText).Append("）");
        if (showPrice)
        {
            builder.Append("  价格 ").Append(equipment.price).Append(" 信用点");
        }
        builder.Append("\n效果：").Append(string.IsNullOrEmpty(equipment.effectText) ? "暂无效果说明" : equipment.effectText);
        if (!string.IsNullOrEmpty(equipment.description))
        {
            builder.Append("\n").Append(equipment.description);
        }
        return builder.ToString();
    }

    /// <summary>
    /// 第一次需要显示时现场搭出面板：一块深色背景 + 一段自动换行的正文文字。
    /// 参数 parent：挂在哪个物体下面（应为 Canvas 的 Transform）；参数 font：中文字体，可为 null。
    /// 返回值：新建好的 EquipmentTooltipController。副作用：在 parent 下新增面板物体和文字并挂本脚本。
    /// 为什么面板不接收鼠标射线：避免挡住下面的图标造成“鼠标一移过去就触发移出”的抖动。
    /// </summary>
    static EquipmentTooltipController Create(Transform parent, Font font)
    {
        GameObject root = new GameObject("EquipmentTooltip", typeof(RectTransform), typeof(Image));
        root.transform.SetParent(parent, false);

        RectTransform rootRect = root.GetComponent<RectTransform>();
        rootRect.anchorMin = new Vector2(0.5f, 0.5f);
        rootRect.anchorMax = new Vector2(0.5f, 0.5f);
        rootRect.pivot = Vector2.zero;
        rootRect.sizeDelta = new Vector2(520f, 160f);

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
        content.font = GameFonts.GetFont(font);
        content.text = "";
        content.fontSize = 22;
        content.alignment = TextAnchor.UpperLeft;
        content.color = new Color(0.92f, 0.95f, 1f, 1f);
        content.horizontalOverflow = HorizontalWrapMode.Wrap;
        content.verticalOverflow = VerticalWrapMode.Overflow;
        content.raycastTarget = false;

        EquipmentTooltipController controller = root.AddComponent<EquipmentTooltipController>();
        controller.contentText = content;
        root.SetActive(false);
        return controller;
    }

    /// <summary>
    /// 把说明面板摆到鼠标附近，并夹在 Canvas 边界内，保证不会跑出屏幕。
    /// 调用时机：Show 每次刷新说明时调用。参数 canvas：面板所在 Canvas；参数 screenPosition：鼠标屏幕坐标。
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
    /// </summary>
    void OnDestroy()
    {
        if (currentInstance == this)
        {
            currentInstance = null;
        }
    }
}
