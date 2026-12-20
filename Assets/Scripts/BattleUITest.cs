using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

// 这个脚本负责战斗界面，挂在 BattleScene 的 Canvas 上。
// 它做的事情：显示玩家、怪物、召唤物和 buff 的数值；在屏幕底部搭出一排（待抽程序堆、活动程序、弃置程序堆，弃置程序堆上方是结束回合按钮）；
// 按活动程序生成出牌按钮（需要单体目标的卡先点卡再点怪物）；点开程序堆时弹出只读的小页面；把“结束回合”按钮转交给 BattleManager；
// 在屏幕中间搭出多怪物区域（每个怪物上方是意图图标，中间是头像，下方是血量和护盾，再下一行是 buff）；
// 战斗失败或打败第三区域大 Boss 时，显示整屏不透明的失败弹窗 / 通关弹窗，并禁用所有战斗按钮。
// 它不判断任何规则。能不能出牌、扣多少资源、怪物怎么行动，全部由 BattleManager 决定。
// 和哪些脚本配合：BattleManager（读取牌堆、手牌、怪物和召唤物列表，调用 TryPlayCard 和 EndPlayerTurn），
// PlayerStatus 和 EnemyStatus（数值与 buff），CardData（卡名和费用），SummonUnit（召唤物数据），BuffEntry（buff 数据），
// GameManager（返回主界面时调用 ResetRun 清空本局数据，以及读取 currentBattleIsFinalBoss 判断是否显示通关弹窗）。
// 底部一排、怪物区域和各种弹窗都由代码直接生成在 Canvas 下面，不挂在奖励面板（RewardMainPanel、RewardSelectionPanel）里，
// 所以奖励面板隐藏时它们依然可见。场景里只需要拖入 BattleManager、PlayerStatus、数值文字、结束回合按钮和字体。

/// <summary>
/// 战斗界面控制器。每帧读取战斗数据刷新文字和按钮，按钮点击后交给 BattleManager 处理。
/// 手牌按钮按手牌的位置生成，而不是按卡牌引用对应：同一种卡可能有好几张，按引用会分不清是哪一张。
/// </summary>
public class BattleUITest : MonoBehaviour
{
    [Header("战斗引用")]

    [Tooltip("场景里的战斗管理器。界面每帧读取它的数据，按钮点击也交给它处理。")]
    public BattleManager battleManager;

    [Tooltip("场景里挂着 PlayerStatus 的玩家物体。界面用它显示生命、护盾、算力、带宽。")]
    public PlayerStatus player;

    [Header("数值文字")]

    [Tooltip("左上角：玩家生命和护盾。")]
    public Text playerHealthText;

    [Tooltip("玩家当前算力和算力上限。")]
    public Text playerComputeText;

    [Tooltip("玩家当前带宽和带宽上限。")]
    public Text playerBandwidthText;

    [Tooltip("玩家身上的 buff 文字占位。现在玩家 buff 会按种类拆成多行、每一行单独悬停显示说明，这个文字只用来提供初始位置，创建完多行区域后会隐藏。")]
    public Text buffText;

    [Tooltip("旧的怪物文字。现在怪物区域改为每个怪物单独一块，这个字段只用于兼容旧场景引用，可以留空。")]
    public Text enemyHealthText;

    [Tooltip("右上角：召唤物列表。没有拖入时，界面会自动在右上角生成。")]
    public Text summonText;

    [Header("召唤物图标（可选，美术资源以后拖进来）")]

    [Tooltip("所有召唤物共用的图标图片。拖入后召唤物右上角小图标显示这张图；不拖则显示一个占位小方块加“召”字。")]
    public Sprite summonIconSprite;

    [Header("结束回合按钮")]

    [Tooltip("结束回合按钮。界面会把它移到底部右边、弃置程序堆的上方，所以它在场景里放哪里都可以。只有出牌阶段可以点。")]
    public Button endTurnButton;

    [Header("共享功能行")]

    [Tooltip("屏幕顶端的共享功能行（TopBar）。失败弹窗和通关弹窗显示时要把它整条隐藏；没有拖入时会在 Awake 里自动找一个。")]
    public TopBarController topBar;

    [Header("字体")]

    [Tooltip("拖入 SIMHEI 字体。运行时生成的按钮和弹窗文字都用它，不然中文会显示成方块。")]
    public Font chineseFont;

    [Header("意图图标（可选，以后导入美术用）")]
    [Tooltip("攻击意图·低档（总伤害 1~9）的图片。拖入后会用图片代替红色方块，不拖则显示红色方块加“攻”字和 1 个圆点。")]
    public Sprite attackIntentLowSprite;

    [Tooltip("攻击意图·中档（总伤害 10~19）的图片。拖入后会用图片代替深红色方块，不拖则显示深红色方块加“攻”字和 2 个圆点。")]
    public Sprite attackIntentMidSprite;

    [Tooltip("攻击意图·高档（总伤害 20 及以上）的图片。拖入后会用图片代替暗红色方块，不拖则显示暗红色方块加“攻”字和 3 个圆点。")]
    public Sprite attackIntentHighSprite;

    [Tooltip("防御意图·低档（总护盾 1~9）的图片。拖入后会用图片代替蓝色方块，不拖则显示蓝色方块加“防”字和 1 个圆点。")]
    public Sprite defendIntentLowSprite;

    [Tooltip("防御意图·高档（总护盾 10 及以上）的图片。拖入后会用图片代替深蓝色方块，不拖则显示深蓝色方块加“防”字和 2 个圆点。")]
    public Sprite defendIntentHighSprite;

    [Tooltip("强化意图·正面（怪物给自己加 buff）的图片。拖入后会用图片代替亮黄色方块，不拖则显示亮黄色方块加“强”字。")]
    public Sprite buffSelfIntentSprite;

    [Tooltip("强化意图·负面（怪物给玩家施加减益）的图片。拖入后会用图片代替暗黄色方块，不拖则显示暗黄色方块加“弱”字。")]
    public Sprite buffPlayerIntentSprite;

    [Tooltip("未知意图的图片。拖入后会用图片代替灰色方块，并且不再显示占位文字。不拖则显示灰色方块加“?”字。")]
    public Sprite unknownIntentSprite;

    [Header("结算弹窗背景")]

    [Tooltip("失败弹窗和通关弹窗共用的背景图。拖入后铺满整个弹窗，并在图片上盖一层半透明暗色保证文字看得清。不拖则使用纯深色背景。")]
    public Sprite resultPopupBackground;

    // 底部一排的尺寸，参考分辨率是 1920x1080。
    // 总宽 = 待抽程序堆 140 + 间距 20 + 手牌区 1560 + 间距 20 + 弃置列 140 = 1880，屏幕里放得下。
    const float PileButtonWidth = 140f;
    const float PileButtonHeight = 90f;
    const float BottomRowSpacing = 20f;
    const float BottomRowBottomMargin = 20f;
    // 底部一排高度要装得下 225 高的卡牌按钮（手牌区），上下留一点空余，取 240。
    const float BottomRowHeight = 240f;
    const float BottomRowWidth = PileButtonWidth * 2f + HandRowWidth + BottomRowSpacing * 2f;
    const float EndTurnButtonHeight = 50f;
    const float ColumnSpacing = 10f;

    // 手牌区域。规则上限是 10 张，每张按卡牌底板 512x768 的 2:3 竖版比例做成 150x225 占位按钮，
    // 间距 6：10 张总宽 10×150 + 9×6 = 1554，所以区域宽 1560，整排宽 140×2 + 1560 + 20×2 = 1880，1920 屏幕放得下。
    // 以后导入卡牌图片时，按钮保持这个 2:3 尺寸、把图片按比例铺上去即可，不用再改布局。
    // 卡牌按钮统一占位尺寸：按卡牌底板 512x768 的 2:3 比例缩放。
    // 战斗手牌 150x225；奖励三选一和选牌弹窗 250x375。以后导入卡牌图片时，按钮保持这个 2:3 尺寸即可套图。
    const float HandCardWidth = 150f;
    const float HandCardHeight = 225f;
    const float HandSpacing = 6f;
    const float HandRowWidth = 1560f;
    const float HandRowHeight = 230f;

    // 手牌悬停放大预览的尺寸（2:3，和卡牌底板比例一致）和离底部一排的距离。
    // 说明：平时手牌是 150x225 的小牌（只显示名字和费用），鼠标停在牌上时在这张牌上方弹出 300x450 的放大预览，
    // 显示名称、费用和实时计算的完整描述。预览不接收鼠标射线，所以不会阻挡点击或影响移出事件。
    const float HandPreviewWidth = 300f;
    const float HandPreviewHeight = 450f;
    const float HandPreviewGap = 12f;

    // 弹窗里文字的字号。
    const int PopupFontSize = 24;

    // 失败弹窗的标题、正文和按钮。标题和正文是玩家失败后看到的内容。
    const string DefeatTitleText = "-连接中断 · 入侵失败";
    const string DefeatBodyText = "防火墙的反制程序已锁定你的终端，本次数据链路被迫切断。别让一次宕机终止进程——清理缓存，重构你的程序与硬件，重新接入网络。下一次，Root 权限一定属于你。";
    const int DefeatTitleFontSize = 76;
    const int DefeatBodyFontSize = 34;
    const int DefeatButtonFontSize = 32;

    // 点“返回主界面”后要切换到的场景名字，必须和 Build Settings 里的场景名一致。
    const string MainMenuSceneName = "MainMenu";

    // 通关弹窗的标题、正文和按钮。只有第三区域大 Boss 被打败后才会显示。
    const string VictoryTitleText = "Root 权限已获取";
    const string VictoryBodyText = "三层数据扇区全部突破，核心矩阵已沦陷。\nRoot Access Granted.\n恭喜通关，感谢你在这场赛博入侵中的精彩构筑。";
    const int VictoryTitleFontSize = 84;
    const int VictoryBodyFontSize = 36;

    // 怪物区域的尺寸和位置，参考分辨率 1920x1080。
    // 整个区域放在屏幕中部偏上，三个怪物横着排；最多三个怪物，所以按 3 个算宽度。
    const float EnemyAreaWidth = 1200f;
    const float EnemyAreaHeight = 420f;
    const float EnemyAreaTopOffset = -190f; // 距离屏幕顶部的距离（锚点在顶部）。留出最上面 80px 给共享功能行（TopBar），再留 110px 原来的间距，避免怪物意图图标被顶栏挡住。
    const float EnemySlotWidth = 320f;
    const float EnemySlotSpacing = 60f;
    const float EnemyAvatarSize = 140f;
    const float EnemyIntentSize = 56f;
    const float EnemyIntentSpacing = 8f;
    const float EnemyInfoHeight = 34f;
    const int EnemyTextFontSize = 22;

    // 意图图标的颜色：攻击红、防御蓝、强化黄、未知灰。和场景里原来的占位方块颜色一致。
    // 同一种意图按数值档位分成浅/中/深三种或浅/深两种，只用来做占位；以后拖入 Sprite 图片后颜色不再参与显示。
    static readonly Color AttackIconColorLow = new Color(1f, 0.3f, 0.3f, 1f);
    static readonly Color AttackIconColorMid = new Color(0.95f, 0f, 0f, 1f);
    static readonly Color AttackIconColorHigh = new Color(0.62f, 0f, 0f, 1f);
    static readonly Color DefendIconColorLow = new Color(0.2f, 0.55f, 1f, 1f);
    static readonly Color DefendIconColorHigh = new Color(0f, 0.15f, 0.72f, 1f);
    static readonly Color BuffIconColor = new Color(1f, 0.9934969f, 0f, 1f);
    static readonly Color DebuffIconColor = new Color(0.85f, 0.55f, 0.1f, 1f);
    static readonly Color UnknownIconColor = new Color(0.5f, 0.5f, 0.5f, 1f);

    // 意图图标底部用来区分档位的小圆点尺寸和间距。规则要求不显示数字，用圆点个数（1/2/3 个）表示低/中/高档。
    const float IntentPipSize = 7f;
    const float IntentPipSpacing = 3f;
    const float IntentPipBottomMargin = 4f;

    // 怪物头像默认颜色。正式头像美术做好后替换这里。
    static readonly Color EnemyAvatarColor = new Color(0.85f, 0.25f, 0.25f, 1f);

    // 选中目标时，怪物头像的高亮色和普通色。高亮色用亮黄色，和界面其他颜色区分开。
    static readonly Color EnemyAvatarHighlightColor = new Color(1f, 0.85f, 0.3f, 1f);

    // 当前选中的单体目标。玩家点了需要选目标的卡后，再点一个怪物，这里记下它；再点同一张卡或点空白处会取消。
    EnemyStatus selectedTarget;

    // 正在等待选择单体目标的手牌下标。-1 表示没有在选目标。
    int pendingTargetHandIndex = -1;

    // 怪物区域的根物体。每个怪物一块，块里的物体每次显示时销毁重建（数量最多三个，重建开销很小）。
    RectTransform enemyArea;

    // 当前显示的手牌按钮。下标和 BattleManager.hand 的下标一一对应，点击时就靠这个下标找到对应的牌。
    readonly List<Button> handButtons = new List<Button>();

    // 手牌悬停放大预览的根物体（Image，2:3 竖版，默认隐藏）。鼠标停在某张手牌上时在它上方显示，
    // 显示程序名、费用和完整描述（伤害等数值按玩家强化层数实时计算）。整个预览都不接收鼠标射线。
    RectTransform handCardPreview;

    // 预览里的标题（程序名）、费用行、描述文字（改用 CardFaceBuilder 绘制卡面后这三个字段不再使用，保留声明避免旧引用报错）。
    Text handCardPreviewTitle;
    Text handCardPreviewCost;
    Text handCardPreviewDesc;

    // 悬停预览里当前已构建好的卡面（CardFaceBuilder 返回的根）和它对应的卡牌数据。
    RectTransform handCardPreviewFaceRoot;
    CardData handCardPreviewFaceCard;

    // 当前鼠标停在哪张手牌上（手牌下标），-1 表示没有悬停。
    int hoveredHandIndex = -1;

    // 上一次生成手牌按钮时手牌的样子（按牌实例记录）。手牌内容变了才重新生成，没变就不动，避免每帧销毁再创建。
    readonly List<CardInstance> lastBuiltHand = new List<CardInstance>();

    // 手牌区域的物体。手牌按钮都生成在它下面。
    RectTransform handRow;

    // 底部一整排（抽牌堆、手牌区、弃牌堆、结束回合）的根物体。
    // 为什么要把引用记下来：这些界面是运行时生成在 Canvas 最下面的，渲染层级会压住奖励面板，
    // 战斗胜利进入奖励界面时要整排藏起来，避免和奖励界面堆叠、还能误点抽牌堆/弃牌堆。
    RectTransform bottomRowRoot;

    // 是否已经因为战斗胜利而把战斗操作界面藏起来了。
    // 为什么需要这个标记：结算隐藏只需要做一次，避免每帧重复关闭弹窗、重复禁用按钮。
    bool combatUiHiddenForReward;

    // 右上角召唤物小图标区域的根物体。召唤物数量会变（最多 3 个），图标在 RefreshSummonIcons 里动态生成和回收。
    RectTransform summonIconArea;

    // 玩家 buff 多行列表的容器。位置和原来的 buffText 一样，里面每一行代表一种 buff，
    // 这样鼠标停在某一行的文字上时，可以只显示那一种 buff 的悬停说明（而不是把全部 buff 的说明堆在一起）。
    RectTransform playerBuffList;

    // 玩家 buff 每一行文字的缓存（按行复用，不每帧销毁重建）。下标 0 是第一行。
    readonly List<Text> playerBuffRows = new List<Text>();

    // 玩家 buff 每一行的高度（像素）。22 号字一行大约 30 像素，行距够用又不会太高。
    const float PlayerBuffRowHeight = 30f;

    // 玩家 buff 列表里每一行文字的宽度。和原来 buffText 一样宽，避免长文字被莫名截断。
    const float PlayerBuffRowWidth = 700f;

    // 怪物 buff 每一行的高度（像素）。怪物 buff 文字是 20 号字，行高 26 刚好放下一行。
    const float EnemyBuffRowHeight = 26f;

    // 抽牌堆和弃牌堆按钮上显示张数的文字。
    Text drawPileLabel;
    Text discardPileLabel;

    // 点开牌堆时显示的弹窗。平时隐藏。
    GameObject pilePopupRoot;
    Text pilePopupText;

    // 抽牌堆、弃牌堆和牌堆弹窗关闭按钮。战斗失败时要禁用它们，所以要把按钮引用记下来。
    Button drawPileButton;
    Button discardPileButton;
    Button pilePopupCloseButton;

    // 失败弹窗的根物体。整屏不透明的面板，战斗失败时显示，平时隐藏。
    // 它和战斗界面在同一个场景里，不单独做场景，切换场景不会卡。
    GameObject defeatPopupRoot;

    // 通关弹窗的根物体。和失败弹窗一样是整屏不透明的面板，只有打完第三区域大 Boss 时才显示。
    GameObject victoryPopupRoot;

    // 所有必需的引用都接好、界面都搭好之后才会变成 true。没接好时 Update 直接跳过，避免空引用报错。
    bool isReady;

    /// <summary>
    /// 场景加载后，Unity 自动调用一次。检查引用，补齐数值文字，搭出底部一排和弹窗，并给结束回合按钮绑定事件。
    /// 调用时机：BattleScene 加载时，早于所有脚本的 Start。
    /// 没有参数，也没有返回值。副作用：可能在 Canvas 下新增文字、按钮和弹窗，并把结束回合按钮移到底部。
    /// 为什么要先判空再继续：引用没接好时，后面的每一步都会报空引用，提前给出明确提示更容易找到原因。
    /// </summary>
    void Awake()
    {
        if (battleManager == null || player == null)
        {
            Debug.LogError("BattleUITest 还没接上 BattleManager 或玩家（PlayerStatus）。请在 Inspector 里拖入。");
            return;
        }

        if (chineseFont == null)
        {
            Debug.LogWarning("BattleUITest 没有拖入 SIMHEI 字体，界面中文可能显示成方块。");
        }

        // 共享功能行如果没在 Inspector 里拖进来，就在场景里自动找一个。
        // 为什么要有兜底：场景里放了 TopBar 预制体后，忘记拖引用也不会导致失败/通关时藏不掉功能行。
        if (topBar == null)
        {
            topBar = FindObjectOfType<TopBarController>();
        }

        // 第 14 步美术接入：先在最底层铺一张全屏战斗背景图（按战斗类型和区域选图），再搭其他界面。
        Canvas battleCanvas = GetComponent<Canvas>();
        if (battleCanvas == null)
        {
            battleCanvas = FindObjectOfType<Canvas>();
        }
        if (battleCanvas != null && battleManager != null)
        {
            GameBackgrounds.CreateFullScreenBackground(battleCanvas, battleManager.GetCurrentBattleBackgroundName(), 0);
        }

        // 顺序：先补齐数值文字，再统一换字体，然后搭底部一排（它会用到结束回合按钮），最后做弹窗。
        // 弹窗最后创建，层级在最上面，才能盖住其他界面。
        CreateMissingStatusTexts();
        ApplyChineseFontToTexts();
        SetupPlayerBuffHover();
        CreateSummonIconArea();
        BuildBottomRow();
        BindEndTurnButton();
        CreateEnemyArea();
        CreatePilePopup();
        CreateDefeatPopup();
        CreateVictoryPopup();
        CreateHandCardPreview();

        // 第 12-5-2 小步：把本界面的 Canvas 和字体交给 BattleManager，供它打开战斗内选牌弹窗时使用。
        if (battleManager != null)
        {
            if (battleManager.battleCanvas == null)
            {
                battleManager.battleCanvas = GetComponent<Canvas>();
            }
            if (battleManager.chineseFont == null)
            {
                battleManager.chineseFont = chineseFont;
            }
        }

        isReady = true;
    }

    /// <summary>
    /// 每帧调用一次。依次做：清掉已经死掉或选中的目标、检查是否要显示失败/通关弹窗、处理点空白取消选目标、
    /// 手牌变了就重新生成按钮，然后刷新数值、怪物区域、按钮能否点击。
    /// 调用时机：Unity 每帧自动调用。
    /// 为什么每帧刷新：界面只是数据的显示器，数值一变就要跟着变，不需要在每次变化的地方手动通知界面。
    /// </summary>
    void Update()
    {
        if (!isReady)
        {
            return;
        }

        // 战斗胜利后（普通战斗显示奖励面板、最终 Boss 显示通关弹窗）把战斗操作界面藏起来并禁用按钮。
        // 为什么必须在这里处理：战斗界面是运行时生成在 Canvas 最后面的，层级比场景里的奖励面板更高，
        // 如果不藏起来，奖励界面和战斗界面会同时显示，抽牌堆、弃牌堆、怪物头像这些按钮还能被点到。
        // 从奖励界面暂时退出再继续游戏时也是同样的状态（BattleManager 把 currentState 设为 BattleWin），
        // 所以这里统一处理，正常胜利和继续游戏恢复两条路都不会再堆叠或误点。
        if (battleManager.currentState == BattleState.BattleWin && !combatUiHiddenForReward)
        {
            HideCombatUiForReward();
        }

        if (selectedTarget != null && (!battleManager.enemies.Contains(selectedTarget) || selectedTarget.IsDead))
        {
            selectedTarget = null;
        }

        // 战斗失败时显示失败弹窗，并禁用所有战斗按钮。弹窗只显示一次，打开后这里不再重复调用。
        if (battleManager.currentState == BattleState.BattleLose && defeatPopupRoot != null && !defeatPopupRoot.activeSelf)
        {
            ShowDefeatPopup();
        }

        // 打完第三区域大 Boss 后显示通关弹窗。只有 currentBattleIsFinalBoss 为 true 才会显示。
        bool isFinalBossWin = battleManager.currentState == BattleState.BattleWin
            && GameManager.Instance != null
            && GameManager.Instance.currentBattleIsFinalBoss;
        if (isFinalBossWin && victoryPopupRoot != null && !victoryPopupRoot.activeSelf)
        {
            ShowVictoryPopup();
        }

        HandleCancelClick();
        RebuildHandIfChanged();
        RefreshStatusText();
        RefreshSummonIcons();
        // 第 13 步：怪物被打到半血以下时立刻切狂暴循环并刷新意图图标，不等下个回合。
        battleManager.SyncEnrageAndIntents();
        RefreshEnemyArea();
        RefreshHandButtons();
        RefreshHandCardPreview();
        RefreshPileLabels();
        RefreshEndTurnButton();
    }

    /// <summary>
    /// 如果 buff 文字和召唤物文字没有拖入，就在代码里生成一个。
    /// 调用时机：Awake 时调用一次，在换字体之前。
    /// 副作用：可能在 Canvas 下新增两段文字。
    /// 为什么 buff 放在带宽文字下面：规则要求 buff 紧接在左上角的数值下面，悬停说明以后再加。
    /// 为什么召唤物放右上角：规则要求召唤物在右上角，图标要小。
    /// </summary>
    void CreateMissingStatusTexts()
    {
        if (buffText == null && playerBandwidthText != null)
        {
            RectTransform bandwidthRect = playerBandwidthText.rectTransform;
            buffText = CreateFloatingText("BuffText", bandwidthRect.anchorMin, bandwidthRect.pivot,
                bandwidthRect.anchoredPosition + new Vector2(0f, -45f), new Vector2(600f, 80f), TextAnchor.UpperLeft);
        }

        if (summonText == null)
        {
            // 右上角的召唤物文字同样要往下避开顶部的共享功能行（80px 高），所以 y 从 -140 改成 -220。
            summonText = CreateFloatingText("SummonText", new Vector2(1f, 1f), new Vector2(1f, 1f),
                new Vector2(-40f, -220f), new Vector2(460f, 220f), TextAnchor.UpperRight);
        }
    }

    /// <summary>
    /// 把玩家的 buff 显示改成“每种 buff 单独一行”的列表，并给每一行准备独立的悬停触发器。
    /// 调用时机：Awake 里补齐数值文字、换完字体之后调用一次。
    /// 没有参数，也没有返回值。副作用：以 buffText 原来的位置为准生成 playerBuffList 容器并隐藏旧的 buffText；
    /// 具体每一行文字会在 RefreshPlayerBuffRows 里按当前 buff 动态生成/复用。
    /// 为什么不再用一整段文字：设计者反馈说明文字太多会溢出，而且希望鼠标停在哪个 buff 上就只显示哪个 buff 的说明，
    /// 所以必须一行一个 Text，每行才能各挂一个“只显示对应种类”的悬停触发器。
    /// </summary>
    void SetupPlayerBuffHover()
    {
        if (buffText == null)
        {
            return;
        }

        // 记下 buffText 原来的位置和锚点，新的多行容器放在同一个地方，视觉上不会跳。
        RectTransform sourceRect = buffText.rectTransform;
        playerBuffList = CreateEmptyRect("PlayerBuffList", transform, new Vector2(PlayerBuffRowWidth, PlayerBuffRowHeight * 4f));
        playerBuffList.anchorMin = sourceRect.anchorMin;
        playerBuffList.anchorMax = sourceRect.anchorMax;
        playerBuffList.pivot = sourceRect.pivot;
        playerBuffList.anchoredPosition = sourceRect.anchoredPosition;

        // 旧的整段 buff 文字不再显示，否则会和新的多行列表叠在一起。
        // 注意：这里只是隐藏，不销毁，保留对象避免场景里可能残留的引用突然变成空。
        buffText.raycastTarget = false;
        buffText.gameObject.SetActive(false);
    }

    /// <summary>
    /// 给所有已经在场景里的文字换上中文字体。没有拖入字体时什么都不做。
    /// 调用时机：Awake 时调用一次。
    /// 为什么要单独换：场景里的文字如果还用默认字体，中文会变成方块。
    /// </summary>
    void ApplyChineseFontToTexts()
    {
        SetFont(playerHealthText);
        SetFont(playerComputeText);
        SetFont(playerBandwidthText);
        SetFont(buffText);
        SetFont(enemyHealthText);
        SetFont(summonText);
    }

    /// <summary>
    /// 给一个文字换上项目统一的中文字体 SIMHEI。
    /// 调用时机：ApplyChineseFontToTexts 在 Awake 里给场景里已有的数值文字统一换字体时调用。
    /// 参数 textComponent：要换字体的文字组件。
    /// 为什么走 GetFontForText 而不是直接用 chineseFont：统一走 GameFonts 检查，确保即使 chineseFont 没拖或拖错字体也能拿到 SIMHEI。
    /// </summary>
    void SetFont(Text textComponent)
    {
        if (textComponent == null)
        {
            return;
        }

        textComponent.font = GetFontForText();
    }

    /// <summary>
    /// 在 Canvas 下搭出底部一排：左边抽牌堆，中间手牌区，右边一列（上面结束回合，下面弃牌堆）。
    /// 调用时机：Awake 时调用一次。
    /// 没有参数，也没有返回值。副作用：生成一排物体，把结束回合按钮移进右边那一列，并记下抽牌堆和弃牌堆的文字。
    /// 为什么不用场景里的容器：场景里的手牌容器挂在奖励面板下面，奖励面板平时隐藏，里面的按钮就一直看不见。
    /// 为什么结束回合按钮放在弃牌堆上方：规则要求它在弃牌堆的正上方，所以放在同一列里，由布局组自动排列。
    /// </summary>
    void BuildBottomRow()
    {
        RectTransform bottomRow = CreateEmptyRect("BottomRow", transform, new Vector2(BottomRowWidth, BottomRowHeight));
        // 记下这一整排的根物体，战斗胜利显示奖励界面时好把它整体藏起来。
        bottomRowRoot = bottomRow;
        bottomRow.anchorMin = new Vector2(0.5f, 0f);
        bottomRow.anchorMax = new Vector2(0.5f, 0f);
        bottomRow.pivot = new Vector2(0.5f, 0f);
        bottomRow.anchoredPosition = new Vector2(0f, BottomRowBottomMargin);
        AddRowLayout(bottomRow.gameObject, BottomRowSpacing);

        // 左边：抽牌堆按钮。点开可以看里面每种牌各有几张。
        // 玩家可见的名字按世界观命名规则统一叫“待抽程序堆”“弃置程序堆”（内部代码仍叫 drawPile / discardPile）。
        drawPileButton = CreateButton(bottomRow, "待抽程序堆", OnDrawPileClicked, PileButtonWidth, PileButtonHeight, out drawPileLabel);

        // 中间：手牌区域。手牌按钮都生成在这里面，按手牌顺序从左到右排开。
        handRow = CreateEmptyRect("HandRow", bottomRow, new Vector2(HandRowWidth, HandRowHeight));
        AddRowLayout(handRow.gameObject, HandSpacing);

        // 右边：一列。上面是结束回合按钮，下面是弃牌堆按钮。
        RectTransform discardColumn = CreateEmptyRect("DiscardColumn", bottomRow, new Vector2(PileButtonWidth, BottomRowHeight));
        VerticalLayoutGroup columnLayout = discardColumn.gameObject.AddComponent<VerticalLayoutGroup>();
        columnLayout.spacing = ColumnSpacing;
        columnLayout.childAlignment = TextAnchor.UpperCenter;
        columnLayout.childControlWidth = false;
        columnLayout.childControlHeight = false;
        columnLayout.childForceExpandWidth = false;
        columnLayout.childForceExpandHeight = false;

        if (endTurnButton != null)
        {
            RectTransform endRect = endTurnButton.GetComponent<RectTransform>();
            endTurnButton.transform.SetParent(discardColumn, false);
            endRect.anchorMin = new Vector2(0.5f, 0.5f);
            endRect.anchorMax = new Vector2(0.5f, 0.5f);
            endRect.pivot = new Vector2(0.5f, 0.5f);
            endRect.sizeDelta = new Vector2(PileButtonWidth, EndTurnButtonHeight);
        }

        discardPileButton = CreateButton(discardColumn, "弃置程序堆", OnDiscardPileClicked, PileButtonWidth, PileButtonHeight, out discardPileLabel);
    }

    /// <summary>
    /// 给一个物体加上横向布局组，让它的子物体从左到右排开。按钮的大小由代码指定，布局只负责排位置。
    /// 调用时机：搭底部一排时，给每一行调用一次。
    /// 参数 target：要加布局的物体。参数 spacing：子物体之间的间距，单位是像素。
    /// 为什么关掉自动控制宽高：如果布局组改了按钮大小，按钮就会乱掉。
    /// </summary>
    void AddRowLayout(GameObject target, float spacing)
    {
        HorizontalLayoutGroup layout = target.AddComponent<HorizontalLayoutGroup>();
        layout.spacing = spacing;
        layout.childAlignment = TextAnchor.MiddleCenter;
        layout.childControlWidth = false;
        layout.childControlHeight = false;
        layout.childForceExpandWidth = false;
        layout.childForceExpandHeight = false;
    }

    /// <summary>
    /// 生成一个只有尺寸、没有图形的空物体，用来当容器。
    /// 调用时机：搭底部一排时调用。
    /// 参数 objectName：物体名字。参数 parent：放在哪个物体下面。参数 size：宽和高。
    /// 返回值：新物体的 RectTransform。
    /// </summary>
    RectTransform CreateEmptyRect(string objectName, Transform parent, Vector2 size)
    {
        GameObject rectObject = new GameObject(objectName, typeof(RectTransform));
        rectObject.transform.SetParent(parent, false);

        RectTransform rect = rectObject.GetComponent<RectTransform>();
        rect.sizeDelta = size;
        return rect;
    }

    /// <summary>
    /// 结束回合按钮的文字和点击事件。文字用“结束回合”，点击交给 OnEndTurnClicked。
    /// 调用时机：Awake 时调用一次。
    /// 为什么在这里写文字：场景里的按钮文字是空的占位，没有这一步，玩家看不出它是干什么的。
    /// </summary>
    void BindEndTurnButton()
    {
        if (endTurnButton == null)
        {
            return;
        }

        endTurnButton.onClick.AddListener(OnEndTurnClicked);

        Text endTurnLabel = endTurnButton.GetComponentInChildren<Text>();
        if (endTurnLabel != null)
        {
            endTurnLabel.text = "结束回合";
            endTurnLabel.font = GetFontForText();
        }
    }

    /// <summary>
    /// 生成点开牌堆时弹出的只读小页面。平时隐藏，点牌堆按钮时打开，点关闭时隐藏。
    /// 调用时机：Awake 时调用一次。
    /// 副作用：在 Canvas 下新增一层半透明背景、一个面板、一段文字和一个关闭按钮。
    /// 为什么弹窗不能改牌：规则要求牌堆页面只读，玩家只能看，不能在这里出牌。
    /// </summary>
    void CreatePilePopup()
    {
        pilePopupRoot = CreateStretchedPanel("PilePopup", transform, new Color(0f, 0f, 0f, 0.7f));

        GameObject box = CreateCenteredPanel("PopupBox", pilePopupRoot.transform, new Color(0.12f, 0.14f, 0.2f, 1f), new Vector2(720f, 520f));

        pilePopupText = CreateText(box.transform, "", PopupFontSize, TextAnchor.UpperLeft);
        RectTransform textRect = pilePopupText.rectTransform;
        textRect.anchorMin = Vector2.zero;
        textRect.anchorMax = Vector2.one;
        textRect.offsetMin = new Vector2(30f, 100f);
        textRect.offsetMax = new Vector2(-30f, -30f);

        pilePopupCloseButton = CreateButton(box.transform, "关闭", OnPopupCloseClicked, 160f, 60f, out _);
        RectTransform closeRect = pilePopupCloseButton.GetComponent<RectTransform>();
        closeRect.anchorMin = new Vector2(0.5f, 0f);
        closeRect.anchorMax = new Vector2(0.5f, 0f);
        closeRect.pivot = new Vector2(0.5f, 0f);
        closeRect.anchoredPosition = new Vector2(0f, 20f);

        pilePopupRoot.SetActive(false);
    }

    /// <summary>
    /// 生成战斗失败时显示的整屏弹窗。默认隐藏，战斗失败时才由 ShowDefeatPopup 打开。
    /// 调用时机：Awake 时调用一次，在牌堆弹窗之后创建，保证层级在它上面。
    /// 副作用：在 Canvas 下新增一层不透明的深色背景、标题、正文和“返回主界面”按钮。
    /// 为什么整屏不透明而不是半透明：失败后这一局已经结束，玩家只能选择返回主界面，不透明的面板能挡住后面的战斗界面，
    /// 也能避免误点后面的按钮。而且失败界面做在同一个场景里，不用切场景，不会卡。
    /// </summary>
    void CreateDefeatPopup()
    {
        // 整屏不透明的深色面板。Image 默认会接收鼠标点击，所以它同时会挡住后面所有按钮的点击。
        defeatPopupRoot = CreateStretchedPanel("DefeatPopup", transform, new Color(0.03f, 0.04f, 0.07f, 1f));
        CreateResultPopupBackground(defeatPopupRoot);

        // 标题：大字，偏红，放在屏幕中间偏上。
        Text title = CreateText(defeatPopupRoot.transform, DefeatTitleText, DefeatTitleFontSize, TextAnchor.MiddleCenter);
        RectTransform titleRect = title.rectTransform;
        titleRect.anchorMin = new Vector2(0.5f, 0.5f);
        titleRect.anchorMax = new Vector2(0.5f, 0.5f);
        titleRect.pivot = new Vector2(0.5f, 0.5f);
        titleRect.sizeDelta = new Vector2(1700f, 140f);
        titleRect.anchoredPosition = new Vector2(0f, 190f);
        title.color = new Color(1f, 0.35f, 0.35f, 1f);

        // 正文：自动换行，居中，放在标题下面。
        Text body = CreateText(defeatPopupRoot.transform, DefeatBodyText, DefeatBodyFontSize, TextAnchor.UpperCenter);
        RectTransform bodyRect = body.rectTransform;
        bodyRect.anchorMin = new Vector2(0.5f, 0.5f);
        bodyRect.anchorMax = new Vector2(0.5f, 0.5f);
        bodyRect.pivot = new Vector2(0.5f, 0.5f);
        bodyRect.sizeDelta = new Vector2(1300f, 320f);
        bodyRect.anchoredPosition = new Vector2(0f, -50f);
        body.color = new Color(0.92f, 0.94f, 0.98f, 1f);

        // 返回主界面按钮：放在正文下面。
        Button backButton = CreateButton(defeatPopupRoot.transform, "返回主界面", OnReturnToMainMenuClicked, 340f, 90f, out Text backLabel);
        RectTransform backRect = backButton.GetComponent<RectTransform>();
        backRect.anchorMin = new Vector2(0.5f, 0.5f);
        backRect.anchorMax = new Vector2(0.5f, 0.5f);
        backRect.pivot = new Vector2(0.5f, 0.5f);
        backRect.anchoredPosition = new Vector2(0f, -340f);

        if (backLabel != null)
        {
            backLabel.fontSize = DefeatButtonFontSize;
        }

        defeatPopupRoot.SetActive(false);
    }

    /// <summary>
    /// 显示战斗失败弹窗，并禁用所有战斗按钮。
    /// 调用时机：每帧检查到 BattleManager 进入 BattleLose 状态后调用一次。
    /// 副作用：关掉牌堆弹窗、禁用战斗按钮、把失败弹窗放到 Canvas 最上层并显示。
    /// 为什么弹窗里的“返回主界面”按钮最后不受禁用影响：它在弹窗显示之后才启用，且不在 SetCombatButtonsInteractable 的范围内。
    /// 为什么失败后还要清空：失败后规矩上这局已经结束，返回主菜单再点开始游戏会重新拿到 10 张基础牌，不能带着上一局的卡组。
    /// </summary>
    void ShowDefeatPopup()
    {
        ClearTargetSelection();
        HideHandCardPreview();
        BuffTooltipController.Hide();
        SummonTooltipController.Hide();

        // 失败时如果牌堆弹窗还开着，先把它关掉，避免它盖在失败界面上。
        if (pilePopupRoot != null)
        {
            pilePopupRoot.SetActive(false);
        }
        // 第 12-5-2 小步：战斗内选牌弹窗也顺手关掉，否则会残留在新弹窗上。
        BattleCardChoicePopupController.Close();

        // 禁用所有战斗按钮，防止玩家在失败后还能点牌、点怪物、结束回合或看牌堆。
        SetCombatButtonsInteractable(false);

        // 规则要求失败弹窗显示时隐藏共享功能行，避免顶栏的“设置”“背包”挡住失败界面或还能被点到。
        if (topBar != null)
        {
            topBar.SetVisible(false);
        }

        // 放到 Canvas 最上层，确保盖住其他所有界面。
        defeatPopupRoot.transform.SetAsLastSibling();
        defeatPopupRoot.SetActive(true);

        Debug.Log("战斗失败，显示失败界面。");
    }

    /// <summary>
    /// 战斗胜利后隐藏整套战斗操作界面并禁用所有战斗按钮。
    /// 调用时机：Update 检测到 currentState == BattleState.BattleWin 且还没隐藏过时调用一次。
    /// 没有参数，也没有返回值。
    /// 副作用：清空选中目标、关闭牌堆弹窗、禁用所有战斗按钮，并把底部一排、怪物区域和左上角数值文字隐藏起来。
    /// 为什么要把运行时生成的界面藏起来：BattleUITest 在 Awake 里动态生成的底部一排和怪物区域都排在 Canvas 最后，
    /// 渲染时会盖在场景里原有的奖励面板上面，不隐藏就会出现两套界面堆叠、按钮还能点的问题。
    /// 为什么数值文字也隐藏：它们同样属于战斗界面，奖励界面弹出后没必要继续留在后面。
    /// 注意：这里只处理胜利，失败时仍然保留变灰的战斗按钮（由 ShowDefeatPopup 单独禁用），不改变失败界面的表现。
    /// </summary>
    void HideCombatUiForReward()
    {
        combatUiHiddenForReward = true;
        ClearTargetSelection();
        HideHandCardPreview();
        BuffTooltipController.Hide();
        SummonTooltipController.Hide();

        if (pilePopupRoot != null)
        {
            pilePopupRoot.SetActive(false);
        }
        // 第 12-5-2 小步：奖励面板弹出前关掉战斗内选牌弹窗。
        BattleCardChoicePopupController.Close();

        SetCombatButtonsInteractable(false);

        if (bottomRowRoot != null)
        {
            bottomRowRoot.gameObject.SetActive(false);
        }

        if (enemyArea != null)
        {
            enemyArea.gameObject.SetActive(false);
        }

        if (playerHealthText != null)
        {
            playerHealthText.gameObject.SetActive(false);
        }

        if (playerComputeText != null)
        {
            playerComputeText.gameObject.SetActive(false);
        }

        if (playerBandwidthText != null)
        {
            playerBandwidthText.gameObject.SetActive(false);
        }

        if (buffText != null)
        {
            // 旧的整段 buff 文字在 SetupPlayerBuffHover 里已经隐藏，重复设置不显示。
            buffText.gameObject.SetActive(false);
        }

        if (playerBuffList != null)
        {
            // 玩家 buff 多行列表也属于战斗界面，奖励界面弹出后一起藏起来，避免盖住奖励按钮。
            playerBuffList.gameObject.SetActive(false);
        }

        if (summonText != null)
        {
            summonText.gameObject.SetActive(false);
        }

        if (summonIconArea != null)
        {
            summonIconArea.gameObject.SetActive(false);
        }

        SummonTooltipController.Hide();

        if (enemyHealthText != null)
        {
            enemyHealthText.gameObject.SetActive(false);
        }
    }

    /// <summary>
    /// 统一启用或禁用战斗中的按钮：手牌、抽牌堆、弃牌堆、结束回合、怪物头像和牌堆弹窗的关闭按钮。
    /// 调用时机：显示失败弹窗或通关弹窗时传入 false。
    /// 参数 interactable：true 表示可以点，false 表示禁用。
    /// 为什么不用隐藏按钮：禁用后按钮变灰但仍然可见，玩家能明白战斗已经结束，不是界面坏了。
    /// </summary>
    void SetCombatButtonsInteractable(bool interactable)
    {
        foreach (Button handButton in handButtons)
        {
            if (handButton != null)
            {
                handButton.interactable = interactable;
            }
        }

        if (drawPileButton != null)
        {
            drawPileButton.interactable = interactable;
        }

        if (discardPileButton != null)
        {
            discardPileButton.interactable = interactable;
        }

        if (endTurnButton != null)
        {
            endTurnButton.interactable = interactable;
        }

        if (pilePopupCloseButton != null)
        {
            pilePopupCloseButton.interactable = interactable;
        }

        // 怪物头像上的按钮在敌人区域里，它们也是按钮，同样要禁用。
        if (enemyArea != null)
        {
            foreach (Button enemyButton in enemyArea.GetComponentsInChildren<Button>(true))
            {
                enemyButton.interactable = interactable;
            }
        }
    }

    /// <summary>
    /// 生成通关弹窗。默认隐藏，只有打完第三区域的大 Boss 才由 ShowVictoryPopup 打开。
    /// 调用时机：Awake 时调用一次，在失败弹窗之后创建。
    /// 副作用：在 Canvas 下新增一层不透明的深色背景、金色标题、正文和“返回主界面”按钮。
    /// 为什么和失败弹窗一样做成场景内弹窗：不用切场景，避免卡顿；通关后玩家只能返回主界面，不透明面板能挡住后面的战斗界面。
    /// </summary>
    void CreateVictoryPopup()
    {
        victoryPopupRoot = CreateStretchedPanel("VictoryPopup", transform, new Color(0.02f, 0.05f, 0.06f, 1f));
        CreateResultPopupBackground(victoryPopupRoot);

        // 标题：大字，金色，放在屏幕中间偏上。
        Text title = CreateText(victoryPopupRoot.transform, VictoryTitleText, VictoryTitleFontSize, TextAnchor.MiddleCenter);
        RectTransform titleRect = title.rectTransform;
        titleRect.anchorMin = new Vector2(0.5f, 0.5f);
        titleRect.anchorMax = new Vector2(0.5f, 0.5f);
        titleRect.pivot = new Vector2(0.5f, 0.5f);
        titleRect.sizeDelta = new Vector2(1700f, 150f);
        titleRect.anchoredPosition = new Vector2(0f, 210f);
        title.color = new Color(1f, 0.82f, 0.25f, 1f);

        // 正文：自动换行，居中，放在标题下面。
        Text body = CreateText(victoryPopupRoot.transform, VictoryBodyText, VictoryBodyFontSize, TextAnchor.UpperCenter);
        RectTransform bodyRect = body.rectTransform;
        bodyRect.anchorMin = new Vector2(0.5f, 0.5f);
        bodyRect.anchorMax = new Vector2(0.5f, 0.5f);
        bodyRect.pivot = new Vector2(0.5f, 0.5f);
        bodyRect.sizeDelta = new Vector2(1300f, 300f);
        bodyRect.anchoredPosition = new Vector2(0f, -40f);
        body.color = new Color(0.92f, 0.96f, 0.94f, 1f);

        // 返回主界面按钮：放在正文下面。
        Button backButton = CreateButton(victoryPopupRoot.transform, "返回主界面", OnReturnToMainMenuClicked, 340f, 90f, out Text backLabel);
        RectTransform backRect = backButton.GetComponent<RectTransform>();
        backRect.anchorMin = new Vector2(0.5f, 0.5f);
        backRect.anchorMax = new Vector2(0.5f, 0.5f);
        backRect.pivot = new Vector2(0.5f, 0.5f);
        backRect.anchoredPosition = new Vector2(0f, -330f);

        if (backLabel != null)
        {
            backLabel.fontSize = DefeatButtonFontSize;
        }

        victoryPopupRoot.SetActive(false);
    }

    /// <summary>
    /// 显示通关弹窗，并禁用所有战斗按钮。
    /// 调用时机：每帧检查到战斗胜利、且本场是第三区域大 Boss 战时调用一次。
    /// 副作用：关掉牌堆弹窗、禁用战斗按钮、把通关弹窗放到 Canvas 最上层并显示。
    /// </summary>
    void ShowVictoryPopup()
    {
        ClearTargetSelection();
        HideHandCardPreview();
        BuffTooltipController.Hide();
        SummonTooltipController.Hide();

        if (pilePopupRoot != null)
        {
            pilePopupRoot.SetActive(false);
        }
        // 第 12-5-2 小步：通关弹窗弹出前关掉战斗内选牌弹窗。
        BattleCardChoicePopupController.Close();

        SetCombatButtonsInteractable(false);

        // 规则要求通关弹窗显示时隐藏共享功能行，理由和失败弹窗一样：这一局已经结束，顶栏按钮不应再出现。
        if (topBar != null)
        {
            topBar.SetVisible(false);
        }

        victoryPopupRoot.transform.SetAsLastSibling();
        victoryPopupRoot.SetActive(true);

        Debug.Log("战胜大 Boss，显示通关界面。");
    }

    /// <summary>
    /// 玩家点失败或通关弹窗里的“返回主界面”。
    /// 调用时机：失败弹窗或通关弹窗里的“返回主界面”按钮被点击时。
    /// 副作用：清空本局的卡组、硬件和“是否大 Boss 战”标记（按规则，失败或通关后要清空，下次点开始游戏再放入 10 张基础牌），然后切回 MainMenu 场景。
    /// 为什么先清空再切场景：GameManager 跨场景保留，如果不清空，新的一局会带着上一局的卡组。
    /// </summary>
    void OnReturnToMainMenuClicked()
    {
        if (GameManager.Instance != null)
        {
            GameManager.Instance.ResetRun();
        }

        SceneManager.LoadScene(MainMenuSceneName);
    }

    /// <summary>
    /// 手牌内容和上次生成时不一样，就销毁旧按钮，按现在的手牌重新生成。
    /// 调用时机：每帧 Update 里调用。
    /// 没有参数，也没有返回值。副作用：可能销毁并新建手牌按钮。
    /// 为什么要比较内容：手牌不变时不重新生成，既省性能，也避免玩家刚点的按钮突然消失。
    /// </summary>
    void RebuildHandIfChanged()
    {
        if (IsSameAsLastBuiltHand())
        {
            return;
        }

        foreach (Button oldButton in handButtons)
        {
            if (oldButton != null)
            {
                Destroy(oldButton.gameObject);
            }
        }
        handButtons.Clear();

        for (int handIndex = 0; handIndex < battleManager.hand.Count; handIndex++)
        {
            CardInstance instance = battleManager.hand[handIndex];
            CardData card = instance != null ? instance.data : null;

            // 循环变量每次都会变，所以先把当前序号复制到一个新变量里，按钮的点击回调才会记住自己对应的那一张。
            int capturedIndex = handIndex;

            // 手牌按钮不再用纯文字，而是用 CardFaceBuilder 按方案 B 拼出完整卡面（卡图 + 品质基底 + 名字 + 两颗菱形费用）。
            // 小牌平时不显示描述，描述放在鼠标悬停的放大预览里。
            Button cardButton = CreateCardFaceButton(handRow, card, HandCardWidth, HandCardHeight, () => OnHandCardClicked(capturedIndex));

            // 给手牌按钮挂悬停触发器：鼠标移入/移出时通知 BattleUITest 显示或隐藏放大预览。
            HandCardHoverTrigger hoverTrigger = cardButton.gameObject.AddComponent<HandCardHoverTrigger>();
            hoverTrigger.Bind(capturedIndex, OnHandCardHoverEnter, OnHandCardHoverExit);

            handButtons.Add(cardButton);
        }

        // 手牌重新生成后，之前记录的悬停下标可能已经失效，先清掉，等下一帧鼠标移入再重新记录。
        hoveredHandIndex = -1;
        HideHandCardPreview();

        lastBuiltHand.Clear();
        lastBuiltHand.AddRange(battleManager.hand);
    }

    /// <summary>
    /// 判断现在的手牌和上次生成按钮时是不是一模一样（张数相同，每个位置上的牌也相同）。
    /// 调用时机：RebuildHandIfChanged 每帧检查一次。
    /// 返回值：一样返回 true，有任何不同返回 false。
    /// </summary>
    bool IsSameAsLastBuiltHand()
    {
        if (lastBuiltHand.Count != battleManager.hand.Count)
        {
            return false;
        }

        for (int i = 0; i < lastBuiltHand.Count; i++)
        {
            if (lastBuiltHand[i] != battleManager.hand[i])
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>
    /// 在 Canvas 下创建手牌悬停放大预览（默认隐藏）。预览由背景板 + 标题（程序名）+ 费用行 + 描述文字组成，
    /// 整体不接收鼠标射线，所以不会挡住别的按钮，也不会导致鼠标移入后又立刻触发移出。
    /// 调用时机：Awake 里最后创建（放在失败/通关弹窗之前也无妨，因为它是隐藏且不挡射线的；这里放在弹窗创建之后，
    /// 视觉上在弹窗之下，弹窗显示时会盖住它）。
    /// 没有参数，也没有返回值。副作用：在 Canvas 下新增 HandCardPreview 物体及其子文字。
    /// 为什么要放大预览而不是手牌直接做大：平时 10 张小牌 150x225 正好排满底部一排，做大会放不下；
    /// 悬停时放大到 300x450 就能看清完整描述。
    /// </summary>
    void CreateHandCardPreview()
    {
        GameObject previewObject = new GameObject("HandCardPreview", typeof(RectTransform), typeof(Image));
        previewObject.transform.SetParent(transform, false);
        handCardPreview = previewObject.GetComponent<RectTransform>();
        handCardPreview.anchorMin = new Vector2(0.5f, 0f);
        handCardPreview.anchorMax = new Vector2(0.5f, 0f);
        handCardPreview.pivot = new Vector2(0.5f, 0f);
        handCardPreview.sizeDelta = new Vector2(HandPreviewWidth, HandPreviewHeight);
        handCardPreview.anchoredPosition = new Vector2(0f, BottomRowBottomMargin + BottomRowHeight + HandPreviewGap);

        Image previewImage = previewObject.GetComponent<Image>();
        // 改用方案 B 的卡面绘制后，预览根物体只需要一张透明底板：卡面（卡图 + 品质基底 + 名字 + 两颗菱形费用 + 描述）在每次显示时由 CardFaceBuilder 拼出来。
        previewImage.color = new Color(1f, 1f, 1f, 0f);
        previewImage.raycastTarget = false;

        previewObject.SetActive(false);
    }

    /// <summary>
    /// 鼠标移入某张手牌时由 HandCardHoverTrigger 调用。记录悬停的手牌下标，放大预览的显示由每帧的 RefreshHandCardPreview 统一判断。
    /// 调用时机：鼠标指针进入某张手牌按钮时。
    /// 参数 handIndex：手牌下标。没有返回值。副作用：修改 hoveredHandIndex。
    /// </summary>
    void OnHandCardHoverEnter(int handIndex)
    {
        hoveredHandIndex = handIndex;
    }

    /// <summary>
    /// 鼠标移出某张手牌时由 HandCardHoverTrigger 调用。只有移出的正是当前悬停的那张牌时才清空下标，
    /// 避免手牌位置变化时旧的移出事件把新悬停的牌清掉。
    /// 调用时机：鼠标指针离开某张手牌按钮时。
    /// 参数 handIndex：手牌下标。没有返回值。副作用：可能把 hoveredHandIndex 重置为 -1 并隐藏预览。
    /// </summary>
    void OnHandCardHoverExit(int handIndex)
    {
        if (hoveredHandIndex == handIndex)
        {
            hoveredHandIndex = -1;
            HideHandCardPreview();
        }
    }

    /// <summary>
    /// 每帧刷新手牌悬停放大预览：根据当前状态决定显示还是隐藏，并更新预览里的标题、费用和动态描述。
    /// 调用时机：Update 每帧调用。
    /// 没有参数，也没有返回值。副作用：修改预览的显隐、位置和文字。
    /// 显示条件（设计者确认）：
    ///   1. 当前必须是玩家出牌阶段（BattleState.PlayerTurn）；
    ///   2. 不能正在选目标（pendingTargetHandIndex &lt; 0），也就是说“已选卡但还没选目标”时不显示；
    ///   3. 没有打开牌堆弹窗、不是失败/通关/奖励界面（这些状态由 currentState 和 combatUiHiddenForReward 判断）；
    ///   4. 手牌下标合法且鼠标正停在一张手牌上（hoveredHandIndex &gt;= 0）。
    /// 简单说：只在玩家正常浏览手牌、需要看卡牌效果的时候才放大预览。
    /// </summary>
    void RefreshHandCardPreview()
    {
        if (handCardPreview == null)
        {
            return;
        }

        bool canPreview = isReady
            && !combatUiHiddenForReward
            && battleManager.currentState == BattleState.PlayerTurn
            && pendingTargetHandIndex < 0
            && !BattleCardChoicePopupController.IsOpen
            && (pilePopupRoot == null || !pilePopupRoot.activeSelf)
            && hoveredHandIndex >= 0
            && hoveredHandIndex < battleManager.hand.Count;

        if (!canPreview)
        {
            // 这里只把预览藏起来，不急着清空 hoveredHandIndex：
            // 例如玩家选了卡正在选目标时暂停预览，取消选卡后鼠标还停在那张牌上，预览就能自动回来。
            // 真正的悬停下标由鼠标移出事件或手牌重建时清空。
            if (handCardPreview.gameObject.activeSelf)
            {
                handCardPreview.gameObject.SetActive(false);
            }
            return;
        }

        CardInstance hoveredInstance = battleManager.hand[hoveredHandIndex];
        CardData card = hoveredInstance != null ? hoveredInstance.data : null;
        if (card == null)
        {
            HideHandCardPreview();
            return;
        }

        // 预览位置：水平居中在这张手牌按钮的正上方。手牌按钮在 handRow 里的位置按“整体居中 + 固定宽高 + 固定间距”算出来。
        // 为什么不算 RectTransform.position：手牌区域由布局组排列，位置换算成屏幕坐标简单但容易受 Canvas 缩放影响；
        // 这里用按钮自身的世界坐标换算成预览父物体（Canvas）下的局部坐标最稳。
        RectTransform targetButtonRect = handButtons.Count > hoveredHandIndex && handButtons[hoveredHandIndex] != null
            ? handButtons[hoveredHandIndex].GetComponent<RectTransform>() : null;
        if (targetButtonRect != null && handCardPreview.parent is RectTransform parentRect)
        {
            Vector3 worldCenter = targetButtonRect.TransformPoint(targetButtonRect.rect.center);
            Vector3 localCenter = parentRect.InverseTransformPoint(worldCenter);
            handCardPreview.anchoredPosition = new Vector2(localCenter.x, handCardPreview.anchoredPosition.y);
        }

        // 按方案 B 拼出放大预览的卡面（卡图 + 品质基底 + 名字 + 两颗菱形费用 + 描述）。
        // 同一张牌不重复重建卡面，只刷新描述文字（强化层数等会变）；换了牌才重建。
        if (handCardPreviewFaceRoot == null || handCardPreviewFaceCard != card)
        {
            handCardPreviewFaceRoot = CardFaceBuilder.BuildCardFace(handCardPreview, card, HandPreviewWidth, HandPreviewHeight,
                GetFontForText(), true, player, hoveredInstance);
            handCardPreviewFaceCard = card;
        }
        else
        {
            CardFaceBuilder.RefreshDynamicTexts(handCardPreviewFaceRoot, card, player, hoveredInstance);
        }

        if (!handCardPreview.gameObject.activeSelf)
        {
            handCardPreview.gameObject.SetActive(true);
        }
        // 每帧把预览放到 Canvas 最上层之前要先确保它没盖住失败/通关弹窗：失败/通关弹窗还会通过自己的
        // SetAsLastSibling 置顶，而且显示时也会调用 HideHandCardPreview，所以这里放最上层只是为了盖住其他战斗界面。
        if (handCardPreview.GetSiblingIndex() != transform.childCount - 1)
        {
            handCardPreview.SetAsLastSibling();
        }
    }

    /// <summary>
    /// 隐藏手牌悬停放大预览并清空悬停下标。
    /// 调用时机：移出手牌、进入选目标状态、非出牌阶段、打开弹窗、战斗失败/通关/奖励隐藏战斗界面时调用。
    /// 没有参数，也没有返回值。副作用：预览物体隐藏，hoveredHandIndex 重置为 -1。
    /// </summary>
    void HideHandCardPreview()
    {
        hoveredHandIndex = -1;
        handCardPreviewFaceCard = null;
        if (handCardPreview != null && handCardPreview.gameObject.activeSelf)
        {
            handCardPreview.gameObject.SetActive(false);
        }
    }

    /// <summary>
    /// 拼出手牌按钮上显示的文字：卡名加两种消耗。
    /// 调用时机：生成手牌按钮时调用。
    /// 参数 card：要显示的卡。返回值：按钮上的文字。
    /// 注意：现在实际生成手牌时已改用 CardTextBuilder.BuildShortLabel（同样只显示名字和费用），
    /// 这个方法保留给可能的旧调用，逻辑保持一致。
    /// </summary>
    string BuildCardLabel(CardData card)
    {
        return CardTextBuilder.BuildShortLabel(card);
    }

    /// <summary>
    /// 玩家点了某张手牌按钮，把这张牌交给 BattleManager 打出。
    /// 调用时机：手牌按钮被点击时，由按钮事件调用。
    /// 参数 handIndex：按钮在手牌里的位置。越界时直接返回，不做任何事。
    /// 为什么只传下标：BattleManager 会自己检查资源和阶段，界面只负责把玩家的意图传过去。
    /// </summary>
    void OnHandCardClicked(int handIndex)
    {
        if (handIndex < 0 || handIndex >= battleManager.hand.Count)
        {
            return;
        }

        CardInstance clickedInstance = battleManager.hand[handIndex];
        CardData card = clickedInstance != null ? clickedInstance.data : null;
        if (card == null)
        {
            return;
        }

        // 需要单体目标的卡：先点卡，再点目标怪物。点同一张卡再点一次，或者点空白处，都会取消选择。
        if (card.targetType == CardTargetType.SingleEnemy)
        {
            if (pendingTargetHandIndex == handIndex)
            {
                ClearTargetSelection();
                Debug.Log("取消选择目标。");
            }
            else
            {
                pendingTargetHandIndex = handIndex;
                selectedTarget = null;
                Debug.Log("已选择【" + card.cardName + "】，请点击一个怪物作为目标。");
            }
            return;
        }

        // 不需要目标的卡和全体卡：直接打出。
        ClearTargetSelection();
        battleManager.TryPlayCardInstance(clickedInstance, null);
    }

    /// <summary>
    /// 清空“正在选目标”的状态。出牌成功、取消选择、点空白处时都会调用。
    /// 调用时机：选完目标、点空白处、或者出了别的牌时调用。
    /// </summary>
    void ClearTargetSelection()
    {
        pendingTargetHandIndex = -1;
        selectedTarget = null;
    }

    /// <summary>
    /// 点空白处时取消正在选的目标。
    /// 调用时机：鼠标左键按下时。先判断是否点在 UI 上，没点 UI 才算点空白处。
    /// 为什么写在 Update 里：没有单独的“点击空白处”组件，每帧检查一次鼠标最简单。
    /// </summary>
    void HandleCancelClick()
    {
        if (pendingTargetHandIndex < 0)
        {
            return;
        }

        if (Input.GetMouseButtonDown(0) && !IsPointerOverUi())
        {
            ClearTargetSelection();
            Debug.Log("点空白处，取消选择目标。");
        }
    }

    /// <summary>
    /// 判断鼠标是不是正停在某个 UI 元素上。
    /// 调用时机：HandleCancelClick 里判断点击是否落在空白处。
    /// 返回值：停在 UI 上返回 true，空白处返回 false。
    /// </summary>
    bool IsPointerOverUi()
    {
        return UnityEngine.EventSystems.EventSystem.current != null
            && UnityEngine.EventSystems.EventSystem.current.IsPointerOverGameObject();
    }

    /// <summary>
    /// 玩家点了某个怪物，把它设成当前单体目标。
    /// 调用时机：怪物区域里每个怪物的按钮被点击时调用。
    /// 参数 enemy：被点击的怪物。
    /// 为什么没有在选目标时也能点：这样玩家可以先点怪物、再点卡，两种顺序都行，不会让玩家觉得按钮坏了。
    /// </summary>
    void OnEnemyClicked(EnemyStatus enemy)
    {
        if (pendingTargetHandIndex >= 0 && pendingTargetHandIndex < battleManager.hand.Count)
        {
            CardInstance pendingInstance = battleManager.hand[pendingTargetHandIndex];
            CardData card = pendingInstance != null ? pendingInstance.data : null;

            // 资源不够时不让打出，也不清掉选择，让玩家看到提示后可以换一张牌。
            // 第 12-4-2 小步：判断要用 BattleManager 的有效费用（考虑下一张牌减费/变为 0），和实际扣费保持同一套规则。
            if (card != null
                && (player.CurrentCompute < battleManager.GetEffectiveComputeCost(card)
                    || player.CurrentBandwidth < battleManager.GetEffectiveBandwidthCost(card)))
            {
                Debug.Log("资源不足，打不出【" + card.cardName + "】。");
                return;
            }

            // 第 13 步嘲讽（方案 A）：场上有带嘲讽的敌人时，单体程序只能选嘲讽敌人为目标。点错时不扣资源、不清空选牌，方便玩家改点嘲讽敌人。
            if (card != null && card.targetType == CardTargetType.SingleEnemy
                && battleManager.HasAliveTauntEnemy() && (enemy == null || !enemy.HasTaunt()))
            {
                Debug.Log("场上有带嘲讽的敌人，单体程序必须先选择带嘲讽的敌人为目标。");
                return;
            }

            ClearTargetSelection();
            battleManager.TryPlayCardInstance(pendingInstance, enemy);
            return;
        }

        // 还没选卡时点怪物：只是选中它作为高亮目标，不会出牌。
        selectedTarget = enemy;
    }

    /// <summary>
    /// 刷新每张手牌按钮能不能点。只有出牌阶段、并且资源够，按钮才亮着，否则变灰。
    /// 调用时机：每帧 Update 里调用。
    /// 为什么资源不够也变灰：提前告诉玩家这张牌现在打不出去，比点了再弹提示更直观。
    /// 注意：这里的判断只是为了显示，真正能不能打出，仍然由 BattleManager.TryPlayCard 最终决定。
    /// </summary>
    void RefreshHandButtons()
    {
        bool playerCanPlay = battleManager.currentState == BattleState.PlayerTurn;

        if (pendingTargetHandIndex >= battleManager.hand.Count)
        {
            pendingTargetHandIndex = -1;
        }

        for (int i = 0; i < handButtons.Count; i++)
        {
            if (handButtons[i] == null || i >= battleManager.hand.Count)
            {
                continue;
            }

            CardInstance handInstance = battleManager.hand[i];
            CardData card = handInstance != null ? handInstance.data : null;
            // 第 12-4-2 小步：用有效费用判断（考虑下一张牌减费/变为 0），和实际扣费保持同一套规则。
            bool hasEnoughResources = card != null
                && player.CurrentCompute >= battleManager.GetEffectiveComputeCost(card)
                && player.CurrentBandwidth >= battleManager.GetEffectiveBandwidthCost(card);

            handButtons[i].interactable = playerCanPlay && hasEnoughResources;

            // 改用卡面绘制后，不再给按钮 Image 染色（会在透明窗口里露出底色），改成控制 CardFace 里的压暗/高亮覆盖层。
            // 正在选目标的卡显示黄色高亮；资源不够或不在出牌阶段的卡显示压暗层。
            Transform face = handButtons[i].transform.Find("CardFace");
            if (face != null)
            {
                Transform dim = face.Find("CardDimOverlay");
                if (dim != null)
                {
                    bool shouldDim = !(playerCanPlay && hasEnoughResources);
                    if (dim.gameObject.activeSelf != shouldDim)
                    {
                        dim.gameObject.SetActive(shouldDim);
                    }
                }
                Transform highlight = face.Find("CardHighlight");
                if (highlight != null)
                {
                    bool isPendingTarget = i == pendingTargetHandIndex;
                    if (highlight.gameObject.activeSelf != isPendingTarget)
                    {
                        highlight.gameObject.SetActive(isPendingTarget);
                    }
                }
            }
        }
    }

    /// <summary>
    /// 在右上角创建召唤物小图标的容器（平时是空的，有召唤物时 RefreshSummonIcons 才往里面放图标）。
    /// 调用时机：Awake 里补齐数值文字之后调用一次。
    /// 没有参数，也没有返回值。副作用：在 Canvas 下新增一个透明的空容器物体。
    /// 为什么放在右上角：规则要求召唤物小图标显示在右上角，这里放在顶栏下方、召唤物文字上面，避免和顶栏重叠。
    /// </summary>
    void CreateSummonIconArea()
    {
        summonIconArea = CreateEmptyRect("SummonIconArea", transform, new Vector2(240f, 64f));
        summonIconArea.anchorMin = new Vector2(1f, 1f);
        summonIconArea.anchorMax = new Vector2(1f, 1f);
        summonIconArea.pivot = new Vector2(1f, 1f);
        summonIconArea.anchoredPosition = new Vector2(-40f, -150f);
        AddRowLayout(summonIconArea.gameObject, 10f);
    }

    /// <summary>
    /// 刷新右上角召唤物小图标：有几个召唤物就显示几个图标（最多 3 个），并把每个图标绑定到对应召唤物。
    /// 调用时机：每帧 Update 里调用。
    /// 没有参数，也没有返回值。副作用：按需新增/销毁图标物体，更新图标图片或占位颜色，并重新绑定 SummonIconTrigger。
    /// 为什么每帧刷新：召唤物可能被击毁、行动次数用完或被新召唤物顶掉，图标要跟着列表增减，绑定对象也要更新。
    /// 为什么所有图标共用一个图片字段：规则要求所有召唤物共用一个图标资源，美术资源以后拖入 summonIconSprite 即可。
    /// </summary>
    void RefreshSummonIcons()
    {
        if (summonIconArea == null || battleManager == null)
        {
            return;
        }

        int summonCount = battleManager.summons.Count;
        int iconCount = summonIconArea.childCount;

        // 召唤物变少时，从后往前销毁多余图标，下标不会乱。
        for (int i = iconCount - 1; i >= summonCount; i--)
        {
            Destroy(summonIconArea.GetChild(i).gameObject);
        }

        // 召唤物变多时补充图标；已有图标只更新内容，不重建。
        for (int i = 0; i < summonCount; i++)
        {
            SummonUnit unit = battleManager.summons[i];
            RectTransform iconRect = i < summonIconArea.childCount
                ? summonIconArea.GetChild(i) as RectTransform
                : CreateSummonIcon(i);

            RefreshSummonIcon(iconRect, unit);
        }
    }

    /// <summary>
    /// 创建一个召唤物小图标：一个可点击的 Image，没有美术图时显示占位色块加“召”字，并挂上悬停/点击触发器。
    /// 调用时机：召唤物数量比现有图标多时，由 RefreshSummonIcons 调用。
    /// 参数 index：这是第几个图标（从 0 开始），只用来给物体起名字。
    /// 返回值：新图标的 RectTransform。
    /// </summary>
    RectTransform CreateSummonIcon(int index)
    {
        GameObject iconObject = new GameObject("SummonIcon" + (index + 1), typeof(RectTransform), typeof(Image));
        iconObject.transform.SetParent(summonIconArea, false);

        RectTransform rect = iconObject.GetComponent<RectTransform>();
        rect.sizeDelta = new Vector2(56f, 56f);

        Image image = iconObject.GetComponent<Image>();
        // 占位底色：有美术图时会被图片盖满，没有图时显示青蓝色方块。
        image.color = new Color(0.2f, 0.55f, 0.65f, 1f);
        // 图标要接收鼠标悬停和点击，raycastTarget 必须保持为 true。
        image.raycastTarget = true;

        // 占位文字“召”：没有美术图时显示，有图时隐藏。
        Text label = CreateText(iconObject.transform, "召", 22, TextAnchor.MiddleCenter);
        StretchInside(label.rectTransform);
        label.color = Color.white;

        iconObject.AddComponent<SummonIconTrigger>();
        return rect;
    }

    /// <summary>
    /// 更新一个召唤物图标的内容：有美术图就显示图片并隐藏“召”字，没有就保留占位方块，同时把触发器绑定到当前召唤物。
    /// 调用时机：RefreshSummonIcons 每帧对每个图标调用。
    /// 参数 iconRect：图标物体。参数 unit：这个图标对应的召唤物。
    /// 没有返回值。副作用：修改 Image 的图片/颜色、占位文字显隐，并调用 SummonIconTrigger.Bind。
    /// </summary>
    void RefreshSummonIcon(RectTransform iconRect, SummonUnit unit)
    {
        if (iconRect == null)
        {
            return;
        }

        Image image = iconRect.GetComponent<Image>();
        if (image != null)
        {
            // 每个召唤物自己的 iconSprite 优先，它为空就退回全场景共用的 summonIconSprite。
            Sprite sprite = unit != null && unit.iconSprite != null ? unit.iconSprite : summonIconSprite;
            if (sprite != null)
            {
                image.sprite = sprite;
                image.color = Color.white;
                image.preserveAspect = true;
            }
            else
            {
                image.sprite = null;
                image.color = new Color(0.2f, 0.55f, 0.65f, 1f);
            }
        }

        Transform labelTransform = iconRect.Find("Text");
        if (labelTransform != null)
        {
            Text label = labelTransform.GetComponent<Text>();
            if (label != null)
            {
                // 有真实图标时把占位字藏起来，避免盖在图片上。
                label.enabled = summonIconSprite == null && (unit == null || unit.iconSprite == null);
            }
        }

        SummonIconTrigger trigger = iconRect.GetComponent<SummonIconTrigger>();
        if (trigger == null)
        {
            trigger = iconRect.gameObject.AddComponent<SummonIconTrigger>();
        }
        trigger.Bind(unit);
    }

    /// <summary>
    /// 刷新抽牌堆和弃牌堆按钮上显示的张数。
    /// 调用时机：每帧 Update 里调用。
    /// 为什么每帧刷新：抽牌和弃牌会不断改变张数，每帧刷新最省事，也不会漏掉变化。
    /// </summary>
    void RefreshPileLabels()
    {
        if (drawPileLabel != null)
        {
            drawPileLabel.text = "待抽程序堆\n" + battleManager.drawPile.Count + " 张";
        }

        if (discardPileLabel != null)
        {
            discardPileLabel.text = "弃置程序堆\n" + battleManager.discardPile.Count + " 张";
        }
    }

    /// <summary>
    /// 结束回合按钮只在出牌阶段可以点，其他阶段变灰。
    /// 调用时机：每帧 Update 里调用。
    /// 为什么要在界面上挡住：BattleManager 里也会检查阶段，这里挡住只是让玩家一眼看出现在不能结束回合。
    /// </summary>
    void RefreshEndTurnButton()
    {
        if (endTurnButton == null)
        {
            return;
        }

        endTurnButton.interactable = battleManager.currentState == BattleState.PlayerTurn;
    }

    /// <summary>
    /// 刷新屏幕上所有的数值文字：玩家的生命、算力、带宽、buff，怪物列表，召唤物列表。
    /// 调用时机：每帧 Update 里调用。
    /// 没有参数，也没有返回值。副作用：修改各个 Text 的内容。
    /// </summary>
    void RefreshStatusText()
    {
        if (playerHealthText != null)
        {
            playerHealthText.text = "生命：" + player.CurrentHealth + " / " + player.MaxHealth + "    护盾：" + player.CurrentShield;
        }

        if (playerComputeText != null)
        {
            playerComputeText.text = "算力：" + player.CurrentCompute + " / " + player.MaxCompute;
        }

        if (playerBandwidthText != null)
        {
            playerBandwidthText.text = "带宽：" + player.CurrentBandwidth + " / " + player.MaxBandwidth;
        }

        if (buffText != null)
        {
            // 玩家 buff 现在由 RefreshPlayerBuffRows 按种类分行写入，旧的整段文字只保留作位置参考。
            buffText.text = "buff：" + BuildBuffText(player.buffs);
        }

        // 旧界面的旧怪物文字已经不再使用，这个旧文字对象在场景里如果还激活，会挡住新界面，所以把它隐藏掉。
        // 注意：每次刷新都设一次，因为场景加载时它可能是激活的。
        if (enemyHealthText != null && enemyHealthText.gameObject.activeSelf)
        {
            enemyHealthText.gameObject.SetActive(false);
        }

        // 怪物区域的文字由 RefreshEnemyArea 负责，这里不再往旧字段里写。
        if (summonText != null)
        {
            summonText.text = BuildSummonLines();
        }

        // 玩家 buff 改为按种类分行的列表，每行单独显示并在鼠标悬停时只解释这一种 buff。
        RefreshPlayerBuffRows();
    }

    /// <summary>
    /// 拼出所有怪物的显示文字，每个怪物占一行。
    /// 调用时机：RefreshStatusText 里调用。
    /// 返回值：多行文字。没有怪物时返回提示。
    /// 为什么保留这个方法：旧的怪物文字已经不用了，但它调用的意图名称工具函数还可能被其他地方引用。
    /// </summary>
    string BuildEnemyLines()
    {
        if (battleManager.enemies.Count == 0)
        {
            return "没有怪物";
        }

        List<string> lines = new List<string>();
        for (int i = 0; i < battleManager.enemies.Count; i++)
        {
            EnemyStatus enemy = battleManager.enemies[i];
            if (enemy == null)
            {
                continue;
            }

            string line = "怪物 " + (i + 1) + "：生命 " + enemy.CurrentHealth + " / " + enemy.MaxHealth
                + "    护盾 " + enemy.CurrentShield
                + "    意图：" + BuildEnemyIntentNames(enemy);

            if (enemy.buffs.Count > 0)
            {
                line += "    buff：" + BuildBuffText(enemy.buffs);
            }

            lines.Add(line);
        }

        return string.Join("\n", lines);
    }

    /// <summary>
    /// 测试用：转发调用私有的 BuildSummonLines，方便临时冒烟测试检查子线程列表文案。
    /// 调用时机：只在 TemporarySmokeTestRunner 里调用；最终会随测试一起保留或按需删除。
    /// </summary>
    public string BuildSummonLinesForTest()
    {
        return BuildSummonLines();
    }

    /// <summary>
    /// 拼出召唤物列表的显示文字。每个召唤物占一行，显示攻击、生命和剩余行动次数。
    /// 调用时机：RefreshStatusText 里调用。
    /// 返回值：多行文字。没有召唤物时显示“无”。
    /// </summary>
    string BuildSummonLines()
    {
        if (battleManager.summons.Count == 0)
        {
            return "子线程：无";
        }

        List<string> lines = new List<string> { "子线程：" };
        for (int i = 0; i < battleManager.summons.Count; i++)
        {
            SummonUnit unit = battleManager.summons[i];
            lines.Add((i + 1) + ". " + unit.name + "  攻 " + unit.attack + "  血 " + unit.health + "  剩余持续 " + unit.actionsLeft + " 回合");
        }

        return string.Join("\n", lines);
    }

    /// <summary>
    /// 拼出一组 buff 的显示文字，例如“毒 3，强化 1（剩 2 回合）”。
    /// 调用时机：显示玩家或怪物的 buff 时调用。
    /// 参数 buffs：要显示的 buff 列表。返回值：文字。没有 buff 时返回“无”。
    /// 为什么持续时间为 -1 时不显示：-1 表示不按时间消失，比如毒，显示“剩 -1 回合”会让人困惑。
    /// </summary>
    string BuildBuffText(List<BuffEntry> buffs)
    {
        List<string> lines = BuildBuffLines(buffs, null);
        if (lines.Count == 0)
        {
            return "无";
        }

        return string.Join("\n", lines);
    }

    /// <summary>
    /// 把一组 buff 按种类整理成“每种 buff 一行”的文字列表，同时把每一行对应的 buff 种类按顺序写进 rowTypes（如果传了的话）。
    /// 调用时机：BuildBuffText（旧的整体文字）和 RefreshPlayerBuffRows（玩家分行显示）都会调用它。
    /// 参数 buffs：要显示的 buff 列表。参数 rowTypes：可选输出列表；不为空时会先清空，再按行顺序填入对应的 BuffType。
    /// 返回值：每行文字组成的列表；没有有效 buff 时返回空列表。
    /// 为什么要把“拼文字”和“填类型”放一起：界面每一行都要绑定它对应的 buff 种类，
    /// 悬停时才能只显示这一行的说明，类型顺序必须和文字行顺序完全一致，所以一次循环同时产出两者最不容易错位。
    /// 同种 buff 的多条独立记录会合并层数，剩余回合用“/”连接，避免同一行文字被多批持续回合撑得过长。
    /// </summary>
    List<string> BuildBuffLines(List<BuffEntry> buffs, List<BuffType> rowTypes)
    {
        if (rowTypes != null)
        {
            rowTypes.Clear();
        }

        List<string> lines = new List<string>();
        if (buffs == null || buffs.Count == 0)
        {
            return lines;
        }

        // 同种 buff 可能有几条独立记录（有持续时间的 buff 每次施加都单独记一条，各自倒计时），
        // 这里按种类合并显示总层数；剩余回合用“/”把各条的剩余回合连起来。
        List<BuffType> typeOrder = new List<BuffType>();
        Dictionary<BuffType, List<BuffEntry>> grouped = new Dictionary<BuffType, List<BuffEntry>>();
        foreach (BuffEntry buff in buffs)
        {
            if (buff == null || buff.stacks <= 0)
            {
                continue;
            }

            if (!grouped.ContainsKey(buff.type))
            {
                grouped[buff.type] = new List<BuffEntry>();
                typeOrder.Add(buff.type);
            }
            grouped[buff.type].Add(buff);
        }

        foreach (BuffType buffType in typeOrder)
        {
            List<BuffEntry> entries = grouped[buffType];
            int totalStacks = 0;
            List<string> turnParts = new List<string>();
            foreach (BuffEntry entry in entries)
            {
                totalStacks += entry.stacks;
                if (entry.remainingTurns >= 0)
                {
                    turnParts.Add("剩 " + entry.remainingTurns + " 回合");
                }
            }

            string line = GetBuffName(buffType) + " " + totalStacks;
            if (turnParts.Count > 0)
            {
                line += "（" + string.Join(" / ", turnParts) + "）";
            }

            lines.Add(line);
            if (rowTypes != null)
            {
                rowTypes.Add(buffType);
            }
        }

        return lines;
    }

    /// <summary>
    /// 刷新玩家 buff 的多行显示：每种 buff 占一行，每一行都单独绑定悬停触发器。
    /// 调用时机：RefreshStatusText 每帧调用一次。
    /// 没有参数，也没有返回值。副作用：按玩家当前 buff 更新 playerBuffList 下的各行文字、
    /// 开关它们的鼠标射线检测，并把每一行的悬停触发器绑定到玩家和对应的 BuffType。
    /// 为什么一行一个触发器：设计者要求鼠标停在哪个 buff 上就只显示哪个 buff 的说明；
    /// 如果整块文字只挂一个触发器，就只能显示全部 buff 的说明，又会变回文字太多溢出的问题。
    /// 为什么没有 buff 时第 0 行显示“buff：无”并关掉射线检测：保持界面上有“玩家目前没有 buff”的提示，
    /// 但这一行不是具体 buff，不需要（也不应该）悬停弹出说明。
    /// </summary>
    void RefreshPlayerBuffRows()
    {
        if (player == null || playerBuffList == null)
        {
            return;
        }

        List<BuffType> rowTypes = new List<BuffType>();
        List<string> lines = BuildBuffLines(player.buffs, rowTypes);

        // 没有 buff 时用一行“buff：无”表示状态，类型列表保持为空。
        bool hasBuffs = lines.Count > 0;
        if (!hasBuffs)
        {
            lines.Add("无");
        }

        // 行数不够就补新行，每行创建时顺便挂好 BuffHoverTrigger，后面只改绑定和文字。
        while (playerBuffRows.Count < lines.Count)
        {
            int newIndex = playerBuffRows.Count;
            Text rowText = CreateFloatingText("PlayerBuffRow" + newIndex, new Vector2(0f, 1f), new Vector2(0f, 1f),
                Vector2.zero, new Vector2(PlayerBuffRowWidth, PlayerBuffRowHeight), TextAnchor.UpperLeft);
            rowText.transform.SetParent(playerBuffList, false);
            RectTransform rowRect = rowText.rectTransform;
            rowRect.anchorMin = new Vector2(0f, 1f);
            rowRect.anchorMax = new Vector2(0f, 1f);
            rowRect.pivot = new Vector2(0f, 1f);
            rowRect.anchoredPosition = Vector2.zero;
            rowRect.sizeDelta = new Vector2(PlayerBuffRowWidth, PlayerBuffRowHeight);
            rowText.fontSize = 22;
            rowText.alignment = TextAnchor.UpperLeft;
            rowText.horizontalOverflow = HorizontalWrapMode.Overflow;
            rowText.verticalOverflow = VerticalWrapMode.Overflow;
            rowText.raycastTarget = false;
            rowText.gameObject.AddComponent<BuffHoverTrigger>();
            playerBuffRows.Add(rowText);
        }

        for (int i = 0; i < playerBuffRows.Count; i++)
        {
            Text rowText = playerBuffRows[i];
            if (rowText == null)
            {
                continue;
            }

            if (i >= lines.Count)
            {
                // 多出来的行先隐藏，等以后 buff 变多时再复用，避免每帧销毁重建。
                rowText.raycastTarget = false;
                rowText.gameObject.SetActive(false);
                continue;
            }

            rowText.gameObject.SetActive(true);
            rowText.rectTransform.anchoredPosition = new Vector2(0f, -i * PlayerBuffRowHeight);
            // 第一行前面加上“buff：”前缀，和旧界面保持一致；后续行直接写这一种 buff。
            rowText.text = (i == 0 ? "buff：" : "") + lines[i];
            rowText.raycastTarget = hasBuffs;

            BuffHoverTrigger trigger = rowText.GetComponent<BuffHoverTrigger>();
            if (trigger == null)
            {
                trigger = rowText.gameObject.AddComponent<BuffHoverTrigger>();
            }

            if (hasBuffs && i < rowTypes.Count)
            {
                trigger.BindPlayer(player, rowTypes[i]);
            }
            else
            {
                // 没有 buff 的占位行不绑定具体种类，同时射线检测已关闭，不会误触发悬停。
                trigger.BindPlayer(player, null);
            }
        }
    }

    /// <summary>
    /// 把一个怪物的所有意图拼成文字，例如“攻击、防御、削弱”。
    /// 调用时机：BuildEnemyLines 里调用（旧调试文字，实际界面用图标）。
    /// 参数 enemy：要显示的怪物。返回值：用顿号隔开的意图名称。
    /// </summary>
    string BuildEnemyIntentNames(EnemyStatus enemy)
    {
        List<string> names = new List<string>();
        foreach (EnemyIntentInfo info in enemy.intentsThisTurn)
        {
            names.Add(GetIntentName(info));
        }

        return names.Count > 0 ? string.Join("、", names) : "无";
    }

    /// <summary>
    /// 把怪物的意图信息翻译成中文，方便临时用文字显示。
    /// 参数 info：意图信息。返回值：中文名字；强化类按目标区分“强化”（给自己）和“削弱”（给玩家）。
    /// </summary>
    string GetIntentName(EnemyIntentInfo info)
    {
        if (info == null)
        {
            return "未知";
        }

        switch (info.intent)
        {
            case EnemyIntent.Attack:
                return "攻击";
            case EnemyIntent.Defend:
                return "防御";
            case EnemyIntent.Buff:
                return info.buffTarget == EnemyActionTarget.Player ? "削弱" : "强化";
            case EnemyIntent.Summon:
                // 第 13 步：召唤意图在调试文字里叫“召唤”，界面图标仍按未知问号显示。
                return "召唤";
            default:
                return "未知";
        }
    }

    /// <summary>
    /// 把 buff 的种类翻译成中文。
    /// 参数 type：buff 种类。返回值：中文名字。
    /// </summary>
    string GetBuffName(BuffType type)
    {
        switch (type)
        {
            case BuffType.Poison:
                // 设计者要求把“毒”这个 buff 的显示名字改成“蠕虫”，更贴合赛博网络世界观。
                return "蠕虫";
            case BuffType.Strength:
                return "强化";
            case BuffType.Weaken:
                // 第 12-6-1 小步：虚弱（只有持续时间没有层数），最终伤害 ×75%。
                return "虚弱";
            case BuffType.Taunt:
                // 第 13 步：嘲讽（永久、无层数）。场上存在嘲讽敌人时，玩家单体程序只能选嘲讽敌人，子线程也优先攻击嘲讽敌人。
                return "嘲讽";
            default:
                return "未知";
        }
    }

    /// <summary>
    /// 在 Canvas 中部创建怪物区域的根物体。怪物数量会变，所以每个怪物的小面板在 RefreshEnemyArea 里动态生成。
    /// 调用时机：Awake 时调用一次。
    /// 为什么放在屏幕中部偏上：规则要求怪物头像在场景中间，上方是意图，下方是血量和护盾，再下一行是 buff。
    /// </summary>
    void CreateEnemyArea()
    {
        enemyArea = CreateEmptyRect("EnemyArea", transform, new Vector2(EnemyAreaWidth, EnemyAreaHeight));

        // 锚点在屏幕顶部中间，向下偏移一段距离。这样在 1920x1080 下稳定居中偏上，不和底部一排重叠。
        enemyArea.anchorMin = new Vector2(0.5f, 1f);
        enemyArea.anchorMax = new Vector2(0.5f, 1f);
        enemyArea.pivot = new Vector2(0.5f, 1f);
        enemyArea.anchoredPosition = new Vector2(0f, EnemyAreaTopOffset);
    }

    /// <summary>
    /// 刷新怪物区域。数量少了就销毁多余的，少了就补上，每个怪物的小面板上更新意图、头像颜色、血量和 buff。
    /// 调用时机：每帧 Update 里调用。
    /// 为什么每帧都刷新：意图、血量、护盾、buff 随时会变，每帧刷新最稳妥。
    /// </summary>
    void RefreshEnemyArea()
    {
        // 战斗胜利后整个怪物区域已经藏起来，不用再每帧重建怪物小面板。
        if (enemyArea == null || combatUiHiddenForReward)
        {
            return;
        }

        int enemyCount = battleManager.enemies.Count;
        int slotCount = enemyArea.childCount;

        // 怪物被移除后，把多余的小面板销毁。从后往前删，下标不会乱。
        for (int i = slotCount - 1; i >= enemyCount; i--)
        {
            Destroy(enemyArea.GetChild(i).gameObject);
        }

        // 怪物多了就补上小面板；已有的小面板只更新内容，不重建。
        for (int i = 0; i < enemyCount; i++)
        {
            EnemyStatus enemy = battleManager.enemies[i];
            if (enemy == null)
            {
                continue;
            }

            RectTransform slot = i < enemyArea.childCount
                ? enemyArea.GetChild(i) as RectTransform
                : CreateEnemySlot(i);

            RefreshEnemySlot(slot, enemy, i);
        }

        // 统一重新排位置：不管几个怪物，都横着居中排列。
        LayoutEnemySlots(enemyCount);
    }

    /// <summary>
    /// 生成一个怪物小面板，里面从上到下是：意图图标行、头像、血量护盾文字、buff 文字。
    /// 调用时机：怪物数量比现有小面板多时，由 RefreshEnemyArea 调用。
    /// 参数 slotIndex：这是第几个怪物（从 0 开始），用来给物体起名字。
    /// 返回值：小面板的 RectTransform。
    /// </summary>
    RectTransform CreateEnemySlot(int slotIndex)
    {
        RectTransform slot = CreateEmptyRect("EnemySlot" + (slotIndex + 1), enemyArea, new Vector2(EnemySlotWidth, EnemyAreaHeight));

        // 每个小面板的锚点在怪物区域的底部中间，位置由 LayoutEnemySlots 统一设置。
        slot.anchorMin = new Vector2(0.5f, 0f);
        slot.anchorMax = new Vector2(0.5f, 0f);
        slot.pivot = new Vector2(0.5f, 0f);

        // 意图图标行：在头像上方，最多两个图标，横向居中。用一个横向布局组自动排列。
        RectTransform intentRow = CreateEmptyRect("IntentRow", slot, new Vector2(EnemySlotWidth, EnemyIntentSize + 10f));
        intentRow.anchorMin = new Vector2(0.5f, 0f);
        intentRow.anchorMax = new Vector2(0.5f, 0f);
        intentRow.pivot = new Vector2(0.5f, 0f);
        intentRow.anchoredPosition = new Vector2(0f, 262f);
        AddRowLayout(intentRow.gameObject, EnemyIntentSpacing);

        // 头像：一个红色方块，正式美术做好后换成图片。点击它可以选中这个怪物当目标。
        GameObject avatarObject = new GameObject("Avatar", typeof(RectTransform), typeof(Image), typeof(Button));
        avatarObject.transform.SetParent(slot, false);
        RectTransform avatarRect = avatarObject.GetComponent<RectTransform>();
        avatarRect.anchorMin = new Vector2(0.5f, 0f);
        avatarRect.anchorMax = new Vector2(0.5f, 0f);
        avatarRect.pivot = new Vector2(0.5f, 0f);
        avatarRect.sizeDelta = new Vector2(EnemyAvatarSize, EnemyAvatarSize);
        avatarRect.anchoredPosition = new Vector2(0f, 100f);

        Image avatarImage = avatarObject.GetComponent<Image>();
        avatarImage.color = EnemyAvatarColor;

        Button avatarButton = avatarObject.GetComponent<Button>();
        avatarButton.targetGraphic = avatarImage;

        // 怪物名字文字：没有怪物头像美术图，直接把怪物名字写在头像方块中央，点击方块仍然选中怪物。
        // 之所以用子 Text 而不是 Button 自带的文字：按钮的文字样式会随按钮状态变色，这里单独一层更好控制。
        Text avatarNameText = CreateText(avatarObject.transform, "", 26, TextAnchor.MiddleCenter);
        avatarNameText.gameObject.name = "AvatarName";
        StretchInside(avatarNameText.rectTransform);
        avatarNameText.color = Color.white;
        avatarNameText.fontStyle = FontStyle.Bold;
        avatarNameText.horizontalOverflow = HorizontalWrapMode.Wrap;
        avatarNameText.verticalOverflow = VerticalWrapMode.Overflow;
        // 名字文字不接收射线，点击事件仍然落在头像按钮上，避免点名字选不中怪物。
        avatarNameText.raycastTarget = false;

        // 点击事件不在这里绑定，而是每次刷新时按当前怪物重新绑定，避免怪物死亡、列表错位后点错目标。

        // 血量护盾文字：在头像下方。
        Text healthText = CreateFloatingText("EnemyHealth", Vector2.zero, new Vector2(0.5f, 0f),
            Vector2.zero, new Vector2(EnemySlotWidth, EnemyInfoHeight), TextAnchor.MiddleCenter);
        healthText.transform.SetParent(slot, false);
        RectTransform healthRect = healthText.rectTransform;
        healthRect.anchorMin = new Vector2(0.5f, 0f);
        healthRect.anchorMax = new Vector2(0.5f, 0f);
        healthRect.pivot = new Vector2(0.5f, 0f);
        healthRect.anchoredPosition = new Vector2(0f, 58f);
        healthRect.sizeDelta = new Vector2(EnemySlotWidth, EnemyInfoHeight);
        healthText.fontSize = EnemyTextFontSize;

        // 怪物 buff 列表容器：位置和原来的整块 buff 文字一致，顶部放在 y=42，从 42 往下排列多行。
        // 血量文字是两行 22 号字，实际占用的区域大约在 y=47~103，所以这里把顶部放在 y=42 留一点空隙。
        // 为什么不直接放一整段文字：设计者反馈说明文字太多会溢出，而且希望鼠标停在哪个 buff 上只显示哪个的说明，
        // 所以改成容器 + 每种 buff 单独一行，每行各自挂悬停触发器并绑定各自的 BuffType。
        RectTransform buffContainer = CreateEmptyRect("EnemyBuffs", slot, new Vector2(EnemySlotWidth, 80f));
        buffContainer.anchorMin = new Vector2(0.5f, 0f);
        buffContainer.anchorMax = new Vector2(0.5f, 0f);
        buffContainer.pivot = new Vector2(0.5f, 1f);
        buffContainer.anchoredPosition = new Vector2(0f, 42f);

        return slot;
    }

    /// <summary>
    /// 刷新一个怪物的 buff 多行列表：每种 buff 占一行，每一行单独挂悬停触发器并绑定到怪物和对应的 buff 种类。
    /// 调用时机：RefreshEnemySlot 每帧调用。
    /// 参数 container：怪物小面板里的 EnemyBuffs 容器。参数 enemy：这个槽位当前显示的怪物。
    /// 没有返回值。副作用：按需补充/复用/隐藏行文字，更新每行文字、行高、射线检测和悬停绑定。
    /// 为什么一行一个触发器：这样鼠标停在“蠕虫”那一行只解释蠕虫，停在“强化”那一行只解释强化，
    /// 不会像之前那样一个悬停框里塞进整块所有 buff 的说明，把黑框撑爆。
    /// </summary>
    void RefreshEnemyBuffRows(Transform container, EnemyStatus enemy)
    {
        if (container == null)
        {
            return;
        }

        List<BuffType> rowTypes = new List<BuffType>();
        List<string> lines = enemy != null ? BuildBuffLines(enemy.buffs, rowTypes) : new List<string>();
        bool hasBuffs = lines.Count > 0;

        // 没有 buff 时把所有行都藏起来，避免残留文字或不可见区域拦截点击。
        if (!hasBuffs)
        {
            for (int i = 0; i < container.childCount; i++)
            {
                Transform child = container.GetChild(i);
                Text childText = child.GetComponent<Text>();
                if (childText != null)
                {
                    childText.raycastTarget = false;
                }
                if (child.gameObject.activeSelf)
                {
                    child.gameObject.SetActive(false);
                }
            }
            return;
        }

        // 行数不够就补新行；每行创建时顺便挂上 BuffHoverTrigger，之后只更新文字和绑定，不每帧重建。
        while (container.childCount < lines.Count)
        {
            int newIndex = container.childCount;
            Text rowText = CreateFloatingText("EnemyBuffRow" + newIndex, Vector2.zero, new Vector2(0.5f, 1f),
                Vector2.zero, new Vector2(EnemySlotWidth, EnemyBuffRowHeight), TextAnchor.UpperCenter);
            rowText.transform.SetParent(container, false);
            RectTransform rowRect = rowText.rectTransform;
            rowRect.anchorMin = new Vector2(0.5f, 1f);
            rowRect.anchorMax = new Vector2(0.5f, 1f);
            rowRect.pivot = new Vector2(0.5f, 1f);
            rowRect.sizeDelta = new Vector2(EnemySlotWidth, EnemyBuffRowHeight);
            rowText.fontSize = 20;
            rowText.horizontalOverflow = HorizontalWrapMode.Wrap;
            rowText.verticalOverflow = VerticalWrapMode.Overflow;
            rowText.alignment = TextAnchor.UpperCenter;
            rowText.raycastTarget = false;
            rowText.gameObject.AddComponent<BuffHoverTrigger>();
        }

        // 从顶部往下逐行摆放；如果某行文字换行变高，就把这一行的高度撑开，后面的行自动往下让。
        float currentY = 0f;
        for (int i = 0; i < container.childCount; i++)
        {
            Transform child = container.GetChild(i);
            Text rowText = child.GetComponent<Text>();
            if (rowText == null)
            {
                continue;
            }

            if (i >= lines.Count)
            {
                rowText.raycastTarget = false;
                if (child.gameObject.activeSelf)
                {
                    child.gameObject.SetActive(false);
                }
                continue;
            }

            if (!child.gameObject.activeSelf)
            {
                child.gameObject.SetActive(true);
            }

            rowText.text = lines[i];
            // 先设置文字再取 preferredHeight，让 Unity 按当前宽度算出换行后的真实高度。
            float rowHeight = Mathf.Max(EnemyBuffRowHeight, rowText.preferredHeight);
            RectTransform rowRect = rowText.rectTransform;
            rowRect.sizeDelta = new Vector2(EnemySlotWidth, rowHeight);
            rowRect.anchoredPosition = new Vector2(0f, -currentY);
            currentY += rowHeight;
            rowText.raycastTarget = true;

            BuffHoverTrigger hoverTrigger = child.GetComponent<BuffHoverTrigger>();
            if (hoverTrigger == null)
            {
                hoverTrigger = child.gameObject.AddComponent<BuffHoverTrigger>();
            }
            // 绑定到当前槽位的怪物和这一行对应的 buff 种类，悬停时只显示这一种 buff 的说明。
            hoverTrigger.BindEnemy(enemy, rowTypes[i]);
        }
    }

    /// <summary>
    /// 更新一个怪物小面板的内容：意图图标、头像颜色（选中高亮）、血量护盾和 buff 文字。
    /// 调用时机：每帧刷新敌人区域时调用。
    /// 参数 slot：小面板。参数 enemy：这个面板显示的怪物。参数 slotIndex：第几个怪物。
    /// </summary>
    void RefreshEnemySlot(RectTransform slot, EnemyStatus enemy, int slotIndex)
    {
        if (slot == null)
        {
            return;
        }

        // 意图图标行：先清掉旧的图标，再按当前意图重新生成。最多两个，同种意图已由 BattleManager 合并。
        Transform intentRow = slot.Find("IntentRow");
        if (intentRow != null)
        {
            // 数量少就不重建，避免每帧销毁再创建。只有当意图数量变了才重建。
            int wantedCount = Mathf.Min(2, enemy.intentsThisTurn.Count);
            if (intentRow.childCount != wantedCount)
            {
                for (int i = intentRow.childCount - 1; i >= 0; i--)
                {
                    Destroy(intentRow.GetChild(i).gameObject);
                }

                for (int i = 0; i < wantedCount; i++)
                {
                    CreateIntentIcon(intentRow, enemy.intentsThisTurn[i]);
                }
            }
            else
            {
                // 数量没变，但意图类型或数值档位可能变了：逐个更新图标的外观（颜色/图片、占位字和档位圆点）。
                // 只改颜色不改档位的话，怪物下一回合伤害变高，图标还是低档的样子。
                for (int i = 0; i < wantedCount; i++)
                {
                    EnemyIntentInfo info = enemy.intentsThisTurn[i];
                    Transform iconTransform = intentRow.GetChild(i);

                    Image icon = iconTransform.GetComponent<Image>();
                    Text label = iconTransform.Find("Label") != null
                        ? iconTransform.Find("Label").GetComponent<Text>() : null;
                    Transform pips = iconTransform.Find("Pips");
                    Text hitBadge = iconTransform.Find("HitBadge") != null
                        ? iconTransform.Find("HitBadge").GetComponent<Text>() : null;
                    ApplyIntentIconVisual(icon, label, pips, hitBadge, info);
                }
            }
        }

        // 头像颜色：被选中时高亮，其他时候用普通色。同时按当前怪物重新绑定点击事件，
        // 这样怪物死亡、列表前移后，这个槽位对应的怪物变了也不会点错目标。
        Transform avatar = slot.Find("Avatar");
        if (avatar != null)
        {
            // 第 13 步嘲讽（方案 A）：玩家选中了需要单体目标的卡、且场上有嘲讽敌人时，
            // 非嘲讽怪物的头像压暗成灰色，提示玩家必须先点带嘲讽的敌人（点击仍会被 OnEnemyClicked 拦下，这里只是视觉提示）。
            bool pendingSingleTargetCard = false;
            if (pendingTargetHandIndex >= 0 && pendingTargetHandIndex < battleManager.hand.Count)
            {
                CardInstance pendingInstance = battleManager.hand[pendingTargetHandIndex];
                pendingSingleTargetCard = pendingInstance != null && pendingInstance.data != null
                    && pendingInstance.data.targetType == CardTargetType.SingleEnemy;
            }
            bool tauntBlocked = pendingSingleTargetCard && battleManager.HasAliveTauntEnemy()
                && (enemy == null || !enemy.HasTaunt());

            Image avatarImage = avatar.GetComponent<Image>();
            if (avatarImage != null)
            {
                if (tauntBlocked)
                {
                    avatarImage.color = new Color(0.45f, 0.45f, 0.48f, 1f);
                }
                else
                {
                    avatarImage.color = selectedTarget == enemy ? EnemyAvatarHighlightColor : EnemyAvatarColor;
                }
            }

            // 怪物名字：把 enemyName 写到头像方块中央，名字为空时退回“未知程序”。
            Transform avatarNameTransform = avatar.Find("AvatarName");
            if (avatarNameTransform != null)
            {
                Text avatarNameText = avatarNameTransform.GetComponent<Text>();
                if (avatarNameText != null)
                {
                    string displayName = enemy != null && !string.IsNullOrEmpty(enemy.enemyName)
                        ? enemy.enemyName
                        : "未知程序";
                    avatarNameText.text = displayName;
                    // 压暗的待选目标（嘲讽拦截）名字也用暗一点的灰色，保持视觉一致。
                    avatarNameText.color = tauntBlocked ? new Color(0.72f, 0.72f, 0.75f, 1f) : Color.white;
                }
            }

            Button avatarButton = avatar.GetComponent<Button>();
            if (avatarButton != null)
            {
                avatarButton.onClick.RemoveAllListeners();
                EnemyStatus capturedEnemy = enemy;
                avatarButton.onClick.AddListener(() => OnEnemyClicked(capturedEnemy));
            }
        }

        // 血量护盾文字。
        Transform health = slot.Find("EnemyHealth");
        if (health != null)
        {
            Text healthText = health.GetComponent<Text>();
            if (healthText != null)
            {
                healthText.text = "生命 " + enemy.CurrentHealth + " / " + enemy.MaxHealth + "\n护盾 " + enemy.CurrentShield;
            }
        }

        // buff 列表：每种 buff 单独一行，每行各自绑定悬停说明，只解释这一种 buff。
        Transform buffs = slot.Find("EnemyBuffs");
        if (buffs != null)
        {
            RefreshEnemyBuffRows(buffs, enemy);
        }
    }

    /// <summary>
    /// 在意图图标行里生成一个意图图标。没有美术图片时是一个有颜色的小方块加占位字和底部的档位圆点；以后拖入图片就换成图片。
    /// 调用时机：RefreshEnemySlot 里，意图数量变化时调用。
    /// 参数 parent：图标放在哪个物体下面。参数 info：意图信息（大类、档位、强化目标），决定颜色、占位字和圆点数量。
    /// 副作用：在 parent 下新增图标物体，里面包含名为“Label”的占位文字和名为“Pips”的档位圆点容器。
    /// </summary>
    void CreateIntentIcon(Transform parent, EnemyIntentInfo info)
    {
        string iconName = info != null ? "IntentIcon_" + info.intent : "IntentIcon_Unknown";
        GameObject iconObject = new GameObject(iconName, typeof(RectTransform), typeof(Image));
        iconObject.transform.SetParent(parent, false);

        RectTransform rect = iconObject.GetComponent<RectTransform>();
        rect.sizeDelta = new Vector2(EnemyIntentSize, EnemyIntentSize);

        Image image = iconObject.GetComponent<Image>();

        // 占位文字：有美术图片时不显示，没有图片时在方块中间写一个字，方便测试阶段辨认。
        // 物体名字固定叫“Label”，刷新时靠这个名字找到它，不会和图标里的其他文字混淆。
        Text label = CreateText(iconObject.transform, "", 20, TextAnchor.MiddleCenter);
        label.gameObject.name = "Label";
        StretchInside(label.rectTransform);
        label.color = Color.black;

        // 档位圆点容器：没有美术图片时，底部用小圆点的个数表示低/中/高档（不显示数字）；有美术图片时整个容器隐藏。
        RectTransform pips = CreateEmptyRect("Pips", iconObject.transform, new Vector2(EnemyIntentSize, IntentPipSize));
        pips.anchorMin = new Vector2(0.5f, 0f);
        pips.anchorMax = new Vector2(0.5f, 0f);
        pips.pivot = new Vector2(0.5f, 0f);
        pips.anchoredPosition = new Vector2(0f, IntentPipBottomMargin);

        // 多段攻击段数角标：设计者要求多段攻击时在意图上用“×段数”标出攻击段数（例如 ×3），
        // 这个角标和是否拖入美术图无关，只要多段攻击就显示在图标右上角。
        Text hitBadge = CreateText(iconObject.transform, "", 16, TextAnchor.UpperRight);
        hitBadge.gameObject.name = "HitBadge";
        RectTransform badgeRect = hitBadge.rectTransform;
        badgeRect.anchorMin = new Vector2(1f, 1f);
        badgeRect.anchorMax = new Vector2(1f, 1f);
        badgeRect.pivot = new Vector2(1f, 1f);
        badgeRect.anchoredPosition = new Vector2(-2f, -1f);
        badgeRect.sizeDelta = new Vector2(46f, 20f);
        hitBadge.color = Color.white;
        hitBadge.fontStyle = FontStyle.Bold;
        hitBadge.horizontalOverflow = HorizontalWrapMode.Overflow;
        hitBadge.verticalOverflow = VerticalWrapMode.Overflow;
        hitBadge.raycastTarget = false;
        // 给白色角标加一圈黑色描边，浅色背景和图片上都看得清。
        Outline badgeOutline = hitBadge.gameObject.AddComponent<Outline>();
        badgeOutline.effectColor = Color.black;
        badgeOutline.effectDistance = new Vector2(1f, -1f);
        hitBadge.gameObject.SetActive(false);

        // 先预建 3 个圆点（最多就是高档 3 个），刷新时按档位开关显隐，不每帧建新物体。
        for (int i = 0; i < 3; i++)
        {
            GameObject pipObject = new GameObject("Pip" + i, typeof(RectTransform), typeof(Image));
            pipObject.transform.SetParent(pips, false);
            RectTransform pipRect = pipObject.GetComponent<RectTransform>();
            pipRect.anchorMin = new Vector2(0.5f, 0.5f);
            pipRect.anchorMax = new Vector2(0.5f, 0.5f);
            pipRect.pivot = new Vector2(0.5f, 0.5f);
            pipRect.sizeDelta = new Vector2(IntentPipSize, IntentPipSize);
            Image pipImage = pipObject.GetComponent<Image>();
            pipImage.color = Color.black;
            pipImage.raycastTarget = false;
            pipObject.SetActive(false);
        }

        ApplyIntentIconVisual(image, label, pips, hitBadge, info);
    }

    /// <summary>
    /// 按意图信息给图标设置外观：有对应档位的图片就显示图片并隐藏占位字和圆点；
    /// 没有图片就显示对应档位颜色的方块、占位字和圆点数量（低 1 个、中 2 个、高 3 个）。
    /// 多段攻击时还会在右上角显示“×段数”角标（例如 ×3），单段攻击则隐藏角标。
    /// 调用时机：生成图标、以及每帧刷新图标类型或档位变化时都会调用。
    /// 参数 iconImage：图标的图片组件。参数 label：图标上的占位文字，可以为 null。
    /// 参数 pips：档位圆点容器，可以为 null。参数 hitBadge：多段攻击段数角标文字，可以为 null。参数 info：意图信息。
    /// 为什么不直接显示伤害数字：规则明确要求意图只显示图标、不显示具体伤害数值，所以用颜色深浅和圆点个数表达强弱；
    /// 只有攻击段数是设计者要求额外标出来的信息，所以单独做成角标。
    /// </summary>
    void ApplyIntentIconVisual(Image iconImage, Text label, Transform pips, Text hitBadge, EnemyIntentInfo info)
    {
        Sprite sprite = GetIntentSprite(info);

        if (iconImage != null)
        {
            iconImage.sprite = sprite;
            iconImage.preserveAspect = sprite != null;
            iconImage.color = sprite != null ? Color.white : GetIntentColor(info);
        }

        if (label != null)
        {
            label.text = sprite != null ? "" : GetIntentShortName(info);
        }

        // 有真实图片时不需要圆点（图片本身已经区分档位）；没有图片时用圆点个数区分档位。
        ApplyIntentPips(pips, sprite == null ? GetIntentLevelPipCount(info) : 0);

        // 多段攻击角标：攻击意图且段数大于 1 时显示“×段数”，其他情况隐藏。
        if (hitBadge != null)
        {
            bool showHitBadge = info != null && info.intent == EnemyIntent.Attack && info.hitCount > 1;
            if (showHitBadge)
            {
                hitBadge.text = "×" + info.hitCount;
            }
            if (hitBadge.gameObject.activeSelf != showHitBadge)
            {
                hitBadge.gameObject.SetActive(showHitBadge);
            }
        }
    }

    /// <summary>
    /// 根据档位开关圆点容器里的圆点，并按个数重新摆放成水平居中。
    /// 调用时机：ApplyIntentIconVisual 里每次刷新图标外观时调用。
    /// 参数 pips：圆点容器。参数 count：要显示几个圆点，0 表示全部隐藏（例如强化/未知意图或已有真实图片）。
    /// </summary>
    void ApplyIntentPips(Transform pips, int count)
    {
        if (pips == null)
        {
            return;
        }

        int visibleCount = Mathf.Clamp(count, 0, pips.childCount);
        if (visibleCount <= 0)
        {
            if (pips.gameObject.activeSelf)
            {
                pips.gameObject.SetActive(false);
            }
            return;
        }

        if (!pips.gameObject.activeSelf)
        {
            pips.gameObject.SetActive(true);
        }

        // 让显示出来的圆点整体水平居中：第 1 个在左、第 2 个居中、第 3 个在右。
        float totalWidth = visibleCount * IntentPipSize + (visibleCount - 1) * IntentPipSpacing;
        float startX = -totalWidth / 2f + IntentPipSize / 2f;

        for (int i = 0; i < pips.childCount; i++)
        {
            bool shouldShow = i < visibleCount;
            Transform pip = pips.GetChild(i);
            if (pip.gameObject.activeSelf != shouldShow)
            {
                pip.gameObject.SetActive(shouldShow);
            }
            if (shouldShow)
            {
                RectTransform pipRect = pip as RectTransform;
                if (pipRect != null)
                {
                    pipRect.anchoredPosition = new Vector2(startX + i * (IntentPipSize + IntentPipSpacing), 0f);
                }
            }
        }
    }

    /// <summary>
    /// 把意图档位换算成占位圆点的个数：攻击低/中/高 = 1/2/3，防御低/高 = 1/2，其他 = 0。
    /// 调用时机：ApplyIntentIconVisual 里没有真实图片时调用。
    /// 参数 info：意图信息，可以为 null（返回 0）。返回值：圆点个数 0~3。
    /// </summary>
    int GetIntentLevelPipCount(EnemyIntentInfo info)
    {
        if (info == null)
        {
            return 0;
        }

        if (info.intent == EnemyIntent.Attack)
        {
            if (info.level == EnemyIntentLevel.High) return 3;
            if (info.level == EnemyIntentLevel.Mid) return 2;
            if (info.level == EnemyIntentLevel.Low) return 1;
            return 0;
        }

        if (info.intent == EnemyIntent.Defend)
        {
            if (info.level == EnemyIntentLevel.High) return 2;
            if (info.level == EnemyIntentLevel.Low) return 1;
            return 0;
        }

        // 强化正面/负面和未知意图不用圆点区分档位，占位字或图片本身已经能区分。
        return 0;
    }

    /// <summary>
    /// 返回某种意图信息对应的美术图片。没有拖入图片时返回 null。
    /// 调用时机：ApplyIntentIconVisual 里调用。
    /// 参数 info：意图信息（含大类、档位、强化目标）。返回值：拖入的 Sprite，没有则为 null。
    /// 为什么按档位分不同字段：攻击三档、防御两档、强化正面/负面各一张，以后每张图拖进对应字段即可。
    /// </summary>
    Sprite GetIntentSprite(EnemyIntentInfo info)
    {
        if (info == null)
        {
            return unknownIntentSprite;
        }

        switch (info.intent)
        {
            case EnemyIntent.Attack:
                if (info.level == EnemyIntentLevel.High) return attackIntentHighSprite;
                if (info.level == EnemyIntentLevel.Mid) return attackIntentMidSprite;
                return attackIntentLowSprite;
            case EnemyIntent.Defend:
                return info.level == EnemyIntentLevel.High ? defendIntentHighSprite : defendIntentLowSprite;
            case EnemyIntent.Buff:
                return info.buffTarget == EnemyActionTarget.Player ? buffPlayerIntentSprite : buffSelfIntentSprite;
            case EnemyIntent.Summon:
                // 第 13 步：召唤意图暂时用未知意图的问号图标显示。
                return unknownIntentSprite;
            default:
                return unknownIntentSprite;
        }
    }

    /// <summary>
    /// 返回意图对应的占位颜色。攻击红（按档位分浅/中/深）、防御蓝（按档位分浅/深）、
    /// 强化给自己亮黄、削弱玩家暗黄、未知灰。
    /// 参数 info：意图信息。返回值：颜色。
    /// 为什么用颜色深浅区分档位：规则要求意图用图标表示、不显示数值，没有美术图时用颜色深浅加圆点是最直观的占位方式。
    /// </summary>
    Color GetIntentColor(EnemyIntentInfo info)
    {
        if (info == null)
        {
            return UnknownIconColor;
        }

        switch (info.intent)
        {
            case EnemyIntent.Attack:
                if (info.level == EnemyIntentLevel.High) return AttackIconColorHigh;
                if (info.level == EnemyIntentLevel.Mid) return AttackIconColorMid;
                return AttackIconColorLow;
            case EnemyIntent.Defend:
                return info.level == EnemyIntentLevel.High ? DefendIconColorHigh : DefendIconColorLow;
            case EnemyIntent.Buff:
                return info.buffTarget == EnemyActionTarget.Player ? DebuffIconColor : BuffIconColor;
            case EnemyIntent.Summon:
                // 第 13 步：召唤意图用问号占位色。
                return UnknownIconColor;
            default:
                return UnknownIconColor;
        }
    }

    /// <summary>
    /// 返回意图图标上的一个短字。攻击“攻”、防御“防”、强化给自己“强”、削弱玩家“弱”、未知“?”。
    /// 参数 info：意图信息。返回值：一个汉字或问号。
    /// </summary>
    string GetIntentShortName(EnemyIntentInfo info)
    {
        if (info == null)
        {
            return "?";
        }

        switch (info.intent)
        {
            case EnemyIntent.Attack:
                return "攻";
            case EnemyIntent.Defend:
                return "防";
            case EnemyIntent.Buff:
                return info.buffTarget == EnemyActionTarget.Player ? "弱" : "强";
            case EnemyIntent.Summon:
                // 第 13 步：召唤意图的占位字是问号。
                return "?";
            default:
                return "?";
        }
    }

    /// <summary>
    /// 按怪物数量把小面板横着居中排开。
    /// 调用时机：RefreshEnemyArea 的最后调用。
    /// 参数 enemyCount：当前怪物数量。最多三个。
    /// 为什么手动算位置而不用布局组：数量变少时要保证仍然居中，手动算总宽和起点更直观。
    /// </summary>
    void LayoutEnemySlots(int enemyCount)
    {
        if (enemyCount == 0)
        {
            return;
        }

        float step = EnemySlotWidth + EnemySlotSpacing;
        float totalWidth = enemyCount * EnemySlotWidth + (enemyCount - 1) * EnemySlotSpacing;
        float startX = -totalWidth / 2f + EnemySlotWidth / 2f;

        for (int i = 0; i < enemyCount && i < enemyArea.childCount; i++)
        {
            RectTransform slot = enemyArea.GetChild(i) as RectTransform;
            if (slot == null)
            {
                continue;
            }

            slot.anchoredPosition = new Vector2(startX + i * step, 0f);
        }
    }

    /// <summary>
    /// 点“抽牌堆”按钮，弹出抽牌堆的内容页面。
    /// 调用时机：抽牌堆按钮被点击时，由按钮事件调用。
    /// 没有参数，也没有返回值。副作用：打开弹窗。
    /// </summary>
    void OnDrawPileClicked()
    {
        ShowPile("待抽程序堆", battleManager.drawPile);
    }

    /// <summary>
    /// 点“弃牌堆”按钮，弹出弃牌堆的内容页面。
    /// 调用时机：弃牌堆按钮被点击时，由按钮事件调用。
    /// 没有参数，也没有返回值。副作用：打开弹窗。
    /// </summary>
    void OnDiscardPileClicked()
    {
        ShowPile("弃置程序堆", battleManager.discardPile);
    }

    /// <summary>
    /// 打开一个牌堆的弹窗，列出里面每种卡各有几张。
    /// 调用时机：点了抽牌堆或弃牌堆按钮后调用。
    /// 参数 title：弹窗标题，例如“抽牌堆”。参数 cards：要显示的牌堆（牌实例列表，第 12 步起牌堆改存 CardInstance）。
    /// 副作用：弹窗显示出来。
    /// 为什么只按种类计数、不显示顺序：抽牌堆的顺序等于之后会抽到什么，显示出来会让玩家提前知道，所以只显示数量。
    /// </summary>
    void ShowPile(string title, List<CardInstance> cards)
    {
        pilePopupText.text = title + "（共 " + cards.Count + " 张）\n\n" + BuildGroupedNames(cards);
        pilePopupRoot.SetActive(true);
    }

    /// <summary>
    /// 把一组牌实例按名字归类，每种卡一行，后面跟着张数。
    /// 调用时机：ShowPile 里调用。
    /// 参数 cards：要归类的牌实例。返回值：多行文字。没有卡时返回“（空）”。
    /// 为什么按名字归类：同名的卡在界面上只需要看到数量，不需要一张张列出来。
    /// </summary>
    string BuildGroupedNames(List<CardInstance> cards)
    {
        if (cards.Count == 0)
        {
            return "（空）";
        }

        List<string> names = new List<string>();
        Dictionary<string, int> counts = new Dictionary<string, int>();

        foreach (CardInstance instance in cards)
        {
            CardData card = instance != null ? instance.data : null;
            if (card == null)
            {
                continue;
            }

            string name = card.cardName;
            if (!counts.ContainsKey(name))
            {
                counts[name] = 0;
                names.Add(name);
            }

            counts[name]++;
        }

        List<string> lines = new List<string>();
        foreach (string name in names)
        {
            lines.Add(name + " × " + counts[name]);
        }

        return string.Join("\n", lines);
    }

    /// <summary>
    /// 关闭牌堆弹窗。
    /// 调用时机：点弹窗里的“关闭”按钮时，由按钮事件调用。
    /// 没有参数，也没有返回值。副作用：弹窗隐藏。
    /// </summary>
    void OnPopupCloseClicked()
    {
        pilePopupRoot.SetActive(false);
    }

    /// <summary>
    /// 点“结束回合”按钮，把结束回合的请求交给 BattleManager。
    /// 调用时机：结束回合按钮被点击时，由按钮事件调用。
    /// 没有参数，也没有返回值。副作用：BattleManager 会进行回合结束的流程。
    /// 为什么只做转交：是否能结束、结束后怎么走，都由 BattleManager 决定，界面不替它做判断。
    /// </summary>
    void OnEndTurnClicked()
    {
        battleManager.EndPlayerTurn();
    }

    /// <summary>
    /// 生成一个按钮：背景、点击事件和中间的文字都在这里一次做好。
    /// 调用时机：生成手牌按钮、牌堆按钮和弹窗按钮时调用。
    /// 参数 parent：按钮放在哪个物体下面。参数 label：按钮上的文字。参数 onClick：点击后要做的事。
    /// 参数 width、height：按钮的宽和高。参数 labelText：输出参数，返回按钮上文字的组件，方便之后修改文字。
    /// 返回值：生成好的按钮。
    /// </summary>
    Button CreateButton(Transform parent, string label, UnityAction onClick, float width, float height, out Text labelText)
    {
        GameObject buttonObject = new GameObject("Button", typeof(RectTransform), typeof(Image), typeof(Button));
        buttonObject.transform.SetParent(parent, false);

        RectTransform rect = buttonObject.GetComponent<RectTransform>();
        rect.sizeDelta = new Vector2(width, height);

        Image image = buttonObject.GetComponent<Image>();
        image.color = new Color(0.16f, 0.32f, 0.45f, 1f);

        Button button = buttonObject.GetComponent<Button>();
        button.targetGraphic = image;
        button.onClick.AddListener(onClick);

        labelText = CreateText(buttonObject.transform, label, 22, TextAnchor.MiddleCenter);
        StretchInside(labelText.rectTransform);

        return button;
    }

    /// <summary>
    /// 用 CardFaceBuilder 拼出一张带卡面的按钮（方案 B：卡图 + 品质基底 + 名字 + 两颗菱形费用）。
    /// 调用时机：RebuildHandIfChanged 生成手牌按钮时调用。
    /// 参数 parent：按钮放在哪个父物体下；card：要显示的卡牌；width/height：按钮尺寸；onClick：点击后的回调。
    /// 返回值：生成好的按钮（按钮自己的 Image 透明，只负责接收点击；卡面绘制在子物体 CardFace 里）。
    /// 为什么按钮本身要透明 Image：卡面有透明窗口，按钮底色如果还在会把窗口挡住。
    /// </summary>
    Button CreateCardFaceButton(Transform parent, CardData card, float width, float height, UnityAction onClick)
    {
        GameObject buttonObject = new GameObject("CardButton", typeof(RectTransform), typeof(Image), typeof(Button));
        buttonObject.transform.SetParent(parent, false);

        RectTransform rect = buttonObject.GetComponent<RectTransform>();
        rect.sizeDelta = new Vector2(width, height);

        Image image = buttonObject.GetComponent<Image>();
        // 按钮底板完全透明（alpha=0 但仍接收射线），卡面由 CardFace 叠在上面绘制。
        image.color = new Color(1f, 1f, 1f, 0f);

        Button button = buttonObject.GetComponent<Button>();
        button.targetGraphic = image;
        button.onClick.AddListener(onClick);

        CardFaceBuilder.BuildCardFace(buttonObject.transform, card, width, height, GetFontForText(), false);

        return button;
    }

    /// <summary>
    /// 生成一段文字。字体用 chineseFont，没有就用 Unity 自带字体（中文可能显示不出来）。
    /// 调用时机：生成按钮文字和弹窗文字时调用。
    /// 参数 parent：文字放在哪个物体下面。参数 content：文字内容。参数 fontSize：字号。参数 alignment：对齐方式。
    /// 返回值：生成好的文字组件。
    /// </summary>
    Text CreateText(Transform parent, string content, int fontSize, TextAnchor alignment)
    {
        GameObject textObject = new GameObject("Text", typeof(RectTransform));
        textObject.transform.SetParent(parent, false);

        Text text = textObject.AddComponent<Text>();
        text.font = GetFontForText();
        text.text = content;
        text.fontSize = fontSize;
        text.alignment = alignment;
        text.color = Color.white;
        text.horizontalOverflow = HorizontalWrapMode.Wrap;
        text.verticalOverflow = VerticalWrapMode.Overflow;

        return text;
    }

    /// <summary>
    /// 生成一段直接放在 Canvas 上、位置由参数决定的文字，用来补齐场景里没有的数值文字。
    /// 调用时机：CreateMissingStatusTexts 里调用。
    /// 参数 objectName：物体名字。参数 anchor、pivot：锚点和中心点。参数 anchoredPosition：位置。参数 size：宽和高。参数 alignment：对齐方式。
    /// 返回值：生成好的文字组件。
    /// </summary>
    Text CreateFloatingText(string objectName, Vector2 anchor, Vector2 pivot, Vector2 anchoredPosition, Vector2 size, TextAnchor alignment)
    {
        GameObject textObject = new GameObject(objectName, typeof(RectTransform));
        textObject.transform.SetParent(transform, false);

        RectTransform rect = textObject.GetComponent<RectTransform>();
        rect.anchorMin = anchor;
        rect.anchorMax = anchor;
        rect.pivot = pivot;
        rect.anchoredPosition = anchoredPosition;
        rect.sizeDelta = size;

        Text text = textObject.AddComponent<Text>();
        text.font = GetFontForText();
        text.text = "";
        text.fontSize = 22;
        text.alignment = alignment;
        text.color = Color.white;
        text.horizontalOverflow = HorizontalWrapMode.Wrap;
        text.verticalOverflow = VerticalWrapMode.Overflow;

        return text;
    }

    /// <summary>
    /// 取运行时生成文字用的统一字体。项目永久规则要求所有文字都用 SIMHEI，
    /// 所以这里优先检查拖入的 chineseFont 是不是 SIMHEI，不是就交给 GameFonts.GetFont 去场景里找；
    /// 找不到 SIMHEI 时由 GameFonts 打红色错误日志，不再悄悄退回内置字体而不报错。
    /// 调用时机：CreateText、CreateFloatingText 和 BindEndTurnButton 里调用。
    /// 返回值：SIMHEI 字体（极端情况下返回内置字体兜底，但一定伴随错误日志）。
    /// </summary>
    Font GetFontForText()
    {
        return GameFonts.GetFont(chineseFont);
    }

    /// <summary>
    /// 生成一个铺满父物体的半透明面板，用作背景或弹窗底色。
    /// 调用时机：生成弹窗根物体时调用。
    /// 参数 objectName：物体名字。参数 parent：放在哪个物体下面。参数 color：颜色。
    /// 返回值：生成好的面板物体。
    /// </summary>
    GameObject CreateStretchedPanel(string objectName, Transform parent, Color color)
    {
        GameObject panel = new GameObject(objectName, typeof(RectTransform), typeof(Image));
        panel.transform.SetParent(parent, false);

        RectTransform rect = panel.GetComponent<RectTransform>();
        StretchInside(rect);

        panel.GetComponent<Image>().color = color;
        return panel;
    }

    /// <summary>
    /// 给失败或通关弹窗铺一层背景图：有拖入背景图就铺满整屏并在上面盖一层半透明暗色，没有图片时什么都不做（沿用弹窗自身的深色底）。
    /// 无论是否拖入背景图都会铺满；如果 resultPopupBackground 有值，就在深色底上再加一张全屏背景图和一层半透明暗色遮罩（两者都不接收点击），没值时就只是原本的纯深色底。
    /// 调用时机：CreateDefeatPopup 和 CreateVictoryPopup 刚开始时各调用一次。
    /// 参数 popupRoot：弹窗的根物体。图片和遮罩会被放在它的最前面，这样它们排在标题和按钮的下面（先画的在底层）。
    /// 为什么要在图上盖一层暗色：背景图可能很亮或者细节很多，不压暗的话文字会看不清。
    /// </summary>
    void CreateResultPopupBackground(GameObject popupRoot)
    {
        if (resultPopupBackground == null)
        {
            return;
        }

        // 背景图：铺满弹窗，铺满整个屏幕，不保持比例拉伸也能铺满，避免两侧留黑边。
        GameObject imageObject = new GameObject("BackgroundImage", typeof(RectTransform), typeof(Image));
        imageObject.transform.SetParent(popupRoot.transform, false);
        StretchInside(imageObject.GetComponent<RectTransform>());

        Image backgroundImage = imageObject.GetComponent<Image>();
        backgroundImage.sprite = resultPopupBackground;
        backgroundImage.preserveAspect = false;
        backgroundImage.color = Color.white;
        // 背景图不接收点击，避免干扰弹窗里按钮的点击；真正拦截点击的是弹窗自身那块不透明底色。
        backgroundImage.raycastTarget = false;

        // 暗色遮罩：盖在背景图上面、标题和按钮下面。alpha 0.55 既能看到图，也能看清字。
        GameObject overlayObject = new GameObject("BackgroundOverlay", typeof(RectTransform), typeof(Image));
        overlayObject.transform.SetParent(popupRoot.transform, false);
        StretchInside(overlayObject.GetComponent<RectTransform>());

        Image overlayImage = overlayObject.GetComponent<Image>();
        overlayImage.color = new Color(0.02f, 0.03f, 0.06f, 0.55f);
        overlayImage.raycastTarget = false;
    }

    /// <summary>
    /// 生成一个放在父物体正中间、大小固定的面板，用作弹窗的主体。
    /// 调用时机：生成弹窗主体时调用。
    /// 参数 objectName：物体名字。参数 parent：放在哪个物体下面。参数 color：颜色。参数 size：宽和高。
    /// 返回值：生成好的面板物体。
    /// </summary>
    GameObject CreateCenteredPanel(string objectName, Transform parent, Color color, Vector2 size)
    {
        GameObject panel = new GameObject(objectName, typeof(RectTransform), typeof(Image));
        panel.transform.SetParent(parent, false);

        RectTransform rect = panel.GetComponent<RectTransform>();
        rect.anchorMin = new Vector2(0.5f, 0.5f);
        rect.anchorMax = new Vector2(0.5f, 0.5f);
        rect.pivot = new Vector2(0.5f, 0.5f);
        rect.sizeDelta = size;
        rect.anchoredPosition = Vector2.zero;

        panel.GetComponent<Image>().color = color;
        return panel;
    }

    /// <summary>
    /// 让一个 RectTransform 铺满父物体，四边都不留空隙。
    /// 调用时机：生成需要铺满的物体时调用。
    /// 参数 rect：要设置的 RectTransform。
    /// 为什么要这样设：按钮的文字要铺满按钮，点击区域和文字位置才会一起对齐。
    /// </summary>
    void StretchInside(RectTransform rect)
    {
        rect.anchorMin = Vector2.zero;
        rect.anchorMax = Vector2.one;
        rect.offsetMin = Vector2.zero;
        rect.offsetMax = Vector2.zero;
    }
}
