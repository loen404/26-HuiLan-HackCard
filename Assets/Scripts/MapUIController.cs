using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

/// <summary>
/// 地图界面控制器。从 GameManager.mapNodes 读取本局已经保存好的地图，只把“当前区域”的节点显示在 ScrollView 里。
/// 每一层占一行：普通层左右各一个节点（双线路，二选一），Boss 层只有一个节点居中显示。
/// 最下面是当前区域第 1 层，最上面是当前区域的 Boss。挂在 MapManager 上，和 MapGenerator 在同一个物体里。
/// 点击节点前会检查：只有当前层、还没进入过的节点能点；不能进入的节点灰化（Boss 节点不灰化，但没到 Boss 层也不能点）。
/// 点击战斗节点会记下 pendingMapNode 并切换到战斗场景；点击事件/休息节点会立刻完成并推进到下一层。
///
/// 和哪些脚本配合：MapGenerator（同一个物体上，负责首次生成地图并写入 GameManager），
/// GameManager（保存整张地图、当前区域和当前层数，提供 IsNodeEnterable 与 CompleteNode），
/// 节点按钮预制体 NodeButton（按钮样式），BattleScene（点战斗节点后切换过去），
/// BattleManager（战斗胜利时调用 GameManager.CompletePendingNode 推进进度）。
/// </summary>
public class MapUIController : MonoBehaviour
{
    // 要切换到的战斗场景名字，必须和 Build Settings 里的场景名一致，否则 LoadScene 会失败。
    private const string BattleSceneName = "BattleScene";

    // 要切换到的休息区场景名字，必须和 Build Settings 里的场景名一致。
    private const string RestSceneName = "RestScene";

    // 双线路按钮的宽度。Content 去掉左右留白后大约宽 560，两个 260 的按钮加 16 间距正好 536，能并排放下。
    private const float LaneButtonWidth = 260f;

    // Boss 层只有一个节点，用和原来差不多的宽度，在行里居中显示。
    private const float BossButtonWidth = 500f;

    // 节点按钮的高度，和 NodeButton 预制体保持一致。
    private const float NodeButtonHeight = 70f;

    // 同一层左右两个节点之间的水平间距，单位是像素。
    private const float LaneSpacing = 16f;

    // 鼠标滚轮滚动地图的灵敏度。Unity 默认是 1，滚一格只移动 1 像素，看起来像滚不动；
    // 调到 35 左右后，Windows 每格滚轮（约 ±1）能移动约 35 像素，滑动手感比较自然。
    private const float WheelScrollSensitivity = 35f;

    [Header("界面引用")]

    [Tooltip("节点按钮的 Prefab。根物体上要有 Button 和 Image，子物体上要有一个 Text。")]
    public GameObject nodeButtonPrefab;

    [Tooltip("ScrollView 里的 Content 物体。每一层的行会生成在它下面，它上面要挂 Vertical Layout Group。")]
    public Transform contentParent;

    [Tooltip("ScrollView 上的 ScrollRect 组件。用来在开始时把滚动条拉到最底部。")]
    public ScrollRect mapScrollRect;

    [Header("节点颜色")]

    [Tooltip("普通战斗：红色。")]
    public Color battleColor = new Color(0.85f, 0.2f, 0.2f);

    [Tooltip("精英战斗：紫色。")]
    public Color eliteColor = new Color(0.6f, 0.3f, 0.9f);

    [Tooltip("休息区：绿色。")]
    public Color restColor = new Color(0.2f, 0.7f, 0.3f);

    [Tooltip("未知事件：黄色。")]
    public Color eventColor = new Color(0.95f, 0.85f, 0.2f);

    [Tooltip("Boss：黑色。")]
    public Color bossColor = new Color(0.1f, 0.1f, 0.1f);

    [Tooltip("不能进入的节点灰化后的颜色。Boss 节点例外，不会用这个颜色。")]
    public Color disabledColor = new Color(0.32f, 0.32f, 0.35f);

    // 各区域的中文名字，下标 0 对应区域 1。
    private readonly string[] sectorChineseNames = { "一区", "二区", "三区" };

    // 本脚本生成的每一层的行物体。刷新界面时先统一销毁这些行，再按最新进度重新生成，避免旧按钮残留。
    private readonly List<GameObject> spawnedRows = new List<GameObject>();

    // 事件弹窗控制器。第一次需要时创建在 MapCanvas 下，之后复用同一个，显示时只换文字。
    private EventPanelController eventPanel;

    // 当前正打开的事件节点。事件弹窗确认完成后用它推进地图进度；没有打开事件时为 null。
    private MapNode pendingEventNode;

    /// <summary>
    /// 游戏开始时 Unity 自动调用一次。先确保本局地图已经生成并保存在 GameManager 里，然后只显示当前区域的节点。
    /// 调用时机：MapScene 加载后，由 Unity 自动调用一次（这时所有脚本的 Awake 都已经执行完，GameManager.Instance 已经可用）。
    /// 没有参数，也没有返回值。副作用：可能触发 MapGenerator 首次生成地图，并在 Content 下生成节点按钮。
    /// </summary>
    void Start()
    {
        if (nodeButtonPrefab == null || contentParent == null || mapScrollRect == null)
        {
            Debug.LogError("MapUIController 还没接上按钮 Prefab、Content 或 ScrollRect。");
            return;
        }

        MapGenerator mapGenerator = GetComponent<MapGenerator>();
        if (mapGenerator == null)
        {
            Debug.LogError("MapUIController 所在的物体上没有 MapGenerator。");
            return;
        }

        if (GameManager.Instance == null)
        {
            Debug.LogError("MapScene 里没有 GameManager，无法读取地图进度。");
            return;
        }

        // 第一次进地图时在这里生成；从战斗场景胜利回来时，GameManager 里已经有地图，这里不会重新随机。
        mapGenerator.EnsureMapGenerated();

        // 先调整滚动区域的滚轮灵敏度和滚动条，再生成按钮，保证一进地图鼠标滚轮就能顺畅上下滑动。
        ConfigureMapScrollRect();

        RebuildMapButtons();

        // 记下“现在停在地图界面”。如果玩家是从事件中途暂时退出后点继续游戏回来的，
        // resumePoint 会是 Event，这时保留它，并把之前那个事件弹窗重新打开，内容保持不变。
        if (GameManager.Instance.resumePoint == ResumePoint.Event && GameManager.Instance.currentNode != null)
        {
            OpenEventPanel(GameManager.Instance.currentNode);
        }
        else
        {
            GameManager.Instance.resumePoint = ResumePoint.Map;
        }
    }

    /// <summary>
    /// 配置地图滚动区域：提高滚轮灵敏度、隐藏右侧滚动条、收回原本给滚动条预留的右侧空白。
    /// 调用时机：Start 里、生成节点按钮之前调用一次。
    /// 没有参数，也没有返回值。副作用：修改 mapScrollRect 的滚动参数、隐藏它的竖向滚动条物体、把 Viewport 拉回铺满 Scroll View。
    /// 为什么代码里还要设置一遍，明明场景里已经改过：
    /// 如果以后有人用旧场景或重新搭界面时忘了改，这里做兜底，保证鼠标滚轮始终能滑动；
    /// 隐藏滚动条后不再保留滑块，观感更干净，滚动完全由鼠标滚轮或拖动内容控制。
    /// </summary>
    void ConfigureMapScrollRect()
    {
        if (mapScrollRect == null)
        {
            return;
        }

        // 只允许上下滚动，并把滚轮灵敏度调到合适值。
        mapScrollRect.vertical = true;
        mapScrollRect.horizontal = false;
        mapScrollRect.scrollSensitivity = WheelScrollSensitivity;

        // 把 ScrollRect 绑定的竖向滚动条解绑并隐藏，玩家看不到滑块，也不会被它占位置。
        if (mapScrollRect.verticalScrollbar != null)
        {
            mapScrollRect.verticalScrollbar.gameObject.SetActive(false);
            mapScrollRect.verticalScrollbar = null;
        }

        // Viewport 原本为了给右侧滚动条让位，左边偏移了 -10、宽度减了 -20，导致内容整体偏窄。
        // 滚动条隐藏后把留白收回来，让 Viewport 铺满整个 Scroll View 的宽度。
        RectTransform viewportRect = mapScrollRect.viewport;
        if (viewportRect != null)
        {
            viewportRect.anchorMin = Vector2.zero;
            viewportRect.anchorMax = Vector2.one;
            viewportRect.offsetMin = Vector2.zero;
            viewportRect.offsetMax = Vector2.zero;
        }
    }

    /// <summary>
    /// 清掉旧的节点按钮行，按当前区域和进度重新生成整张区域地图。
    /// 调用时机：Start 里第一次显示地图时；以及点击事件/休息节点推进进度后，需要立刻刷新灰化和可点击状态时。
    /// 没有参数，也没有返回值。副作用：销毁 Content 下旧的节点行，生成新的节点行，并把滚动条拉到底部。
    /// 为什么要先禁用再销毁旧行：Destroy 要等到本帧结束才真正删掉，先 SetActive(false) 可以让布局组立刻忽略它们，
    /// 避免同一帧里新旧按钮叠在一起。
    /// </summary>
    void RebuildMapButtons()
    {
        ClearOldRows();

        if (GameManager.Instance == null)
        {
            return;
        }

        // 只取当前区域的节点。这满足“每次只显示当前区域的所有节点”，打完 Boss 区域加 1 后自然就换成下一区域。
        List<MapNode> sectorNodes = new List<MapNode>();
        foreach (MapNode node in GameManager.Instance.mapNodes)
        {
            if (node != null && node.sector == GameManager.Instance.currentSector)
            {
                sectorNodes.Add(node);
            }
        }

        if (sectorNodes.Count == 0)
        {
            Debug.LogWarning("当前区域 " + GameManager.Instance.currentSector + " 没有任何节点，地图无法显示。");
            return;
        }

        // 找出这个区域一共有几层。每一层生成一行，Boss 层只有一个节点。
        int maxFloor = 0;
        foreach (MapNode node in sectorNodes)
        {
            if (node.floorInSector > maxFloor)
            {
                maxFloor = node.floorInSector;
            }
        }

        // 竖向布局是从上往下排的，所以要从最高层（Boss 层）开始往下生成，第 1 层才会出现在最下面。
        for (int floorInSector = maxFloor; floorInSector >= 1; floorInSector--)
        {
            CreateFloorRow(sectorNodes, floorInSector);
        }

        // 按钮刚生成时布局还没算完，先强制刷新一次，再设置滚动位置才会生效。
        Canvas.ForceUpdateCanvases();

        // ScrollRect 的纵向位置：0 表示最底部，1 表示最顶部。玩家每局都从第 1 层开始，所以拉到最底部。
        mapScrollRect.verticalNormalizedPosition = 0f;
    }

    /// <summary>
    /// 销毁上一次生成的节点行。
    /// 调用时机：RebuildMapButtons 一开始调用。
    /// 没有参数，也没有返回值。副作用：spawnedRows 里的物体被停用并销毁，列表清空。
    /// </summary>
    void ClearOldRows()
    {
        foreach (GameObject row in spawnedRows)
        {
            if (row != null)
            {
                // 先隐藏再销毁：Destroy 延迟到帧末执行，隐藏后布局组这一帧就不会再给它排位置。
                row.SetActive(false);
                Destroy(row);
            }
        }
        spawnedRows.Clear();
    }

    /// <summary>
    /// 生成某一层的行，并把这一层的节点按钮放进行里。普通层左右两个节点，Boss 层一个节点。
    /// 调用时机：RebuildMapButtons 里对当前区域的每一层调用一次。
    /// 参数 sectorNodes：当前区域的所有节点。参数 floorInSector：要生成的行对应的层数。
    /// 没有参数返回值要求，副作用：在 contentParent 下新增一行，并把它记进 spawnedRows。
    /// 为什么每一层单独建一行：Content 上是竖向布局，行与行从上到下排；行里再用横向布局并排放左右两路，
    /// 这样不用改场景里的布局组件就能实现双线路。
    /// </summary>
    void CreateFloorRow(List<MapNode> sectorNodes, int floorInSector)
    {
        GameObject rowObject = new GameObject("FloorRow_" + floorInSector, typeof(RectTransform));
        rowObject.transform.SetParent(contentParent, false);

        RectTransform rowRect = rowObject.GetComponent<RectTransform>();
        rowRect.sizeDelta = new Vector2(0f, NodeButtonHeight);

        // 横向布局：子物体居中并排。按钮宽高由代码自己指定，不让布局组拉伸改掉。
        HorizontalLayoutGroup rowLayout = rowObject.AddComponent<HorizontalLayoutGroup>();
        rowLayout.spacing = LaneSpacing;
        rowLayout.childAlignment = TextAnchor.MiddleCenter;
        rowLayout.childControlWidth = false;
        rowLayout.childControlHeight = false;
        rowLayout.childForceExpandWidth = false;
        rowLayout.childForceExpandHeight = false;

        spawnedRows.Add(rowObject);

        // 先找左路，再找右路，保证左边节点始终显示在左边。Boss 节点 lane 固定为 0，也只会命中一次。
        for (int wantedLane = 0; wantedLane <= 1; wantedLane++)
        {
            foreach (MapNode node in sectorNodes)
            {
                if (node.floorInSector != floorInSector || node.lane != wantedLane)
                {
                    continue;
                }

                CreateNodeButton(rowObject.transform, node);
            }
        }
    }

    /// <summary>
    /// 用 Prefab 生成一个节点按钮，设置它的宽度、颜色、文字和点击状态。
    /// 调用时机：CreateFloorRow 里找到当前层的节点后逐个调用。
    /// 参数 rowTransform：这一层的行物体，按钮作为它的子物体。参数 node：要显示的节点。
    /// 没有返回值。副作用：在行物体下新增一个按钮；按钮点击时会调用 OnNodeButtonClicked。
    /// 颜色规则：不能进入的节点灰化；但 Boss 节点例外，始终用原本的黑色，不灰化。
    /// 点击规则：只有 GameManager.IsNodeEnterable 为 true 时按钮才可点击，Boss 没轮到它时同样不可点击，只是不变灰。
    /// </summary>
    void CreateNodeButton(Transform rowTransform, MapNode node)
    {
        GameObject buttonObject = Instantiate(nodeButtonPrefab, rowTransform);
        string laneName = node.type == NodeType.Boss ? "" : (node.lane == 0 ? "_左" : "_右");
        buttonObject.name = "Node_Sector" + node.sector + "_Floor" + node.floorInSector + laneName;

        // 双线路按钮用窄一点的宽度，Boss 用宽一点的宽度；高度统一。
        RectTransform buttonRect = buttonObject.GetComponent<RectTransform>();
        if (buttonRect != null)
        {
            float width = node.type == NodeType.Boss ? BossButtonWidth : LaneButtonWidth;
            buttonRect.sizeDelta = new Vector2(width, NodeButtonHeight);
        }

        // 按钮 Prefab 缺少任何一个组件，都无法正确显示，直接报错并删除这个按钮，避免运行时空引用。
        Image backgroundImage = buttonObject.GetComponent<Image>();
        if (backgroundImage == null)
        {
            Debug.LogError("节点按钮 Prefab 根物体上缺少 Image 组件。");
            Destroy(buttonObject);
            return;
        }

        Button nodeButton = buttonObject.GetComponent<Button>();
        if (nodeButton == null)
        {
            Debug.LogError("节点按钮 Prefab 根物体上缺少 Button 组件。");
            Destroy(buttonObject);
            return;
        }

        Text label = buttonObject.GetComponentInChildren<Text>();
        if (label == null)
        {
            Debug.LogError("节点按钮 Prefab 的子物体上缺少 Text 组件。");
            Destroy(buttonObject);
            return;
        }

        bool canEnter = GameManager.Instance != null && GameManager.Instance.IsNodeEnterable(node);
        bool isBoss = node.type == NodeType.Boss;

        // 不能进入的节点做灰化处理，Boss 例外：Boss 即使现在不能进，也保持原本的黑色不灰化。
        bool shouldGrey = !canEnter && !isBoss;
        Color nodeColor = shouldGrey ? disabledColor : GetNodeColor(node.type);

        backgroundImage.color = nodeColor;
        ApplyColorsToButton(nodeButton, nodeColor);

        // 只有真正能进入的节点才能点。Boss 没轮到它时也不能点，但颜色已经由上面的逻辑保持不灰。
        nodeButton.interactable = canEnter;

        label.text = GetLabelText(node);

        // 黄色背景上用黑字，其他颜色用白字；灰化后的节点统一用浅灰字，看得清是什么节点。
        if (shouldGrey)
        {
            label.color = new Color(0.8f, 0.8f, 0.8f);
        }
        else
        {
            label.color = node.type == NodeType.Event ? Color.black : Color.white;
        }

        // 每次调用 CreateNodeButton 时，node 都是独立的参数，所以每个按钮的 lambda 都记住自己对应的那个节点，不会互相串。
        nodeButton.onClick.AddListener(() => OnNodeButtonClicked(node));
    }

    /// <summary>
    /// 玩家点击节点按钮时调用。先判断现在能不能进入，再根据类型决定去战斗还是当场推进地图。
    /// 调用时机：玩家点地图上某个节点按钮时，由 CreateNodeButton 里绑定的事件调用。
    /// 参数 node：被点击的节点数据，由事件绑定时记住。
    /// 没有返回值。副作用：战斗节点会记录 pendingMapNode 并切换到 BattleScene；事件/休息节点会立刻标记完成并刷新界面。
    /// 为什么入口再判断一次 IsNodeEnterable：界面上不能点的按钮已经设成 interactable=false，但这里再保护一次，
    /// 防止以后有别的代码直接调用或者状态在点击瞬间变化，导致跳过楼层或重复进入。
    /// </summary>
    void OnNodeButtonClicked(MapNode node)
    {
        if (GameManager.Instance == null || !GameManager.Instance.IsNodeEnterable(node))
        {
            return;
        }

        Debug.Log("准备进入节点：Sector " + node.sector + ", Floor " + node.floorInSector + ", 类型：" + node.type.ToString());

        // 不管是哪种节点，进入时都把它记成“当前所在节点”，供共享功能行显示当前位置、继续游戏时定位。
        GameManager.Instance.currentNode = node;

        bool isBattleNode = node.type == NodeType.Battle || node.type == NodeType.Elite || node.type == NodeType.Boss;
        if (isBattleNode)
        {
            // 记下玩家选的节点。战斗胜利时由 BattleManager 调用 CompletePendingNode 推进到下一层；
            // 如果这场战斗失败，玩家只能回主界面，本局会被清空，不会错误地推进进度。
            GameManager.Instance.pendingMapNode = node;

            // 记下这一场是不是第三区域的大 Boss。战斗胜利时，只有这一项为 true 才会显示通关界面。
            GameManager.Instance.currentBattleIsFinalBoss = node.type == NodeType.Boss && node.sector == MapGenerator.TotalSectorCount;

            // 战斗中暂时退出的话，继续游戏要重新进入这个战斗节点。
            GameManager.Instance.resumePoint = ResumePoint.Battle;

            SceneManager.LoadScene(BattleSceneName);
            return;
        }

        if (node.type == NodeType.Event)
        {
            // 事件节点：先在当前地图场景里弹出事件面板，处理完由弹窗的按钮回调推进节点，不再点一下就直接完成。
            GameManager.Instance.pendingMapNode = node;
            GameManager.Instance.resumePoint = ResumePoint.Event;
            OpenEventPanel(node);
            return;
        }

        if (node.type == NodeType.Rest)
        {
            // 休息区：切到独立的 RestScene。处理完点返回时由 RestSceneController 推进节点。
            // 记住这是个休息节点，先不要完成，等休息场景里点返回再推进。
            GameManager.Instance.pendingMapNode = node;
            GameManager.Instance.resumePoint = ResumePoint.Rest;
            // 进入新的休息节点前清掉上一次的休息进度，保证这个休息区能重新自动回血、重新二选一。
            GameManager.Instance.ResetRestProgress();
            SceneManager.LoadScene(RestSceneName);
            return;
        }

        // 兜底：以后如果加了未知的节点类型，仍然按原来的方式直接完成，避免卡住地图。
        Debug.LogWarning("未知的节点类型，已直接完成该节点并推进到下一层：" + node.type);
        GameManager.Instance.CompleteNode(node);
        RebuildMapButtons();
    }

    /// <summary>
    /// 打开事件占位弹窗。第一次调用时在 MapCanvas 下创建一个事件面板，之后复用。
    /// 调用时机：玩家点击未知事件节点时；以及从事件中途暂时退出后点继续游戏回到地图时。
    /// 参数 node：要显示的事件节点。它会被记进 pendingEventNode，弹窗点完成后用它推进进度。
    /// 副作用：创建或显示事件弹窗，保证共享功能行在弹窗上面仍然可以点。
    /// 为什么弹窗要放在 TopBar 下面：事件进行中玩家仍可以点顶栏的“设置”暂时退出，顶栏不能被弹窗挡住。
    /// </summary>
    void OpenEventPanel(MapNode node)
    {
        if (node == null)
        {
            return;
        }

        if (eventPanel == null)
        {
            // 找画布：MapCanvas 是本脚本所在物体的父级里的 Canvas，直接按组件找最稳。
            Canvas canvas = FindObjectOfType<Canvas>();
            if (canvas == null)
            {
                Debug.LogError("MapScene 里没有 Canvas，无法创建事件弹窗。");
                return;
            }

            // 字体优先用顶栏文字上的中文字体，保证和其他界面一致。
            Font font = GetSceneChineseFont();
            eventPanel = EventPanelController.Create(canvas.transform, font);
        }

        pendingEventNode = node;
        // 进入事件时把“获得【XXX】”这类选项的具体程序抽好并保存（以后暂时退出再继续也不会重新抽）。
        if (GameManager.Instance != null)
        {
            GameManager.Instance.EnsureEventOptionCardsResolved(node);
        }

        EventDefinition definition = EventCatalog.GetById(node.eventId);
        eventPanel.Show(node, definition, OnEventOptionPicked, OnEventPanelFinished);

        // 弹窗刚创建时是最后一个子物体，会盖住顶栏；把它挪到顶栏前面，顶栏保持在最上层。
        TopBarController topBar = FindObjectOfType<TopBarController>();
        if (topBar != null)
        {
            topBar.transform.SetAsLastSibling();
        }
    }

    /// <summary>
    /// 事件面板里玩家选了某个选项的回调。用 EventEffectRunner 结算该选项的全部效果，
    /// 结算完把结果文本存进节点（防止暂时退出后重选/重复领奖），并让事件面板进入结果阶段。
    /// 调用时机：玩家在事件面板点选项按钮时，由 EventPanelController 通过回调调用。
    /// 参数 optionIndex：选中的选项下标。没有返回值。
    /// 副作用：执行效果改动 GameManager 数据；写入 node.eventChosenOption 和 node.eventResultText；
    /// 刷新事件面板到结果阶段。
    /// 为什么先写状态再显示结果：效果已经生效了，必须先记下“这个事件已经选过”，
    /// 这样即使马上暂时退出，继续游戏回来也是结果阶段，不会重复选、重复生效。
    /// </summary>
    void OnEventOptionPicked(int optionIndex)
    {
        if (pendingEventNode == null || GameManager.Instance == null)
        {
            return;
        }

        EventDefinition definition = EventCatalog.GetById(pendingEventNode.eventId);
        if (definition == null || definition.options == null || optionIndex < 0 || optionIndex >= definition.options.Count)
        {
            return;
        }

        EventOption option = definition.options[optionIndex];
        MapNode node = pendingEventNode;

        // 找到当前场景的 Canvas 和字体（指定移除/复制要弹选牌弹窗用）。
        Canvas canvas = FindObjectOfType<Canvas>();
        Font font = GetSceneChineseFont();

        EventEffectRunner.Begin(option, node, optionIndex, canvas, font, (string resultText) =>
        {
            // 效果全部结算完后：记录已选状态和结果文本，刷新面板到结果阶段。
            node.eventChosenOption = optionIndex;
            node.eventResultText = resultText;
            if (eventPanel != null)
            {
                eventPanel.ShowResultPhase(resultText);
                // 结果阶段要把弹窗放到最上层后，再把顶栏挪回最上面，保证顶栏可点。
                TopBarController topBar = FindObjectOfType<TopBarController>();
                if (topBar != null)
                {
                    topBar.transform.SetAsLastSibling();
                }
            }
        });
    }

    /// <summary>
    /// 事件弹窗点“完成”后回调。把当前事件节点标记完成、推进地图进度、关掉弹窗并刷新地图按钮。
    /// 调用时机：玩家在事件占位弹窗里点确认按钮时，由 EventPanelController 调用。
    /// 没有参数，也没有返回值。副作用：地图进度推进一层，currentNode/pendingMapNode 清空，resumePoint 回到 Map。
    /// </summary>
    void OnEventPanelFinished()
    {
        if (pendingEventNode == null || GameManager.Instance == null)
        {
            return;
        }

        MapNode finishedNode = pendingEventNode;
        pendingEventNode = null;

        // 先清掉待完成节点和当前节点，避免重复结算；再推进地图进度。
        GameManager.Instance.pendingMapNode = null;
        GameManager.Instance.currentNode = null;
        GameManager.Instance.resumePoint = ResumePoint.Map;
        GameManager.Instance.CompleteNode(finishedNode);

        if (eventPanel != null)
        {
            eventPanel.Hide();
        }

        RebuildMapButtons();
    }

    /// <summary>
    /// 从场景里已有的文字组件上找统一中文字体 SIMHEI。优先用顶栏的文字，找不到再随便找一个；
    /// 交给 GameFonts 确保拿到的是 SIMHEI，找不到会打红色错误日志。
    /// 调用时机：OpenEventPanel 第一次创建事件弹窗、需要给它设置字体时调用。
    /// 返回值：找到的 SIMHEI 字体；极端情况下 GameFonts 会打错误日志并返回内置字体兜底。
    /// </summary>
    Font GetSceneChineseFont()
    {
        TopBarController topBar = FindObjectOfType<TopBarController>();
        if (topBar != null && topBar.locationText != null && GameFonts.IsSimHei(topBar.locationText.font))
        {
            return topBar.locationText.font;
        }

        Text anyText = FindObjectOfType<Text>();
        return GameFonts.GetFont(anyText != null ? anyText.font : null);
    }

    /// <summary>
    /// 设置按钮在正常、悬停、按下、禁用时的颜色。Button 会用这里的颜色覆盖 Image 自己的颜色，
    /// 所以必须在这里设置，否则所有节点启动后都会变成默认的白色。
    /// 参数 nodeButton：要设置颜色的按钮。参数 baseColor：这个按钮应该显示的基础颜色（灰化节点传灰色，Boss 传黑色）。
    /// 为什么禁用色也设成 baseColor：Unity 按钮不可点时默认会把颜色往 disabledColor 混，Boss 明明不应该灰化，
    /// 把它设成和基础色一样，就不会被按钮自带的禁用效果弄灰。
    /// </summary>
    void ApplyColorsToButton(Button nodeButton, Color baseColor)
    {
        ColorBlock colorBlock = nodeButton.colors;
        colorBlock.normalColor = baseColor;
        colorBlock.highlightedColor = Color.Lerp(baseColor, Color.white, 0.2f); // 悬停时稍微变亮
        colorBlock.pressedColor = Color.Lerp(baseColor, Color.black, 0.2f);     // 按下时稍微变暗
        colorBlock.selectedColor = baseColor;
        colorBlock.disabledColor = baseColor;                                   // 禁用时保持当前颜色，不额外变灰
        colorBlock.colorMultiplier = 1f;                                        // 倍数保持 1，颜色不会被额外压暗
        colorBlock.fadeDuration = 0.1f;
        nodeButton.colors = colorBlock;
    }

    /// <summary>
    /// 根据节点类型返回对应的颜色。
    /// 调用时机：CreateNodeButton 里给能正常显示的节点取颜色时调用。
    /// 参数 nodeType：节点类型。返回值：这种节点在界面上显示的颜色。
    /// </summary>
    Color GetNodeColor(NodeType nodeType)
    {
        switch (nodeType)
        {
            case NodeType.Battle:
                return battleColor;
            case NodeType.Elite:
                return eliteColor;
            case NodeType.Rest:
                return restColor;
            case NodeType.Event:
                return eventColor;
            default:
                return bossColor;
        }
    }

    /// <summary>
    /// 生成按钮上的文字，例如“一区 第1层 左 普通战斗”。Boss 层没有左右路，所以不写“左/右”。
    /// 调用时机：CreateNodeButton 里设置按钮文字时调用。
    /// 参数 node：要显示的节点。返回值：按钮上要写的文字。
    /// </summary>
    string GetLabelText(MapNode node)
    {
        string sectorName = sectorChineseNames[node.sector - 1];
        string typeName = GetNodeChineseName(node);

        if (node.type == NodeType.Boss)
        {
            return sectorName + " 第" + node.floorInSector + "层 " + typeName;
        }

        string laneName = node.lane == 0 ? "左" : "右";
        return sectorName + " 第" + node.floorInSector + "层 " + laneName + " " + typeName;
    }

    /// <summary>
    /// 返回节点类型的中文名字。最后一个区域的 Boss 显示为“大Boss”，其他区域的 Boss 显示为“Boss”。
    /// 调用时机：GetLabelText 里生成按钮文字时调用。
    /// 参数 node：要显示名字的节点。返回值：中文名字。
    /// </summary>
    string GetNodeChineseName(MapNode node)
    {
        switch (node.type)
        {
            case NodeType.Battle:
                return "普通战斗";
            case NodeType.Elite:
                return "精英战斗";
            case NodeType.Event:
                return "未知事件";
            case NodeType.Rest:
                return "休息区";
            case NodeType.Boss:
                return node.sector == MapGenerator.TotalSectorCount ? "大Boss" : "Boss";
            default:
                return "未知节点";
        }
    }
}
