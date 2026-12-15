// ============================================================================
// 这个脚本挂在战斗界面右上角的召唤物小图标上，负责响应鼠标“移入 / 移出 / 点击”。
// 鼠标移上去（悬停）就弹出详情面板；点击可以固定/取消固定详情面板，方便玩家慢慢看。
// 和哪些脚本配合：SummonTooltipController（真正负责显示说明面板），
// BattleUITest（生成每个召唤物小图标时挂上本脚本并调用 Bind 绑定召唤物）。
// ============================================================================

using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

/// <summary>
/// 召唤物图标的悬停/点击触发器。一个图标对应一个召唤物。
/// </summary>
public class SummonIconTrigger : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler, IPointerClickHandler
{
    // 这个图标对应的召唤物数据。
    private SummonUnit boundUnit;

    // 鼠标现在是不是停在这个图标上。
    private bool isHovering;

    // 是否被玩家点击固定显示了。固定后鼠标移开也不隐藏，再点一次取消。
    private bool isPinned;

    /// <summary>
    /// 把触发器绑定到某个召唤物。
    /// 调用时机：BattleUITest 生成或刷新召唤物图标时调用。
    /// 参数 unit：这个图标代表的召唤物，可以为 null。
    /// 没有返回值。副作用：覆盖绑定的召唤物，并刷新一次引用。
    /// </summary>
    public void Bind(SummonUnit unit)
    {
        boundUnit = unit;
    }

    /// <summary>
    /// 鼠标移进召唤物图标时 Unity 自动调用：立刻弹出详情面板。
    /// 调用时机：鼠标指针进入这个图标的 UI 区域时。
    /// 参数 eventData：Unity 的指针事件数据，这里不需要使用。
    /// 副作用：调用 SummonTooltipController.Show 显示详情。
    /// </summary>
    public void OnPointerEnter(PointerEventData eventData)
    {
        isHovering = true;
        RefreshTooltip();
    }

    /// <summary>
    /// 鼠标移出召唤物图标时 Unity 自动调用：如果没有被点击固定，就隐藏详情面板。
    /// 调用时机：鼠标指针离开这个图标的 UI 区域时。
    /// 参数 eventData：Unity 的指针事件数据，这里不需要使用。
    /// 副作用：未固定时调用 SummonTooltipController.Hide。
    /// </summary>
    public void OnPointerExit(PointerEventData eventData)
    {
        isHovering = false;
        if (!isPinned)
        {
            SummonTooltipController.Hide();
        }
    }

    /// <summary>
    /// 鼠标左键点击召唤物图标时 Unity 自动调用：切换“固定显示”状态。
    /// 调用时机：玩家点击这个召唤物图标时。
    /// 参数 eventData：Unity 的指针事件数据，这里不需要使用。
    /// 副作用：固定时显示详情（鼠标移开也不消失），取消固定时隐藏详情。
    /// 为什么要有点击固定：悬停时面板跟着鼠标走，玩家想细看数字时可能手一抖就没了，点击固定更稳。
    /// </summary>
    public void OnPointerClick(PointerEventData eventData)
    {
        isPinned = !isPinned;
        if (isPinned)
        {
            RefreshTooltip();
        }
        else
        {
            SummonTooltipController.Hide();
        }
    }

    /// <summary>
    /// 每帧检查：悬停中或已固定时，刷新详情文字并让面板跟着鼠标走。
    /// 调用时机：Unity 每帧自动调用。
    /// 为什么每帧刷新：召唤物被怪物攻击或行动后生命/剩余行动次数会变化，详情面板要实时显示最新数值。
    /// 副作用：调用 SummonTooltipController.Show 更新面板。
    /// </summary>
    void Update()
    {
        if (!isHovering && !isPinned)
        {
            return;
        }

        if (!gameObject.activeInHierarchy)
        {
            return;
        }

        RefreshTooltip();
    }

    /// <summary>
    /// 根据当前绑定的召唤物和所属 Canvas 刷新详情面板。
    /// 调用时机：OnPointerEnter、OnPointerClick、Update 里调用。
    /// 没有参数，也没有返回值。副作用：调用 SummonTooltipController.Show。
    /// 为什么找不到 Canvas 直接返回：说明面板必须挂在 Canvas 下才能显示，找不到时不显示也不报空引用。
    /// </summary>
    void RefreshTooltip()
    {
        Canvas canvas = GetComponentInParent<Canvas>();
        if (canvas == null)
        {
            return;
        }

        Font font = null;
        Text selfText = GetComponentInChildren<Text>();
        if (selfText != null)
        {
            font = selfText.font;
        }
        // 如果用的是图片（没有占位文字），就退而取 Canvas 下任意一段文字的字体，保证中文能显示。
        if (font == null)
        {
            Text anyText = canvas.GetComponentInChildren<Text>();
            if (anyText != null)
            {
                font = anyText.font;
            }
        }

        SummonTooltipController.Show(canvas, font, boundUnit, Input.mousePosition);
    }

    /// <summary>
    /// 物体被隐藏或销毁时收起说明面板并清掉状态。
    /// 调用时机：图标被禁用、销毁或场景切换时 Unity 自动调用。
    /// 没有参数，也没有返回值。副作用：重置悬停/固定状态并隐藏详情面板。
    /// </summary>
    void OnDisable()
    {
        isHovering = false;
        isPinned = false;
        SummonTooltipController.Hide();
    }
}
