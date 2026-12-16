using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// 编辑器菜单工具。点击顶部菜单 Tools/搭建共享功能行，会做三件事：
/// 1. 生成共享功能行预制体 Assets/Prefabs/TopBar.prefab（顶端 80px 高的不透明深色横条，左侧位置文字、生命、红色警戒值、浅黄色信用点，右侧“设置”“背包”按钮）。
/// 2. 把功能行放进 MapScene（挂在 MapCanvas 下，showMapProgress 勾选，按地图当前可进入层数显示），并把地图 ScrollView 整体下移 40px 避让顶栏。
/// 3. 把功能行放进 BattleScene（挂在 Canvas 下，最后渲染保证盖在奖励面板上面），把左上角玩家三条数值文字和旧的敌人血量文字一起下移 80px 避让顶栏，
///    并把 BattleUITest.topBar 引用接好（失败/通关弹窗显示时用它把功能行藏起来）。
///
/// 脚本放在 Assets/Editor 文件夹下，只在 Unity 编辑器里运行，不会被写进正式游戏。
/// 和哪些脚本配合：TopBarController（预制体根物体上挂它，这里把文字和按钮引用全部接好）、
/// BattleUITest（接通 topBar 字段）、MapUIController 和 BattleUITest（场景里已有的界面引用按名字查）。
/// 重复运行是安全的：已有 TopBar 预制体就覆盖重建，场景里已有 TopBar 就先删掉再重新放一份，不会出现两条顶栏。
/// </summary>
public static class TopBarBuilder
{
    // 预制体保存路径。Assets/Prefabs 文件夹如果不存在会自动创建。
    private const string PrefabFolderPath = "Assets/Prefabs";
    private const string TopBarPrefabPath = "Assets/Prefabs/TopBar.prefab";

    // 中文字体路径。和其他界面保持同一份字体，避免中文显示成方块。
    private const string FontPath = "Assets/Art/SIMHEI.TTF";

    // 两个场景的路径，和 Build Settings 里的路径保持一致。
    private const string MapScenePath = "Assets/Scenes/MapScene.unity";
    private const string BattleScenePath = "Assets/Scenes/BattleScene.unity";

    // 功能行根物体在场景里的名字。重复搭建时按这个名字检查旧物体。
    private const string TopBarObjectName = "TopBar";

    // 功能行的高度，参考分辨率 1920x1080。规则要求顶部约 80px。
    private const float TopBarHeight = 80f;

    // 右侧按钮的尺寸和间距。按钮从右往左排：背包最靠右，设置紧挨在它左边。
    private const float ActionButtonWidth = 150f;
    private const float ActionButtonHeight = 56f;
    private const float ActionButtonRightMargin = 100f; // 背包按钮中心距离右边 100px，右边缘留 25px
    private const float ActionButtonGap = 20f;          // 两个按钮之间的水平间距

    // 功能行自身的不透明底色。alpha 必须是 1，规则要求顶栏不透明。
    private static readonly Color TopBarColor = new Color(0.07f, 0.09f, 0.14f, 1f);

    // 按钮底色和悬停/按下的混色方式，和主菜单按钮、战斗按钮的风格一致。
    private static readonly Color ButtonColor = new Color(0.16f, 0.32f, 0.45f, 1f);

    // 文字颜色：位置和按钮文字都用白色。
    private static readonly Color TextColor = Color.white;

    // 警戒文字颜色：用红色突出显示“警戒”这个风险数值，方便玩家一眼看到。
    private static readonly Color ThreatTextColor = new Color(1f, 0.25f, 0.25f, 1f);

    // 信用点文字颜色：用浅黄色，和红色警戒、白色生命区分开，所有界面（含战斗）都显示。
    private static readonly Color CreditTextColor = new Color(1f, 0.95f, 0.55f, 1f);

    // 地图 ScrollView 下移的距离。顶栏 80px 高，ScrollView 高 900、原来上下各留 90，
    // 下移 40px 后顶部留出 130、底部留 50，既不压在顶栏下面，也不会跑出屏幕。
    private const float MapScrollDownOffset = 40f;

    // 战斗界面左上角文字下移的距离。顶栏正好 80px 高，原位置离顶部不足 80，统统往下挪 80 才不会被盖住。
    private const float BattleTextDownOffset = 80f;

    /// <summary>
    /// 菜单入口。按顺序重建预制体，然后依次处理地图场景和战斗场景。
    /// 调用时机：开发者在 Unity 顶部菜单点 Tools/搭建共享功能行 时执行一次。
    /// 没有参数，也没有返回值。副作用：覆盖 TopBar.prefab，修改并保存 MapScene、BattleScene，最后把 MapScene 重新打开。
    /// </summary>
    [MenuItem("Tools/搭建共享功能行")]
    public static void BuildTopBar()
    {
        // 先保存当前打开的场景，避免切换场景时丢掉用户自己改的东西。用户点取消就整体放弃。
        if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())
        {
            Debug.Log("已取消搭建共享功能行，没有任何改动。");
            return;
        }

        Font chineseFont = GameFontEditor.LoadSimHei();

        // 第一步：重建 TopBar 预制体。
        GameObject prefab = RebuildTopBarPrefab(chineseFont);
        if (prefab == null)
        {
            Debug.LogError("生成 TopBar 预制体失败，请查看上面的报错。");
            return;
        }

        // 第二步：处理地图场景。地图画面本身就在 MapCanvas 下，功能行也放进去。
        EditorSceneManager.OpenScene(MapScenePath, OpenSceneMode.Single);
        PlaceTopBarInMapScene(prefab);
        EditorSceneManager.SaveScene(UnityEngine.SceneManagement.SceneManager.GetActiveScene());

        // 第三步：处理战斗场景。功能行挂在 Canvas 下，同时把左上角文字往下挪避开顶栏。
        EditorSceneManager.OpenScene(BattleScenePath, OpenSceneMode.Single);
        PlaceTopBarInBattleScene(prefab);
        EditorSceneManager.SaveScene(UnityEngine.SceneManagement.SceneManager.GetActiveScene());

        // 最后回到 MapScene，保持和原来打开的场景一致，方便直接检查。
        EditorSceneManager.OpenScene(MapScenePath, OpenSceneMode.Single);
        AssetDatabase.SaveAssets();

        Debug.Log("共享功能行搭建完成：TopBar.prefab 已生成，MapScene 和 BattleScene 已放入顶栏并完成避让。");
    }

    /// <summary>
    /// 生成（或覆盖）TopBar.prefab。先在内存里搭好完整层级并挂上 TopBarController、接好引用，再保存为预制体。
    /// 参数 chineseFont：给文字用的中文字体，可以为 null。
    /// 返回值：保存好的预制体资源；保存失败返回 null。
    /// 为什么要先挂脚本再接引用：TopBarController 的字段在保存预制体时才会被写进文件，不接好运行时按钮就没有反应。
    /// </summary>
    private static GameObject RebuildTopBarPrefab(Font chineseFont)
    {
        if (!AssetDatabase.IsValidFolder(PrefabFolderPath))
        {
            AssetDatabase.CreateFolder("Assets", "Prefabs");
        }

        // 用临时根物体搭出层级，保存成预制体后立刻销毁，不会留在场景里。
        GameObject root = new GameObject(TopBarObjectName, typeof(RectTransform));
        RectTransform rootRect = root.GetComponent<RectTransform>();

        // 锚点贴在父物体顶部并横向拉满：左右跟随父物体宽度，高度固定 80。
        rootRect.anchorMin = new Vector2(0f, 1f);
        rootRect.anchorMax = new Vector2(1f, 1f);
        rootRect.pivot = new Vector2(0.5f, 1f);
        rootRect.anchoredPosition = Vector2.zero;
        rootRect.sizeDelta = new Vector2(0f, TopBarHeight);

        // 不透明深色底，raycastTarget 保持 true，可以挡住后面界面的点击。
        Image background = root.AddComponent<Image>();
        background.color = TopBarColor;

        // 左侧位置文字：左边贴齐、上下拉满整条顶栏，文字垂直居中、靠左对齐。
        Text locationText = CreateText("LocationText", root.transform, "一区 第1层", chineseFont, 30, TextAnchor.MiddleLeft);
        RectTransform locationRect = locationText.rectTransform;
        locationRect.anchorMin = new Vector2(0f, 0f);
        locationRect.anchorMax = new Vector2(0f, 1f);
        locationRect.pivot = new Vector2(0f, 0.5f);
        locationRect.anchoredPosition = new Vector2(32f, 0f);
        locationRect.sizeDelta = new Vector2(560f, 0f);
        locationText.color = TextColor;

        // 顶栏生命文字：放在位置文字右边，非战斗界面显示“生命 当前 / 上限”，战斗界面通过 showHealth=false 隐藏。
        Text healthText = CreateText("HealthText", root.transform, "生命 75 / 75", chineseFont, 28, TextAnchor.MiddleLeft);
        RectTransform healthRect = healthText.rectTransform;
        healthRect.anchorMin = new Vector2(0f, 0f);
        healthRect.anchorMax = new Vector2(0f, 1f);
        healthRect.pivot = new Vector2(0f, 0.5f);
        healthRect.anchoredPosition = new Vector2(300f, 0f);
        healthRect.sizeDelta = new Vector2(400f, 0f);
        healthText.color = TextColor;

        // 顶栏警戒文字：放在生命文字右边，非战斗界面和战斗界面都显示“警戒 当前 / 100”，用红色突出显示风险。
        Text threatText = CreateText("ThreatText", root.transform, "警戒 0 / 100", chineseFont, 28, TextAnchor.MiddleLeft);
        RectTransform threatRect = threatText.rectTransform;
        threatRect.anchorMin = new Vector2(0f, 0f);
        threatRect.anchorMax = new Vector2(0f, 1f);
        threatRect.pivot = new Vector2(0f, 0.5f);
        threatRect.anchoredPosition = new Vector2(640f, 0f);
        threatRect.sizeDelta = new Vector2(400f, 0f);
        threatText.color = ThreatTextColor;

        // 顶栏信用点文字：放在警戒文字右边，所有界面（含战斗界面）都显示“信用点 当前值”，用浅黄色区分。
        Text creditText = CreateText("CreditText", root.transform, "信用点 0", chineseFont, 28, TextAnchor.MiddleLeft);
        RectTransform creditRect = creditText.rectTransform;
        creditRect.anchorMin = new Vector2(0f, 0f);
        creditRect.anchorMax = new Vector2(0f, 1f);
        creditRect.pivot = new Vector2(0f, 0.5f);
        creditRect.anchoredPosition = new Vector2(940f, 0f);
        creditRect.sizeDelta = new Vector2(400f, 0f);
        creditText.color = CreditTextColor;

        // 右侧按钮。先算好背包按钮位置，再往左推一个按钮宽度加间距就是设置按钮的位置。
        float backpackX = -ActionButtonRightMargin;
        float settingsX = backpackX - ActionButtonWidth - ActionButtonGap;

        Button settingsButton = CreateActionButton("SettingsButton", root.transform, "设置", chineseFont,
            new Vector2(settingsX, -TopBarHeight * 0.5f));
        Button backpackButton = CreateActionButton("BackpackButton", root.transform, "背包", chineseFont,
            new Vector2(backpackX, -TopBarHeight * 0.5f));

        // 挂上功能行控制器，并把引用全部接好，这样 TopBarController 的 Awake 兜底查找也能对上名字。
        TopBarController controller = root.AddComponent<TopBarController>();
        controller.locationText = locationText;
        controller.healthText = healthText;
        controller.showHealth = true;
        controller.threatText = threatText;
        controller.showThreat = true;
        controller.creditText = creditText;
        controller.showCredit = true;
        controller.settingsButton = settingsButton;
        controller.backpackButton = backpackButton;
        controller.showMapProgress = false; // 默认按 currentNode 显示，地图场景里实例化后再改成 true
        controller.sectorChineseNames = new[] { "一区", "二区", "三区" };

        // 保存为预制体。allowOverwrite 交给 SaveAsPrefabAsset，已存在同名文件会直接覆盖。
        GameObject savedPrefab = PrefabUtility.SaveAsPrefabAsset(root, TopBarPrefabPath, out bool success);

        // 无论成功失败都把临时物体删掉，不污染当前场景。
        Object.DestroyImmediate(root);

        if (!success)
        {
            Debug.LogError("保存 TopBar.prefab 失败，路径：" + TopBarPrefabPath);
            return null;
        }

        return savedPrefab;
    }

    /// <summary>
    /// 创建一个右侧功能按钮：根物体带 Image 和 Button，子物体是一段铺满按钮的文字。
    /// 参数 parent：按钮挂在谁下面。参数 label：按钮文字。参数 font：字体，可以为 null。
    /// 参数 anchoredPosition：按钮中心相对右上角锚点的偏移。
    /// 返回值：生成好的按钮组件。
    /// 为什么颜色同时写进 Image 和 Button.colors：Button 启动后会用 ColorBlock 覆盖 Image 的颜色，只改 Image 会变回默认白。
    /// </summary>
    private static Button CreateActionButton(string objectName, Transform parent, string label, Font font, Vector2 anchoredPosition)
    {
        GameObject buttonObject = new GameObject(objectName, typeof(RectTransform), typeof(Image), typeof(Button));
        buttonObject.transform.SetParent(parent, false);

        RectTransform rect = buttonObject.GetComponent<RectTransform>();
        // 锚点放在父物体右上角（1,1），按钮中心点放在自己中间，用 anchoredPosition 控制离右边缘多远。
        // 注意 y 必须传 -TopBarHeight * 0.5f（即 -40）：顶栏高 80，按钮高 56，
        // 把按钮中心放在顶栏竖直中线上，按钮上下各留 12px，不会被屏幕顶部裁掉一半。
        rect.anchorMin = new Vector2(1f, 1f);
        rect.anchorMax = new Vector2(1f, 1f);
        rect.pivot = new Vector2(0.5f, 0.5f);
        rect.sizeDelta = new Vector2(ActionButtonWidth, ActionButtonHeight);
        rect.anchoredPosition = anchoredPosition;

        Image image = buttonObject.GetComponent<Image>();
        image.color = ButtonColor;

        Button button = buttonObject.GetComponent<Button>();
        button.targetGraphic = image;
        ColorBlock colors = button.colors;
        colors.normalColor = ButtonColor;
        colors.highlightedColor = Color.Lerp(ButtonColor, Color.white, 0.2f);
        colors.pressedColor = Color.Lerp(ButtonColor, Color.black, 0.2f);
        colors.selectedColor = ButtonColor;
        colors.colorMultiplier = 1f;
        colors.fadeDuration = 0.1f;
        button.colors = colors;

        Text buttonText = CreateText("Text", buttonObject.transform, label, font, 26, TextAnchor.MiddleCenter);
        StretchFull(buttonText.rectTransform);
        buttonText.color = TextColor;

        return button;
    }

    /// <summary>
    /// 创建一个 Legacy Text 子物体，并设好字体、字号、对齐和溢出方式。
    /// 参数 parent：文字挂在谁下面。其余参数和 Text 组件字段一一对应。
    /// 返回值：生成好的文字组件。
    /// 为什么统一用 Wrap + Overflow：和项目里其他运行时文字保持一致，文字过长时自动换行而不是被裁掉。
    /// </summary>
    private static Text CreateText(string objectName, Transform parent, string content, Font font, int fontSize, TextAnchor alignment)
    {
        GameObject textObject = new GameObject(objectName, typeof(RectTransform));
        textObject.transform.SetParent(parent, false);

        Text text = textObject.AddComponent<Text>();
        text.font = font;
        text.text = content;
        text.fontSize = fontSize;
        text.alignment = alignment;
        text.color = TextColor;
        text.horizontalOverflow = HorizontalWrapMode.Wrap;
        text.verticalOverflow = VerticalWrapMode.Overflow;
        text.raycastTarget = false; // 文字不挡鼠标，避免它盖住按钮导致点不到
        return text;
    }

    /// <summary>
    /// 把 RectTransform 设为铺满父物体，四边不留空隙。
    /// 调用时机：按钮文字需要铺满按钮时调用。
    /// </summary>
    private static void StretchFull(RectTransform rect)
    {
        rect.anchorMin = Vector2.zero;
        rect.anchorMax = Vector2.one;
        rect.pivot = new Vector2(0.5f, 0.5f);
        rect.offsetMin = Vector2.zero;
        rect.offsetMax = Vector2.zero;
    }

    /// <summary>
    /// 在地图场景里放置功能行：挂在 MapCanvas 最上层，勾选 showMapProgress 显示当前可进入层数，
    /// 并把 Scroll View 整体下移 40px 避让顶栏。
    /// 调用时机：BuildTopBar 打开 MapScene 后调用一次。
    /// 副作用：可能删除旧的 TopBar 物体、新增一个预制体实例、修改 Scroll View 位置。
    /// </summary>
    private static void PlaceTopBarInMapScene(GameObject prefab)
    {
        GameObject canvasObject = GameObject.Find("MapCanvas");
        if (canvasObject == null)
        {
            Debug.LogError("MapScene 里没有找到 MapCanvas，功能行没有放进去。");
            return;
        }

        RemoveExistingTopBar();

        // 实例化预制体并挂到画布下。设为最后一个子物体，保证画在其他界面上面。
        GameObject topBarObject = (GameObject)PrefabUtility.InstantiatePrefab(prefab, canvasObject.transform);
        topBarObject.name = TopBarObjectName;
        topBarObject.transform.SetAsLastSibling();

        TopBarController controller = topBarObject.GetComponent<TopBarController>();
        if (controller == null)
        {
            Debug.LogError("TopBar 预制体根物体上没有 TopBarController。");
            return;
        }

        // 地图界面显示“地图当前可进入的层数”，而不是某个具体节点。
        controller.showMapProgress = true;
        EditorUtility.SetDirty(controller);

        // 地图 ScrollView 整体下移，避开顶栏。MapCanvas 下 Scroll View 的锚点是屏幕中心，改 y 就是向下平移。
        Transform scrollView = canvasObject.transform.Find("Scroll View");
        if (scrollView != null)
        {
            RectTransform scrollRect = scrollView.GetComponent<RectTransform>();
            if (scrollRect != null)
            {
                Vector2 position = scrollRect.anchoredPosition;
                scrollRect.anchoredPosition = new Vector2(position.x, position.y - MapScrollDownOffset);
                EditorUtility.SetDirty(scrollRect);
            }
        }
        else
        {
            Debug.LogWarning("MapCanvas 下没有找到 Scroll View，地图界面没有下移避让顶栏。");
        }
    }

    /// <summary>
    /// 在战斗场景里放置功能行：挂在 Canvas 最上层，并把左上角三条玩家数值文字和旧的敌人血量文字一起下移 80px，
    /// 同时给 Canvas 上的 BattleUITest 接好 topBar 引用。
    /// 调用时机：BuildTopBar 打开 BattleScene 后调用一次。
    /// 副作用：可能删除旧的 TopBar、新增预制体实例、移动多个文字的 anchoredPosition、修改 BattleUITest 的字段。
    /// </summary>
    private static void PlaceTopBarInBattleScene(GameObject prefab)
    {
        GameObject canvasObject = GameObject.Find("Canvas");
        if (canvasObject == null)
        {
            Debug.LogError("BattleScene 里没有找到 Canvas，功能行没有放进去。");
            return;
        }

        RemoveExistingTopBar();

        GameObject topBarObject = (GameObject)PrefabUtility.InstantiatePrefab(prefab, canvasObject.transform);
        topBarObject.name = TopBarObjectName;
        topBarObject.transform.SetAsLastSibling();

        TopBarController controller = topBarObject.GetComponent<TopBarController>();
        if (controller != null)
        {
            // 战斗界面显示进入时记下的 currentNode，没有记录时退回地图进度。
            controller.showMapProgress = false;
            // 战斗界面左上角已经显示完整血量，顶栏不再重复显示血量。
            controller.showHealth = false;
            // 警戒值在战斗界面也要显示，所以这里保持 showThreat = true（和预制体默认一致）。
            controller.showThreat = true;
            // 信用点同样所有界面都显示（设计者要求战斗界面也不隐藏）。
            controller.showCredit = true;
            EditorUtility.SetDirty(controller);
        }

        // 把左上角三条玩家数值文字往下挪 80px，腾出最上面 80px 给功能行。
        // 这三个物体在场景里都是 Canvas 的直接子物体，按名字就能找到。
        MoveChildDown(canvasObject.transform, "PlayerHealthText", BattleTextDownOffset);
        MoveChildDown(canvasObject.transform, "PlayerComputeText", BattleTextDownOffset);
        MoveChildDown(canvasObject.transform, "PlayerBandwidthText", BattleTextDownOffset);

        // 旧的敌人血量文字已经不用了，但它在场景里还占着右上角，也一起下移，防止以后启用时压到顶栏。
        MoveChildDown(canvasObject.transform, "EnemyHealthText", BattleTextDownOffset);

        // 把 topBar 引用交给 Canvas 上的 BattleUITest，失败/通关弹窗才会调用 SetVisible(false)。
        BattleUITest battleUI = canvasObject.GetComponent<BattleUITest>();
        if (battleUI != null && controller != null)
        {
            battleUI.topBar = controller;
            EditorUtility.SetDirty(battleUI);
        }
        else
        {
            Debug.LogWarning("战斗场景 Canvas 上没有找到 BattleUITest 或功能行控制器，topBar 引用没有接上，运行时靠自动查找兜底。");
        }
    }

    /// <summary>
    /// 在场景根物体里删掉已经存在的旧 TopBar，避免重复运行后出现两条功能行。
    /// 调用时机：每个场景放新功能行之前调用一次。
    /// 为什么用 FindObjectOfType 找名字：旧功能行可能挂在 Canvas 下，也可能被手动挪到别处，按场景查找最稳。
    /// </summary>
    private static void RemoveExistingTopBar()
    {
        TopBarController existing = Object.FindObjectOfType<TopBarController>(true);
        while (existing != null)
        {
            Object.DestroyImmediate(existing.gameObject);
            existing = Object.FindObjectOfType<TopBarController>(true);
        }
    }

    /// <summary>
    /// 把一个子物体的 RectTransform 往下挪指定距离。
    /// 参数 parent：父物体。参数 childName：子物体名字。参数 downOffset：往下挪多少像素。
    /// 找不到物体时打印警告并跳过，不中断整个搭建流程。
    /// </summary>
    private static void MoveChildDown(Transform parent, string childName, float downOffset)
    {
        Transform child = parent.Find(childName);
        if (child == null)
        {
            Debug.LogWarning("没有找到子物体 " + childName + "，没有对它做下移避让。");
            return;
        }

        RectTransform rect = child.GetComponent<RectTransform>();
        if (rect == null)
        {
            return;
        }

        Vector2 position = rect.anchoredPosition;
        rect.anchoredPosition = new Vector2(position.x, position.y - downOffset);
        EditorUtility.SetDirty(rect);
    }
}
