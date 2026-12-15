using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

/// <summary>
/// 休息区占位场景控制器。挂在 RestScene 的 RestCanvas 上。
/// 休息区以后是“现实场景（电脑桌面）”，第 3 步先做空占位：一块空白面板 + 一个“返回地图”按钮，
/// 点返回后推进当前休息节点并切回 MapScene。不在这里做商店/回血，留给第 9 步。
///
/// 和哪些脚本配合：GameManager（读取 pendingMapNode / currentNode，点返回时调用 CompleteNode 和清理记录），
/// TopBarController（同一个 Canvas 下的共享功能行，显示当前位置，设置/背包入口照常可用）。
/// </summary>
public class RestSceneController : MonoBehaviour
{
    // 返回地图后要切换到的场景名字，必须和 Build Settings 里的场景名一致。
    private const string MapSceneName = "MapScene";

    [Header("界面引用")]

    [Tooltip("“返回地图”按钮。点击后推进休息节点、清掉当前节点记录并切回 MapScene。")]
    public Button returnButton;

    /// <summary>
    /// 场景开始时 Unity 自动调用一次。绑定返回按钮，并确认当前停在这个休息节点。
    /// 调用时机：RestScene 加载后，Unity 自动调用一次。
    /// 没有参数，也没有返回值。副作用：给返回按钮添加点击事件；把 resumePoint 标成 Rest，方便暂时退出后继续游戏回到这里。
    /// 为什么暂时退出时不用保存休息区数据：现在是空占位没有内容；等第 9 步有商店商品时，
    /// 商品列表要按节点存进 GameManager，才能做到“回到休息区内容与之前一致”。
    /// </summary>
    void Start()
    {
        if (returnButton == null)
        {
            // 如果 Inspector 忘了拖，就在子物体里按名字兜底找一下，避免按钮点不了。
            Transform found = transform.Find("ReturnButton");
            if (found != null)
            {
                returnButton = found.GetComponent<Button>();
            }
        }

        if (returnButton != null)
        {
            returnButton.onClick.AddListener(OnReturnClicked);
        }
        else
        {
            Debug.LogError("RestScene 没有接上返回按钮 returnButton。");
        }

        if (GameManager.Instance != null)
        {
            // 停在休息场景中，继续游戏应该回到这里。
            GameManager.Instance.resumePoint = ResumePoint.Rest;
        }
        else
        {
            Debug.LogWarning("RestScene 里没有 GameManager。");
        }
    }

    /// <summary>
    /// 点“返回地图”时调用。把待完成的休息节点推进一层，清掉当前节点记录和待完成节点，然后切回地图场景。
    /// 调用时机：玩家点击“返回地图”按钮时，由按钮事件调用。
    /// 没有参数，也没有返回值。副作用：GameManager 地图进度推进，currentNode/pendingMapNode 清空，resumePoint 回到 Map，切到 MapScene。
    /// 为什么先取局部变量再清空：和 GameManager.CompletePendingNode 的思路一致，防止同一个节点被结算两次。
    /// </summary>
    void OnReturnClicked()
    {
        if (GameManager.Instance == null)
        {
            SceneManager.LoadScene(MapSceneName);
            return;
        }

        MapNode restNode = GameManager.Instance.pendingMapNode;
        if (restNode == null)
        {
            // 直接打开 RestScene 测试时 pendingMapNode 为空，这时只清 currentNode 并返回地图，不去推进进度。
            restNode = GameManager.Instance.currentNode;
        }

        GameManager.Instance.pendingMapNode = null;
        GameManager.Instance.currentNode = null;
        GameManager.Instance.resumePoint = ResumePoint.Map;

        if (restNode != null)
        {
            GameManager.Instance.CompleteNode(restNode);
        }

        Debug.Log("离开休息区，返回地图。");
        SceneManager.LoadScene(MapSceneName);
    }
}
