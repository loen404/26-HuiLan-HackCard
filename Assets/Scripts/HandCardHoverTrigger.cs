using UnityEngine;
using UnityEngine.EventSystems;

/// <summary>
/// 手牌按钮的鼠标悬停触发器。挂在每一张手牌按钮的根物体上，负责监听鼠标“移入/移出”，
/// 然后通过回调通知 BattleUITest 显示或隐藏“悬停放大预览”。
/// 为什么单独做一个组件：Unity 的 IPointerEnterHandler / IPointerExitHandler 必须挂在带 UI 射线检测的物体上，
/// 每张手牌都要一个，把逻辑抽成小组件后，手牌生成时挂一个并绑定下标即可。
///
/// 和哪些脚本配合：BattleUITest（生成手牌时挂上本组件并绑定 OnHoverEnter / OnHoverExit 回调）。
/// 注意：这个组件只负责报告“鼠标进来了/出去了”，是否真的放大预览由 BattleUITest 判断
/// （例如非出牌阶段、已选卡等目标时不会放大）。
/// </summary>
public class HandCardHoverTrigger : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler
{
    // 鼠标移入时调用的回调，参数是这张手牌在手里的下标。
    // 为什么用下标而不是直接引用卡牌数据：手牌可能有多张同名牌，下标能区分是哪一张按钮。
    private System.Action<int> onEnterCallback;

    // 鼠标移出时调用的回调，参数同样是这张手牌的下标。
    private System.Action<int> onExitCallback;

    // 这张手牌在手里的下标。由 BattleUITest 在生成按钮时写入。
    private int handIndex = -1;

    /// <summary>
    /// 绑定这张手牌的下标和悬停回调。
    /// 调用时机：BattleUITest.RebuildHandIfChanged 生成每张手牌按钮后调用一次。
    /// 参数 index：手牌下标；参数 onEnter：鼠标移入时的回调；参数 onExit：鼠标移出时的回调。
    /// 没有返回值。副作用：覆盖保存下标和两个回调。
    /// </summary>
    public void Bind(int index, System.Action<int> onEnter, System.Action<int> onExit)
    {
        handIndex = index;
        onEnterCallback = onEnter;
        onExitCallback = onExit;
    }

    /// <summary>
    /// 鼠标移入手牌按钮时 Unity 自动调用。把下标告诉 BattleUITest，由它决定要不要显示放大预览。
    /// 调用时机：鼠标指针进入这个按钮的射线检测区域时。
    /// 参数 eventData：Unity 的指针事件数据，这里用不到。
    /// </summary>
    public void OnPointerEnter(PointerEventData eventData)
    {
        if (onEnterCallback != null)
        {
            onEnterCallback(handIndex);
        }
    }

    /// <summary>
    /// 鼠标移出手牌按钮时 Unity 自动调用。通知 BattleUITest 隐藏放大预览。
    /// 调用时机：鼠标指针离开这个按钮的射线检测区域时。
    /// 参数 eventData：Unity 的指针事件数据，这里用不到。
    /// </summary>
    public void OnPointerExit(PointerEventData eventData)
    {
        if (onExitCallback != null)
        {
            onExitCallback(handIndex);
        }
    }

    /// <summary>
    /// 物体被禁用或销毁时，如果鼠标正停在这张牌上，Unity 不一定会再发移出事件，
    /// 这里主动通知一次“移出”，避免放大预览残留不消失。
    /// 调用时机：手牌按钮被销毁/隐藏时 Unity 自动调用。
    /// </summary>
    void OnDisable()
    {
        if (onExitCallback != null)
        {
            // 先清空回调，避免同一个对象重复触发；用局部变量保存后再调用。
            System.Action<int> exit = onExitCallback;
            onExitCallback = null;
            exit(handIndex);
            // 重新放回回调，避免以后重新启用时收不到移出事件（虽然手牌按钮销毁后不会复用）。
            onExitCallback = exit;
        }
    }
}
