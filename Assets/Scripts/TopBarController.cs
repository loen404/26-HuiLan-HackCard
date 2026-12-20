using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;

/// <summary>
/// 共享功能行控制器。挂在共享功能行预制体（Assets/Prefabs/TopBar.prefab）的根物体上。
/// 功能行固定在屏幕最顶端，是一条不透明的深色横条，从左到右分别是：
/// 当前位置文字（例如“一区 第3层”）、玩家生命（“生命 62 / 75”）、警戒值（“警戒 12 / 100”）、
/// 信用点（“信用点 0”，浅黄色，所有界面都显示）、
/// 右侧的“设置”按钮和“背包”按钮。
/// 地图、战斗、奖励、事件、休息这五个界面共用同一个预制体，每个场景里各放一份。
///
/// 和哪些脚本配合：
///   GameManager（读取 currentNode / 地图进度来拼出当前位置文字）；
///   BattleUITest（战斗失败或通关弹窗显示时调用 SetVisible(false) 把功能行藏起来）；
///   第 2 步的共享设置弹窗、第 4 步的只读背包面板会通过 onSettingsClicked / onBackpackClicked 接上。
/// 这个脚本只负责显示和把按钮点击转交出去，不负责具体的设置或背包逻辑。
/// </summary>
public class TopBarController : MonoBehaviour
{
    [Header("显示内容")]

    [Tooltip("左侧显示当前位置的文字，例如“一区 第3层”。")]
    public Text locationText;

    [Tooltip("勾选：显示地图当前可进入的层数（MapScene 用）。不勾选：显示 GameManager.currentNode 记下的当前节点（战斗/奖励/休息用），没有记录时退回地图进度。")]
    public bool showMapProgress = false;

    [Tooltip("各区域的中文名，下标 0 对应区域 1。顺序要和 MapUIController 里的 sectorChineseNames 保持一致。")]
    public string[] sectorChineseNames = { "一区", "二区", "三区" };

    [Tooltip("顶栏上显示玩家生命的文字，例如“生命 62 / 75”。非战斗界面显示，战斗界面隐藏。")]
    public Text healthText;

    [Tooltip("是否在顶栏显示玩家生命。非战斗界面勾选；战斗场景里左上角已经有血量文字，这里取消勾选避免重复显示。")]
    public bool showHealth = true;

    [Tooltip("顶栏上显示警戒值的文字，例如“警戒 12 / 100”。非战斗界面和战斗界面都显示，文字用红色突出。")]
    public Text threatText;

    [Tooltip("是否在顶栏显示警戒值。所有界面都显示（包括战斗界面），一般保持勾选即可。")]
    public bool showThreat = true;

    [Tooltip("顶栏上显示信用点的文字，例如“信用点 120”。浅黄色，所有界面（包括战斗界面）都显示。")]
    public Text creditText;

    [Tooltip("是否在顶栏显示信用点。默认勾选，战斗界面也不隐藏，一般保持勾选即可。")]
    public bool showCredit = true;

    [Header("按钮")]

    [Tooltip("右上角的设置按钮。点击后触发 onSettingsClicked，由共享设置弹窗接管。")]
    public Button settingsButton;

    [Tooltip("右上角的背包按钮。点击后触发 onBackpackClicked，由只读背包面板接管。")]
    public Button backpackButton;

    [Header("点击事件（留给设置弹窗、背包面板接入）")]

    [Tooltip("点击设置按钮时触发。第 2 步接入共享设置弹窗。")]
    public UnityEvent onSettingsClicked = new UnityEvent();

    [Tooltip("点击背包按钮时触发。第 4 步接入只读背包面板。")]
    public UnityEvent onBackpackClicked = new UnityEvent();

    /// <summary>
    /// 物体激活时 Unity 自动调用一次。如果 Inspector 里有引用没接上，按子物体名字兜底找回来。
    /// 调用时机：预制体实例被激活时，早于 Start。
    /// 没有参数，也没有返回值。副作用：可能补上 locationText、settingsButton、backpackButton 的引用。
    /// 为什么要兜底找：预制体正常都会接好，但如果在场景里被手动改坏，按名字找一次比直接空引用崩溃好排查。
    /// </summary>
    void Awake()
    {
        if (locationText == null)
        {
            Transform found = transform.Find("LocationText");
            if (found != null)
            {
                locationText = found.GetComponent<Text>();
            }
        }

        if (healthText == null)
        {
            Transform found = transform.Find("HealthText");
            if (found != null)
            {
                healthText = found.GetComponent<Text>();
            }
        }

        if (threatText == null)
        {
            Transform found = transform.Find("ThreatText");
            if (found != null)
            {
                threatText = found.GetComponent<Text>();
            }
        }

        if (creditText == null)
        {
            Transform found = transform.Find("CreditText");
            if (found != null)
            {
                creditText = found.GetComponent<Text>();
            }
        }

        if (settingsButton == null)
        {
            Transform found = transform.Find("SettingsButton");
            if (found != null)
            {
                settingsButton = found.GetComponent<Button>();
            }
        }

        if (backpackButton == null)
        {
            Transform found = transform.Find("BackpackButton");
            if (found != null)
            {
                backpackButton = found.GetComponent<Button>();
            }
        }
    }

    /// <summary>
    /// 场景开始时 Unity 自动调用一次。给设置和背包按钮绑定点击事件，并先刷新一次当前位置。
    /// 调用时机：所有脚本的 Awake 都执行完之后，早于第一帧 Update。
    /// 没有参数，也没有返回值。副作用：给按钮添加监听，修改 locationText 的文字。
    /// 为什么绑定放在 Start 而不是 Awake：别的脚本可能在 Awake 里先给 onSettingsClicked 加监听，
    /// 这里只负责按钮点击转发，不受影响；Start 执行时 GameManager 也已经准备好了。
    /// </summary>
    void Start()
    {
        if (settingsButton != null)
        {
            settingsButton.onClick.AddListener(OnSettingsButtonClicked);
        }

        if (backpackButton != null)
        {
            backpackButton.onClick.AddListener(OnBackpackButtonClicked);
        }

        RefreshLocationText();
        RefreshHealthText();
        RefreshThreatText();
        RefreshCreditText();
    }

    /// <summary>
    /// 每帧调用一次，刷新当前位置文字、生命文字、警戒文字和信用点文字。
    /// 调用时机：Unity 每帧自动调用。
    /// 没有参数，也没有返回值。只在文字真的变化时才写入，避免无意义地重复刷新 UI。
    /// </summary>
    void Update()
    {
        RefreshLocationText();
        RefreshHealthText();
        RefreshThreatText();
        RefreshCreditText();
    }

    /// <summary>
    /// 根据 GameManager 里跨场景保存的本局生命刷新顶栏血量文字，例如“生命 62 / 75”。
    /// 调用时机：Start 和每帧 Update。
    /// 没有参数，也没有返回值。副作用：修改 healthText 的文字和显隐。
    /// 为什么战斗场景不显示：战斗界面左上角已经有“生命：当前 / 上限 护盾：…”的完整数值，顶栏再显示一遍会重复，
    /// 所以用 showHealth 开关控制，战斗场景实例在 Inspector 里关掉它。
    /// 为什么没有 GameManager 时显示占位：直接打开场景测试时可能没有全局数据，显示占位而不是报空引用。
    /// </summary>
    void RefreshHealthText()
    {
        if (healthText == null)
        {
            return;
        }

        bool shouldShow = showHealth;
        if (healthText.gameObject.activeSelf != shouldShow)
        {
            healthText.gameObject.SetActive(shouldShow);
        }

        if (!shouldShow)
        {
            return;
        }

        string text;
        if (GameManager.Instance == null)
        {
            text = "生命 -- / --";
        }
        else
        {
            text = "生命 " + GameManager.Instance.playerCurrentHealth + " / " + GameManager.Instance.playerMaxHealth;
        }

        if (healthText.text != text)
        {
            healthText.text = text;
        }
    }

    /// <summary>
    /// 根据 GameManager 里跨场景保存的本局警戒值刷新顶栏警戒文字，例如“警戒 12 / 100”。
    /// 调用时机：Start 和每帧 Update。
    /// 没有参数，也没有返回值。副作用：修改 threatText 的文字和显隐。
    /// 为什么用 showThreat 开关控制：警戒值在地图、事件、休息、奖励和战斗界面都要随时能看到，
    /// 所以默认显示、所有场景实例都保持勾选；保留这个开关只是为了以后想单独隐藏某个界面时不用改代码。
    /// 为什么没有 GameManager 时显示占位：直接打开场景测试时可能没有全局数据，显示占位而不是报空引用。
    /// </summary>
    void RefreshThreatText()
    {
        if (threatText == null)
        {
            return;
        }

        bool shouldShow = showThreat;
        if (threatText.gameObject.activeSelf != shouldShow)
        {
            threatText.gameObject.SetActive(shouldShow);
        }

        if (!shouldShow)
        {
            return;
        }

        string text;
        if (GameManager.Instance == null)
        {
            text = "警戒 -- / " + GameManager.ThreatMax;
        }
        else
        {
            text = "警戒 " + GameManager.Instance.threat + " / " + GameManager.ThreatMax;
        }

        if (threatText.text != text)
        {
            threatText.text = text;
        }
    }

    /// <summary>
    /// 根据 GameManager 里跨场景保存的信用点刷新顶栏信用点文字，例如“信用点 120”。
    /// 调用时机：Start 和每帧 Update。
    /// 没有参数，也没有返回值。副作用：修改 creditText 的文字和显隐。
    /// 为什么所有界面都显示（包括战斗界面）：设计者要求战斗中也不隐藏信用点，方便随时看到自己有多少钱；
    /// 颜色在预制体里已经设成浅黄色，这里只负责改文字。
    /// 为什么没有 GameManager 时显示占位：直接打开场景测试时可能没有全局数据，显示占位而不是报空引用。
    /// </summary>
    void RefreshCreditText()
    {
        if (creditText == null)
        {
            return;
        }

        bool shouldShow = showCredit;
        if (creditText.gameObject.activeSelf != shouldShow)
        {
            creditText.gameObject.SetActive(shouldShow);
        }

        if (!shouldShow)
        {
            return;
        }

        string text;
        if (GameManager.Instance == null)
        {
            text = "信用点 --";
        }
        else
        {
            text = "信用点 " + GameManager.Instance.Credits;
        }

        if (creditText.text != text)
        {
            creditText.text = text;
        }
    }

    /// <summary>
    /// 根据当前场景的类型计算并显示“一区 第3层”这样的当前位置。
    /// 调用时机：Start 和每帧 Update。
    /// 没有参数，也没有返回值。副作用：修改 locationText.text。
    /// 为什么 MapScene 看地图进度、其他场景看 currentNode：
    /// 战斗胜利后地图进度已经推进到下一层，但奖励面板还在展示刚才打过的这一层；
    /// 奖励界面如果也读地图进度会显示成下一层，所以战斗/奖励/休息统一读进入节点时记下的 currentNode。
    /// GameManager 为空时显示空字符串；currentNode 为空时退回地图进度，避免直接进场景测试时报错。
    /// </summary>
    void RefreshLocationText()
    {
        if (locationText == null)
        {
            return;
        }

        if (GameManager.Instance == null)
        {
            locationText.text = "";
            return;
        }

        int sector = GameManager.Instance.currentSector;
        int floor = GameManager.Instance.currentFloorInSector;

        if (!showMapProgress)
        {
            MapNode node = GameManager.Instance.currentNode;
            if (node != null)
            {
                sector = node.sector;
                floor = node.floorInSector;
            }
        }

        string text = GetSectorName(sector) + " 第" + floor + "层";
        if (locationText.text != text)
        {
            locationText.text = text;
        }
    }

    /// <summary>
    /// 把区域编号换成中文名“一区/二区/三区”。
    /// 参数 sector：区域编号，从 1 开始。返回值：对应的中文名；编号越界或数组为空时返回“未知区域”。
    /// 为什么要判断范围：区域编号理论上只有 1 到 3，但万一以后场景里数组被改短，这里避免数组越界报错。
    /// </summary>
    string GetSectorName(int sector)
    {
        if (sectorChineseNames == null || sector < 1 || sector > sectorChineseNames.Length)
        {
            return "未知区域";
        }

        return sectorChineseNames[sector - 1];
    }

    /// <summary>
    /// 设置按钮被点击时调用。触发 onSettingsClicked，让接入的共享设置弹窗把面板打开。
    /// 调用时机：玩家点击功能行右侧的“设置”按钮。
    /// 没有参数，也没有返回值。副作用：执行 onSettingsClicked 上绑定的所有监听。
    /// 为什么用 UnityEvent：第 2 步才做共享设置弹窗，功能行先把入口留好，
    /// 到时候只要给这个事件加监听或拖引用就能接上，不用改本脚本。
    /// </summary>
    public void OnSettingsButtonClicked()
    {
        if (onSettingsClicked != null)
        {
            onSettingsClicked.Invoke();
        }

        // 打开共享设置弹窗。弹窗自己会处理“返回”“放弃这场游戏”“暂时退出游戏”，
        // 所以这里只负责找到当前场景的 Canvas 和中文字体，把它弹出来。
        Canvas canvas = GetComponentInParent<Canvas>();
        if (canvas == null)
        {
            // 如果顶栏物体本身在 Canvas 外面（一般不会），就退而求其次找场景里任意一个 Canvas。
            canvas = FindObjectOfType<Canvas>();
        }

        // 项目永久规则：所有文字统一用 SIMHEI 字体，统一交给 GameFonts 获取，避免顶栏预制体里字体没换时弹窗跟着用错字体。
        Font font = GameFonts.GetFont(locationText != null ? locationText.font : null);

        SettingsPopupController.Open(canvas, font);
    }

    /// <summary>
    /// 背包按钮被点击时调用。触发 onBackpackClicked，让接入的只读背包面板打开。
    /// 调用时机：玩家点击功能行右侧的“背包”按钮。
    /// 没有参数，也没有返回值。副作用：执行 onBackpackClicked 上绑定的所有监听；
    /// 并找到当前场景的 Canvas 和中文字体，把只读背包面板弹出来（和设置按钮一样由面板自己动态生成界面）。
    /// 为什么背包面板要像设置弹窗那样动态生成：五个界面共用同一个顶栏预制体，
    /// 由顶栏统一负责创建面板，任何场景里点背包都能用，不需要每个场景单独摆一份背包界面。
    /// </summary>
    public void OnBackpackButtonClicked()
    {
        if (onBackpackClicked != null)
        {
            onBackpackClicked.Invoke();
        }

        // 找当前场景的 Canvas：优先用顶栏自己的父级 Canvas，找不到再退而求其次找场景里任意一个 Canvas。
        Canvas canvas = GetComponentInParent<Canvas>();
        if (canvas == null)
        {
            canvas = FindObjectOfType<Canvas>();
        }

        // 字体沿用统一中文字体 SIMHEI，交给 GameFonts 保证不会误用旧字体。
        Font font = GameFonts.GetFont(locationText != null ? locationText.font : null);

        BackpackPanelController.Open(canvas, font);
    }

    /// <summary>
    /// 显示或隐藏整条功能行。
    /// 调用时机：战斗失败弹窗、通关弹窗显示时由 BattleUITest 调用，传入 false。
    /// 参数 visible：true 显示，false 隐藏。
    /// 没有返回值。副作用：切换功能行根物体的激活状态。
    /// 为什么要整个物体隐藏：规则要求失败/通关界面不显示功能行，整条藏掉也能防止误点上面的按钮。
    /// </summary>
    public void SetVisible(bool visible)
    {
        if (gameObject.activeSelf != visible)
        {
            gameObject.SetActive(visible);
        }
    }

    /// <summary>
    /// 物体销毁时取消按钮监听，避免残留的回调指向已经销毁的物体。
    /// 调用时机：切换场景或删除功能行时，Unity 自动调用。
    /// </summary>
    void OnDestroy()
    {
        if (settingsButton != null)
        {
            settingsButton.onClick.RemoveListener(OnSettingsButtonClicked);
        }

        if (backpackButton != null)
        {
            backpackButton.onClick.RemoveListener(OnBackpackButtonClicked);
        }
    }
}
