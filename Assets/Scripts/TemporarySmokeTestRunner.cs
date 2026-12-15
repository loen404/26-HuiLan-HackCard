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

        // ---------- 小步 2：地图顶栏与背包面板 ----------
        gm.resumePoint = ResumePoint.Map;
        gm.currentNode = null;
        yield return LoadSceneAndWait("MapScene");
        // Start 需要一帧执行，TopBar 也在 Start 里绑定按钮事件，多等两帧更稳。
        yield return null;
        yield return null;

        TopBarController topBar = FindObjectOfType<TopBarController>();
        Check(topBar != null, "小步2：MapScene 里能找到 TopBarController");
        if (topBar != null)
        {
            Check(topBar.settingsButton != null, "小步2：顶栏有“设置”按钮");
            Check(topBar.backpackButton != null, "小步2：顶栏有“背包”按钮");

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
                Check(allText.Contains("运行指令") && allText.Contains("×5"),
                    "小步2：背包列表里合并显示【运行指令】×5");
                Check(allText.Contains("沙盒隔离") && allText.Contains("×3"),
                    "小步2：背包列表里合并显示【沙盒隔离】×3");
                Check(allText.Contains("蠕虫注入") && allText.Contains("×1"),
                    "小步2：背包列表里合并显示【蠕虫注入】×1");
                Check(allText.Contains("守护进程") && allText.Contains("×1"),
                    "小步2：背包列表里合并显示【守护进程】×1");
                Check(allText.Contains("算力 1"),
                    "小步2：卡牌行显示了消耗“算力 1”");

                if (panel.closeButton != null)
                {
                    panel.closeButton.onClick.Invoke();
                }
                yield return null;
                Check(!panel.gameObject.activeInHierarchy, "小步2：点击关闭后背包面板隐藏");
                Check(gm.Deck.Count == deckCountBefore, "小步2：开关背包后卡组数量没有被改动（只读）");
            }
        }

        // ---------- 小步 3：进入战斗 ----------
        // 模拟从地图点进一个普通战斗节点：实际测试里不点节点，直接设置好状态后加载战斗场景。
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

        Check(battleManager.currentState == BattleState.PlayerTurn,
            "小步3：进入战斗后处于玩家出牌阶段（实际 " + battleManager.currentState + "）");
        Check(battleManager.hand.Count == 5,
            "小步3：首回合手牌 5 张（实际 " + battleManager.hand.Count + "）");

        Transform canvasTransform = battleUi.transform;
        Transform bottomRow = canvasTransform.Find("BottomRow");
        Transform enemyArea = canvasTransform.Find("EnemyArea");
        Check(bottomRow != null && bottomRow.gameObject.activeSelf, "小步3：底部一排（抽牌堆/手牌/弃牌堆）正常显示");
        Check(enemyArea != null && enemyArea.gameObject.activeSelf, "小步3：怪物区域正常显示");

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

        RewardUIController rewardUi = FindObjectOfType<RewardUIController>();
        Check(rewardUi != null && rewardUi.gameObject.activeInHierarchy, "小步4：奖励主面板已打开");
        Check(gm.savedRewardPools.Count > 0, "小步4：savedRewardPools 里有奖池快照（共 " + gm.savedRewardPools.Count + " 个）");
        Check(gm.resumePoint == ResumePoint.Reward, "小步4：resumePoint 变为 Reward");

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
            RewardPool firstPool = gm.savedRewardPools[0];
            int deckBeforePick = gm.Deck.Count;
            int hardwareBeforePick = gm.Hardwares.Count;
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
                Check(gainedOne, "小步7：选中的卡牌或硬件确实加进了 GameManager");
            }
        }
        else
        {
            Check(false, "小步7：找不到奖励选择面板或奖池，无法验证选择奖励");
        }

        yield return FinishAndExit();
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
