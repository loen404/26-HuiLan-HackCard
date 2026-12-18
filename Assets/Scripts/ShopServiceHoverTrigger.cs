// ============================================================================
// 文件名：ShopServiceHoverTrigger.cs
// 所在目录：Assets/Scripts/
// 负责什么：挂在商店里“移除程序”服务按钮上的鼠标悬停触发器。鼠标移入/悬停/移出时，
//           调用 EquipmentTooltipController.ShowText 显示/隐藏一段自定义说明（效果 + 当前价格）。
// 挂在哪里：由 ShopPopupController 创建服务按钮时 AddComponent 并 Bind。
// 和哪些脚本配合：EquipmentTooltipController（显示小窗）、ShopPopupController（提供文字和 Canvas）。
// ============================================================================

using UnityEngine;
using UnityEngine.EventSystems;

/// <summary>
/// 商店服务按钮的悬停触发器（目前用于“移除程序”服务）。
/// </summary>
public class ShopServiceHoverTrigger : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler
{
    // 每次显示时重新取文字（这样价格实时更新），由绑定方提供。
    private System.Func<string> textProvider;

    // 说明面板挂在哪个 Canvas 下。
    private Canvas boundCanvas;

    // 鼠标是否正在按钮上。
    private bool isHovering;

    /// <summary>
    /// 绑定文字提供者与 Canvas。
    /// 调用时机：ShopPopupController 创建服务按钮时调用。
    /// 参数 provider：返回当前说明文字（含实时价格）的函数；参数 canvas：当前 Canvas。
    /// </summary>
    public void Bind(System.Func<string> provider, Canvas canvas)
    {
        textProvider = provider;
        boundCanvas = canvas;
        isHovering = false;
    }

    /// <summary>鼠标移入：显示说明小窗。</summary>
    public void OnPointerEnter(PointerEventData eventData)
    {
        isHovering = true;
        Refresh();
    }

    /// <summary>鼠标移出：隐藏说明小窗。</summary>
    public void OnPointerExit(PointerEventData eventData)
    {
        isHovering = false;
        EquipmentTooltipController.Hide();
    }

    /// <summary>悬停时每帧刷新（跟随鼠标并实时价格）。</summary>
    void Update()
    {
        if (isHovering)
        {
            Refresh();
        }
    }

    /// <summary>按钮被禁用/隐藏时收起小窗。</summary>
    void OnDisable()
    {
        if (isHovering)
        {
            isHovering = false;
            EquipmentTooltipController.Hide();
        }
    }

    /// <summary>内部：取当前文字并显示小窗。</summary>
    void Refresh()
    {
        if (textProvider == null)
        {
            return;
        }
        string text = textProvider();
        EquipmentTooltipController.ShowText(boundCanvas, null, text, Input.mousePosition);
    }
}
