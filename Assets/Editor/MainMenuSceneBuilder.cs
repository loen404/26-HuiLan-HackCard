using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.Playables;
using UnityEngine.Rendering.Universal;
using UnityEngine.Timeline;
using UnityEngine.UI;

/// <summary>
/// 编辑器菜单工具。点击 Tools/搭建主界面和入场动画，会自动创建 MainMenu 场景：
/// 主菜单按钮、规则书和设置面板、入场动画容器、Timeline，并把 MainMenuController 和 IntroController 的引用全部接好。
/// 运行后 MainMenu 会被放到 Build Settings 的第一位。只在编辑器里运行，不会被打进游戏。
///
/// 和哪些脚本配合：MainMenuController 和 IntroController（这里会自动接好它们的按钮和物体引用）。
/// 调用时机：点击 Tools/搭建主界面和入场动画 时运行。
/// </summary>
public static class MainMenuSceneBuilder
{
    // 场景和资源的保存路径。
    private const string ScenePath = "Assets/Scenes/MainMenu.unity";
    private const string TimelineFolderPath = "Assets/Timelines";
    private const string TimelinePath = "Assets/Timelines/IntroTimeline.playable";
    private const string FontPath = "Assets/Art/SIMHEI.TTF";
    private const string IntroImageFolderPath = "Assets/Art/Intro";

    // 参考分辨率与其他场景保持一致。
    private static readonly Vector2 ReferenceResolution = new Vector2(1920f, 1080f);

    // 颜色。
    private static readonly Color BackgroundColor = new Color(0.05f, 0.07f, 0.1f, 1f);
    private static readonly Color ButtonColor = new Color(0.12f, 0.2f, 0.28f, 1f);
    private static readonly Color PanelColor = new Color(0.05f, 0.07f, 0.1f, 0.96f);
    private static readonly Color SliderBackgroundColor = new Color(0.25f, 0.25f, 0.3f, 1f);
    private static readonly Color SliderFillColor = new Color(0.2f, 0.7f, 0.9f, 1f);

    // 尺寸和位置。坐标以屏幕中心为 (0, 0)，向上为正。
    private static readonly Vector2 TitleSize = new Vector2(1400f, 140f);
    private static readonly Vector2 TitlePosition = new Vector2(0f, 300f);
    private static readonly Vector2 ButtonGroupSize = new Vector2(400f, 380f);
    private static readonly Vector2 ButtonGroupPosition = new Vector2(0f, -80f);
    private static readonly Vector2 MenuButtonSize = new Vector2(400f, 80f);
    private static readonly Vector2 PanelTitleSize = new Vector2(600f, 100f);
    private static readonly Vector2 PanelTitlePosition = new Vector2(0f, 420f);
    private static readonly Vector2 PanelBodySize = new Vector2(1200f, 600f);
    private static readonly Vector2 BackButtonSize = new Vector2(240f, 70f);
    private static readonly Vector2 BackButtonPosition = new Vector2(0f, -420f);
    private static readonly Vector2 SliderSize = new Vector2(500f, 30f);
    private static readonly Vector2 SliderLabelSize = new Vector2(240f, 60f);
    private static readonly Vector2 SubtitleSize = new Vector2(1400f, 120f);
    private static readonly Vector2 SubtitlePosition = new Vector2(0f, -400f);
    private static readonly Vector2 SkipButtonSize = new Vector2(160f, 60f);
    private static readonly Vector2 SkipButtonPosition = new Vector2(840f, 470f);

    // 入场图片支持的扩展名，按顺序查找。美术交 PNG 或 JPG 都可以。
    private static readonly string[] IntroImageExtensions = { ".png", ".jpg" };

    // 入场动画 6 个镜头。imageIndex 对应 intro_01 到 intro_06，扩展名由 IntroImageExtensions 决定。开始和结束的单位是秒。
    private static readonly IntroShotData[] IntroShots =
    {
        new IntroShotData(1, 0.0, 4.0, ""),
        new IntroShotData(2, 4.0, 9.0, "正在连接……\n目标：中央数据防火墙"),
        new IntroShotData(3, 9.0, 15.0, "这是一座由超级 AI 守护的防火墙。"),
        new IntroShotData(4, 15.0, 21.0, "没有人见过入侵者。\n但防火墙已经察觉到了。"),
        new IntroShotData(5, 21.0, 26.0, "警告。检测到未授权访问。"),
        new IntroShotData(6, 26.0, 30.0, "入侵，开始。"),
    };

    /// <summary>
    /// 单个入场镜头的数据。只保存编号、时间和字幕，不继承 MonoBehaviour。
    /// </summary>
    private struct IntroShotData
    {
        public int imageIndex;
        public double startSeconds;
        public double endSeconds;
        public string subtitle;

        public IntroShotData(int index, double start, double end, string text)
        {
            imageIndex = index;
            startSeconds = start;
            endSeconds = end;
            subtitle = text;
        }
    }

    /// <summary>
    /// 主菜单生成的关键物体。创建完成后用它把引用交给 MainMenuController。
    /// </summary>
    private class MenuParts
    {
        public GameObject MenuRoot;
        public Button StartButton;
        public Button RulesButton;
        public Button SettingsButton;
        public Button QuitButton;
        public GameObject RulesPanel;
        public GameObject SettingsPanel;
        public Button RulesBackButton;
        public Button SettingsBackButton;
    }

    /// <summary>
    /// 入场动画生成的关键物体。创建完成后用它把引用交给 IntroController。
    /// </summary>
    private class IntroParts
    {
        public GameObject IntroRoot;
        public PlayableDirector Director;
        public Button SkipButton;
        public List<GameObject> Shots = new List<GameObject>();
        public int MissingImageCount;
    }

    /// <summary>
    /// 菜单入口：从零搭建 MainMenu 场景，保存后放到 Build Settings 第一位。
    /// </summary>
    [MenuItem("Tools/搭建主界面和入场动画")]
    public static void BuildMainMenuScene()
    {
        // 先保存当前打开的场景，避免新建场景时丢掉你正在改的内容。用户点取消就整体放弃。
        if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())
        {
            Debug.Log("已取消搭建主界面，没有任何改动。");
            return;
        }

        if (!ConfirmReplaceExistingFiles())
        {
            Debug.Log("已取消搭建主界面，没有任何改动。");
            return;
        }

        UnityEngine.SceneManagement.Scene scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

        CreateCameraAndLight();
        Canvas canvas = CreateCanvas();
        CreateEventSystem();
        Font chineseFont = LoadChineseFont();

        // 层级顺序很重要：后创建的物体画在上面。背景最先建，入场动画容器最后建。
        CreateFullScreenImage("Background", canvas.transform, BackgroundColor);
        MenuParts menu = CreateMenu(canvas.transform, chineseFont);
        IntroParts intro = CreateIntro(canvas.transform, chineseFont);
        CreateAudioPlaceholder();
        CreateIntroTimeline(intro);
        ConnectScripts(canvas, menu, intro);

        if (!EditorSceneManager.SaveScene(scene, ScenePath))
        {
            Debug.LogError("保存 MainMenu 场景失败，请检查 Assets/Scenes 文件夹是否存在。");
            return;
        }

        AssetDatabase.SaveAssets();
        SetMainMenuAsFirstBuildScene();

        Debug.Log("主界面和入场动画已搭建完成。缺少的入场图片数量：" + intro.MissingImageCount + "。图片放入 Assets/Art/Intro 后，用 Tools/只刷新入场图片 即可。");
    }

    /// <summary>
    /// 菜单入口：只把入场图片重新绑定到当前打开的 MainMenu 场景，不重建其他内容。
    /// 美术交图后用它，可以保留你在场景里手动调整过的布局。
    /// </summary>
    [MenuItem("Tools/只刷新入场图片")]
    public static void RefreshIntroImages()
    {
        GameObject canvasObject = GameObject.Find("Canvas");
        if (canvasObject == null)
        {
            Debug.LogError("当前场景里没有 Canvas，请先打开 MainMenu 场景。");
            return;
        }

        Transform introTransform = canvasObject.transform.Find("IntroRoot");
        if (introTransform == null)
        {
            Debug.LogError("Canvas 下没有 IntroRoot，请先运行 Tools/搭建主界面和入场动画。");
            return;
        }

        int missingCount = 0;
        foreach (IntroShotData shotData in IntroShots)
        {
            // Transform.Find 能找到未激活的子物体，所以镜头在默认隐藏时也能正确绑定。
            Transform shotTransform = introTransform.Find(GetShotName(shotData.imageIndex));
            if (shotTransform == null)
            {
                continue;
            }

            Sprite sprite = LoadIntroSprite(shotData.imageIndex);
            ApplyShotSprite(shotTransform.GetComponent<Image>(), sprite);

            if (sprite == null)
            {
                missingCount++;
            }
        }

        UnityEngine.SceneManagement.Scene scene = UnityEngine.SceneManagement.SceneManager.GetActiveScene();
        EditorSceneManager.SaveScene(scene);

        Debug.Log("入场图片已刷新。仍缺少 " + missingCount + " 张图片，缺的镜头会显示黑屏。");
    }

    /// <summary>
    /// 如果 MainMenu 场景或 Timeline 已存在，弹窗确认是否覆盖。返回 true 表示可以继续。
    /// </summary>
    private static bool ConfirmReplaceExistingFiles()
    {
        bool hasOldScene = AssetDatabase.LoadAssetAtPath<SceneAsset>(ScenePath) != null;
        bool hasOldTimeline = AssetDatabase.LoadAssetAtPath<TimelineAsset>(TimelinePath) != null;

        if (!hasOldScene && !hasOldTimeline)
        {
            return true;
        }

        string message = "检测到已有的 MainMenu 场景或入场动画 Timeline。\n" +
                         "继续会覆盖 MainMenu.unity 和 IntroTimeline.playable，你在这两个文件里手动改过的内容会丢失。\n" +
                         "MapScene 和 BattleScene 不会被修改。";

        return EditorUtility.DisplayDialog("覆盖主界面", message, "覆盖", "取消");
    }

    /// <summary>
    /// 创建主摄像机和 2D 全局光。URP 2D 项目需要 UniversalAdditionalCameraData 和 Light2D，才能和其他场景一致地渲染。
    /// </summary>
    private static void CreateCameraAndLight()
    {
        GameObject cameraObject = new GameObject("Main Camera");
        cameraObject.tag = "MainCamera";
        cameraObject.transform.position = new Vector3(0f, 0f, -10f);

        Camera mainCamera = cameraObject.AddComponent<Camera>();
        mainCamera.orthographic = true;
        mainCamera.clearFlags = CameraClearFlags.SolidColor;
        mainCamera.backgroundColor = BackgroundColor;

        cameraObject.AddComponent<UniversalAdditionalCameraData>();
        cameraObject.AddComponent<AudioListener>();

        GameObject lightObject = new GameObject("Global Light 2D");
        Light2D globalLight = lightObject.AddComponent<Light2D>();
        globalLight.lightType = Light2D.LightType.Global;
    }

    /// <summary>
    /// 创建画布。渲染模式、参考分辨率与 MapScene 保持一致。
    /// </summary>
    private static Canvas CreateCanvas()
    {
        GameObject canvasObject = new GameObject(
            "Canvas",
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
        scaler.matchWidthOrHeight = 0.5f;

        return canvas;
    }

    /// <summary>
    /// 创建 EventSystem。没有它，所有按钮都点不了。新场景里不会自动生成，所以这里必须手动创建。
    /// </summary>
    private static void CreateEventSystem()
    {
        new GameObject("EventSystem", typeof(EventSystem), typeof(StandaloneInputModule));
    }

    /// <summary>
    /// 读取中文字体。找不到时给出警告，界面仍会生成，只是中文可能显示成方块。
    /// </summary>
    private static Font LoadChineseFont()
    {
        Font font = AssetDatabase.LoadAssetAtPath<Font>(FontPath);
        if (font == null)
        {
            Debug.LogWarning("没有找到中文字体 " + FontPath + "，界面文字会用默认字体，中文可能显示成方块。");
        }

        return font;
    }

    /// <summary>
    /// 创建主菜单：标题、四个按钮，以及规则书和设置两个默认隐藏的面板。
    /// 按钮放进一个 Vertical Layout Group，以后增减按钮不用手动排位。
    /// </summary>
    private static MenuParts CreateMenu(Transform canvasTransform, Font font)
    {
        MenuParts parts = new MenuParts();

        parts.MenuRoot = CreateUiObject("MenuRoot", canvasTransform);
        StretchFull(parts.MenuRoot.GetComponent<RectTransform>());

        CreateText("Title", parts.MenuRoot.transform, "赛博黑客：数据防火墙", font, 72, TitleSize, TitlePosition, TextAnchor.MiddleCenter);

        GameObject buttonGroup = CreateUiObject("ButtonGroup", parts.MenuRoot.transform);
        PlaceAtCenter(buttonGroup.GetComponent<RectTransform>(), ButtonGroupSize, ButtonGroupPosition);

        VerticalLayoutGroup layout = buttonGroup.AddComponent<VerticalLayoutGroup>();
        layout.childAlignment = TextAnchor.MiddleCenter;
        layout.spacing = 20f;
        layout.childControlWidth = false;
        layout.childControlHeight = false;
        layout.childForceExpandWidth = false;
        layout.childForceExpandHeight = false;

        // 按钮的位置由布局组决定，所以这里传入的位置是 0。
        parts.StartButton = CreateButton("StartButton", buttonGroup.transform, "开始游戏", font, MenuButtonSize, Vector2.zero);
        parts.RulesButton = CreateButton("RulesButton", buttonGroup.transform, "规则书", font, MenuButtonSize, Vector2.zero);
        parts.SettingsButton = CreateButton("SettingsButton", buttonGroup.transform, "设置", font, MenuButtonSize, Vector2.zero);
        parts.QuitButton = CreateButton("QuitButton", buttonGroup.transform, "退出", font, MenuButtonSize, Vector2.zero);

        parts.RulesPanel = CreateFullScreenImage("RulesPanel", canvasTransform, PanelColor);
        CreateText("RulesTitle", parts.RulesPanel.transform, "规则书", font, 56, PanelTitleSize, PanelTitlePosition, TextAnchor.MiddleCenter);
        CreateText("RulesBody", parts.RulesPanel.transform, "规则内容待填写。\n之后替换为 4 到 5 页规则说明。", font, 32, PanelBodySize, Vector2.zero, TextAnchor.UpperLeft);
        parts.RulesBackButton = CreateButton("RulesBackButton", parts.RulesPanel.transform, "返回", font, BackButtonSize, BackButtonPosition);

        parts.SettingsPanel = CreateFullScreenImage("SettingsPanel", canvasTransform, PanelColor);
        CreateText("SettingsTitle", parts.SettingsPanel.transform, "设置", font, 56, PanelTitleSize, PanelTitlePosition, TextAnchor.MiddleCenter);
        CreateText("SoundLabel", parts.SettingsPanel.transform, "音效", font, 36, SliderLabelSize, new Vector2(-240f, 150f), TextAnchor.MiddleLeft);
        CreateSlider("SoundSlider", parts.SettingsPanel.transform, new Vector2(140f, 150f));
        CreateText("MusicLabel", parts.SettingsPanel.transform, "音乐", font, 36, SliderLabelSize, new Vector2(-240f, 60f), TextAnchor.MiddleLeft);
        CreateSlider("MusicSlider", parts.SettingsPanel.transform, new Vector2(140f, 60f));
        parts.SettingsBackButton = CreateButton("SettingsBackButton", parts.SettingsPanel.transform, "返回", font, BackButtonSize, BackButtonPosition);

        // 两个面板默认隐藏。MainMenuController 启动时也会再隐藏一次，这里保证编辑器里的初始状态一致。
        parts.RulesPanel.SetActive(false);
        parts.SettingsPanel.SetActive(false);

        return parts;
    }

    /// <summary>
    /// 创建入场动画容器 IntroRoot 和六个镜头。容器默认隐藏，镜头默认隐藏，由 Timeline 控制显示。
    /// 容器自带黑色背景，播放时会盖住主菜单，并阻止误点。
    /// </summary>
    private static IntroParts CreateIntro(Transform canvasTransform, Font font)
    {
        IntroParts parts = new IntroParts();

        parts.IntroRoot = CreateFullScreenImage("IntroRoot", canvasTransform, Color.black);

        foreach (IntroShotData shotData in IntroShots)
        {
            GameObject shotObject = CreateFullScreenImage(GetShotName(shotData.imageIndex), parts.IntroRoot.transform, Color.black);
            Image shotImage = shotObject.GetComponent<Image>();

            Sprite sprite = LoadIntroSprite(shotData.imageIndex);
            if (sprite == null)
            {
                parts.MissingImageCount++;
            }
            ApplyShotSprite(shotImage, sprite);

            CreateSubtitle(shotObject.transform, shotData.subtitle, font);

            shotObject.SetActive(false);
            parts.Shots.Add(shotObject);
        }

        // 跳过按钮放在最后，保证它画在所有镜头上面。
        parts.SkipButton = CreateButton("SkipButton", parts.IntroRoot.transform, "跳过", font, SkipButtonSize, SkipButtonPosition);

        parts.Director = parts.IntroRoot.AddComponent<PlayableDirector>();

        parts.IntroRoot.SetActive(false);
        return parts;
    }

    /// <summary>
    /// 创建字幕。白字加黑色描边，在图片上也能看清。
    /// </summary>
    private static void CreateSubtitle(Transform shotTransform, string subtitle, Font font)
    {
        Text subtitleText = CreateText("Subtitle", shotTransform, subtitle, font, 40, SubtitleSize, SubtitlePosition, TextAnchor.MiddleCenter);
        Outline outline = subtitleText.gameObject.AddComponent<Outline>();
        outline.effectColor = Color.black;
    }

    /// <summary>
    /// 创建 Timeline 资产，为每个镜头加一条 Activation Track，并绑定到对应的镜头物体上。
    /// 同时关闭 Play On Awake，播放由 IntroController 控制。
    /// </summary>
    private static void CreateIntroTimeline(IntroParts intro)
    {
        EnsureFolder(TimelineFolderPath);

        if (AssetDatabase.LoadAssetAtPath<TimelineAsset>(TimelinePath) != null)
        {
            AssetDatabase.DeleteAsset(TimelinePath);
        }

        // 先把空的 TimelineAsset 保存成文件，再往里加轨道。这样轨道会被保存为资产的一部分。
        TimelineAsset timeline = ScriptableObject.CreateInstance<TimelineAsset>();
        AssetDatabase.CreateAsset(timeline, TimelinePath);

        intro.Director.playOnAwake = false;
        intro.Director.playableAsset = timeline;

        for (int shotIndex = 0; shotIndex < IntroShots.Length; shotIndex++)
        {
            IntroShotData shotData = IntroShots[shotIndex];
            GameObject shotObject = intro.Shots[shotIndex];

            ActivationTrack track = timeline.CreateTrack<ActivationTrack>(null, shotObject.name);
            TimelineClip clip = track.CreateDefaultClip();
            clip.start = shotData.startSeconds;
            clip.duration = shotData.endSeconds - shotData.startSeconds;

            intro.Director.SetGenericBinding(track, shotObject);
        }

        EditorUtility.SetDirty(timeline);
        AssetDatabase.SaveAssets();
    }

    /// <summary>
    /// 创建音频占位。挂着 AudioSource，但不指定音频文件，之后有音乐直接拖进去。
    /// </summary>
    private static void CreateAudioPlaceholder()
    {
        GameObject audioObject = new GameObject("AudioPlaceholder");
        AudioSource audioSource = audioObject.AddComponent<AudioSource>();
        audioSource.playOnAwake = false;
    }

    /// <summary>
    /// 把两个脚本挂到 Canvas 上，并把所有引用填好。这一步替代了手动拖拽。
    /// </summary>
    private static void ConnectScripts(Canvas canvas, MenuParts menu, IntroParts intro)
    {
        MainMenuController mainMenu = canvas.gameObject.AddComponent<MainMenuController>();
        mainMenu.startButton = menu.StartButton;
        mainMenu.rulesButton = menu.RulesButton;
        mainMenu.settingsButton = menu.SettingsButton;
        mainMenu.quitButton = menu.QuitButton;
        mainMenu.rulesPanel = menu.RulesPanel;
        mainMenu.settingsPanel = menu.SettingsPanel;
        mainMenu.rulesBackButton = menu.RulesBackButton;
        mainMenu.settingsBackButton = menu.SettingsBackButton;

        IntroController introController = canvas.gameObject.AddComponent<IntroController>();
        introController.introRoot = intro.IntroRoot;
        introController.introDirector = intro.Director;
        introController.skipButton = intro.SkipButton;
        introController.menuRoot = menu.MenuRoot;

        EditorUtility.SetDirty(mainMenu);
        EditorUtility.SetDirty(introController);
    }

    /// <summary>
    /// 把 MainMenu 放到 Build Settings 的第一位，其余场景保持原来的顺序。
    /// </summary>
    private static void SetMainMenuAsFirstBuildScene()
    {
        List<EditorBuildSettingsScene> sceneList = new List<EditorBuildSettingsScene>();
        sceneList.Add(new EditorBuildSettingsScene(ScenePath, true));

        foreach (EditorBuildSettingsScene existingScene in EditorBuildSettings.scenes)
        {
            if (existingScene.path != ScenePath)
            {
                sceneList.Add(existingScene);
            }
        }

        EditorBuildSettings.scenes = sceneList.ToArray();
    }

    /// <summary>
    /// 读取入场图片。依次查找 .png 和 .jpg，找到第一个存在的文件就用它。
    /// 两种都没有时返回 null。图片的导入类型不是 Sprite 时自动改成 Sprite。
    /// </summary>
    private static Sprite LoadIntroSprite(int imageIndex)
    {
        string baseName = "intro_" + imageIndex.ToString("00");

        foreach (string extension in IntroImageExtensions)
        {
            string fileName = baseName + extension;
            string assetPath = IntroImageFolderPath + "/" + fileName;
            string systemPath = Path.Combine(Application.dataPath, "Art", "Intro", fileName);

            if (!File.Exists(systemPath))
            {
                continue;
            }

            TextureImporter importer = AssetImporter.GetAtPath(assetPath) as TextureImporter;
            if (importer != null && importer.textureType != TextureImporterType.Sprite)
            {
                importer.textureType = TextureImporterType.Sprite;
                importer.SaveAndReimport();
            }

            return AssetDatabase.LoadAssetAtPath<Sprite>(assetPath);
        }

        return null;
    }

    /// <summary>
    /// 把图片绑到镜头上。有图时显示原图并保持比例；没图时用黑色占位，避免白屏。
    /// </summary>
    private static void ApplyShotSprite(Image shotImage, Sprite sprite)
    {
        if (sprite != null)
        {
            shotImage.sprite = sprite;
            shotImage.color = Color.white;
            shotImage.preserveAspect = true;
        }
        else
        {
            shotImage.sprite = null;
            shotImage.color = Color.black;
        }
    }

    /// <summary>
    /// 根据镜头编号返回物体名字，例如 1 返回 "Shot01"。
    /// </summary>
    private static string GetShotName(int imageIndex)
    {
        return "Shot" + imageIndex.ToString("00");
    }

    /// <summary>
    /// 创建一个带 RectTransform 的空 UI 物体，并挂到指定父物体下面。
    /// SetParent 的第二个参数 false 表示保留本地坐标，不会因为换父物体而改变位置。
    /// </summary>
    private static GameObject CreateUiObject(string objectName, Transform parent)
    {
        GameObject uiObject = new GameObject(objectName, typeof(RectTransform));
        uiObject.transform.SetParent(parent, false);
        return uiObject;
    }

    /// <summary>
    /// 创建一个铺满屏幕的 Image。背景、面板和入场容器都用它。
    /// </summary>
    private static GameObject CreateFullScreenImage(string objectName, Transform parent, Color color)
    {
        GameObject imageObject = CreateUiObject(objectName, parent);
        StretchFull(imageObject.GetComponent<RectTransform>());

        Image image = imageObject.AddComponent<Image>();
        image.color = color;

        return imageObject;
    }

    /// <summary>
    /// 创建一个 Legacy Text。字体、字号、大小、位置、对齐方式都在参数里指定。
    /// </summary>
    private static Text CreateText(string objectName, Transform parent, string content, Font font, int fontSize, Vector2 size, Vector2 position, TextAnchor alignment)
    {
        GameObject textObject = CreateUiObject(objectName, parent);
        PlaceAtCenter(textObject.GetComponent<RectTransform>(), size, position);

        Text text = textObject.AddComponent<Text>();
        text.font = font;
        text.text = content;
        text.fontSize = fontSize;
        text.alignment = alignment;
        text.color = Color.white;
        text.horizontalOverflow = HorizontalWrapMode.Wrap;
        text.verticalOverflow = VerticalWrapMode.Overflow;

        return text;
    }

    /// <summary>
    /// 创建一个按钮：背景 Image、Button 组件，以及一个铺满按钮的文字子物体。
    /// 颜色要同时写进 Image 和 Button 的 ColorBlock。只改 Image 的话，Button 启动后会把颜色覆盖掉。
    /// </summary>
    private static Button CreateButton(string objectName, Transform parent, string label, Font font, Vector2 size, Vector2 position)
    {
        GameObject buttonObject = CreateUiObject(objectName, parent);
        PlaceAtCenter(buttonObject.GetComponent<RectTransform>(), size, position);

        Image buttonImage = buttonObject.AddComponent<Image>();
        buttonImage.color = ButtonColor;

        Button button = buttonObject.AddComponent<Button>();
        button.targetGraphic = buttonImage;
        ApplyButtonColors(button, ButtonColor);

        // 文字子物体要铺满按钮，这样点击区域和文字居中都由按钮大小决定。
        Text buttonText = CreateText("Text (Legacy)", buttonObject.transform, label, font, 36, size, Vector2.zero, TextAnchor.MiddleCenter);
        StretchFull(buttonText.GetComponent<RectTransform>());

        return button;
    }

    /// <summary>
    /// 设置按钮在正常、悬停、按下时的颜色。与 MapUIController 的做法一致。
    /// </summary>
    private static void ApplyButtonColors(Button button, Color baseColor)
    {
        ColorBlock colors = button.colors;
        colors.normalColor = baseColor;
        colors.highlightedColor = Color.Lerp(baseColor, Color.white, 0.2f);
        colors.pressedColor = Color.Lerp(baseColor, Color.black, 0.2f);
        colors.selectedColor = baseColor;
        button.colors = colors;
    }

    /// <summary>
    /// 创建一个 Slider，包括背景条、填充区域和滑块。
    /// 音量数值暂时只用来显示，还没有接音频，所以这里只保证界面能拖动。
    /// </summary>
    private static Slider CreateSlider(string objectName, Transform parent, Vector2 position)
    {
        GameObject sliderObject = CreateUiObject(objectName, parent);
        PlaceAtCenter(sliderObject.GetComponent<RectTransform>(), SliderSize, position);

        Slider slider = sliderObject.AddComponent<Slider>();

        GameObject background = CreateUiObject("Background", sliderObject.transform);
        StretchFull(background.GetComponent<RectTransform>());
        background.AddComponent<Image>().color = SliderBackgroundColor;

        GameObject fillArea = CreateUiObject("Fill Area", sliderObject.transform);
        RectTransform fillAreaRect = fillArea.GetComponent<RectTransform>();
        StretchFull(fillAreaRect);
        fillAreaRect.offsetMin = new Vector2(5f, 5f);
        fillAreaRect.offsetMax = new Vector2(-15f, -5f);

        GameObject fill = CreateUiObject("Fill", fillArea.transform);
        RectTransform fillRect = fill.GetComponent<RectTransform>();
        StretchFull(fillRect);
        fill.AddComponent<Image>().color = SliderFillColor;

        GameObject handleArea = CreateUiObject("Handle Slide Area", sliderObject.transform);
        RectTransform handleAreaRect = handleArea.GetComponent<RectTransform>();
        StretchFull(handleAreaRect);
        handleAreaRect.offsetMin = new Vector2(10f, 0f);
        handleAreaRect.offsetMax = new Vector2(-10f, 0f);

        GameObject handle = CreateUiObject("Handle", handleArea.transform);
        RectTransform handleRect = handle.GetComponent<RectTransform>();
        handleRect.anchorMin = new Vector2(0.5f, 0.5f);
        handleRect.anchorMax = new Vector2(0.5f, 0.5f);
        handleRect.sizeDelta = new Vector2(20f, 30f);
        Image handleImage = handle.AddComponent<Image>();
        handleImage.color = Color.white;

        slider.fillRect = fillRect;
        slider.handleRect = handleRect;
        slider.targetGraphic = handleImage;
        slider.direction = Slider.Direction.LeftToRight;
        slider.minValue = 0f;
        slider.maxValue = 1f;
        slider.value = 1f;
        slider.wholeNumbers = false;

        return slider;
    }

    /// <summary>
    /// 如果文件夹不存在就创建。目前只用于 Assets/Timelines。
    /// </summary>
    private static void EnsureFolder(string folderPath)
    {
        if (AssetDatabase.IsValidFolder(folderPath))
        {
            return;
        }

        string parentFolder = Path.GetDirectoryName(folderPath).Replace("\\", "/");
        string newFolderName = Path.GetFileName(folderPath);
        AssetDatabase.CreateFolder(parentFolder, newFolderName);
    }

    /// <summary>
    /// 把 RectTransform 放在父物体正中间，并设置宽高和位置。
    /// </summary>
    private static void PlaceAtCenter(RectTransform rectTransform, Vector2 size, Vector2 position)
    {
        rectTransform.anchorMin = new Vector2(0.5f, 0.5f);
        rectTransform.anchorMax = new Vector2(0.5f, 0.5f);
        rectTransform.pivot = new Vector2(0.5f, 0.5f);
        rectTransform.sizeDelta = size;
        rectTransform.anchoredPosition = position;
    }

    /// <summary>
    /// 让 RectTransform 铺满父物体，四边都不留空隙。
    /// </summary>
    private static void StretchFull(RectTransform rectTransform)
    {
        rectTransform.anchorMin = new Vector2(0f, 0f);
        rectTransform.anchorMax = new Vector2(1f, 1f);
        rectTransform.pivot = new Vector2(0.5f, 0.5f);
        rectTransform.offsetMin = Vector2.zero;
        rectTransform.offsetMax = Vector2.zero;
    }
}
