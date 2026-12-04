using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// 战斗测试界面。把本脚本挂在 Canvas 上，或 Canvas 下面的一个空物体上。
///
/// 它不负责战斗规则，只做两件事：
/// 把玩家和敌人的数值写到屏幕上的文字里；
/// 把按钮点击转交给 BattleManager。
///
/// 屏幕下方的 4 个按钮，按牌库从左到右的顺序，对应战斗开始前 drawPile 里的前 4 张牌。
/// 读牌库发生在 Awake。Awake 会在所有脚本的 Start 之前跑完，
/// 所以这时牌还没被 BattleManager 抽进手里。
/// </summary>
public class BattleUITest : MonoBehaviour
{
    [Header("战斗引用")]

    [Tooltip("场景里的战斗管理器。")]
    public BattleManager battleManager;

    [Tooltip("玩家状态。界面用它来显示生命、算力和带宽。")]
    public PlayerStatus player;

    [Tooltip("敌人状态。界面用它来显示生命。")]
    public EnemyStatus enemy;

    [Header("数值文字")]

    [Tooltip("左上角：玩家生命。护盾会写在同一行，因为伤害先扣护盾。")]
    public Text playerHealthText;

    [Tooltip("玩家当前算力和算力上限。")]
    public Text playerComputeText;

    [Tooltip("玩家当前带宽和带宽上限。")]
    public Text playerBandwidthText;

    [Tooltip("敌人当前生命。护盾写在同一行。")]
    public Text enemyHealthText;

    [Header("按钮")]

    [Tooltip("屏幕下方的 4 个出牌按钮，顺序要和牌库前 4 张一致。")]
    public Button[] cardButtons = new Button[4];

    [Tooltip("屏幕右侧的结束回合按钮。")]
    public Button endTurnButton;

    [Header("字体")]

    [Tooltip("可选。拖入支持中文的字体。不填则继续用文字组件上现有的字体。")]
    public Font chineseFont;

    // 开局从牌库抄下来的 4 张牌。之后牌库会被抽空，按钮仍然拿着这 4 份数据。
    CardData[] cardsForButtons = new CardData[4];

    /// <summary>
    /// 场景加载后、第一回合开始抽牌之前，抄下牌库并给按钮登记点击事件。
    /// </summary>
    void Awake()
    {
        if (battleManager == null || player == null || enemy == null)
        {
            Debug.LogError("BattleUITest 还没接上 BattleManager、玩家或敌人。");
            return;
        }

        CopyFirstFourCards();
        BindCardButtons();
        BindEndTurnButton();
        ApplyChineseFont();
    }

    /// <summary>
    /// 每帧把最新数值写到文字上，并按“牌是否还在手里”刷新按钮能不能点。
    /// </summary>
    void Update()
    {
        if (player == null || enemy == null || battleManager == null)
        {
            return;
        }

        RefreshStatusText();
        RefreshCardButtons();
        RefreshEndTurnButton();
    }

    /// <summary>
    /// 按牌库当前顺序，把前 4 张记到按钮用的数组里。不足 4 张的位置保持空。
    /// </summary>
    void CopyFirstFourCards()
    {
        for (int i = 0; i < cardsForButtons.Length; i++)
        {
            bool pileHasThisCard = battleManager.drawPile != null && i < battleManager.drawPile.Count;
            cardsForButtons[i] = pileHasThisCard ? battleManager.drawPile[i] : null;
        }
    }

    /// <summary>
    /// 给每个出牌按钮登记点击。循环变量不能直接放进监听，否则 4 个按钮会都变成最后一格。
    /// 所以先把序号抄进 buttonIndex，监听里只用这份抄本。
    /// </summary>
    void BindCardButtons()
    {
        for (int i = 0; i < cardButtons.Length; i++)
        {
            int buttonIndex = i;
            Button button = cardButtons[i];

            if (button == null)
            {
                continue;
            }

            button.onClick.AddListener(() => PlayCardByIndex(buttonIndex));
            WriteCardOnButton(button, cardsForButtons[i]);
        }
    }

    /// <summary>
    /// 结束回合按钮被点击时，转交给战斗管理器。
    /// </summary>
    void BindEndTurnButton()
    {
        if (endTurnButton == null)
        {
            return;
        }

        endTurnButton.onClick.AddListener(EndTurn);
        WriteLabel(endTurnButton, "结束回合");
    }

    /// <summary>
    /// 打出这个按钮对应的那张牌。
    /// </summary>
    void PlayCardByIndex(int buttonIndex)
    {
        if (buttonIndex < 0 || buttonIndex >= cardsForButtons.Length)
        {
            return;
        }

        CardData card = cardsForButtons[buttonIndex];
        if (card == null)
        {
            Debug.Log("这个按钮没有对应的卡牌。");
            return;
        }

        battleManager.TryPlayCard(card);
    }

    /// <summary>
    /// 通知战斗管理器结束玩家回合。
    /// </summary>
    void EndTurn()
    {
        battleManager.EndPlayerTurn();
    }

    /// <summary>
    /// 把玩家生命、护盾、算力、带宽和敌人生命写进对应的 Text。
    /// </summary>
    void RefreshStatusText()
    {
        WriteText(playerHealthText, "生命：" + player.CurrentHealth + " / " + player.MaxHealth + "    护盾：" + player.CurrentShield);
        WriteText(playerComputeText, "算力：" + player.CurrentCompute + " / " + player.MaxCompute);
        WriteText(playerBandwidthText, "带宽：" + player.CurrentBandwidth + " / " + player.MaxBandwidth);
        WriteText(enemyHealthText, "敌人生命：" + enemy.CurrentHealth + " / " + enemy.MaxHealth + "    护盾：" + enemy.CurrentShield);
    }

    /// <summary>
    /// 按钮上写卡名和两种消耗。牌不在手里，或还没轮到玩家出牌时，按钮变灰。
    /// </summary>
    void RefreshCardButtons()
    {
        bool playerCanPlay = battleManager.currentState == BattleState.PlayerTurn;

        for (int i = 0; i < cardButtons.Length; i++)
        {
            Button button = cardButtons[i];
            if (button == null)
            {
                continue;
            }

            CardData card = i < cardsForButtons.Length ? cardsForButtons[i] : null;
            bool cardIsInHand = card != null && battleManager.hand.Contains(card);
            button.interactable = playerCanPlay && cardIsInHand;
        }
    }

    /// <summary>
    /// 只有玩家出牌阶段可以结束回合。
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
    /// 把一张牌的名字和消耗写到按钮里的文字上。没有牌就标明空卡槽。
    /// </summary>
    void WriteCardOnButton(Button button, CardData card)
    {
        if (card == null)
        {
            WriteLabel(button, "空卡槽");
            return;
        }

        string label = card.cardName + "\n算力 " + card.computeCost + "  带宽 " + card.bandwidthCost;
        WriteLabel(button, label);
    }

    /// <summary>
    /// 按钮底下那行字是子物体上的 Text，不是 Button 自己身上的组件。
    /// </summary>
    void WriteLabel(Button button, string label)
    {
        Text buttonText = button.GetComponentInChildren<Text>();
        WriteText(buttonText, label);
    }

    /// <summary>
    /// 文字组件有可能没拖，所以先判断再赋值。
    /// </summary>
    void WriteText(Text textComponent, string content)
    {
        if (textComponent == null)
        {
            return;
        }

        textComponent.text = content;
    }

    /// <summary>
    /// 把中文字体赋给状态文字和所有按钮文字。没指定字体就跳过。
    /// </summary>
    void ApplyChineseFont()
    {
        if (chineseFont == null)
        {
            return;
        }

        SetFont(playerHealthText);
        SetFont(playerComputeText);
        SetFont(playerBandwidthText);
        SetFont(enemyHealthText);

        for (int i = 0; i < cardButtons.Length; i++)
        {
            if (cardButtons[i] == null)
            {
                continue;
            }

            SetFont(cardButtons[i].GetComponentInChildren<Text>());
        }

        if (endTurnButton != null)
        {
            SetFont(endTurnButton.GetComponentInChildren<Text>());
        }
    }

    /// <summary>
    /// 给一个文字组件换上中文字体。
    /// </summary>
    void SetFont(Text textComponent)
    {
        if (textComponent == null)
        {
            return;
        }

        textComponent.font = chineseFont;
    }
}
