using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

/// <summary>
/// 地图界面控制器。读取 MapGenerator 生成好的节点，在 ScrollView 里竖着排出一条路线。
/// 最下面是区域 1 第 1 层，最上面是区域 3 的大 Boss。挂在 MapManager 上，和 MapGenerator 在同一个物体里。
/// 点击节点后，普通战斗、精英和 Boss 会切换到战斗场景，事件和休息区暂时只打印提示。
///
/// 和哪些脚本配合：MapGenerator（同一个物体上，提供节点列表），节点按钮预制体 NodeButton（按钮样式），
/// BattleScene（点战斗节点后切换过去）。
/// </summary>
public class MapUIController : MonoBehaviour
{
    // 要切换到的战斗场景名字，必须和 Build Settings 里的场景名一致，否则 LoadScene 会失败。
    private const string BattleSceneName = "BattleScene";

    [Header("界面引用")]

    [Tooltip("节点按钮的 Prefab。根物体上要有 Button 和 Image，子物体上要有一个 Text。")]
    public GameObject nodeButtonPrefab;

    [Tooltip("ScrollView 里的 Content 物体。按钮会生成在它下面，它上面要挂 Vertical Layout Group。")]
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

    // 各区域的中文名字，下标 0 对应区域 1。
    private readonly string[] sectorChineseNames = { "一区", "二区", "三区" };

    /// <summary>
    /// 游戏开始时 Unity 自动调用一次。MapGenerator 已经在 Awake 里生成好地图，这里直接读取即可。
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

        BuildMapButtons(mapGenerator.GetAllNodes());
    }

    /// <summary>
    /// 按顺序生成所有节点按钮。竖向布局是从上往下排的，所以要从最后一个节点（最上面）开始生成，
    /// 这样第一个节点（区域 1 第 1 层）才会出现在最下面。
    /// </summary>
    void BuildMapButtons(List<MapNode> allNodes)
    {
        for (int nodeIndex = allNodes.Count - 1; nodeIndex >= 0; nodeIndex--)
        {
            CreateNodeButton(allNodes[nodeIndex]);
        }

        // 按钮刚生成时布局还没算完，先强制刷新一次，再设置滚动位置才会生效。
        Canvas.ForceUpdateCanvases();

        // ScrollRect 的纵向位置：0 表示最底部，1 表示最顶部。
        mapScrollRect.verticalNormalizedPosition = 0f;
    }

    /// <summary>
    /// 用 Prefab 生成一个节点按钮，并设置它的颜色和文字。
    /// </summary>
    void CreateNodeButton(MapNode node)
    {
        GameObject buttonObject = Instantiate(nodeButtonPrefab, contentParent);
        buttonObject.name = "Node_Sector" + node.sector + "_Floor" + node.floorInSector;

        Color nodeColor = GetNodeColor(node.type);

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

        backgroundImage.color = nodeColor;
        ApplyColorsToButton(nodeButton, nodeColor);

        label.text = GetLabelText(node);

        // 黄色背景上用黑字，其他颜色用白字，保证文字看得清。
        label.color = node.type == NodeType.Event ? Color.black : Color.white;

        // 每次调用 CreateNodeButton 时，node 都是独立的参数，所以每个按钮的 lambda 都记住自己对应的那个节点，不会互相串。
        nodeButton.onClick.AddListener(() => OnNodeButtonClicked(node));
    }

    /// <summary>
    /// 玩家点击节点按钮时调用。先打印准备进入的节点，再根据类型决定是否切换到战斗场景。
    /// 普通战斗、精英和 Boss 进入战斗；事件和休息区还没有实现，只打印提示。
    /// 调用时机：玩家点地图上某个节点按钮时，由 CreateNodeButton 里绑定的事件调用。
    /// 参数 node：被点击的节点数据，由事件绑定时记住。
    /// 没有返回值。副作用：战斗节点会切换到 BattleScene。
    /// 注意：规则要求已经打过的节点不能再进、不能跳过前面的节点。这些检查还没有实现，改地图规则时要补上。
    /// 为什么事件和休息区只打印提示：这两个功能还没做，直接切场景会进入一个空白界面，所以先给出明确的提示。
    /// </summary>
    void OnNodeButtonClicked(MapNode node)
    {
        Debug.Log("准备进入节点：Sector " + node.sector + ", Floor " + node.floorInSector + ", 类型：" + node.type.ToString());

        bool isBattleNode = node.type == NodeType.Battle || node.type == NodeType.Elite || node.type == NodeType.Boss;
        if (isBattleNode)
        {
            SceneManager.LoadScene(BattleSceneName);
            return;
        }

        // 事件和休息区的界面与逻辑还没做，这里不切换场景，只给出提示。
        Debug.Log("事件/休息系统尚未实装");
    }

    /// <summary>
    /// 设置按钮在正常、悬停、按下时的颜色。Button 会用这里的颜色覆盖 Image 自己的颜色，
    /// 所以必须在这里设置，否则所有节点启动后都会变成默认的白色。
    /// </summary>
    void ApplyColorsToButton(Button nodeButton, Color baseColor)
    {
        ColorBlock colorBlock = nodeButton.colors;
        colorBlock.normalColor = baseColor;
        colorBlock.highlightedColor = Color.Lerp(baseColor, Color.white, 0.2f); // 悬停时稍微变亮
        colorBlock.pressedColor = Color.Lerp(baseColor, Color.black, 0.2f);     // 按下时稍微变暗
        colorBlock.selectedColor = baseColor;
        nodeButton.colors = colorBlock;
    }

    /// <summary>
    /// 根据节点类型返回对应的颜色。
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
    /// 生成按钮上的文字，例如“一区 第1层 普通战斗”。
    /// </summary>
    string GetLabelText(MapNode node)
    {
        string sectorName = sectorChineseNames[node.sector - 1];
        string typeName = GetNodeChineseName(node);
        return sectorName + " 第" + node.floorInSector + "层 " + typeName;
    }

    /// <summary>
    /// 返回节点类型的中文名字。最后一个区域的 Boss 显示为“大Boss”，其他区域的 Boss 显示为“Boss”。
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
