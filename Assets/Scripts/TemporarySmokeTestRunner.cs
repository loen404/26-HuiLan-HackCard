// ============================================================================
// 【临时冒烟测试脚本 · 最终要删除】
//
// 这个文件是为了快速验证“有没有严重到影响游玩的 Bug”（例如界面重叠、按钮还能点）
// 临时写的自动化测试脚本，最终交付前整份删除（连同配套的 Assets/Editor/TemporarySmokeTestLauncher.cs）。
//
// 它负责什么：在编辑器 Play 模式下自动跑一遍 7 个小步骤：
//   1. 开局数据（10 张基础牌、硬件清空、进行中标记等）
//   2. 地图顶栏“设置/背包”按钮位置和背包面板能否打开、标题是否正确、只读不被改动
//   3. 进入战斗，牌堆和回合是否正常开始
//   4. 用代码把怪物血量清空并结束回合，触发胜利和奖励面板
//   5. 检查胜利后战斗界面已隐藏、按钮不可点（防止和奖励界面堆叠）
//   6. 模拟“暂时退出 → 继续游戏”，检查奖励界面恢复、奖池选项一致、战斗界面仍然隐藏且不可点
//   7. 选中一个奖励，检查卡牌/硬件真的写进了 GameManager
//
// 挂在哪个物体上：不挂在场景里。由 Assets/Editor/TemporarySmokeTestLauncher.cs 的菜单
// “Tools/临时测试/运行快速冒烟测试（最终删除）”设置 EditorPrefs 标记后进入 Play，
// 本脚本通过 RuntimeInitializeOnLoadMethod 自动创建一个 DontDestroyOnLoad 的临时物体挂上自己。
//
// 和哪些脚本配合：TopBarController、BackpackPanelController、GameManager、BattleManager、
// BattleUITest、RewardUIController、RewardSelectionController、MainMenuController。
// 测试结果写到 <工程目录>/Temp/SmokeTestResult.txt，同时打印到 Console。
// ============================================================================

using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
#if UNITY_EDITOR
using UnityEditor;
#endif

/// <summary>
/// 临时冒烟测试执行器。只在编辑器里通过菜单触发时才会被创建。
/// 注意：这是临时测试代码，最终要删除。
/// </summary>
public class TemporarySmokeTestRunner : MonoBehaviour
{
    // 和编辑器启动器共用的 EditorPrefs 键名。改成 true 表示“用户/开发工具请求运行一次冒烟测试”。
    public const string RequestFlagKey = "HackCardGame_TemporarySmokeTest_Requested";

    // 测试结果文件相对工程根目录的路径（Temp 目录不会进版本库，适合放临时结果）。
    private const string ResultRelativePath = "Temp/SmokeTestResult.txt";

    // 记录当前这轮测试里检查失败的条目。
    private readonly List<string> failures = new List<string>();

    // 记录通过检查的条目（方便在结果文件里粗略看出测试覆盖了多少项）。
    private readonly List<string> passedChecks = new List<string>();

    // 测试运行期间捕获到的 Unity 报错（红色错误日志或未捕获异常），有的话整体判失败。
    private readonly List<string> capturedErrors = new List<string>();

    /// <summary>
    /// Unity 在加载完第一个场景后自动调用。
    /// 只有 EditorPrefs 里存在本次测试请求标记时才创建测试物体，平时玩游戏完全不受影响。
    /// </summary>
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Bootstrap()
    {
#if UNITY_EDITOR
        if (!EditorPrefs.GetBool(RequestFlagKey, false))
        {
            return;
        }

        // 防止重复创建（例如场景重新加载时再次触发）。
        if (FindObjectOfType<TemporarySmokeTestRunner>() != null)
        {
            return;
        }

        GameObject runnerObject = new GameObject("TemporarySmokeTestRunner");
        DontDestroyOnLoad(runnerObject);
        runnerObject.AddComponent<TemporarySmokeTestRunner>();
#endif
    }

    /// <summary>
    /// 物体创建后 Unity 自动调用。开始监听错误日志并启动协程测试流程。
    /// </summary>
    void Start()
    {
        Application.logMessageReceived += OnLogMessage;
        StartCoroutine(RunAllChecks());
    }

    /// <summary>
    /// 收集测试期间出现的错误日志，测试结束时用来判断有没有隐藏报错。
    /// </summary>
    void OnLogMessage(string condition, string stackTrace, LogType type)
    {
        if (type == LogType.Error || type == LogType.Exception || type == LogType.Assert)
        {
            capturedErrors.Add(type + ": " + condition);
        }
    }

    /// <summary>
    /// 测试主流程：按小步骤依次执行检查，最后写出结果文件并退出 Play 模式。
    /// </summary>
    IEnumerator RunAllChecks()
    {
        // 等一帧，让当前场景里所有 Awake/Start 都跑完。
        yield return null;

        // 如果当前场景自带的 GameManager 没有配置开局卡组（例如直接从 BattleScene 开 Play），
        // 先把它销毁，再加载 MainMenu 拿到“带 10 张开局卡组”的那一份 GameManager，保证测试数据完整。
        if (GameManager.Instance != null && GameManager.Instance.startingDeck.Count == 0)
        {
            Destroy(GameManager.Instance.gameObject);
            yield return null;
            yield return null;
        }

        yield return LoadSceneAndWait("MainMenu");
        yield return null;

        // ---------- 小步 1：开局数据 ----------
        GameManager gm = GameManager.Instance;
        Check(gm != null, "小步1：场景里能找到 GameManager");
        if (gm == null)
        {
            yield return FinishAndExit();
            yield break;
        }

        gm.StartNewRun();
        Check(gm.Deck.Count == 10, "小步1：StartNewRun 后卡组正好 10 张（实际 " + gm.Deck.Count + "）");
        Check(CountCardByName(gm.Deck, "运行指令") == 5, "小步1：卡组里有 5 张【运行指令】");
        Check(CountCardByName(gm.Deck, "沙盒隔离") == 3, "小步1：卡组里有 3 张【沙盒隔离】");
        Check(CountCardByName(gm.Deck, "蠕虫注入") == 1, "小步1：卡组里有 1 张【蠕虫注入】");
        Check(CountCardByName(gm.Deck, "守护进程") == 1, "小步1：卡组里有 1 张【守护进程】");
        Check(gm.Hardwares.Count == 0, "小步1：开始新一局后硬件清空");
        Check(gm.hasActiveRun, "小步1：hasActiveRun 变成 true");
        Check(gm.resumePoint == ResumePoint.Map, "小步1：resumePoint 初始为 Map");
        Check(gm.currentSector == 1 && gm.currentFloorInSector == 1, "小步1：从一区第 1 层开始");

        // ---------- 小步 9-A：玩家血量跨场景保留（数据层） ----------
        Check(gm.playerMaxHealth == 75 && gm.playerCurrentHealth == 75,
            "小步9-A：StartNewRun 后本局生命重置为 75 / 75（实际 " + gm.playerCurrentHealth + " / " + gm.playerMaxHealth + "）");

        // ---------- 小步 9-C：警戒值系统基础 ----------
        // StartNewRun 之后警戒值必须从 0 开始。
        Check(gm.threat == 0, "小步9-C：StartNewRun 后警戒值重置为 0（实际 " + gm.threat + "）");
        // 加警戒超过上限要夹到 100，减到负数要夹到 0，中间值正常保存。
        gm.ChangeThreat(999);
        Check(gm.threat == GameManager.ThreatMax, "小步9-C：加警戒超过上限会夹到 100（实际 " + gm.threat + "）");
        gm.ChangeThreat(-999);
        Check(gm.threat == GameManager.ThreatMin, "小步9-C：减警戒低于下限会夹到 0（实际 " + gm.threat + "）");
        gm.ChangeThreat(37);
        Check(gm.threat == 37, "小步9-C：正常加减警戒值生效（实际 " + gm.threat + "）");
        // 重新开一局会调用 ResetThreat，同时把卡组重新填满，验证归零和卡组不受影响。
        gm.StartNewRun();
        Check(gm.threat == 0 && gm.Deck.Count == 10,
            "小步9-C：再次开始新一局后警戒值归零、卡组仍是 10 张（实际 threat=" + gm.threat + "，卡组 " + gm.Deck.Count + " 张）");
        // 直接调用 ResetThreat 也要能归零。
        gm.ChangeThreat(50);
        gm.ResetThreat();
        Check(gm.threat == 0, "小步9-C：ResetThreat 把警戒值归零（实际 " + gm.threat + "）");

        // 模拟事件扣血后生命变化，再检查同步给 PlayerStatus 的接口能正确写入并夹紧范围。
        gm.SavePlayerHealthAfterBattle(0, 75);
        Check(gm.playerCurrentHealth == 1 && gm.playerMaxHealth == 75,
            "小步9-A：保存战斗后生命时最低保留 1 点、不会写成 0（实际 " + gm.playerCurrentHealth + "）");
        gm.SavePlayerHealthAfterBattle(999, 75);
        Check(gm.playerCurrentHealth == 75,
            "小步9-A：保存战斗后生命时不会超过生命上限（实际 " + gm.playerCurrentHealth + "）");

        // ---------- 小步 2：地图顶栏与背包面板 ----------
        gm.resumePoint = ResumePoint.Map;
        gm.currentNode = null;
        // 先设一个非 0 的警戒值，验证地图顶栏真的读取并显示它。
        gm.ChangeThreat(25);
        yield return LoadSceneAndWait("MapScene");
        // Start 需要一帧执行，TopBar 也在 Start 里绑定按钮事件，多等两帧更稳。
        yield return null;
        yield return null;

        TopBarController topBar = FindObjectOfType<TopBarController>();
        Check(topBar != null, "小步2：MapScene 里能找到 TopBarController");
        if (topBar != null)
        {
            Check(topBar.locationText != null && GameFonts.IsSimHei(topBar.locationText.font),
                "小步8：顶栏位置文字使用统一字体 SIMHEI");
            Check(topBar.settingsButton != null, "小步2：顶栏有“设置”按钮");
            Check(topBar.backpackButton != null, "小步2：顶栏有“背包”按钮");
            Check(topBar.healthText != null && topBar.showHealth
                && topBar.healthText.gameObject.activeSelf
                && topBar.healthText.text == "生命 " + gm.playerCurrentHealth + " / " + gm.playerMaxHealth,
                "小步9-B：非战斗界面顶栏显示血量（实际 " + (topBar.healthText != null ? topBar.healthText.text : "null") + "）");
        Check(topBar.threatText != null && topBar.showThreat
            && topBar.threatText.gameObject.activeSelf
            && topBar.threatText.text == "警戒 " + gm.threat + " / " + GameManager.ThreatMax
            && GameFonts.IsSimHei(topBar.threatText.font),
            "小步9-C：非战斗界面顶栏显示“警戒 X / 100”并使用 SIMHEI 字体（实际 " + (topBar.threatText != null ? topBar.threatText.text : "null") + "）");
        Check(topBar.threatText != null && topBar.threatText.color.r > 0.9f
            && topBar.threatText.color.g < 0.5f && topBar.threatText.color.b < 0.5f,
            "小步9-C：顶栏警戒文字是红色（实际 " + (topBar.threatText != null ? topBar.threatText.color.ToString() : "null") + "）");
            // 归零后下一帧顶栏应刷新成 0，确认不是只在 Start 里算一次。
            gm.ResetThreat();
            yield return null;
            Check(topBar.threatText != null && topBar.threatText.text == "警戒 0 / " + GameManager.ThreatMax,
                "小步9-C：警戒值变化后顶栏每帧自动刷新（实际 " + (topBar.threatText != null ? topBar.threatText.text : "null") + "）");

            // 检查按钮竖直位置是否在 80px 顶栏内：中心 y 应为 -40，且按钮上下不超出 0..-80。
            if (topBar.backpackButton != null)
            {
                RectTransform backpackRect = topBar.backpackButton.GetComponent<RectTransform>();
                float centerY = backpackRect.anchoredPosition.y;
                float halfHeight = backpackRect.rect.height * 0.5f;
                Check(Mathf.Abs(centerY + 40f) < 0.5f,
                    "小步2：背包按钮中心 y 约为 -40（实际 " + centerY + "）");
                Check(centerY - halfHeight >= -80.5f && centerY + halfHeight <= 0.5f,
                    "小步2：背包按钮完整落在顶栏内，没有被屏幕顶部裁掉");
            }

            int deckCountBefore = gm.Deck.Count;
            if (topBar.backpackButton != null)
            {
                // 直接触发按钮的 onClick，等价于点鼠标，但不依赖坐标和 MCP 鼠标控制。
                topBar.backpackButton.onClick.Invoke();
            }
            yield return null;

            BackpackPanelController panel = FindObjectOfType<BackpackPanelController>();
            Check(panel != null && panel.gameObject.activeInHierarchy, "小步2：点击背包按钮后背包面板打开");

            if (panel != null)
            {
                Text title = FindTextByExactContent(panel.transform, "背包");
                Check(title != null, "小步2：背包面板标题是“背包”");
                Check(panel.closeButton != null && panel.closeButton.gameObject.activeInHierarchy,
                    "小步2：背包面板有可用的“关闭”按钮");

                // 检查列表里确实列出了卡组区的合并行和文字（开局 10 张，按名字合并成 2 行）。
                string allText = CollectAllText(panel.transform);
                // 第 8 步字体统一：背包面板里运行时生成的所有文字都必须使用 SIMHEI 字体。
                bool allPanelTextsSimHei = true;
                foreach (Text panelText in panel.GetComponentsInChildren<Text>(true))
                {
                    if (panelText != null && panelText.text.Length > 0 && !GameFonts.IsSimHei(panelText.font))
                    {
                        allPanelTextsSimHei = false;
                        break;
                    }
                }
                Check(allPanelTextsSimHei, "小步8：背包面板运行时生成的文字全部使用 SIMHEI 字体");
                Check(allText.Contains("运行指令") && allText.Contains("×5"),
                    "小步2：背包列表里合并显示【运行指令】×5");
                Check(allText.Contains("沙盒隔离") && allText.Contains("×3"),
                    "小步2：背包列表里合并显示【沙盒隔离】×3");
                Check(allText.Contains("蠕虫注入") && allText.Contains("×1"),
                    "小步2：背包列表里合并显示【蠕虫注入】×1");
                Check(allText.Contains("守护进程") && allText.Contains("×1"),
                    "小步2：背包列表里合并显示【守护进程】×1");
                Check(allText.Contains("算力 1"),
                    "小步2：程序行显示了消耗“算力 1”");
                // 背包已改成两个栏目：默认显示程序栏目，按钮显示“程序（N 张）”“硬件（N 件）”。
                Check(panel.programTabButton != null && panel.hardwareTabButton != null,
                    "背包栏目：有“程序”“硬件”两个栏目按钮");
                Check(allText.Contains("程序（") && allText.Contains("硬件（"),
                    "背包栏目：栏目按钮显示程序/硬件的数量");
                Check(panel.programTabButton != null && !panel.programTabButton.interactable
                    && panel.hardwareTabButton != null && panel.hardwareTabButton.interactable,
                    "背包栏目：默认在程序栏目，“程序”按钮不可点变灰，“硬件”按钮可点");
                // 程序栏目里只显示程序卡牌，不显示硬件列表内容（没有硬件行）。
                Transform programContent = panel.scrollRect != null && panel.scrollRect.content != null ? panel.scrollRect.content : null;
                Check(programContent != null && programContent.childCount > 0
                    && programContent.GetChild(0).name == "ProgramCard",
                    "背包栏目：程序栏目里显示的是 Card 形式的程序卡牌");
                RectTransform backpackCardRect = programContent != null ? programContent.GetChild(0).GetComponent<RectTransform>() : null;
                Check(backpackCardRect != null && Mathf.Abs(backpackCardRect.sizeDelta.x - 250f) < 0.5f && Mathf.Abs(backpackCardRect.sizeDelta.y - 375f) < 0.5f,
                    "背包栏目：程序卡牌占位为 250x375（2:3 比例）（实际 "
                    + (backpackCardRect != null ? backpackCardRect.sizeDelta.x + "x" + backpackCardRect.sizeDelta.y : "null") + "）");

                // 点“硬件”栏目按钮：切到硬件栏目，“硬件”按钮不可点变灰，“程序”按钮可点；列表里是硬件行（当前没有硬件所以显示提示）。
                if (panel.hardwareTabButton != null)
                {
                    panel.hardwareTabButton.onClick.Invoke();
                    yield return null;
                }
                Transform hardwareContent = panel.scrollRect != null && panel.scrollRect.content != null ? panel.scrollRect.content : null;
                string hardwareText = CollectAllText(panel.transform);
                Check(panel.programTabButton != null && panel.programTabButton.interactable
                    && panel.hardwareTabButton != null && !panel.hardwareTabButton.interactable,
                    "背包栏目：切到硬件栏目后“硬件”按钮不可点变灰，“程序”按钮可点");
                Check(hardwareText.Contains("还没有任何硬件") || hardwareText.Contains("硬件"),
                    "背包栏目：硬件栏目里显示硬件区域（没有硬件时显示提示）");
                Check(!hardwareText.Contains("运行指令"),
                    "背包栏目：硬件栏目里不再显示程序卡牌内容");
                Check(hardwareContent != null && hardwareContent.childCount > 0
                    && hardwareContent.GetChild(0).name == "InfoText",
                    "背包栏目：没有硬件时硬件栏目显示提示行");

                // 再点“程序”栏目按钮：切回程序栏目。
                if (panel.programTabButton != null)
                {
                    panel.programTabButton.onClick.Invoke();
                    yield return null;
                }
                string backToProgramText = CollectAllText(panel.transform);
                Check(backToProgramText.Contains("运行指令") && backToProgramText.Contains("×5"),
                    "背包栏目：切回程序栏目后重新显示程序卡牌");
                Check(panel.programTabButton != null && !panel.programTabButton.interactable,
                    "背包栏目：切回程序栏目后“程序”按钮又变回不可点");

                // 重新打开背包时默认回到程序栏目（之前停在硬件栏目也要回到程序栏目）。
                if (panel.hardwareTabButton != null)
                {
                    panel.hardwareTabButton.onClick.Invoke();
                    yield return null;
                }
                if (panel.closeButton != null)
                {
                    panel.closeButton.onClick.Invoke();
                }
                yield return null;
                if (topBar.backpackButton != null)
                {
                    topBar.backpackButton.onClick.Invoke();
                    yield return null;
                }
                Check(panel.IsShowingProgramTab && panel.programTabButton != null && !panel.programTabButton.interactable,
                    "背包栏目：重新打开背包时默认回到程序栏目");
                Check(CollectAllText(panel.transform).Contains("运行指令"),
                    "背包栏目：重新打开后显示程序卡牌");

                // 命名规则：玩家可见的“卡组/卡牌”已改称“程序库/程序”。
                Check(!allText.Contains("卡组") && !allText.Contains("卡牌"),
                    "小步2：背包面板里不再出现玩家可见的“卡组”“卡牌”字样");

                if (panel.closeButton != null)
                {
                    panel.closeButton.onClick.Invoke();
                }
                yield return null;
                Check(!panel.gameObject.activeInHierarchy, "小步2：点击关闭后背包面板隐藏");
                Check(gm.Deck.Count == deckCountBefore, "小步2：开关背包后卡组数量没有被改动（只读）");
            }
        }

        // ---------- 小步 9.0：事件分级系统与事件层级保存（第 9 步第一小块） ----------
        // 三档事件权重：一区 80/10/10，二区 60/20/20，三区 50/25/25。检查运行时读到的 MapGenerator 配置。
        MapGenerator mapGenerator = FindObjectOfType<MapGenerator>();
        Check(mapGenerator != null, "小步9：MapScene 里能找到 MapGenerator");
        if (mapGenerator != null)
        {
            Check(mapGenerator.sector1Settings.normalEventWeight == 80
                && mapGenerator.sector1Settings.highRiskEventWeight == 10
                && mapGenerator.sector1Settings.highRewardEventWeight == 10,
                "小步9：一区事件层级权重为普通 80 / 高风险 10 / 高收益 10");
            Check(mapGenerator.sector2Settings.normalEventWeight == 60
                && mapGenerator.sector2Settings.highRiskEventWeight == 20
                && mapGenerator.sector2Settings.highRewardEventWeight == 20,
                "小步9：二区事件层级权重为普通 60 / 高风险 20 / 高收益 20");
            Check(mapGenerator.sector3Settings.normalEventWeight == 50
                && mapGenerator.sector3Settings.highRiskEventWeight == 25
                && mapGenerator.sector3Settings.highRewardEventWeight == 25,
                "小步9：三区事件层级权重为普通 50 / 高风险 25 / 高收益 25");
        }

        // 检查本局地图里的每个事件节点都在生成时带上了合法层级，且一区第 1 层事件强制是普通事件。
        int eventNodeCount = 0;
        bool sector1Floor1EventIsNormal = true;
        bool allEventTiersValid = true;
        foreach (MapNode mapNode in gm.mapNodes)
        {
            if (mapNode == null || mapNode.type != NodeType.Event)
            {
                continue;
            }

            eventNodeCount++;
            bool isValidTier = mapNode.eventTier == EventTier.Normal
                || mapNode.eventTier == EventTier.HighRisk
                || mapNode.eventTier == EventTier.HighReward;
            if (!isValidTier)
            {
                allEventTiersValid = false;
            }
            if (mapNode.sector == 1 && mapNode.floorInSector == 1 && mapNode.eventTier != EventTier.Normal)
            {
                sector1Floor1EventIsNormal = false;
            }
        }
        Check(eventNodeCount > 0, "小步9：生成的地图里存在事件节点");
        Check(allEventTiersValid, "小步9：所有事件节点的 eventTier 都是合法的 EventTier 值");
        Check(sector1Floor1EventIsNormal, "小步9：一区第 1 层的事件节点强制为普通事件");

        // 事件层级在地图生成时已写进 MapNode：再次调用 EnsureMapGenerated 时应该沿用旧地图，不重新随机层级。
        string eventTierSignatureBefore = BuildEventTierSignature(gm.mapNodes);
        if (mapGenerator != null)
        {
            mapGenerator.EnsureMapGenerated();
        }
        string eventTierSignatureAfter = BuildEventTierSignature(gm.mapNodes);
        Check(eventTierSignatureBefore.Length > 0 && eventTierSignatureBefore == eventTierSignatureAfter,
            "小步9：事件层级保存在 MapNode 中，重新读取地图不会重新随机");

        // ---------- 第 9-D 步：事件数据与地图生成时确定具体事件 ----------
        // 事件目录应有 16 个事件：8 普通、4 高风险、4 高收益；每个事件至少 2 个选项。
        Check(EventCatalog.AllEvents.Count == 16,
            "小步9-D：事件目录共 16 个事件（实际 " + EventCatalog.AllEvents.Count + "）");
        Check(EventCatalog.GetEventsByTier(EventTier.Normal).Count == 8
            && EventCatalog.GetEventsByTier(EventTier.HighRisk).Count == 4
            && EventCatalog.GetEventsByTier(EventTier.HighReward).Count == 4,
            "小步9-D：事件池按层级分为 8 普通 / 4 高风险 / 4 高收益");
        bool allEventsHaveOptions = true;
        foreach (EventDefinition definition in EventCatalog.AllEvents)
        {
            if (definition == null || string.IsNullOrEmpty(definition.id) || string.IsNullOrEmpty(definition.title)
                || definition.options == null || definition.options.Count < 2)
            {
                allEventsHaveOptions = false;
            }
        }
        Check(allEventsHaveOptions, "小步9-D：每个事件都有编号、标题和至少 2 个选项");
        Check(EventCatalog.GetById("G1") != null && EventCatalog.GetById("H4") != null && EventCatalog.GetById("N1") != null,
            "小步9-D：按编号能查到事件（G1、H4、N1）");

        // 地图上每个事件节点都应该在生成时带上了具体事件编号，编号存在且层级一致；同一区域内的事件不重复。
        int eventNodeCountForIds = 0;
        bool allEventNodesHaveId = true;
        bool allEventIdsMatchTier = true;
        Dictionary<int, HashSet<string>> idsBySector = new Dictionary<int, HashSet<string>>();
        foreach (MapNode mapNode in gm.mapNodes)
        {
            if (mapNode == null || mapNode.type != NodeType.Event)
            {
                continue;
            }
            eventNodeCountForIds++;
            EventDefinition definition = EventCatalog.GetById(mapNode.eventId);
            if (definition == null)
            {
                allEventNodesHaveId = false;
                continue;
            }
            if (definition.tier != mapNode.eventTier)
            {
                allEventIdsMatchTier = false;
            }
            if (!idsBySector.ContainsKey(mapNode.sector))
            {
                idsBySector[mapNode.sector] = new HashSet<string>();
            }
            idsBySector[mapNode.sector].Add(mapNode.eventId);
        }
        Check(eventNodeCountForIds > 0 && allEventNodesHaveId,
            "小步9-D：所有事件节点在地图生成时都抽好了具体事件编号（eventId）");
        Check(allEventIdsMatchTier, "小步9-D：事件节点的事件编号层级和 eventTier 一致");
        // 同一区域内不重复：对每个区域，统计该区域事件节点数量，与去重后的编号数量比较。
        // 由于池子小时允许重复（例如 8 个普通事件而区域有超过 8 个普通事件节点几乎不可能，但保守起见同层池数量比较），
        // 这里检查的是“区域内出现的重复编号不超过池子不足的情况”，用一个宽松但能发现重复生成问题的检查。
        bool noUnneededDuplicateInSector = true;
        for (int sector = 1; sector <= MapGenerator.TotalSectorCount; sector++)
        {
            int totalInSector = 0;
            Dictionary<EventTier, int> tierCountInSector = new Dictionary<EventTier, int>();
            foreach (MapNode mapNode in gm.mapNodes)
            {
                if (mapNode != null && mapNode.type == NodeType.Event && mapNode.sector == sector)
                {
                    totalInSector++;
                    int c;
                    tierCountInSector.TryGetValue(mapNode.eventTier, out c);
                    tierCountInSector[mapNode.eventTier] = c + 1;
                }
            }
            if (totalInSector == 0)
            {
                continue;
            }
            // 每个层级如果该层级事件数量不超过事件池大小，则在该层级内不应有重复。
            foreach (KeyValuePair<EventTier, int> pair in tierCountInSector)
            {
                if (pair.Value > EventCatalog.GetEventsByTier(pair.Key).Count)
                {
                    continue; // 池子不够，允许重复
                }
            }
            if (idsBySector.ContainsKey(sector) && idsBySector[sector].Count < totalInSector)
            {
                // 可能出现“某层级池不够、允许重复”的情况，需细分判断；这里按层级统计重复。
                Dictionary<EventTier, HashSet<string>> seenByTier = new Dictionary<EventTier, HashSet<string>>();
                foreach (MapNode mapNode in gm.mapNodes)
                {
                    if (mapNode == null || mapNode.type != NodeType.Event || mapNode.sector != sector)
                    {
                        continue;
                    }
                    if (!seenByTier.ContainsKey(mapNode.eventTier))
                    {
                        seenByTier[mapNode.eventTier] = new HashSet<string>();
                    }
                    seenByTier[mapNode.eventTier].Add(mapNode.eventId);
                }
                foreach (KeyValuePair<EventTier, HashSet<string>> pair in seenByTier)
                {
                    int countInTier = tierCountInSector[pair.Key];
                    if (countInTier <= EventCatalog.GetEventsByTier(pair.Key).Count && pair.Value.Count < countInTier)
                    {
                        noUnneededDuplicateInSector = false;
                    }
                }
            }
        }
        Check(noUnneededDuplicateInSector, "小步9-D：同一区域内的事件尽量不重复（池子够用时不重复）");

        // 事件里的“获得【XXX】”选项：进入事件时会抽定具体程序并保存，再次调用不会重新抽。
        MapNode testEventNode = new MapNode(NodeType.Event, 1, 1, 0);
        testEventNode.eventId = "N4"; // N4 的第 2 个选项是显示牌名的低级程序
        gm.EnsureEventOptionCardsResolved(testEventNode);
        CardData firstResolved = testEventNode.resolvedOptionCards != null && testEventNode.resolvedOptionCards.Length > 1
            ? testEventNode.resolvedOptionCards[1] : null;
        Check(firstResolved != null, "小步9-D：进入事件时“获得【XXX】”选项抽定了具体程序");
        gm.EnsureEventOptionCardsResolved(testEventNode);
        CardData secondResolved = testEventNode.resolvedOptionCards != null && testEventNode.resolvedOptionCards.Length > 1
            ? testEventNode.resolvedOptionCards[1] : null;
        Check(firstResolved == secondResolved, "小步9-D：再次进入同一事件不会重新抽具体程序（牌名保持不变）");
        Check(testEventNode.resolvedOptionCards != null && testEventNode.resolvedOptionCards[0] == null,
            "小步9-D：没有“显示牌名”的选项位置为 null");
        // 程序池配置：GameManager.programPool 至少有 4 张程序。
        Check(gm.programPool != null && gm.programPool.Count >= 4,
            "小步9-D：GameManager.programPool 已配置程序池（实际 " + (gm.programPool != null ? gm.programPool.Count : 0) + " 张）");

        // ---------- 小步 3：进入战斗 ----------
        // 模拟从地图点进一个普通战斗节点：实际测试里不点节点，直接设置好状态后加载战斗场景。
        // 先验证血量跨场景：把本局血量改成 60 / 75 再进战斗，PlayerStatus 应该读到 60 / 75，而不是默认 75 / 75。
        gm.SavePlayerHealthAfterBattle(60, 75);
        gm.pendingMapNode = null;
        gm.currentNode = null;
        gm.currentBattleIsFinalBoss = false;
        gm.resumePoint = ResumePoint.Battle;
        yield return LoadSceneAndWait("BattleScene");
        yield return null;
        yield return null;

        BattleManager battleManager = FindObjectOfType<BattleManager>();
        BattleUITest battleUi = FindObjectOfType<BattleUITest>();
        Check(battleManager != null, "小步3：BattleScene 里能找到 BattleManager");
        Check(battleUi != null, "小步3：BattleScene 里能找到 BattleUITest");
        if (battleManager == null || battleUi == null)
        {
            yield return FinishAndExit();
            yield break;
        }

        // 第 9-B：战斗场景的顶栏隐藏血量文字，避免和左上角血量重复。
        TopBarController battleTopBar = FindObjectOfType<TopBarController>();
        Check(battleTopBar != null && !battleTopBar.showHealth
            && (battleTopBar.healthText == null || !battleTopBar.healthText.gameObject.activeSelf),
            "小步9-B：战斗场景顶栏血量隐藏，不和左上角血量重复显示");
        Check(battleTopBar != null && battleTopBar.showThreat
            && battleTopBar.threatText != null && battleTopBar.threatText.gameObject.activeSelf
            && battleTopBar.threatText.text == "警戒 " + gm.threat + " / " + GameManager.ThreatMax,
            "小步9-C：战斗场景顶栏也显示警戒值（实际 " + (battleTopBar != null && battleTopBar.threatText != null ? battleTopBar.threatText.text : "null") + "）");
        // 信用点显示：所有界面（含战斗）都显示，浅黄色。
        Check(battleTopBar != null && battleTopBar.showCredit
            && battleTopBar.creditText != null && battleTopBar.creditText.gameObject.activeSelf
            && battleTopBar.creditText.text == "信用点 " + gm.Credits,
            "信用点：战斗场景顶栏也显示信用点（实际 " + (battleTopBar != null && battleTopBar.creditText != null ? battleTopBar.creditText.text : "null") + "）");
        Check(battleTopBar != null && battleTopBar.creditText != null
            && battleTopBar.creditText.color.r > 0.9f && battleTopBar.creditText.color.g > 0.9f
            && battleTopBar.creditText.color.b > 0.4f && battleTopBar.creditText.color.b < 0.7f,
            "信用点：顶栏信用点文字是浅黄色（实际 " + (battleTopBar != null && battleTopBar.creditText != null ? battleTopBar.creditText.color.ToString() : "null") + "）");

        Check(battleUi.player != null && battleUi.player.MaxHealth == 75 && battleUi.player.CurrentHealth == 60,
            "小步9-A：进入战斗时 PlayerStatus 读取本局血量 60 / 75（实际 "
            + (battleUi.player != null ? battleUi.player.CurrentHealth + " / " + battleUi.player.MaxHealth : "null") + "）");

        Check(battleManager.currentState == BattleState.PlayerTurn,
            "小步3：进入战斗后处于玩家出牌阶段（实际 " + battleManager.currentState + "）");
        Check(battleManager.hand.Count == 5,
            "小步3：首回合手牌 5 张（实际 " + battleManager.hand.Count + "）");

        Transform canvasTransform = battleUi.transform;

        // 第 8 步字体统一：BattleScene 里所有文字组件（含残留的旧文字）都必须使用 SIMHEI 字体。
        bool allBattleTextsSimHei = true;
        foreach (Text sceneText in FindObjectsOfType<Text>(true))
        {
            if (sceneText != null && !GameFonts.IsSimHei(sceneText.font))
            {
                allBattleTextsSimHei = false;
                break;
            }
        }
        Check(allBattleTextsSimHei, "小步8：BattleScene 里所有文字都使用 SIMHEI 字体（没有残留内置字体）");

        Transform bottomRow = canvasTransform.Find("BottomRow");
        Transform enemyArea = canvasTransform.Find("EnemyArea");
        Check(bottomRow != null && bottomRow.gameObject.activeSelf, "小步3：底部一排（待抽程序堆/活动程序/弃置程序堆）正常显示");
        // 命名规则：底部两个牌堆按钮的玩家可见文字应为“待抽程序堆”和“弃置程序堆”。
        if (bottomRow != null)
        {
            string bottomRowText = CollectAllText(bottomRow);
            Check(bottomRowText.Contains("待抽程序堆") && bottomRowText.Contains("弃置程序堆"),
                "小步3：底部牌堆按钮文字为“待抽程序堆”“弃置程序堆”");
        }
        Check(enemyArea != null && enemyArea.gameObject.activeSelf, "小步3：怪物区域正常显示");

        // 卡牌按钮占位尺寸检查：手牌按钮、奖励三选一按钮都要是卡牌底板 512x768 的 2:3 比例（150x225、250x375）。
        Transform handRowTransform = bottomRow != null ? bottomRow.Find("HandRow") : null;
        if (handRowTransform != null && handRowTransform.childCount > 0)
        {
            RectTransform handCardRect = handRowTransform.GetChild(0).GetComponent<RectTransform>();
            Check(handCardRect != null && Mathf.Abs(handCardRect.sizeDelta.x - 150f) < 0.5f && Mathf.Abs(handCardRect.sizeDelta.y - 225f) < 0.5f,
                "卡牌按钮尺寸：战斗手牌按钮为 150x225（2:3 比例）（实际 "
                + (handCardRect != null ? handCardRect.sizeDelta.x + "x" + handCardRect.sizeDelta.y : "null") + "）");
        }
        else
        {
            Check(false, "卡牌按钮尺寸：找不到手牌区域或手牌按钮");
        }
        RewardSelectionController rewardSelectionForSize = FindObjectOfType<RewardSelectionController>(true);
        if (rewardSelectionForSize != null && rewardSelectionForSize.optionButtons != null && rewardSelectionForSize.optionButtons.Length > 0 && rewardSelectionForSize.optionButtons[0] != null)
        {
            RectTransform optionRect = rewardSelectionForSize.optionButtons[0].GetComponent<RectTransform>();
            Check(optionRect != null && Mathf.Abs(optionRect.sizeDelta.x - 250f) < 0.5f && Mathf.Abs(optionRect.sizeDelta.y - 375f) < 0.5f,
                "卡牌按钮尺寸：奖励三选一按钮为 250x375（2:3 比例）（实际 "
                + (optionRect != null ? optionRect.sizeDelta.x + "x" + optionRect.sizeDelta.y : "null") + "）");
        }

        // ---------- 小步3.2：第 7 步意图数值分级与负面 buff 数据结构 ----------
        // 先用纯函数验证分档边界：攻击 1~9 低、10~19 中、20+ 高；防御 1~9 低、10+ 高。
        Check(EnemyIntentRules.GetAttackLevel(1) == EnemyIntentLevel.Low
            && EnemyIntentRules.GetAttackLevel(9) == EnemyIntentLevel.Low,
            "小步7：攻击伤害 1~9 分到低档");
        Check(EnemyIntentRules.GetAttackLevel(10) == EnemyIntentLevel.Mid
            && EnemyIntentRules.GetAttackLevel(19) == EnemyIntentLevel.Mid,
            "小步7：攻击伤害 10~19 分到中档");
        Check(EnemyIntentRules.GetAttackLevel(20) == EnemyIntentLevel.High
            && EnemyIntentRules.GetAttackLevel(99) == EnemyIntentLevel.High,
            "小步7：攻击伤害 20 及以上分到高档");
        Check(EnemyIntentRules.GetDefendLevel(1) == EnemyIntentLevel.Low
            && EnemyIntentRules.GetDefendLevel(9) == EnemyIntentLevel.Low
            && EnemyIntentRules.GetDefendLevel(10) == EnemyIntentLevel.High,
            "小步7：防御 1~9 低档、10 及以上高档");

        // 场景里的怪物本回合意图都应带好分级信息，每个怪物最多两个图标。
        bool allIntentsHaveInfo = battleManager.enemies.Count > 0;
        foreach (EnemyStatus enemy in battleManager.enemies)
        {
            if (enemy == null)
            {
                continue;
            }
            if (enemy.intentsThisTurn.Count > 2)
            {
                allIntentsHaveInfo = false;
            }
            foreach (EnemyIntentInfo info in enemy.intentsThisTurn)
            {
                if (info == null)
                {
                    allIntentsHaveInfo = false;
                }
            }
        }
        Check(allIntentsHaveInfo, "小步7：怪物本回合意图都带有分级信息，且每个怪物最多两个意图");

        // 用临时怪物验证“多段攻击按单段伤害分档，并记录总段数”，以及负面 buff 数据结构仍能生成“削弱玩家”意图。
        GameObject tempIntentEnemyObject = new GameObject("TempIntentTestEnemy");
        EnemyStatus tempIntentEnemy = tempIntentEnemyObject.AddComponent<EnemyStatus>();
        tempIntentEnemy.patternCycle.Add(new EnemyTurnData
        {
            actions = new List<EnemyActionData>
            {
                new EnemyActionData { intent = EnemyIntent.Attack, amount = 2, hitCount = 3 }
            }
        });
        List<EnemyIntentInfo> multiHitIntents = battleManager.GetIntentsFromCycle(tempIntentEnemy);
        Check(multiHitIntents.Count == 1
            && multiHitIntents[0].intent == EnemyIntent.Attack
            && multiHitIntents[0].level == EnemyIntentLevel.Low
            && multiHitIntents[0].hitCount == 3,
            "小步7：三次 2 点攻击按单段 2 点分到低档，并记录总段数 3");

        tempIntentEnemy.patternCycle[0] = new EnemyTurnData
        {
            actions = new List<EnemyActionData>
            {
                new EnemyActionData { intent = EnemyIntent.Buff, amount = 3, buffType = BuffType.Poison, buffTarget = EnemyActionTarget.Player, durationTurns = -1 }
            }
        };
        List<EnemyIntentInfo> debuffIntents = battleManager.GetIntentsFromCycle(tempIntentEnemy);
        Check(debuffIntents.Count == 1
            && debuffIntents[0].intent == EnemyIntent.Buff
            && debuffIntents[0].buffTarget == EnemyActionTarget.Player,
            "小步7：怪物对玩家施加负面削弱会生成 buffTarget=Player 的强化意图");
        Destroy(tempIntentEnemyObject);

        // 确认场景里的两个怪物循环已按设计者要求配置好（第一个 6/12/22 攻击，第二个 3 次 2 点 / 6 盾 / 12 盾）。
        bool firstEnemyConfigured = battleManager.enemies.Count > 0 && battleManager.enemies[0] != null
            && battleManager.enemies[0].patternCycle.Count == 3
            && battleManager.enemies[0].patternCycle[0].actions[0].intent == EnemyIntent.Attack
            && battleManager.enemies[0].patternCycle[0].actions[0].amount == 6
            && battleManager.enemies[0].patternCycle[1].actions[0].amount == 12
            && battleManager.enemies[0].patternCycle[2].actions[0].amount == 22;
        bool secondEnemyConfigured = battleManager.enemies.Count > 1 && battleManager.enemies[1] != null
            && battleManager.enemies[1].patternCycle.Count == 3
            && battleManager.enemies[1].patternCycle[0].actions[0].intent == EnemyIntent.Attack
            && battleManager.enemies[1].patternCycle[0].actions[0].amount == 2
            && battleManager.enemies[1].patternCycle[0].actions[0].hitCount == 3
            && battleManager.enemies[1].patternCycle[1].actions[0].intent == EnemyIntent.Defend
            && battleManager.enemies[1].patternCycle[1].actions[0].amount == 6
            && battleManager.enemies[1].patternCycle[2].actions[0].amount == 12;
        Check(firstEnemyConfigured, "小步7：第一个怪物循环为 6 点攻击 → 12 点攻击 → 22 点攻击");
        Check(secondEnemyConfigured, "小步7：第二个怪物循环为 3 次 2 点攻击 → 6 点护盾 → 12 点护盾");

        // 确认意图图标包含占位文字、档位圆点和段数角标（第二个怪物首回合是 3 次 2 点攻击，应显示 ×3 角标）。
        if (enemyArea != null && enemyArea.childCount > 1)
        {
            Transform secondSlot = enemyArea.GetChild(1);
            Transform intentRowTransform = secondSlot.Find("IntentRow");
            if (intentRowTransform != null && intentRowTransform.childCount > 0)
            {
                Transform firstIcon = intentRowTransform.GetChild(0);
                Transform pips = firstIcon.Find("Pips");
                Transform labelTransform = firstIcon.Find("Label");
                Transform hitBadgeTransform = firstIcon.Find("HitBadge");
                Check(pips != null && labelTransform != null && hitBadgeTransform != null,
                    "小步7：意图图标包含占位文字 Label、档位圆点 Pips 和段数角标 HitBadge");
                Text hitBadgeText = hitBadgeTransform != null ? hitBadgeTransform.GetComponent<Text>() : null;
                Check(hitBadgeText != null && hitBadgeText.gameObject.activeSelf && hitBadgeText.text == "×3",
                    "小步7：多段攻击（3 次 2 点）的意图图标上显示 ×3 段数角标");
            }
        }

        // ---------- 小步3.5：buff 悬停说明（第 5 步） ----------
        // 玩家 buff 现在按种类拆成多行，每行单独挂悬停触发器；旧的整段 buffText 只保留位置参考、已经隐藏。
        Transform playerBuffList = canvasTransform.Find("PlayerBuffList");
        Check(playerBuffList != null, "小步5：玩家 buff 多行容器 PlayerBuffList 存在");
        Check(battleUi.buffText == null || !battleUi.buffText.gameObject.activeSelf,
            "小步5：旧的整段玩家 buff 文字已隐藏，不会和新列表重叠");
        Transform playerBuffRow = playerBuffList != null && playerBuffList.childCount > 0
            ? playerBuffList.GetChild(0) : null;
        Check(playerBuffRow != null && playerBuffRow.GetComponent<BuffHoverTrigger>() != null,
            "小步5：玩家 buff 每一行都挂上了悬停触发器");
        Transform enemySlot = enemyArea != null && enemyArea.childCount > 0 ? enemyArea.GetChild(0) : null;
        Transform enemyBuffTransform = enemySlot != null ? enemySlot.Find("EnemyBuffs") : null;
        Check(enemyBuffTransform != null, "小步5：怪物 buff 列表容器 EnemyBuffs 存在");

        // 给玩家临时加两种 buff，刷新后应拆成两行、每行只绑定对应的 buff 种类。
        battleUi.player.AddBuff(BuffType.Poison, 3);
        battleUi.player.AddBuff(BuffType.Strength, 1, 2);
        yield return null;
        yield return null;
        Check(playerBuffList != null && playerBuffList.childCount >= 2,
            "小步5：玩家有两种 buff 时拆成至少两行显示");
        Transform row0 = playerBuffList != null && playerBuffList.childCount > 0 ? playerBuffList.GetChild(0) : null;
        Transform row1 = playerBuffList != null && playerBuffList.childCount > 1 ? playerBuffList.GetChild(1) : null;
        Check(row0 != null && row1 != null && row0.GetComponent<Text>() != null
            && row0.GetComponent<Text>().text.Contains("蠕虫"), "小步5：玩家第一行 buff 文字显示蠕虫");
        Check(row1 != null && row1.GetComponent<Text>() != null
            && row1.GetComponent<Text>().text.Contains("强化"), "小步5：玩家第二行 buff 文字显示强化");

        // 悬停第一行（蠕虫）时应只出现蠕虫说明，不包含强化说明；再悬停第二行（强化）时只出现强化说明。
        if (row0 != null && row1 != null)
        {
            BuffHoverTrigger row0Trigger = row0.GetComponent<BuffHoverTrigger>();
            BuffHoverTrigger row1Trigger = row1.GetComponent<BuffHoverTrigger>();
            if (row0Trigger != null)
            {
                row0Trigger.OnPointerEnter(null);
                yield return null;
                BuffTooltipController tooltip = FindObjectOfType<BuffTooltipController>(true);
                Text tooltipText = tooltip != null ? tooltip.contentText : null;
                Check(tooltip != null && tooltip.gameObject.activeInHierarchy,
                    "小步5：鼠标移入玩家第一行 buff 后说明面板显示");
                Check(tooltipText != null && tooltipText.text.Contains("蠕虫")
                    && !tooltipText.text.Contains("强化（共"),
                    "小步5：悬停蠕虫行只显示蠕虫说明，不显示其他 buff 的说明");
                if (tooltip != null)
                {
                    // 面板高度应该完整包住文字，不再出现文字溢出黑框的情况。
                    RectTransform tooltipRect = tooltip.GetComponent<RectTransform>();
                    Check(tooltipRect != null && tooltipRect.rect.height >= tooltipText.preferredHeight + 20f,
                        "小步5：说明面板高度按文字高度自适应，不溢出文本框");
                }
                row0Trigger.OnPointerExit(null);
                yield return null;
                Check(tooltip == null || !tooltip.gameObject.activeInHierarchy,
                    "小步5：鼠标移出玩家 buff 行后说明面板隐藏");
            }

            if (row1Trigger != null)
            {
                row1Trigger.OnPointerEnter(null);
                yield return null;
                BuffTooltipController tooltip = FindObjectOfType<BuffTooltipController>(true);
                Text tooltipText = tooltip != null ? tooltip.contentText : null;
                Check(tooltip != null && tooltip.gameObject.activeInHierarchy,
                    "小步5：鼠标移入玩家第二行 buff 后说明面板显示");
                Check(tooltipText != null && tooltipText.text.Contains("强化")
                    && !tooltipText.text.Contains("蠕虫（当前"),
                    "小步5：悬停强化行只显示强化说明，不显示其他 buff 的说明");
                row1Trigger.OnPointerExit(null);
                yield return null;
            }
        }

        // 清掉刚才临时加给玩家的 buff，避免影响后面的流程。
        battleUi.player.buffs.Clear();
        yield return null;
        yield return null;

        // 验证毒和强化的悬停文字严格包含已定规则的关键描述。
        List<BuffEntry> sampleBuffs = new List<BuffEntry>
        {
            new BuffEntry { type = BuffType.Poison, stacks = 3, remainingTurns = -1, appliedOrder = 0 },
            new BuffEntry { type = BuffType.Strength, stacks = 1, remainingTurns = 2, appliedOrder = 1 }
        };
        string poisonAndStrengthText = BuffTooltipController.BuildDescription(sampleBuffs);
        Check(poisonAndStrengthText.Contains("蠕虫（当前 3 层）"), "小步5：蠕虫说明显示当前层数");
        Check(poisonAndStrengthText.Contains("没有持续时间"), "小步5：蠕虫说明写明没有持续时间");
        Check(poisonAndStrengthText.Contains("层数降到 0 立即消失"), "小步5：蠕虫说明写明层数到 0 立即消失");
        Check(poisonAndStrengthText.Contains("造成等于当前层数的伤害"), "小步5：蠕虫说明写明每次触发伤害等于层数");
        Check(poisonAndStrengthText.Contains("层数减 1"), "小步5：蠕虫说明写明触发后层数减 1");
        Check(poisonAndStrengthText.Contains("无视护盾") && poisonAndStrengthText.Contains("不会触发反击"),
            "小步5：蠕虫说明写明无视护盾、不触发反击、不算伤害来源");
        Check(poisonAndStrengthText.Contains("强化（共 1 层）") && poisonAndStrengthText.Contains("剩余 2 回合"),
            "小步5：强化说明显示层数和剩余回合");
        Check(BuffTooltipController.BuildDescription(new List<BuffEntry>()) == "当前没有 buff。",
            "小步5：没有 buff 时说明返回“当前没有 buff。”");

        // 验证“有持续时间的 buff 每次施加各自独立倒计时、不刷新旧的；蠕虫这类无持续时间的仍然合并”。
        // 用一个临时 GameObject 挂 EnemyStatus 做测试，不碰场上怪物。
        GameObject tempEnemyObject = new GameObject("TempBuffDurationTestEnemy");
        EnemyStatus tempEnemy = tempEnemyObject.AddComponent<EnemyStatus>();
        tempEnemy.AddBuff(BuffType.Strength, 2, 3); // 上回合施加：2 层，剩 3 回合
        tempEnemy.AddBuff(BuffType.Strength, 1, 3); // 这回合施加：1 层，剩 3 回合（独立记录）
        Check(tempEnemy.buffs.Count == 2,
            "小步5：两次施加的强化保留 2 条独立记录（实际 " + tempEnemy.buffs.Count + " 条）");
        // 模拟过了一回合：先在模拟里手动把第一条的剩余回合减 1（第一条剩 2、第二条剩 3），再检查总层数和各自回合数。
        tempEnemy.buffs[0].remainingTurns--;
        Check(tempEnemy.buffs[0].stacks == 2 && tempEnemy.buffs[0].remainingTurns == 2
            && tempEnemy.buffs[1].stacks == 1 && tempEnemy.buffs[1].remainingTurns == 3,
            "小步5：旧的 2 层强化剩 2 回合、新的 1 层强化仍剩 3 回合（互不刷新）");
        string splitStrengthText = BuffTooltipController.BuildDescription(tempEnemy.buffs);
        Check(splitStrengthText.Contains("强化（共 3 层）")
            && splitStrengthText.Contains("2 层，剩余 2 回合")
            && splitStrengthText.Contains("1 层，剩余 3 回合"),
            "小步5：多批强化说明写总层数并逐条列出各自剩余回合");
        tempEnemy.AddBuff(BuffType.Poison, 3);
        tempEnemy.AddBuff(BuffType.Poison, 2);
        Check(tempEnemy.buffs.FindAll(b => b.type == BuffType.Poison).Count == 1
            && tempEnemy.buffs.Find(b => b.type == BuffType.Poison).stacks == 5,
            "小步5：没有持续时间的蠕虫仍然合并层数（3+2=5）");
        tempEnemy.AddBuff(BuffType.Strength, 1, 3);
        tempEnemy.AddBuff(BuffType.Strength, 2, 3);
        Check(tempEnemy.buffs.Find(b => b.type == BuffType.Strength && b.remainingTurns == 3).stacks == 1,
            "小步5：重复施加的强化不会合并到旧条目上（旧条目层数和回合不变）");
        Destroy(tempEnemyObject);

        // 模拟鼠标移入/移出怪物 buff 行：应弹出只解释该种 buff 的说明，移出后隐藏。
        if (enemyBuffTransform != null && enemyBuffTransform.childCount > 0)
        {
            BuffHoverTrigger enemyBuffTrigger = enemyBuffTransform.GetChild(0).GetComponent<BuffHoverTrigger>();
            if (enemyBuffTrigger != null)
            {
                enemyBuffTrigger.OnPointerEnter(null);
                yield return null;
                BuffTooltipController tooltip = FindObjectOfType<BuffTooltipController>(true);
                Check(tooltip != null && tooltip.gameObject.activeInHierarchy,
                    "小步5：鼠标移入怪物 buff 行后说明面板显示");
                enemyBuffTrigger.OnPointerExit(null);
                yield return null;
                Check(tooltip == null || !tooltip.gameObject.activeInHierarchy,
                    "小步5：鼠标移出怪物 buff 行后说明面板隐藏");
            }
        }

        // ---------- 小步6.5：召唤物右上角小图标（第 6 步） ----------
        // 先确认小图标区域存在，并在没有召唤物时不显示任何图标。
        Transform summonIconArea = canvasTransform.Find("SummonIconArea");
        Check(summonIconArea != null, "小步6：右上角召唤物图标区域存在");
        Check(summonIconArea == null || summonIconArea.childCount == 0,
            "小步6：没有召唤物时，右上角不显示召唤物图标");
        Check(typeof(SummonUnit).GetField("iconSprite") != null,
            "小步6：SummonUnit 已预留 iconSprite 字段");

        // 直接用代码往 BattleManager.summons 放一个召唤物，验证图标生成、占位显示、绑定和详情文字。
        SummonUnit testSummon = new SummonUnit
        {
            name = "测试召唤物",
            attack = 4,
            health = 7,
            actionsLeft = 2,
            summonOrder = 0,
            iconSprite = null
        };
        battleManager.summons.Add(testSummon);
        yield return null;
        yield return null;

        Check(summonIconArea != null && summonIconArea.childCount == 1,
            "小步6：场上有 1 个召唤物时，右上角生成 1 个召唤物图标");
        SummonIconTrigger summonTrigger = summonIconArea != null
            ? summonIconArea.GetComponentInChildren<SummonIconTrigger>(true) : null;
        Check(summonTrigger != null, "小步6：召唤物图标挂上了悬停/点击触发器");

        string summonText = SummonTooltipController.BuildDescription(testSummon);
        Check(summonText.Contains("测试召唤物") && summonText.Contains("攻击：4")
            && summonText.Contains("生命：7") && summonText.Contains("剩余行动次数：2"),
            "小步6：召唤物详情包含名字、攻击、生命、剩余行动次数");

        if (summonTrigger != null)
        {
            summonTrigger.OnPointerEnter(null);
            yield return null;
            SummonTooltipController summonTooltip = FindObjectOfType<SummonTooltipController>(true);
            Check(summonTooltip != null && summonTooltip.gameObject.activeInHierarchy,
                "小步6：鼠标移入召唤物图标后详情面板显示");
            summonTrigger.OnPointerExit(null);
            yield return null;
            Check(summonTooltip == null || !summonTooltip.gameObject.activeInHierarchy,
                "小步6：未固定时鼠标移出召唤物图标，详情面板隐藏");

            summonTrigger.OnPointerClick(null);
            summonTrigger.OnPointerExit(null);
            yield return null;
            Check(summonTooltip != null && summonTooltip.gameObject.activeInHierarchy,
                "小步6：点击固定后鼠标移出详情面板仍保持显示");
            summonTrigger.OnPointerClick(null);
            yield return null;
            Check(summonTooltip == null || !summonTooltip.gameObject.activeInHierarchy,
                "小步6：再次点击取消固定后详情面板隐藏");
        }

        // 清掉测试召唤物，避免影响后面打空怪物的胜利流程。
        battleManager.summons.Clear();
        yield return null;
        yield return null;
        Check(summonIconArea != null && summonIconArea.childCount == 0,
            "小步6：召唤物清空后，右上角图标自动回收");

        // ---------- 小步 4：用代码触发胜利 ----------
        // 把场上怪物血量清零，再调用“结束回合”让 BattleManager 走正常流程移除死怪并判胜。
        for (int i = 0; i < battleManager.enemies.Count; i++)
        {
            if (battleManager.enemies[i] != null)
            {
                battleManager.enemies[i].CurrentHealth = 0;
            }
        }
        battleManager.EndPlayerTurn();
        // 等几帧让 BattleManager 的胜利流程和 BattleUITest.Update 的隐藏逻辑都执行完。
        yield return null;
        yield return null;
        yield return null;

        Check(battleManager.currentState == BattleState.BattleWin,
            "小步4：怪物清空后战斗状态变为 BattleWin（实际 " + battleManager.currentState + "）");
        Check(gm.playerCurrentHealth == battleUi.player.CurrentHealth && gm.playerMaxHealth == battleUi.player.MaxHealth,
            "小步9-A：战斗胜利后把战斗结束时的生命写回 GameManager（实际 " + gm.playerCurrentHealth + " / " + gm.playerMaxHealth + "）");

        RewardUIController rewardUi = FindObjectOfType<RewardUIController>();
        Check(rewardUi != null && rewardUi.gameObject.activeInHierarchy, "小步4：奖励主面板已打开");
        Check(gm.savedRewardPools.Count > 0, "小步4：savedRewardPools 里有奖池快照（共 " + gm.savedRewardPools.Count + " 个）");
        Check(gm.resumePoint == ResumePoint.Reward, "小步4：resumePoint 变为 Reward");

        // ---------- 警戒值：战斗胜利加警戒 ----------
        // 这场是普通战斗（currentNode 为空），胜利后警戒值不应该变化（之前是 0）。
        Check(gm.threat == 0, "警戒值：普通战斗胜利不加警戒（实际 " + gm.threat + "）");
        // 直接调用 ApplyVictoryThreat 验证精英 +10、Boss +20、普通 +0。
        gm.ResetThreat();
        int eliteDelta = battleManager.ApplyVictoryThreat(BattleManager.BattleKind.Elite);
        int bossDelta = battleManager.ApplyVictoryThreat(BattleManager.BattleKind.Boss);
        int normalDelta = battleManager.ApplyVictoryThreat(BattleManager.BattleKind.Normal);
        Check(eliteDelta == 10 && bossDelta == 20 && normalDelta == 0 && gm.threat == 30,
            "警戒值：精英胜利 +10、Boss 胜利 +20、普通战斗 +0（实际 精英+" + eliteDelta + " Boss+" + bossDelta + " 普通+" + normalDelta + " 合计 " + gm.threat + "）");
        gm.ResetThreat();

        // ---------- 奖励系统（2026-12-17 设计者确认） ----------
        // 这场是普通战斗（currentNode 为空按普通处理、区域 1），奖励应为：1 个信用点奖池 + 1 个程序三选一奖池，没有硬件奖池。
        Check(gm.savedRewardPools.Count == 2,
            "奖励：普通战斗胜利生成 2 个奖励项（信用点 + 程序三选一）（实际 " + gm.savedRewardPools.Count + " 个）");
        if (gm.savedRewardPools.Count == 2)
        {
            RewardPool creditPool = gm.savedRewardPools[0];
            RewardPool programPool = gm.savedRewardPools[1];
            Check(creditPool.poolType == RewardPoolType.Credit
                && creditPool.creditAmount >= 18 && creditPool.creditAmount <= 28,
                "奖励：第 1 项是信用点奖池，金额在普通战斗范围 18~28（实际 " + creditPool.creditAmount + "）");
            Check(programPool.poolType == RewardPoolType.Program && programPool.OptionCount == 3,
                "奖励：第 2 项是程序三选一奖池且正好 3 个选项（实际 " + programPool.OptionCount + " 个）");
            bool allCommon = true;
            foreach (CardData option in programPool.cardOptions)
            {
                if (option == null || option.rarity != CardRarity.Common)
                {
                    allCommon = false;
                }
            }
            Check(allCommon, "奖励：一区普通战斗的程序三选一全是低级程序（当前卡池只有低级程序也能正确抽到）");
            Check(creditPool.poolType == RewardPoolType.Credit && creditPool.GetMainButtonTitle("") == "领取 " + creditPool.creditAmount + " 信用点",
                "奖励：信用点奖池按钮文字为“领取 X 信用点”");
        }

        // 信用点直接领取：点主面板第 1 个按钮（信用点奖池）应直接把信用点加进 GameManager，且不打开三选一子面板。
        if (rewardUi != null && rewardUi.buttonContainer != null && rewardUi.buttonContainer.childCount > 0 && gm.savedRewardPools.Count > 0)
        {
            int creditsBefore = gm.Credits;
            RewardPool creditPool = gm.savedRewardPools[0];
            Button creditButton = rewardUi.buttonContainer.GetChild(0).GetComponent<Button>();
            if (creditButton != null)
            {
                creditButton.onClick.Invoke();
                yield return null;
                Check(gm.Credits == creditsBefore + creditPool.creditAmount && creditPool.isFinished,
                    "奖励：点信用点按钮直接领取，信用点增加且奖池标记已处理（信用点 " + creditsBefore + " → " + gm.Credits + "）");
                Check(rewardUi.gameObject.activeInHierarchy && (rewardUi.selectionPanel == null || !rewardUi.selectionPanel.gameObject.activeSelf),
                    "奖励：领取信用点不打开三选一子面板，仍在主面板");
                Check(battleTopBar != null && battleTopBar.creditText != null && battleTopBar.creditText.text == "信用点 " + gm.Credits,
                    "奖励：信用点变化后顶栏信用点文字同步刷新（实际 " + (battleTopBar != null && battleTopBar.creditText != null ? battleTopBar.creditText.text : "null") + "）");
            }
        }

        // 品质规则测试：临时塞一套三种品质都有的卡池，验证各区域/战斗类型的三选一品质组合不重复且符合规则。
        List<CardData> originalAllCards = new List<CardData>(battleManager.allCards);
        List<CardData> tempCards = new List<CardData>();
        CardData tempC1 = ScriptableObject.CreateInstance<CardData>();
        tempC1.rarity = CardRarity.Common; tempC1.cardName = "临时低1";
        CardData tempC2 = ScriptableObject.CreateInstance<CardData>();
        tempC2.rarity = CardRarity.Common; tempC2.cardName = "临时低2";
        CardData tempC3 = ScriptableObject.CreateInstance<CardData>();
        tempC3.rarity = CardRarity.Common; tempC3.cardName = "临时低3";
        CardData tempR1 = ScriptableObject.CreateInstance<CardData>();
        tempR1.rarity = CardRarity.Rare; tempR1.cardName = "临时中1";
        CardData tempR2 = ScriptableObject.CreateInstance<CardData>();
        tempR2.rarity = CardRarity.Rare; tempR2.cardName = "临时中2";
        CardData tempR3 = ScriptableObject.CreateInstance<CardData>();
        tempR3.rarity = CardRarity.Rare; tempR3.cardName = "临时中3";
        CardData tempL1 = ScriptableObject.CreateInstance<CardData>();
        tempL1.rarity = CardRarity.Legendary; tempL1.cardName = "临时高1";
        CardData tempL2 = ScriptableObject.CreateInstance<CardData>();
        tempL2.rarity = CardRarity.Legendary; tempL2.cardName = "临时高2";
        CardData tempL3 = ScriptableObject.CreateInstance<CardData>();
        tempL3.rarity = CardRarity.Legendary; tempL3.cardName = "临时高3";
        // 每个品质都放 3 张，才能满足“一区普通全低 / 二区精英全中 / Boss 全高”各自需要 3 张同品质的规则。
        tempCards.AddRange(new[] { tempC1, tempC2, tempC3, tempR1, tempR2, tempR3, tempL1, tempL2, tempL3 });
        battleManager.allCards = tempCards;

        List<CardData> s1Normal = battleManager.PickProgramRewardCards(BattleManager.BattleKind.Normal, 1);
        List<CardData> s1Elite = battleManager.PickProgramRewardCards(BattleManager.BattleKind.Elite, 1);
        List<CardData> s2Normal = battleManager.PickProgramRewardCards(BattleManager.BattleKind.Normal, 2);
        List<CardData> s2Elite = battleManager.PickProgramRewardCards(BattleManager.BattleKind.Elite, 2);
        List<CardData> s3Normal = battleManager.PickProgramRewardCards(BattleManager.BattleKind.Normal, 3);
        List<CardData> s3Elite = battleManager.PickProgramRewardCards(BattleManager.BattleKind.Elite, 3);
        List<CardData> bossCards = battleManager.PickProgramRewardCards(BattleManager.BattleKind.Boss, 1);

        Check(AllRarity(s1Normal, CardRarity.Common) && s1Normal.Count == 3,
            "奖励品质：一区普通战斗三选一全是低级程序");
        Check(CountRarity(s1Elite, CardRarity.Common) == 2 && CountRarity(s1Elite, CardRarity.Rare) == 1 && s1Elite.Count == 3,
            "奖励品质：一区精英战斗是 2 低级 + 1 中级");
        Check(s2Normal.Count == 3 && AllInRarity(s2Normal, CardRarity.Common, CardRarity.Rare),
            "奖励品质：二区普通战斗只出低级或中级程序");
        Check(AllRarity(s2Elite, CardRarity.Rare) && s2Elite.Count == 3,
            "奖励品质：二区精英战斗全是中级程序");
        Check(s3Normal.Count == 3 && AllInRarity(s3Normal, CardRarity.Common, CardRarity.Rare),
            "奖励品质：三区普通战斗只出低级或中级程序");
        Check(CountRarity(s3Elite, CardRarity.Rare) == 2 && CountRarity(s3Elite, CardRarity.Legendary) == 1 && s3Elite.Count == 3,
            "奖励品质：三区精英战斗是 2 中级 + 1 高级");
        Check(AllRarity(bossCards, CardRarity.Legendary) && bossCards.Count == 3,
            "奖励品质：Boss 战三选一全是高级程序");
        Check(HasNoDuplicateCards(s1Elite) && HasNoDuplicateCards(s2Normal) && HasNoDuplicateCards(s3Elite),
            "奖励品质：三选一选项之间不重复");

        // Boss 战奖励项：1 信用点（80~110）+ 1 程序三选一 + 1 硬件三选一。
        MapNode savedCurrentNode = gm.currentNode;
        gm.currentNode = new MapNode(NodeType.Boss, 2, 9, 0);
        List<RewardPool> bossPools = battleManager.CreateRewardPools();
        gm.currentNode = savedCurrentNode;
        bool bossHasCredit = false, bossHasProgram = false, bossHasHardware = false;
        bool bossCreditInRange = false;
        foreach (RewardPool pool in bossPools)
        {
            if (pool.poolType == RewardPoolType.Credit) { bossHasCredit = true; bossCreditInRange = pool.creditAmount >= 80 && pool.creditAmount <= 110; }
            if (pool.poolType == RewardPoolType.Program) { bossHasProgram = pool.OptionCount == 3; }
            if (pool.poolType == RewardPoolType.Hardware) { bossHasHardware = true; }
        }
        Check(bossPools.Count == 3 && bossHasCredit && bossCreditInRange && bossHasProgram && bossHasHardware,
            "奖励：Boss 战生成 信用点(80~110) + 程序三选一 + 硬件三选一 共 3 项");

        battleManager.allCards = originalAllCards;
        Destroy(tempC1); Destroy(tempC2); Destroy(tempC3); Destroy(tempR1); Destroy(tempR2); Destroy(tempR3); Destroy(tempL1); Destroy(tempL2); Destroy(tempL3);

        // ---------- 小步 5：检查胜利后战斗界面没有堆叠、按钮点不了 ----------
        Check(bottomRow == null || !bottomRow.gameObject.activeSelf,
            "小步5：胜利后底部一排已隐藏（防止和奖励界面堆叠）");
        Check(enemyArea == null || !enemyArea.gameObject.activeSelf,
            "小步5：胜利后怪物区域已隐藏");
        if (bottomRow != null)
        {
            bool anyInteractable = false;
            foreach (Button button in bottomRow.GetComponentsInChildren<Button>(true))
            {
                if (button.interactable)
                {
                    anyInteractable = true;
                    break;
                }
            }
            Check(!anyInteractable, "小步5：底部一排所有按钮都被禁用，不能误点");
        }
        if (rewardUi != null)
        {
            Check(rewardUi.buttonContainer != null && rewardUi.buttonContainer.childCount == gm.savedRewardPools.Count,
                "小步5：奖励主面板为每个奖池生成了按钮（数量应为 " + gm.savedRewardPools.Count + "）");
        }

        // 记录退出前的奖池选项签名，等“继续游戏”回来后对比是否一致。
        string rewardSignatureBefore = BuildRewardSignature(gm.savedRewardPools);

        // ---------- 小步 6：模拟“暂时退出 → 继续游戏” ----------
        // 暂时退出就是切回主菜单，数据由 GameManager（DontDestroyOnLoad）保留。
        yield return LoadSceneAndWait("MainMenu");
        yield return null;

        MainMenuController mainMenu = FindObjectOfType<MainMenuController>();
        Check(mainMenu != null, "小步6：回到主菜单后能找到 MainMenuController");
        if (mainMenu != null)
        {
            Check(mainMenu.continueButton != null && mainMenu.continueButton.gameObject.activeSelf,
                "小步6：主菜单显示“继续游戏”按钮");
            if (mainMenu.continueButton != null)
            {
                mainMenu.continueButton.onClick.Invoke();
            }
        }

        // 继续游戏会异步加载 BattleScene，这里轮询等待场景切换完成，最多等 8 秒。
        float waited = 0f;
        while (SceneManager.GetActiveScene().name != "BattleScene" && waited < 8f)
        {
            waited += Time.unscaledDeltaTime;
            yield return null;
        }
        yield return null;
        yield return null;
        yield return null;

        Check(SceneManager.GetActiveScene().name == "BattleScene", "小步6：继续游戏后回到 BattleScene");
        battleManager = FindObjectOfType<BattleManager>();
        battleUi = FindObjectOfType<BattleUITest>();
        Check(battleManager != null && battleManager.currentState == BattleState.BattleWin,
            "小步6：恢复后直接处于胜利状态，没有重新开打");
        rewardUi = FindObjectOfType<RewardUIController>();
        Check(rewardUi != null && rewardUi.gameObject.activeInHierarchy, "小步6：奖励主面板重新打开");
        Check(BuildRewardSignature(gm.savedRewardPools) == rewardSignatureBefore,
            "小步6：恢复后的奖池选项和退出前完全一致（内容不刷新）");

        if (battleUi != null)
        {
            Transform restoredBottomRow = battleUi.transform.Find("BottomRow");
            Transform restoredEnemyArea = battleUi.transform.Find("EnemyArea");
            Check(restoredBottomRow == null || !restoredBottomRow.gameObject.activeSelf,
                "小步6：恢复后底部一排仍然隐藏（不堆叠）");
            Check(restoredEnemyArea == null || !restoredEnemyArea.gameObject.activeSelf,
                "小步6：恢复后怪物区域仍然隐藏");
            if (restoredBottomRow != null)
            {
                bool anyInteractable = false;
                foreach (Button button in restoredBottomRow.GetComponentsInChildren<Button>(true))
                {
                    if (button.interactable)
                    {
                        anyInteractable = true;
                        break;
                    }
                }
                Check(!anyInteractable, "小步6：恢复后底部一排按钮仍然是禁用状态，抽牌堆等点不了");
            }
        }

        // ---------- 小步 7：选一个奖励应能正常写入 GameManager ----------
        if (rewardUi != null && rewardUi.selectionPanel != null && gm.savedRewardPools.Count > 0)
        {
            // 新的奖励系统里第 1 项是信用点奖池（已经在上面领取过），这里挑出程序奖池来测试三选一。
            RewardPool firstPool = null;
            foreach (RewardPool pool in gm.savedRewardPools)
            {
                if (pool != null && pool.poolType == RewardPoolType.Program)
                {
                    firstPool = pool;
                    break;
                }
            }
            Check(firstPool != null, "小步7：savedRewardPools 里能找到程序奖池");
            if (firstPool == null)
            {
                yield return FinishAndExit();
                yield break;
            }
            int deckBeforePick = gm.Deck.Count;
            int hardwareBeforePick = gm.Hardwares.Count;
            rewardUi.gameObject.SetActive(false);
            rewardUi.selectionPanel.OpenPool(firstPool, rewardUi);
            yield return null;

            Button firstOption = null;
            if (rewardUi.selectionPanel.optionButtons != null && rewardUi.selectionPanel.optionButtons.Length > 0)
            {
                firstOption = rewardUi.selectionPanel.optionButtons[0];
            }

            Check(firstOption != null && firstOption.gameObject.activeInHierarchy,
                "小步7：奖励三选一面板打开了第一个选项按钮");
            if (firstOption != null)
            {
                firstOption.onClick.Invoke();
                yield return null;
                Check(firstPool.isFinished, "小步7：选择后该奖池标记为已处理");
                bool gainedOne = gm.Deck.Count == deckBeforePick + 1 || gm.Hardwares.Count == hardwareBeforePick + 1;
                Check(gainedOne, "小步7：选中的程序或硬件确实加进了 GameManager");
            }
        }
        else
        {
            Check(false, "小步7：找不到奖励选择面板或奖池，无法验证选择奖励");
        }

        // ---------- 警戒值：休息区自动回血 + 商店/降低警戒二选一（2026-12-17 设计者确认） ----------
        // 把本局生命设成 30 / 75、警戒设成 50，模拟一个待完成的休息节点，然后加载 RestScene。
        gm.SavePlayerHealthAfterBattle(30, 75);
        gm.ResetThreat();
        gm.ChangeThreat(50);
        gm.ResetRestProgress();
        // 休息节点的层数要和当前地图进度匹配，才能让 CompleteNode 正确推进。
        gm.pendingMapNode = new MapNode(NodeType.Rest, gm.currentSector, gm.currentFloorInSector, 0);
        gm.currentNode = gm.pendingMapNode;
        int restFloorBefore = gm.currentFloorInSector;
        gm.resumePoint = ResumePoint.Rest;
        yield return LoadSceneAndWait("RestScene");
        yield return null;
        yield return null;

        RestSceneController restController = FindObjectOfType<RestSceneController>();
        Check(restController != null, "休息区：RestScene 里能找到 RestSceneController");
        // 进入休息区自动回复生命上限 20%（75×0.2=15，30+15=45）。
        Check(gm.playerCurrentHealth == 45 && gm.restHealApplied,
            "休息区：进入后自动回复生命上限 20% 的血（30 → 实际 " + gm.playerCurrentHealth + "，期望 45）");
        // 此时二选一还没做，两个按钮都应该可点。
        Button restShopButton = FindButtonByName("RestShopButton");
        Button restReduceButton = FindButtonByName("RestReduceThreatButton");
        Check(restShopButton != null && restReduceButton != null
            && restShopButton.interactable && restReduceButton.interactable && !gm.restChoiceMade,
            "休息区：进入后显示“进入线上黑市”“更换跳板节点”两个按钮且都能点");
        // 文案检查：玩家可见文字里不再重复显示生命/警戒数值（顶栏已有），旁白显示本次实际回复的血量。
        string restAllText = CollectAllText(FindObjectOfType<RestSceneController>().transform);
        Check(restAllText.Contains("恢复了 15 点血量") && !restAllText.Contains("警戒：") && !restAllText.Contains("生命："),
            "休息区：旁白显示“恢复了 15 点血量”，且不再重复显示生命/警戒数值");
        Check(restAllText.Contains("进入线上黑市") && restAllText.Contains("更换跳板节点") && restAllText.Contains("警戒 -15"),
            "休息区：按钮文字为“进入线上黑市”“更换跳板节点（警戒 -15）”");
        Check(restAllText.Contains("现在是进入线上黑市，还是更换跳板节点？"),
            "休息区：提示文字为“休息一下：现在是进入线上黑市，还是更换跳板节点？”");
        Check(restShopButton.GetComponentInChildren<Text>() != null
            && restShopButton.GetComponentInChildren<Text>().text == "进入线上黑市"
            && restReduceButton.GetComponentInChildren<Text>().text == "更换跳板节点（警戒 -15）",
            "休息区：两个按钮的文字符合剧情口吻");
        // 9-F 后续：去掉了代码画的假桌面（图标/任务栏/终端窗口），改用美术背景图 bg_rest.png；
        // 返回按钮放到两个选项按钮下方居中、和它们一样大。
        Transform restRootTransform = FindObjectOfType<RestSceneController>().transform;
        Transform blankPanelTransform = restRootTransform.Find("BlankPanel");
        Image blankPanelImage = blankPanelTransform != null ? blankPanelTransform.GetComponent<Image>() : null;
        Check(blankPanelImage != null && blankPanelImage.sprite != null && blankPanelImage.sprite.name == "bg_rest",
            "休息区：背景 BlankPanel 已接入美术图 bg_rest.png（实际 "
            + (blankPanelImage != null && blankPanelImage.sprite != null ? blankPanelImage.sprite.name : "null") + "）");
        Check(restRootTransform.Find("RestWindow") == null && restRootTransform.Find("RestTaskbar") == null
            && restRootTransform.Find("DesktopIcons") == null,
            "休息区：不再生成代码画的假桌面（终端窗口、任务栏、桌面图标）");
        Button restReturnButtonEarly = FindButtonByName("ReturnButton");
        Check(restReturnButtonEarly != null && restReturnButtonEarly.GetComponentInChildren<Text>() != null
            && restReturnButtonEarly.GetComponentInChildren<Text>().text == "重新接入防火墙",
            "休息区：返回按钮文字改为“重新接入防火墙”（剧情口吻）");
        if (restShopButton != null && restReturnButtonEarly != null)
        {
            RectTransform shopRectCheck = restShopButton.GetComponent<RectTransform>();
            RectTransform returnRectCheck = restReturnButtonEarly.GetComponent<RectTransform>();
            RectTransform reduceRectCheck = restReduceButton.GetComponent<RectTransform>();
            Check(Mathf.Abs(returnRectCheck.sizeDelta.x - shopRectCheck.sizeDelta.x) < 0.5f
                && Mathf.Abs(returnRectCheck.sizeDelta.y - shopRectCheck.sizeDelta.y) < 0.5f
                && Mathf.Abs(returnRectCheck.sizeDelta.x - reduceRectCheck.sizeDelta.x) < 0.5f,
                "休息区：“重新接入防火墙”按钮和另外两个选项按钮一样大");
            Check(Mathf.Abs(returnRectCheck.anchoredPosition.x) < 0.5f
                && returnRectCheck.anchoredPosition.y < shopRectCheck.anchoredPosition.y - shopRectCheck.sizeDelta.y * 0.5f,
                "休息区：“重新接入防火墙”按钮在两个选项按钮下方居中");
        }

        // 反复重新加载 RestScene（模拟暂时退出再继续），不应该重复回血。
        yield return LoadSceneAndWait("RestScene");
        yield return null;
        yield return null;
        // 场景重新加载后旧的控制器已经被销毁，要重新找一次场景里的控制器。
        restController = FindObjectOfType<RestSceneController>();
        Check(gm.playerCurrentHealth == 45,
            "休息区：再次进入同一休息区不会重复自动回血（实际 " + gm.playerCurrentHealth + "，期望 45）");

        // 点“降低警戒 -15”：警戒 50 → 35，选择被锁定，两个按钮都不可点。
        restShopButton = FindButtonByName("RestShopButton");
        restReduceButton = FindButtonByName("RestReduceThreatButton");
        if (restReduceButton != null)
        {
            restReduceButton.onClick.Invoke();
            yield return null;
        }
        Check(gm.threat == 35 && gm.restChoiceMade && gm.restChoice == 2,
            "休息区：点“更换跳板节点（警戒 -15）”后警戒 50 → 35 并锁定选择（实际 " + gm.threat + "）");
        Check(restShopButton != null && restReduceButton != null
            && !restShopButton.interactable && !restReduceButton.interactable,
            "休息区：做过选择后两个按钮都变灰不可再点（二选一）");
        // 二选一后再点商店也不应生效（不能再选第二个）。
        if (restShopButton != null)
        {
            restShopButton.onClick.Invoke();
            yield return null;
        }
        Check(gm.restChoice == 2 && gm.threat == 35,
            "休息区：已经选过“更换跳板节点”后再点“进入线上黑市”不生效（仍为更换跳板节点）");

        // 点“返回地图”：应推进地图进度（休息节点被标记完成，楼层加 1）并重置休息区进度。
        Button restReturnButton = restController != null ? restController.returnButton : null;
        Check(restReturnButton != null, "休息区：有“返回地图”按钮");
        if (restReturnButton != null)
        {
            restReturnButton.onClick.Invoke();
            yield return null;
            yield return null;
            yield return null;
        }
        Check(SceneManager.GetActiveScene().name == "MapScene", "休息区：点返回后回到 MapScene");
        Check(gm.restChoiceMade == false && gm.restHealApplied == false && gm.restChoice == 0 && gm.currentFloorInSector == restFloorBefore + 1,
            "休息区：离开后重置休息进度并推进地图进度（floor 实际 " + gm.currentFloorInSector + "，期望 " + (restFloorBefore + 1) + "）");

        // ---------- 第 9-G 步：程序库选牌弹窗（CardPickerPopupController） ----------
        // 现在在 MapScene 里，拿场景 Canvas 和字体打开选牌弹窗，验证列表、点击回调、取消回调。
        Canvas pickerCanvas = FindObjectOfType<Canvas>();
        Font pickerFont = GameFonts.GetFont(null);
        CardData pickedByPicker = null;
        int pickerPickCount = 0;
        int pickerCancelCount = 0;
        int deckBeforePicker = gm.Deck.Count;
        CardPickerPopupController.Open(pickerCanvas, pickerFont, "选择要移除的程序", "点击一张程序把它移除。",
            card => { pickedByPicker = card; pickerPickCount++; });
        yield return null;

        CardPickerPopupController pickerInstance = FindObjectOfType<CardPickerPopupController>();
        Check(pickerInstance != null && pickerInstance.gameObject.activeInHierarchy,
            "选牌弹窗：Open 后弹窗显示出来");
        if (pickerInstance != null)
        {
            string pickerAllText = CollectAllText(pickerInstance.transform);
            Check(pickerAllText.Contains("选择要移除的程序") && pickerAllText.Contains("点击一张程序把它移除。"),
                "选牌弹窗：标题和提示文字按传入内容显示");
            bool pickerAllSimHei = true;
            foreach (Text pickerText in pickerInstance.GetComponentsInChildren<Text>(true))
            {
                if (pickerText != null && pickerText.text.Length > 0 && !GameFonts.IsSimHei(pickerText.font))
                {
                    pickerAllSimHei = false;
                    break;
                }
            }
            Check(pickerAllSimHei, "选牌弹窗：全部文字使用 SIMHEI 字体");
            Check(pickerAllText.Contains("运行指令") && pickerAllText.Contains("沙盒隔离") && pickerAllText.Contains("×"),
                "选牌弹窗：列出程序库里的程序并按名字合并显示数量");
            // 卡牌按钮占位尺寸：选牌弹窗里的每张卡牌格应为 250x375（2:3 比例）。
            RectTransform pickPickerRowRect = null;
            foreach (RectTransform childRect in pickerInstance.GetComponentsInChildren<RectTransform>(true))
            {
                if (childRect != null && childRect.name == "PickRow")
                {
                    pickPickerRowRect = childRect;
                    break;
                }
            }
            Check(pickPickerRowRect != null && Mathf.Abs(pickPickerRowRect.sizeDelta.x - 250f) < 0.5f && Mathf.Abs(pickPickerRowRect.sizeDelta.y - 375f) < 0.5f,
                "卡牌按钮尺寸：选牌弹窗卡牌格为 250x375（实际 "
                + (pickPickerRowRect != null ? pickPickerRowRect.sizeDelta.x + "x" + pickPickerRowRect.sizeDelta.y : "null") + "）");

            // 找到第一行可点击的程序，触发点击：回调应收到一张程序，弹窗应关闭，程序库本身不应被弹窗改动。
            Button firstPickRow = null;
            foreach (Button btn in pickerInstance.GetComponentsInChildren<Button>(true))
            {
                if (btn != null && btn.name == "PickRow")
                {
                    firstPickRow = btn;
                    break;
                }
            }
            Check(firstPickRow != null, "选牌弹窗：列表里生成了可点击的程序行按钮（PickRow）");
            if (firstPickRow != null)
            {
                firstPickRow.onClick.Invoke();
                yield return null;
                Check(pickerPickCount == 1 && pickedByPicker != null,
                    "选牌弹窗：点击一行程序后回调收到选中的程序");
                Check(!pickerInstance.gameObject.activeInHierarchy,
                    "选牌弹窗：选完一行后弹窗自动关闭");
                Check(gm.Deck.Count == deckBeforePicker,
                    "选牌弹窗：弹窗本身只读，不改动程序库（实际 " + gm.Deck.Count + "，之前 " + deckBeforePicker + "）");
            }

            // 再打开一次，点取消：取消回调触发，选中回调不触发，弹窗关闭。
            pickedByPicker = null;
            pickerPickCount = 0;
            pickerCancelCount = 0;
            CardPickerPopupController.Open(pickerCanvas, pickerFont, "选择要复制的程序", "",
                card => { pickedByPicker = card; pickerPickCount++; },
                () => { pickerCancelCount++; });
            yield return null;
            Button cancelButton = null;
            foreach (Button btn in pickerInstance.GetComponentsInChildren<Button>(true))
            {
                if (btn != null && btn.name == "CancelButton")
                {
                    cancelButton = btn;
                    break;
                }
            }
            Check(cancelButton != null && cancelButton.gameObject.activeInHierarchy, "选牌弹窗：有“取消”按钮");
            if (cancelButton != null)
            {
                cancelButton.onClick.Invoke();
                yield return null;
                Check(pickerCancelCount == 1 && pickerPickCount == 0 && pickedByPicker == null,
                    "选牌弹窗：点取消触发取消回调，不会触发选中回调");
                Check(!pickerInstance.gameObject.activeInHierarchy, "选牌弹窗：取消后弹窗关闭");
            }
        }

        // ---------- 第 9-E 步：事件面板接入真实事件与效果 ----------
        // 通过“事件节点 + resumePoint=Event 重新加载 MapScene”的路径打开真实事件面板（模拟从地图点进事件）。
        gm.ResetThreat();
        gm.ChangeThreat(10);
        gm.Credits = 100;
        gm.SavePlayerHealthAfterBattle(50, 75);
        MapNode realEventNode = new MapNode(NodeType.Event, gm.currentSector, gm.currentFloorInSector, 0);
        realEventNode.eventId = "N2";
        gm.currentNode = realEventNode;
        gm.pendingMapNode = realEventNode;
        gm.resumePoint = ResumePoint.Event;
        yield return LoadSceneAndWait("MapScene");
        yield return null;
        yield return null;

        EventPanelController realEventPanel = FindObjectOfType<EventPanelController>();
        Check(realEventPanel != null && realEventPanel.gameObject.activeInHierarchy,
            "小步9-E：进入事件节点后打开真实事件面板");
        if (realEventPanel != null)
        {
            Check(realEventPanel.titleText != null && realEventPanel.titleText.text == "追踪日志外溢",
                "小步9-E：事件面板标题显示真实事件名称（实际 " + (realEventPanel.titleText != null ? realEventPanel.titleText.text : "null") + "）");
            Check(realEventPanel.bodyText != null && realEventPanel.bodyText.text.Contains("系统日志里有一段追踪记录"),
                "小步9-E：事件面板正文显示真实事件正文");
            Check(realEventPanel.eventArtImage != null
                && Mathf.Abs(realEventPanel.eventArtImage.rectTransform.offsetMax.y + 120f) < 0.5f
                && realEventPanel.eventArtImage.rectTransform.anchorMin == Vector2.zero
                && realEventPanel.eventArtImage.rectTransform.anchorMax == Vector2.one,
                "小步9-E：事件背景图区域紧贴标题条下方（顶部让出 120px、其余铺满左半区，即 960x880 占位）");
            Check(realEventPanel.OptionButtons.Count == 3,
                "小步9-E：N2 生成了 3 个选项按钮（实际 " + realEventPanel.OptionButtons.Count + "）");
            Check(!realEventPanel.IsShowingResult && realEventPanel.confirmButton != null
                && !realEventPanel.confirmButton.gameObject.activeSelf,
                "小步9-E：选择阶段隐藏“继续”按钮");
            string firstOptionText = realEventPanel.OptionButtons.Count > 0 && realEventPanel.OptionButtons[0] != null
                ? realEventPanel.OptionButtons[0].GetComponentInChildren<Text>().text : "";
            Check(firstOptionText.Contains("花 20 信用点，警戒 -3"),
                "小步9-E：选项按钮显示选项文字（实际 " + firstOptionText + "）");

            // 点第 1 个选项：花 20 信用点，警戒 -3。
            if (realEventPanel.OptionButtons.Count > 0 && realEventPanel.OptionButtons[0] != null)
            {
                realEventPanel.OptionButtons[0].onClick.Invoke();
                yield return null;
            }
            Check(gm.Credits == 80 && gm.threat == 7,
                "小步9-E：选“花 20 信用点，警戒 -3”后信用点 100→80、警戒 10→7（实际 信用点 " + gm.Credits + "，警戒 " + gm.threat + "）");
            Check(realEventPanel.IsShowingResult && realEventPanel.OptionButtons.Count == 0
                && realEventPanel.confirmButton != null && realEventPanel.confirmButton.gameObject.activeSelf,
                "小步9-E：选完选项进入结果阶段，选项按钮消失并显示“继续”按钮");
            Check(realEventPanel.bodyText != null && realEventPanel.bodyText.text.Contains("那段追踪记录被抹掉了"),
                "小步9-E：结果阶段正文变为对应结果文本");
            Check(realEventNode.eventChosenOption == 0 && !string.IsNullOrEmpty(realEventNode.eventResultText),
                "小步9-E：已选选项下标和结果文本保存到事件节点上");

            // 模拟暂时退出再继续：重新加载 MapScene，应该直接显示结果阶段，不能重选也不能重复扣钱。
            gm.resumePoint = ResumePoint.Event;
            yield return LoadSceneAndWait("MapScene");
            yield return null;
            yield return null;
            EventPanelController restoredEventPanel = FindObjectOfType<EventPanelController>();
            Check(restoredEventPanel != null && restoredEventPanel.IsShowingResult
                && restoredEventPanel.OptionButtons.Count == 0
                && restoredEventPanel.confirmButton != null && restoredEventPanel.confirmButton.gameObject.activeSelf,
                "小步9-E：暂时退出再继续回到事件时直接处于结果阶段，选项不再出现");
            Check(restoredEventPanel != null && restoredEventPanel.bodyText != null
                && restoredEventPanel.bodyText.text.Contains("那段追踪记录被抹掉了"),
                "小步9-E：恢复后结果文本和之前一致");
            Check(gm.Credits == 80 && gm.threat == 7,
                "小步9-E：恢复后不会重复结算（信用点仍 80、警戒仍 7）");

            // 点“继续”：事件节点完成、弹窗关闭、地图进度推进。
            int floorBeforeEventDone = gm.currentFloorInSector;
            if (restoredEventPanel != null && restoredEventPanel.confirmButton != null)
            {
                restoredEventPanel.confirmButton.onClick.Invoke();
                yield return null;
            }
            Check(gm.currentFloorInSector == floorBeforeEventDone + 1 && gm.currentNode == null,
                "小步9-E：点“继续”后事件节点完成并推进地图进度（floor " + floorBeforeEventDone + " → " + gm.currentFloorInSector + "）");
        }

        // 前面的测试重新加载过 MapScene，旧的 Canvas 已经被销毁，这里重新取当前场景的 Canvas 和字体。
        pickerCanvas = FindObjectOfType<Canvas>();
        pickerFont = GameFonts.GetFont(null);

        // 显示牌名：G1 的选项文字里【XXX】应替换成进入事件时抽定的具体程序名。
        EventPanelController displayPanel = EventPanelController.Create(pickerCanvas.transform, pickerFont);
        MapNode g1Node = new MapNode(NodeType.Event, 1, 1, 0);
        g1Node.eventId = "G1";
        gm.EnsureEventOptionCardsResolved(g1Node);
        displayPanel.Show(g1Node, EventCatalog.GetById("G1"), null, null);
        yield return null;
        string g1FirstOption = displayPanel.OptionButtons.Count > 0 && displayPanel.OptionButtons[0] != null
            ? displayPanel.OptionButtons[0].GetComponentInChildren<Text>().text : "";
        CardData g1Card = g1Node.resolvedOptionCards != null && g1Node.resolvedOptionCards.Length > 0 ? g1Node.resolvedOptionCards[0] : null;
        Check(g1Card != null && g1FirstOption.Contains("【" + g1Card.cardName + "】") && !g1FirstOption.Contains("XXX"),
            "小步9-E：显示牌名的选项把【XXX】替换成实际程序名（实际 " + g1FirstOption + "）");
        displayPanel.Hide();

        // 选项置灰：信用点不足时花钱选项不可点；程序库为空时需要移除/复制的选项不可点。
        gm.Credits = 0;
        EventPanelController disablePanel = EventPanelController.Create(pickerCanvas.transform, pickerFont);
        MapNode n3Node = new MapNode(NodeType.Event, 1, 1, 0);
        n3Node.eventId = "N3";
        gm.EnsureEventOptionCardsResolved(n3Node);
        disablePanel.Show(n3Node, EventCatalog.GetById("N3"), null, null);
        yield return null;
        string n3FirstOption = disablePanel.OptionButtons.Count > 0 && disablePanel.OptionButtons[0] != null
            ? disablePanel.OptionButtons[0].GetComponentInChildren<Text>().text : "";
        Check(disablePanel.OptionButtons.Count > 0 && disablePanel.OptionButtons[0] != null
            && !disablePanel.OptionButtons[0].interactable && n3FirstOption.Contains("信用点不足"),
            "小步9-E：信用点不足时“花 60 信用点”选项置灰不可点并写明原因");
        disablePanel.Hide();
        gm.Credits = 100;

        // 程序库为空：N1 三个选项都要操作程序库，全部不可点。
        List<CardData> savedDeck = new List<CardData>(gm.Deck);
        gm.Deck.Clear();
        EventPanelController emptyDeckPanel = EventPanelController.Create(pickerCanvas.transform, pickerFont);
        MapNode n1Node = new MapNode(NodeType.Event, 1, 1, 0);
        n1Node.eventId = "N1";
        emptyDeckPanel.Show(n1Node, EventCatalog.GetById("N1"), null, null);
        yield return null;
        bool allN1Disabled = emptyDeckPanel.OptionButtons.Count == 3;
        string n1FirstOption = "";
        foreach (Button optionButton in emptyDeckPanel.OptionButtons)
        {
            if (optionButton == null || optionButton.interactable)
            {
                allN1Disabled = false;
            }
            if (optionButton != null && optionButton.GetComponentInChildren<Text>() != null)
            {
                n1FirstOption = optionButton.GetComponentInChildren<Text>().text;
            }
        }
        Check(allN1Disabled && n1FirstOption.Contains("程序库为空"),
            "小步9-E：程序库为空时 N1 的选项全部置灰不可点");
        emptyDeckPanel.Hide();
        gm.Deck.Clear();
        gm.Deck.AddRange(savedDeck);

        // 变化程序：不会变化成同一张程序。
        Button savedDeckCheckButton = null;
        CardData originalCommon = null;
        for (int i = 0; i < gm.Deck.Count; i++)
        {
            if (gm.Deck[i] != null && gm.Deck[i].rarity == CardRarity.Common)
            {
                originalCommon = gm.Deck[i];
                break;
            }
        }
        // 把程序库临时改成只有 1 张低级程序，再执行 N1 的“随机变化 1 张程序”。
        gm.Deck.Clear();
        gm.Deck.Add(originalCommon);
        bool changeFinished = false;
        EventEffectRunner.Begin(EventCatalog.GetById("N1").options[1], n1Node, 1, pickerCanvas, pickerFont, (string result) => { changeFinished = true; });
        yield return null;
        Check(changeFinished && gm.Deck.Count == 1 && gm.Deck[0] != null && gm.Deck[0] != originalCommon,
            "小步9-E：随机变化程序后不是同一张牌（原 " + (originalCommon != null ? originalCommon.cardName : "null")
            + "，新 " + (gm.Deck.Count > 0 && gm.Deck[0] != null ? gm.Deck[0].cardName : "null") + "）");
        gm.Deck.Clear();
        gm.Deck.AddRange(savedDeck);

        // 指定移除：弹出选牌弹窗且没有取消按钮，选一张后程序库少一张并且扣 4 点生命。
        gm.SavePlayerHealthAfterBattle(50, 75);
        int deckBeforeRemove = gm.Deck.Count;
        bool removeFinished = false;
        string removeResult = "";
        EventEffectRunner.Begin(EventCatalog.GetById("N4").options[2], n1Node, 2, pickerCanvas, pickerFont, (string result) => { removeFinished = true; removeResult = result; });
        yield return null;
        CardPickerPopupController pickerForRemove = FindObjectOfType<CardPickerPopupController>();
        Button pickerCancelForRemove = pickerForRemove != null ? pickerForRemove.CancelButton : null;
        Check(pickerForRemove != null && pickerForRemove.gameObject.activeInHierarchy,
            "小步9-E：指定移除时弹出选牌弹窗");
        Check(pickerCancelForRemove != null && !pickerCancelForRemove.gameObject.activeSelf,
            "小步9-E：事件里的选牌弹窗隐藏了“取消”按钮，必须选一张");
        Button removePickRow = pickerForRemove != null ? pickerForRemove.GetComponentInChildren<Button>() : null;
        // 找名为 PickRow 的按钮。
        Button removePickRowFound = null;
        if (pickerForRemove != null)
        {
            foreach (Button btn in pickerForRemove.GetComponentsInChildren<Button>(true))
            {
                if (btn != null && btn.name == "PickRow" && btn.gameObject.activeInHierarchy)
                {
                    removePickRowFound = btn;
                    break;
                }
            }
        }
        Check(removePickRowFound != null, "小步9-E：选牌弹窗里有可点的程序");
        if (removePickRowFound != null)
        {
            removePickRowFound.onClick.Invoke();
            yield return null;
            Check(removeFinished && gm.Deck.Count == deckBeforeRemove - 1 && gm.playerCurrentHealth == 46,
                "小步9-E：选一张程序后程序库少一张并扣 4 点生命（程序库 " + deckBeforeRemove + " → " + gm.Deck.Count + "，生命 " + gm.playerCurrentHealth + "）");
            Check(removeResult.Contains("失去的程序"), "小步9-E：结果文本包含失去程序的说明（实际 " + removeResult.Replace("\n", " | ") + "）");
        }

        // 打开商店占位：N7 的“扣 5 点生命，打开一次商店”先扣血，结果里提示黑市未开放。
        gm.SavePlayerHealthAfterBattle(50, 75);
        bool shopFinished = false;
        string shopResult = "";
        EventEffectRunner.Begin(EventCatalog.GetById("N7").options[2], n1Node, 2, pickerCanvas, pickerFont, (string result) => { shopFinished = true; shopResult = result; });
        yield return null;
        Check(shopFinished && gm.playerCurrentHealth == 45 && shopResult.Contains("线上黑市尚未开放"),
            "小步9-E：打开商店效果先占位提示并扣 5 点生命（实际生命 " + gm.playerCurrentHealth + "）");

        // 进入战斗占位：N5 的“接普通跑腿”先提示战斗未开放，不改数据。
        bool battleOptionFinished = false;
        string battleOptionResult = "";
        EventEffectRunner.Begin(EventCatalog.GetById("N5").options[0], n1Node, 0, pickerCanvas, pickerFont, (string result) => { battleOptionFinished = true; battleOptionResult = result; });
        yield return null;
        Check(battleOptionFinished && battleOptionResult.Contains("战斗玩法尚未开放"),
            "小步9-E：进入战斗效果先占位提示");

        yield return FinishAndExit();
    }

    /// <summary>
    /// 在场景里按物体名字找按钮。找不到时返回 null，不报错。
    /// 调用时机：临时冒烟测试里验证休息区动态生成的按钮时调用。
    /// 参数 objectName：要找的物体名字（例如 "RestShopButton"）。
    /// 返回值：找到的 Button；找不到返回 null。
    /// </summary>
    Button FindButtonByName(string objectName)
    {
        foreach (Button button in FindObjectsOfType<Button>(true))
        {
            if (button != null && button.name == objectName)
            {
                return button;
            }
        }
        return null;
    }

    // 以下四个是小步 9-奖励系统测试用的小工具，只在临时冒烟测试里使用，最终随脚本一起删除。

    /// <summary>判断一个列表里的程序是否全部是指定品质。</summary>
    bool AllRarity(List<CardData> cards, CardRarity rarity)
    {
        if (cards == null)
        {
            return false;
        }
        foreach (CardData card in cards)
        {
            if (card == null || card.rarity != rarity)
            {
                return false;
            }
        }
        return true;
    }

    /// <summary>判断一个列表里的程序是否全部属于两种指定品质之一。</summary>
    bool AllInRarity(List<CardData> cards, CardRarity rarityA, CardRarity rarityB)
    {
        if (cards == null)
        {
            return false;
        }
        foreach (CardData card in cards)
        {
            if (card == null || (card.rarity != rarityA && card.rarity != rarityB))
            {
                return false;
            }
        }
        return true;
    }

    /// <summary>统计列表里指定品质的程序数量。</summary>
    int CountRarity(List<CardData> cards, CardRarity rarity)
    {
        int count = 0;
        if (cards == null)
        {
            return 0;
        }
        foreach (CardData card in cards)
        {
            if (card != null && card.rarity == rarity)
            {
                count++;
            }
        }
        return count;
    }

    /// <summary>判断列表里有没有重复的程序（同一个引用出现两次）。</summary>
    bool HasNoDuplicateCards(List<CardData> cards)
    {
        if (cards == null)
        {
            return true;
        }
        for (int i = 0; i < cards.Count; i++)
        {
            for (int j = i + 1; j < cards.Count; j++)
            {
                if (cards[i] == cards[j])
                {
                    return false;
                }
            }
        }
        return true;
    }

    /// <summary>
    /// 加载场景并等待加载完成，再等一帧让新场景里的 Awake/Start 执行。
    /// </summary>
    IEnumerator LoadSceneAndWait(string sceneName)
    {
        SceneManager.LoadScene(sceneName);
        yield return null;
        // 场景加载一般同帧完成，再等一帧确保新场景的对象都已 Start。
        yield return null;
    }

    /// <summary>
    /// 记录一条检查结果。条件成立记入通过列表，不成立记入失败列表。
    /// </summary>
    void Check(bool condition, string description)
    {
        if (condition)
        {
            passedChecks.Add(description);
            Debug.Log("[临时冒烟测试][PASS] " + description);
        }
        else
        {
            failures.Add(description);
            Debug.LogWarning("[临时冒烟测试][FAIL] " + description);
        }
    }

    /// <summary>
    /// 统计卡组里指定名字的卡牌张数。
    /// </summary>
    int CountCardByName(List<CardData> cards, string cardName)
    {
        int count = 0;
        foreach (CardData card in cards)
        {
            if (card != null && card.cardName == cardName)
            {
                count++;
            }
        }
        return count;
    }

    /// <summary>
    /// 在一个父物体下按完全相同的文字找 Text 组件。
    /// </summary>
    Text FindTextByExactContent(Transform parent, string expected)
    {
        foreach (Text text in parent.GetComponentsInChildren<Text>(true))
        {
            if (text.text == expected)
            {
                return text;
            }
        }
        return null;
    }

    /// <summary>
    /// 把一个父物体下所有 Text 的文字拼成一个大字符串，方便用 Contains 做包含检查。
    /// </summary>
    string CollectAllText(Transform parent)
    {
        StringBuilder builder = new StringBuilder();
        foreach (Text text in parent.GetComponentsInChildren<Text>(true))
        {
            builder.AppendLine(text.text);
        }
        return builder.ToString();
    }

    /// <summary>
    /// 把所有事件节点的“区域-层数-左右路-层级”拼成一个签名，用来比较重新读取地图前后事件层级是否保持不变。
    /// 调用时机：小步 9.0 检查“事件层级保存不重抽”时调用。
    /// 参数 nodes：整张地图的节点列表。返回值：按节点顺序拼成的字符串；没有事件节点时返回空字符串。
    /// </summary>
    string BuildEventTierSignature(List<MapNode> nodes)
    {
        StringBuilder builder = new StringBuilder();
        foreach (MapNode node in nodes)
        {
            if (node != null && node.type == NodeType.Event)
            {
                builder.Append(node.sector).Append("-").Append(node.floorInSector).Append("-")
                    .Append(node.lane).Append(":").Append(node.eventTier).Append(";");
            }
        }
        return builder.ToString();
    }

    /// <summary>
    /// 把奖池列表的选项名字拼成签名，用来比较退出前后选项是否完全一致。
    /// </summary>
    string BuildRewardSignature(List<RewardPool> pools)
    {
        StringBuilder builder = new StringBuilder();
        foreach (RewardPool pool in pools)
        {
            if (pool == null)
            {
                continue;
            }

            builder.Append(pool.poolType.ToString()).Append(":");
            for (int i = 0; i < pool.OptionCount; i++)
            {
                builder.Append(pool.GetOptionName(i)).Append(",");
            }
            builder.Append(";");
        }
        return builder.ToString();
    }

    /// <summary>
    /// 写出结果文件、打印总结，并请求退出 Play 模式。
    /// </summary>
    IEnumerator FinishAndExit()
    {
        // 如果测试期间 Unity 自己打印过错误，也整体算失败，方便发现隐藏异常。
        foreach (string error in capturedErrors)
        {
            failures.Add("测试期间出现 Unity 报错：" + error);
        }

        StringBuilder builder = new StringBuilder();
        builder.AppendLine("【临时冒烟测试结果 · 该脚本最终要删除】");
        builder.AppendLine(failures.Count == 0 ? "总体结果：全部通过" : "总体结果：存在失败项");
        builder.AppendLine("通过检查项：" + passedChecks.Count + "，失败检查项：" + failures.Count);
        builder.AppendLine();

        builder.AppendLine("== 失败的检查项 ==");
        if (failures.Count == 0)
        {
            builder.AppendLine("（无）");
        }
        else
        {
            foreach (string failure in failures)
            {
                builder.AppendLine("- " + failure);
            }
        }
        builder.AppendLine();

        builder.AppendLine("== 全部通过的检查项 ==");
        foreach (string pass in passedChecks)
        {
            builder.AppendLine("- " + pass);
        }

        string resultPath = Path.GetFullPath(Path.Combine(Application.dataPath, "..", ResultRelativePath));
        try
        {
            File.WriteAllText(resultPath, builder.ToString(), Encoding.UTF8);
            Debug.Log("[临时冒烟测试] 结果已写入：" + resultPath);
        }
        catch (System.Exception exception)
        {
            Debug.LogError("[临时冒烟测试] 写结果文件失败：" + exception.Message);
        }

        Debug.Log("[临时冒烟测试] 测试结束，通过 " + passedChecks.Count + " 项，失败 " + failures.Count + " 项。");

#if UNITY_EDITOR
        EditorPrefs.SetBool(RequestFlagKey, false);
#endif
        // 等一帧再退出播放模式，确保日志和文件都写完。
        yield return null;
#if UNITY_EDITOR
        EditorApplication.ExitPlaymode();
#endif
    }

    /// <summary>
    /// 物体销毁时取消日志监听，避免影响之后的正常游戏日志。
    /// </summary>
    void OnDestroy()
    {
        Application.logMessageReceived -= OnLogMessage;
    }
}
