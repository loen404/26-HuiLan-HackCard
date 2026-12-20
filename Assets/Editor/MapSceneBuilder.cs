using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

/// <summary>
/// 编辑器菜单工具。点击顶部菜单 Tools/一键搭建地图UI，会在当前场景里生成地图界面需要的全部内容：
/// MapCanvas（画布）、Scroll View（可上下滚动的区域）、节点按钮 Prefab，以及挂好脚本的 MapManager。
/// 脚本放在 Assets/Editor 文件夹下，只在 Unity 编辑器里运行，不会被打进游戏。
/// 和哪些脚本配合：MapGenerator 和 MapUIController（生成的 MapManager 上挂着这两个脚本，并自动接好引用）。
/// 调用时机：点击 Tools/一键搭建地图UI 时运行。
/// </summary>
public static class MapSceneBuilder
{
    // 生成出来的物体名字。运行前脚本用这些名字查找旧物体，避免场景里出现两套地图界面。
    private const string CanvasName = "MapCanvas";
    private const string ManagerName = "MapManager";

    // 节点按钮 Prefab 的保存位置。Assets/Prefabs 不存在时，脚本会自动创建。
    private const string PrefabFolderPath = "Assets/Prefabs";
    private const string ButtonPrefabPath = "Assets/Prefabs/NodeButton.prefab";

    // 界面的参考分辨率。CanvasScaler 会按这个尺寸等比缩放，换不同大小的屏幕也不会错位。
    private static readonly Vector2 ReferenceResolution = new Vector2(1920f, 1080f);

    // 滚动区域的尺寸，宽 600、高 900，放在画面正中间。高度比 1080 小，上下留出空隙。
    private static readonly Vector2 ScrollViewSize = new Vector2(600f, 900f);

    // 节点按钮的尺寸。现在按钮不再显示文字，直接用图标当按钮，所以做成 160x160 的正方形。
    private static readonly Vector2 ButtonSize = new Vector2(160f, 160f);

    // 按钮之间的垂直间距，单位是像素。
    private const float ContentSpacing = 16f;

    // Content 四周的留白。上下各留 20，第一个和最后一个按钮不会贴着边。
    private const int ContentPaddingHorizontal = 10;
    private const int ContentPaddingVertical = 20;

    // 右侧滚动条的宽度。Viewport 右边要让出这么宽的空间，否则滚动条会盖住按钮。
    private const float ScrollBarWidth = 20f;

    // 按钮文字的字号。
    private const int ButtonFontSize = 24;

    /// <summary>
    /// 菜单入口。按顺序搭建：检查旧物体、删除旧物体、画布、滚动区域、按钮模板、保存 Prefab、挂脚本并连线。
    /// </summary>
    [MenuItem("Tools/一键搭建地图UI")]
    public static void BuildMapUI()
    {
        // 场景或工程里已经有旧的地图界面时先弹窗确认，避免直接覆盖掉你改过的内容。
        if (!ConfirmReplaceExistingObjects())
        {
            Debug.Log("已取消搭建地图界面，场景没有任何改动。");
            return;
        }

        RemoveExistingMapObjects();
        EnsureEventSystemExists();

        GameObject canvasObject = CreateMapCanvas();
        ScrollRect scrollRect = CreateScrollView(canvasObject.transform, out RectTransform contentRect);

        GameObject buttonTemplate = CreateButtonTemplate(contentRect);
        GameObject buttonPrefab = SaveButtonAsPrefab(buttonTemplate);

        // 保存失败时保留场景里的模板，方便你查看结构，同时提示错误原因。
        if (buttonPrefab == null)
        {
            Debug.LogError("保存按钮 Prefab 失败，场景里的模板按钮已保留，请查看上面的报错。");
            return;
        }

        // Prefab 已经保存好，场景里的模板不再需要，删掉。
        Object.DestroyImmediate(buttonTemplate);

        GameObject managerObject = CreateMapManager(buttonPrefab, contentRect, scrollRect);

        // 把场景标记为已修改，Unity 标题栏会出现星号，提醒你按 Ctrl+S 保存。
        EditorSceneManager.MarkSceneDirty(UnityEngine.SceneManagement.SceneManager.GetActiveScene());
        Selection.activeGameObject = managerObject;

        Debug.Log("地图界面搭建完成。请按 Ctrl+S 保存场景，再点 Play 测试。");
    }

    /// <summary>
    /// 检查场景和工程里是否已经有旧的地图界面。有的话弹窗询问要不要替换。
    /// 返回 true 表示可以继续，返回 false 表示你选择了取消。
    /// </summary>
    private static bool ConfirmReplaceExistingObjects()
    {
        bool hasOldCanvas = GameObject.Find(CanvasName) != null;
        bool hasOldManager = GameObject.Find(ManagerName) != null;
        bool hasOldPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(ButtonPrefabPath) != null;

        if (!hasOldCanvas && !hasOldManager && !hasOldPrefab)
        {
            return true;
        }

        string message = "检测到已经存在旧的地图界面：\n";
        if (hasOldCanvas)
        {
            message += "- 场景里的 " + CanvasName + "\n";
        }
        if (hasOldManager)
        {
            message += "- 场景里的 " + ManagerName + "\n";
        }
        if (hasOldPrefab)
        {
            message += "- " + ButtonPrefabPath + "\n";
        }
        message += "\n继续会删除场景里的旧物体，并覆盖旧 Prefab。";

        return EditorUtility.DisplayDialog("替换旧的地图界面", message, "替换", "取消");
    }

    /// <summary>
    /// 删除场景里旧的 MapCanvas 和 MapManager。用 Undo 版本的删除方法，误删时可以 Ctrl+Z 撤销。
    /// </summary>
    private static void RemoveExistingMapObjects()
    {
        GameObject oldCanvas = GameObject.Find(CanvasName);
        if (oldCanvas != null)
        {
            Undo.DestroyObjectImmediate(oldCanvas);
        }

        GameObject oldManager = GameObject.Find(ManagerName);
        if (oldManager != null)
        {
            Undo.DestroyObjectImmediate(oldManager);
        }
    }

    /// <summary>
    /// 场景里没有 EventSystem 时才创建一个。没有它，按钮点不了，滚轮也不会响应。
    /// 已经有一个就什么都不做，避免场景里出现两个 EventSystem。
    /// </summary>
    private static void EnsureEventSystemExists()
    {
        if (Object.FindObjectOfType<EventSystem>() != null)
        {
            return;
        }

        GameObject eventSystemObject = new GameObject("EventSystem", typeof(EventSystem), typeof(StandaloneInputModule));
        Undo.RegisterCreatedObjectUndo(eventSystemObject, "创建 EventSystem");
    }

    /// <summary>
    /// 创建 Canvas。Render Mode 设为 Screen Space - Overlay，参考分辨率 1920x1080。
    /// </summary>
    private static GameObject CreateMapCanvas()
    {
        GameObject canvasObject = new GameObject(
            CanvasName,
            typeof(RectTransform),
            typeof(Canvas),
            typeof(CanvasScaler),
            typeof(GraphicRaycaster));

        Canvas canvas = canvasObject.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;

        CanvasScaler scaler = canvasObject.GetComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = ReferenceResolution;
        scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
        scaler.matchWidthOrHeight = 0.5f; // 0.5 表示宽度和高度各占一半，作为缩放依据

        Undo.RegisterCreatedObjectUndo(canvasObject, "创建地图 Canvas");
        return canvasObject;
    }

    /// <summary>
    /// 在 Canvas 下搭建滚动区域：外层 Scroll View、Viewport（裁剪超出部分）、Content（放按钮的地方）、
    /// 右侧的竖向滚动条。水平滚动关闭。通过 out 参数把 Content 交给调用方，之后还要用到它。
    /// </summary>
    private static ScrollRect CreateScrollView(Transform canvasTransform, out RectTransform contentRect)
    {
        // 最外层：居中、带深色底色的滚动区域。
        GameObject scrollViewObject = CreateUiObject("Scroll View", canvasTransform);
        RectTransform scrollViewRect = scrollViewObject.GetComponent<RectTransform>();
        PlaceAtCenter(scrollViewRect, ScrollViewSize);

        Image backgroundImage = scrollViewObject.AddComponent<Image>();
        backgroundImage.color = new Color(0.1f, 0.1f, 0.12f, 0.85f);

        // Viewport：只显示自己范围内的内容，超出部分由 RectMask2D 裁掉。
        // 现在滚动条已经隐藏，不再给右侧留滚动条的位置，所以 Viewport 直接铺满 Scroll View。
        GameObject viewportObject = CreateUiObject("Viewport", scrollViewObject.transform);
        RectTransform viewportRect = viewportObject.GetComponent<RectTransform>();
        StretchToParent(viewportRect);
        viewportObject.AddComponent<RectMask2D>();

        // Content：所有节点按钮的父物体。宽度和 Viewport 相同，高度由 ContentSizeFitter 自动撑开。
        GameObject contentObject = CreateUiObject("Content", viewportObject.transform);
        contentRect = contentObject.GetComponent<RectTransform>();
        contentRect.anchorMin = new Vector2(0f, 1f);
        contentRect.anchorMax = new Vector2(1f, 1f);
        contentRect.pivot = new Vector2(0.5f, 1f);
        contentRect.anchoredPosition = Vector2.zero;
        contentRect.sizeDelta = Vector2.zero;

        // 竖向排列按钮，间距 16，子物体居中对齐。
        VerticalLayoutGroup layoutGroup = contentObject.AddComponent<VerticalLayoutGroup>();
        layoutGroup.spacing = ContentSpacing;
        layoutGroup.childAlignment = TextAnchor.MiddleCenter;
        layoutGroup.padding = new RectOffset(
            ContentPaddingHorizontal,
            ContentPaddingHorizontal,
            ContentPaddingVertical,
            ContentPaddingVertical);
        layoutGroup.childControlWidth = true;      // 按钮宽度跟着 Content 走
        layoutGroup.childControlHeight = false;    // 按钮高度保持自己设定的值，不被布局改掉
        layoutGroup.childForceExpandWidth = true;
        layoutGroup.childForceExpandHeight = false;

        // Content 的高度随按钮数量变化，按钮多了就会变长，然后由 ScrollRect 滚动。
        ContentSizeFitter sizeFitter = contentObject.AddComponent<ContentSizeFitter>();
        sizeFitter.verticalFit = ContentSizeFitter.FitMode.PreferredSize;

        // 滚动条已经关闭：这个物体仍然创建，但默认隐藏，也不绑定给 ScrollRect。
        // 保留物体是为了以后如果想恢复滚动条，只需要把 ScrollRect.verticalScrollbar 重新指过来即可。
        GameObject scrollBarObject = CreateUiObject("Scrollbar Vertical", scrollViewObject.transform);
        RectTransform scrollBarRect = scrollBarObject.GetComponent<RectTransform>();
        scrollBarRect.anchorMin = new Vector2(1f, 0f);
        scrollBarRect.anchorMax = new Vector2(1f, 1f);
        scrollBarRect.pivot = new Vector2(1f, 0.5f);
        scrollBarRect.anchoredPosition = Vector2.zero;
        scrollBarRect.sizeDelta = new Vector2(ScrollBarWidth, 0f);

        Image scrollBarBackground = scrollBarObject.AddComponent<Image>();
        scrollBarBackground.color = new Color(0.2f, 0.2f, 0.2f, 1f);

        // Sliding Area 是滑块能移动的范围，Handle 是真正被拖动的滑块。
        GameObject slidingAreaObject = CreateUiObject("Sliding Area", scrollBarObject.transform);
        StretchToParent(slidingAreaObject.GetComponent<RectTransform>());

        GameObject handleObject = CreateUiObject("Handle", slidingAreaObject.transform);
        RectTransform handleRect = handleObject.GetComponent<RectTransform>();
        StretchToParent(handleRect);
        Image handleImage = handleObject.AddComponent<Image>();
        handleImage.color = new Color(0.7f, 0.7f, 0.7f, 1f);

        Scrollbar scrollBar = scrollBarObject.AddComponent<Scrollbar>();
        scrollBar.direction = Scrollbar.Direction.BottomToTop; // 从下往上，底部是 0，顶部是 1
        scrollBar.targetGraphic = handleImage;
        scrollBar.handleRect = handleRect;

        // 隐藏滚动条物体，界面里只看得到地图按钮，观感更干净。
        scrollBarObject.SetActive(false);

        // ScrollRect 把上面的各部分连在一起。水平滚动关掉，只允许上下滚动。
        // 滚轮灵敏度默认 1 太小，调到 35 后鼠标滚一格能移动约 35 像素，滚动才明显。
        ScrollRect scrollRect = scrollViewObject.AddComponent<ScrollRect>();
        scrollRect.horizontal = false;
        scrollRect.vertical = true;
        scrollRect.viewport = viewportRect;
        scrollRect.content = contentRect;
        scrollRect.movementType = ScrollRect.MovementType.Clamped; // 滚到头就停，不回弹
        scrollRect.scrollSensitivity = 35f;
        // 不绑定 verticalScrollbar，滑块已经关闭，滚动交给鼠标滚轮和拖动内容。
        scrollRect.verticalScrollbar = null;
        scrollRect.verticalScrollbarVisibility = ScrollRect.ScrollbarVisibility.Permanent;

        return scrollRect;
    }

    /// <summary>
    /// 在 Content 下生成按钮模板。Image 负责背景，Button 负责点击，子物体 Text (Legacy) 负责显示文字。
    /// 模板之后会保存成 Prefab，然后从场景里删掉。
    /// </summary>
    private static GameObject CreateButtonTemplate(Transform contentTransform)
    {
        GameObject buttonObject = CreateUiObject("NodeButton", contentTransform);
        RectTransform buttonRect = buttonObject.GetComponent<RectTransform>();
        PlaceAtCenter(buttonRect, ButtonSize);

        // 白色底色只是模板的默认值，MapUIController 运行时会按节点类型改成红、紫、绿、黄、黑。
        Image buttonImage = buttonObject.AddComponent<Image>();
        buttonImage.color = Color.white;

        Button button = buttonObject.AddComponent<Button>();
        button.targetGraphic = buttonImage;

        GameObject textObject = CreateUiObject("Text (Legacy)", buttonObject.transform);
        StretchToParent(textObject.GetComponent<RectTransform>());

        // 编辑器搭建脚本统一字体：这里使用 GameFontEditor.LoadSimHei() 加载 SIMHEI，不再直接读路径常量。
        // （保留 FontPath 常量只是为了不改动历史代码；新代码请直接用 GameFontEditor.SimHeiAssetPath。）
        Font chineseFont = GameFontEditor.LoadSimHei();
        if (chineseFont == null)
        {
            Debug.LogError("找不到统一字体 " + GameFontEditor.SimHeiAssetPath + "，按钮文字可能不会显示中文。");
        }

        Text label = textObject.AddComponent<Text>();
        label.font = chineseFont;
        label.text = "节点";
        label.fontSize = ButtonFontSize;
        label.alignment = TextAnchor.MiddleCenter;
        label.color = Color.white;

        return buttonObject;
    }

    /// <summary>
    /// 把按钮模板保存成 Prefab。Assets/Prefabs 不存在时先创建。
    /// 保存成功返回 Prefab 资源，失败返回 null。
    /// </summary>
    private static GameObject SaveButtonAsPrefab(GameObject buttonObject)
    {
        if (!AssetDatabase.IsValidFolder(PrefabFolderPath))
        {
            AssetDatabase.CreateFolder("Assets", "Prefabs");
        }

        GameObject savedPrefab = PrefabUtility.SaveAsPrefabAsset(buttonObject, ButtonPrefabPath, out bool success);
        return success ? savedPrefab : null;
    }

    /// <summary>
    /// 创建 MapManager 空物体，挂上 MapGenerator 和 MapUIController，并把按钮 Prefab、Content、ScrollRect 填进去。
    /// 这一步就是“自动赋值”，你不用再手动拖拽。
    /// </summary>
    private static GameObject CreateMapManager(GameObject buttonPrefab, RectTransform contentRect, ScrollRect scrollRect)
    {
        GameObject managerObject = new GameObject(ManagerName);
        managerObject.AddComponent<MapGenerator>();
        MapUIController uiController = managerObject.AddComponent<MapUIController>();

        uiController.nodeButtonPrefab = buttonPrefab;
        uiController.contentParent = contentRect;
        uiController.mapScrollRect = scrollRect;

        // 自动接上 7 张节点图标（Assets/Art/Icons/Node 下已抠好的透明 PNG）。
        // 如果图标还没放进项目，这里会是 null，界面只显示文字，不会报错。
        uiController.battleNodeIcon = AssetDatabase.LoadAssetAtPath<Sprite>("Assets/Art/Icons/Node/node_normal.png");
        uiController.eliteNodeIcon = AssetDatabase.LoadAssetAtPath<Sprite>("Assets/Art/Icons/Node/node_elite.png");
        uiController.eventNodeIcon = AssetDatabase.LoadAssetAtPath<Sprite>("Assets/Art/Icons/Node/node_event.png");
        uiController.restNodeIcon = AssetDatabase.LoadAssetAtPath<Sprite>("Assets/Art/Icons/Node/node_rest.png");
        uiController.rewardNodeIcon = AssetDatabase.LoadAssetAtPath<Sprite>("Assets/Art/Icons/Node/node_reward.png");
        uiController.bossNodeIcon = AssetDatabase.LoadAssetAtPath<Sprite>("Assets/Art/Icons/Node/node_boss.png");
        uiController.bossFinalNodeIcon = AssetDatabase.LoadAssetAtPath<Sprite>("Assets/Art/Icons/Node/node_boss_final.png");

        // 告诉 Unity 这个组件的字段被改过，保存场景时这些引用才会写进去。
        EditorUtility.SetDirty(uiController);

        Undo.RegisterCreatedObjectUndo(managerObject, "创建 MapManager");
        return managerObject;
    }

    /// <summary>
    /// 创建一个带 RectTransform 的 UI 物体，并挂到指定父物体下面。
    /// SetParent 的第二个参数 false 表示保留物体自己的本地坐标和缩放，不因换父物体而改变。
    /// </summary>
    private static GameObject CreateUiObject(string objectName, Transform parent)
    {
        GameObject uiObject = new GameObject(objectName, typeof(RectTransform));
        uiObject.transform.SetParent(parent, false);
        return uiObject;
    }

    /// <summary>
    /// 把 RectTransform 放在父物体正中间，并设置成指定的宽高。
    /// </summary>
    private static void PlaceAtCenter(RectTransform rectTransform, Vector2 size)
    {
        rectTransform.anchorMin = new Vector2(0.5f, 0.5f);
        rectTransform.anchorMax = new Vector2(0.5f, 0.5f);
        rectTransform.pivot = new Vector2(0.5f, 0.5f);
        rectTransform.sizeDelta = size;
        rectTransform.anchoredPosition = Vector2.zero;
    }

    /// <summary>
    /// 让 RectTransform 铺满父物体，四边都不留空隙。
    /// </summary>
    private static void StretchToParent(RectTransform rectTransform)
    {
        rectTransform.anchorMin = new Vector2(0f, 0f);
        rectTransform.anchorMax = new Vector2(1f, 1f);
        rectTransform.pivot = new Vector2(0.5f, 0.5f);
        rectTransform.offsetMin = Vector2.zero;
        rectTransform.offsetMax = Vector2.zero;
    }
}
