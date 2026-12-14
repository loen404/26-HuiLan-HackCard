using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

/// <summary>
/// 战斗胜利后的卡牌奖励面板。挂在场景里的 Panel 物体上，面板里有 3 个奖励按钮，每个按钮对应一张卡。
/// 玩家点击任意一个按钮后，控制台打印获得的卡牌，然后返回地图场景。
/// 面板默认是关闭的。旧版本由 BattleManager 调用 Show 方法打开它。
/// 【旧代码】目前没有任何场景挂着它，BattleManager 已经改用 RewardUIController。
/// 在决定删不删之前先保留，不要再往这里加新功能。
/// </summary>
public class RewardPanelController : MonoBehaviour
{
    // 点击奖励后返回的地图场景名字，必须和 Build Settings 里的场景名一致。
    private const string MapSceneName = "MapScene";

    [Header("界面引用")]

    [Tooltip("面板里的奖励按钮。数组大小设为 3，按顺序把 3 个按钮拖进来。")]
    public Button[] rewardButtons = new Button[3];

    // 记录玩家是否已经选过一张卡。快速连点时，只有第一次点击会生效。
    private bool hasChosenReward;

    /// <summary>
    /// 打开面板，并把奖励卡分别写到对应的按钮上。
    /// 面板本身是关闭的，所以打开面板的工作也放在这个方法里完成，不依赖 Start。
    /// </summary>
    public void Show(List<CardData> rewardCards)
    {
        gameObject.SetActive(true);
        hasChosenReward = false;

        // 没有任何奖励卡时，面板上一个按钮都不会有，玩家无法离开，所以在控制台给出明确提示。
        if (rewardCards.Count == 0)
        {
            Debug.LogError("奖励卡池是空的，面板上没有可选的卡。请在 BattleManager 的 allCards 里拖入卡牌。");
        }

        for (int buttonIndex = 0; buttonIndex < rewardButtons.Length; buttonIndex++)
        {
            Button rewardButton = rewardButtons[buttonIndex];
            if (rewardButton == null)
            {
                Debug.LogError("奖励面板的第 " + (buttonIndex + 1) + " 个按钮没有接上，请在 Inspector 里拖入。");
                continue;
            }

            // 奖励卡不够 3 张时，多出来的按钮直接隐藏，不让玩家点到空按钮。
            if (buttonIndex >= rewardCards.Count)
            {
                rewardButton.gameObject.SetActive(false);
                continue;
            }

            rewardButton.gameObject.SetActive(true);

            // card 在循环体内声明，每个按钮的点击回调都会记住自己那一张卡，不会全部指向最后一张。
            CardData card = rewardCards[buttonIndex];

            Text label = rewardButton.GetComponentInChildren<Text>();
            if (label == null)
            {
                Debug.LogWarning("奖励按钮 " + (buttonIndex + 1) + " 的子物体上没有 Text，无法显示卡名。");
            }
            else
            {
                label.text = card.cardName;
            }

            // 先清空旧的点击回调，防止同一个按钮被重复绑定多次。
            rewardButton.onClick.RemoveAllListeners();
            rewardButton.onClick.AddListener(() => OnRewardChosen(card));
        }
    }

    /// <summary>
    /// 玩家点击某张奖励卡时调用。打印获得的卡牌，然后返回地图场景。
    /// 第一次点击后会锁住，避免快速连点时重复加载场景。
    /// </summary>
    void OnRewardChosen(CardData card)
    {
        if (hasChosenReward)
        {
            return;
        }

        hasChosenReward = true;
        Debug.Log("获得卡牌：" + card.cardName);
        SceneManager.LoadScene(MapSceneName);
    }
}
