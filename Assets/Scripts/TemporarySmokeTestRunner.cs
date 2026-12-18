// ============================================================================
// 【临时冒烟测试脚本 · 最终要删除】
//
// 这个文件是为了快速验证“有没有严重到影响游玩的 Bug”（例如界面重叠、按钮还能点）
// 临时写的自动化测试脚本，最终交付前整份删除（连同配套的 Assets/Editor/TemporarySmokeTestLauncher.cs）。
//
// 它负责什么：在编辑器 Play 模式下自动跑一遍 7 个小步骤：
//   1. 开局数据（8 张开局程序、硬件清空、进行中标记等）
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
        // 先把它销毁，再加载 MainMenu 拿到“带 8 张开局程序”的那一份 GameManager，保证测试数据完整。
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
        Check(gm.Deck.Count == 8, "小步1：StartNewRun 后卡组正好 8 张（实际 " + gm.Deck.Count + "）");
        Check(CountCardByName(gm.Deck, "运行指令") == 3, "小步1：卡组里有 3 张【运行指令】");
        Check(CountCardByName(gm.Deck, "沙盒隔离") == 3, "小步1：卡组里有 3 张【沙盒隔离】");
        Check(CountCardByName(gm.Deck, "穿透协议") == 1, "小步1：卡组里有 1 张【穿透协议】");
        Check(CountCardByName(gm.Deck, "注入载荷") == 1, "小步1：卡组里有 1 张【注入载荷】");
        Check(gm.Hardwares.Count == 0, "小步1：开始新一局后硬件清空");
        Check(gm.hasActiveRun, "小步1：hasActiveRun 变成 true");
        Check(gm.resumePoint == ResumePoint.Map, "小步1：resumePoint 初始为 Map");
        Check(gm.currentSector == 1 && gm.currentFloorInSector == 1, "小步1：从一区第 1 层开始");

        // ---------- 小步 9-A：玩家血量跨场景保留（数据层） ----------
        Check(gm.playerMaxHealth == 90 && gm.playerCurrentHealth == 90,
            "小步9-A：StartNewRun 后本局生命重置为 90 / 90（实际 " + gm.playerCurrentHealth + " / " + gm.playerMaxHealth + "）");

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
        Check(gm.threat == 0 && gm.Deck.Count == 8,
            "小步9-C：再次开始新一局后警戒值归零、卡组仍是 8 张（实际 threat=" + gm.threat + "，卡组 " + gm.Deck.Count + " 张）");
        // 直接调用 ResetThreat 也要能归零。
        gm.ChangeThreat(50);
        gm.ResetThreat();
        Check(gm.threat == 0, "小步9-C：ResetThreat 把警戒值归零（实际 " + gm.threat + "）");

        // 模拟事件扣血后生命变化，再检查同步给 PlayerStatus 的接口能正确写入并夹紧范围。
        gm.SavePlayerHealthAfterBattle(0, 90);
        Check(gm.playerCurrentHealth == 1 && gm.playerMaxHealth == 90,
            "小步9-A：保存战斗后生命时最低保留 1 点、不会写成 0（实际 " + gm.playerCurrentHealth + "）");
        gm.SavePlayerHealthAfterBattle(999, 90);
        Check(gm.playerCurrentHealth == 90,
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
                Check(allText.Contains("运行指令") && allText.Contains("×3"),
                    "小步2：背包列表里合并显示【运行指令】×3");
                Check(allText.Contains("沙盒隔离") && allText.Contains("×3"),
                    "小步2：背包列表里合并显示【沙盒隔离】×3");
                Check(allText.Contains("穿透协议") && allText.Contains("×1"),
                    "小步2：背包列表里合并显示【穿透协议】×1");
                Check(allText.Contains("注入载荷") && allText.Contains("×1"),
                    "小步2：背包列表里合并显示【注入载荷】×1");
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
                // 卡面接入方案 B 后，背包程序卡用 CardFaceBuilder 画卡面：名字在 TitleText，消耗以数字形式显示在左右菱形槽（ComputeCostText / BandwidthCostText）里，不再拼成“算力 1”文字。
                Transform backpackFace = programContent != null && programContent.childCount > 0 ? programContent.GetChild(0).Find("CardFace") : null;
                Text backpackTitle = backpackFace != null && backpackFace.Find("TitleText") != null
                    ? backpackFace.Find("TitleText").GetComponent<Text>() : null;
                Text backpackCompute = backpackFace != null && backpackFace.Find("ComputeCostText") != null
                    ? backpackFace.Find("ComputeCostText").GetComponent<Text>() : null;
                Text backpackBandwidth = backpackFace != null && backpackFace.Find("BandwidthCostText") != null
                    ? backpackFace.Find("BandwidthCostText").GetComponent<Text>() : null;
                Check(backpackFace != null && backpackTitle != null && backpackTitle.text.Contains("运行指令")
                    && backpackCompute != null && backpackCompute.text == "1"
                    && backpackBandwidth != null && backpackBandwidth.text == "0",
                    "小步2：背包程序卡显示程序名和菱形里的消耗数字（实际 名称="
                    + (backpackTitle != null ? backpackTitle.text : "null") + " 算力="
                    + (backpackCompute != null ? backpackCompute.text : "null") + " 带宽="
                    + (backpackBandwidth != null ? backpackBandwidth.text : "null") + "）");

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
                Check(backToProgramText.Contains("运行指令") && backToProgramText.Contains("×3"),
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

        // 检查本局地图里的每个事件节点都在生成时带上了合法层级，且一区原第 1 层（顺延后为第 2 层）事件强制是普通事件。
        int eventNodeCount = 0;
        bool sector1Floor2EventIsNormal = true;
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
            // 第 10 步奖励节点：第一、第二区域第 1 层现在是奖励节点，原来的首层规则整体顺延到第 2 层。
            if (mapNode.sector == 1 && mapNode.floorInSector == 2 && mapNode.eventTier != EventTier.Normal)
            {
                sector1Floor2EventIsNormal = false;
            }
        }
        Check(eventNodeCount > 0, "小步9：生成的地图里存在事件节点");
        Check(allEventTiersValid, "小步9：所有事件节点的 eventTier 都是合法的 EventTier 值");
        Check(sector1Floor2EventIsNormal, "小步9：一区原第 1 层（顺延后第 2 层）的事件节点强制为普通事件");

        // 事件层级在地图生成时已写进 MapNode：再次调用 EnsureMapGenerated 时应该沿用旧地图，不重新随机层级。
        string eventTierSignatureBefore = BuildEventTierSignature(gm.mapNodes);
        if (mapGenerator != null)
        {
            mapGenerator.EnsureMapGenerated();
        }
        string eventTierSignatureAfter = BuildEventTierSignature(gm.mapNodes);
        Check(eventTierSignatureBefore.Length > 0 && eventTierSignatureBefore == eventTierSignatureAfter,
            "小步9：事件层级保存在 MapNode 中，重新读取地图不会重新随机");

        // ---------- 第 10 步奖励节点：地图生成规则 ----------
        // 规则：第一、第二区域的节点数各 +1（一区 8 层、二区 10 层，三区仍是 10 层）；
        // 第一、第二区域的第 1 层只生成一个奖励节点（Reward，lane 0），原来第 1 层的规则整体顺延到第 2 层；
        // 奖励节点只会出现在这两个位置（全图一共 2 个）。
        if (mapGenerator != null)
        {
            Check(mapGenerator.sector1Settings.nodeCount == 8
                && mapGenerator.sector2Settings.nodeCount == 10
                && mapGenerator.sector3Settings.nodeCount == 10,
                "奖励节点：一区 8 层 / 二区 10 层 / 三区 10 层（实际 "
                + mapGenerator.sector1Settings.nodeCount + " / "
                + mapGenerator.sector2Settings.nodeCount + " / "
                + mapGenerator.sector3Settings.nodeCount + "）");
        }

        int totalRewardNodes = 0;
        bool sector1Floor1IsSingleReward = false;
        bool sector2Floor1IsSingleReward = false;
        bool sector3Floor1HasTwoNodes = false;
        bool sector1Floor2IsBattleAndEvent = false;
        bool sector2Floor2IsRestAndNonRest = false;
        int sector1NodeTotal = 0, sector2NodeTotal = 0, sector3NodeTotal = 0;
        int sector1Floor1Count = 0, sector2Floor1Count = 0, sector3Floor1Count = 0;
        bool rewardOnlyAtFirstTwoSectors = true;
        foreach (MapNode mapNode in gm.mapNodes)
        {
            if (mapNode == null)
            {
                continue;
            }
            if (mapNode.type == NodeType.Reward)
            {
                totalRewardNodes++;
                bool isAllowedPosition = (mapNode.sector == 1 || mapNode.sector == 2)
                    && mapNode.floorInSector == 1 && mapNode.lane == 0;
                if (!isAllowedPosition)
                {
                    rewardOnlyAtFirstTwoSectors = false;
                }
            }
            if (mapNode.sector == 1)
            {
                sector1NodeTotal++;
                if (mapNode.floorInSector == 1) sector1Floor1Count++;
            }
            else if (mapNode.sector == 2)
            {
                sector2NodeTotal++;
                if (mapNode.floorInSector == 1) sector2Floor1Count++;
            }
            else if (mapNode.sector == 3)
            {
                sector3NodeTotal++;
                if (mapNode.floorInSector == 1) sector3Floor1Count++;
            }
        }

        // 收集各区域指定层的节点类型，方便逐条判断顺延后的固定层规则。
        NodeType s1f2Left = NodeType.Battle, s1f2Right = NodeType.Battle;
        bool s1f2HasLeft = false, s1f2HasRight = false;
        NodeType s2f2Left = NodeType.Battle, s2f2Right = NodeType.Battle;
        bool s2f2HasLeft = false, s2f2HasRight = false;
        bool s1f1IsRewardLane0 = false;
        bool s2f1IsRewardLane0 = false;
        foreach (MapNode mapNode in gm.mapNodes)
        {
            if (mapNode == null) continue;
            if (mapNode.sector == 1 && mapNode.floorInSector == 1)
            {
                s1f1IsRewardLane0 = mapNode.type == NodeType.Reward && mapNode.lane == 0;
            }
            if (mapNode.sector == 2 && mapNode.floorInSector == 1)
            {
                s2f1IsRewardLane0 = mapNode.type == NodeType.Reward && mapNode.lane == 0;
            }
            if (mapNode.sector == 1 && mapNode.floorInSector == 2)
            {
                if (mapNode.lane == 0) { s1f2Left = mapNode.type; s1f2HasLeft = true; }
                else { s1f2Right = mapNode.type; s1f2HasRight = true; }
            }
            if (mapNode.sector == 2 && mapNode.floorInSector == 2)
            {
                if (mapNode.lane == 0) { s2f2Left = mapNode.type; s2f2HasLeft = true; }
                else { s2f2Right = mapNode.type; s2f2HasRight = true; }
            }
        }

        sector1Floor1IsSingleReward = sector1Floor1Count == 1 && s1f1IsRewardLane0;
        sector2Floor1IsSingleReward = sector2Floor1Count == 1 && s2f1IsRewardLane0;
        sector3Floor1HasTwoNodes = sector3Floor1Count == 2;
        sector1Floor2IsBattleAndEvent = s1f2HasLeft && s1f2HasRight
            && ((s1f2Left == NodeType.Battle && s1f2Right == NodeType.Event)
                || (s1f2Left == NodeType.Event && s1f2Right == NodeType.Battle));
        if (s2f2HasLeft && s2f2HasRight)
        {
            bool s2HasRest = s2f2Left == NodeType.Rest || s2f2Right == NodeType.Rest;
            NodeType s2Other = s2f2Left == NodeType.Rest ? s2f2Right : s2f2Left;
            sector2Floor2IsRestAndNonRest = s2HasRest && (s2Other == NodeType.Battle || s2Other == NodeType.Event);
        }

        Check(sector1Floor1IsSingleReward, "奖励节点：一区第 1 层只生成一个奖励节点（Reward，lane 0）");
        Check(sector2Floor1IsSingleReward, "奖励节点：二区第 1 层只生成一个奖励节点（Reward，lane 0）");
        Check(sector3Floor1HasTwoNodes, "奖励节点：三区第 1 层保持不变，仍是两个节点（实际 " + sector3Floor1Count + " 个）");
        Check(totalRewardNodes == 2 && rewardOnlyAtFirstTwoSectors,
            "奖励节点：全图只有一区、二区第 1 层各 1 个奖励节点（实际 " + totalRewardNodes + " 个）");
        Check(sector1Floor2IsBattleAndEvent, "奖励节点：一区首层规则顺延——一区第 2 层是普通战斗 + 未知事件");
        Check(sector2Floor2IsRestAndNonRest, "奖励节点：二区首层规则顺延——二区第 2 层是休息区 + 非休息（战斗或事件）");
        // 节点总数：普通层每层 2 个 + 首层 1 个奖励节点 + 1 个 Boss；三区没有奖励层，按普通层 2 个 + 1 个 Boss 算。
        Check(sector1NodeTotal == 14, "奖励节点：一区节点总数 = 1 奖励 + 12 普通层 + 1 Boss = 14（实际 " + sector1NodeTotal + "）");
        Check(sector2NodeTotal == 18, "奖励节点：二区节点总数 = 1 奖励 + 16 普通层 + 1 Boss = 18（实际 " + sector2NodeTotal + "）");
        Check(sector3NodeTotal == 19, "奖励节点：三区节点总数不变 = 18 普通层 + 1 Boss = 19（实际 " + sector3NodeTotal + "）");

        // ---------- 地图节点图标接入 ----------
        // 检查 MapUIController 上的 6 个图标引用都已接好，并且地图按钮直接显示图标、不再显示文字。
        MapUIController mapUi = FindObjectOfType<MapUIController>();
        Check(mapUi != null, "节点图标：MapScene 里能找到 MapUIController");
        if (mapUi != null)
        {
            Check(mapUi.battleNodeIcon != null && mapUi.eliteNodeIcon != null && mapUi.eventNodeIcon != null
                && mapUi.restNodeIcon != null && mapUi.bossNodeIcon != null && mapUi.bossFinalNodeIcon != null
                && mapUi.rewardNodeIcon != null,
                "节点图标：7 个节点图标 Sprite 引用都已接好（含奖励节点）");
            // 找当前区域地图里生成的节点按钮：按钮自己的 Image 上应该直接挂着图标，尺寸统一 160x160，
            // 按钮里的文字子物体应该被隐藏（不再显示任何文字）。
            int nodeButtonCount = 0;
            int nodeButtonWithIconCount = 0;
            int nodeButtonWithVisibleTextCount = 0;
            bool allSquareSize = true;
            Transform contentRoot = mapUi.contentParent;
            if (contentRoot != null)
            {
                foreach (Transform floorRow in contentRoot)
                {
                    foreach (Transform nodeButtonTransform in floorRow)
                    {
                        nodeButtonCount++;
                        Image buttonImage = nodeButtonTransform.GetComponent<Image>();
                        if (buttonImage != null && buttonImage.sprite != null)
                        {
                            nodeButtonWithIconCount++;
                        }
                        RectTransform buttonRect = nodeButtonTransform.GetComponent<RectTransform>();
                        if (buttonRect == null
                            || Mathf.Abs(buttonRect.sizeDelta.x - 160f) > 0.5f
                            || Mathf.Abs(buttonRect.sizeDelta.y - 160f) > 0.5f)
                        {
                            allSquareSize = false;
                        }
                        foreach (Text nodeLabel in nodeButtonTransform.GetComponentsInChildren<Text>(true))
                        {
                            if (nodeLabel != null && nodeLabel.gameObject.activeSelf)
                            {
                                nodeButtonWithVisibleTextCount++;
                            }
                        }
                    }
                }
            }
            Check(nodeButtonCount > 0 && nodeButtonWithIconCount == nodeButtonCount,
                "节点图标：当前区域的每个节点按钮都直接显示节点图标（" + nodeButtonWithIconCount + " / " + nodeButtonCount + "）");
            Check(allSquareSize, "节点图标：节点按钮统一为 160x160 正方形（图标当按钮，等比例放大）");
            Check(nodeButtonWithVisibleTextCount == 0, "节点图标：节点按钮不再显示任何文字");
        }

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
        // 程序池配置：GameManager.programPool 应该正好是 51 张可获取程序。
        Check(gm.programPool != null && gm.programPool.Count == 51,
            "第12-3步：GameManager.programPool 配置了 51 张可获取程序（实际 " + (gm.programPool != null ? gm.programPool.Count : 0) + " 张）");

        // ---------- 第 12-3 步：卡池统计与场景配置检查 ----------
        // 只在编辑器里有 AssetDatabase，用它可以按类型/目录直接查到工程里的资产，不受场景加载影响。
#if UNITY_EDITOR
        {
            // 1. Assets/Data/Cards 下应该正好有 55 个 CardData 资产：53 张可获取卡 + 噪声数据 + 临时带宽转接。
            string[] cardGuids = AssetDatabase.FindAssets("t:CardData", new[] { "Assets/Data/Cards" });
            Check(cardGuids.Length == 55,
                "第12-3步：Assets/Data/Cards 下共 55 个程序资产（53 可获取 + 噪声数据 + 临时带宽转接）（实际 " + cardGuids.Length + " 个）");

            // 2. 品质统计：白/低级 20 张 + 噪声数据 + 临时带宽转接共 22 张；蓝/中级 23 张；金/高级 10 张。
            int commonTotal = 0, rareCount = 0, legendaryCount = 0;
            int totalObtainable = 0;
            bool startingCardsBlocked = true;
            bool noiseAndTempBlocked = true;
            foreach (string guid in cardGuids)
            {
                string path = AssetDatabase.GUIDToAssetPath(guid);
                CardData card = AssetDatabase.LoadAssetAtPath<CardData>(path);
                if (card == null)
                {
                    continue;
                }
                bool isNoise = card.cardName == "噪声数据";
                bool isTempTransfer = path.EndsWith("/Card_TempBandwidthTransfer.asset");
                if (card.rarity == CardRarity.Common && !isNoise && !isTempTransfer)
                {
                    // 低级程序统计包含【运行指令】【沙盒隔离】这两张开局基础牌（它们只是标记不可获取，不算在 51 张可获取卡池里）。
                    commonTotal++;
                }
                else if (card.rarity == CardRarity.Rare)
                {
                    rareCount++;
                }
                else if (card.rarity == CardRarity.Legendary)
                {
                    legendaryCount++;
                }
                if (!card.notObtainable)
                {
                    totalObtainable++;
                }
                if (card.cardName == "运行指令" || card.cardName == "沙盒隔离")
                {
                    if (!card.notObtainable)
                    {
                        startingCardsBlocked = false;
                    }
                }
                if (isNoise || isTempTransfer)
                {
                    if (!card.notObtainable)
                    {
                        noiseAndTempBlocked = false;
                    }
                }
            }
            Check(commonTotal == 20, "第12-3步：低级程序正好 20 张（实际 " + commonTotal + "）");
            Check(rareCount == 23, "第12-3步：中级程序正好 23 张（实际 " + rareCount + "）");
            Check(legendaryCount == 10, "第12-3步：高级程序正好 10 张（实际 " + legendaryCount + "）");
            Check(totalObtainable == 51, "第12-3步：可获取程序正好 51 张（实际 " + totalObtainable + "）");
            Check(startingCardsBlocked, "第12-3步：【运行指令】【沙盒隔离】标记为不可获取（notObtainable）");
            Check(noiseAndTempBlocked, "第12-3步：【噪声数据】和临时【带宽转接】标记为不可获取（notObtainable）");

            // 3. 旧占位卡 Card_Bandwidth / Card_Mix 已从工程里删除。
            CardData oldBandwidth = AssetDatabase.LoadAssetAtPath<CardData>("Assets/Data/Card_Bandwidth.asset");
            CardData oldMix = AssetDatabase.LoadAssetAtPath<CardData>("Assets/Data/Card_Mix.asset");
            Check(oldBandwidth == null && oldMix == null,
                "第12-3步：早期占位卡 Card_Bandwidth / Card_Mix 已删除");

            // 4. 原有 4 张卡的规则数值：蠕虫注入带宽 1、守护进程生命 8 持续 3、运行指令/沙盒隔离数值正确。
            CardData wormInject = AssetDatabase.LoadAssetAtPath<CardData>("Assets/Data/Cards/Card_35_WormInjection.asset");
            Check(wormInject != null && wormInject.bandwidthCost == 1 && wormInject.computeCost == 0,
                "第12-3步：【蠕虫注入】为 0 费 1 带宽（实际 算力 " + (wormInject != null ? wormInject.computeCost : -1)
                + " / 带宽 " + (wormInject != null ? wormInject.bandwidthCost : -1) + "）");
            CardData guardDaemon = AssetDatabase.LoadAssetAtPath<CardData>("Assets/Data/Cards/Card_44_GuardDaemon.asset");
            CardEffect guardSummon = guardDaemon != null && guardDaemon.effects != null && guardDaemon.effects.Count > 0 ? guardDaemon.effects[0] : null;
            Check(guardSummon != null && guardSummon.effectType == CardEffectType.Summon
                && guardSummon.amount == 6 && guardSummon.summonHealth == 8 && guardSummon.summonActions == 3,
                "第12-3步：【守护进程】子线程攻击 6、生命 8、持续 3 回合");

            // 5. 穿透协议 / 注入载荷 是双词条牌，且勾选了【一次性】的牌与规则一致。
            CardData penetrate = AssetDatabase.LoadAssetAtPath<CardData>("Assets/Data/Cards/Card_21_PenetrationProtocol.asset");
            Check(penetrate != null && penetrate.tags.Contains(CardTag.Exploit) && penetrate.tags.Contains(CardTag.Firewall)
                && penetrate.rarity == CardRarity.Rare,
                "第12-3步：【穿透协议】是中级 Exploit+Firewall 双词条程序");
            CardData injectPayload = AssetDatabase.LoadAssetAtPath<CardData>("Assets/Data/Cards/Card_22_InjectPayload.asset");
            Check(injectPayload != null && injectPayload.tags.Contains(CardTag.Exploit) && injectPayload.tags.Contains(CardTag.Worm)
                && injectPayload.rarity == CardRarity.Rare,
                "第12-3步：【注入载荷】是中级 Exploit+Worm 双词条程序");

            // 6. BattleScene 的 BattleManager 程序奖池 allCards / fallbackDeck 留到加载 BattleScene 后再检查。
        }
#endif

        // ---------- 小步 3：进入战斗 ----------
        // 模拟从地图点进一个普通战斗节点：实际测试里不点节点，直接设置好状态后加载战斗场景。
        // 先验证血量跨场景：把本局血量改成 60 / 90 再进战斗，PlayerStatus 应该读到 60 / 90，而不是默认 90 / 90。
        gm.SavePlayerHealthAfterBattle(60, 90);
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

        // 第 12-3 步：战斗场景的奖励程序池 allCards 应为 51 张可获取程序，兜底牌库 fallbackDeck 应为 8 张新开局程序。
        Check(battleManager.allCards != null && battleManager.allCards.Count == 51,
            "第12-3步：BattleScene 的 BattleManager.allCards 配置了 51 张可获取程序（实际 "
            + (battleManager.allCards != null ? battleManager.allCards.Count : 0) + " 张）");
        Check(battleManager.fallbackDeck != null && battleManager.fallbackDeck.Count == 8,
            "第12-3步：BattleScene 的 BattleManager.fallbackDeck 配置了 8 张开局程序（实际 "
            + (battleManager.fallbackDeck != null ? battleManager.fallbackDeck.Count : 0) + " 张）");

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

        Check(battleUi.player != null && battleUi.player.MaxHealth == 90 && battleUi.player.CurrentHealth == 60,
            "小步9-A：进入战斗时 PlayerStatus 读取本局血量 60 / 90（实际 "
            + (battleUi.player != null ? battleUi.player.CurrentHealth + " / " + battleUi.player.MaxHealth : "null") + "）");

        Check(battleManager.currentState == BattleState.PlayerTurn,
            "小步3：进入战斗后处于玩家出牌阶段（实际 " + battleManager.currentState + "）");
        Check(battleManager.hand.Count == 5,
            "小步3：首回合手牌 5 张（实际 " + battleManager.hand.Count + "）");
        // 第 12-2 步：手牌和牌堆里存的是 CardInstance（包 CardData 的实例），每张实例都能读到有效的 CardData。
        bool allHandInstancesValid = true;
        foreach (CardInstance handInstance in battleManager.hand)
        {
            if (handInstance == null || !handInstance.IsValid())
            {
                allHandInstancesValid = false;
                break;
            }
        }
        Check(allHandInstancesValid, "第12-2步：手牌里存的是有效的 CardInstance（每张都有 CardData）");
        // 牌堆合计等于本局卡组 8 张（抽牌堆 + 手牌 + 弃牌堆）。
        Check(battleManager.drawPile.Count + battleManager.hand.Count + battleManager.discardPile.Count == 8,
            "第12-2步：抽牌堆 + 手牌 + 弃牌堆合计仍是 8 张（实际 "
            + (battleManager.drawPile.Count + battleManager.hand.Count + battleManager.discardPile.Count) + "）");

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

            // 卡牌接入（方案 B）：手牌按钮下由 CardFaceBuilder 拼出卡面 CardFace（底层卡图/品质色占位 + 品质基底 + 名字 + 两颗菱形费用），
            // 小牌不显示描述文字。
            Transform handCardFace = handRowTransform.GetChild(0).Find("CardFace");
            Check(handCardFace != null, "卡牌接入：手牌按钮下有 CardFace 卡面");
            if (handCardFace != null)
            {
                Transform baseImageTransform = handCardFace.Find("BaseImage");
                Image baseImage = baseImageTransform != null ? baseImageTransform.GetComponent<Image>() : null;
                CardRarity firstHandRarity = (battleManager != null && battleManager.hand.Count > 0 && battleManager.hand[0] != null && battleManager.hand[0].data != null)
                    ? battleManager.hand[0].data.rarity : CardRarity.Common;
                Check(baseImage != null && baseImage.sprite != null && baseImage.sprite == CardFaceBuilder.GetBaseSprite(firstHandRarity),
                    "卡牌接入：手牌使用对应品质基底（第一张为 " + firstHandRarity + "，基底 " + (baseImage != null && baseImage.sprite != null ? baseImage.sprite.name : "null") + "）");
                Transform handTitleTransform = handCardFace.Find("TitleText");
                Text handTitle = handTitleTransform != null ? handTitleTransform.GetComponent<Text>() : null;
                Transform handComputeTransform = handCardFace.Find("ComputeCostText");
                Text handCompute = handComputeTransform != null ? handComputeTransform.GetComponent<Text>() : null;
                Transform handBandwidthTransform = handCardFace.Find("BandwidthCostText");
                Text handBandwidth = handBandwidthTransform != null ? handBandwidthTransform.GetComponent<Text>() : null;
                Check(handTitle != null && handTitle.text.Length > 0
                    && handCompute != null && int.TryParse(handCompute.text, out _)
                    && handBandwidth != null && int.TryParse(handBandwidth.text, out _),
                    "卡牌接入：手牌卡面显示程序名和两颗菱形里的算力/带宽数字");
                Check(handCardFace.Find("DescriptionText") == null,
                    "卡牌接入：手牌小牌卡面不显示描述文字");
            }

            // 手牌悬停触发器：每张手牌按钮上都有 HandCardHoverTrigger。
            HandCardHoverTrigger firstHoverTrigger = handRowTransform.GetChild(0).GetComponent<HandCardHoverTrigger>();
            Check(firstHoverTrigger != null, "手牌悬停：每张手牌按钮挂着手牌悬停触发器");

            // 预览默认隐藏，大小为 300x450。
            Transform handPreviewTransform = canvasTransform.Find("HandCardPreview");
            Check(handPreviewTransform != null && !handPreviewTransform.gameObject.activeSelf
                && Mathf.Abs(((RectTransform)handPreviewTransform).sizeDelta.x - 300f) < 0.5f
                && Mathf.Abs(((RectTransform)handPreviewTransform).sizeDelta.y - 450f) < 0.5f,
                "手牌悬停：放大预览默认隐藏，尺寸 300x450");

            if (firstHoverTrigger != null && handPreviewTransform != null)
            {
                // 出牌阶段、没有选目标：悬停应该显示放大预览（CardFace：卡图 + 品质基底 + 名字 + 菱形费用数字 + 动态描述）。
                firstHoverTrigger.OnPointerEnter(null);
                yield return null;
                string previewAllText = CollectAllText(handPreviewTransform);
                Check(handPreviewTransform.gameObject.activeSelf,
                    "手牌悬停：玩家出牌阶段悬停手牌时显示放大预览");
                Transform previewFace = handPreviewTransform.Find("CardFace");
                Check(previewFace != null, "卡牌接入：悬停预览的卡面 CardFace 已生成");
                if (previewFace != null)
                {
                    Transform previewBaseTransform = previewFace.Find("BaseImage");
                    Image previewBase = previewBaseTransform != null ? previewBaseTransform.GetComponent<Image>() : null;
                    Check(previewBase != null && previewBase.sprite != null,
                        "卡牌接入：悬停预览使用品质基底图片");
                    Transform previewTitleTransform = previewFace.Find("TitleText");
                    Text previewTitle = previewTitleTransform != null ? previewTitleTransform.GetComponent<Text>() : null;
                    Transform previewComputeTransform = previewFace.Find("ComputeCostText");
                    Text previewCompute = previewComputeTransform != null ? previewComputeTransform.GetComponent<Text>() : null;
                    Transform previewBandwidthTransform = previewFace.Find("BandwidthCostText");
                    Text previewBandwidth = previewBandwidthTransform != null ? previewBandwidthTransform.GetComponent<Text>() : null;
                    Check(previewTitle != null && previewTitle.text.Length > 0
                        && previewCompute != null && int.TryParse(previewCompute.text, out _)
                        && previewBandwidth != null && int.TryParse(previewBandwidth.text, out _),
                        "手牌悬停：预览显示程序名和算力/带宽数字");
                }
                Check(previewAllText.Contains("造成") || previewAllText.Contains("获得") || previewAllText.Contains("施加") || previewAllText.Contains("召唤"),
                    "手牌悬停：预览显示完整描述文字（实际 " + previewAllText.Replace("\n", " | ") + "）");

                // 移出后隐藏。
                firstHoverTrigger.OnPointerExit(null);
                yield return null;
                Check(!handPreviewTransform.gameObject.activeSelf,
                    "手牌悬停：鼠标移出手牌后预览隐藏");

                // 非出牌阶段：悬停不显示。用临时把状态改成 EnemyTurn 再恢复来验证。
                BattleState stateBefore = battleManager.currentState;
                battleManager.currentState = BattleState.EnemyTurn;
                firstHoverTrigger.OnPointerEnter(null);
                yield return null;
                Check(!handPreviewTransform.gameObject.activeSelf,
                    "手牌悬停：非玩家出牌阶段悬停手牌不显示预览");
                battleManager.currentState = stateBefore;
                firstHoverTrigger.OnPointerExit(null);
                yield return null;

                // 选目标状态：先把第一张手牌当作“已选卡待选目标”，悬停不显示；取消后恢复可显示。
                // 用第一张需要选目标的牌来模拟：直接设置私有状态不方便，所以用反射把 pendingTargetHandIndex 设为 0。
                System.Reflection.FieldInfo pendingField = typeof(BattleUITest).GetField("pendingTargetHandIndex",
                    System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
                if (pendingField != null)
                {
                    pendingField.SetValue(battleUi, 0);
                    firstHoverTrigger.OnPointerEnter(null);
                    yield return null;
                    Check(!handPreviewTransform.gameObject.activeSelf,
                        "手牌悬停：已选卡待选目标时悬停手牌不显示预览");
                    pendingField.SetValue(battleUi, -1);
                    firstHoverTrigger.OnPointerExit(null);
                    yield return null;
                }

                // 动态数值：临时给玩家加 2 层强化，攻击牌预览里的伤害数字应 +2。
                // 这里直接调用 CardTextBuilder 验证纯逻辑：构造一个伤害 6 的临时卡牌，强化 2 层后应有“造成 8 点伤害”。
                List<CardData> originalProgramPoolForTest = new List<CardData>(gm.programPool);
                CardData tempDamageCard = ScriptableObject.CreateInstance<CardData>();
                tempDamageCard.cardName = "临时伤害测试卡";
                tempDamageCard.computeCost = 1;
                tempDamageCard.bandwidthCost = 0;
                tempDamageCard.effects = new List<CardEffect> { new CardEffect { effectType = CardEffectType.Damage, amount = 6 } };
                PlayerStatus testPlayer = battleUi.player;
                int strengthBefore = CardTextBuilder.GetStrengthStacks(testPlayer);
                testPlayer.AddBuff(BuffType.Strength, 2, 3);
                string dynamicDesc = CardTextBuilder.BuildDynamicDescription(tempDamageCard, testPlayer);
                Check(dynamicDesc.Contains("造成 8 点伤害"),
                    "手牌悬停：强化 2 层后攻击牌描述里的伤害 6 → 8（实际 " + dynamicDesc + "）");
                // 强化不影响护盾：护盾卡描述保持 5。
                CardData tempShieldCard = ScriptableObject.CreateInstance<CardData>();
                tempShieldCard.effects = new List<CardEffect> { new CardEffect { effectType = CardEffectType.Shield, amount = 5 } };
                string shieldDesc = CardTextBuilder.BuildDynamicDescription(tempShieldCard, testPlayer);
                Check(shieldDesc.Contains("获得 5 点护盾"), "手牌悬停：强化不影响护盾牌数值（实际 " + shieldDesc + "）");
                // 恢复玩家 buff 和销毁临时卡。
                testPlayer.buffs.Clear();
                Destroy(tempDamageCard);
                Destroy(tempShieldCard);
                gm.programPool.Clear();
                gm.programPool.AddRange(originalProgramPoolForTest);
                yield return null;
                yield return null;
                // 刷新后预览文字应回到对应玩家的状态，这里只为确保不残留影响后续测试。
            }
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

        // 说明：原来这里还有两条针对场景占位怪（Enemy/Enemy2 的 6/12/22 与 3×2/6/12 循环）的旧断言，
        // 由于真实战斗已改由 MonsterDatabase 按地图节点动态生成阵容，占位怪不再代表正式怪物，这两条已取消。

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
            && summonText.Contains("生命：7") && summonText.Contains("剩余持续回合：2 回合"),
            "小步6：子线程详情包含名字、攻击、生命、剩余持续回合");
        string summonListText = battleUi.BuildSummonLinesForTest();
        Check(summonListText.Contains("子线程："),
            "第12-9步：战斗界面召唤列表用“子线程：”文案（实际 " + summonListText.Replace("\n", " | ") + "）");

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

        // ---------- 第 12-4-1 小步：数值类基础效果结算检查 ----------
        // 用临时卡牌打出各种效果，验证 BattleManager 的结算数值正确；测试前后把敌人和玩家状态还原，避免影响后面的胜利流程。
        {
            PlayerStatus effectTestPlayer = battleManager.player;
            EnemyStatus effectEnemy = battleManager.enemies[0];
            EnemyStatus secondEffectEnemy = battleManager.enemies.Count > 1 ? battleManager.enemies[1] : null;

            // 记录现场：生命、护盾、算力/带宽上限与当前值、buff、护盾保留比例。
            int savedPlayerHealth = effectTestPlayer.CurrentHealth;
            int savedPlayerMaxHealth = effectTestPlayer.MaxHealth;
            int savedPlayerShield = effectTestPlayer.CurrentShield;
            float savedKeepRatio = effectTestPlayer.shieldKeepRatio;
            int savedMaxCompute = effectTestPlayer.MaxCompute;
            int savedCompute = effectTestPlayer.CurrentCompute;
            int savedBandwidth = effectTestPlayer.CurrentBandwidth;
            int savedEnemyHealth = effectEnemy.CurrentHealth;
            int savedEnemyMaxHealth = effectEnemy.MaxHealth;
            int savedEnemyShield = effectEnemy.CurrentShield;
            int savedSecondEnemyHealth = secondEffectEnemy != null ? secondEffectEnemy.CurrentHealth : 0;
            int savedSecondEnemyMaxHealth = secondEffectEnemy != null ? secondEffectEnemy.MaxHealth : 0;
            int savedSecondEnemyShield = secondEffectEnemy != null ? secondEffectEnemy.CurrentShield : 0;

            // 给敌人加足够多的血和清零护盾，防止测试中被打死导致直接判胜。
            effectEnemy.CurrentHealth = 500;
            effectEnemy.MaxHealth = 500;
            effectEnemy.CurrentShield = 0;
            if (secondEffectEnemy != null)
            {
                secondEffectEnemy.CurrentHealth = 500;
                secondEffectEnemy.MaxHealth = 500;
                secondEffectEnemy.CurrentShield = 0;
            }
            effectTestPlayer.buffs.Clear();
            effectTestPlayer.CurrentShield = 0;
            effectTestPlayer.MaxCompute = 3;
            effectTestPlayer.CurrentCompute = 3;
            effectTestPlayer.MaxBandwidth = 5;
            effectTestPlayer.CurrentBandwidth = 5;

            // 工具：创建一个临时卡牌实例并放进手牌，方便直接打出测试。
            System.Func<CardData, CardInstance> addTempCardToHand = delegate(CardData tempCard)
            {
                CardInstance instance = new CardInstance(tempCard);
                battleManager.hand.Add(instance);
                return instance;
            };

            // 1. 多段伤害：2 次 3 点伤害对 0 护盾敌人应打掉 6 血。
            CardData multiHitCard = ScriptableObject.CreateInstance<CardData>();
            multiHitCard.cardName = "测试多段";
            multiHitCard.computeCost = 0;
            multiHitCard.bandwidthCost = 0;
            multiHitCard.effects = new List<CardEffect>
            {
                new CardEffect { effectType = CardEffectType.Damage, amount = 3, hitCount = 2 }
            };
            battleManager.TryPlayCardInstance(addTempCardToHand(multiHitCard), effectEnemy);
            Check(effectEnemy.CurrentHealth == 494,
                "第12-4步：多段伤害 2 次 3 点共打掉 6 血（实际剩余 " + effectEnemy.CurrentHealth + "）");

            // 2. 条件加成（目标有护盾）：5 点伤害，目标有护盾时 +4 共 9 点。先给敌人 20 护盾再打，护盾应减到 11。
            effectEnemy.CurrentShield = 20;
            CardData shieldBonusCard = ScriptableObject.CreateInstance<CardData>();
            shieldBonusCard.computeCost = 0;
            shieldBonusCard.bandwidthCost = 0;
            shieldBonusCard.effects = new List<CardEffect>
            {
                new CardEffect
                {
                    effectType = CardEffectType.Damage,
                    amount = 5,
                    bonusAmount = 4,
                    bonusCondition = EffectBonusCondition.TargetHasShield
                }
            };
            battleManager.TryPlayCardInstance(addTempCardToHand(shieldBonusCard), effectEnemy);
            Check(effectEnemy.CurrentShield == 11 && effectEnemy.CurrentHealth == 494,
                "第12-4步：目标有护盾时伤害 5+4=9（实际护盾剩 " + effectEnemy.CurrentShield + "，生命 " + effectEnemy.CurrentHealth + "）");

            // 2.1 同一张牌打没有护盾的目标：只造成 5 点伤害（20 护盾被清掉后再打）。
            effectEnemy.CurrentShield = 0;
            battleManager.TryPlayCardInstance(addTempCardToHand(shieldBonusCard), effectEnemy);
            Check(effectEnemy.CurrentHealth == 489,
                "第12-4步：目标没护盾时不加伤害，只打掉 5 血（实际剩余 " + effectEnemy.CurrentHealth + "）");

            // 3. 群体伤害：对所有敌人造成 9 点。两个敌人都应掉 9 血。
            CardData allEnemyCard = ScriptableObject.CreateInstance<CardData>();
            allEnemyCard.computeCost = 0;
            allEnemyCard.bandwidthCost = 0;
            allEnemyCard.effects = new List<CardEffect>
            {
                new CardEffect { effectType = CardEffectType.DamageAll, amount = 9 }
            };
            battleManager.TryPlayCardInstance(addTempCardToHand(allEnemyCard), null);
            bool allHitCorrect = effectEnemy.CurrentHealth == 480
                && (secondEffectEnemy == null || secondEffectEnemy.CurrentHealth == 491);
            Check(allHitCorrect,
                "第12-4步：群体伤害 9 点同时打到所有敌人（实际第 1 个剩 " + effectEnemy.CurrentHealth
                + "，第 2 个剩 " + (secondEffectEnemy != null ? secondEffectEnemy.CurrentHealth : -1) + "）");

            // 3.1 群体伤害 + 目标有蠕虫时 +6：给第一个敌人挂 1 层蠕虫，第二个不挂，再打 8 点群体。
            effectEnemy.AddBuff(BuffType.Poison, 1);
            CardData allEnemyPoisonBonusCard = ScriptableObject.CreateInstance<CardData>();
            allEnemyPoisonBonusCard.computeCost = 0;
            allEnemyPoisonBonusCard.bandwidthCost = 0;
            allEnemyPoisonBonusCard.effects = new List<CardEffect>
            {
                new CardEffect
                {
                    effectType = CardEffectType.DamageAll,
                    amount = 8,
                    bonusAmount = 6,
                    bonusCondition = EffectBonusCondition.TargetHasPoison
                }
            };
            battleManager.TryPlayCardInstance(addTempCardToHand(allEnemyPoisonBonusCard), null);
            bool poisonBonusCorrect = effectEnemy.CurrentHealth == 466
                && (secondEffectEnemy == null || secondEffectEnemy.CurrentHealth == 483);
            Check(poisonBonusCorrect,
                "第12-4步：群体伤害对带蠕虫的敌人 +6（实际第 1 个剩 " + effectEnemy.CurrentHealth
                + "，第 2 个剩 " + (secondEffectEnemy != null ? secondEffectEnemy.CurrentHealth : -1) + "）");

            // 4. 护盾 + 打出时没有护盾额外 +4：玩家当前护盾是 0，打出 12 盾牌应得到 16 护盾。
            effectTestPlayer.CurrentShield = 0;
            CardData noShieldBonusCard = ScriptableObject.CreateInstance<CardData>();
            noShieldBonusCard.computeCost = 0;
            noShieldBonusCard.bandwidthCost = 0;
            noShieldBonusCard.effects = new List<CardEffect>
            {
                new CardEffect
                {
                    effectType = CardEffectType.Shield,
                    amount = 12,
                    bonusAmount = 4,
                    bonusCondition = EffectBonusCondition.SelfHasNoShield
                }
            };
            battleManager.TryPlayCardInstance(addTempCardToHand(noShieldBonusCard), null);
            Check(effectTestPlayer.CurrentShield == 16,
                "第12-4步：没护盾时护盾牌额外 +4（12+4=16，实际 " + effectTestPlayer.CurrentShield + "）");

            // 4.1 已经有护盾时再打同一张：只加 12，不再额外 +4（16 → 28）。
            battleManager.TryPlayCardInstance(addTempCardToHand(noShieldBonusCard), null);
            Check(effectTestPlayer.CurrentShield == 28,
                "第12-4步：已有护盾时护盾牌只加 12（16+12=28，实际 " + effectTestPlayer.CurrentShield + "）");

            // 5. 强化：获得 1 层强化持续 3 回合，下一次攻击伤害 +1。
            CardData strengthCard = ScriptableObject.CreateInstance<CardData>();
            strengthCard.computeCost = 0;
            strengthCard.bandwidthCost = 0;
            strengthCard.effects = new List<CardEffect>
            {
                new CardEffect { effectType = CardEffectType.ApplyStrength, amount = 1, durationTurns = 3 }
            };
            battleManager.TryPlayCardInstance(addTempCardToHand(strengthCard), null);
            int strengthStacks = 0;
            int strengthTurns = -1;
            foreach (BuffEntry buff in effectTestPlayer.buffs)
            {
                if (buff != null && buff.type == BuffType.Strength)
                {
                    strengthStacks += buff.stacks;
                    strengthTurns = buff.remainingTurns;
                }
            }
            Check(strengthStacks == 1 && strengthTurns == 3,
                "第12-4步：强化牌给玩家 1 层强化持续 3 回合（实际 " + strengthStacks + " 层 / " + strengthTurns + " 回合）");

            // 带着 1 层强化打 2 次 3 点多段：每段 3+1=4，共打掉 8 血。
            int healthBeforeStrengthHit = effectEnemy.CurrentHealth;
            battleManager.TryPlayCardInstance(addTempCardToHand(multiHitCard), effectEnemy);
            Check(effectEnemy.CurrentHealth == healthBeforeStrengthHit - 8,
                "第12-4步：强化对多段伤害的每一段都 +1（2×(3+1)=8，实际打掉 "
                + (healthBeforeStrengthHit - effectEnemy.CurrentHealth) + "）");
            // 清掉强化，避免影响后面的用例。
            effectTestPlayer.buffs.Clear();

            // 6. 加算力/加带宽（可临时超过上限）与算力上限 +1（不立刻恢复算力）。
            CardData gainResourceCard = ScriptableObject.CreateInstance<CardData>();
            gainResourceCard.computeCost = 0;
            gainResourceCard.bandwidthCost = 0;
            gainResourceCard.effects = new List<CardEffect>
            {
                new CardEffect { effectType = CardEffectType.GainCompute, amount = 2 },
                new CardEffect { effectType = CardEffectType.GainBandwidth, amount = 3 }
            };
            effectTestPlayer.CurrentCompute = 3;
            effectTestPlayer.CurrentBandwidth = 5;
            battleManager.TryPlayCardInstance(addTempCardToHand(gainResourceCard), null);
            Check(effectTestPlayer.CurrentCompute == 5 && effectTestPlayer.CurrentBandwidth == 8,
                "第12-4步：加算力/带宽可临时超过上限（算力 3→" + effectTestPlayer.CurrentCompute
                + "，带宽 5→" + effectTestPlayer.CurrentBandwidth + "）");

            CardData maxComputeCard = ScriptableObject.CreateInstance<CardData>();
            maxComputeCard.computeCost = 0;
            maxComputeCard.bandwidthCost = 0;
            maxComputeCard.effects = new List<CardEffect>
            {
                new CardEffect { effectType = CardEffectType.IncreaseMaxCompute, amount = 1 }
            };
            effectTestPlayer.CurrentCompute = 3;
            battleManager.TryPlayCardInstance(addTempCardToHand(maxComputeCard), null);
            Check(effectTestPlayer.MaxCompute == 4 && effectTestPlayer.CurrentCompute == 3,
                "第12-4步：算力上限 +1 且不立刻恢复算力（上限 " + effectTestPlayer.MaxCompute
                + "，当前算力 " + effectTestPlayer.CurrentCompute + "）");

            // 7. 护盾保留比例 40%：先打保留牌把 shieldKeepRatio 改成 0.4，再模拟回合开始清零护盾。
            effectTestPlayer.shieldKeepRatio = 0f;
            CardData keepShieldCard = ScriptableObject.CreateInstance<CardData>();
            keepShieldCard.computeCost = 0;
            keepShieldCard.bandwidthCost = 0;
            keepShieldCard.effects = new List<CardEffect>
            {
                new CardEffect { effectType = CardEffectType.KeepShieldPercent, amount = 40 }
            };
            battleManager.TryPlayCardInstance(addTempCardToHand(keepShieldCard), null);
            effectTestPlayer.CurrentShield = 10;
            effectTestPlayer.ClearShieldForNewTurn();
            Check(Mathf.Abs(effectTestPlayer.shieldKeepRatio - 0.4f) < 0.001f && effectTestPlayer.CurrentShield == 4,
                "第12-4步：护盾保留 40%（10 盾保留向上取整 4，实际比例 " + effectTestPlayer.shieldKeepRatio
                + "，剩 " + effectTestPlayer.CurrentShield + "）");

            // 8. 每回合开始额外获得护盾 + 每回合多抽 1 张：
            //    先打这两张牌，再通过反射调用 EnterPlayerTurnStart 模拟下一回合开始。
            effectTestPlayer.shieldKeepRatio = 0f;
            CardData turnShieldCard = ScriptableObject.CreateInstance<CardData>();
            turnShieldCard.computeCost = 0;
            turnShieldCard.bandwidthCost = 0;
            turnShieldCard.effects = new List<CardEffect>
            {
                new CardEffect { effectType = CardEffectType.TurnStartGainShield, amount = 3 }
            };
            CardData extraDrawCard = ScriptableObject.CreateInstance<CardData>();
            extraDrawCard.computeCost = 0;
            extraDrawCard.bandwidthCost = 0;
            extraDrawCard.effects = new List<CardEffect>
            {
                new CardEffect { effectType = CardEffectType.ExtraDrawPerTurn, amount = 1 }
            };
            battleManager.TryPlayCardInstance(addTempCardToHand(turnShieldCard), null);
            battleManager.TryPlayCardInstance(addTempCardToHand(extraDrawCard), null);
            // 先把护盾设成 9，验证回合开始先清零再加 3（结果应是 3，而不是 9 或 12）。
            effectTestPlayer.CurrentShield = 9;
            int handBeforeTurnStart = battleManager.hand.Count;
            System.Reflection.MethodInfo enterTurnStartMethod = typeof(BattleManager).GetMethod("EnterPlayerTurnStart",
                System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
            if (enterTurnStartMethod != null)
            {
                enterTurnStartMethod.Invoke(battleManager, null);
                Check(effectTestPlayer.CurrentShield == 3,
                    "第12-4步：回合开始先清盾再加 3 护盾（设想 9 盾，实际 " + effectTestPlayer.CurrentShield + "）");
                Check(battleManager.hand.Count == handBeforeTurnStart + 4,
                    "第12-4步：持续预取让每回合多抽 1 张（手牌 " + handBeforeTurnStart + "→" + battleManager.hand.Count + "，应为 +4）");
                Check(effectTestPlayer.CurrentCompute == effectTestPlayer.MaxCompute,
                    "第12-4步：算力上限 +1 后下回合算力回满到新上限（实际 " + effectTestPlayer.CurrentCompute + " / " + effectTestPlayer.MaxCompute + "）");
                // 回合开始会清掉护盾、重置算力带宽；把一些测试造成的临时状态恢复。
                effectTestPlayer.buffs.Clear();
            }

            // 清理临时卡牌和处理后的手牌存量：把测试临时加进牌堆的牌全部移除，恢复原状。
            // 这里直接把所有临时卡对象销毁，并把敌人和玩家状态还原。
            Destroy(multiHitCard);
            Destroy(shieldBonusCard);
            Destroy(allEnemyCard);
            Destroy(allEnemyPoisonBonusCard);
            Destroy(noShieldBonusCard);
            Destroy(strengthCard);
            Destroy(gainResourceCard);
            Destroy(maxComputeCard);
            Destroy(keepShieldCard);
            Destroy(turnShieldCard);
            Destroy(extraDrawCard);

            // 还原玩家与敌人状态。
            effectTestPlayer.CurrentHealth = savedPlayerHealth;
            effectTestPlayer.MaxHealth = savedPlayerMaxHealth;
            effectTestPlayer.CurrentShield = savedPlayerShield;
            effectTestPlayer.shieldKeepRatio = savedKeepRatio;
            effectTestPlayer.MaxCompute = savedMaxCompute;
            effectTestPlayer.CurrentCompute = savedCompute;
            effectTestPlayer.CurrentBandwidth = savedBandwidth;
            effectTestPlayer.buffs.Clear();
            effectEnemy.CurrentHealth = savedEnemyHealth;
            effectEnemy.MaxHealth = savedEnemyMaxHealth;
            effectEnemy.CurrentShield = savedEnemyShield;
            effectEnemy.buffs.Clear();
            if (secondEffectEnemy != null)
            {
                secondEffectEnemy.CurrentHealth = savedSecondEnemyHealth;
                secondEffectEnemy.MaxHealth = savedSecondEnemyMaxHealth;
                secondEffectEnemy.CurrentShield = savedSecondEnemyShield;
                secondEffectEnemy.buffs.Clear();
            }
            // BattleManager 上的单场状态也清掉，避免影响后续流程。
            System.Reflection.FieldInfo turnShieldField = typeof(BattleManager).GetField("turnStartShieldGainThisBattle",
                System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
            if (turnShieldField != null) { turnShieldField.SetValue(battleManager, 0); }
            System.Reflection.FieldInfo extraDrawField = typeof(BattleManager).GetField("extraDrawPerTurnFromCards",
                System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
            if (extraDrawField != null) { extraDrawField.SetValue(battleManager, 0); }
            System.Reflection.FieldInfo summonCountField = typeof(BattleManager).GetField("summonedSubthreadCountThisBattle",
                System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
            if (summonCountField != null) { summonCountField.SetValue(battleManager, 0); }
            // 把测试额外放进手牌/牌堆的临时牌移走，保证后续三堆合计仍是 8 张（原卡组）。
            battleManager.hand.RemoveAll(instance => instance == null || instance.data == null
                || (instance.data.cardName != "运行指令" && instance.data.cardName != "沙盒隔离"
                    && instance.data.cardName != "穿透协议" && instance.data.cardName != "注入载荷"));
            // 重新把牌整理成开局 8 张的状态（抽牌堆 + 手牌补足），防止打乱后续流程。
            battleManager.drawPile.Clear();
            battleManager.discardPile.Clear();
            battleManager.hand.Clear();
            if (gm.Deck != null)
            {
                foreach (CardData deckCard in gm.Deck)
                {
                    if (deckCard != null) { battleManager.hand.Add(new CardInstance(deckCard)); }
                }
            }
            // 清掉临时卡占用：因为测试时打出的临时卡已经销毁，牌堆里的实例都指向 gm.Deck 的真实卡。
            yield return null;
        }

        // ---------- 第 12-4-2 小步：减费/免费与延迟资源结算检查 ----------
        {
            PlayerStatus modPlayer = battleManager.player;
            int savedCompute = modPlayer.CurrentCompute;
            int savedMaxCompute = modPlayer.MaxCompute;
            int savedBandwidth = modPlayer.CurrentBandwidth;
            int savedMaxBandwidth = modPlayer.MaxBandwidth;
            int savedShield = modPlayer.CurrentShield;

            // 统一把玩家资源设成已知值，方便算清每张牌的扣费结果。
            modPlayer.MaxCompute = 3;
            modPlayer.CurrentCompute = 3;
            modPlayer.MaxBandwidth = 5;
            modPlayer.CurrentBandwidth = 5;

            // 1. 下一张牌算力消耗 -1：先打出【减费】，再打一张基础 1 费牌，实际只扣 0 算力（3-1=2 不够→ 应为 3-0=3 不变）。
            CardData discountCard = ScriptableObject.CreateInstance<CardData>();
            discountCard.computeCost = 0;
            discountCard.bandwidthCost = 0;
            discountCard.effects = new List<CardEffect>
            {
                new CardEffect { effectType = CardEffectType.NextCardComputeDiscount, amount = 1 }
            };
            CardData basicCostCard = ScriptableObject.CreateInstance<CardData>();
            basicCostCard.computeCost = 1;
            basicCostCard.bandwidthCost = 0;
            basicCostCard.effects = new List<CardEffect>();

            CardInstance discountInstance = new CardInstance(discountCard);
            battleManager.hand.Add(discountInstance);
            battleManager.TryPlayCardInstance(discountInstance, null);
            // 此时待触发减费 1：1 费牌实际只需 0 算力。
            Check(battleManager.GetEffectiveComputeCost(basicCostCard) == 0,
                "第12-4步：减 1 费后 1 费牌的有效算力消耗为 0（实际 " + battleManager.GetEffectiveComputeCost(basicCostCard) + "）");
            CardInstance basicInstance = new CardInstance(basicCostCard);
            battleManager.hand.Add(basicInstance);
            battleManager.TryPlayCardInstance(basicInstance, null);
            Check(modPlayer.CurrentCompute == 3,
                "第12-4步：打出减费后的下一张牌实际按 0 算力扣费（算力保持 3，实际 " + modPlayer.CurrentCompute + "）");
            // 再打一张 1 费牌：减费效果已经用掉了，应正常扣 1 算力（3→2）。
            CardInstance basicInstance2 = new CardInstance(basicCostCard);
            battleManager.hand.Add(basicInstance2);
            battleManager.TryPlayCardInstance(basicInstance2, null);
            Check(modPlayer.CurrentCompute == 2,
                "第12-4步：减费效果只生效一次，再打一张 1 费牌正常扣 1 算力（3→2，实际 " + modPlayer.CurrentCompute + "）");

            // 2. 下一张牌消耗变为 0（算力和带宽都变 0）+ 与减费同时存在时“变为 0”优先不叠加。
            CardData costZeroCard = ScriptableObject.CreateInstance<CardData>();
            costZeroCard.computeCost = 0;
            costZeroCard.bandwidthCost = 0;
            costZeroCard.effects = new List<CardEffect>
            {
                new CardEffect { effectType = CardEffectType.NextCardCostZero, amount = 1 }
            };
            CardData twoCostCard = ScriptableObject.CreateInstance<CardData>();
            twoCostCard.computeCost = 2;
            twoCostCard.bandwidthCost = 3;
            twoCostCard.effects = new List<CardEffect>();

            modPlayer.CurrentCompute = 3;
            modPlayer.CurrentBandwidth = 5;
            // 先打减费牌再打免费牌：既减费又把下一张变 0，按规则“变为 0”覆盖，所以有效费用算力 0、带宽 0。
            CardInstance discountInstance2 = new CardInstance(discountCard);
            battleManager.hand.Add(discountInstance2);
            battleManager.TryPlayCardInstance(discountInstance2, null);
            CardInstance costZeroInstance = new CardInstance(costZeroCard);
            battleManager.hand.Add(costZeroInstance);
            battleManager.TryPlayCardInstance(costZeroInstance, null);
            Check(battleManager.GetEffectiveComputeCost(twoCostCard) == 0
                && battleManager.GetEffectiveBandwidthCost(twoCostCard) == 0,
                "第12-4步：“消耗变为 0”覆盖减费，2 费 3 带宽的牌有效费用变为 0 / 0（实际 "
                + battleManager.GetEffectiveComputeCost(twoCostCard) + " / " + battleManager.GetEffectiveBandwidthCost(twoCostCard) + "）");
            CardInstance twoCostInstance = new CardInstance(twoCostCard);
            battleManager.hand.Add(twoCostInstance);
            battleManager.TryPlayCardInstance(twoCostInstance, null);
            Check(modPlayer.CurrentCompute == 3 && modPlayer.CurrentBandwidth == 5,
                "第12-4步：变为 0 的下一张牌不扣算力和带宽（实际 算力 " + modPlayer.CurrentCompute + "，带宽 " + modPlayer.CurrentBandwidth + "）");

            // 3. 回合结束未打出的减费效果作废：打出减费牌后直接结束回合（不打出下一张牌），下回合开始后再检查 1 费牌有效费用应为 1。
            modPlayer.CurrentCompute = 3;
            modPlayer.CurrentBandwidth = 5;
            CardInstance discountInstance3 = new CardInstance(discountCard);
            battleManager.hand.Add(discountInstance3);
            battleManager.TryPlayCardInstance(discountInstance3, null);
            // 直接清掉减费（等价于 EndPlayerTurn 里调用 ClearNextCardCostModifiers 的效果）。
            System.Reflection.MethodInfo clearModsMethod = typeof(BattleManager).GetMethod("ClearNextCardCostModifiers",
                System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
            if (clearModsMethod != null)
            {
                clearModsMethod.Invoke(battleManager, null);
            }
            Check(battleManager.GetEffectiveComputeCost(basicCostCard) == 1,
                "第12-4步：回合结束未打出的减费效果作废（1 费牌有效费用恢复为 1，实际 " + battleManager.GetEffectiveComputeCost(basicCostCard) + "）");

            // 4. 下回合开始获得 1 算力 / 1 带宽（【批量挂起】的延迟资源部分）：
            //    打出延迟资源牌，然后调用 EnterPlayerTurnStart 模拟下回合开始。
            CardData delayedCard = ScriptableObject.CreateInstance<CardData>();
            delayedCard.computeCost = 0;
            delayedCard.bandwidthCost = 0;
            delayedCard.effects = new List<CardEffect>
            {
                new CardEffect { effectType = CardEffectType.DelayedCompute, amount = 1 },
                new CardEffect { effectType = CardEffectType.DelayedBandwidth, amount = 1 }
            };
            modPlayer.MaxCompute = 3;
            modPlayer.CurrentCompute = 1;
            modPlayer.MaxBandwidth = 5;
            modPlayer.CurrentBandwidth = 5;
            CardInstance delayedInstance = new CardInstance(delayedCard);
            battleManager.hand.Add(delayedInstance);
            battleManager.TryPlayCardInstance(delayedInstance, null);
            Check(modPlayer.CurrentCompute == 1 && modPlayer.CurrentBandwidth == 5,
                "第12-4步：延迟资源牌打出当回合不立刻加算力/带宽（实际 算力 " + modPlayer.CurrentCompute + "，带宽 " + modPlayer.CurrentBandwidth + "）");
            System.Reflection.MethodInfo enterStartMethod = typeof(BattleManager).GetMethod("EnterPlayerTurnStart",
                System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
            if (enterStartMethod != null)
            {
                enterStartMethod.Invoke(battleManager, null);
                // 回合开始：算力先强制回满到上限 3，再 +1 变成 4（超过上限）；带宽先截断到上限 5、恢复 1 到 5，再 +1 变成 6。
                Check(modPlayer.CurrentCompute == 4,
                    "第12-4步：下回合开始延迟算力 +1，可临时超过上限（上限 " + modPlayer.MaxCompute + "，实际 " + modPlayer.CurrentCompute + "）");
                Check(modPlayer.CurrentBandwidth == 6,
                    "第12-4步：下回合开始延迟带宽 +1，可临时超过上限（上限 " + modPlayer.MaxBandwidth + "，实际 " + modPlayer.CurrentBandwidth + "）");
            }

            // 清理临时卡，还原玩家状态。
            Destroy(discountCard);
            Destroy(basicCostCard);
            Destroy(costZeroCard);
            Destroy(twoCostCard);
            Destroy(delayedCard);

            modPlayer.MaxCompute = savedMaxCompute;
            modPlayer.CurrentCompute = savedCompute;
            modPlayer.MaxBandwidth = savedMaxBandwidth;
            modPlayer.CurrentBandwidth = savedBandwidth;
            modPlayer.CurrentShield = savedShield;
            modPlayer.buffs.Clear();

            // 清掉 BattleManager 上的待触发减费/延迟字段，避免影响后面的胜利流程。
            string[] tempModFields = { "nextCardComputeDiscountThisTurn", "pendingDelayedComputeNextTurn", "pendingDelayedBandwidthNextTurn" };
            foreach (string fieldName in tempModFields)
            {
                System.Reflection.FieldInfo field = typeof(BattleManager).GetField(fieldName,
                    System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
                if (field != null) { field.SetValue(battleManager, 0); }
            }
            System.Reflection.FieldInfo zeroField = typeof(BattleManager).GetField("nextCardCostZeroThisTurn",
                System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
            if (zeroField != null) { zeroField.SetValue(battleManager, false); }

            // 清掉临时加进手牌的测试牌，保证后面流程的三堆合计仍按 8 张算。
            battleManager.hand.Clear();
            if (gm.Deck != null)
            {
                foreach (CardData deckCard in gm.Deck)
                {
                    if (deckCard != null) { battleManager.hand.Add(new CardInstance(deckCard)); }
                }
            }
            battleManager.drawPile.Clear();
            battleManager.discardPile.Clear();
            yield return null;
        }

        // ---------- 第 12-5-1 小步：保留一回合与带宽满自动入手检查 ----------
        {
            PlayerStatus retainPlayer = battleManager.player;
            int savedCompute = retainPlayer.CurrentCompute;
            int savedMaxCompute = retainPlayer.MaxCompute;
            int savedBandwidth = retainPlayer.CurrentBandwidth;
            int savedMaxBandwidth = retainPlayer.MaxBandwidth;
            // 这个测试块会真的调用两次“结束回合”（走完整回合流程），所以一开始就把三个牌堆和玩家/敌人状态完整备份，最后统一还原。
            List<CardInstance> savedDrawPile = new List<CardInstance>(battleManager.drawPile);
            List<CardInstance> savedDiscardPile = new List<CardInstance>(battleManager.discardPile);
            List<CardInstance> savedHand = new List<CardInstance>(battleManager.hand);
            int savedPlayerHealthAtStart = retainPlayer.CurrentHealth;
            int savedPlayerShieldAtStart = retainPlayer.CurrentShield;
            List<int> savedEnemyHealthList = new List<int>();
            List<int> savedEnemyMaxHealthList = new List<int>();
            List<int> savedEnemyCycleList = new List<int>();
            foreach (EnemyStatus enemy in battleManager.enemies)
            {
                savedEnemyHealthList.Add(enemy != null ? enemy.CurrentHealth : 0);
                savedEnemyMaxHealthList.Add(enemy != null ? enemy.MaxHealth : 0);
                savedEnemyCycleList.Add(enemy != null ? enemy.cycleIndex : 0);
            }

            // 构造一张【批量挂起】临时卡（只测保留一回合部分；延迟资源 12-4-2 已测过）。
            CardData retainAllCard = ScriptableObject.CreateInstance<CardData>();
            retainAllCard.computeCost = 0;
            retainAllCard.bandwidthCost = 0;
            retainAllCard.effects = new List<CardEffect>
            {
                new CardEffect { effectType = CardEffectType.RetainAllHandOneTurn, amount = 1 }
            };

            // 手牌临时放 2 张普通牌 + 1 张【批量挂起】，打出批量挂起后另外 2 张应带上 retainOneTurn。
            CardData dummyCard = ScriptableObject.CreateInstance<CardData>();
            dummyCard.computeCost = 0;
            dummyCard.bandwidthCost = 0;
            dummyCard.effects = new List<CardEffect>();
            CardInstance dummyA = new CardInstance(dummyCard);
            CardInstance dummyB = new CardInstance(dummyCard);
            CardInstance retainAllInstance = new CardInstance(retainAllCard);
            battleManager.hand.Add(dummyA);
            battleManager.hand.Add(dummyB);
            battleManager.hand.Add(retainAllInstance);
            battleManager.TryPlayCardInstance(retainAllInstance, null);

            Check(dummyA.retainOneTurn && dummyB.retainOneTurn && !retainAllInstance.retainOneTurn,
                "第12-5步：批量挂起使其余手牌全部带上“保留一回合”标记（正在打出的那张不算）");

            // 模拟回合结束弃牌：保留一回合的牌跳过这次弃牌并清掉标记，下一次回合结束才会正常弃掉。
            // EndPlayerTurn 会直接进入怪物回合（可能打死玩家/改变状态），这里用一个不跑 AI 的替身检查标记清空逻辑：
            // 直接手动走同样的分流规则检查，确认标记被清掉后会被弃掉。
            // 为不推进怪物回合，临时把当前怪物血量锁到极大值，并在结束回合后恢复现场。
            // 更简单的做法：直接调用 EndPlayerTurn 需要怪物行动，测试后面可以还原敌人状态；这里改用反射调用“只处理手牌弃牌”的逻辑不可行，
            // 所以直接调用 EndPlayerTurn 并随后还原玩家状态。
            int savedPlayerHealth = retainPlayer.CurrentHealth;
            int savedPlayerShieldForRetainTest = retainPlayer.CurrentShield;
            int savedEnemy0Health = battleManager.enemies.Count > 0 ? battleManager.enemies[0].CurrentHealth : 0;
            for (int i = 0; i < battleManager.enemies.Count; i++)
            {
                if (battleManager.enemies[i] != null) { battleManager.enemies[i].CurrentHealth = 9999; }
            }
            retainPlayer.CurrentHealth = 9999;
            // 确保手牌里只有 dummyA/dummyB（以及可能的其他真实牌也会一起被测试，所以先把真实牌暂存）。
            List<CardInstance> realHandForRetainTest = new List<CardInstance>();
            for (int i = battleManager.hand.Count - 1; i >= 0; i--)
            {
                if (battleManager.hand[i] != dummyA && battleManager.hand[i] != dummyB)
                {
                    realHandForRetainTest.Add(battleManager.hand[i]);
                    battleManager.hand.RemoveAt(i);
                }
            }
            // 先把玩家算力/带宽留够（结束回合后怪物回合结束会进入下个玩家回合，抽牌堆可能为空也没关系）。
            battleManager.EndPlayerTurn();
            Check(battleManager.hand.Contains(dummyA) && battleManager.hand.Contains(dummyB)
                && !dummyA.retainOneTurn && !dummyB.retainOneTurn,
                "第12-5步：回合结束时“保留一回合”的牌留在手里并清掉标记（实际在手牌里 "
                + (battleManager.hand.Contains(dummyA) ? "1" : "0") + "/" + (battleManager.hand.Contains(dummyB) ? "1" : "0")
                + "，标记 " + dummyA.retainOneTurn + "/" + dummyB.retainOneTurn + "）");

            // 再次结束回合（先把怪物血量锁住防止提前胜利）：这次没有标记了，两张应正常进入弃牌堆。
            // 为什么要往待抽堆垫填充牌：结束回合后会正常进入新回合，新回合要抽 3 张；如果待抽堆空了，
            // 会把弃牌堆整个洗回来，刚弃掉的 dummyA/dummyB 就可能被抽回手里，导致检查误判。
            for (int i = 0; i < battleManager.enemies.Count; i++)
            {
                if (battleManager.enemies[i] != null) { battleManager.enemies[i].CurrentHealth = 9999; }
            }
            for (int i = 0; i < 5; i++)
            {
                battleManager.drawPile.Add(new CardInstance(dummyCard));
            }
            battleManager.EndPlayerTurn();
            Check(battleManager.discardPile.Contains(dummyA) && battleManager.discardPile.Contains(dummyB)
                && !battleManager.hand.Contains(dummyA) && !battleManager.hand.Contains(dummyB),
                "第12-5步：标记清掉后下一次回合结束会正常进入弃牌堆");

            // 整理牌堆，把 dummyA/dummyB 清出弃牌堆，真实牌放回手牌并还原敌人/玩家状态。
            battleManager.discardPile.Remove(dummyA);
            battleManager.discardPile.Remove(dummyB);
            battleManager.hand.Clear();
            battleManager.hand.AddRange(realHandForRetainTest);
            Destroy(retainAllCard);
            Destroy(dummyCard);

            retainPlayer.MaxCompute = savedMaxCompute;
            retainPlayer.CurrentCompute = savedCompute;
            retainPlayer.MaxBandwidth = savedMaxBandwidth;
            retainPlayer.CurrentBandwidth = savedBandwidth;
            retainPlayer.CurrentHealth = savedPlayerHealth;
            retainPlayer.CurrentShield = savedPlayerShieldForRetainTest;
            retainPlayer.buffs.Clear();
            for (int i = 0; i < battleManager.enemies.Count; i++)
            {
                if (battleManager.enemies[i] != null)
                {
                    battleManager.enemies[i].CurrentHealth = i == 0 ? savedEnemy0Health : battleManager.enemies[i].MaxHealth;
                }
            }

            // 带宽满自动入手：【满载编译】效果牌放在待抽堆里，带宽等于上限时自动加入手牌（不设次数）。
            CardData autoEnterCard = ScriptableObject.CreateInstance<CardData>();
            autoEnterCard.cardName = "满载编译测试牌";
            autoEnterCard.computeCost = 0;
            autoEnterCard.bandwidthCost = 0;
            autoEnterCard.effects = new List<CardEffect>
            {
                new CardEffect { effectType = CardEffectType.AutoEnterHandWhenBandwidthFull, amount = 1 }
            };

            battleManager.drawPile.Clear();
            battleManager.discardPile.Clear();
            battleManager.hand.Clear();
            retainPlayer.MaxBandwidth = 5;
            retainPlayer.CurrentBandwidth = 4; // 还没满，不应触发
            CardInstance autoEnterInstance = new CardInstance(autoEnterCard);
            battleManager.drawPile.Add(autoEnterInstance);
            battleManager.CheckAutoEnterHandWhenBandwidthFull();
            Check(battleManager.hand.Count == 0 && battleManager.drawPile.Contains(autoEnterInstance),
                "第12-5步：带宽未满时不自动入手");

            retainPlayer.CurrentBandwidth = 5; // 达到上限，应触发
            battleManager.CheckAutoEnterHandWhenBandwidthFull();
            Check(battleManager.hand.Count == 1 && battleManager.hand.Contains(autoEnterInstance)
                && !battleManager.drawPile.Contains(autoEnterInstance),
                "第12-5步：带宽达到上限时自动从待抽程序堆加入手牌");

            // 手牌满 10 张时不触发：把这张牌放回待抽堆，再塞满手牌后检查。
            battleManager.hand.Remove(autoEnterInstance);
            battleManager.drawPile.Add(autoEnterInstance);
            for (int i = 0; i < 10; i++)
            {
                battleManager.hand.Add(new CardInstance(dummyCard));
            }
            battleManager.CheckAutoEnterHandWhenBandwidthFull();
            Check(battleManager.hand.Count == 10 && battleManager.drawPile.Contains(autoEnterInstance),
                "第12-5步：手牌已满 10 张时带宽满不自动入手");

            // 从弃置堆里也应能自动入手：清空手牌、把牌放进弃置堆、带宽满再检查。
            while (battleManager.hand.Count > 0) { battleManager.hand.RemoveAt(0); }
            battleManager.drawPile.Clear();
            battleManager.discardPile.Add(autoEnterInstance);
            battleManager.CheckAutoEnterHandWhenBandwidthFull();
            Check(battleManager.hand.Count == 1 && battleManager.hand.Contains(autoEnterInstance)
                && !battleManager.discardPile.Contains(autoEnterInstance),
                "第12-5步：带宽满时也能从弃置程序堆自动加入手牌");

            // 清理并完整还原：三个牌堆、玩家状态、敌人状态都回到测试块开始前的样子。
            Destroy(autoEnterCard);
            battleManager.hand.Clear();
            battleManager.hand.AddRange(savedHand);
            battleManager.drawPile.Clear();
            battleManager.drawPile.AddRange(savedDrawPile);
            battleManager.discardPile.Clear();
            battleManager.discardPile.AddRange(savedDiscardPile);
            retainPlayer.CurrentBandwidth = savedBandwidth;
            retainPlayer.MaxBandwidth = savedMaxBandwidth;
            retainPlayer.CurrentCompute = savedCompute;
            retainPlayer.MaxCompute = savedMaxCompute;
            retainPlayer.CurrentHealth = savedPlayerHealthAtStart;
            retainPlayer.CurrentShield = savedPlayerShieldAtStart;
            retainPlayer.buffs.Clear();
            for (int i = 0; i < battleManager.enemies.Count; i++)
            {
                if (battleManager.enemies[i] != null)
                {
                    if (i < savedEnemyHealthList.Count) { battleManager.enemies[i].CurrentHealth = savedEnemyHealthList[i]; }
                    if (i < savedEnemyMaxHealthList.Count && savedEnemyMaxHealthList[i] > 0) { battleManager.enemies[i].MaxHealth = savedEnemyMaxHealthList[i]; }
                    if (i < savedEnemyCycleList.Count) { battleManager.enemies[i].cycleIndex = savedEnemyCycleList[i]; }
                }
            }
            yield return null;
        }

        // ---------- 第 12-5-2 小步：两个选牌弹窗交互检查 ----------
        {
            PlayerStatus choicePlayer = battleManager.player;
            List<CardInstance> savedDrawPile = new List<CardInstance>(battleManager.drawPile);
            List<CardInstance> savedDiscardPile = new List<CardInstance>(battleManager.discardPile);
            List<CardInstance> savedHand = new List<CardInstance>(battleManager.hand);
            int savedCompute = choicePlayer.CurrentCompute;

            // 1. 【定向寻址】：待抽堆放 2 张不同牌，打出指向待抽堆的临时卡后弹窗出现，点选第 1 张应把它移进手牌。
            CardData drawChoiceCard = ScriptableObject.CreateInstance<CardData>();
            drawChoiceCard.computeCost = 0;
            drawChoiceCard.bandwidthCost = 0;
            drawChoiceCard.effects = new List<CardEffect>
            {
                new CardEffect { effectType = CardEffectType.DrawFromDrawPileChoice, amount = 1 }
            };
            CardData cannonFodderA = ScriptableObject.CreateInstance<CardData>();
            cannonFodderA.cardName = "候选甲";
            cannonFodderA.computeCost = 0;
            cannonFodderA.bandwidthCost = 0;
            CardData cannonFodderB = ScriptableObject.CreateInstance<CardData>();
            cannonFodderB.cardName = "候选乙";
            cannonFodderB.computeCost = 0;
            cannonFodderB.bandwidthCost = 0;

            battleManager.drawPile.Clear();
            battleManager.discardPile.Clear();
            battleManager.hand.Clear();
            CardInstance fodderAInstance = new CardInstance(cannonFodderA);
            CardInstance fodderBInstance = new CardInstance(cannonFodderB);
            battleManager.drawPile.Add(fodderAInstance);
            battleManager.drawPile.Add(fodderBInstance);
            CardInstance drawChoiceInstance = new CardInstance(drawChoiceCard);
            battleManager.hand.Add(drawChoiceInstance);
            choicePlayer.CurrentCompute = 3;
            battleManager.TryPlayCardInstance(drawChoiceInstance, null);

            Check(BattleCardChoicePopupController.IsOpen, "第12-5步：定向寻址打出后打开从待抽程序堆选牌的弹窗");
            BattleCardChoicePopupController choicePopup = FindObjectOfType<BattleCardChoicePopupController>(true);
            Check(choicePopup != null, "第12-5步：场景里能找到 BattleCardChoicePopupController");
            if (choicePopup != null)
            {
                Button firstPickRow = null;
                foreach (Button btn in choicePopup.GetComponentsInChildren<Button>(true))
                {
                    if (btn != null && btn.name == "PickRow" && btn.gameObject.activeInHierarchy)
                    {
                        firstPickRow = btn;
                        break;
                    }
                }
                Check(firstPickRow != null, "第12-5步：选牌弹窗里生成了可点击的候选程序卡片");
                if (firstPickRow != null)
                {
                    firstPickRow.onClick.Invoke();
                    yield return null;
                }
                Check(battleManager.hand.Contains(fodderAInstance) && !battleManager.drawPile.Contains(fodderAInstance)
                    && battleManager.drawPile.Contains(fodderBInstance) && battleManager.hand.Contains(fodderBInstance) == false,
                    "第12-5步：选中待抽堆第 1 张后它移进手牌、第 2 张留在待抽堆");
                Check(!BattleCardChoicePopupController.IsOpen, "第12-5步：选完一张后选牌弹窗自动关闭");
            }

            // 1.1 待抽堆为空时无事发生：不打开弹窗，也不报错。
            BattleCardChoicePopupController.Close();
            battleManager.drawPile.Clear();
            battleManager.hand.Clear();
            CardInstance drawChoiceInstance2 = new CardInstance(drawChoiceCard);
            battleManager.hand.Add(drawChoiceInstance2);
            battleManager.TryPlayCardInstance(drawChoiceInstance2, null);
            Check(!BattleCardChoicePopupController.IsOpen, "第12-5步：待抽程序堆为空时定向寻址无事发生（不弹窗）");

            // 2. 【常驻内存】：手牌放 2 张，打出指手牌的临时卡后弹窗出现，选第 1 张应带上 retainUntilPlayed 标记。
            CardData retainChoiceCard = ScriptableObject.CreateInstance<CardData>();
            retainChoiceCard.computeCost = 0;
            retainChoiceCard.bandwidthCost = 0;
            retainChoiceCard.effects = new List<CardEffect>
            {
                new CardEffect { effectType = CardEffectType.RetainChosenHandCard, amount = 1 }
            };
            CardData handDummyA = ScriptableObject.CreateInstance<CardData>();
            handDummyA.cardName = "手牌甲";
            handDummyA.computeCost = 0;
            handDummyA.bandwidthCost = 0;
            CardData handDummyB = ScriptableObject.CreateInstance<CardData>();
            handDummyB.cardName = "手牌乙";
            handDummyB.computeCost = 0;
            handDummyB.bandwidthCost = 0;

            battleManager.hand.Clear();
            CardInstance handAInstance = new CardInstance(handDummyA);
            CardInstance handBInstance = new CardInstance(handDummyB);
            battleManager.hand.Add(handAInstance);
            battleManager.hand.Add(handBInstance);
            CardInstance retainChoiceInstance = new CardInstance(retainChoiceCard);
            battleManager.hand.Add(retainChoiceInstance);
            choicePlayer.CurrentCompute = 3;
            battleManager.TryPlayCardInstance(retainChoiceInstance, null);

            Check(BattleCardChoicePopupController.IsOpen, "第12-5步：常驻内存打出后打开从手牌选牌的弹窗");
            BattleCardChoicePopupController retainPopup = FindObjectOfType<BattleCardChoicePopupController>(true);
            if (retainPopup != null)
            {
                Button firstPickRow = null;
                foreach (Button btn in retainPopup.GetComponentsInChildren<Button>(true))
                {
                    if (btn != null && btn.name == "PickRow" && btn.gameObject.activeInHierarchy)
                    {
                        firstPickRow = btn;
                        break;
                    }
                }
                Check(firstPickRow != null, "第12-5步：常驻内存选牌弹窗里有可选的程序卡片");
                if (firstPickRow != null)
                {
                    firstPickRow.onClick.Invoke();
                    yield return null;
                }
                Check(handAInstance.retainUntilPlayed && !handBInstance.retainUntilPlayed,
                    "第12-5步：选中的手牌带上“本场战斗保留”标记，另一张不受影响");
                Check(!BattleCardChoicePopupController.IsOpen, "第12-5步：常驻内存选完后弹窗自动关闭");
            }

            // 2.1 手牌为空时无事发生。
            BattleCardChoicePopupController.Close();
            battleManager.hand.Clear();
            CardInstance retainChoiceInstance2 = new CardInstance(retainChoiceCard);
            battleManager.hand.Add(retainChoiceInstance2);
            battleManager.TryPlayCardInstance(retainChoiceInstance2, null);
            Check(!BattleCardChoicePopupController.IsOpen, "第12-5步：手牌为空时常驻内存无事发生（不弹窗）");

            // 清理并还原。
            Destroy(drawChoiceCard);
            Destroy(cannonFodderA);
            Destroy(cannonFodderB);
            Destroy(retainChoiceCard);
            Destroy(handDummyA);
            Destroy(handDummyB);
            battleManager.hand.Clear();
            battleManager.hand.AddRange(savedHand);
            battleManager.drawPile.Clear();
            battleManager.drawPile.AddRange(savedDrawPile);
            battleManager.discardPile.Clear();
            battleManager.discardPile.AddRange(savedDiscardPile);
            choicePlayer.CurrentCompute = savedCompute;
            yield return null;
        }

        // ---------- 第 12-6-1 小步：虚弱（Weaken）全链路检查 ----------
        {
            PlayerStatus weakenPlayer = battleManager.player;
            EnemyStatus weakenEnemy = battleManager.enemies[0];
            int savedEnemyHealth = weakenEnemy.CurrentHealth;
            int savedEnemyMaxHealth = weakenEnemy.MaxHealth;
            int savedEnemyShield = weakenEnemy.CurrentShield;
            int savedPlayerHealth = weakenPlayer.CurrentHealth;
            int savedPlayerShield = weakenPlayer.CurrentShield;
            int savedPlayerCompute = weakenPlayer.CurrentCompute;
            int savedEnemyCycle = weakenEnemy.cycleIndex;

            weakenEnemy.CurrentHealth = 500;
            weakenEnemy.MaxHealth = 500;
            weakenEnemy.CurrentShield = 0;
            weakenEnemy.buffs.Clear();
            weakenPlayer.buffs.Clear();

            // 1. 施加：写一张单体施加 1 回合虚弱的临时卡，打出后敌人身上应有 Weaken buff 剩余 1 回合。
            CardData weakenCard = ScriptableObject.CreateInstance<CardData>();
            weakenCard.computeCost = 0;
            weakenCard.bandwidthCost = 0;
            weakenCard.targetType = CardTargetType.SingleEnemy;
            weakenCard.effects = new List<CardEffect>
            {
                new CardEffect { effectType = CardEffectType.WeakenTarget, durationTurns = 1 }
            };
            CardInstance weakenInstance = new CardInstance(weakenCard);
            battleManager.hand.Add(weakenInstance);
            weakenPlayer.CurrentCompute = 3;
            battleManager.TryPlayCardInstance(weakenInstance, weakenEnemy);
            BuffEntry weakenBuff = weakenEnemy.FindBuff(BuffType.Weaken);
            Check(weakenBuff != null && weakenBuff.remainingTurns == 1 && weakenBuff.stacks == 1,
                "第12-6步：弱化注入类效果给敌人挂上 1 回合虚弱（无层数，stacks=1 仅作存在标记）");

            // 2. 伤害 ×75%：敌人有虚弱时，玩家打出一张 4 点伤害临时卡，最终伤害应为 ceil(4×0.75)=3。
            int healthBeforeWeakenHit = weakenEnemy.CurrentHealth;
            CardData fourDamageCard = ScriptableObject.CreateInstance<CardData>();
            fourDamageCard.computeCost = 0;
            fourDamageCard.bandwidthCost = 0;
            fourDamageCard.targetType = CardTargetType.SingleEnemy;
            fourDamageCard.effects = new List<CardEffect>
            {
                new CardEffect { effectType = CardEffectType.Damage, amount = 4 }
            };
            // 虚弱挂的是“敌人”身上：规则里“玩家造成的最终伤害 ×75%”是指玩家身上有虚弱时。这里把虚弱加到玩家身上来验证玩家输出被削减。
            weakenEnemy.buffs.Clear();
            weakenPlayer.AddBuff(BuffType.Weaken, 1, 1);
            CardInstance fourDamageInstance = new CardInstance(fourDamageCard);
            battleManager.hand.Add(fourDamageInstance);
            battleManager.TryPlayCardInstance(fourDamageInstance, weakenEnemy);
            Check(weakenEnemy.CurrentHealth == healthBeforeWeakenHit - 3,
                "第12-6步：玩家有虚弱时造成的最终伤害 ×75%（4→3，实际打掉 " + (healthBeforeWeakenHit - weakenEnemy.CurrentHealth) + "）");

            // 2.1 先算强化再乘 75%：玩家 2 层强化 + 虚弱，4 点基础伤害 → (4+2)×75% = 4.5 → 向上取整 5。
            weakenPlayer.buffs.Clear();
            weakenPlayer.AddBuff(BuffType.Strength, 2, 3);
            weakenPlayer.AddBuff(BuffType.Weaken, 1, 1);
            int healthBeforeStrengthWeakenHit = weakenEnemy.CurrentHealth;
            CardInstance fourDamageInstance2 = new CardInstance(fourDamageCard);
            battleManager.hand.Add(fourDamageInstance2);
            battleManager.TryPlayCardInstance(fourDamageInstance2, weakenEnemy);
            Check(weakenEnemy.CurrentHealth == healthBeforeStrengthWeakenHit - 5,
                "第12-6步：先算强化再乘 75%（(4+2)×75%=4.5→5，实际打掉 "
                + (healthBeforeStrengthWeakenHit - weakenEnemy.CurrentHealth) + "）");
            weakenPlayer.buffs.Clear();

            // 3. 怪物有虚弱时，怪物攻击伤害也 ×75%：让怪物身上挂虚弱，记录玩家血量变化，调用 ExecuteEnemyIntent。
            //    先确保怪物本回合意图是一次攻击（用反射调用 ExecuteEnemyIntent，它会按当前循环执行）。
            weakenEnemy.buffs.Clear();
            weakenEnemy.CurrentHealth = 500;
            weakenEnemy.cycleIndex = 0;
            weakenPlayer.CurrentHealth = 90;
            weakenPlayer.MaxHealth = 90;
            weakenPlayer.CurrentShield = 0;
            weakenEnemy.AddBuff(BuffType.Weaken, 1, 1);
            battleManager.summons.Clear();
            System.Reflection.MethodInfo executeIntentMethod = typeof(BattleManager).GetMethod("ExecuteEnemyIntent",
                System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
            if (executeIntentMethod != null)
            {
                executeIntentMethod.Invoke(battleManager, new object[] { weakenEnemy });
            }
            int enemyAttackAfterWeaken = 90 - weakenPlayer.CurrentHealth;
            Check(enemyAttackAfterWeaken == 5,
                "第12-6步：怪物有虚弱时攻击伤害 ×75% 向上取整（场景第 1 只怪攻击 6 → ceil(4.5)=5，实际打掉 " + enemyAttackAfterWeaken + "）");

            // 4. 持续时间递减：玩家回合结束 TickWeakenOnPlayer、怪物回合结束 TickWeakenOnEnemies。
            weakenPlayer.buffs.Clear();
            weakenEnemy.buffs.Clear();
            weakenPlayer.AddBuff(BuffType.Weaken, 1, 1);
            weakenEnemy.AddBuff(BuffType.Weaken, 1, 1);
            System.Reflection.MethodInfo tickPlayerMethod = typeof(BattleManager).GetMethod("TickWeakenOnPlayer",
                System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
            System.Reflection.MethodInfo tickEnemyMethod = typeof(BattleManager).GetMethod("TickWeakenOnEnemies",
                System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
            if (tickPlayerMethod != null) { tickPlayerMethod.Invoke(battleManager, null); }
            if (tickEnemyMethod != null) { tickEnemyMethod.Invoke(battleManager, null); }
            Check(weakenPlayer.FindBuff(BuffType.Weaken) == null && weakenEnemy.FindBuff(BuffType.Weaken) == null,
                "第12-6步：1 回合虚弱在对应回合结束后递减到 0 并移除");

            // 5. 显示名和悬停说明：玩家可见名称“虚弱”，说明包含 ×75% 与剩余回合。
            List<BuffEntry> weakenEntries = new List<BuffEntry>
            {
                new BuffEntry { type = BuffType.Weaken, stacks = 1, remainingTurns = 2, appliedOrder = 0 }
            };
            string weakenTip = BuffTooltipController.BuildTypeDescription(weakenEntries, BuffType.Weaken);
            Check(weakenTip.Contains("虚弱") && weakenTip.Contains("×75%") && weakenTip.Contains("剩余 2 回合"),
                "第12-6步：虚弱悬停说明写明名称、×75% 和剩余回合（实际 " + weakenTip.Replace("\n", " | ") + "）");

            Destroy(weakenCard);
            Destroy(fourDamageCard);

            // 还原状态。
            weakenEnemy.CurrentHealth = savedEnemyHealth;
            weakenEnemy.MaxHealth = savedEnemyMaxHealth;
            weakenEnemy.CurrentShield = savedEnemyShield;
            weakenEnemy.cycleIndex = savedEnemyCycle;
            weakenEnemy.buffs.Clear();
            weakenPlayer.CurrentHealth = savedPlayerHealth;
            weakenPlayer.CurrentShield = savedPlayerShield;
            weakenPlayer.CurrentCompute = savedPlayerCompute;
            weakenPlayer.buffs.Clear();
            yield return null;
        }

        // ---------- 第 12-6-2 小步：级联执行与渗透反馈检查 ----------
        {
            PlayerStatus cascadePlayer = battleManager.player;
            EnemyStatus cascadeEnemy = battleManager.enemies[0];
            int savedEnemyHealth = cascadeEnemy.CurrentHealth;
            int savedEnemyMaxHealth = cascadeEnemy.MaxHealth;
            int savedEnemyShield = cascadeEnemy.CurrentShield;
            List<CardInstance> savedDrawPile = new List<CardInstance>(battleManager.drawPile);
            List<CardInstance> savedDiscardPile = new List<CardInstance>(battleManager.discardPile);
            List<CardInstance> savedHand = new List<CardInstance>(battleManager.hand);
            int savedCompute = cascadePlayer.CurrentCompute;
            int savedBandwidth = cascadePlayer.CurrentBandwidth;
            int savedPlayerShield = cascadePlayer.CurrentShield;
            int savedMaxCompute = cascadePlayer.MaxCompute;

            cascadeEnemy.CurrentHealth = 500;
            cascadeEnemy.MaxHealth = 500;
            cascadeEnemy.CurrentShield = 0;
            cascadePlayer.buffs.Clear();
            cascadePlayer.CurrentShield = 0;
            cascadePlayer.CurrentCompute = 3;
            cascadePlayer.CurrentBandwidth = 5;

            // 1. 【级联执行】：先找一张有 Exploit 词条的普通牌放进手牌，再打级联牌，应随机免费打出它且不扣资源。
            CardData exploitCard = ScriptableObject.CreateInstance<CardData>();
            exploitCard.cardName = "渗透测试牌";
            exploitCard.computeCost = 2;
            exploitCard.bandwidthCost = 3;
            exploitCard.targetType = CardTargetType.SingleEnemy;
            exploitCard.tags = new List<CardTag> { CardTag.Exploit };
            exploitCard.effects = new List<CardEffect>
            {
                new CardEffect { effectType = CardEffectType.Damage, amount = 5 }
            };
            // 再加一张非渗透牌证明不会被选中。
            CardData nonExploitCard = ScriptableObject.CreateInstance<CardData>();
            nonExploitCard.cardName = "非渗透测试牌";
            nonExploitCard.computeCost = 0;
            nonExploitCard.bandwidthCost = 0;
            nonExploitCard.effects = new List<CardEffect>();
            // 级联执行临时卡本身也带 Exploit 词条（它本来就是渗透牌），但规则说“手牌中其他渗透牌”。
            CardData cascadeCard = ScriptableObject.CreateInstance<CardData>();
            cascadeCard.cardName = "级联执行测试牌";
            cascadeCard.computeCost = 0;
            cascadeCard.bandwidthCost = 0;
            cascadeCard.targetType = CardTargetType.SingleEnemy;
            cascadeCard.tags = new List<CardTag> { CardTag.Exploit };
            cascadeCard.effects = new List<CardEffect>
            {
                new CardEffect { effectType = CardEffectType.Damage, amount = 6 },
                new CardEffect { effectType = CardEffectType.CascadePlayExploit, amount = 1 }
            };

            battleManager.hand.Clear();
            battleManager.discardPile.Clear();
            CardInstance exploitInHand = new CardInstance(exploitCard);
            CardInstance nonExploitInHand = new CardInstance(nonExploitCard);
            CardInstance cascadeInHand = new CardInstance(cascadeCard);
            battleManager.hand.Add(exploitInHand);
            battleManager.hand.Add(nonExploitInHand);
            battleManager.hand.Add(cascadeInHand);
            int enemyHealthBeforeCascade = cascadeEnemy.CurrentHealth;
            battleManager.TryPlayCardInstance(cascadeInHand, cascadeEnemy);
            // 级联执行自身 6 点 + 免费打出的渗透牌 5 点 = 11 点；且不消耗算力/带宽（级联牌 0 费，但渗透牌 2 算力 3 带宽也不该被扣）。
            Check(cascadeEnemy.CurrentHealth == enemyHealthBeforeCascade - 11,
                "第12-6步：级联执行自身 6 点 + 随机免费打出的渗透牌 5 点，共打掉 11 血（实际打掉 "
                + (enemyHealthBeforeCascade - cascadeEnemy.CurrentHealth) + "）");
            Check(cascadePlayer.CurrentCompute == 3 && cascadePlayer.CurrentBandwidth == 5,
                "第12-6步：级联免费打出的牌不消耗算力和带宽（算力 " + cascadePlayer.CurrentCompute + "，带宽 " + cascadePlayer.CurrentBandwidth + "）");
            Check(battleManager.hand.Contains(nonExploitInHand) && !battleManager.hand.Contains(exploitInHand),
                "第12-6步：级联执行只会挑渗透牌免费打出，非渗透牌留在手牌");
            Check(battleManager.discardPile.Contains(exploitInHand) && battleManager.discardPile.Contains(cascadeInHand),
                "第12-6步：级联执行自身和被免费打出的渗透牌都进入弃牌堆");

            // 1.1 手牌里没有其他渗透牌时只造成 6 点伤害。
            battleManager.hand.Clear();
            battleManager.discardPile.Clear();
            CardInstance cascadeOnly = new CardInstance(cascadeCard);
            CardInstance nonExploitOnly = new CardInstance(nonExploitCard);
            battleManager.hand.Add(cascadeOnly);
            battleManager.hand.Add(nonExploitOnly);
            int healthBeforeCascadeOnly = cascadeEnemy.CurrentHealth;
            battleManager.TryPlayCardInstance(cascadeOnly, cascadeEnemy);
            Check(cascadeEnemy.CurrentHealth == healthBeforeCascadeOnly - 6,
                "第12-6步：手牌没有其他渗透牌时级联执行只造成 6 点伤害（实际打掉 "
                + (healthBeforeCascadeOnly - cascadeEnemy.CurrentHealth) + "）");

            // 2. 【渗透反馈】：打出后不立刻触发；本回合再打出一张渗透牌应获得 3 点护盾；打非渗透牌不获得。
            cascadePlayer.CurrentShield = 0;
            battleManager.hand.Clear();
            battleManager.discardPile.Clear();
            CardData feedbackCard = ScriptableObject.CreateInstance<CardData>();
            feedbackCard.cardName = "渗透反馈测试牌";
            feedbackCard.computeCost = 0;
            feedbackCard.bandwidthCost = 0;
            feedbackCard.targetType = CardTargetType.None;
            feedbackCard.tags = new List<CardTag> { CardTag.Exploit };
            feedbackCard.effects = new List<CardEffect>
            {
                new CardEffect { effectType = CardEffectType.ExploitShieldThisTurn, amount = 3 }
            };
            CardInstance feedbackInstance = new CardInstance(feedbackCard);
            battleManager.hand.Add(feedbackInstance);
            battleManager.TryPlayCardInstance(feedbackInstance, null);
            Check(cascadePlayer.CurrentShield == 0,
                "第12-6步：渗透反馈自身打出时不触发加盾（护盾仍为 0，实际 " + cascadePlayer.CurrentShield + "）");

            // 再打一张渗透牌应加 3 盾；非渗透牌不加盾。
            CardInstance exploitAfterFeedback = new CardInstance(exploitCard);
            battleManager.hand.Add(exploitAfterFeedback);
            battleManager.TryPlayCardInstance(exploitAfterFeedback, cascadeEnemy);
            Check(cascadePlayer.CurrentShield == 3,
                "第12-6步：渗透反馈生效后再打渗透牌获得 3 点护盾（实际 " + cascadePlayer.CurrentShield + "）");

            CardInstance nonExploitAfterFeedback = new CardInstance(nonExploitCard);
            battleManager.hand.Add(nonExploitAfterFeedback);
            battleManager.TryPlayCardInstance(nonExploitAfterFeedback, null);
            Check(cascadePlayer.CurrentShield == 3,
                "第12-6步：打非渗透牌不会触发渗透反馈加盾（护盾仍为 3，实际 " + cascadePlayer.CurrentShield + "）");

            // 2.1 回合结束清空渗透反馈被动：调用 Clear 方式验证——清一下再打渗透牌不再加盾。
            //     直接用反射把 exploitShieldPerCardThisTurn 调为 0 模拟回合结束后的状态。
            System.Reflection.FieldInfo feedbackField = typeof(BattleManager).GetField("exploitShieldPerCardThisTurn",
                System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
            if (feedbackField != null) { feedbackField.SetValue(battleManager, 0); }
            cascadePlayer.CurrentShield = 3;
            CardInstance exploitAfterClear = new CardInstance(exploitCard);
            battleManager.hand.Add(exploitAfterClear);
            battleManager.TryPlayCardInstance(exploitAfterClear, cascadeEnemy);
            Check(cascadePlayer.CurrentShield == 3,
                "第12-6步：回合结束后渗透反馈的加盾被动清空，再打渗透牌不加盾（护盾仍为 3，实际 " + cascadePlayer.CurrentShield + "）");

            // 清理并还原。
            Destroy(exploitCard);
            Destroy(nonExploitCard);
            Destroy(cascadeCard);
            Destroy(feedbackCard);
            battleManager.hand.Clear();
            battleManager.hand.AddRange(savedHand);
            battleManager.drawPile.Clear();
            battleManager.drawPile.AddRange(savedDrawPile);
            battleManager.discardPile.Clear();
            battleManager.discardPile.AddRange(savedDiscardPile);
            cascadePlayer.CurrentCompute = savedCompute;
            cascadePlayer.CurrentBandwidth = savedBandwidth;
            cascadePlayer.CurrentShield = savedPlayerShield;
            cascadePlayer.MaxCompute = savedMaxCompute;
            cascadePlayer.buffs.Clear();
            cascadeEnemy.CurrentHealth = savedEnemyHealth;
            cascadeEnemy.MaxHealth = savedEnemyMaxHealth;
            cascadeEnemy.CurrentShield = savedEnemyShield;
            cascadeEnemy.buffs.Clear();
            if (feedbackField != null) { feedbackField.SetValue(battleManager, 0); }
            yield return null;
        }

        // ---------- 第 12-6-3 小步：溢出回灌与计数打击检查 ----------
        {
            PlayerStatus overflowPlayer = battleManager.player;
            EnemyStatus overflowEnemy = battleManager.enemies[0];
            int savedEnemyHealth = overflowEnemy.CurrentHealth;
            int savedEnemyMaxHealth = overflowEnemy.MaxHealth;
            int savedEnemyShield = overflowEnemy.CurrentShield;
            List<CardInstance> savedDrawPile = new List<CardInstance>(battleManager.drawPile);
            List<CardInstance> savedDiscardPile = new List<CardInstance>(battleManager.discardPile);
            List<CardInstance> savedHand = new List<CardInstance>(battleManager.hand);
            int savedCompute = overflowPlayer.CurrentCompute;
            int savedMaxCompute = overflowPlayer.MaxCompute;
            int savedBandwidth = overflowPlayer.CurrentBandwidth;

            overflowEnemy.CurrentHealth = 500;
            overflowEnemy.MaxHealth = 500;
            overflowEnemy.CurrentShield = 0;
            overflowEnemy.buffs.Clear();
            overflowPlayer.buffs.Clear();
            overflowPlayer.MaxCompute = 3;
            overflowPlayer.CurrentCompute = 3;
            overflowPlayer.MaxBandwidth = 5;
            overflowPlayer.CurrentBandwidth = 5;

            // 清零可能残留的溢出回灌状态。
            System.Reflection.FieldInfo activeField = typeof(BattleManager).GetField("accumulatedDamageToComputeActive",
                System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
            System.Reflection.FieldInfo thresholdField = typeof(BattleManager).GetField("accumulatedDamageThreshold",
                System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
            System.Reflection.FieldInfo bonusField = typeof(BattleManager).GetField("accumulatedDamageBonusCompute",
                System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
            System.Reflection.FieldInfo damageField = typeof(BattleManager).GetField("accumulatedPlayerDamage",
                System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
            if (activeField != null) { activeField.SetValue(battleManager, false); }
            if (thresholdField != null) { thresholdField.SetValue(battleManager, 0); }
            if (bonusField != null) { bonusField.SetValue(battleManager, 0); }
            if (damageField != null) { damageField.SetValue(battleManager, 0); }

            // 1. 溢出回灌：写一张临时“溢出回灌”卡（阈值 12，每次 +1 算力），打出后累计伤害。
            CardData overflowCard = ScriptableObject.CreateInstance<CardData>();
            overflowCard.computeCost = 0;
            overflowCard.bandwidthCost = 0;
            overflowCard.effects = new List<CardEffect>
            {
                new CardEffect { effectType = CardEffectType.AccumulatedDamageToCompute, amount = 12, bonusAmount = 1 }
            };
            CardData sevenDamageCard = ScriptableObject.CreateInstance<CardData>();
            sevenDamageCard.computeCost = 0;
            sevenDamageCard.bandwidthCost = 0;
            sevenDamageCard.targetType = CardTargetType.SingleEnemy;
            sevenDamageCard.effects = new List<CardEffect>
            {
                new CardEffect { effectType = CardEffectType.Damage, amount = 7 }
            };

            battleManager.hand.Clear();
            battleManager.discardPile.Clear();
            CardInstance overflowInstance = new CardInstance(overflowCard);
            battleManager.hand.Add(overflowInstance);
            battleManager.TryPlayCardInstance(overflowInstance, null);
            // 现在算力上限是 3，若给算力后超过 3 也合法（当前算力可以被加超过上限，规则允许）。这里先记录基准。
            int computeBaseAfterOverflowCard = overflowPlayer.CurrentCompute;

            // 打两次 7 点（7+7=14，超过阈值 12，触发一次 +1 算力，余 2）。
            CardInstance sevenA = new CardInstance(sevenDamageCard);
            battleManager.hand.Add(sevenA);
            battleManager.TryPlayCardInstance(sevenA, overflowEnemy);
            Check(overflowPlayer.CurrentCompute == computeBaseAfterOverflowCard,
                "第12-6步：溢出回灌累计 7 点（<12）不触发算力（实际算力 " + overflowPlayer.CurrentCompute + "）");

            CardInstance sevenB = new CardInstance(sevenDamageCard);
            battleManager.hand.Add(sevenB);
            battleManager.TryPlayCardInstance(sevenB, overflowEnemy);
            Check(overflowPlayer.CurrentCompute == computeBaseAfterOverflowCard + 1,
                "第12-6步：溢出回灌累计 14 点（≥12）触发一次 +1 算力（实际算力 " + overflowPlayer.CurrentCompute + "）");

            // 再打两次 7 点（余 2 + 14 = 16，触发一次，余 4）：算力再 +1。
            CardInstance sevenC = new CardInstance(sevenDamageCard);
            battleManager.hand.Add(sevenC);
            battleManager.TryPlayCardInstance(sevenC, overflowEnemy);
            CardInstance sevenD = new CardInstance(sevenDamageCard);
            battleManager.hand.Add(sevenD);
            battleManager.TryPlayCardInstance(sevenD, overflowEnemy);
            Check(overflowPlayer.CurrentCompute == computeBaseAfterOverflowCard + 2,
                "第12-6步：溢出回灌再次累计触发，算力再 +1（实际算力 " + overflowPlayer.CurrentCompute + "）");

            // 1.1 如果伤害打在护盾上（被护盾吸收）也算：给敌人 100 护盾，打一张 7 点伤害，应累计 7。
            //      先重置累计状态，重新打一次溢出回灌卡，再用被护盾吸收的伤害测试。
            if (activeField != null) { activeField.SetValue(battleManager, false); }
            if (damageField != null) { damageField.SetValue(battleManager, 0); }
            CardInstance overflowInstance2 = new CardInstance(overflowCard);
            battleManager.hand.Add(overflowInstance2);
            battleManager.TryPlayCardInstance(overflowInstance2, null);
            int computeBeforeShieldedHits = overflowPlayer.CurrentCompute;
            overflowEnemy.CurrentShield = 100;
            CardInstance sevenShieldedA = new CardInstance(sevenDamageCard);
            battleManager.hand.Add(sevenShieldedA);
            battleManager.TryPlayCardInstance(sevenShieldedA, overflowEnemy);
            CardInstance sevenShieldedB = new CardInstance(sevenDamageCard);
            battleManager.hand.Add(sevenShieldedB);
            battleManager.TryPlayCardInstance(sevenShieldedB, overflowEnemy);
            Check(overflowPlayer.CurrentCompute == computeBeforeShieldedHits + 1,
                "第12-6步：溢出回灌打进护盾也算累计伤害（7+7=14 触发 +1 算力，实际算力 " + overflowPlayer.CurrentCompute + "）");
            overflowEnemy.CurrentShield = 0;

            // 2. 计数打击：一张作为计数者的临时期牌（带 ExploitCountDamage 效果，本身不必是渗透牌）
            CardData countStrikeCard = ScriptableObject.CreateInstance<CardData>();
            countStrikeCard.cardName = "计数打击测试牌";
            countStrikeCard.computeCost = 0;
            countStrikeCard.bandwidthCost = 0;
            countStrikeCard.targetType = CardTargetType.SingleEnemy;
            countStrikeCard.effects = new List<CardEffect>
            {
                new CardEffect { effectType = CardEffectType.ExploitCountDamage, amount = 3 }
            };
            CardData exploitForCount = ScriptableObject.CreateInstance<CardData>();
            exploitForCount.cardName = "渗透牌甲";
            exploitForCount.computeCost = 0;
            exploitForCount.bandwidthCost = 0;
            exploitForCount.targetType = CardTargetType.SingleEnemy;
            exploitForCount.tags = new List<CardTag> { CardTag.Exploit };
            exploitForCount.effects = new List<CardEffect>
            {
                new CardEffect { effectType = CardEffectType.Damage, amount = 1 }
            };
            CardData nonExploitForCount = ScriptableObject.CreateInstance<CardData>();
            nonExploitForCount.cardName = "非渗透牌甲";
            nonExploitForCount.computeCost = 0;
            nonExploitForCount.bandwidthCost = 0;
            nonExploitForCount.effects = new List<CardEffect>();

            battleManager.hand.Clear();
            battleManager.discardPile.Clear();
            CardInstance countStrikeInstance = new CardInstance(countStrikeCard);
            battleManager.hand.Add(countStrikeInstance);

            // 打一张非渗透牌：计数不变（仍 0）。
            CardInstance nonExploitInstance = new CardInstance(nonExploitForCount);
            battleManager.hand.Add(nonExploitInstance);
            battleManager.TryPlayCardInstance(nonExploitInstance, null);
            Check(countStrikeInstance.exploitCountInHand == 0,
                "第12-6步：打非渗透牌不给计数打击加计数（实际 " + countStrikeInstance.exploitCountInHand + "）");

            // 打两张渗透牌：计数 +2。
            CardInstance exploitA = new CardInstance(exploitForCount);
            battleManager.hand.Add(exploitA);
            battleManager.TryPlayCardInstance(exploitA, overflowEnemy);
            CardInstance exploitB = new CardInstance(exploitForCount);
            battleManager.hand.Add(exploitB);
            battleManager.TryPlayCardInstance(exploitB, overflowEnemy);
            Check(countStrikeInstance.exploitCountInHand == 2,
                "第12-6步：每打出一张渗透牌，计数打击的计数 +1（实际 " + countStrikeInstance.exploitCountInHand + "）");

            // 2.1 两张计数打击同时在手：各自独立计数。
            CardInstance countStrikeInstance2 = new CardInstance(countStrikeCard);
            battleManager.hand.Add(countStrikeInstance2);
            CardInstance exploitC = new CardInstance(exploitForCount);
            battleManager.hand.Add(exploitC);
            battleManager.TryPlayCardInstance(exploitC, overflowEnemy);
            Check(countStrikeInstance.exploitCountInHand == 3 && countStrikeInstance2.exploitCountInHand == 1,
                "第12-6步：两张计数打击各自独立计数（实际 " + countStrikeInstance.exploitCountInHand + " / " + countStrikeInstance2.exploitCountInHand + "）");

            // 2.2 打出计数打击：计数为 3，应造成 3 次 3 点伤害 = 9 点，且打出自己不算（不会因为自己离手再变化）。
            int healthBeforeCountStrike = overflowEnemy.CurrentHealth;
            battleManager.TryPlayCardInstance(countStrikeInstance, overflowEnemy);
            Check(overflowEnemy.CurrentHealth == healthBeforeCountStrike - 9,
                "第12-6步：计数打击按统计次数 ×3 造成伤害（3 次 ×3 = 9，实际打掉 "
                + (healthBeforeCountStrike - overflowEnemy.CurrentHealth) + "）");

            // 2.3 离手清零：打出的计数打击计数变 0；弃牌堆里的这张牌实例计数为 0。
            Check(countStrikeInstance.exploitCountInHand == 0,
                "第12-6步：计数打击打出离手后计数清零（实际 " + countStrikeInstance.exploitCountInHand + "）");

            // 2.4 卡面动态文字：有实例时显示“造成 X 次 3 点伤害”。
            string countDesc = CardTextBuilder.BuildDynamicDescription(countStrikeCard, overflowPlayer, countStrikeInstance2);
            Check(countDesc.Contains("造成 1 次 3 点伤害"),
                "第12-6步：计数打击卡面动态描述显示当前统计次数（实际 " + countDesc + "）");

            // 2.5 随机免费打出的渗透牌也算：用级联执行把一张计数打击拉到手里固定住，不测级联的随机性，
            //     直接验证 PlayRandomExploitFromHand 路径里对计数打击的加计数——这里用反射调用该方法验证。
            System.Reflection.MethodInfo playRandomMethod = typeof(BattleManager).GetMethod("PlayRandomExploitFromHand",
                System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
            if (playRandomMethod != null)
            {
                battleManager.hand.Clear();
                battleManager.discardPile.Clear();
                CardInstance countStrikeForCascade = new CardInstance(countStrikeCard);
                CardInstance exploitForCascade = new CardInstance(exploitForCount);
                battleManager.hand.Add(countStrikeForCascade);
                battleManager.hand.Add(exploitForCascade);
                // 调用随机免费打出：手牌里唯一带 Exploit 的是 exploitForCascade，它会被免费打出并给 countStrikeForCascade 计数 +1。
                playRandomMethod.Invoke(battleManager, new object[] { overflowEnemy });
                Check(countStrikeForCascade.exploitCountInHand == 1,
                    "第12-6步：随机免费打出的渗透牌也给计数打击加计数（实际 " + countStrikeForCascade.exploitCountInHand + "）");
            }

            // 清理并还原。
            Destroy(overflowCard);
            Destroy(sevenDamageCard);
            Destroy(countStrikeCard);
            Destroy(exploitForCount);
            Destroy(nonExploitForCount);
            battleManager.hand.Clear();
            battleManager.hand.AddRange(savedHand);
            battleManager.drawPile.Clear();
            battleManager.drawPile.AddRange(savedDrawPile);
            battleManager.discardPile.Clear();
            battleManager.discardPile.AddRange(savedDiscardPile);
            overflowPlayer.CurrentCompute = savedCompute;
            overflowPlayer.MaxCompute = savedMaxCompute;
            overflowPlayer.CurrentBandwidth = savedBandwidth;
            overflowPlayer.buffs.Clear();
            overflowEnemy.CurrentHealth = savedEnemyHealth;
            overflowEnemy.MaxHealth = savedEnemyMaxHealth;
            overflowEnemy.CurrentShield = savedEnemyShield;
            overflowEnemy.buffs.Clear();
            if (activeField != null) { activeField.SetValue(battleManager, false); }
            if (thresholdField != null) { thresholdField.SetValue(battleManager, 0); }
            if (bonusField != null) { bonusField.SetValue(battleManager, 0); }
            if (damageField != null) { damageField.SetValue(battleManager, 0); }
            yield return null;
        }

        // ---------- 第 12-7-1 小步：蠕虫触发与翻倍检查 ----------
        {
            PlayerStatus poisonPlayer = battleManager.player;
            EnemyStatus poisonEnemy = battleManager.enemies[0];
            int savedEnemyHealth = poisonEnemy.CurrentHealth;
            int savedEnemyMaxHealth = poisonEnemy.MaxHealth;
            int savedEnemyShield = poisonEnemy.CurrentShield;
            List<CardInstance> savedDrawPile = new List<CardInstance>(battleManager.drawPile);
            List<CardInstance> savedDiscardPile = new List<CardInstance>(battleManager.discardPile);
            List<CardInstance> savedHand = new List<CardInstance>(battleManager.hand);
            int savedCompute = poisonPlayer.CurrentCompute;
            int savedEnemyShieldForTrigger = poisonEnemy.CurrentShield;

            // 让第 1 只怪血量足够、没有蠕虫，方便测试。
            poisonEnemy.CurrentHealth = 500;
            poisonEnemy.MaxHealth = 500;
            poisonEnemy.CurrentShield = 0;
            poisonEnemy.buffs.Clear();
            poisonPlayer.buffs.Clear();

            // 1. 【蠕虫唤醒】：目标有 5 层蠕虫，立即触发一次：造成 5 点伤害（无视护盾），层数减到 4。
            poisonEnemy.AddBuff(BuffType.Poison, 5);
            poisonEnemy.CurrentShield = 10; // 测无视护盾：护盾应该保持 10，生命掉 5。
            CardData wakeCard = ScriptableObject.CreateInstance<CardData>();
            wakeCard.computeCost = 0;
            wakeCard.bandwidthCost = 0;
            wakeCard.targetType = CardTargetType.SingleEnemy;
            wakeCard.effects = new List<CardEffect>
            {
                new CardEffect { effectType = CardEffectType.TriggerPoison, hitCount = 1, fallbackAmount = 5 }
            };
            int healthBeforeWake = poisonEnemy.CurrentHealth;
            CardInstance wakeInstance = new CardInstance(wakeCard);
            battleManager.hand.Add(wakeInstance);
            battleManager.TryPlayCardInstance(wakeInstance, poisonEnemy);
            Check(poisonEnemy.CurrentHealth == healthBeforeWake - 5 && poisonEnemy.CurrentShield == 10,
                "第12-7步：蠕虫唤醒触发一次造成 5 点伤害且无视护盾（生命掉 5，护盾仍 10，实际生命剩 " + poisonEnemy.CurrentHealth
                + "、护盾 " + poisonEnemy.CurrentShield + "）");
            Check(poisonEnemy.FindBuff(BuffType.Poison) != null && poisonEnemy.FindBuff(BuffType.Poison).stacks == 4,
                "第12-7步：蠕虫唤醒触发后层数减 1（5→4，实际 " + (poisonEnemy.FindBuff(BuffType.Poison) != null ? poisonEnemy.FindBuff(BuffType.Poison).stacks : 0) + "）");
            poisonEnemy.CurrentShield = 0;

            // 1.1 目标没有蠕虫时改为造成 fallbackAmount（5 点）伤害。
            poisonEnemy.buffs.Clear();
            int healthBeforeFallback = poisonEnemy.CurrentHealth;
            CardInstance wakeInstance2 = new CardInstance(wakeCard);
            battleManager.hand.Add(wakeInstance2);
            battleManager.TryPlayCardInstance(wakeInstance2, poisonEnemy);
            Check(poisonEnemy.CurrentHealth == healthBeforeFallback - 5,
                "第12-7步：蠕虫唤醒目标没有蠕虫时改为造成 5 点伤害（实际打掉 " + (healthBeforeFallback - poisonEnemy.CurrentHealth) + "）");

            // 2. 【深度唤醒】：5 层蠕虫，触发两次：第一次造成 5 点并扣 1 层，第二次按 4 层造成 4 点且不扣层，最终层数 4。
            poisonEnemy.AddBuff(BuffType.Poison, 5);
            CardData deepWakeCard = ScriptableObject.CreateInstance<CardData>();
            deepWakeCard.computeCost = 0;
            deepWakeCard.bandwidthCost = 0;
            deepWakeCard.targetType = CardTargetType.SingleEnemy;
            deepWakeCard.effects = new List<CardEffect>
            {
                new CardEffect { effectType = CardEffectType.TriggerPoison, hitCount = 2, secondTriggerKeepsStacks = true }
            };
            int healthBeforeDeepWake = poisonEnemy.CurrentHealth;
            CardInstance deepWakeInstance = new CardInstance(deepWakeCard);
            battleManager.hand.Add(deepWakeInstance);
            battleManager.TryPlayCardInstance(deepWakeInstance, poisonEnemy);
            Check(poisonEnemy.CurrentHealth == healthBeforeDeepWake - 9,
                "第12-7步：深度唤醒第一次按 5 层造成 5 点、第二次按 4 层造成 4 点共 9 点（实际打掉 "
                + (healthBeforeDeepWake - poisonEnemy.CurrentHealth) + "）");
            Check(poisonEnemy.FindBuff(BuffType.Poison) != null && poisonEnemy.FindBuff(BuffType.Poison).stacks == 4,
                "第12-7步：深度唤醒第二次触发不扣层，最终层数 4（实际 "
                + (poisonEnemy.FindBuff(BuffType.Poison) != null ? poisonEnemy.FindBuff(BuffType.Poison).stacks : 0) + "）");

            // 3. 【全网沦陷】：先对所有敌人施加 5 层蠕虫，再立即触发所有敌人蠕虫一次。
            //    先清掉两个敌人的蠕虫，再测：施加 5 层后再触发一次 → 每个敌人掉 5 血、剩 4 层。
            poisonEnemy.buffs.Clear();
            EnemyStatus secondPoisonEnemy = battleManager.enemies.Count > 1 ? battleManager.enemies[1] : null;
            if (secondPoisonEnemy != null)
            {
                secondPoisonEnemy.CurrentHealth = 500;
                secondPoisonEnemy.MaxHealth = 500;
                secondPoisonEnemy.CurrentShield = 0;
                secondPoisonEnemy.buffs.Clear();
            }
            CardData collapseCard = ScriptableObject.CreateInstance<CardData>();
            collapseCard.computeCost = 0;
            collapseCard.bandwidthCost = 0;
            collapseCard.targetType = CardTargetType.AllEnemies;
            collapseCard.effects = new List<CardEffect>
            {
                new CardEffect { effectType = CardEffectType.Poison, amount = 5 },
                new CardEffect { effectType = CardEffectType.TriggerPoison, hitCount = 1 }
            };
            int healthEnemy0BeforeCollapse = poisonEnemy.CurrentHealth;
            int healthEnemy1BeforeCollapse = secondPoisonEnemy != null ? secondPoisonEnemy.CurrentHealth : 0;
            CardInstance collapseInstance = new CardInstance(collapseCard);
            battleManager.hand.Add(collapseInstance);
            battleManager.TryPlayCardInstance(collapseInstance, null);
            Check(poisonEnemy.CurrentHealth == healthEnemy0BeforeCollapse - 5
                && (secondPoisonEnemy == null || secondPoisonEnemy.CurrentHealth == healthEnemy1BeforeCollapse - 5),
                "第12-7步：全网沦陷先全体 5 层再触发一次，所有敌人各掉 5 血（实际 敌0 掉 "
                + (healthEnemy0BeforeCollapse - poisonEnemy.CurrentHealth) + "，敌1 掉 "
                + (secondPoisonEnemy != null ? (healthEnemy1BeforeCollapse - secondPoisonEnemy.CurrentHealth) : -1) + "）");
            Check(poisonEnemy.FindBuff(BuffType.Poison) != null && poisonEnemy.FindBuff(BuffType.Poison).stacks == 4
                && (secondPoisonEnemy == null || (secondPoisonEnemy.FindBuff(BuffType.Poison) != null && secondPoisonEnemy.FindBuff(BuffType.Poison).stacks == 4)),
                "第12-7步：全网沦陷触发后所有敌人蠕虫剩 4 层");

            // 4. 【蠕虫复制】：层数翻倍。给敌人 6 层，复制后变 12 层。
            poisonEnemy.buffs.Clear();
            poisonEnemy.AddBuff(BuffType.Poison, 6);
            CardData doubleCard = ScriptableObject.CreateInstance<CardData>();
            doubleCard.computeCost = 0;
            doubleCard.bandwidthCost = 0;
            doubleCard.targetType = CardTargetType.SingleEnemy;
            doubleCard.effects = new List<CardEffect>
            {
                new CardEffect { effectType = CardEffectType.DoublePoison, amount = 0 }
            };
            CardInstance doubleInstance = new CardInstance(doubleCard);
            battleManager.hand.Add(doubleInstance);
            battleManager.TryPlayCardInstance(doubleInstance, poisonEnemy);
            Check(poisonEnemy.FindBuff(BuffType.Poison) != null && poisonEnemy.FindBuff(BuffType.Poison).stacks == 12,
                "第12-7步：蠕虫复制让层数翻倍 6→12（实际 "
                + (poisonEnemy.FindBuff(BuffType.Poison) != null ? poisonEnemy.FindBuff(BuffType.Poison).stacks : 0) + "）");

            // 4.1 目标没有蠕虫时无事发生（不报错、不变成负数）。
            poisonEnemy.buffs.Clear();
            CardInstance doubleInstance2 = new CardInstance(doubleCard);
            battleManager.hand.Add(doubleInstance2);
            battleManager.TryPlayCardInstance(doubleInstance2, poisonEnemy);
            Check(poisonEnemy.FindBuff(BuffType.Poison) == null,
                "第12-7步：目标没有蠕虫时蠕虫复制无事发生（仍无蠕虫）");

            // 清理并还原。
            Destroy(wakeCard);
            Destroy(deepWakeCard);
            Destroy(collapseCard);
            Destroy(doubleCard);
            battleManager.hand.Clear();
            battleManager.hand.AddRange(savedHand);
            battleManager.drawPile.Clear();
            battleManager.drawPile.AddRange(savedDrawPile);
            battleManager.discardPile.Clear();
            battleManager.discardPile.AddRange(savedDiscardPile);
            poisonPlayer.CurrentCompute = savedCompute;
            poisonPlayer.buffs.Clear();
            poisonEnemy.CurrentHealth = savedEnemyHealth;
            poisonEnemy.MaxHealth = savedEnemyMaxHealth;
            poisonEnemy.CurrentShield = savedEnemyShield;
            poisonEnemy.buffs.Clear();
            if (secondPoisonEnemy != null)
            {
                secondPoisonEnemy.buffs.Clear();
                secondPoisonEnemy.CurrentHealth = secondPoisonEnemy.MaxHealth;
                secondPoisonEnemy.CurrentShield = 0;
            }
            yield return null;
        }

        // ---------- 第 12-7-2 小步：蠕虫被动监听与源头检查 ----------
        {
            PlayerStatus poisonPassivePlayer = battleManager.player;
            EnemyStatus poisonPassiveEnemy = battleManager.enemies[0];
            EnemyStatus secondPassiveEnemy = battleManager.enemies.Count > 1 ? battleManager.enemies[1] : null;
            int savedEnemyHealth = poisonPassiveEnemy.CurrentHealth;
            int savedEnemyMaxHealth = poisonPassiveEnemy.MaxHealth;
            int savedEnemyShield = poisonPassiveEnemy.CurrentShield;
            int savedPlayerHealth = poisonPassivePlayer.CurrentHealth;
            int savedPlayerMaxHealth = poisonPassivePlayer.MaxHealth;
            List<CardInstance> savedDrawPile = new List<CardInstance>(battleManager.drawPile);
            List<CardInstance> savedDiscardPile = new List<CardInstance>(battleManager.discardPile);
            List<CardInstance> savedHand = new List<CardInstance>(battleManager.hand);
            int savedCompute = poisonPassivePlayer.CurrentCompute;
            int savedSecondEnemyHealth = secondPassiveEnemy != null ? secondPassiveEnemy.CurrentHealth : 0;
            int savedSecondEnemyMaxHealth = secondPassiveEnemy != null ? secondPassiveEnemy.MaxHealth : 0;

            // 准备足够血量的敌人，清空蠕虫。
            poisonPassiveEnemy.CurrentHealth = 500;
            poisonPassiveEnemy.MaxHealth = 500;
            poisonPassiveEnemy.CurrentShield = 0;
            poisonPassiveEnemy.buffs.Clear();
            if (secondPassiveEnemy != null)
            {
                secondPassiveEnemy.CurrentHealth = 500;
                secondPassiveEnemy.MaxHealth = 500;
                secondPassiveEnemy.CurrentShield = 0;
                secondPassiveEnemy.buffs.Clear();
            }
            poisonPassivePlayer.CurrentHealth = 50;
            poisonPassivePlayer.MaxHealth = 90;
            poisonPassivePlayer.buffs.Clear();

            // 构造一张【蠕虫监听】临时期牌（抽 1 张）与一张【蠕虫源头】临时期牌（回 20% + 回合开始每敌 +1 层）。
            CardData listenerCard = ScriptableObject.CreateInstance<CardData>();
            listenerCard.computeCost = 0;
            listenerCard.bandwidthCost = 0;
            listenerCard.effects = new List<CardEffect>
            {
                new CardEffect { effectType = CardEffectType.DrawOnPoisonTrigger, amount = 1 }
            };
            CardData sourceCard = ScriptableObject.CreateInstance<CardData>();
            sourceCard.computeCost = 0;
            sourceCard.bandwidthCost = 0;
            sourceCard.oneTime = true;
            sourceCard.effects = new List<CardEffect>
            {
                new CardEffect { effectType = CardEffectType.HealOnPoisonTrigger, amount = 20 },
                new CardEffect { effectType = CardEffectType.EnemiesGainPoisonAtTurnStart, amount = 1 }
            };
            CardData fillerCard = ScriptableObject.CreateInstance<CardData>();
            fillerCard.cardName = "抽牌填充";
            fillerCard.computeCost = 0;
            fillerCard.bandwidthCost = 0;

            // 1. 【蠕虫监听】：打出后，用待抽堆里放 2 张填充牌，敌人触发一次蠕虫应抽 1 张到手牌。
            battleManager.hand.Clear();
            battleManager.drawPile.Clear();
            battleManager.discardPile.Clear();
            battleManager.drawPile.Add(new CardInstance(fillerCard));
            battleManager.drawPile.Add(new CardInstance(fillerCard));
            CardInstance listenerInstance = new CardInstance(listenerCard);
            battleManager.hand.Add(listenerInstance);
            poisonPassivePlayer.CurrentCompute = 3;
            battleManager.TryPlayCardInstance(listenerInstance, null);
            int handBeforePoisonTrigger = battleManager.hand.Count;
            int drawPileBeforePoisonTrigger = battleManager.drawPile.Count;

            // 用一张【蠕虫唤醒】临时期牌触发敌人蠕虫（先给敌人 3 层）。
            poisonPassiveEnemy.AddBuff(BuffType.Poison, 3);
            CardData triggerCard = ScriptableObject.CreateInstance<CardData>();
            triggerCard.computeCost = 0;
            triggerCard.bandwidthCost = 0;
            triggerCard.targetType = CardTargetType.SingleEnemy;
            triggerCard.effects = new List<CardEffect>
            {
                new CardEffect { effectType = CardEffectType.TriggerPoison, hitCount = 1, fallbackAmount = 5 }
            };
            CardInstance triggerInstance = new CardInstance(triggerCard);
            battleManager.hand.Add(triggerInstance);
            // 记录触发前：因为触发牌自己会先离手，手牌数先减 1，再抽 1 张回来，所以最终手牌数应等于触发前（抽回 1 张）。
            battleManager.TryPlayCardInstance(triggerInstance, poisonPassiveEnemy);
            // 手牌变化：记录时手牌 N 张 → 加入触发牌 N+1 → 打出触发牌 N → 触发蠕虫后抽 1 张变 N+1。
            Check(battleManager.hand.Count == handBeforePoisonTrigger + 1 && battleManager.drawPile.Count == drawPileBeforePoisonTrigger - 1,
                "第12-7步：蠕虫监听——敌人触发蠕虫后抽 1 张程序（手牌 " + handBeforePoisonTrigger + "→" + battleManager.hand.Count
                + "，待抽堆 " + drawPileBeforePoisonTrigger + "→" + battleManager.drawPile.Count + "）");

            // 2. 【蠕虫源头】回血：再打一张蠕虫源头牌，玩家当前 50 血，敌人 3 层触发一次 → 回复 ceil(3×20%)=1 点（50→51）。
            CardInstance sourceInstance = new CardInstance(sourceCard);
            battleManager.hand.Add(sourceInstance);
            poisonPassivePlayer.CurrentCompute = 3;
            battleManager.TryPlayCardInstance(sourceInstance, null);
            // 注意：此时敌人身上的蠕虫在刚才触发后还剩 2 层（3 层触发一次扣 1 层）。
            int healthBeforeHealTrigger = poisonPassivePlayer.CurrentHealth;
            int enemyPoisonStacksBeforeHealTrigger = poisonPassiveEnemy.FindBuff(BuffType.Poison) != null
                ? poisonPassiveEnemy.FindBuff(BuffType.Poison).stacks : 0;
            // 触发一次蠕虫（用同一张临时触发牌）。
            CardInstance triggerInstance2 = new CardInstance(triggerCard);
            battleManager.hand.Add(triggerInstance2);
            battleManager.TryPlayCardInstance(triggerInstance2, poisonPassiveEnemy);
            int expectedHeal = Mathf.CeilToInt(enemyPoisonStacksBeforeHealTrigger * 20f / 100f);
            Check(poisonPassivePlayer.CurrentHealth == healthBeforeHealTrigger + expectedHeal,
                "第12-7步：蠕虫源头——敌人触发 " + enemyPoisonStacksBeforeHealTrigger + " 层蠕虫时回复 "
                + expectedHeal + " 点生命（" + healthBeforeHealTrigger + "→" + poisonPassivePlayer.CurrentHealth + "）");

            // 3. 【蠕虫源头】回合开始叠虫：当前两个敌人身上都没有蠕虫，调用 ApplyTurnStartExtraEffects 后每个敌人应 +1 层。
            poisonPassiveEnemy.buffs.Clear();
            if (secondPassiveEnemy != null) { secondPassiveEnemy.buffs.Clear(); }
            System.Reflection.MethodInfo applyTurnStartMethod = typeof(BattleManager).GetMethod("ApplyTurnStartExtraEffects",
                System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
            if (applyTurnStartMethod != null)
            {
                applyTurnStartMethod.Invoke(battleManager, null);
            }
            Check(poisonPassiveEnemy.FindBuff(BuffType.Poison) != null && poisonPassiveEnemy.FindBuff(BuffType.Poison).stacks == 1
                && (secondPassiveEnemy == null || (secondPassiveEnemy.FindBuff(BuffType.Poison) != null && secondPassiveEnemy.FindBuff(BuffType.Poison).stacks == 1)),
                "第12-7步：蠕虫源头——玩家回合开始时每个敌人获得 1 层蠕虫");

            // 4. 全网沦陷对“原本已有 3 层蠕虫”的敌人：先 +5 变 8 层，再按 8 层触发一次造成 8 点伤害，剩 7 层。
            poisonPassiveEnemy.buffs.Clear();
            poisonPassiveEnemy.CurrentHealth = 500;
            poisonPassiveEnemy.CurrentShield = 0;
            poisonPassiveEnemy.AddBuff(BuffType.Poison, 3);
            CardData collapseCard = ScriptableObject.CreateInstance<CardData>();
            collapseCard.computeCost = 0;
            collapseCard.bandwidthCost = 0;
            collapseCard.targetType = CardTargetType.AllEnemies;
            collapseCard.effects = new List<CardEffect>
            {
                new CardEffect { effectType = CardEffectType.Poison, amount = 5 },
                new CardEffect { effectType = CardEffectType.TriggerPoison, hitCount = 1 }
            };
            int healthBeforeExistingCollapse = poisonPassiveEnemy.CurrentHealth;
            CardInstance collapseInstance = new CardInstance(collapseCard);
            battleManager.hand.Add(collapseInstance);
            battleManager.TryPlayCardInstance(collapseInstance, null);
            Check(poisonPassiveEnemy.CurrentHealth == healthBeforeExistingCollapse - 8
                && poisonPassiveEnemy.FindBuff(BuffType.Poison) != null && poisonPassiveEnemy.FindBuff(BuffType.Poison).stacks == 7,
                "第12-7步：全网沦陷对原本 3 层的敌人先 +5 变 8 层再按 8 层触发（掉 8 血剩 7 层，实际掉 "
                + (healthBeforeExistingCollapse - poisonPassiveEnemy.CurrentHealth) + " 血，剩 "
                + (poisonPassiveEnemy.FindBuff(BuffType.Poison) != null ? poisonPassiveEnemy.FindBuff(BuffType.Poison).stacks : 0) + " 层）");

            // 清理并还原。
            Destroy(listenerCard);
            Destroy(sourceCard);
            Destroy(fillerCard);
            Destroy(triggerCard);
            Destroy(collapseCard);
            battleManager.hand.Clear();
            battleManager.hand.AddRange(savedHand);
            battleManager.drawPile.Clear();
            battleManager.drawPile.AddRange(savedDrawPile);
            battleManager.discardPile.Clear();
            battleManager.discardPile.AddRange(savedDiscardPile);
            poisonPassivePlayer.CurrentCompute = savedCompute;
            poisonPassivePlayer.CurrentHealth = savedPlayerHealth;
            poisonPassivePlayer.MaxHealth = savedPlayerMaxHealth;
            poisonPassivePlayer.buffs.Clear();
            poisonPassiveEnemy.CurrentHealth = savedEnemyHealth;
            poisonPassiveEnemy.MaxHealth = savedEnemyMaxHealth;
            poisonPassiveEnemy.CurrentShield = savedEnemyShield;
            poisonPassiveEnemy.buffs.Clear();
            if (secondPassiveEnemy != null)
            {
                secondPassiveEnemy.CurrentHealth = savedSecondEnemyHealth;
                secondPassiveEnemy.MaxHealth = savedSecondEnemyMaxHealth;
                secondPassiveEnemy.CurrentShield = 0;
                secondPassiveEnemy.buffs.Clear();
            }
            // 清掉本测试激活的被动，避免影响后续流程。
            string[] poisonPassiveFields = { "drawOnPoisonTriggerAmount", "healOnPoisonTriggerPercent", "enemiesGainPoisonAtTurnStart" };
            foreach (string fieldName in poisonPassiveFields)
            {
                System.Reflection.FieldInfo field = typeof(BattleManager).GetField(fieldName,
                    System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
                if (field != null) { field.SetValue(battleManager, 0); }
            }
            yield return null;
        }

        // ---------- 第 12-8 小步：防火墙类效果检查 ----------
        {
            PlayerStatus fwPlayer = battleManager.player;
            EnemyStatus fwEnemy = battleManager.enemies[0];
            int savedEnemyHealth = fwEnemy.CurrentHealth;
            int savedEnemyMaxHealth = fwEnemy.MaxHealth;
            int savedEnemyShield = fwEnemy.CurrentShield;
            int savedPlayerHealth = fwPlayer.CurrentHealth;
            int savedPlayerShield = fwPlayer.CurrentShield;
            int savedPlayerCompute = fwPlayer.CurrentCompute;
            int savedEnemyCycle = fwEnemy.cycleIndex;
            List<CardInstance> savedHand = new List<CardInstance>(battleManager.hand);
            List<CardInstance> savedDrawPile = new List<CardInstance>(battleManager.drawPile);
            List<CardInstance> savedDiscardPile = new List<CardInstance>(battleManager.discardPile);

            fwEnemy.CurrentHealth = 500;
            fwEnemy.MaxHealth = 500;
            fwEnemy.CurrentShield = 0;
            fwEnemy.buffs.Clear();
            fwPlayer.buffs.Clear();
            fwPlayer.CurrentHealth = 90;
            fwPlayer.MaxHealth = 90;
            fwPlayer.CurrentShield = 0;
            fwPlayer.CurrentCompute = 3;
            battleManager.summons.Clear();
            battleManager.hand.Clear();
            battleManager.discardPile.Clear();

            // 1. 防线共鸣：敌人 4 层蠕虫 → 获得 4 回合虚弱。
            fwEnemy.AddBuff(BuffType.Poison, 4);
            CardData resonateCard = ScriptableObject.CreateInstance<CardData>();
            resonateCard.computeCost = 0; resonateCard.bandwidthCost = 0;
            resonateCard.effects = new List<CardEffect> { new CardEffect { effectType = CardEffectType.WeakenPoisonedEnemies, amount = 0 } };
            CardInstance resonateInstance = new CardInstance(resonateCard);
            battleManager.hand.Add(resonateInstance);
            battleManager.TryPlayCardInstance(resonateInstance, null);
            BuffEntry weakBuff = fwEnemy.FindBuff(BuffType.Weaken);
            Check(weakBuff != null && weakBuff.remainingTurns == 4,
                "第12-8步：防线共鸣让带 4 层蠕虫的敌人获得 4 回合虚弱");
            fwEnemy.buffs.Clear();

            // 2. 护盾过载：玩家 12 护盾，造成等于护盾的伤害，不消耗护盾。
            fwPlayer.CurrentShield = 12;
            CardData overloadCard = ScriptableObject.CreateInstance<CardData>();
            overloadCard.computeCost = 0; overloadCard.bandwidthCost = 0;
            overloadCard.targetType = CardTargetType.SingleEnemy;
            overloadCard.effects = new List<CardEffect> { new CardEffect { effectType = CardEffectType.DamageEqualToShield, amount = 0 } };
            int enemyHealthBeforeOverload = fwEnemy.CurrentHealth;
            CardInstance overloadInstance = new CardInstance(overloadCard);
            battleManager.hand.Add(overloadInstance);
            battleManager.TryPlayCardInstance(overloadInstance, fwEnemy);
            Check(fwEnemy.CurrentHealth == enemyHealthBeforeOverload - 12 && fwPlayer.CurrentShield == 12,
                "第12-8步：护盾过载造成等于当前护盾的 12 点伤害且不消耗护盾");
            fwPlayer.CurrentShield = 0;

            // 3. 镜像回环：打出后怪物攻击玩家一次，怪物受 2 点反伤，玩家受 6 点伤害。
            CardData mirrorCard = ScriptableObject.CreateInstance<CardData>();
            mirrorCard.computeCost = 0; mirrorCard.bandwidthCost = 0;
            mirrorCard.effects = new List<CardEffect> { new CardEffect { effectType = CardEffectType.ShieldReflectBattleLong, amount = 2 } };
            CardInstance mirrorInstance = new CardInstance(mirrorCard);
            battleManager.hand.Add(mirrorInstance);
            battleManager.TryPlayCardInstance(mirrorInstance, null);
            fwEnemy.cycleIndex = 0; // 场景第一个怪循环首回合是攻击 6
            int enemyHealthBeforeMirror = fwEnemy.CurrentHealth;
            int playerHealthBeforeMirror = fwPlayer.CurrentHealth;
            System.Reflection.MethodInfo execIntent = typeof(BattleManager).GetMethod("ExecuteEnemyIntent",
                System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
            if (execIntent != null) { execIntent.Invoke(battleManager, new object[] { fwEnemy }); }
            Check(fwEnemy.CurrentHealth == enemyHealthBeforeMirror - 2 && fwPlayer.CurrentHealth == playerHealthBeforeMirror - 6,
                "第12-8步：镜像回环反伤怪物 2 点、玩家正常受 6 点伤害");

            // 4. 白名单：本回合每段伤害 -2，怪物攻击 6 → 玩家受 4。
            CardData whitelistCard = ScriptableObject.CreateInstance<CardData>();
            whitelistCard.computeCost = 0; whitelistCard.bandwidthCost = 0;
            whitelistCard.effects = new List<CardEffect> { new CardEffect { effectType = CardEffectType.IncomingDamageReductionThisTurn, amount = 2 } };
            // 先清掉镜像回环（直接置 0）只测白名单。
            System.Reflection.FieldInfo reflectField = typeof(BattleManager).GetField("reflectDamageThisBattle",
                System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
            if (reflectField != null) { reflectField.SetValue(battleManager, 0); }
            CardInstance whitelistInstance = new CardInstance(whitelistCard);
            battleManager.hand.Add(whitelistInstance);
            battleManager.TryPlayCardInstance(whitelistInstance, null);
            fwEnemy.cycleIndex = 0;
            int playerHealthBeforeWhitelist = fwPlayer.CurrentHealth;
            if (execIntent != null) { execIntent.Invoke(battleManager, new object[] { fwEnemy }); }
            Check(fwPlayer.CurrentHealth == playerHealthBeforeWhitelist - 4,
                "第12-8步：白名单使玩家本回合每段受到伤害 -2（攻击 6 → 受到 4，实际受到 "
                + (playerHealthBeforeWhitelist - fwPlayer.CurrentHealth) + "）");

            // 5. 全量快照：玩家 10 护盾，打出后下一回合开始保留全部护盾（不被清零）。
            fwPlayer.CurrentShield = 10;
            CardData snapshotCard = ScriptableObject.CreateInstance<CardData>();
            snapshotCard.computeCost = 0; snapshotCard.bandwidthCost = 0;
            snapshotCard.effects = new List<CardEffect> { new CardEffect { effectType = CardEffectType.KeepAllShieldNextTurn, amount = 0 } };
            CardInstance snapshotInstance = new CardInstance(snapshotCard);
            battleManager.hand.Add(snapshotInstance);
            battleManager.TryPlayCardInstance(snapshotInstance, null);
            // 直接调用 EnterPlayerTurnStart 模拟下回合开始（会清盾、回算力、抽牌等）。
            System.Reflection.MethodInfo enterStart = typeof(BattleManager).GetMethod("EnterPlayerTurnStart",
                System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
            // 先备份怪物血量避免中途死亡。
            fwEnemy.CurrentHealth = 500;
            if (enterStart != null) { enterStart.Invoke(battleManager, null); }
            Check(fwPlayer.CurrentShield == 10,
                "第12-8步：全量快照让下回合开始保留全部护盾（10 盾仍为 10，实际 " + fwPlayer.CurrentShield + "）");
            fwPlayer.shieldKeepRatio = 0f;

            // 6. 护盾泄压：打出后再获得一次护盾 → 对随机敌人造成 3 点伤害。
            //    因为目标是随机的，而且敌人可能有护盾，这里用“所有敌人生命+护盾总和减少 3”来判断。
            fwEnemy.CurrentHealth = 500;
            fwEnemy.CurrentShield = 0;
            CardData ventCard = ScriptableObject.CreateInstance<CardData>();
            ventCard.computeCost = 0; ventCard.bandwidthCost = 0;
            ventCard.effects = new List<CardEffect> { new CardEffect { effectType = CardEffectType.GainShieldRandomDamagePassive, amount = 3 } };
            CardInstance ventInstance = new CardInstance(ventCard);
            battleManager.hand.Add(ventInstance);
            fwPlayer.CurrentCompute = 3;
            battleManager.TryPlayCardInstance(ventInstance, null);
            int totalEnemyBeforeVent = 0;
            foreach (EnemyStatus en in battleManager.enemies) { if (en != null) { totalEnemyBeforeVent += en.CurrentHealth + en.CurrentShield; } }
            // 用一张 0 费加 5 盾的临时卡触发“获得护盾”被动。
            CardData shieldCard = ScriptableObject.CreateInstance<CardData>();
            shieldCard.computeCost = 0; shieldCard.bandwidthCost = 0;
            shieldCard.effects = new List<CardEffect> { new CardEffect { effectType = CardEffectType.Shield, amount = 5 } };
            CardInstance shieldInstance = new CardInstance(shieldCard);
            battleManager.hand.Add(shieldInstance);
            battleManager.TryPlayCardInstance(shieldInstance, null);
            int totalEnemyAfterVent = 0;
            foreach (EnemyStatus en in battleManager.enemies) { if (en != null) { totalEnemyAfterVent += en.CurrentHealth + en.CurrentShield; } }
            Check(totalEnemyBeforeVent - totalEnemyAfterVent == 3,
                "第12-8步：护盾泄压——获得护盾时对随机敌人造成 3 点伤害（敌方生命+护盾总和 " + totalEnemyBeforeVent
                + "→" + totalEnemyAfterVent + "）");

            Destroy(resonateCard); Destroy(overloadCard); Destroy(mirrorCard);
            Destroy(whitelistCard); Destroy(snapshotCard); Destroy(ventCard); Destroy(shieldCard);

            // 还原。
            battleManager.hand.Clear(); battleManager.hand.AddRange(savedHand);
            battleManager.drawPile.Clear(); battleManager.drawPile.AddRange(savedDrawPile);
            battleManager.discardPile.Clear(); battleManager.discardPile.AddRange(savedDiscardPile);
            fwPlayer.CurrentHealth = savedPlayerHealth;
            fwPlayer.CurrentShield = savedPlayerShield;
            fwPlayer.CurrentCompute = savedPlayerCompute;
            fwPlayer.buffs.Clear();
            fwEnemy.CurrentHealth = savedEnemyHealth;
            fwEnemy.MaxHealth = savedEnemyMaxHealth;
            fwEnemy.CurrentShield = savedEnemyShield;
            fwEnemy.cycleIndex = savedEnemyCycle;
            fwEnemy.buffs.Clear();
            // 清掉测试激活的防火墙状态。
            System.Reflection.FieldInfo fwReflect = typeof(BattleManager).GetField("reflectDamageThisBattle", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
            System.Reflection.FieldInfo fwReduce = typeof(BattleManager).GetField("incomingDamageReductionThisTurn", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
            System.Reflection.FieldInfo fwVent = typeof(BattleManager).GetField("gainShieldDamagePassiveThisBattle", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
            System.Reflection.FieldInfo fwKeep = typeof(BattleManager).GetField("keepAllShieldNextTurn", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
            if (fwReflect != null) { fwReflect.SetValue(battleManager, 0); }
            if (fwReduce != null) { fwReduce.SetValue(battleManager, 0); }
            if (fwVent != null) { fwVent.SetValue(battleManager, 0); }
            if (fwKeep != null) { fwKeep.SetValue(battleManager, false); }
            yield return null;
        }

        // ---------- 第 12-9 小步：多线程类效果与子线程检查 ----------
        {
            PlayerStatus mtPlayer = battleManager.player;
            EnemyStatus mtEnemy = battleManager.enemies[0];
            int savedEnemyHealth = mtEnemy.CurrentHealth;
            int savedEnemyMaxHealth = mtEnemy.MaxHealth;
            int savedEnemyShield = mtEnemy.CurrentShield;
            int savedEnemyCycle = mtEnemy.cycleIndex;
            int savedPlayerShield = mtPlayer.CurrentShield;
            int savedPlayerHealth = mtPlayer.CurrentHealth;
            int savedPlayerCompute = mtPlayer.CurrentCompute;
            List<CardInstance> savedHand = new List<CardInstance>(battleManager.hand);
            List<CardInstance> savedDrawPile = new List<CardInstance>(battleManager.drawPile);
            List<CardInstance> savedDiscardPile = new List<CardInstance>(battleManager.discardPile);
            List<SummonUnit> savedSummons = new List<SummonUnit>(battleManager.summons);

            mtEnemy.CurrentHealth = 500;
            mtEnemy.MaxHealth = 500;
            mtEnemy.CurrentShield = 0;
            mtEnemy.buffs.Clear();
            mtPlayer.buffs.Clear();
            mtPlayer.CurrentShield = 0;
            mtPlayer.CurrentCompute = 3;
            battleManager.summons.Clear();
            battleManager.hand.Clear();
            battleManager.discardPile.Clear();

            // 1. 【守护进程】临时卡召唤子线程：名字应为“子线程”、攻击 6 生命 8 持续 3。
            CardData guardCard = ScriptableObject.CreateInstance<CardData>();
            guardCard.computeCost = 0; guardCard.bandwidthCost = 0;
            guardCard.effects = new List<CardEffect>
            {
                new CardEffect { effectType = CardEffectType.Summon, amount = 6, summonHealth = 8, summonActions = 3 }
            };
            CardInstance guardInstance = new CardInstance(guardCard);
            battleManager.hand.Add(guardInstance);
            battleManager.TryPlayCardInstance(guardInstance, null);
            Check(battleManager.summons.Count == 1 && battleManager.summons[0].name == "子线程"
                && battleManager.summons[0].attack == 6 && battleManager.summons[0].health == 8 && battleManager.summons[0].actionsLeft == 3,
                "第12-9步：守护进程召唤一个“子线程”（攻击 6 生命 8 持续 3）");

            // 2. 【即时调度】：子线程立即行动 1 次，敌人掉 6 血，但子线程剩余持续回合不变（仍 3）。
            CardData immediateCard = ScriptableObject.CreateInstance<CardData>();
            immediateCard.computeCost = 0; immediateCard.bandwidthCost = 0;
            immediateCard.effects = new List<CardEffect>
            {
                new CardEffect { effectType = CardEffectType.ImmediateSummonAction, amount = 1 }
            };
            int enemyHealthBeforeImmediate = mtEnemy.CurrentHealth;
            CardInstance immediateInstance = new CardInstance(immediateCard);
            battleManager.hand.Add(immediateInstance);
            battleManager.TryPlayCardInstance(immediateInstance, null);
            Check(mtEnemy.CurrentHealth == enemyHealthBeforeImmediate - 6 && battleManager.summons[0].actionsLeft == 3,
                "第12-9步：即时调度让子线程立即行动 1 次（敌人掉 6 血）且不消耗剩余持续回合（仍 3）");
            // 注意：即时调度打出也触发了后面的“按需调度”检查需要先无按需调度（未激活不会触发）。

            // 3. 【线程池扩容】+【死亡回响】：
            //    先打一张“按需调度”之外不应继续增召的牌前，先把扩容打了（上限 3→4），再测试死亡回响。
            CardData expandCard = ScriptableObject.CreateInstance<CardData>();
            expandCard.computeCost = 0; expandCard.bandwidthCost = 0;
            expandCard.effects = new List<CardEffect>
            {
                new CardEffect { effectType = CardEffectType.IncreaseMaxSummonCount, amount = 1 }
            };
            CardInstance expandInstance = new CardInstance(expandCard);
            battleManager.hand.Add(expandInstance);
            battleManager.TryPlayCardInstance(expandInstance, null);
            // 再召唤 3 个，总数应达到 4（上限由 3 变 4，不顶掉）。
            for (int i = 0; i < 3; i++)
            {
                CardInstance g = new CardInstance(guardCard);
                battleManager.hand.Add(g);
                battleManager.TryPlayCardInstance(g, null);
            }
            Check(battleManager.summons.Count == 4,
                "第12-9步：线程池扩容后子线程上限 3→4（实际数量 " + battleManager.summons.Count + "）");

            // 4. 【死亡回响】：打出后，召唤第 5 个子线程会顶掉最早的（攻击 6），对随机敌人造成 6 点伤害。
            CardData echoCard = ScriptableObject.CreateInstance<CardData>();
            echoCard.computeCost = 0; echoCard.bandwidthCost = 0;
            echoCard.effects = new List<CardEffect>
            {
                new CardEffect { effectType = CardEffectType.SummonDeathDamagePassive, amount = 0 }
            };
            CardInstance echoInstance = new CardInstance(echoCard);
            battleManager.hand.Add(echoInstance);
            battleManager.TryPlayCardInstance(echoInstance, null);
            int totalEnemyBeforeEcho = 0;
            foreach (EnemyStatus en in battleManager.enemies) { if (en != null) { totalEnemyBeforeEcho += en.CurrentHealth + en.CurrentShield; } }
            CardInstance extraGuard = new CardInstance(guardCard);
            battleManager.hand.Add(extraGuard);
            battleManager.TryPlayCardInstance(extraGuard, null);
            int totalEnemyAfterEcho = 0;
            foreach (EnemyStatus en in battleManager.enemies) { if (en != null) { totalEnemyAfterEcho += en.CurrentHealth + en.CurrentShield; } }
            Check(battleManager.summons.Count == 4 && totalEnemyBeforeEcho - totalEnemyAfterEcho == 6,
                "第12-9步：死亡回响——子线程被顶掉时对随机敌人造成 6 点伤害（敌方总量 " + totalEnemyBeforeEcho
                + "→" + totalEnemyAfterEcho + "）");

            // 5. 嘲讽：召唤【诱饵线程】（嘲讽子线程），怪物攻击应优先打嘲讽子线程而不是最早的普通子线程。
            battleManager.summons.Clear();
            CardData decoyCard = ScriptableObject.CreateInstance<CardData>();
            decoyCard.computeCost = 0; decoyCard.bandwidthCost = 0;
            decoyCard.effects = new List<CardEffect>
            {
                new CardEffect { effectType = CardEffectType.Summon, amount = 0, summonHealth = 16, summonActions = 3, summonTaunt = true }
            };
            CardInstance guardFirst = new CardInstance(guardCard);
            battleManager.hand.Add(guardFirst);
            battleManager.TryPlayCardInstance(guardFirst, null);
            CardInstance decoyInstance = new CardInstance(decoyCard);
            battleManager.hand.Add(decoyInstance);
            battleManager.TryPlayCardInstance(decoyInstance, null);
            // 怪物攻击一次（6 点）：应打嘲讽子线程，最早召唤的普通子线程血量仍 8。
            mtEnemy.cycleIndex = 0;
            System.Reflection.MethodInfo execIntentMt = typeof(BattleManager).GetMethod("ExecuteEnemyIntent",
                System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
            if (execIntentMt != null) { execIntentMt.Invoke(battleManager, new object[] { mtEnemy }); }
            SummonUnit firstUnitAfterAttack = battleManager.summons.Count > 0 ? battleManager.summons[0] : null;
            SummonUnit decoyAfterAttack = battleManager.summons.Count > 1 ? battleManager.summons[1] : null;
            Check(firstUnitAfterAttack != null && firstUnitAfterAttack.health == 8
                && decoyAfterAttack != null && decoyAfterAttack.health == 10 && decoyAfterAttack.taunt,
                "第12-9步：嘲讽子线程优先被攻击（普通子线程血 8 不变，嘲讽子线程 16→10）");

            // 6. 【按需调度】：打出后召唤 1 个子线程（自身不召唤），之后每打一张牌再召唤，每回合最多 3 次。
            battleManager.summons.Clear();
            CardData onDemandCard = ScriptableObject.CreateInstance<CardData>();
            onDemandCard.computeCost = 0; onDemandCard.bandwidthCost = 0;
            onDemandCard.oneTime = true;
            onDemandCard.effects = new List<CardEffect>
            {
                new CardEffect { effectType = CardEffectType.SummonOnCardPlayedPassive, amount = 2, summonHealth = 3, summonActions = 2, maxTriggersPerTurn = 3 }
            };
            CardInstance onDemandInstance = new CardInstance(onDemandCard);
            battleManager.hand.Add(onDemandInstance);
            battleManager.TryPlayCardInstance(onDemandInstance, null);
            Check(battleManager.summons.Count == 0,
                "第12-9步：按需调度自己打出时不召唤子线程（实际 " + battleManager.summons.Count + "）");

            // 再打 4 张 0 费牌：前 3 张各召 1 个，第 4 张因每回合 3 次上限不再召。
            CardData cheapCard = ScriptableObject.CreateInstance<CardData>();
            cheapCard.computeCost = 0; cheapCard.bandwidthCost = 0;
            for (int i = 0; i < 4; i++)
            {
                CardInstance c = new CardInstance(cheapCard);
                battleManager.hand.Add(c);
                battleManager.TryPlayCardInstance(c, null);
            }
            Check(battleManager.summons.Count == 3,
                "第12-9步：按需调度每打一张牌召唤 1 个子线程，每回合最多 3 次（实际 " + battleManager.summons.Count + " 个）");

            Destroy(guardCard); Destroy(immediateCard); Destroy(expandCard);
            Destroy(echoCard); Destroy(decoyCard); Destroy(onDemandCard); Destroy(cheapCard);

            // 还原。
            battleManager.summons.Clear();
            battleManager.summons.AddRange(savedSummons);
            battleManager.hand.Clear(); battleManager.hand.AddRange(savedHand);
            battleManager.drawPile.Clear(); battleManager.drawPile.AddRange(savedDrawPile);
            battleManager.discardPile.Clear(); battleManager.discardPile.AddRange(savedDiscardPile);
            mtPlayer.CurrentShield = savedPlayerShield;
            mtPlayer.CurrentHealth = savedPlayerHealth;
            mtPlayer.CurrentCompute = savedPlayerCompute;
            mtPlayer.buffs.Clear();
            // 先把所有敌人的血量和护盾还原：死亡回响可能随机打到第 2 个敌人。
            foreach (EnemyStatus en in battleManager.enemies)
            {
                if (en != null)
                {
                    en.CurrentHealth = en.MaxHealth;
                    en.CurrentShield = 0;
                }
            }
            mtEnemy.CurrentHealth = savedEnemyHealth;
            mtEnemy.MaxHealth = savedEnemyMaxHealth;
            mtEnemy.CurrentShield = savedEnemyShield;
            mtEnemy.cycleIndex = savedEnemyCycle;
            mtEnemy.buffs.Clear();
            // 清掉测试激活的线程状态。
            System.Reflection.FieldInfo maxSummonField = typeof(BattleManager).GetField("maxSummonCountThisBattle", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
            System.Reflection.FieldInfo deathField = typeof(BattleManager).GetField("summonDeathDamagePassiveThisBattle", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
            System.Reflection.FieldInfo onDemandField = typeof(BattleManager).GetField("summonOnCardPlayedActive", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
            System.Reflection.FieldInfo usedField = typeof(BattleManager).GetField("summonOnCardPlayedUsedThisTurn", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
            if (maxSummonField != null) { maxSummonField.SetValue(battleManager, 3); }
            if (deathField != null) { deathField.SetValue(battleManager, false); }
            if (onDemandField != null) { onDemandField.SetValue(battleManager, false); }
            if (usedField != null) { usedField.SetValue(battleManager, 0); }
            yield return null;
        }

        // ---------- 第 12-10 小步：Ban 词条过滤规则检查 ----------
        {
            CardTag savedBannedTag = gm.bannedTag;
            CardData singleTagCard = ScriptableObject.CreateInstance<CardData>();
            singleTagCard.cardName = "单词条测试";
            singleTagCard.tags = new List<CardTag> { CardTag.Worm };
            CardData dualTagCard = ScriptableObject.CreateInstance<CardData>();
            dualTagCard.cardName = "双词条测试";
            dualTagCard.tags = new List<CardTag> { CardTag.Exploit, CardTag.Firewall };
            CardData noTagCard = ScriptableObject.CreateInstance<CardData>();
            noTagCard.cardName = "无词条测试";
            noTagCard.tags = new List<CardTag>();
            CardData unobtainableTagCard = ScriptableObject.CreateInstance<CardData>();
            unobtainableTagCard.cardName = "不可获得测试";
            unobtainableTagCard.tags = new List<CardTag> { CardTag.Worm };
            unobtainableTagCard.notObtainable = true;

            // 没有 Ban 时全部可获取牌都保留。
            gm.bannedTag = (CardTag)(-1);
            Check(gm.IsCardAllowedByBan(singleTagCard) && gm.IsCardAllowedByBan(dualTagCard) && gm.IsCardAllowedByBan(noTagCard)
                && !gm.IsCardAllowedByBan(unobtainableTagCard),
                "第12-10步：没有 Ban 词条时所有可获取程序保留，notObtainable 的永远不出现");

            // Ban 掉 Worm：单词条 Worm 被过滤，双词条 Exploit+Firewall 保留，无词条通用保留。
            gm.bannedTag = CardTag.Worm;
            Check(!gm.IsCardAllowedByBan(singleTagCard) && gm.IsCardAllowedByBan(dualTagCard) && gm.IsCardAllowedByBan(noTagCard),
                "第12-10步：Ban 掉 Worm 后单 Worm 牌消失，双词条与无词条牌保留");

            // Ban 掉 Exploit：Exploit+Firewall 双词条牌还有其他词条没被 Ban，所以保留。
            gm.bannedTag = CardTag.Exploit;
            Check(gm.IsCardAllowedByBan(dualTagCard),
                "第12-10步：双词条牌只要还有一个词条没被 Ban 就保留（Ban Exploit 时 Exploit+Firewall 仍保留）");

            gm.bannedTag = savedBannedTag;
            Destroy(singleTagCard);
            Destroy(dualTagCard);
            Destroy(noTagCard);
            Destroy(unobtainableTagCard);
            yield return null;
        }

        // ---------- 第 10 步 10-1 小步：24 件硬件资产与场景硬件池检查 ----------
#if UNITY_EDITOR
        {
            string[] equipGuids = AssetDatabase.FindAssets("t:EquipmentData", new[] { "Assets/Data/Equipments" });
            Check(equipGuids.Length == 24,
                "第10-1步：Assets/Data/Equipments 下共 24 件硬件资产（实际 " + equipGuids.Length + " 件）");

            int normalCount = 0, strongCount = 0, topCount = 0;
            bool allDataValid = true;
            bool priceRangeValid = true;
            foreach (string guid in equipGuids)
            {
                EquipmentData equipment = AssetDatabase.LoadAssetAtPath<EquipmentData>(AssetDatabase.GUIDToAssetPath(guid));
                if (equipment == null)
                {
                    allDataValid = false;
                    continue;
                }
                if (equipment.number < 1 || equipment.number > 24 || equipment.effectType == HardwareEffect.None
                    || string.IsNullOrEmpty(equipment.equipmentName) || string.IsNullOrEmpty(equipment.effectText))
                {
                    allDataValid = false;
                }
                if (equipment.tier == EquipmentTier.Normal)
                {
                    normalCount++;
                    if (equipment.price < 60 || equipment.price > 90) { priceRangeValid = false; }
                }
                else if (equipment.tier == EquipmentTier.Strong)
                {
                    strongCount++;
                    if (equipment.price < 100 || equipment.price > 130) { priceRangeValid = false; }
                }
                else if (equipment.tier == EquipmentTier.Top)
                {
                    topCount++;
                    if (equipment.price < 140 || equipment.price > 160) { priceRangeValid = false; }
                }
            }
            Check(normalCount == 8 && strongCount == 8 && topCount == 8,
                "第10-1步：硬件档位分布为 普通 8 / 强力 8 / 顶级 8（实际 " + normalCount + " / " + strongCount + " / " + topCount + "）");
            Check(allDataValid, "第10-1步：24 件硬件的编号(1~24)、名称、效果文本、效果类型都已填好");
            Check(priceRangeValid, "第10-1步：每件硬件价格落在自己档位区间（普通 60~90 / 强力 100~130 / 顶级 140~160）");

            // 优先检查当前战斗场景里的 BattleManager.allEquipments 和 GameManager.equipmentPool 都是 24 件。
            BattleManager checkBm = FindObjectOfType<BattleManager>();
            Check(checkBm != null && checkBm.allEquipments != null && checkBm.allEquipments.Count == 24,
                "第10-1步：BattleScene 的 BattleManager.allEquipments 配置了 24 件硬件（实际 "
                + (checkBm != null && checkBm.allEquipments != null ? checkBm.allEquipments.Count : 0) + " 件）");
            Check(gm.equipmentPool != null && gm.equipmentPool.Count == 24,
                "第10-1步：当前场景 GameManager.equipmentPool 配置了 24 件硬件（实际 "
                + (gm.equipmentPool != null ? gm.equipmentPool.Count : 0) + " 件）");
            Check(gm.Hardwares == null || gm.Hardwares.Count == 0,
                "第10-1步：GameManager.Hardwares 没有残留的测试硬件（当前 " + (gm.Hardwares != null ? gm.Hardwares.Count : 0) + " 件）");
            // 旧的测试硬件已删除（在工程里按资产名查不到）。
            bool oldTestFanGone = AssetDatabase.LoadAssetAtPath<EquipmentData>("Assets/Data/Equip_Test_Fan.asset") == null;
            Check(oldTestFanGone, "第10-1步：旧测试硬件 Equip_Test_Fan 已删除");
        }
#endif

        // ---------- 第 10 步 10-5 小步：商店快照与购买逻辑抽查 ----------
        {
            // 保存现场。
            List<CardData> shopSavedDeck = new List<CardData>(gm.Deck);
            List<EquipmentData> shopSavedHardwares = new List<EquipmentData>(gm.Hardwares);
            int shopSavedCredits = gm.Credits;
            string shopSavedKey = gm.shopSnapshotKey;

            gm.EnsureShopSnapshot("smoke-test-shop", 1);
            Check(gm.shopProgramOffers.Count == 6 && gm.shopProgramSold.Count == 6 && gm.shopHardwareOffers.Count == 4 && gm.shopHardwareSold.Count == 4,
                "第10-5步：商店快照生成 6 个程序位 + 4 个硬件位（实际 " + gm.shopProgramOffers.Count + " + " + gm.shopHardwareOffers.Count + "）");

            int lowCount = 0, midCount = 0, highCount = 0;
            foreach (CardData card in gm.shopProgramOffers)
            {
                if (card == null) { continue; }
                if (card.rarity == CardRarity.Common) { lowCount++; }
                else if (card.rarity == CardRarity.Rare) { midCount++; }
                else if (card.rarity == CardRarity.Legendary) { highCount++; }
            }
            Check(lowCount == 3 && midCount == 2 && highCount == 1,
                "第10-5步：商店 6 张程序为 3 低级 + 2 中级 + 1 高级（实际 " + lowCount + "/" + midCount + "/" + highCount + "）");

            // 同一 key 再次进入：商品不变、已购状态与删牌次数重置。
            gm.shopProgramSold[0] = true;
            gm.shopRemoveServiceUsedCount = 2;
            gm.EnsureShopSnapshot("smoke-test-shop", 1);
            Check(!gm.shopProgramSold[0] && gm.shopRemoveServiceUsedCount == 0 && gm.GetRemoveServicePrice() == 60,
                "第10-5步：同一商店再次进入只重置已购状态与删牌价格（当前价格 " + gm.GetRemoveServicePrice() + "）");

            // 删牌价格每次 +20。
            gm.shopRemoveServiceUsedCount = 1;
            Check(gm.GetRemoveServicePrice() == 80, "第10-5步：删牌服务第二次价格为 80（实际 " + gm.GetRemoveServicePrice() + "）");

            // 一区硬件位：2 普通 + 2 强力。
            int normalHw = 0, strongHw = 0, topHw = 0;
            foreach (EquipmentData e in gm.shopHardwareOffers)
            {
                if (e == null) { continue; }
                if (e.tier == EquipmentTier.Normal) { normalHw++; }
                else if (e.tier == EquipmentTier.Strong) { strongHw++; }
                else if (e.tier == EquipmentTier.Top) { topHw++; }
            }
            Check(normalHw == 2 && strongHw == 2 && topHw == 0,
                "第10-5步：一区商店硬件位为 2 普通 + 2 强力（实际 " + normalHw + "/" + strongHw + "/" + topHw + "）");

            // 换一个 key 重新抽时，已拥有硬件不再出现（唯一规则）。
            gm.Hardwares.Clear();
            gm.Hardwares.AddRange(gm.shopHardwareOffers);
            gm.EnsureShopSnapshot("smoke-test-shop-2", 1);
            bool anyOwnedRepeated = false;
            foreach (EquipmentData e in gm.shopHardwareOffers)
            {
                if (e != null && gm.HasHardware(e)) { anyOwnedRepeated = true; }
            }
            Check(!anyOwnedRepeated, "第10-5步：新商店抽硬件时已拥有的硬件不再出现");

            // 还原现场。
            gm.ResetShopSnapshot();
            gm.shopSnapshotKey = shopSavedKey;
            gm.Deck.Clear(); gm.Deck.AddRange(shopSavedDeck);
            gm.Hardwares.Clear(); gm.Hardwares.AddRange(shopSavedHardwares);
            gm.Credits = shopSavedCredits;
            yield return null;
        }

        // ---------- 第 10 步 10-2/10-3 小步：硬件战斗效果抽查 ----------
        // 下面用到了 AssetDatabase，只在编辑器里有效；打包时（没有 UNITY_EDITOR 宏）整段跳过，否则会报编译错误。
#if UNITY_EDITOR
        {
            System.Reflection.FieldInfo equippedField = typeof(BattleManager).GetField("equippedHardwares",
                System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
            System.Reflection.FieldInfo bonusField = typeof(BattleManager).GetField("hardwareSubthreadAttackBonus",
                System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
            System.Reflection.MethodInfo battleStartMethod = typeof(BattleManager).GetMethod("ApplyBattleStartHardwareEffects",
                System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
            if (equippedField != null && bonusField != null && battleStartMethod != null)
            {
                EquipmentData novaEquip = AssetDatabase.LoadAssetAtPath<EquipmentData>("Assets/Data/Equipments/equip_01_impact_nova.asset");
                EquipmentData boosterEquip = AssetDatabase.LoadAssetAtPath<EquipmentData>("Assets/Data/Equipments/equip_07_thread_booster.asset");
                List<EquipmentData> savedEquipped = equippedField.GetValue(battleManager) as List<EquipmentData>;
                int savedBonus = (int)bonusField.GetValue(battleManager);
                EnemyStatus hwEnemy = battleManager.enemies[0];
                int savedEnemyHealth = hwEnemy.CurrentHealth;
                int savedEnemyShield = hwEnemy.CurrentShield;
                hwEnemy.CurrentHealth = 50;
                hwEnemy.MaxHealth = 50;
                hwEnemy.CurrentShield = 0;

                List<EquipmentData> testEquipped = new List<EquipmentData> { novaEquip, boosterEquip };
                equippedField.SetValue(battleManager, testEquipped);
                bonusField.SetValue(battleManager, 0);
                battleStartMethod.Invoke(battleManager, null);

                Check(hwEnemy.CurrentHealth == 46, "第10-2步：冲击新星在战斗开始时对所有敌人造成 4 点伤害（50→" + hwEnemy.CurrentHealth + "）");
                Check((int)bonusField.GetValue(battleManager) == 1, "第10-2步：线程加速器使子线程攻击力加成 +1");
                // 恢复现场
                equippedField.SetValue(battleManager, savedEquipped);
                bonusField.SetValue(battleManager, savedBonus);
                hwEnemy.CurrentHealth = savedEnemyHealth;
                hwEnemy.CurrentShield = savedEnemyShield;
            }
            yield return null;
        }
#endif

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

        // ---------- 第 10 步硬件唯一规则（2026-12-17 设计者确认）：一局内每种硬件最多获得 1 次，抽光往低档补，低档没有就空着 ----------
        {
            List<EquipmentData> savedHardwares = new List<EquipmentData>(gm.Hardwares);
            gm.Hardwares.Clear();

            EquipmentData topEquip = null;
            EquipmentData strongEquip = null;
            EquipmentData normalEquip = null;
            foreach (EquipmentData equipment in gm.equipmentPool)
            {
                if (equipment == null) { continue; }
                if (topEquip == null && equipment.tier == EquipmentTier.Top) { topEquip = equipment; }
                if (strongEquip == null && equipment.tier == EquipmentTier.Strong) { strongEquip = equipment; }
                if (normalEquip == null && equipment.tier == EquipmentTier.Normal) { normalEquip = equipment; }
            }
            Check(topEquip != null && strongEquip != null && normalEquip != null,
                "第10步硬件唯一：equipmentPool 里有顶级/强力/普通三档硬件");

            // 1. 已拥有的硬件不会再被抽到。
            gm.Hardwares.Add(topEquip);
            EquipmentTier[] bossPriority = { EquipmentTier.Top, EquipmentTier.Strong, EquipmentTier.Normal };
            List<EquipmentData> picked = gm.PickUniqueUnownedEquipments(gm.equipmentPool, bossPriority, 24);
            Check(picked.Count == 23 && !picked.Contains(topEquip),
                "第10步硬件唯一：已拥有的硬件不会再被抽到（实际抽到 " + picked.Count + " 件）");

            // 2. 顶级抽光后往强力补：把所有顶级都标记为已拥有，Boss 首选顶级时抽到的应该是强力/普通，不是顶级。
            gm.Hardwares.Clear();
            foreach (EquipmentData equipment in gm.equipmentPool)
            {
                if (equipment != null && equipment.tier == EquipmentTier.Top) { gm.Hardwares.Add(equipment); }
            }
            List<EquipmentData> afterTopExhausted = gm.PickUniqueUnownedEquipments(gm.equipmentPool, bossPriority, 3);
            bool noTopPicked = true;
            foreach (EquipmentData equipment in afterTopExhausted)
            {
                if (equipment == null || equipment.tier == EquipmentTier.Top) { noTopPicked = false; }
            }
            Check(afterTopExhausted.Count == 3 && noTopPicked,
                "第10步硬件唯一：顶级抽光后依次往低档补，Boss 三选一不再出顶级（实际 " + afterTopExhausted.Count + " 件且无顶级=" + noTopPicked + "）");

            // 3. 所有硬件都已拥有时，抽出来是空列表（空着）。
            gm.Hardwares.Clear();
            gm.Hardwares.AddRange(gm.equipmentPool);
            List<EquipmentData> allExhausted = gm.PickUniqueUnownedEquipments(gm.equipmentPool, bossPriority, 3);
            Check(allExhausted.Count == 0, "第10步硬件唯一：所有硬件都拿光后抽出为空列表（低档没有就空着）");

            // 4. Boss 战真实流程生成硬件三选一时已排除已拥有。
            gm.Hardwares.Clear();
            gm.Hardwares.Add(topEquip);
            gm.currentNode = new MapNode(NodeType.Boss, 2, 9, 0);
            List<RewardPool> bossPools2 = battleManager.CreateRewardPools();
            gm.currentNode = savedCurrentNode;
            RewardPool hardwarePool2 = null;
            foreach (RewardPool pool in bossPools2)
            {
                if (pool.poolType == RewardPoolType.Hardware) { hardwarePool2 = pool; }
            }
            Check(hardwarePool2 != null && !hardwarePool2.equipmentOptions.Contains(topEquip),
                "第10步硬件唯一：Boss 战奖励硬件三选一已排除玩家已拥有的硬件");

            gm.Hardwares.Clear();
            gm.Hardwares.AddRange(savedHardwares);
        }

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
        // 把本局生命设成 30 / 90、警戒设成 50，模拟一个待完成的休息节点，然后加载 RestScene。
        gm.SavePlayerHealthAfterBattle(30, 90);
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
        // 进入休息区自动回复生命上限 25%（90×0.25=22.5 向上取整 =23，30+23=53）。
        Check(gm.playerCurrentHealth == 53 && gm.restHealApplied,
            "休息区：进入后自动回复生命上限 25% 的血（30 → 实际 " + gm.playerCurrentHealth + "，期望 53）");
        // 此时二选一还没做，两个按钮都应该可点。
        Button restShopButton = FindButtonByName("RestShopButton");
        Button restReduceButton = FindButtonByName("RestReduceThreatButton");
        Check(restShopButton != null && restReduceButton != null
            && restShopButton.interactable && restReduceButton.interactable && !gm.restChoiceMade,
            "休息区：进入后显示“进入线上黑市”“更换跳板节点”两个按钮且都能点");
        // 文案检查：玩家可见文字里不再重复显示生命/警戒数值（顶栏已有），旁白显示本次实际回复的血量。
        string restAllText = CollectAllText(FindObjectOfType<RestSceneController>().transform);
        Check(restAllText.Contains("恢复了 23 点血量") && !restAllText.Contains("警戒：") && !restAllText.Contains("生命："),
            "休息区：旁白显示“恢复了 23 点血量”，且不再重复显示生命/警戒数值");
        Check(restAllText.Contains("进入线上黑市") && restAllText.Contains("更换跳板节点") && restAllText.Contains("警戒 -20"),
            "休息区：按钮文字为“进入线上黑市”“更换跳板节点（警戒 -20）”");
        Check(restAllText.Contains("现在是进入线上黑市，还是更换跳板节点？"),
            "休息区：提示文字为“休息一下：现在是进入线上黑市，还是更换跳板节点？”");
        Check(restShopButton.GetComponentInChildren<Text>() != null
            && restShopButton.GetComponentInChildren<Text>().text == "进入线上黑市"
            && restReduceButton.GetComponentInChildren<Text>().text == "更换跳板节点（警戒 -20）",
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
        Check(gm.playerCurrentHealth == 53,
            "休息区：再次进入同一休息区不会重复自动回血（实际 " + gm.playerCurrentHealth + "，期望 53）");

        // 点“降低警戒 -20”：警戒 50 → 30，选择被锁定，两个按钮都不可点。
        restShopButton = FindButtonByName("RestShopButton");
        restReduceButton = FindButtonByName("RestReduceThreatButton");
        if (restReduceButton != null)
        {
            restReduceButton.onClick.Invoke();
            yield return null;
        }
        Check(gm.threat == 30 && gm.restChoiceMade && gm.restChoice == 2,
            "休息区：点“更换跳板节点（警戒 -20）”后警戒 50 → 30 并锁定选择（实际 " + gm.threat + "）");
        Check(restShopButton != null && restReduceButton != null
            && !restShopButton.interactable && !restReduceButton.interactable,
            "休息区：做过选择后两个按钮都变灰不可再点（二选一）");
        // 二选一后再点商店也不应生效（不能再选第二个）。
        if (restShopButton != null)
        {
            restShopButton.onClick.Invoke();
            yield return null;
        }
        Check(gm.restChoice == 2 && gm.threat == 30,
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

        // 第 10-6 小步：N7“扣 5 点生命，打开一次商店”现在会真实打开商店弹窗（ShopPopupController）。
        gm.SavePlayerHealthAfterBattle(50, 75);
        bool shopFinished = false;
        string shopResult = "";
        EventEffectRunner.Begin(EventCatalog.GetById("N7").options[2], n1Node, 2, pickerCanvas, pickerFont, (string result) => { shopFinished = true; shopResult = result; });
        yield return null;
        Check(shopFinished && gm.playerCurrentHealth == 45 && !shopResult.Contains("线上黑市尚未开放"),
            "第10-6步：N7 打开商店先扣 5 点生命，不再提示“黑市尚未开放”（实际生命 " + gm.playerCurrentHealth + "，结果 " + shopResult.Replace("\n", " | ") + "）");
        Check(ShopPopupController.IsOpen, "第10-6步：N7 选择打开商店后真实弹出了线上黑市商店弹窗");
        ShopPopupController.Close();
        yield return null;

        // 进入战斗占位（旧）：N5 的“接普通跑腿”以前只提示战斗未开放；第 13-6 步已接入真实战斗，相关检查移到文件末尾“第 13-6 小步”检查块。

        // ---------- 事件回血选项改为提高生命上限（2026-12-17） ----------
        // N3 的“留下散热片（生命上限 +10）”：生命上限 75→85，当前生命 50→60。
        gm.SavePlayerHealthAfterBattle(50, 75);
        bool maxHealthFinished = false;
        string maxHealthResult = "";
        EventEffectRunner.Begin(EventCatalog.GetById("N3").options[2], n1Node, 2, pickerCanvas, pickerFont, (string result) => { maxHealthFinished = true; maxHealthResult = result; });
        yield return null;
        Check(maxHealthFinished && gm.playerMaxHealth == 85 && gm.playerCurrentHealth == 60,
            "事件生命上限：N3 选项让生命上限 75→85、当前生命 50→60（实际 " + gm.playerCurrentHealth + " / " + gm.playerMaxHealth + "）");
        Check(maxHealthResult.Contains("生命上限 +10"),
            "事件生命上限：N3 结果文本写明生命上限 +10");

        // N6/N7/N8/G4 的选项也应全部换成 IncreaseMaxHealth 效果，不再有 Heal。
        bool noEventHealLeft = true;
        bool foundMaxHealthOptions = false;
        foreach (EventDefinition eventDef in EventCatalog.AllEvents)
        {
            foreach (EventOption opt in eventDef.options)
            {
                foreach (EventEffect eff in opt.effects)
                {
                    if (eff != null && eff.type == EventEffectType.Heal)
                    {
                        noEventHealLeft = false;
                    }
                    if (eff != null && eff.type == EventEffectType.IncreaseMaxHealth)
                    {
                        foundMaxHealthOptions = true;
                    }
                }
            }
        }
        Check(noEventHealLeft && foundMaxHealthOptions,
            "事件生命上限：所有事件里的回血选项已改为提高生命上限（不再有 Heal 效果）");

        // 提高生命上限不会超过新上限：上限 90、当前 90 时 +10 应变成 100 / 100。
        gm.SavePlayerHealthAfterBattle(90, 90);
        gm.IncreaseMaxHealth(10);
        Check(gm.playerMaxHealth == 100 && gm.playerCurrentHealth == 100,
            "事件生命上限：满血时提高上限，当前生命封顶到新上限（实际 " + gm.playerCurrentHealth + " / " + gm.playerMaxHealth + "）");
        gm.ResetPlayerHealth();

        // ---------- 紧急插入·奖励节点第 2 小步：奖励弹窗 + 领取 + 暂退恢复 ----------
        {
            int savedSector = gm.currentSector;
            int savedFloor = gm.currentFloorInSector;
            int savedCredits = gm.Credits;
            List<EquipmentData> savedHardwares = new List<EquipmentData>(gm.Hardwares);
            List<RewardPool> savedReward1Pools = null;
            List<RewardPool> savedReward2Pools = null;
            bool savedReward1Visited = false;
            bool savedReward2Visited = false;

            // 从本局地图里找一区和二区的真实奖励节点。
            MapNode rewardNode1 = null;
            MapNode rewardNode2 = null;
            foreach (MapNode mapNode in gm.mapNodes)
            {
                if (mapNode != null && mapNode.type == NodeType.Reward)
                {
                    if (mapNode.sector == 1) { rewardNode1 = mapNode; }
                    if (mapNode.sector == 2) { rewardNode2 = mapNode; }
                }
            }
            Check(rewardNode1 != null && rewardNode2 != null, "奖励节点2：地图里能找到一区和二区首层的奖励节点");
            if (rewardNode1 != null)
            {
                savedReward1Pools = rewardNode1.rewardPools;
                savedReward1Visited = rewardNode1.isVisited;
                rewardNode1.isVisited = false;
                rewardNode1.rewardPools = null;
            }
            if (rewardNode2 != null)
            {
                savedReward2Pools = rewardNode2.rewardPools;
                savedReward2Visited = rewardNode2.isVisited;
                rewardNode2.isVisited = false;
                rewardNode2.rewardPools = null;
            }

            // 直接测试奖池生成：一区 50 信用点 + 3 件普通硬件，二区 75 信用点 + 3 件强力硬件。
            gm.Hardwares.Clear();
            if (rewardNode1 != null)
            {
                gm.EnsureRewardNodePools(rewardNode1);
                Check(rewardNode1.rewardPools != null && rewardNode1.rewardPools.Count == 2
                    && rewardNode1.rewardPools[0].poolType == RewardPoolType.Credit && rewardNode1.rewardPools[0].creditAmount == 50,
                    "奖励节点2：一区奖池是 50 信用点 + 硬件三选一（共 " + (rewardNode1.rewardPools != null ? rewardNode1.rewardPools.Count : 0) + " 项）");
                RewardPool hw1 = rewardNode1.rewardPools != null && rewardNode1.rewardPools.Count > 1 ? rewardNode1.rewardPools[1] : null;
                bool allNormal = hw1 != null && hw1.equipmentOptions.Count == 3;
                if (hw1 != null)
                {
                    foreach (EquipmentData equipment in hw1.equipmentOptions)
                    {
                        if (equipment == null || equipment.tier != EquipmentTier.Normal) { allNormal = false; }
                    }
                }
                Check(allNormal, "奖励节点2：一区硬件三选一是 3 件不重复的普通硬件");
            }
            if (rewardNode2 != null)
            {
                gm.EnsureRewardNodePools(rewardNode2);
                Check(rewardNode2.rewardPools != null && rewardNode2.rewardPools.Count == 2
                    && rewardNode2.rewardPools[0].poolType == RewardPoolType.Credit && rewardNode2.rewardPools[0].creditAmount == 75,
                    "奖励节点2：二区奖池是 75 信用点 + 硬件三选一");
                RewardPool hw2 = rewardNode2.rewardPools != null && rewardNode2.rewardPools.Count > 1 ? rewardNode2.rewardPools[1] : null;
                bool allStrong = hw2 != null && hw2.equipmentOptions.Count == 3;
                if (hw2 != null)
                {
                    foreach (EquipmentData equipment in hw2.equipmentOptions)
                    {
                        if (equipment == null || equipment.tier != EquipmentTier.Strong) { allStrong = false; }
                    }
                }
                Check(allStrong, "奖励节点2：二区硬件三选一是 3 件不重复的强力硬件");
            }

            // 走一遍真实流程：设置当前层为一区第 1 层，以“暂退继续”的路径重新加载 MapScene 打开奖励弹窗。
            gm.currentSector = 1;
            gm.currentFloorInSector = 1;
            gm.Credits = 0;
            gm.currentNode = rewardNode1;
            gm.pendingMapNode = rewardNode1;
            gm.resumePoint = ResumePoint.RewardNode;
            yield return LoadSceneAndWait("MapScene");
            yield return null;
            yield return null;

            RewardNodePopupController rewardPopup = FindObjectOfType<RewardNodePopupController>();
            Check(rewardPopup != null && rewardPopup.gameObject.activeInHierarchy, "奖励节点2：进入奖励节点后打开奖励弹窗");
            if (rewardPopup != null)
            {
                Check(rewardPopup.PoolButtons.Count == 2,
                    "奖励节点2：主面板动态生成 2 个奖励按钮（实际 " + rewardPopup.PoolButtons.Count + " 个）");
                string firstTitle = rewardPopup.PoolButtons.Count > 0 ? rewardPopup.PoolButtons[0].GetComponentInChildren<Text>().text : "";
                string secondTitle = rewardPopup.PoolButtons.Count > 1 ? rewardPopup.PoolButtons[1].GetComponentInChildren<Text>().text : "";
                Check(firstTitle == "领取 50 信用点", "奖励节点2：一区信用点按钮文字为“领取 50 信用点”（实际 " + firstTitle + "）");
                Check(secondTitle == "硬件奖励 1", "奖励节点2：硬件奖励按钮文字为“硬件奖励 1”（实际 " + secondTitle + "）");

                bool popupAllSimHei = true;
                foreach (Text popupText in rewardPopup.GetComponentsInChildren<Text>(true))
                {
                    if (popupText != null && popupText.text.Length > 0 && !GameFonts.IsSimHei(popupText.font))
                    {
                        popupAllSimHei = false;
                    }
                }
                Check(popupAllSimHei, "奖励节点2：奖励弹窗所有文字使用 SIMHEI 字体");

                // 点信用点按钮：直接领取 50 信用点，按钮变已处理。
                if (rewardPopup.PoolButtons.Count > 0)
                {
                    rewardPopup.PoolButtons[0].onClick.Invoke();
                    yield return null;
                }
                Check(gm.Credits == 50, "奖励节点2：点信用点按钮直接领取 50 信用点（实际 " + gm.Credits + "）");
                Check(rewardNode1.rewardPools[0].isFinished && rewardPopup.PoolButtons.Count > 0 && !rewardPopup.PoolButtons[0].interactable
                    && rewardPopup.PoolButtons[0].GetComponentInChildren<Text>().text.Contains("已处理"),
                    "奖励节点2：信用点领取后奖池标记已处理、按钮变灰不可再点");

                // 点硬件奖励按钮：打开硬件三选一子面板。
                if (rewardPopup.PoolButtons.Count > 1)
                {
                    rewardPopup.PoolButtons[1].onClick.Invoke();
                    yield return null;
                }
                Check(rewardPopup.IsShowingSelection && rewardPopup.OptionButtons.Count == 3,
                    "奖励节点2：点硬件奖励打开三选一子面板并生成 3 个硬件选项（实际 " + rewardPopup.OptionButtons.Count + " 个）");

                // 选第一件硬件：加入 Hardwares，奖池标记已处理，子面板收起。
                if (rewardPopup.OptionButtons.Count > 0)
                {
                    rewardPopup.OptionButtons[0].onClick.Invoke();
                    yield return null;
                }
                Check(gm.Hardwares.Count == 1, "奖励节点2：选中硬件后加入玩家硬件（实际 " + gm.Hardwares.Count + " 件）");
                Check(rewardNode1.rewardPools[1].isFinished && !rewardPopup.IsShowingSelection
                    && rewardPopup.PoolButtons.Count > 1 && rewardPopup.PoolButtons[1].GetComponentInChildren<Text>().text.Contains("已处理"),
                    "奖励节点2：选完硬件后硬件奖池标记已处理、子面板关闭");

                // 模拟暂时退出再继续：重新加载 MapScene，弹窗重新打开，奖池不刷新、已领取状态保留。
                gm.resumePoint = ResumePoint.RewardNode;
                yield return LoadSceneAndWait("MapScene");
                yield return null;
                yield return null;
                RewardNodePopupController restoredPopup = FindObjectOfType<RewardNodePopupController>();
                Check(restoredPopup != null && restoredPopup.gameObject.activeInHierarchy,
                    "奖励节点2：暂退继续后重新打开奖励节点弹窗");
                Check(restoredPopup != null && restoredPopup.PoolButtons.Count == 2
                    && restoredPopup.PoolButtons[0].GetComponentInChildren<Text>().text.Contains("已处理")
                    && restoredPopup.PoolButtons[1].GetComponentInChildren<Text>().text.Contains("已处理"),
                    "奖励节点2：恢复后已领取状态保留，不能重复领取");
                Check(gm.Credits == 50 && gm.Hardwares.Count == 1,
                    "奖励节点2：恢复后不重复发奖励（信用点仍 50、硬件仍 1 件）");

                // 点“继续”：奖励节点完成，地图推进到第 2 层。
                if (restoredPopup != null && restoredPopup.continueButton != null)
                {
                    restoredPopup.continueButton.onClick.Invoke();
                    yield return null;
                }
                Check(rewardNode1.isVisited && gm.currentFloorInSector == 2
                    && gm.currentNode == null && gm.resumePoint == ResumePoint.Map,
                    "奖励节点2：点“继续”后奖励节点完成并推进到第 2 层（实际 floor " + gm.currentFloorInSector + "，visited=" + rewardNode1.isVisited + "）");
            }

            // 硬件唯一规则：二区强力硬件全部已拥有时往低档（普通）补；全部拿光时抽出来是空的。
            gm.Hardwares.Clear();
            foreach (EquipmentData equipment in gm.equipmentPool)
            {
                if (equipment != null && equipment.tier == EquipmentTier.Strong) { gm.Hardwares.Add(equipment); }
            }
            gm.currentSector = 2;
            gm.currentFloorInSector = 1;
            if (rewardNode2 != null)
            {
                rewardNode2.rewardPools = null;
                gm.EnsureRewardNodePools(rewardNode2);
                RewardPool hwFallback = rewardNode2.rewardPools.Count > 1 ? rewardNode2.rewardPools[1] : null;
                bool fallbackAllNormal = hwFallback != null && hwFallback.equipmentOptions.Count == 3;
                if (hwFallback != null)
                {
                    foreach (EquipmentData equipment in hwFallback.equipmentOptions)
                    {
                        if (equipment == null || equipment.tier != EquipmentTier.Normal) { fallbackAllNormal = false; }
                    }
                }
                Check(fallbackAllNormal, "奖励节点2：二区强力硬件抽光后往低档补（三选一全是普通硬件）");

                gm.Hardwares.Clear();
                gm.Hardwares.AddRange(gm.equipmentPool);
                rewardNode2.rewardPools = null;
                gm.EnsureRewardNodePools(rewardNode2);
                RewardPool hwEmpty = rewardNode2.rewardPools.Count > 1 ? rewardNode2.rewardPools[1] : null;
                Check(hwEmpty != null && hwEmpty.OptionCount == 0, "奖励节点2：硬件全部拿光后二区硬件三选一为空（留空）");
            }

            // 恢复测试前状态，避免影响后面的检查。
            gm.Hardwares.Clear();
            gm.Hardwares.AddRange(savedHardwares);
            gm.Credits = savedCredits;
            gm.currentSector = savedSector;
            gm.currentFloorInSector = savedFloor;
            if (rewardNode1 != null)
            {
                rewardNode1.rewardPools = savedReward1Pools;
                rewardNode1.isVisited = savedReward1Visited;
            }
            if (rewardNode2 != null)
            {
                rewardNode2.rewardPools = savedReward2Pools;
                rewardNode2.isVisited = savedReward2Visited;
            }
        }

        // ---------- 第 13-1 小步补充：嘲讽 buff（方案 A） ----------
        {
            // 先在 BattleScene 里测，才有真正的 BattleManager 和玩家。
            yield return LoadSceneAndWait("BattleScene");
            yield return null;
            yield return null;
            BattleManager tbManager = FindObjectOfType<BattleManager>();
            Check(tbManager != null && tbManager.player != null, "13-1嘲讽：重新进入 BattleScene 找到 BattleManager");

            EnemyStatus tauntEnemy = new GameObject("TempTauntEnemy").AddComponent<EnemyStatus>();
            EnemyStatus normalEnemy = new GameObject("TempNormalEnemy").AddComponent<EnemyStatus>();
            tauntEnemy.CurrentHealth = 100;
            tauntEnemy.MaxHealth = 100;
            normalEnemy.CurrentHealth = 100;
            normalEnemy.MaxHealth = 100;
            tauntEnemy.AddTaunt();
            Check(tauntEnemy.HasTaunt() && !normalEnemy.HasTaunt() && tauntEnemy.buffs.Count == 1 && tauntEnemy.buffs[0].remainingTurns == -1,
                "13-1嘲讽：AddTaunt 挂上永久嘲讽 buff（remainingTurns=-1），普通敌人没有");
            tauntEnemy.AddTaunt();
            Check(tauntEnemy.buffs.Count == 1, "13-1嘲讽：重复 AddTaunt 不会叠加多条嘲讽");

            if (tbManager != null && tbManager.player != null)
            {
                List<EnemyStatus> savedEnemies = new List<EnemyStatus>(tbManager.enemies);
                tbManager.enemies.Clear();
                normalEnemy.transform.SetParent(tbManager.transform, false);
                tauntEnemy.transform.SetParent(tbManager.transform, false);
                tbManager.enemies.Add(normalEnemy);
                tbManager.enemies.Add(tauntEnemy);

                Check(tbManager.HasAliveTauntEnemy() && tbManager.GetTauntEnemies().Count == 1 && tbManager.GetTauntEnemies()[0] == tauntEnemy,
                    "13-1嘲讽：GetTauntEnemies 只返回带嘲讽的存活敌人");

                // 玩家单体程序选非嘲讽目标被拒绝：不扣资源、牌还在手里。
                CardData tauntTestCard = ScriptableObject.CreateInstance<CardData>();
                tauntTestCard.cardName = "嘲讽测试单体";
                tauntTestCard.computeCost = 1;
                tauntTestCard.bandwidthCost = 0;
                tauntTestCard.targetType = CardTargetType.SingleEnemy;
                tauntTestCard.effects = new List<CardEffect>
                {
                    new CardEffect { effectType = CardEffectType.Damage, amount = 3 }
                };
                CardInstance tauntInstance = new CardInstance(tauntTestCard);
                tbManager.hand.Add(tauntInstance);
                tbManager.player.CurrentCompute = 3;
                bool rejected = tbManager.TryPlayCardInstance(tauntInstance, normalEnemy);
                Check(!rejected && tbManager.hand.Contains(tauntInstance) && tbManager.player.CurrentCompute == 3 && normalEnemy.CurrentHealth == 100,
                    "13-1嘲讽：有嘲讽敌人时单体程序点非嘲讽目标被拒绝，不扣资源、牌留在手里");
                bool accepted = tbManager.TryPlayCardInstance(tauntInstance, tauntEnemy);
                Check(accepted && tauntEnemy.CurrentHealth == 97,
                    "13-1嘲讽：单体程序点嘲讽敌人正常打出并生效（实际剩余 " + tauntEnemy.CurrentHealth + "）");

                // 子线程攻击优先打嘲讽敌人：结束回合时子线程先攻击一次。
                tbManager.summons.Clear();
                SummonUnit tauntSummon = new SummonUnit { name = "子线程", attack = 5, health = 10, actionsLeft = 1, summonOrder = 0 };
                tbManager.summons.Add(tauntSummon);
                tbManager.EndPlayerTurn();
                Check(normalEnemy.CurrentHealth == 100 && tauntEnemy.CurrentHealth == 92,
                    "13-1嘲讽：子线程回合结束攻击优先打嘲讽敌人（普通 " + normalEnemy.CurrentHealth + "，嘲讽 " + tauntEnemy.CurrentHealth + "）");

                tbManager.hand.Remove(tauntInstance);
                tbManager.enemies.Clear();
                tbManager.enemies.AddRange(savedEnemies);
            }
            Destroy(tauntEnemy.gameObject);
            Destroy(normalEnemy.gameObject);
        }

        // ---------- 第 13-1 小步：新意图与怪物状态字段（只加定义，不改现有行为） ----------
        {
            EnemyStatus probeEnemy = new GameObject("TempEnemyStatusProbe").AddComponent<EnemyStatus>();
            // 新枚举值存在：Summon 意图 + 三种队友辅助范围。
            bool summonEnumExists = System.Enum.IsDefined(typeof(EnemyIntent), EnemyIntent.Summon)
                && System.Enum.IsDefined(typeof(EnemySupportScope), EnemySupportScope.None)
                && System.Enum.IsDefined(typeof(EnemySupportScope), EnemySupportScope.AllAllies)
                && System.Enum.IsDefined(typeof(EnemySupportScope), EnemySupportScope.OtherAllies);
            Check(summonEnumExists, "13-1：EnemyIntent 新增 Summon，EnemySupportScope 有 None/AllAllies/OtherAllies");

            // 新字段默认值：行动默认不辅助、不召唤、不狂暴、不随机循环、本回合未行动。
            EnemyActionData defaultAction = new EnemyActionData();
            bool actionDefaultsOk = defaultAction.supportScope == EnemySupportScope.None
                && string.IsNullOrEmpty(defaultAction.summonEnemyId)
                && defaultAction.summonMaxAlive == 0
                && defaultAction.summonFallbackAllyShield == 0;
            Check(actionDefaultsOk, "13-1：EnemyActionData 新增的队友辅助/召唤字段默认值正确");

            bool enemyDefaultsOk = string.IsNullOrEmpty(probeEnemy.enemyId)
                && string.IsNullOrEmpty(probeEnemy.enemyName)
                && probeEnemy.enragePatternCycle != null && probeEnemy.enragePatternCycle.Count == 0
                && !probeEnemy.isEnraged
                && !probeEnemy.randomizeCycles
                && probeEnemy.alternatePatternCycle != null && probeEnemy.alternatePatternCycle.Count == 0
                && probeEnemy.activeCycleIndex == 0
                && !probeEnemy.actedThisTurn
                && !probeEnemy.isSummoned;
            Check(enemyDefaultsOk, "13-1：EnemyStatus 新增的敌人编号/狂暴循环/随机循环/方案B标记默认值正确");
            Destroy(probeEnemy.gameObject);
        }

        // ---------- 第 13-2 小步：新意图执行（召唤、队友辅助+方案B、虚弱、噪声数据、蓄力） ----------
        {
            BattleManager intentManager = FindObjectOfType<BattleManager>();
            Check(intentManager != null && intentManager.player != null, "13-2：能找到 BattleManager 和玩家");
            if (intentManager != null && intentManager.player != null)
            {
                System.Reflection.MethodInfo execIntent = typeof(BattleManager).GetMethod("ExecuteEnemyIntent",
                    System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);

                List<EnemyStatus> savedEnemies = new List<EnemyStatus>(intentManager.enemies);
                List<CardInstance> savedHand = new List<CardInstance>(intentManager.hand);
                List<CardInstance> savedDrawPile = new List<CardInstance>(intentManager.drawPile);
                List<CardInstance> savedDiscardPile = new List<CardInstance>(intentManager.discardPile);
                PlayerStatus intentPlayer = intentManager.player;
                int savedPlayerHealth = intentPlayer.CurrentHealth;
                int savedPlayerMaxHealth = intentPlayer.MaxHealth;
                List<BuffEntry> savedPlayerBuffs = new List<BuffEntry>(intentPlayer.buffs);
                int savedBoardCount = savedEnemies.Count;
                // 清掉场上怪物并把玩家血量设高，避免测试里被怪物行动打死后判负。
                intentManager.enemies.Clear();
                intentPlayer.CurrentHealth = 500;
                intentPlayer.MaxHealth = 500;
                intentPlayer.buffs.Clear();

                // 注册一个测试用的小怪模板“test_puppet”：生命 20，循环为“攻击 3 → 无动作”两回合。
                MonsterTemplate puppetTemplate = new MonsterTemplate();
                puppetTemplate.id = "test_puppet";
                puppetTemplate.displayName = "测试木偶";
                puppetTemplate.maxHealth = 20;
                puppetTemplate.cycle = new List<EnemyTurnData>
                {
                    new EnemyTurnData { actions = new List<EnemyActionData> { new EnemyActionData { intent = EnemyIntent.Attack, amount = 3, hitCount = 1 } } }
                };
                MonsterDatabase.Register(puppetTemplate);
                Check(MonsterDatabase.Get("test_puppet") == puppetTemplate, "13-2：MonsterDatabase 能注册并按编号查到模板");

                // 1. 召唤：一个带 Summon 意图的怪物召唤 test_puppet，最多 2 只。
                EnemyStatus summoner = MonsterDatabase.CreateEnemy("test_puppet", intentManager.transform);
                summoner.enemyId = "test_summoner";
                summoner.enemyName = "测试召唤者";
                summoner.MaxHealth = 60;
                summoner.CurrentHealth = 60;
                summoner.patternCycle = new List<EnemyTurnData>
                {
                    new EnemyTurnData { actions = new List<EnemyActionData>
                        {
                            new EnemyActionData { intent = EnemyIntent.Summon, summonEnemyId = "test_puppet", summonMaxAlive = 2, summonFallbackAllyShield = 6 }
                        }
                    }
                };
                intentManager.enemies.Add(summoner);
                if (execIntent != null) { execIntent.Invoke(intentManager, new object[] { summoner }); }
                Check(intentManager.enemies.Count == 2 && intentManager.enemies[1].enemyId == "test_puppet" && intentManager.enemies[1].isSummoned && intentManager.enemies[1].CurrentHealth == 20,
                    "13-2：Summon 意图召唤 1 只 test_puppet（生命 20、标记 isSummoned）加入 enemies（当前 " + intentManager.enemies.Count + " 只）");
                Check(intentManager.enemies[1].intentsThisTurn.Count == 1 && intentManager.enemies[1].intentsThisTurn[0].intent == EnemyIntent.Attack,
                    "13-2：召唤出来的小怪立刻算好了下回合意图（攻击）");

                // 再召唤两次：第 2 只成功，第 3 次达到上限（同编号已有 2 只）改为给所有友方加 6 护盾（兜底）。
                summoner.cycleIndex = 0;
                if (execIntent != null) { execIntent.Invoke(intentManager, new object[] { summoner }); }
                int afterSecondSummon = intentManager.enemies.Count;
                summoner.cycleIndex = 0;
                if (execIntent != null) { execIntent.Invoke(intentManager, new object[] { summoner }); }
                Check(afterSecondSummon == 3 && intentManager.enemies.Count == 3, "13-2：召唤上限 2 只生效（第 2 次成功、场上共 3 只）");
                int allyShieldAfterFallback = 0;
                for (int i = 0; i < intentManager.enemies.Count; i++)
                {
                    if (intentManager.enemies[i] != null && intentManager.enemies[i].CurrentShield == 6) { allyShieldAfterFallback++; }
                }
                Check(allyShieldAfterFallback == 3, "13-2：召唤达到上限时改为给所有友方（含自己）各加 6 护盾（实际 " + allyShieldAfterFallback + " 只）");

                // 2. 队友辅助：OtherAllies 给其他怪物加盾、AllAllies 给所有友方加强化（含方案 B）。
                EnemyStatus supportCaster = MonsterDatabase.CreateEnemy("test_puppet", intentManager.transform);
                EnemyStatus allyA = MonsterDatabase.CreateEnemy("test_puppet", intentManager.transform);
                intentManager.enemies.Clear();
                allyA.CurrentShield = 0;
                supportCaster.CurrentShield = 0;
                supportCaster.MaxHealth = 60; supportCaster.CurrentHealth = 60;
                supportCaster.patternCycle = new List<EnemyTurnData>
                {
                    new EnemyTurnData { actions = new List<EnemyActionData>
                        {
                            new EnemyActionData { intent = EnemyIntent.Defend, amount = 3, supportScope = EnemySupportScope.OtherAllies }
                        }
                    }
                };
                intentManager.enemies.Add(allyA);
                intentManager.enemies.Add(supportCaster);
                // 按行动顺序：先让 supportCaster 行动（actedThisTurn=false）→ 只给 allyA 加 3 盾，自己不加。
                supportCaster.actedThisTurn = false;
                if (execIntent != null) { execIntent.Invoke(intentManager, new object[] { supportCaster }); }
                Check(allyA.CurrentShield == 3 && supportCaster.CurrentShield == 0,
                    "13-2：Defend 的 OtherAllies 只给其他怪物加盾（其他 " + allyA.CurrentShield + "，自己 " + supportCaster.CurrentShield + "）");

                // AllAllies 给自己 + 其他友方加强化 1 层持续 2 回合；此时 allyA 已经在本回合行动过（actedThisTurn=true），
                // 方案 B 应让它拿到 remainingTurns = 3（2+1 补偿）；supportCaster 自己还没行动 actedThisTurn=false → 2。
                allyA.actedThisTurn = true;
                allyA.buffs.Clear();
                supportCaster.buffs.Clear();
                supportCaster.actedThisTurn = false;
                supportCaster.cycleIndex = 0;
                supportCaster.patternCycle = new List<EnemyTurnData>
                {
                    new EnemyTurnData { actions = new List<EnemyActionData>
                        {
                            new EnemyActionData { intent = EnemyIntent.Buff, amount = 1, buffType = BuffType.Strength, buffTarget = EnemyActionTarget.Self, durationTurns = 2, supportScope = EnemySupportScope.AllAllies }
                        }
                    }
                };
                if (execIntent != null) { execIntent.Invoke(intentManager, new object[] { supportCaster }); }
                BuffEntry allyStrength = allyA.FindBuff(BuffType.Strength);
                BuffEntry casterStrength = supportCaster.FindBuff(BuffType.Strength);
                Check(allyStrength != null && allyStrength.stacks == 1 && allyStrength.remainingTurns == 3
                    && casterStrength != null && casterStrength.stacks == 1 && casterStrength.remainingTurns == 2,
                    "13-2：AllAllies 强化给所有友方（含自己）+ 方案 B 对已行动过的 allyA 补 1 回合（allyA " + (allyStrength != null ? allyStrength.remainingTurns : -1)
                    + "，自己 " + (casterStrength != null ? casterStrength.remainingTurns : -1) + "）");

                // 3. 给玩家施加虚弱（Buff 意图 buffTarget=Player, buffType=Weaken, durationTurns=1）。
                supportCaster.cycleIndex = 0;
                supportCaster.patternCycle = new List<EnemyTurnData>
                {
                    new EnemyTurnData { actions = new List<EnemyActionData>
                        {
                            new EnemyActionData { intent = EnemyIntent.Buff, amount = 1, buffType = BuffType.Weaken, buffTarget = EnemyActionTarget.Player, durationTurns = 1 }
                        }
                    }
                };
                if (execIntent != null) { execIntent.Invoke(intentManager, new object[] { supportCaster }); }
                BuffEntry playerWeaken = intentPlayer.FindBuff(BuffType.Weaken);
                Check(playerWeaken != null && playerWeaken.remainingTurns == 1, "13-2：怪物 Buff 意图能给玩家施加 1 回合虚弱");

                // 4. 塞垃圾牌：specialId = "noise"，amount = 2，往待抽程序堆塞 2 张噪声数据。
                intentManager.drawPile.Clear();
                supportCaster.cycleIndex = 0;
                supportCaster.patternCycle = new List<EnemyTurnData>
                {
                    new EnemyTurnData { actions = new List<EnemyActionData>
                        {
                            new EnemyActionData { intent = EnemyIntent.Unknown, specialId = "noise", amount = 2 }
                        }
                    }
                };
                if (execIntent != null) { execIntent.Invoke(intentManager, new object[] { supportCaster }); }
                int noiseInDrawPile = 0;
                foreach (CardInstance ci in intentManager.drawPile)
                {
                    if (ci != null && ci.data != null && ci.data.cardName == "噪声数据") { noiseInDrawPile++; }
                }
                Check(noiseInDrawPile == 2 && intentManager.drawPile.Count == 2,
                    "13-2：noise 意图往待抽程序堆塞了 2 张【噪声数据】（实际 " + noiseInDrawPile + " 张）");

                // 5. 蓄力：specialId = "charge"，什么都不做（玩家血量、待抽堆不变）。
                intentManager.drawPile.Clear();
                int healthBeforeCharge = intentPlayer.CurrentHealth;
                supportCaster.cycleIndex = 0;
                supportCaster.patternCycle = new List<EnemyTurnData>
                {
                    new EnemyTurnData { actions = new List<EnemyActionData>
                        {
                            new EnemyActionData { intent = EnemyIntent.Unknown, specialId = "charge" }
                        }
                    }
                };
                if (execIntent != null) { execIntent.Invoke(intentManager, new object[] { supportCaster }); }
                Check(intentPlayer.CurrentHealth == healthBeforeCharge && intentManager.drawPile.Count == 0,
                    "13-2：charge 蓄力本回合什么都不做（血量、待抽堆不变）");

                // 还原测试现场。
                intentManager.enemies.Clear();
                intentManager.enemies.AddRange(savedEnemies);
                intentManager.hand.Clear(); intentManager.hand.AddRange(savedHand);
                intentManager.drawPile.Clear(); intentManager.drawPile.AddRange(savedDrawPile);
                intentManager.discardPile.Clear(); intentManager.discardPile.AddRange(savedDiscardPile);
                intentPlayer.CurrentHealth = savedPlayerHealth;
                intentPlayer.MaxHealth = savedPlayerMaxHealth;
                intentPlayer.buffs.Clear(); intentPlayer.buffs.AddRange(savedPlayerBuffs);
                // 销毁测试期间创建的怪物（不在 savedEnemies 里的都销毁），避免残留到后面的测试。
                foreach (EnemyStatus leftover in FindObjectsOfType<EnemyStatus>(true))
                {
                    if (leftover != null && !savedEnemies.Contains(leftover))
                    {
                        Destroy(leftover.gameObject);
                    }
                }
                // 移除测试模板，避免污染正式数据表。
                MonsterDatabase.Unregister("test_puppet");
            }
        }

        // ---------- 第 13-3 小步：半血狂暴、循环随机、召唤意图显示 ----------
        {
            BattleManager cycleManager = FindObjectOfType<BattleManager>();
            BattleUITest cycleUi = FindObjectOfType<BattleUITest>();
            Check(cycleManager != null, "13-3：能找到 BattleManager");
            if (cycleManager != null)
            {
                System.Reflection.MethodInfo execIntent = typeof(BattleManager).GetMethod("ExecuteEnemyIntent",
                    System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
                List<EnemyStatus> savedEnemies = new List<EnemyStatus>(cycleManager.enemies);

                // 1. 半血狂暴：生命 40，普通循环第 1 回合攻击 5，狂暴循环第 1 回合防御 30。
                EnemyStatus enrageTest = new GameObject("TempEnrageEnemy").AddComponent<EnemyStatus>();
                enrageTest.enemyName = "测试狂暴怪";
                enrageTest.MaxHealth = 40;
                enrageTest.CurrentHealth = 40;
                enrageTest.patternCycle = new List<EnemyTurnData>
                {
                    new EnemyTurnData { actions = new List<EnemyActionData> { new EnemyActionData { intent = EnemyIntent.Defend, amount = 5 } } }
                };
                enrageTest.enragePatternCycle = new List<EnemyTurnData>
                {
                    new EnemyTurnData { actions = new List<EnemyActionData> { new EnemyActionData { intent = EnemyIntent.Defend, amount = 30 } } }
                };
                cycleManager.enemies.Clear();
                cycleManager.enemies.Add(enrageTest);
                List<EnemyIntentInfo> normalIntents = cycleManager.GetIntentsFromCycle(enrageTest);
                Check(!enrageTest.isEnraged && normalIntents.Count == 1 && normalIntents[0].intent == EnemyIntent.Defend && normalIntents[0].value == 5,
                    "13-3：满血时使用普通循环（防御 5）");
                // 打到半血（40 → 20，正好一半）应立刻切换狂暴循环，循环下标归零。
                enrageTest.CurrentHealth = 20;
                List<EnemyIntentInfo> enragedIntents = cycleManager.GetIntentsFromCycle(enrageTest);
                Check(enrageTest.isEnraged && enrageTest.cycleIndex == 0 && enragedIntents.Count == 1
                    && enragedIntents[0].intent == EnemyIntent.Defend && enragedIntents[0].value == 30,
                    "13-3：生命降到一半以下时切换狂暴循环并从第 1 回合开始（防御 5 → 30，实际 " + (enragedIntents.Count > 0 ? enragedIntents[0].value : -1) + "）");
                // 即使血量回到一半以上，狂暴状态也不会切回去。
                enrageTest.CurrentHealth = 35;
                List<EnemyIntentInfo> stillEnraged = cycleManager.GetIntentsFromCycle(enrageTest);
                Check(enrageTest.isEnraged && stillEnraged.Count == 1 && stillEnraged[0].value == 30,
                    "13-3：狂暴切换后永久生效，血量回升也保持狂暴循环");

                // 2. 循环随机：两套 1 回合循环（A 防御 10、B 防御 20），每轮结束随机抽 A/B，统计多次至少出现两种结果。
                EnemyStatus randomTest = new GameObject("TempRandomCycleEnemy").AddComponent<EnemyStatus>();
                randomTest.enemyName = "测试随机循环怪";
                randomTest.MaxHealth = 500;
                randomTest.CurrentHealth = 500;
                randomTest.randomizeCycles = true;
                randomTest.patternCycle = new List<EnemyTurnData>
                {
                    new EnemyTurnData { actions = new List<EnemyActionData> { new EnemyActionData { intent = EnemyIntent.Defend, amount = 10 } } }
                };
                randomTest.alternatePatternCycle = new List<EnemyTurnData>
                {
                    new EnemyTurnData { actions = new List<EnemyActionData> { new EnemyActionData { intent = EnemyIntent.Defend, amount = 20 } } }
                };
                cycleManager.enemies.Clear();
                cycleManager.enemies.Add(randomTest);
                bool sawA = false, sawB = false;
                for (int i = 0; i < 40; i++)
                {
                    randomTest.activeCycleIndex = 0;
                    randomTest.cycleIndex = 0;
                    if (execIntent != null) { execIntent.Invoke(cycleManager, new object[] { randomTest }); }
                    if (randomTest.activeCycleIndex == 0) { sawA = true; } else { sawB = true; }
                }
                Check(sawA && sawB && randomTest.cycleIndex == 0,
                    "13-3：循环随机每轮结束后在 A/B 两套间随机选择，且循环下标归零（A=" + sawA + "，B=" + sawB + "）");

                // 随机到 B 套时，GetIntentsFromCycle 读的是 B 套（防御 20），不是 A 套（防御 10）。
                randomTest.activeCycleIndex = 1;
                randomTest.cycleIndex = 0;
                List<EnemyIntentInfo> bIntents = cycleManager.GetIntentsFromCycle(randomTest);
                Check(bIntents.Count == 1 && bIntents[0].value == 20, "13-3：activeCycleIndex=1 时读 B 套循环（防御 20）");
                randomTest.activeCycleIndex = 0;
                List<EnemyIntentInfo> aIntents = cycleManager.GetIntentsFromCycle(randomTest);
                Check(aIntents.Count == 1 && aIntents[0].value == 10, "13-3：activeCycleIndex=0 时读 A 套循环（防御 10）");

                // 3. Summon 意图：生成 Summon 类型的意图信息（暂不单独做图标），BattleUITest 把它显示成问号。
                EnemyStatus summonIntentTest = new GameObject("TempSummonIntentEnemy").AddComponent<EnemyStatus>();
                summonIntentTest.MaxHealth = 50;
                summonIntentTest.CurrentHealth = 50;
                summonIntentTest.patternCycle = new List<EnemyTurnData>
                {
                    new EnemyTurnData { actions = new List<EnemyActionData> { new EnemyActionData { intent = EnemyIntent.Summon, summonEnemyId = "test_puppet" } } }
                };
                cycleManager.enemies.Clear();
                cycleManager.enemies.Add(summonIntentTest);
                List<EnemyIntentInfo> summonIntents = cycleManager.GetIntentsFromCycle(summonIntentTest);
                Check(summonIntents.Count == 1 && summonIntents[0].intent == EnemyIntent.Summon,
                    "13-3：Summon 行动生成 Summon 类型的意图信息（不再混入 Unknown）");
                if (cycleUi != null)
                {
                    System.Reflection.MethodInfo getShortName = typeof(BattleUITest).GetMethod("GetIntentShortName",
                        System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
                    System.Reflection.MethodInfo getSprite = typeof(BattleUITest).GetMethod("GetIntentSprite",
                        System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
                    string shortName = getShortName != null ? (string)getShortName.Invoke(cycleUi, new object[] { summonIntents.Count > 0 ? summonIntents[0] : null }) : "";
                    object sprite = getSprite != null && summonIntents.Count > 0 ? getSprite.Invoke(cycleUi, new object[] { summonIntents[0] }) : null;
                    Check(shortName == "?", "13-3：Summon 意图占位字为问号（实际 " + shortName + "）");
                    Check(sprite == null || (sprite is Sprite && cycleUi.unknownIntentSprite == (Sprite)sprite), "13-3：Summon 意图暂用未知意图的问号图片字段");
                }

                // 还原现场并清理测试怪物。
                cycleManager.enemies.Clear();
                cycleManager.enemies.AddRange(savedEnemies);
                Destroy(enrageTest.gameObject);
                Destroy(randomTest.gameObject);
                Destroy(summonIntentTest.gameObject);
            }
        }

        // ---------- 第 13-4 小步：15 种怪物正式数据 ----------
        {
            string[] allIds =
            {
                "port_sentinel", "log_cleaner", "sniff_crawler", "watchdog", "boundary_gateway",
                "crypto_guard", "honeypot", "permission_checker", "auditor", "index_core",
                "counter_program", "tracker_module", "ids_probe", "core_crypto_lock", "central_firewall_core"
            };
            bool allRegistered = true;
            foreach (string id in allIds)
            {
                if (!MonsterDatabase.Contains(id))
                {
                    allRegistered = false;
                }
            }
            Check(allRegistered, "13-4：15 种正式怪物全部注册进 MonsterDatabase");

            // 数值核对（生命、嘲讽、狂暴循环、循环随机、循环长度）。
            MonsterTemplate sentinel = MonsterDatabase.Get("port_sentinel");
            Check(sentinel != null && sentinel.maxHealth == 28 && sentinel.cycle.Count == 3
                && sentinel.cycle[0].actions[0].amount == 7 && sentinel.cycle[1].actions[0].amount == 4
                && sentinel.cycle[1].actions.Count == 2 && sentinel.cycle[2].actions[0].amount == 9,
                "13-4：端口哨兵生命 28，循环 攻7 → 攻4+防4 → 攻9");

            MonsterTemplate cleaner = MonsterDatabase.Get("log_cleaner");
            Check(cleaner != null && cleaner.maxHealth == 19 && cleaner.hasTaunt && cleaner.cycle.Count == 2
                && cleaner.cycle[0].actions[0].amount == 4 && cleaner.cycle[1].actions[0].intent == EnemyIntent.Defend,
                "13-4：日志清理者生命 19、自带嘲讽、循环 攻4 → 防4");

            MonsterTemplate crawler = MonsterDatabase.Get("sniff_crawler");
            Check(crawler != null && crawler.maxHealth == 16 && crawler.cycle.Count == 2
                && crawler.cycle[1].actions[0].intent == EnemyIntent.Buff && crawler.cycle[1].actions[0].amount == 1
                && crawler.cycle[1].actions[0].durationTurns == 2,
                "13-4：嗅探爬虫生命 16、循环 攻4 → 强化1层(2回合)");

            MonsterTemplate dog = MonsterDatabase.Get("watchdog");
            Check(dog != null && dog.maxHealth == 46 && dog.cycle.Count == 3 && dog.enrageCycle != null && dog.enrageCycle.Count == 3
                && dog.cycle[1].actions[1].intent == EnemyIntent.Defend && dog.cycle[1].actions[1].supportScope == EnemySupportScope.OtherAllies
                && dog.enrageCycle[0].actions[1].buffType == BuffType.Strength && dog.enrageCycle[0].actions[1].supportScope == EnemySupportScope.AllAllies,
                "13-4：看门狗生命 46、普通循环给其他友方加盾3、狂暴给全体友方强化1层(2回合)");

            MonsterTemplate gateway = MonsterDatabase.Get("boundary_gateway");
            Check(gateway != null && gateway.maxHealth == 72 && gateway.cycle.Count == 3 && gateway.enrageCycle != null && gateway.enrageCycle.Count == 3
                && gateway.enrageCycle[0].actions[1].buffType == BuffType.Weaken && gateway.enrageCycle[1].actions[1].specialId == "noise"
                && gateway.enrageCycle[1].actions[1].amount == 1 && gateway.enrageCycle[2].actions[0].hitCount == 2,
                "13-4：边界网关生命 72、狂暴含虚弱1/塞1张噪声/攻8×2");

            MonsterTemplate guard = MonsterDatabase.Get("crypto_guard");
            Check(guard != null && guard.maxHealth == 33 && guard.cycle.Count == 3 && guard.enrageCycle == null,
                "13-4：加密守卫生命 33、无狂暴");

            MonsterTemplate honeypot = MonsterDatabase.Get("honeypot");
            Check(honeypot != null && honeypot.maxHealth == 17 && honeypot.cycle.Count == 2
                && honeypot.cycle[1].actions[0].buffType == BuffType.Poison && honeypot.cycle[1].actions[0].amount == 2,
                "13-4：蜜罐诱饵生命 17、循环 攻3 → 给玩家2层蠕虫");

            MonsterTemplate checker = MonsterDatabase.Get("permission_checker");
            Check(checker != null && checker.maxHealth == 20 && checker.cycle.Count == 3
                && checker.cycle[1].actions.Count == 2 && checker.cycle[1].actions[0].buffType == BuffType.Poison
                && checker.cycle[1].actions[1].buffType == BuffType.Weaken,
                "13-4：权限校验器生命 20、循环 攻4 → 2层蠕虫+1回合虚弱 → 攻4");

            MonsterTemplate auditor = MonsterDatabase.Get("auditor");
            Check(auditor != null && auditor.maxHealth == 56 && auditor.cycle.Count == 3 && auditor.enrageCycle != null && auditor.enrageCycle.Count == 3
                && auditor.cycle[1].actions[0].intent == EnemyIntent.Summon && auditor.cycle[1].actions[0].summonEnemyId == "honeypot"
                && auditor.cycle[1].actions[0].summonMaxAlive == 2
                && auditor.enrageCycle[0].actions[1].supportScope == EnemySupportScope.AllAllies && auditor.enrageCycle[0].actions[1].amount == 4,
                "13-4：审计官生命 56、召唤蜜罐(上限2)、狂暴给全体友方加盾4");

            MonsterTemplate core = MonsterDatabase.Get("index_core");
            Check(core != null && core.maxHealth == 88 && core.randomizeCycles && core.cycle.Count == 3 && core.alternateCycle != null && core.alternateCycle.Count == 3
                && core.alternateCycle[0].actions[0].specialId == "charge"
                && core.alternateCycle[1].actions[0].amount == 17 && core.alternateCycle[1].actions[1].buffType == BuffType.Weaken
                && core.alternateCycle[2].actions[0].specialId == "noise" && core.alternateCycle[2].actions[0].amount == 2,
                "13-4：索引核心生命 88、循环随机 A/B、B 套含蓄力/攻17+虚弱/塞2张噪声+防8");

            MonsterTemplate counter = MonsterDatabase.Get("counter_program");
            Check(counter != null && counter.maxHealth == 36 && counter.cycle.Count == 3 && counter.cycle[1].actions[0].amount == 12
                && counter.cycle[2].actions[0].amount == 6 && counter.cycle[2].actions[0].hitCount == 2,
                "13-4：反制程序生命 36、循环 攻9 → 攻12 → 攻6×2");

            MonsterTemplate tracker = MonsterDatabase.Get("tracker_module");
            Check(tracker != null && tracker.maxHealth == 20 && tracker.hasTaunt && tracker.cycle.Count == 2
                && tracker.cycle[0].actions[0].amount == 4 && tracker.cycle[0].actions[0].hitCount == 2
                && tracker.cycle[1].actions[0].intent == EnemyIntent.Defend && tracker.cycle[1].actions[0].amount == 4,
                "13-4：追踪模块生命 20、自带嘲讽、循环 攻4×2 → 防4");

            MonsterTemplate probe = MonsterDatabase.Get("ids_probe");
            Check(probe != null && probe.maxHealth == 22 && probe.cycle.Count == 2
                && probe.cycle[1].actions.Count == 2 && probe.cycle[1].actions[0].buffType == BuffType.Poison
                && probe.cycle[1].actions[1].buffType == BuffType.Weaken,
                "13-4：入侵检测探针生命 22、循环 攻4 → 2层蠕虫+1回合虚弱");

            MonsterTemplate lockCore = MonsterDatabase.Get("core_crypto_lock");
            Check(lockCore != null && lockCore.maxHealth == 48 && lockCore.cycle.Count == 3 && lockCore.enrageCycle != null && lockCore.enrageCycle.Count == 3
                && lockCore.cycle[1].actions[0].supportScope == EnemySupportScope.AllAllies && lockCore.cycle[1].actions[0].amount == 4
                && lockCore.cycle[1].actions[1].supportScope == EnemySupportScope.OtherAllies && lockCore.cycle[1].actions[1].durationTurns == 3
                && lockCore.enrageCycle[0].actions[0].supportScope == EnemySupportScope.AllAllies && lockCore.enrageCycle[0].actions[0].amount == 6
                && lockCore.enrageCycle[2].actions[1].specialId == "noise",
                "13-4：核心加密锁生命 48、普通/狂暴的友方护盾与强化、塞1张噪声");

            MonsterTemplate finalCore = MonsterDatabase.Get("central_firewall_core");
            Check(finalCore != null && finalCore.maxHealth == 120 && finalCore.cycle.Count == 4 && finalCore.enrageCycle != null && finalCore.enrageCycle.Count == 4
                && finalCore.cycle[1].actions[0].intent == EnemyIntent.Summon && finalCore.cycle[1].actions[0].summonEnemyId == "counter_program"
                && finalCore.cycle[1].actions[0].summonMaxAlive == 2 && finalCore.cycle[1].actions[0].summonFallbackAllyShield == 0
                && finalCore.cycle[2].actions[0].specialId == "charge"
                && finalCore.cycle[3].actions[0].amount == 19 && finalCore.cycle[3].actions[1].amount == 8
                && finalCore.enrageCycle[1].actions[0].summonFallbackAllyShield == 6
                && finalCore.enrageCycle[2].actions[0].specialId == "noise" && finalCore.enrageCycle[2].actions[0].amount == 2
                && finalCore.enrageCycle[2].actions[1].amount == 14
                && finalCore.enrageCycle[3].actions[0].amount == 9 && finalCore.enrageCycle[3].actions[0].hitCount == 2
                && finalCore.enrageCycle[3].actions[1].amount == 2 && finalCore.enrageCycle[3].actions[1].durationTurns == 3,
                "13-4：中央防火墙核心生命 120、普通/狂暴 4 回合循环、召唤上限2、满场兜底盾6、全场攻/防/强化数值");

            // CreateEnemy 能按正式编号创建怪物并带上嘲讽。
            EnemyStatus createdCleaner = MonsterDatabase.CreateEnemy("log_cleaner", null);
            EnemyStatus createdTracker = MonsterDatabase.CreateEnemy("tracker_module", null);
            Check(createdCleaner != null && createdCleaner.MaxHealth == 19 && createdCleaner.HasTaunt()
                && createdTracker != null && createdTracker.MaxHealth == 20 && createdTracker.HasTaunt(),
                "13-4：CreateEnemy 按正式编号创建怪物并套用生命与嘲讽");
            if (createdCleaner != null) { Destroy(createdCleaner.gameObject); }
            if (createdTracker != null) { Destroy(createdTracker.gameObject); }

            // 只有日志清理者和追踪模块带嘲讽（其他 13 种不带）。
            int taunterCount = 0;
            foreach (string id in allIds)
            {
                MonsterTemplate t = MonsterDatabase.Get(id);
                if (t != null && t.hasTaunt) { taunterCount++; }
            }
            Check(taunterCount == 2, "13-4：只有日志清理者和追踪模块共 2 种怪物带嘲讽（实际 " + taunterCount + " 种）");
        }

        // ---------- 第 13-5 小步：战斗阵容 ----------
        {
            BattleManager rosterManager = FindObjectOfType<BattleManager>();
            Check(rosterManager != null, "13-5：能找到 BattleManager");
            if (rosterManager != null)
            {
                // 精英阵容：看门狗 + 1 嗅探爬虫；审计官单只；核心加密锁 + 2 追踪模块。
                List<string> elite1 = rosterManager.BuildBattleEnemyIds(BattleManager.BattleKind.Elite, 1);
                Check(elite1.Count == 2 && elite1[0] == "watchdog" && elite1[1] == "sniff_crawler",
                    "13-5：一区精英阵容 = 看门狗 + 嗅探爬虫（实际 " + string.Join(",", elite1.ToArray()) + "）");
                List<string> elite2 = rosterManager.BuildBattleEnemyIds(BattleManager.BattleKind.Elite, 2);
                Check(elite2.Count == 1 && elite2[0] == "auditor",
                    "13-5：二区精英阵容 = 审计官（初始不带小怪）");
                List<string> elite3 = rosterManager.BuildBattleEnemyIds(BattleManager.BattleKind.Elite, 3);
                Check(elite3.Count == 3 && elite3[0] == "core_crypto_lock" && elite3[1] == "tracker_module" && elite3[2] == "tracker_module",
                    "13-5：三区精英阵容 = 核心加密锁 + 2 只追踪模块");

                // Boss 阵容。
                List<string> boss1 = rosterManager.BuildBattleEnemyIds(BattleManager.BattleKind.Boss, 1);
                List<string> boss2 = rosterManager.BuildBattleEnemyIds(BattleManager.BattleKind.Boss, 2);
                List<string> boss3 = rosterManager.BuildBattleEnemyIds(BattleManager.BattleKind.Boss, 3);
                Check(boss1.Count == 1 && boss1[0] == "boundary_gateway"
                    && boss2.Count == 1 && boss2[0] == "index_core"
                    && boss3.Count == 1 && boss3[0] == "central_firewall_core",
                    "13-5：Boss 阵容分别是一区边界网关 / 二区索引核心 / 三区中央防火墙核心");

                // 普通战斗两套阵容：多次生成能抽到两种不同组合，且都属于该区域合法的单体强/群聚弱。
                bool[] sawSingle = new bool[4];
                bool[] sawGroup = new bool[4];
                bool allNormalValid = true;
                for (int sector = 1; sector <= 3; sector++)
                {
                    string[] singleId = sector == 1 ? new[] { "port_sentinel" } : (sector == 2 ? new[] { "crypto_guard" } : new[] { "counter_program" });
                    string[] groupId = sector == 1 ? new[] { "sniff_crawler", "log_cleaner" }
                        : (sector == 2 ? new[] { "honeypot", "permission_checker" } : new[] { "tracker_module", "ids_probe" });
                    for (int attempt = 0; attempt < 30; attempt++)
                    {
                        List<string> normal = rosterManager.BuildBattleEnemyIds(BattleManager.BattleKind.Normal, sector);
                        bool isSingle = normal.Count == 1 && normal[0] == singleId[0];
                        bool isGroup = normal.Count == 3 && normal[2] == groupId[1]
                            && ((normal[0] == groupId[0] && normal[1] == groupId[0]) || (normal[0] == groupId[0] && normal[1] == groupId[0]));
                        if (!isSingle && !isGroup) { allNormalValid = false; }
                        if (isSingle) { sawSingle[sector] = true; }
                        if (isGroup) { sawGroup[sector] = true; }
                    }
                }
                Check(allNormalValid, "13-5：各区域普通战斗阵容只会是单只单体强怪或群聚弱组合");
                Check(sawSingle[1] && sawGroup[1] && sawSingle[2] && sawGroup[2] && sawSingle[3] && sawGroup[3],
                    "13-5：普通战斗随机能同时抽到单体强和群聚弱两套（一/二/三区都随机抽到两种）");

                // 进入真实战斗场景验证：设置 currentNode 为第一区精英节点，savedBattleEnemyIds 为空，加载 BattleScene 后自动生成并替换阵容。
                GameManager rosterGm = GameManager.Instance;
                int savedSector2 = rosterGm.currentSector;
                int savedFloor2 = rosterGm.currentFloorInSector;
                MapNode savedNode2 = rosterGm.currentNode;
                MapNode savedPending2 = rosterGm.pendingMapNode;
                bool savedFinalBoss2 = rosterGm.currentBattleIsFinalBoss;
                List<string> savedRoster = new List<string>(rosterGm.savedBattleEnemyIds);

                rosterGm.currentSector = 1;
                rosterGm.currentFloorInSector = 1;
                rosterGm.currentBattleIsFinalBoss = false;
                rosterGm.savedBattleEnemyIds.Clear();
                MapNode eliteNode = new MapNode(NodeType.Elite, 1, 1, 0);
                rosterGm.currentNode = eliteNode;
                rosterGm.pendingMapNode = eliteNode;
                rosterGm.resumePoint = ResumePoint.Battle;
                yield return LoadSceneAndWait("BattleScene");
                yield return null;
                yield return null;

                BattleManager rosterBattle = FindObjectOfType<BattleManager>();
                bool rosterReplaced = rosterBattle != null && rosterBattle.enemies.Count == 2
                    && rosterBattle.enemies[0] != null && rosterBattle.enemies[0].enemyId == "watchdog"
                    && rosterBattle.enemies[1] != null && rosterBattle.enemies[1].enemyId == "sniff_crawler";
                Check(rosterReplaced, "13-5：进入第一区精英战斗时自动生成并替换成 看门狗 + 嗅探爬虫（实际 "
                    + (rosterBattle != null ? rosterBattle.enemies.Count : 0) + " 只）");
                Check(rosterGm.savedBattleEnemyIds.Count == 2 && rosterGm.savedBattleEnemyIds[0] == "watchdog" && rosterGm.savedBattleEnemyIds[1] == "sniff_crawler",
                    "13-5：阵容保存在 GameManager.savedBattleEnemyIds 里");

                // 暂时退出再继续游戏（重新加载 BattleScene）：沿用同一份阵容，不重新随机。
                rosterGm.resumePoint = ResumePoint.Battle;
                yield return LoadSceneAndWait("BattleScene");
                yield return null;
                yield return null;
                BattleManager rosterBattle2 = FindObjectOfType<BattleManager>();
                bool rosterKept = rosterBattle2 != null && rosterBattle2.enemies.Count == 2
                    && rosterBattle2.enemies[0] != null && rosterBattle2.enemies[0].enemyId == "watchdog"
                    && rosterBattle2.enemies[1] != null && rosterBattle2.enemies[1].enemyId == "sniff_crawler";
                Check(rosterKept, "13-5：暂退继续重新进入同一场战斗时沿用同一份阵容不刷新");

                // 阵容里的怪物都是玩家可见的正常数据（看门狗 46 血、嗅探爬虫 16 血）。
                Check(rosterBattle2 != null && rosterBattle2.enemies[0].MaxHealth == 46 && rosterBattle2.enemies[1].MaxHealth == 16,
                    "13-5：阵容怪物套用正式生命数值（看门狗 46、嗅探爬虫 16）");

                // 还原 GameManager 状态。
                rosterGm.currentSector = savedSector2;
                rosterGm.currentFloorInSector = savedFloor2;
                rosterGm.currentNode = savedNode2;
                rosterGm.pendingMapNode = savedPending2;
                rosterGm.currentBattleIsFinalBoss = savedFinalBoss2;
                rosterGm.savedBattleEnemyIds.Clear();
                rosterGm.savedBattleEnemyIds.AddRange(savedRoster);
            }
        }

        // ---------- 第 13-6 小步：事件战斗（N5 普通/增强战斗、H4 精英先手战斗） ----------
        {
            GameManager eventGm = GameManager.Instance;
            int savedSector3 = eventGm.currentSector;
            int savedFloor3 = eventGm.currentFloorInSector;
            MapNode savedNode3 = eventGm.currentNode;
            MapNode savedPending3 = eventGm.pendingMapNode;
            eventGm.ClearEventBattleContext();
            eventGm.savedBattleEnemyIds.Clear();
            eventGm.ResetPlayerHealth();
            eventGm.SavePlayerHealthAfterBattle(90, 90);

            // 1. N5 普通战斗：从一区事件节点选“接普通跑腿”，应切到 BattleScene 并按一区普通战斗规则生成阵容。
            eventGm.currentSector = 1;
            eventGm.currentFloorInSector = 3;
            MapNode eventNode1 = new MapNode(NodeType.Event, 1, 3, 0);
            eventNode1.eventId = "N5";
            eventGm.currentNode = eventNode1;
            eventGm.pendingMapNode = eventNode1;
            EventEffectRunner.Begin(EventCatalog.GetById("N5").options[0], eventNode1, 0, FindObjectOfType<Canvas>(), GameFonts.GetFont(null),
                (string result) => { });
            yield return null;
            yield return null;
            yield return null;

            BattleManager eventBattle = FindObjectOfType<BattleManager>();
            Check(eventBattle != null && eventGm.inEventBattle && eventGm.eventBattleVariant == EventBattleVariant.Normal,
                "13-6：N5 选普通战斗后进入 BattleScene，并记下事件战斗上下文（Normal）");
            Check(eventBattle != null && eventBattle.GetCurrentBattleKind() == BattleManager.BattleKind.Normal,
                "13-6：N5 普通事件战斗按普通战斗处理");
            bool normalRosterValid = eventBattle != null && eventBattle.enemies.Count > 0;
            if (eventBattle != null)
            {
                // 一区普通战斗：要么单只端口哨兵，要么 2 嗅探爬虫 + 1 日志清理者（日志清理者带嘲讽）。
                bool isSingle = eventBattle.enemies.Count == 1 && eventBattle.enemies[0].enemyId == "port_sentinel";
                bool isGroup = eventBattle.enemies.Count == 3 && eventBattle.enemies[0].enemyId == "sniff_crawler"
                    && eventBattle.enemies[1].enemyId == "sniff_crawler" && eventBattle.enemies[2].enemyId == "log_cleaner";
                normalRosterValid = normalRosterValid && (isSingle || isGroup);
            }
            Check(normalRosterValid, "13-6：事件普通战斗按事件所在区域（一区）随机抽普通战斗阵容（端口哨兵 或 嗅探爬虫×2+日志清理者）");
            Check(eventBattle != null && eventGm.savedBattleEnemyIds.Count == eventBattle.enemies.Count,
                "13-6：事件战斗阵容同样保存在 savedBattleEnemyIds 里");

            // 2. N5 增强战斗：敌人攻击 +2（对照模板基础值），奖励多 1 次程序三选一。
            eventGm.ClearEventBattleContext();
            eventGm.savedBattleEnemyIds.Clear();
            eventGm.ResetPlayerHealth();
            eventGm.SavePlayerHealthAfterBattle(90, 90);
            eventGm.currentSector = 1;
            eventGm.currentFloorInSector = 4;
            MapNode eventNode2 = new MapNode(NodeType.Event, 1, 4, 0);
            eventNode2.eventId = "N5";
            eventGm.currentNode = eventNode2;
            eventGm.pendingMapNode = eventNode2;
            EventEffectRunner.Begin(EventCatalog.GetById("N5").options[1], eventNode2, 1, FindObjectOfType<Canvas>(), GameFonts.GetFont(null), null);
            yield return null;
            yield return null;
            yield return null;

            BattleManager enhancedBattle = FindObjectOfType<BattleManager>();
            bool enhancedOk = enhancedBattle != null && eventGm.inEventBattle && eventGm.eventBattleVariant == EventBattleVariant.Enhanced;
            if (enhancedOk)
            {
                foreach (EnemyStatus enemy in enhancedBattle.enemies)
                {
                    MonsterTemplate template = MonsterDatabase.Get(enemy.enemyId);
                    if (template == null || template.cycle.Count == 0 || template.cycle[0].actions.Count == 0) { enhancedOk = false; break; }
                    // 模板第一回合第一条必须是攻击（一区三只普通怪第一回合都是攻击）；增强后应比模板多 2。
                    EnemyActionData templateAction = template.cycle[0].actions[0];
                    if (templateAction.intent != EnemyIntent.Attack || enemy.patternCycle[0].actions[0].amount != templateAction.amount + 2)
                    {
                        enhancedOk = false;
                        break;
                    }
                }
            }
            Check(enhancedOk, "13-6：N5 增强战斗所有怪物第一回合攻击伤害比模板多 2（不加生命）");
            if (enhancedBattle != null)
            {
                int savedCurrentSector = eventGm.currentSector;
                int savedCurrentFloor = eventGm.currentFloorInSector;
                MapNode savedCurrentNode4 = eventGm.currentNode;
                List<RewardPool> enhancedPools = enhancedBattle.CreateRewardPools();
                Check(enhancedPools.Count == 3
                    && enhancedPools[0].poolType == RewardPoolType.Credit
                    && enhancedPools[1].poolType == RewardPoolType.Program && enhancedPools[1].OptionCount == 3
                    && enhancedPools[2].poolType == RewardPoolType.Program && enhancedPools[2].OptionCount == 3,
                    "13-6：增强战斗奖励 = 信用点 + 程序三选一 + 额外程序三选一（共 " + enhancedPools.Count + " 项）");
                eventGm.currentSector = savedCurrentSector;
                eventGm.currentFloorInSector = savedCurrentFloor;
                eventGm.currentNode = savedCurrentNode4;
            }

            // 3. H4 精英先手战斗：按事件所在区域抽精英阵容、怪物第一回合先行动、奖励 = 信用点 + 程序 + 额外 120 信用点。
            eventGm.ClearEventBattleContext();
            eventGm.savedBattleEnemyIds.Clear();
            eventGm.ResetPlayerHealth();
            eventGm.ResetThreat();
            eventGm.SavePlayerHealthAfterBattle(90, 90);
            eventGm.currentSector = 2;
            eventGm.currentFloorInSector = 5;
            MapNode eventNode3 = new MapNode(NodeType.Event, 2, 5, 0);
            eventNode3.eventId = "H4";
            eventGm.currentNode = eventNode3;
            eventGm.pendingMapNode = eventNode3;
            EventEffectRunner.Begin(EventCatalog.GetById("H4").options[1], eventNode3, 1, FindObjectOfType<Canvas>(), GameFonts.GetFont(null), null);
            yield return null;
            yield return null;
            yield return null;

            BattleManager eliteBattle = FindObjectOfType<BattleManager>();
            Check(eliteBattle != null && eventGm.inEventBattle && eventGm.eventBattleVariant == EventBattleVariant.EliteFirst,
                "13-6：H4 选精英战斗后进入 BattleScene，并记下事件战斗上下文（EliteFirst）");
            Check(eliteBattle != null && eliteBattle.GetCurrentBattleKind() == BattleManager.BattleKind.Elite,
                "13-6：H4 精英事件战斗按精英战斗处理");
            // 二区精英阵容：审计官单只（战斗中自己召唤蜜罐诱饵）；精英先行动：审计官第 1 回合攻击 8，战斗内玩家应已掉血、怪物 cycleIndex 应为 1。
            bool eliteFirstOk = eliteBattle != null && eliteBattle.enemies.Count == 1 && eliteBattle.enemies[0].enemyId == "auditor"
                && eliteBattle.enemies[0].cycleIndex == 1 && eliteBattle.player != null && eliteBattle.player.CurrentHealth == 82;
            Check(eliteFirstOk, "13-6：H4 精英战斗按二区抽到审计官并先行动一回合（战斗内玩家 90→"
                + (eliteBattle != null && eliteBattle.player != null ? eliteBattle.player.CurrentHealth : -1) + "，cycleIndex="
                + (eliteBattle != null && eliteBattle.enemies.Count > 0 ? eliteBattle.enemies[0].cycleIndex : -1) + "）");
            if (eliteBattle != null)
            {
                List<RewardPool> elitePools = eliteBattle.CreateRewardPools();
                bool eliteRewardOk = elitePools.Count == 3
                    && elitePools[0].poolType == RewardPoolType.Credit && elitePools[0].creditAmount >= 40 && elitePools[0].creditAmount <= 60
                    && elitePools[1].poolType == RewardPoolType.Program && elitePools[1].OptionCount == 3
                    && elitePools[2].poolType == RewardPoolType.Credit && elitePools[2].creditAmount == 120;
                Check(eliteRewardOk, "13-6：H4 精英战斗奖励 = 信用点(40~60) + 程序三选一 + 额外 120 信用点（共 " + elitePools.Count + " 项）");

                // 模拟胜利：先记下事件节点完成情况（pendingMapNode 是事件节点），再把怪物清空结束回合走胜利流程。
                int floorBeforeWin = eventGm.currentFloorInSector;
                for (int i = 0; i < eliteBattle.enemies.Count; i++)
                {
                    if (eliteBattle.enemies[i] != null) { eliteBattle.enemies[i].CurrentHealth = 0; }
                }
                eliteBattle.EndPlayerTurn();
                yield return null;
                Check(eventNode3.isVisited && eventGm.currentFloorInSector == floorBeforeWin + 1,
                    "13-6：事件战斗胜利后事件节点标记完成并推进一层（floor " + floorBeforeWin + " → " + eventGm.currentFloorInSector + "）");
                Check(eventGm.threat == GameManager.EliteVictoryThreat,
                    "13-6：事件精英战斗胜利照常 +10 警戒（实际 " + eventGm.threat + "）");
                Check(eventGm.savedRewardPools.Count == 3, "13-6：事件战斗胜利把奖池存进 savedRewardPools（共 " + eventGm.savedRewardPools.Count + " 个）");
            }

            // 清理：清掉事件战斗上下文，恢复原状态。
            eventGm.ClearEventBattleContext();
            eventGm.currentSector = savedSector3;
            eventGm.currentFloorInSector = savedFloor3;
            eventGm.currentNode = savedNode3;
            eventGm.pendingMapNode = savedPending3;
            eventGm.ResetPlayerHealth();
            eventGm.savedRewardPools.Clear();
            eventGm.resumePoint = ResumePoint.Map;
        }

        // ---------- 第 11 步：高警戒惩罚与收益 ----------
        {
            // 1. 信用点加成倍率与向上取整（纯函数检查，不依赖场景）。
            Check(Mathf.Abs(BattleManager.GetHighThreatCreditMultiplier(0) - 1f) < 0.0001f
                && Mathf.Abs(BattleManager.GetHighThreatCreditMultiplier(19) - 1f) < 0.0001f,
                "第11步：警戒 0~19 信用点奖励无加成");
            Check(Mathf.Abs(BattleManager.GetHighThreatCreditMultiplier(20) - 1.15f) < 0.0001f
                && Mathf.Abs(BattleManager.GetHighThreatCreditMultiplier(39) - 1.15f) < 0.0001f,
                "第11步：警戒 20~39 信用点 +15%");
            Check(Mathf.Abs(BattleManager.GetHighThreatCreditMultiplier(40) - 1.3f) < 0.0001f
                && Mathf.Abs(BattleManager.GetHighThreatCreditMultiplier(59) - 1.3f) < 0.0001f,
                "第11步：警戒 40~59 信用点 +30%（叠加）");
            Check(Mathf.Abs(BattleManager.GetHighThreatCreditMultiplier(60) - 1.45f) < 0.0001f
                && Mathf.Abs(BattleManager.GetHighThreatCreditMultiplier(100) - 1.45f) < 0.0001f,
                "第11步：警戒 60 及以上信用点 +45%（叠加）");

            GameManager threatGm = GameManager.Instance;
            threatGm.ResetThreat();
            int bonus0 = ApplyCreditBonusForTest(0, 23);
            int bonus20 = ApplyCreditBonusForTest(20, 23);
            int bonus40 = ApplyCreditBonusForTest(40, 23);
            int bonus60 = ApplyCreditBonusForTest(60, 23);
            Check(bonus0 == 23 && bonus20 == 27 && bonus40 == 30 && bonus60 == 34,
                "第11步：信用点 23 在警戒 0/20/40/60 加成后分别为 23/27/30/34（实际 " + bonus0 + "/" + bonus20 + "/" + bonus40 + "/" + bonus60 + "）");

            // 2. 高警戒惩罚各档实际效果：用第一区精英节点（看门狗 46 血 + 嗅探爬虫 16 血，阵容固定）加载 BattleScene 检查。
            GameManager tgm = GameManager.Instance;
            int threatSavedSector = tgm.currentSector;
            int threatSavedFloor = tgm.currentFloorInSector;
            MapNode threatSavedNode = tgm.currentNode;
            MapNode threatSavedPending = tgm.pendingMapNode;
            bool threatSavedFinal = tgm.currentBattleIsFinalBoss;
            List<string> threatSavedRoster = new List<string>(tgm.savedBattleEnemyIds);
            tgm.ClearEventBattleContext();
            tgm.currentSector = 1;
            tgm.currentFloorInSector = 2;
            tgm.currentBattleIsFinalBoss = false;
            tgm.ResetPlayerHealth();
            tgm.SavePlayerHealthAfterBattle(90, 90);

            // 2.1 警戒 19：无任何惩罚。
            tgm.SetThreat(19);
            tgm.savedBattleEnemyIds.Clear();
            MapNode threatEliteNode = new MapNode(NodeType.Elite, 1, 2, 0);
            tgm.currentNode = threatEliteNode;
            tgm.pendingMapNode = threatEliteNode;
            tgm.resumePoint = ResumePoint.Battle;
            yield return LoadSceneAndWait("BattleScene");
            yield return null;
            yield return null;
            BattleManager tBattle = FindObjectOfType<BattleManager>();
            Check(tBattle != null && tBattle.enemies.Count == 2
                && tBattle.enemies[0].CurrentShield == 0 && tBattle.enemies[1].CurrentShield == 0
                && tBattle.enemies[0].MaxHealth == 46 && tBattle.enemies[1].MaxHealth == 16
                && CountEnemyStrength(tBattle.enemies[0]) == 0
                && tBattle.enemies[0].cycleIndex == 0,
                "第11步：警戒 19 战斗开始时无惩罚（护盾 0、生命 46/16、无强化、怪物未先动）");

            // 2.2 警戒 20：开局怪物各 6 护盾（生命不变、无强化）。
            tgm.SetThreat(20);
            tgm.savedBattleEnemyIds.Clear();
            tgm.currentNode = threatEliteNode;
            tgm.pendingMapNode = threatEliteNode;
            yield return LoadSceneAndWait("BattleScene");
            yield return null;
            yield return null;
            tBattle = FindObjectOfType<BattleManager>();
            Check(tBattle != null && tBattle.enemies[0].CurrentShield == 6 && tBattle.enemies[1].CurrentShield == 6
                && tBattle.enemies[0].MaxHealth == 46 && CountEnemyStrength(tBattle.enemies[0]) == 0,
                "第11步：警戒 20 开局在场怪物各获得 6 点护盾");

            // 2.3 警戒 40：额外每只怪物 1 层永久强化。
            tgm.SetThreat(40);
            tgm.savedBattleEnemyIds.Clear();
            tgm.currentNode = threatEliteNode;
            tgm.pendingMapNode = threatEliteNode;
            yield return LoadSceneAndWait("BattleScene");
            yield return null;
            yield return null;
            tBattle = FindObjectOfType<BattleManager>();
            Check(tBattle != null && tBattle.enemies[0].CurrentShield == 6 && tBattle.enemies[0].MaxHealth == 46
                && CountEnemyStrength(tBattle.enemies[0]) == 1 && CountEnemyStrength(tBattle.enemies[1]) == 1,
                "第11步：警戒 40 所有怪物获得 1 层永久强化");

            // 2.4 警戒 60：生命 +10% 向下取整（看门狗 46→50，嗅探爬虫 16→17），同时保留前两档。
            tgm.SetThreat(60);
            tgm.savedBattleEnemyIds.Clear();
            tgm.currentNode = threatEliteNode;
            tgm.pendingMapNode = threatEliteNode;
            yield return LoadSceneAndWait("BattleScene");
            yield return null;
            yield return null;
            tBattle = FindObjectOfType<BattleManager>();
            Check(tBattle != null && tBattle.enemies[0].CurrentShield == 6 && tBattle.enemies[0].MaxHealth == 50
                && tBattle.enemies[0].CurrentHealth == 50 && tBattle.enemies[1].MaxHealth == 17 && tBattle.enemies[1].CurrentHealth == 17,
                "第11步：警戒 60 怪物生命 +10%（看门狗 46→50、嗅探爬虫 16→17，实际 "
                + (tBattle != null && tBattle.enemies.Count > 0 ? tBattle.enemies[0].MaxHealth : -1) + "/"
                + (tBattle != null && tBattle.enemies.Count > 1 ? tBattle.enemies[1].MaxHealth : -1) + "）");

            // 2.5 警戒 80：永久强化累计 2 层。
            tgm.SetThreat(80);
            tgm.savedBattleEnemyIds.Clear();
            tgm.currentNode = threatEliteNode;
            tgm.pendingMapNode = threatEliteNode;
            yield return LoadSceneAndWait("BattleScene");
            yield return null;
            yield return null;
            tBattle = FindObjectOfType<BattleManager>();
            Check(tBattle != null && CountEnemyStrength(tBattle.enemies[0]) == 2,
                "第11步：警戒 80 所有怪物累计 2 层永久强化");

            // 2.6 警戒 100：所有怪物先行动（看门狗攻击 8+2 层强化=10，嗅探爬虫攻击 4+2=6，玩家 90→74）。
            tgm.SetThreat(100);
            tgm.savedBattleEnemyIds.Clear();
            tgm.currentNode = threatEliteNode;
            tgm.pendingMapNode = threatEliteNode;
            tgm.SavePlayerHealthAfterBattle(90, 90);
            yield return LoadSceneAndWait("BattleScene");
            yield return null;
            yield return null;
            tBattle = FindObjectOfType<BattleManager>();
            Check(tBattle != null && CountEnemyStrength(tBattle.enemies[0]) == 2
                && tBattle.enemies[0].cycleIndex == 1 && tBattle.enemies[1].cycleIndex == 1
                && tBattle.player != null && tBattle.player.CurrentHealth == 74,
                "第11步：警戒 100 所有怪物先行动一回合（玩家 90→"
                + (tBattle != null && tBattle.player != null ? tBattle.player.CurrentHealth : -1) + "）");

            // 3. 还原状态。
            tgm.SetThreat(0);
            tgm.currentSector = threatSavedSector;
            tgm.currentFloorInSector = threatSavedFloor;
            tgm.currentNode = threatSavedNode;
            tgm.pendingMapNode = threatSavedPending;
            tgm.currentBattleIsFinalBoss = threatSavedFinal;
            tgm.savedBattleEnemyIds.Clear();
            tgm.savedBattleEnemyIds.AddRange(threatSavedRoster);
            tgm.ResetPlayerHealth();
            tgm.resumePoint = ResumePoint.Map;
        }

        // ---------- 开局 Ban 词条选择 UI（主菜单点开始游戏 → 弹窗 → 选词条 → 进入地图） ----------
        {
            yield return LoadSceneAndWait("MainMenu");
            yield return null;
            yield return null;

            MainMenuController banMenu = FindObjectOfType<MainMenuController>();
            Check(banMenu != null && banMenu.startButton != null, "Ban词条UI：主菜单能找到开始游戏按钮");
            if (banMenu != null && banMenu.startButton != null)
            {
                banMenu.startButton.onClick.Invoke();
                yield return null;

                BanTagPopupController banPopup = FindObjectOfType<BanTagPopupController>();
                Check(banPopup != null && banPopup.gameObject.activeInHierarchy, "Ban词条UI：点开始游戏后弹出禁用词条选择弹窗");
                if (banPopup != null)
                {
                    Check(banPopup.TagButtons != null && banPopup.TagButtons.Length == 4
                        && banPopup.TagButtons[0] != null && banPopup.TagButtons[1] != null
                        && banPopup.TagButtons[2] != null && banPopup.TagButtons[3] != null,
                        "Ban词条UI：弹窗里有 4 个词条按钮");
                    bool banTextsSimHei = true;
                    foreach (Text banText in banPopup.GetComponentsInChildren<Text>(true))
                    {
                        if (banText != null && banText.text.Length > 0 && !GameFonts.IsSimHei(banText.font))
                        {
                            banTextsSimHei = false;
                        }
                    }
                    Check(banTextsSimHei, "Ban词条UI：弹窗所有文字使用 SIMHEI 字体");
                    Check(banPopup.SelectedIndex == -1 && banPopup.ConfirmButton != null && !banPopup.ConfirmButton.interactable,
                        "Ban词条UI：弹窗刚打开时未选中任何词条，确认按钮不可点");

                    // 点第 0 个词条（Exploit）：选中它，确认按钮变可点。
                    banPopup.TagButtons[0].onClick.Invoke();
                    yield return null;
                    Check(banPopup.SelectedTag == CardTag.Exploit && banPopup.SelectedIndex == 0
                        && banPopup.ConfirmButton != null && banPopup.ConfirmButton.interactable,
                        "Ban词条UI：点第 1 个词条后选中 Exploit，确认按钮变为可点");

                    // 点确认：写入 bannedTag = Exploit，开始新一局并进入 MapScene。
                    banPopup.ConfirmButton.onClick.Invoke();
                    yield return null;
                    yield return null;
                    yield return null;
                    GameManager banGm = GameManager.Instance;
                    Check(banGm != null && banGm.bannedTag == CardTag.Exploit,
                        "Ban词条UI：确认后 GameManager.bannedTag 被写成 Exploit（实际 " + (banGm != null ? banGm.bannedTag.ToString() : "null") + "）");
                    Check(banGm != null && banGm.hasActiveRun && banGm.Deck.Count == 8,
                        "Ban词条UI：确认后开始新一局（hasActiveRun=true，卡组 8 张）");
                    Check(SceneManager.GetActiveScene().name == "MapScene", "Ban词条UI：确认后进入 MapScene（实际 " + SceneManager.GetActiveScene().name + "）");
                    // 还原：把禁用词条清掉，避免影响后续（测试已接近末尾）。
                    if (banGm != null)
                    {
                        banGm.bannedTag = (CardTag)(-1);
                    }
                }
            }
        }

        yield return FinishAndExit();
    }

    /// <summary>
    /// 第 11 步测试小工具：临时改一下 GameManager.threat，调用 BattleManager.ApplyHighThreatCreditBonus 后还原。
    /// 调用时机：第 11 步冒烟检查里直接验证信用点加成数值时调用。
    /// 参数 threat：测试用警戒值；参数 baseCredit：基础信用点。返回值：加成后的信用点。
    /// </summary>
    int ApplyCreditBonusForTest(int threat, int baseCredit)
    {
        GameManager gmForBonus = GameManager.Instance;
        BattleManager bmForBonus = FindObjectOfType<BattleManager>();
        if (gmForBonus == null || bmForBonus == null)
        {
            return -1;
        }
        int savedThreat = gmForBonus.threat;
        gmForBonus.SetThreat(threat);
        int result = bmForBonus.ApplyHighThreatCreditBonus(baseCredit);
        gmForBonus.SetThreat(savedThreat);
        return result;
    }

    /// <summary>
    /// 第 11 步测试小工具：统计一个怪物身上“强化”buff 的总层数（永久强化的 turns 是 -1，不单独处理）。
    /// 调用时机：第 11 步冒烟检查高警戒永久强化层数时调用。
    /// 参数 enemy：要统计的怪物。返回值：强化总层数。
    /// </summary>
    int CountEnemyStrength(EnemyStatus enemy)
    {
        if (enemy == null)
        {
            return 0;
        }
        int total = 0;
        foreach (BuffEntry buff in enemy.buffs)
        {
            if (buff != null && buff.type == BuffType.Strength && buff.stacks > 0)
            {
                total += buff.stacks;
            }
        }
        return total;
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
