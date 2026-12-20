// ============================================================================
// 文件名：EquipmentTooltipTrigger.cs
// 所在目录：Assets/Scripts/
// 负责什么：挂在硬件图标（背包硬件栏、奖励三选一硬件选项、以后商店硬件栏）上，
//           响应鼠标“移入 / 移出 / 悬停每帧刷新”，调用 EquipmentTooltipController 显示或隐藏硬件说明小窗。
// 挂在哪里：运行时由代码 AddComponent 到每个硬件图标按钮/格子上，并调用 Bind 绑定硬件数据和所在 Canvas。
// 和哪些脚本配合：EquipmentTooltipController（真正显示面板）、
//                 BackpackPanelController（硬件栏图标）、RewardSelectionController（奖励三选一硬件选项）。
// ============================================================================

using UnityEngine;
using UnityEngine.EventSystems;

/// <summary>
/// 硬件图标的悬停触发器。一个图标对应一件硬件。
/// </summary>
public class EquipmentTooltipTrigger : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler
{
    // 这个图标对应的硬件数据。
    private EquipmentData boundEquipment;

    // 说明面板挂在哪个 Canvas 下（打开背包/奖励面板时的当前 Canvas）。
    private Canvas boundCanvas;

    // 说明里要不要显示价格（背包和奖励不显示，商店显示）。
    private bool showPrice;

    // 鼠标现在是不是停在这个图标上。
    private bool isHovering;

    /// <summary>
    /// 绑定这个触发器的硬件、Canvas 和是否显示价格。
    /// 调用时机：BackpackPanelController/RewardSelectionController 创建硬件图标时调用。
    /// 参数 equipment：硬件数据；参数 canvas：当前 Canvas；参数 showPrice：是否附带价格。
    /// 没有返回值。副作用：记录绑定信息。
    /// </summary>
    public void Bind(EquipmentData equipment, Canvas canvas, bool showPrice)
    {
        boundEquipment = equipment;
        boundCanvas = canvas;
        this.showPrice = showPrice;
        isHovering = false;
    }

    /// <summary>
    /// 鼠标移入时 Unity 自动调用：显示硬件说明小窗。
    /// </summary>
    public void OnPointerEnter(PointerEventData eventData)
    {
        isHovering = true;
        EquipmentTooltipController.Show(boundCanvas, null, boundEquipment, showPrice, Input.mousePosition);
    }

    /// <summary>
    /// 鼠标移出时 Unity 自动调用：隐藏说明小窗。
    /// </summary>
    public void OnPointerExit(PointerEventData eventData)
    {
        isHovering = false;
        EquipmentTooltipController.Hide();
    }

    /// <summary>
    /// 悬停时每帧刷新（鼠标移动时让小窗跟随）。没在悬停就什么都不做。
    /// 调用时机：Update 每帧调用。
    /// </summary>
    void Update()
    {
        if (isHovering)
        {
            EquipmentTooltipController.Show(boundCanvas, null, boundEquipment, showPrice, Input.mousePosition);
        }
    }

    /// <summary>
    /// 物体被禁用/销毁（例如关闭背包、切换栏目、关闭奖励面板）时隐藏说明小窗，防止残留。
    /// </summary>
    void OnDisable()
    {
        if (isHovering)
        {
            isHovering = false;
            EquipmentTooltipController.Hide();
        }
    }
}
