using UnityEngine;
using UnityEngine.UI;
using UnityEngine.SceneManagement;

/// <summary>
/// 休息区场景控制器。挂在 RestScene 的 RestCanvas 上。
/// 休息区是“现实场景”：黑客暂时退出入侵，回到自己的终端前歇一口气。
/// 负责“警戒值系统”相关的部分：
///   1. 进入休息区时自动回复生命上限 25% 的血（只回一次，向上取整；暂时退出再继续不重复回血）。
///   2. 让玩家在“进入线上黑市”和“更换跳板节点（降低警戒 20）”之间二选一（只能选一次）。
///      线上黑市界面是第 10 步的内容，这里先做一个占位提示按钮，点了之后把选择记成“选了线上黑市”，不能再改选。
///   3. 点“返回地图”推进当前休息节点并切回 MapScene。
/// 界面里的旁白文字和选项按钮由代码动态生成在 RestCanvas 下，原来的占位文字会被隐藏。
/// 文案约定（设计者要求）：休息区属于非战斗界面，生命、警戒值、信用点都在顶栏显示，这里不再重复显示数值；
/// 所有文字按剧情里“主角是黑客、正在入侵数据防火墙”的第一人称/旁白口吻写，不按对游戏玩家的口吻写；
/// 需要解释数值效果的地方放在按钮文字后面的小括号里（例如“更换跳板节点（警戒 -20）”）。
///
/// 和哪些脚本配合：GameManager（读取/修改本局生命、警戒值、restHealApplied/restChoiceMade/restChoice/restHealAmount），
/// MapUIController（进入休息节点前调用 ResetRestProgress 清空进度，点返回时由这里推进节点），
/// TopBarController（同一个 Canvas 下的共享功能行，显示当前位置、生命、警戒、信用点）。
/// </summary>
public class RestSceneController : MonoBehaviour
{
    // 返回地图后要切换到的场景名字，必须和 Build Settings 里的场景名一致。
    private const string MapSceneName = "MapScene";

    // 玩家在休息区做过的选择（和 GameManager.restChoice 对应）。
    private const int ChoiceNone = 0;
    private const int ChoiceShop = 1;
    private const int ChoiceReduceThreat = 2;

    // ===== 休息区叙事文案（按黑客入侵的世界观写，不重复显示顶栏已有的数值） =====

    // 选“更换跳板节点”时按钮上的行为名。放在常量里方便以后统一改称呼。
    private const string RelaySwitchActionName = "更换跳板节点";

    // 选“进入线上黑市”的按钮文字。
    private const string ShopButtonText = "进入线上黑市";

    // 任务栏右侧“重新接入防火墙”按钮的文字（原场景里是“返回地图”，运行时改成剧情口吻）。
    private const string ReturnButtonText = "重新接入防火墙";

    // 三个按钮统一尺寸（进入线上黑市 / 更换跳板节点 / 重新接入防火墙），按设计者要求做成一样大。
    private const float ActionButtonWidth = 460f;
    private const float ActionButtonHeight = 92f;

    [Header("界面引用")]

    [Tooltip("“返回地图”按钮。情况说明：运行时被挪到两个选项按钮下方居中、改成“重新接入防火墙”，点击后推进休息节点、清掉当前节点记录并切回 MapScene。")]
    public Button returnButton;

    // 以下引用在 Start 里通过代码生成并接好，不需要在 Inspector 里拖。
    private Text narrationText;   // 顶部旁白文字：你经过哪里、恢复了多少血量（剧情口吻，不显示生命/警戒/信用点数值）
    private Text messageText;     // 中间提示文字：现在是进入线上黑市还是更换跳板节点
    private Button shopButton;    // “进入线上黑市”按钮（第 10 步前是占位提示）
    private Button reduceButton;  // “更换跳板节点（警戒 -20）”按钮

    /// <summary>
    /// 场景开始时 Unity 自动调用一次。绑定返回按钮，确认停在休息节点，处理进休息区自动回血，并生成二选一界面。
    /// 调用时机：RestScene 加载后，Unity 自动调用一次（包括暂时退出后点继续游戏回到这里）。
    /// 没有参数，也没有返回值。
    /// 副作用：把 resumePoint 标成 Rest；第一次进入时回复生命；在 RestCanvas 下动态生成状态文字和两个选项按钮。
    /// 为什么回血要判断 restHealApplied：从休息区点设置“暂时退出游戏”再继续游戏会重新加载本场景，
    /// 如果没有这个标记就会每次进场景都回一次血，变成无限回血。
    /// </summary>
    void Start()
    {
        if (returnButton == null)
        {
            // 如果 Inspector 忘了拖，就在子物体里按名字兜底找一下，避免按钮点不了。
            Transform found = transform.Find("ReturnButton");
            if (found != null)
            {
                returnButton = found.GetComponent<Button>();
            }
        }

        if (returnButton != null)
        {
            returnButton.onClick.AddListener(OnReturnClicked);
        }
        else
        {
            Debug.LogError("RestScene 没有接上返回按钮 returnButton。");
        }

        if (GameManager.Instance == null)
        {
            Debug.LogWarning("RestScene 里没有 GameManager。");
            return;
        }

        // 停在休息场景中，继续游戏应该回到这里。
        GameManager.Instance.resumePoint = ResumePoint.Rest;

        // 隐藏原来场景里那行“休息区内容占位”文字，换成下面动态生成的真实界面。
        HidePlaceholderText();

        // 进休息区自动回血，只回一次。
        ApplyRestHealOnce();

        // 动态生成休息区的状态文字和两个选项按钮。
        BuildRestInterface();

        // 第 10-5 小步：暂时退出再继续游戏回到休息区时，如果之前选了“进入线上黑市”，把商店重新打开。
        if (GameManager.Instance.restChoiceMade && GameManager.Instance.restChoice == ChoiceShop)
        {
            Canvas resumeCanvas = GetComponent<Canvas>();
            string resumeKey = "rest-" + GameManager.Instance.currentSector + "-" + (GameManager.Instance.currentNode != null
                ? GameManager.Instance.currentNode.sector + "-" + GameManager.Instance.currentNode.floorInSector + "-" + GameManager.Instance.currentNode.lane
                : "default");
            ShopPopupController.Open(resumeCanvas, GameFonts.GetFont(FindSceneSimHeiFont()), resumeKey, GameManager.Instance.currentSector);
        }
    }

    /// <summary>
    /// 隐藏场景里原有的占位文字“休息区内容占位（第 9 步接入电脑桌面与商店）”。
    /// 调用时机：Start 里调用一次。
    /// 没有参数，也没有返回值。副作用：把 PlaceholderText 物体设为隐藏（找不到时跳过，不报错）。
    /// </summary>
    void HidePlaceholderText()
    {
        Transform placeholder = transform.Find("PlaceholderText");
        if (placeholder != null)
        {
            placeholder.gameObject.SetActive(false);
        }
    }

    /// <summary>
    /// 处理进入休息区时的自动回血：回复生命上限的 25%（向上取整），每次休息只回一次。
    /// 调用时机：Start 里调用一次。
    /// 没有参数，也没有返回值。
    /// 副作用：修改 GameManager.playerCurrentHealth 和 GameManager.restHealApplied，打印日志。
    /// 为什么用 Mathf.CeilToInt：规则要求所有小数都向上取整（例如 90×0.25=22.5 向上取整为 23；以后上限变了也不会漏掉零头）。
    /// </summary>
    void ApplyRestHealOnce()
    {
        if (GameManager.Instance.restHealApplied)
        {
            return;
        }

        int maxHealth = GameManager.Instance.playerMaxHealth;
        if (maxHealth <= 0)
        {
            maxHealth = 75;
        }

        int healAmount = Mathf.CeilToInt(maxHealth * GameManager.RestHealPercent);
        int actualHeal = GameManager.Instance.HealPlayer(healAmount);
        GameManager.Instance.restHealApplied = true;
        // 记下这次实际回了多少血，暂时退出再继续回到休息区时旁白还能显示同一个数字。
        GameManager.Instance.restHealAmount = actualHeal;

        Debug.Log("进入休息区，自动回复 " + actualHeal + " 点生命（计算值 " + healAmount + "），当前生命 "
            + GameManager.Instance.playerCurrentHealth + " / " + maxHealth);
    }

    /// <summary>
    /// 在 RestCanvas 下动态搭出休息区界面（电脑桌面背景图由场景里的 BlankPanel 显示 bg_rest.png，由美术资源接入；
    /// 这里不再用代码画假桌面）。界面上只有三样东西：
    ///   - 上方旁白：你经过哪里、恢复了多少血量；
    ///   - 中间提示：现在是进入线上黑市，还是更换跳板节点；
    ///   - 三个一样大的按钮：并排的“进入线上黑市”“更换跳板节点（警戒 -20）”，以及它们下方居中的“重新接入防火墙”（返回地图）。
    /// 调用时机：Start 里回血之后调用一次。
    /// 没有参数，也没有返回值。副作用：在 Canvas 下新增旁白、提示、两个选项按钮，并把返回按钮移到下方居中改成“重新接入防火墙”。
    /// 为什么不显示生命/警戒/信用点：这三个数值在共享顶栏里已经有了，休息区再写一遍是重复信息。
    /// </summary>
    void BuildRestInterface()
    {
        Canvas canvas = GetComponent<Canvas>();
        Transform parent = canvas != null ? canvas.transform : transform;

        // 背景图：用到美术放在 Assets/Art/Backgrounds/bg_rest.png 的图，场景里 BlankPanel 已指向它，这里只确保铺满。
        Canvas.ForceUpdateCanvases();

        // 上方旁白：你经过哪里、恢复了多少血量（剧情口吻，具体血量在 RefreshRestUi 里填）。
        narrationText = CreateText("RestNarrationText", parent, "", 34, new Vector2(0f, 200f), new Vector2(1400f, 120f), TextAnchor.MiddleCenter);
        narrationText.color = new Color(0.95f, 0.98f, 1f, 1f);

        // 中间提示文字：现在是进入线上黑市，还是更换跳板节点。
        messageText = CreateText("RestMessageText", parent, "", 28, new Vector2(0f, 60f), new Vector2(1400f, 90f), TextAnchor.MiddleCenter);
        messageText.color = new Color(0.82f, 0.86f, 0.92f, 1f);

        // 两个选项按钮并排放：左边“进入线上黑市”，右边“更换跳板节点（警戒 -15）”。
        shopButton = CreateButton("RestShopButton", parent, ShopButtonText, new Vector2(-260f, -70f), new Vector2(ActionButtonWidth, ActionButtonHeight));
        shopButton.onClick.AddListener(OnShopClicked);

        reduceButton = CreateButton("RestReduceThreatButton", parent, RelaySwitchActionName + "（警戒 -" + GameManager.RestThreatReduce + "）", new Vector2(260f, -70f), new Vector2(ActionButtonWidth, ActionButtonHeight));
        reduceButton.onClick.AddListener(OnReduceThreatClicked);

        // “重新接入防火墙”（返回地图）按钮：放在两个选项按钮下方居中，和它们一样大。
        PlaceReturnButton(parent);

        // 动态生成的界面会排在 Canvas 最后面，会盖住共享功能行；把顶栏挪到最后，保证顶栏始终在最上层。
        TopBarController topBar = FindObjectOfType<TopBarController>();
        if (topBar != null)
        {
            topBar.transform.SetAsLastSibling();
        }

        RefreshRestUi();
    }

    /// <summary>
    /// 把原来的“返回地图”按钮挪到 RestCanvas 下、两个选项按钮下方居中，改成一样大小并改名为“重新接入防火墙”。
    /// 调用时机：BuildRestInterface 里调用一次。
    /// 参数 parent：挂在 RestCanvas 下。没有返回值。
    /// 副作用：修改 returnButton 的父物体、锚点、位置、尺寸和文字，文字用 SIMHEI 字体兜底。
    /// </summary>
    void PlaceReturnButton(Transform parent)
    {
        if (returnButton == null)
        {
            return;
        }

        returnButton.transform.SetParent(parent, false);
        RectTransform returnRect = returnButton.GetComponent<RectTransform>();
        returnRect.anchorMin = new Vector2(0.5f, 0.5f);
        returnRect.anchorMax = new Vector2(0.5f, 0.5f);
        returnRect.pivot = new Vector2(0.5f, 0.5f);
        returnRect.sizeDelta = new Vector2(ActionButtonWidth, ActionButtonHeight);
        // 两个选项按钮在 y = -70，按钮高 92，下方间隔 24 后再放同一个尺寸的返回按钮。
        returnRect.anchoredPosition = new Vector2(0f, -190f);

        Text returnLabel = returnButton.GetComponentInChildren<Text>();
        if (returnLabel != null)
        {
            returnLabel.text = ReturnButtonText;
            returnLabel.font = GameFonts.GetFont(FindSceneSimHeiFont());
            returnLabel.fontSize = 30;
            returnLabel.alignment = TextAnchor.MiddleCenter;
            returnLabel.raycastTarget = false;
        }
    }

    /// <summary>
    /// 按当前 GameManager 里的进度刷新休息区界面文字和按钮能不能点。
    /// 调用时机：BuildRestInterface 生成界面后、玩家点了某个选项后、以及每次 Start 时。
    /// 没有参数，也没有返回值。副作用：修改 statusText / messageText 的文字，以及两个按钮的 interactable。
    /// 为什么要按 restChoiceMade 灰掉按钮：二选一只能选一次，且要跨“暂时退出再继续游戏”保留，
    /// 所以选择结果存在 GameManager 里，这里只负责按结果把界面显示成对应状态。
    /// </summary>
    void RefreshRestUi()
    {
        if (GameManager.Instance == null)
        {
            return;
        }

        // 顶部旁白：只用剧情口吻说你经过哪里、恢复了多少血量，不再重复显示生命/警戒/信用点数值（顶栏已经有了）。
        // 为什么读 restHealAmount 而不是现场算：暂时退出再继续游戏会重新加载本场景，这次不会再回血，
        // 但旁白还要显示同一个数字，所以用第一次进休息区时记下来的实际回复量。
        if (narrationText != null)
        {
            narrationText.text = "你经过一处废弃的中继节点，在它的缓存里藏了一小会儿，恢复了 " + GameManager.Instance.restHealAmount + " 点血量。";
        }

        bool chosen = GameManager.Instance.restChoiceMade;
        if (shopButton != null)
        {
            shopButton.interactable = !chosen;
        }
        if (reduceButton != null)
        {
            reduceButton.interactable = !chosen;
        }

        if (messageText != null)
        {
            if (!chosen)
            {
                messageText.text = "休息一下：现在是进入线上黑市，还是" + RelaySwitchActionName + "？";
                return;
            }

            if (GameManager.Instance.restChoice == ChoiceReduceThreat)
            {
                messageText.text = "你已经绕到新的跳板节点，防火墙的追踪记录淡了一截。";
            }
            else if (GameManager.Instance.restChoice == ChoiceShop)
            {
                messageText.text = "你接上了线上黑市，正在翻看里面的货架。";
            }
            else
            {
                messageText.text = "这次休息已经结束了。";
            }
        }
    }

    /// <summary>
    /// 点“进入线上黑市”按钮时调用。因为线上黑市在第 10 步才做，这里先把选择记成“进入线上黑市”并锁定选项。
    /// 调用时机：玩家点“进入线上黑市”按钮时，由按钮事件调用。
    /// 没有参数，也没有返回值。副作用：restChoiceMade 变 true、restChoice 变 1，界面按钮变灰并显示占位提示。
    /// 为什么线上黑市没做也要锁定：规则是“进线上黑市和更换跳板节点二选一”，如果选了不锁定，玩家可以两个都点。
    /// </summary>
    void OnShopClicked()
    {
        if (GameManager.Instance == null || GameManager.Instance.restChoiceMade)
        {
            return;
        }

        GameManager.Instance.restChoiceMade = true;
        GameManager.Instance.restChoice = ChoiceShop;
        Debug.Log("休息区选择：进入线上黑市。");
        RefreshRestUi();

        // 第 10-5 小步：打开线上黑市商店弹窗（半透明面板，露出背景和顶栏）。
        // 商店会话标识用当前区域 + 节点位置，暂时退出再继续回来时沿用同一份商品（只重置已购状态）。
        Canvas canvas = GetComponent<Canvas>();
        string shopKey = "rest-" + GameManager.Instance.currentSector + "-" + (GameManager.Instance.currentNode != null
            ? GameManager.Instance.currentNode.sector + "-" + GameManager.Instance.currentNode.floorInSector + "-" + GameManager.Instance.currentNode.lane
            : "default");
        ShopPopupController.Open(canvas, GameFonts.GetFont(FindSceneSimHeiFont()), shopKey, GameManager.Instance.currentSector);
    }

    /// <summary>
    /// 点“更换跳板节点”按钮时调用。把本局警戒值减少 20 并锁定选项。
    /// 调用时机：玩家点“更换跳板节点（警戒 -20）”按钮时，由按钮事件调用。
    /// 没有参数，也没有返回值。副作用：调用 ChangeThreat(-20)（结果自动夹在 0~100），restChoiceMade 变 true、restChoice 变 2，界面刷新。
    /// </summary>
    void OnReduceThreatClicked()
    {
        if (GameManager.Instance == null || GameManager.Instance.restChoiceMade)
        {
            return;
        }

        GameManager.Instance.ChangeThreat(-GameManager.RestThreatReduce);
        GameManager.Instance.restChoiceMade = true;
        GameManager.Instance.restChoice = ChoiceReduceThreat;
        Debug.Log("休息区选择：" + RelaySwitchActionName + "，警戒值 -" + GameManager.RestThreatReduce + "，当前警戒值：" + GameManager.Instance.threat);
        RefreshRestUi();
    }

    /// <summary>
    /// 点“返回地图”时调用。把待完成的休息节点推进一层，清掉当前节点记录和待完成节点，然后切回地图场景。
    /// 调用时机：玩家点击“返回地图”按钮时，由按钮事件调用。
    /// 没有参数，也没有返回值。副作用：GameManager 地图进度推进，currentNode/pendingMapNode 清空，resumePoint 回到 Map，切到 MapScene。
    /// 为什么先取局部变量再清空：和 GameManager.CompletePendingNode 的思路一致，防止同一个节点被结算两次。
    /// </summary>
    void OnReturnClicked()
    {
        if (GameManager.Instance == null)
        {
            SceneManager.LoadScene(MapSceneName);
            return;
        }

        MapNode restNode = GameManager.Instance.pendingMapNode;
        if (restNode == null)
        {
            // 直接打开 RestScene 测试时 pendingMapNode 为空，这时只清 currentNode 并返回地图，不去推进进度。
            restNode = GameManager.Instance.currentNode;
        }

        GameManager.Instance.pendingMapNode = null;
        GameManager.Instance.currentNode = null;
        GameManager.Instance.resumePoint = ResumePoint.Map;
        // 离开休息区后清掉本次休息的进度标记，下一个休息节点才能重新回血和选择。
        GameManager.Instance.ResetRestProgress();

        if (restNode != null)
        {
            GameManager.Instance.CompleteNode(restNode);
        }

        Debug.Log("离开休息区，返回地图。");
        SceneManager.LoadScene(MapSceneName);
    }

    /// <summary>
    /// 动态创建一个居中布局的 Legacy Text 文字物体。
    /// 调用时机：BuildRestInterface 生成状态文字、提示文字时调用。
    /// 参数 objectName：物体名字；parent：挂在哪；content：文字内容；fontSize：字号；
    /// anchoredPosition：相对父物体中心的偏移；size：宽高；alignment：对齐方式。
    /// 返回值：生成好的 Text 组件。
    /// 为什么用字体 GameFonts.GetFont：项目永久规则，所有界面文字必须用 SIMHEI，统一走 GameFonts 兜底。
    /// </summary>
    Text CreateText(string objectName, Transform parent, string content, int fontSize, Vector2 anchoredPosition, Vector2 size, TextAnchor alignment)
    {
        GameObject textObject = new GameObject(objectName, typeof(RectTransform));
        textObject.transform.SetParent(parent, false);

        RectTransform rect = textObject.GetComponent<RectTransform>();
        rect.anchorMin = new Vector2(0.5f, 0.5f);
        rect.anchorMax = new Vector2(0.5f, 0.5f);
        rect.pivot = new Vector2(0.5f, 0.5f);
        rect.sizeDelta = size;
        rect.anchoredPosition = anchoredPosition;

        Text text = textObject.AddComponent<Text>();
        text.font = GameFonts.GetFont(FindSceneSimHeiFont());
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
    /// 动态创建一个按钮：深蓝色底 Image、Button 组件、铺满按钮的居中文字。
    /// 调用时机：BuildRestInterface 生成两个选项按钮时调用。
    /// 参数 objectName：物体名字；parent：挂在哪；label：按钮文字；
    /// anchoredPosition：相对父物体中心的偏移；size：宽高。
    /// 返回值：生成好的 Button 组件。
    /// 为什么颜色同时写进 Image 和 Button.colors：Button 会用 ColorBlock 覆盖 Image 颜色，不写会变回默认白色。
    /// </summary>
    Button CreateButton(string objectName, Transform parent, string label, Vector2 anchoredPosition, Vector2 size)
    {
        GameObject buttonObject = new GameObject(objectName, typeof(RectTransform), typeof(Image), typeof(Button));
        buttonObject.transform.SetParent(parent, false);

        RectTransform rect = buttonObject.GetComponent<RectTransform>();
        rect.anchorMin = new Vector2(0.5f, 0.5f);
        rect.anchorMax = new Vector2(0.5f, 0.5f);
        rect.pivot = new Vector2(0.5f, 0.5f);
        rect.sizeDelta = size;
        rect.anchoredPosition = anchoredPosition;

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
        colors.disabledColor = new Color(0.25f, 0.27f, 0.3f, 1f);
        colors.colorMultiplier = 1f;
        colors.fadeDuration = 0.1f;
        button.colors = colors;

        Text text = CreateText("Text", buttonObject.transform, label, 30, Vector2.zero, size, TextAnchor.MiddleCenter);
        text.raycastTarget = false;
        return button;
    }

    /// <summary>
    /// 从场景里已有的文字组件上找一个 SIMHEI 字体，交给 GameFonts 兜底。
    /// 调用时机：CreateText 生成文字时调用。
    /// 返回值：找到的字体；找不到时 GameFonts 会打红色错误日志并返回内置字体避免崩溃。
    /// </summary>
    Font FindSceneSimHeiFont()
    {
        TopBarController topBar = FindObjectOfType<TopBarController>();
        if (topBar != null && topBar.locationText != null && GameFonts.IsSimHei(topBar.locationText.font))
        {
            return topBar.locationText.font;
        }

        Text anyText = FindObjectOfType<Text>();
        return GameFonts.GetFont(anyText != null ? anyText.font : null);
    }
}
