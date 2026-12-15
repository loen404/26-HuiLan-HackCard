using System;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// 事件占位弹窗控制器。第 2/3 步先把事件做成 MapScene 内弹出的空面板，具体事件内容以后再填。
/// 这个脚本不需要挂在场景里：第一次点事件节点时，由 MapUIController 调用静态方法 Create 在 MapCanvas 下动态搭出整个弹窗，
/// 并把本脚本挂在弹窗根物体上。之后重复打开同一个弹窗，只换标题文字和回调。
///
/// 界面结构（全部由代码生成）：
///   根物体 EventPopup（铺满屏幕的半透明黑色遮罩，接收鼠标点击，挡住后面的地图按钮）
///   └─ Box（居中的深色面板）
///       ├─ Title（标题“未知事件”）
///       ├─ Body（占位说明文字）
///       └─ ConfirmButton（“完成”按钮，点了以后推进地图节点并关闭弹窗）
///
/// 和哪些脚本配合：MapUIController（调用 Create 创建、调用 Show 打开、点完成时回调它推进节点），
/// GameManager（由 MapUIController 负责读写进度，本脚本只做界面和回调）。
/// 注意：弹窗创建后会被 MapUIController 挪到功能行（TopBar）下面，保证事件进行中顶栏的“设置”按钮还能点到。
/// </summary>
public class EventPanelController : MonoBehaviour
{
    [Header("界面引用")]

    [Tooltip("弹窗标题文字，例如“未知事件”。")]
    public Text titleText;

    [Tooltip("弹窗正文占位文字。第 9 步接入真实事件内容时会在这里显示事件描述。")]
    public Text bodyText;

    [Tooltip("弹窗底部的“完成”按钮。点击后触发回调，由地图控制器推进节点并关闭弹窗。")]
    public Button confirmButton;

    // 点“完成”后要执行的回调。由 MapUIController 在 Show 时传入。
    // 为什么用回调而不是让弹窗直接调用地图控制器：弹窗不需要知道地图进度细节，谁打开它就由谁负责收尾，耦合更低。
    private Action onConfirmCallback;

    /// <summary>
    /// 在指定父物体（地图 Canvas）下动态创建一整个事件占位弹窗，并返回它的控制器。
    /// 调用时机：MapUIController 第一次打开事件节点时调用一次，之后复用同一个弹窗实例。
    /// 参数 canvasTransform：弹窗挂在哪个 Transform 下（应为 MapCanvas）。
    /// 参数 font：中文文字使用的字体，可以为 null（那样中文可能显示成方块）。
    /// 返回值：新建好的 EventPanelController。
    /// 副作用：在 canvasTransform 下新增若干 UI 物体；刚创建时弹窗是显示状态，由调用方紧接着调用 Show 设置内容。
    /// </summary>
    public static EventPanelController Create(Transform canvasTransform, Font font)
    {
        // 根物体：铺满屏幕的半透明遮罩。颜色 alpha 0.7，能隐约看到地图；raycastTarget 保持默认的 true，
        // 这样鼠标点弹窗以外的地方会落在遮罩上，不会误点到底下的节点按钮。
        GameObject root = new GameObject("EventPopup", typeof(RectTransform), typeof(Image));
        root.transform.SetParent(canvasTransform, false);
        RectTransform rootRect = root.GetComponent<RectTransform>();
        StretchFull(rootRect);
        root.GetComponent<Image>().color = new Color(0f, 0f, 0f, 0.7f);

        // 居中面板：深色底，大小 1040x620，在 1920x1080 下四周留足空间。
        GameObject box = new GameObject("Box", typeof(RectTransform), typeof(Image));
        box.transform.SetParent(root.transform, false);
        RectTransform boxRect = box.GetComponent<RectTransform>();
        boxRect.anchorMin = new Vector2(0.5f, 0.5f);
        boxRect.anchorMax = new Vector2(0.5f, 0.5f);
        boxRect.pivot = new Vector2(0.5f, 0.5f);
        boxRect.sizeDelta = new Vector2(1040f, 620f);
        boxRect.anchoredPosition = Vector2.zero;
        box.GetComponent<Image>().color = new Color(0.1f, 0.12f, 0.18f, 0.98f);

        // 标题：面板顶部居中，字号大一点。
        Text title = CreateText("Title", box.transform, "未知事件", font, 48, TextAnchor.MiddleCenter);
        RectTransform titleRect = title.rectTransform;
        titleRect.anchorMin = new Vector2(0.5f, 1f);
        titleRect.anchorMax = new Vector2(0.5f, 1f);
        titleRect.pivot = new Vector2(0.5f, 1f);
        titleRect.sizeDelta = new Vector2(900f, 90f);
        titleRect.anchoredPosition = new Vector2(0f, -40f);
        title.color = new Color(0.95f, 0.85f, 0.2f, 1f);

        // 正文：标题下面居中，先写占位说明，第 9 步再替换成真实事件描述。
        Text body = CreateText("Body", box.transform, "事件内容占位：具体事件将在第 9 步接入。", font, 32, TextAnchor.MiddleCenter);
        RectTransform bodyRect = body.rectTransform;
        bodyRect.anchorMin = new Vector2(0.5f, 0.5f);
        bodyRect.anchorMax = new Vector2(0.5f, 0.5f);
        bodyRect.pivot = new Vector2(0.5f, 0.5f);
        bodyRect.sizeDelta = new Vector2(900f, 320f);
        bodyRect.anchoredPosition = new Vector2(0f, 0f);
        body.color = new Color(0.92f, 0.94f, 0.98f, 1f);

        // 底部“完成”按钮。点击后只把点击转交给控制器里的 OnConfirmClicked。
        Button confirm = CreateButton("ConfirmButton", box.transform, "完成", font, 300f, 76f);
        RectTransform confirmRect = confirm.GetComponent<RectTransform>();
        confirmRect.anchorMin = new Vector2(0.5f, 0f);
        confirmRect.anchorMax = new Vector2(0.5f, 0f);
        confirmRect.pivot = new Vector2(0.5f, 0f);
        confirmRect.anchoredPosition = new Vector2(0f, 46f);

        // 挂上控制器并接好引用，这样后面打开时不用再按名字查找。
        EventPanelController controller = root.AddComponent<EventPanelController>();
        controller.titleText = title;
        controller.bodyText = body;
        controller.confirmButton = confirm;
        confirm.onClick.AddListener(controller.OnConfirmClicked);

        return controller;
    }

    /// <summary>
    /// 打开弹窗并设置内容。以后第 9 步接入真实事件时，可以从 node 找到对应事件数据填进 titleText / bodyText，
    /// 现在先只显示占位文字。
    /// 调用时机：MapUIController 点击事件节点时、以及从事件中途暂时退出后点继续游戏回到地图时调用。
    /// 参数 Node：要显示的事件节点，可以只用来做日志或以后查事件数据，这里先判空保护。
    /// 参数 confirmCallback：玩家点“完成”后要执行的回调（MapUIController 用它推进节点并刷新地图）。
    /// 没有返回值。副作用：记录回调、显示弹窗。
    /// </summary>
    public void Show(MapNode Node, Action confirmCallback)
    {
        onConfirmCallback = confirmCallback;

        if (titleText != null)
        {
            titleText.text = "未知事件";
        }

        if (bodyText != null)
        {
            bodyText.text = "事件内容占位：具体事件将在第 9 步接入。";
        }

        gameObject.SetActive(true);
        transform.SetAsLastSibling();

        Debug.Log("打开事件占位弹窗：Sector " + (Node != null ? Node.sector.ToString() : "?")
            + ", Floor " + (Node != null ? Node.floorInSector.ToString() : "?"));
    }

    /// <summary>
    /// 关闭并隐藏弹窗。
    /// 调用时机：玩家点“完成”确认后、或 MapUIController 完成节点结算后调用。
    /// 没有参数，也没有返回值。副作用：弹窗物体隐藏，回调保留到下次 Show 覆盖。
    /// </summary>
    public void Hide()
    {
        gameObject.SetActive(false);
    }

    /// <summary>
    /// “完成”按钮的点击处理。先把回调取出来保存成局部变量再清空，防止回调里又触发其他逻辑导致重复调用；
    /// 然后执行回调，由打开它的 MapUIController 负责推进节点和关掉弹窗。
    /// 调用时机：玩家点击弹窗底部的“完成”按钮时，由按钮事件调用。
    /// 没有参数，也没有返回值。副作用：执行 onConfirmCallback。
    /// </summary>
    void OnConfirmClicked()
    {
        Action callback = onConfirmCallback;
        onConfirmCallback = null;

        if (callback != null)
        {
            callback();
        }
    }

    /// <summary>
    /// 创建一个 Legacy Text 子物体，设好字体、字号、对齐和溢出方式。
    /// 参数 objectName：物体名字。参数 parent：挂在谁下面。参数 content：初始文字。
    /// 参数 font：字体，可以为 null。参数 fontSize：字号。参数 alignment：对齐方式。
    /// 返回值：生成好的 Text 组件。
    /// 为什么 raycastTarget 设为 false：文字只负责显示，不应挡住鼠标事件。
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
    /// 创建一个简单按钮：深蓝色底 Image、Button 组件、铺满按钮的居中文字子物体。
    /// 参数 objectName：物体名字。参数 parent：挂在谁下面。参数 label：按钮文字。
    /// 参数 font：字体，可以为 null。参数 width、height：按钮尺寸。
    /// 返回值：生成好的 Button 组件。
    /// 为什么颜色同时写进 Image 和 Button.colors：Button 会用自己的 ColorBlock 覆盖 Image 颜色，不写就会变成默认白色。
    /// </summary>
    static Button CreateButton(string objectName, Transform parent, string label, Font font, float width, float height)
    {
        GameObject buttonObject = new GameObject(objectName, typeof(RectTransform), typeof(Image), typeof(Button));
        buttonObject.transform.SetParent(parent, false);

        RectTransform rect = buttonObject.GetComponent<RectTransform>();
        rect.sizeDelta = new Vector2(width, height);

        Color baseColor = new Color(0.16f, 0.32f, 0.45f, 1f);
        Image image = buttonObject.GetComponent<Image>();
        image.color = baseColor;

        Button button = buttonObject.GetComponent<Button>();
        button.targetGraphic = image;
        ColorBlock colors = button.colors;
        colors.normalColor = baseColor;
        colors.highlightedColor = Color.Lerp(baseColor, Color.white, 0.2f);
        colors.pressedColor = Color.Lerp(baseColor, Color.black, 0.2f);
        colors.selectedColor = baseColor;
        colors.colorMultiplier = 1f;
        colors.fadeDuration = 0.1f;
        button.colors = colors;

        Text text = CreateText("Text", buttonObject.transform, label, font, 30, TextAnchor.MiddleCenter);
        StretchFull(text.rectTransform);
        return button;
    }

    /// <summary>
    /// 让 RectTransform 铺满父物体，四边不留空隙。
    /// 调用时机：创建遮罩和按钮文字时调用。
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
