using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.Rendering.Universal;
using UnityEngine.UI;

/// <summary>
/// 编辑器菜单工具（第 2/3 步占位界面用）。点击顶部菜单 Tools/搭建休息场景与继续游戏按钮，会做三件事：
/// 1. 打开 MainMenu 场景，在按钮组里增加“继续游戏”按钮（默认隐藏，运行时由 MainMenuController 决定显示），
///    把引用接给 MainMenuController.continueButton，并把按钮组加高一点放下 5 个按钮。
/// 2. 新建独立场景 Assets/Scenes/RestScene.unity（休息区占位）：主摄像机、EventSystem、RestCanvas、
///    空白面板、返回地图按钮、共享功能行 TopBar、GameManager（带上开局卡组，方便单独打开本场景测试）。
/// 3. 把 RestScene 登记到 Build Settings（放在 BattleScene 后面，已登记就不重复加）。
/// 脚本放在 Assets/Editor 下，只在编辑器里运行，不会被打包进游戏。
/// 重复运行是安全的：已有 ContinueButton 就复用，已有 RestScene 就整场景重建覆盖，Build Settings 里已有的路径不会重复添加。
/// </summary>
public static class Step2SceneBuilder
{
    // 主菜单场景与休息场景的保存路径。
    private const string MainMenuScenePath = "Assets/Scenes/MainMenu.unity";
    private const string RestScenePath = "Assets/Scenes/RestScene.unity";
    private const string MapScenePath = "Assets/Scenes/MapScene.unity";

    // 共享功能行预制体路径与中文字体路径。
    private const string TopBarPrefabPath = "Assets/Prefabs/TopBar.prefab";
    private const string FontPath = "Assets/Art/SIMHEI.TTF";

    // 主菜单按钮的通用尺寸与颜色，和 MainMenuSceneBuilder 保持一致。
    private static readonly Vector2 MenuButtonSize = new Vector2(400f, 80f);
    private static readonly Color MenuButtonColor = new Color(0.12f, 0.2f, 0.28f, 1f);

    // 休息场景的背景色和按钮色。
    private static readonly Color RestBackgroundColor = new Color(0.05f, 0.07f, 0.1f, 1f);
    private static readonly Color RestPanelColor = new Color(0.08f, 0.1f, 0.14f, 1f);
    private static readonly Color RestButtonColor = new Color(0.16f, 0.32f, 0.45f, 1f);

    /// <summary>
    /// 菜单入口。按“先改主菜单、再建休息场景、最后写 Build Settings”的顺序执行。
    /// 调用时机：在 Unity 顶部菜单点 Tools/搭建休息场景与继续游戏按钮 时执行一次。
    /// 没有参数，也没有返回值。副作用：修改并保存 MainMenu 场景，覆盖 RestScene 场景，修改 Build Settings，最后重新打开 MapScene。
    /// </summary>
    [MenuItem("Tools/搭建休息场景与继续游戏按钮")]
    public static void BuildStep2Scenes()
    {
        if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())
        {
            Debug.Log("已取消搭建休息场景与继续游戏按钮，没有任何改动。");
            return;
        }

        Font chineseFont = AssetDatabase.LoadAssetAtPath<Font>(FontPath);
        if (chineseFont == null)
        {
            Debug.LogWarning("没有找到中文字体 " + FontPath + "，界面文字会用默认字体，中文可能显示成方块。");
        }

        // ---- 第 1 步：打开主菜单，加“继续游戏”按钮并接引用 ----
        EditorSceneManager.OpenScene(MainMenuScenePath, OpenSceneMode.Single);

        // 先把主菜单里 GameManager 的开局卡组复制一份，等会儿休息场景里的 GameManager 也要用同一份。
        List<CardData> startingDeckCopy = new List<CardData>();
        GameManager menuGameManager = Object.FindObjectOfType<GameManager>();
        if (menuGameManager != null && menuGameManager.startingDeck != null)
        {
            startingDeckCopy.AddRange(menuGameManager.startingDeck);
        }

        AddContinueButtonToMainMenu(chineseFont);
        EditorSceneManager.SaveScene(UnityEngine.SceneManagement.SceneManager.GetActiveScene());

        // ---- 第 2 步：新建休息区占位场景 ----
        BuildRestScene(chineseFont, startingDeckCopy);
        EditorSceneManager.SaveScene(UnityEngine.SceneManagement.SceneManager.GetActiveScene(), RestScenePath);

        // ---- 第 3 步：确保 RestScene 在 Build Settings 里 ----
        EnsureRestSceneInBuildSettings();

        // 最后回到 MapScene，保持和原来打开的场景一致。
        EditorSceneManager.OpenScene(MapScenePath, OpenSceneMode.Single);
        AssetDatabase.SaveAssets();

        Debug.Log("休息场景与继续游戏按钮搭建完成：MainMenu 已加继续游戏按钮，RestScene 已创建并登记到 Build Settings。");
    }

    /// <summary>
    /// 在主菜单的 ButtonGroup 下新增（或复用）“继续游戏”按钮，把引用接给 MainMenuController，并把按钮组加高。
    /// 调用时机：BuildStep2Scenes 打开 MainMenu 场景后调用一次。
    /// 参数 chineseFont：按钮文字用的中文字体，可以为 null。
    /// 副作用：可能新增按钮物体、调整按钮组尺寸、修改 MainMenuController.continueButton。
    /// 为什么复制 StartButton：这样新按钮的 Image、Button、文字子物体、字号和颜色都和现有主菜单按钮完全一致，不用重新配一遍。
    /// </summary>
    private static void AddContinueButtonToMainMenu(Font chineseFont)
    {
        GameObject buttonGroup = GameObject.Find("ButtonGroup");
        if (buttonGroup == null)
        {
            Debug.LogError("MainMenu 场景里没有找到 ButtonGroup，无法添加继续游戏按钮。");
            return;
        }

        GameObject startButtonObject = null;
        Transform startTransform = buttonGroup.transform.Find("StartButton");
        if (startTransform != null)
        {
            startButtonObject = startTransform.gameObject;
        }

        // 已经有就复用，没有就复制 StartButton 生成一个，保证重复运行不会多出一个按钮。
        Transform continueTransform = buttonGroup.transform.Find("ContinueButton");
        GameObject continueObject;
        if (continueTransform != null)
        {
            continueObject = continueTransform.gameObject;
        }
        else if (startButtonObject != null)
        {
            continueObject = Object.Instantiate(startButtonObject, buttonGroup.transform);
            continueObject.name = "ContinueButton";
        }
        else
        {
            Debug.LogError("ButtonGroup 下没有 StartButton，无法复制出继续游戏按钮。");
            return;
        }

        // 把它排在 StartButton 后面作为第二个按钮（下标 1）。
        continueObject.transform.SetSiblingIndex(1);

        // 按钮文字改成“继续游戏”。如果字体为空，保留原按钮上的字体。
        Text label = continueObject.GetComponentInChildren<Text>(true);
        if (label != null)
        {
            label.text = "继续游戏";
            if (chineseFont != null)
            {
                label.font = chineseFont;
            }
            EditorUtility.SetDirty(label);
        }

        RectTransform continueRect = continueObject.GetComponent<RectTransform>();
        if (continueRect != null)
        {
            continueRect.sizeDelta = MenuButtonSize;
            EditorUtility.SetDirty(continueRect);
        }

        // 默认隐藏，运行时 MainMenuController.Start 会根据 hasActiveRun 决定显示还是隐藏。
        continueObject.SetActive(false);

        // 把引用接给主菜单控制器。
        MainMenuController mainMenu = Object.FindObjectOfType<MainMenuController>();
        if (mainMenu != null)
        {
            mainMenu.continueButton = continueObject.GetComponent<Button>();
            EditorUtility.SetDirty(mainMenu);
        }
        else
        {
            Debug.LogError("MainMenu 场景里没有找到 MainMenuController，继续游戏按钮引用没有接上。");
        }

        // 按钮组原来高 380，只够 4 个 80 高按钮加间距；现在 5 个按钮需要约 480，加高到 500 并稍微上移居中。
        RectTransform groupRect = buttonGroup.GetComponent<RectTransform>();
        if (groupRect != null)
        {
            groupRect.sizeDelta = new Vector2(groupRect.sizeDelta.x, 500f);
            groupRect.anchoredPosition = new Vector2(groupRect.anchoredPosition.x, -60f);
            EditorUtility.SetDirty(groupRect);
        }
    }

    /// <summary>
    /// 新建一个空场景并搭出休息区占位界面：摄像机、EventSystem、RestCanvas、空白面板、占位文字、
    /// 返回地图按钮、共享功能行 TopBar、GameManager（带开局卡组）。
    /// 调用时机：BuildStep2Scenes 处理完主菜单后调用一次。
    /// 参数 chineseFont：中文字体，可以为 null。参数 startingDeck：从主菜单 GameManager 复制来的开局卡组。
    /// 副作用：新建并设为当前活动场景，但没有保存到磁盘；保存由调用方负责。
    /// </summary>
    private static void BuildRestScene(Font chineseFont, List<CardData> startingDeck)
    {
        UnityEngine.SceneManagement.Scene scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

        CreateRestCameraAndLight();
        CreateEventSystem();

        // 画布：和地图/战斗场景一样使用 Screen Space - Overlay，参考分辨率 1920x1080。
        GameObject canvasObject = new GameObject("RestCanvas", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
        Canvas canvas = canvasObject.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        CanvasScaler scaler = canvasObject.GetComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920f, 1080f);
        scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
        scaler.matchWidthOrHeight = 0.5f;

        // 空白面板：铺满屏幕的深色底，作为休息区的占位背景。
        GameObject blankPanel = CreateUiObject("BlankPanel", canvasObject.transform);
        StretchFull(blankPanel.GetComponent<RectTransform>());
        Image blankImage = blankPanel.AddComponent<Image>();
        blankImage.color = RestPanelColor;

        // 占位文字：放在屏幕中间，提示这里以后会做电脑桌面/商店，避免看起来像黑屏坏掉。
        Text placeholderText = CreateText("PlaceholderText", canvasObject.transform, "休息区内容占位（第 9 步接入电脑桌面与商店）", chineseFont, 36, TextAnchor.MiddleCenter);
        RectTransform placeholderRect = placeholderText.rectTransform;
        placeholderRect.anchorMin = new Vector2(0.5f, 0.5f);
        placeholderRect.anchorMax = new Vector2(0.5f, 0.5f);
        placeholderRect.pivot = new Vector2(0.5f, 0.5f);
        placeholderRect.sizeDelta = new Vector2(1400f, 200f);
        placeholderRect.anchoredPosition = new Vector2(0f, 20f);
        placeholderText.color = new Color(0.75f, 0.8f, 0.88f, 1f);

        // 返回地图按钮：屏幕底部居中，点击后由 RestSceneController 推进节点并切回 MapScene。
        Button returnButton = CreateButton("ReturnButton", canvasObject.transform, "返回地图", chineseFont, new Vector2(300f, 80f), new Vector2(0f, 100f));

        // 挂上休息场景控制器，并把返回按钮引用接好。
        RestSceneController controller = canvasObject.AddComponent<RestSceneController>();
        controller.returnButton = returnButton;
        EditorUtility.SetDirty(controller);
        // 共享功能行：实例化 TopBar 预制体放在 RestCanvas 最上面，showMapProgress=false，显示 currentNode 记下的节点。
        GameObject topBarPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(TopBarPrefabPath);
        if (topBarPrefab != null)
        {
            GameObject topBarObject = (GameObject)PrefabUtility.InstantiatePrefab(topBarPrefab, canvasObject.transform);
            topBarObject.name = "TopBar";
            topBarObject.transform.SetAsLastSibling();
            TopBarController topBarController = topBarObject.GetComponent<TopBarController>();
            if (topBarController != null)
            {
                topBarController.showMapProgress = false;
                EditorUtility.SetDirty(topBarController);
            }
        }
        else
        {
            Debug.LogError("没有找到 " + TopBarPrefabPath + "，休息场景没有放入共享功能行。");
        }

        // GameManager：带上开局卡组，方便在编辑器里直接打开 RestScene 测试时也不缺数据。
        GameObject gameManagerObject = new GameObject("GameManager");
        GameManager restGameManager = gameManagerObject.AddComponent<GameManager>();
        restGameManager.startingDeck = new List<CardData>(startingDeck);
        EditorUtility.SetDirty(restGameManager);

        // 场景里没有其他脚本需要额外接线了。返回场景对象，避免未使用警告。
        Debug.Log("RestScene 场景结构已搭建：" + scene.name);
    }

    /// <summary>
    /// 在 RestScene 里创建主摄像机和 2D 全局光，和其他场景一致（URP 2D 需要 UniversalAdditionalCameraData）。
    /// 调用时机：BuildRestScene 新建空场景后调用一次。
    /// </summary>
    private static void CreateRestCameraAndLight()
    {
        GameObject cameraObject = new GameObject("Main Camera");
        cameraObject.tag = "MainCamera";
        cameraObject.transform.position = new Vector3(0f, 0f, -10f);

        Camera mainCamera = cameraObject.AddComponent<Camera>();
        mainCamera.orthographic = true;
        mainCamera.clearFlags = CameraClearFlags.SolidColor;
        mainCamera.backgroundColor = RestBackgroundColor;

        cameraObject.AddComponent<UniversalAdditionalCameraData>();
        cameraObject.AddComponent<AudioListener>();

        GameObject lightObject = new GameObject("Global Light 2D");
        Light2D globalLight = lightObject.AddComponent<Light2D>();
        globalLight.lightType = Light2D.LightType.Global;
    }

    /// <summary>
    /// 场景里没有 EventSystem 就创建一个，否则所有 UI 按钮都点不了。
    /// 调用时机：BuildRestScene 里调用一次。
    /// </summary>
    private static void CreateEventSystem()
    {
        if (Object.FindObjectOfType<EventSystem>() != null)
        {
            return;
        }

        new GameObject("EventSystem", typeof(EventSystem), typeof(StandaloneInputModule));
    }

    /// <summary>
    /// 确保 RestScene 已经登记在 Build Settings 里，并且排在 BattleScene 后面。
    /// 调用时机：BuildStep2Scenes 保存完 RestScene 后调用一次。
    /// 副作用：如果列表里没有 RestScene 路径，就新建列表加进去并写回 EditorBuildSettings.scenes。
    /// 为什么用路径判断：同一个场景路径只应出现一次，否则 Build Settings 里会重复。
    /// </summary>
    private static void EnsureRestSceneInBuildSettings()
    {
        List<EditorBuildSettingsScene> scenes = new List<EditorBuildSettingsScene>(EditorBuildSettings.scenes);

        for (int i = 0; i < scenes.Count; i++)
        {
            if (scenes[i].path == RestScenePath)
            {
                // 已经登记过：保证它是启用状态，直接返回。
                if (!scenes[i].enabled)
                {
                    scenes[i] = new EditorBuildSettingsScene(RestScenePath, true);
                    EditorBuildSettings.scenes = scenes.ToArray();
                }
                return;
            }
        }

        scenes.Add(new EditorBuildSettingsScene(RestScenePath, true));
        EditorBuildSettings.scenes = scenes.ToArray();
    }

    /// <summary>
    /// 创建一个带 RectTransform 的空 UI 物体，挂到指定父物体下。
    /// 参数 objectName：物体名字。参数 parent：父物体。返回值：新物体。
    /// </summary>
    private static GameObject CreateUiObject(string objectName, Transform parent)
    {
        GameObject uiObject = new GameObject(objectName, typeof(RectTransform));
        uiObject.transform.SetParent(parent, false);
        return uiObject;
    }

    /// <summary>
    /// 创建一段 Legacy Text，字体、字号、对齐都在参数里指定，raycastTarget 设为 false。
    /// 参数 parent：挂在谁下面。参数 content：文字内容。参数 font：字体，可以为 null。
    /// 参数 fontSize：字号。参数 alignment：对齐方式。返回值：生成好的 Text 组件。
    /// </summary>
    private static Text CreateText(string objectName, Transform parent, string content, Font font, int fontSize, TextAnchor alignment)
    {
        GameObject textObject = CreateUiObject(objectName, parent);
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
    /// 创建一个按钮：根物体带 Image 和 Button，子物体是一段铺满按钮的居中文字。
    /// 参数 objectName：物体名字。参数 parent：父物体。参数 label：按钮文字。参数 font：字体，可以为 null。
    /// 参数 size：按钮宽高。参数 bottomCenterOffset：按钮中心相对屏幕底部中间锚点的偏移。
    /// 返回值：生成好的 Button 组件。
    /// </summary>
    private static Button CreateButton(string objectName, Transform parent, string label, Font font, Vector2 size, Vector2 bottomCenterOffset)
    {
        GameObject buttonObject = CreateUiObject(objectName, parent);
        RectTransform rect = buttonObject.GetComponent<RectTransform>();
        rect.anchorMin = new Vector2(0.5f, 0f);
        rect.anchorMax = new Vector2(0.5f, 0f);
        rect.pivot = new Vector2(0.5f, 0.5f);
        rect.sizeDelta = size;
        rect.anchoredPosition = bottomCenterOffset;

        Image image = buttonObject.AddComponent<Image>();
        image.color = RestButtonColor;
        Button button = buttonObject.AddComponent<Button>();
        button.targetGraphic = image;
        ColorBlock colors = button.colors;
        colors.normalColor = RestButtonColor;
        colors.highlightedColor = Color.Lerp(RestButtonColor, Color.white, 0.2f);
        colors.pressedColor = Color.Lerp(RestButtonColor, Color.black, 0.2f);
        colors.selectedColor = RestButtonColor;
        colors.colorMultiplier = 1f;
        colors.fadeDuration = 0.1f;
        button.colors = colors;

        Text text = CreateText("Text", buttonObject.transform, label, font, 32, TextAnchor.MiddleCenter);
        StretchFull(text.rectTransform);
        return button;
    }

    /// <summary>
    /// 让 RectTransform 铺满父物体，四边不留空隙。
    /// 调用时机：创建空白面板和按钮文字时调用。
    /// </summary>
    private static void StretchFull(RectTransform rect)
    {
        rect.anchorMin = Vector2.zero;
        rect.anchorMax = Vector2.one;
        rect.pivot = new Vector2(0.5f, 0.5f);
        rect.offsetMin = Vector2.zero;
        rect.offsetMax = Vector2.zero;
    }
}
