using UnityEngine;

/// <summary>
/// 显示怪物下一回合准备做什么。把本脚本挂在怪物头顶的物体上。
///
/// 它只看 BattleManager.currentIntent，不看伤害数字。
/// 攻击、防御、强化三种图标同一时间只亮一个，另外两个隐藏。
/// 注意：Unknown（未知）意图目前还没有对应图标，遇到它时三个图标都会隐藏。
///
/// 和哪些脚本配合：BattleManager（提供 currentIntent）。
/// </summary>
public class EnemyIntentUI : MonoBehaviour
{
    [Header("意图来源")]

    [Tooltip("场景里的战斗管理器。每帧读取它的 currentIntent。")]
    public BattleManager battleManager;

    [Header("三种图标")]

    [Tooltip("攻击图标。currentIntent 为 Attack 时显示。")]
    public GameObject attackIcon;

    [Tooltip("防御图标。currentIntent 为 Defend 时显示。")]
    public GameObject defendIcon;

    [Tooltip("强化图标。currentIntent 为 Buff 时显示。")]
    public GameObject buffIcon;

    /// <summary>
    /// 每帧读一次当前意图，并只打开对应的那一个图标。
    /// </summary>
    void Update()
    {
        // 管理器还没拖上时，不要继续访问 currentIntent，否则会报空引用。
        if (battleManager == null)
        {
            return;
        }

        // 从战斗管理器取出怪物此刻准备做的动作。
        EnemyIntent intent = battleManager.currentIntent;

        // 三种图标先按“全部不该显示”来记。下面只会把对上的那一个改成 true。
        bool showAttack = false;
        bool showDefend = false;
        bool showBuff = false;

        // 意图是攻击时，只允许攻击图标显示。
        if (intent == EnemyIntent.Attack)
        {
            showAttack = true;
        }
        // 意图是防御时，只允许防御图标显示。
        else if (intent == EnemyIntent.Defend)
        {
            showDefend = true;
        }
        // 意图是强化时，只允许强化图标显示。
        else if (intent == EnemyIntent.Buff)
        {
            showBuff = true;
        }

        // 把三个结果分别写到三个物体上。没拖进检查器的图标会被跳过。
        SetIconActive(attackIcon, showAttack);
        SetIconActive(defendIcon, showDefend);
        SetIconActive(buffIcon, showBuff);
    }

    /// <summary>
    /// 打开或关闭一个图标物体。icon 是图标，shouldShow 为 true 时显示。
    /// </summary>
    void SetIconActive(GameObject icon, bool shouldShow)
    {
        // 这个槽位没有拖物体时，直接跳过，避免 SetActive 报错。
        if (icon == null)
        {
            return;
        }

        // 已经是目标状态就不用再设置一次。
        if (icon.activeSelf == shouldShow)
        {
            return;
        }

        // true 显示这个物体及其子物体，false 隐藏。
        icon.SetActive(shouldShow);
    }
}
