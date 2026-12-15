// ============================================================================
// 这个脚本挂在战斗界面里显示 buff 的文字物体上，负责监听鼠标“移入/移出”事件，
// 把当前人物（玩家或怪物）的 buff 列表交给 BuffTooltipController 显示说明。
// 为什么单独做一个组件：Unity 的鼠标悬停事件（IPointerEnterHandler / IPointerExitHandler）
// 需要挂在一个带 UI 射线检测（例如 Text 组件）的物体上；把逻辑抽出来以后，玩家和每个怪物都能复用同一份代码。
// 和哪些脚本配合：BuffTooltipController（真正负责画说明面板和拼说明文字），
// BattleUITest（生成玩家 buff 文字、怪物 buff 文字时挂上它，并调用 BindPlayer / BindEnemy）。
// ============================================================================

using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

/// <summary>
/// buff 文字悬停触发器。挂在玩家或怪物的 buff 文字上，鼠标停在上面时显示说明，移开隐藏。
/// </summary>
public class BuffHoverTrigger : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler
{
    // 当前这个文字显示的是哪个玩家身上的哪一种 buff。type 为空时表示不限定种类（兜底显示全部）。
    private PlayerStatus boundPlayer;
    private BuffType? boundPlayerType;

    // 当前这个文字显示的是哪个怪物身上的哪一种 buff。每个怪物小面板的每一行 buff 各有一个触发器。
    private EnemyStatus boundEnemy;
    private BuffType? boundEnemyType;

    // 鼠标现在是不是停在这个文字上。停在上面时 Update 会持续刷新说明，保证层数变化能实时反映。
    private bool isHovering;

    /// <summary>
    /// 把触发器绑定到玩家身上，之后悬停显示的说明会读取这个玩家当前的 buff 列表。
    /// 调用时机：BattleUITest 创建/找到玩家 buff 文字后调用一次。
    /// 参数 playerStatus：玩家状态组件，可以为 null（那样悬停只显示“当前没有 buff”）。
    /// 没有返回值。副作用：覆盖绑定的玩家并把绑定的怪物清空，保证一个触发器只对应一方。
    /// </summary>
    public void BindPlayer(PlayerStatus playerStatus)
    {
        BindPlayer(playerStatus, null);
    }

    /// <summary>
    /// 把触发器绑定到玩家身上的某一种 buff。鼠标停在对应行时只显示这一种 buff 的说明。
    /// 调用时机：BattleUITest 为玩家每种 buff 生成单独一行文字时调用。
    /// 参数 playerStatus：玩家状态组件。参数 type：这一行对应的 buff 种类，传 null 表示显示玩家全部 buff（兜底用）。
    /// 没有返回值。副作用：设置绑定的玩家和 buff 种类，并清空绑定的怪物。
    /// </summary>
    public void BindPlayer(PlayerStatus playerStatus, BuffType? type)
    {
        boundPlayer = playerStatus;
        boundPlayerType = type;
        boundEnemy = null;
        boundEnemyType = null;
    }

    /// <summary>
    /// 把触发器绑定到怪物身上（不限定种类，兜底显示怪物全部 buff）。
    /// 调用时机：兼容旧调用方式。
    /// 参数 enemyStatus：怪物状态组件，可以为 null。
    /// 没有返回值。副作用：覆盖绑定的怪物并把绑定的玩家清空。
    /// </summary>
    public void BindEnemy(EnemyStatus enemyStatus)
    {
        BindEnemy(enemyStatus, null);
    }

    /// <summary>
    /// 把触发器绑定到怪物身上的某一种 buff。鼠标停在对应行时只显示这一种 buff 的说明。
    /// 调用时机：BattleUITest 每帧刷新怪物小面板的每一行 buff 文字时调用。
    /// 参数 enemyStatus：怪物状态组件。参数 type：这一行对应的 buff 种类，传 null 表示显示怪物全部 buff。
    /// 没有返回值。副作用：设置绑定的怪物和 buff 种类，并清空绑定的玩家。
    /// </summary>
    public void BindEnemy(EnemyStatus enemyStatus, BuffType? type)
    {
        boundEnemy = enemyStatus;
        boundEnemyType = type;
        boundPlayer = null;
        boundPlayerType = null;
    }

    /// <summary>
    /// 鼠标移进 buff 文字时 Unity 自动调用。开始悬停状态并立刻显示说明。
    /// 调用时机：鼠标指针进入这个 UI 文字的可点击/可检测区域时。
    /// 参数 eventData：Unity 的指针事件数据，这里不需要用到。
    /// 副作用：通过 BuffTooltipController 显示说明面板。
    /// </summary>
    public void OnPointerEnter(PointerEventData eventData)
    {
        isHovering = true;
        RefreshTooltip();
    }

    /// <summary>
    /// 鼠标移出 buff 文字时 Unity 自动调用。结束悬停状态并隐藏说明面板。
    /// 调用时机：鼠标指针离开这个 UI 文字区域时。
    /// 参数 eventData：Unity 的指针事件数据，这里不需要用到。
    /// 副作用：隐藏 BuffTooltipController 的说明面板。
    /// </summary>
    public void OnPointerExit(PointerEventData eventData)
    {
        isHovering = false;
        BuffTooltipController.Hide();
    }

    /// <summary>
    /// 每帧检查：只要鼠标还停在 buff 文字上，就重新拼一遍说明并更新面板位置。
    /// 调用时机：Unity 每帧自动调用。
    /// 为什么每帧刷新：毒会在回合开始时掉层、强化会掉持续时间，悬停期间说明里的“当前 X 层”要实时准确；
    /// 同时让面板跟着鼠标走，鼠标移动时不会停在奇怪的位置。
    /// 副作用：更新说明文字并移动说明面板。
    /// </summary>
    void Update()
    {
        if (!isHovering)
        {
            return;
        }

        // 如果挂着的物体被隐藏或销毁，直接收起说明，避免说明面板留在屏幕上。
        if (!gameObject.activeInHierarchy)
        {
            return;
        }

        RefreshTooltip();
    }

    /// <summary>
    /// 根据当前绑定的玩家或怪物取出 buff 列表，拼出说明并显示在鼠标旁边。
    /// 调用时机：OnPointerEnter 和 Update 悬停期间调用。
    /// 没有参数，也没有返回值。副作用：调用 BuffTooltipController.Show 显示/更新面板。
    /// 为什么找不到 Canvas 就直接返回：说明面板必须挂在 Canvas 下面才能显示，找不到 Canvas 时宁可不显示也不报空引用。
    /// </summary>
    void RefreshTooltip()
    {
        Canvas canvas = GetComponentInParent<Canvas>();
        if (canvas == null)
        {
            return;
        }

        // 从绑定的状态里拿 buff 列表：玩家和怪物只会有一个被绑定，用两个判断兜底。
        // 如果这一行绑定了具体 buff 种类，就只显示那一种的说明；没绑定时才显示全部（兜底）。
        List<BuffEntry> buffs = null;
        string description;
        if (boundPlayer != null)
        {
            buffs = boundPlayer.buffs;
            description = boundPlayerType.HasValue
                ? BuffTooltipController.BuildTypeDescription(buffs, boundPlayerType.Value)
                : BuffTooltipController.BuildDescription(buffs);
        }
        else if (boundEnemy != null)
        {
            buffs = boundEnemy.buffs;
            description = boundEnemyType.HasValue
                ? BuffTooltipController.BuildTypeDescription(buffs, boundEnemyType.Value)
                : BuffTooltipController.BuildDescription(buffs);
        }
        else
        {
            description = BuffTooltipController.BuildDescription(buffs);
        }

        // 字体沿用这段 buff 文字自己的字体，保证说明面板和战斗界面风格一致。
        Font font = null;
        Text selfText = GetComponent<Text>();
        if (selfText != null)
        {
            font = selfText.font;
        }

        BuffTooltipController.Show(canvas, font, description, Input.mousePosition);
    }

    /// <summary>
    /// 物体隐藏或销毁时收起说明面板，避免战斗界面被弹窗盖住后说明面板仍悬在屏幕上。
    /// 调用时机：物体被禁用、场景切换或销毁时 Unity 自动调用。
    /// 没有参数，也没有返回值。副作用：把 isHovering 归位并隐藏 BuffTooltipController。
    /// </summary>
    void OnDisable()
    {
        isHovering = false;
        BuffTooltipController.Hide();
    }
}
