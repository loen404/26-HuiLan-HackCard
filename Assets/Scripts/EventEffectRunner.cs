using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// 事件选项效果结算器。负责按顺序执行一个事件选项里的全部 EventEffect，并在全部执行完后回调结果文本。
/// 它不挂在场景物体上，由 MapUIController 在玩家选了某个选项时通过静态方法 Begin 启动一次。
///
/// 处理的效果：
///   扣血（最低留 1 点）、回血（不超上限）、提高生命上限（上限 +X 且当前生命同步 +X）、信用点增减（不低于 0）、警戒增减/清零、
///   随机获得程序（未知品质 / 指定品质）、获得进入事件时抽定牌名的具体程序、
///   随机移除 / 随机失去 / 随机复制 / 随机变化同品质程序、
///   指定移除 / 指定复制（弹出选牌弹窗，不允许取消，必须选一张才能继续）、
///   获得随机硬件、打开商店（第 10 步前先占位）、进入战斗（先占位）。
///
/// 为什么把结算单独放一个类：16 个事件选项有很多组合效果，集中在这里处理，
/// 事件面板只负责显示和把“玩家点了第几个选项”交出来，职责清楚也方便以后写测试。
/// 选牌弹窗是不允许取消的：玩家选了需要“指定移除/指定复制”的选项后，必须选一张程序完成操作，
/// 不能反悔退出，所以调用 CardPickerPopupController.Open 时把 allowCancel 传 false。
/// </summary>
public class EventEffectRunner
{
    // 这些是本次结算要用的数据，Begin 时填好，之后一直用。
    private EventOption option;            // 正在结算的选项
    private MapNode node;                  // 事件节点（读 resolvedOptionCards）
    private int optionIndex;               // 选项下标
    private Canvas canvas;                 // 当前场景的 Canvas（选牌弹窗要用）
    private Font font;                     // 中文字体
    private Action<string> onComplete;     // 全部效果结算完后的回调，参数是最终结果文本
    private List<string> notes;            // 结算过程中产生的补充说明（例如失去了哪张程序），最后拼在结果文本后面
    private int nextEffectIndex;           // 下一条要执行的效果下标

    /// <summary>
    /// 开始结算一个选项的全部效果。全部执行完后（可能中间等待玩家选牌）调用 onComplete。
    /// 调用时机：MapUIController.OnEventOptionPicked 里玩家点了选项后调用。
    /// 参数 option：选中的选项；node：事件节点；optionIndex：选项下标；
    /// canvas/font：当前场景的 Canvas 和字体（指定移除/复制时弹选牌弹窗要用）；
    /// onComplete：全部结算完后回调，参数是“结果文本”（剧情结果 + 补充说明）。
    /// 没有返回值（结果是异步通过回调交出去的）。
    /// </summary>
    public static void Begin(EventOption option, MapNode node, int optionIndex, Canvas canvas, Font font, Action<string> onComplete)
    {
        EventEffectRunner runner = new EventEffectRunner();
        runner.option = option;
        runner.node = node;
        runner.optionIndex = optionIndex;
        runner.canvas = canvas;
        runner.font = font;
        runner.onComplete = onComplete;
        runner.notes = new List<string>();
        runner.nextEffectIndex = 0;
        runner.RunNext();
    }

    /// <summary>
    /// 从当前下标开始依次执行效果。遇到需要等玩家选牌的效果（指定移除/指定复制）时先暂停，
    /// 等选牌弹窗回调后再继续调用自己；否则一直执行到结束。
    /// </summary>
    void RunNext()
    {
        if (option == null || option.effects == null)
        {
            Finish();
            return;
        }

        while (nextEffectIndex < option.effects.Count)
        {
            EventEffect effect = option.effects[nextEffectIndex];
            nextEffectIndex++;

            if (effect == null)
            {
                continue;
            }

            if (ApplyEffect(effect))
            {
                // 返回 true 表示正在等选牌弹窗，选完后的回调里会再调 RunNext。
                return;
            }
        }

        Finish();
    }

    /// <summary>
    /// 执行单条效果。
    /// 参数 effect：要执行的效果。返回值：true 表示需要等待玩家选牌（异步），false 表示已经同步执行完可以继续下一条。
    /// 副作用：修改 GameManager 里的生命/信用点/警戒/程序库/硬件，并可能往 notes 里加补充说明。
    /// </summary>
    bool ApplyEffect(EventEffect effect)
    {
        switch (effect.type)
        {
            case EventEffectType.Damage:
                if (GameManager.Instance != null)
                {
                    GameManager.Instance.DamagePlayer(effect.amount);
                }
                return false;

            case EventEffectType.Heal:
                if (GameManager.Instance != null)
                {
                    GameManager.Instance.HealPlayer(effect.amount);
                }
                return false;

            case EventEffectType.IncreaseMaxHealth:
                if (GameManager.Instance != null)
                {
                    GameManager.Instance.IncreaseMaxHealth(effect.amount);
                }
                return false;

            case EventEffectType.Credits:
                if (GameManager.Instance != null)
                {
                    GameManager.Instance.ChangeCredits(effect.amount);
                }
                return false;

            case EventEffectType.ThreatChange:
                if (GameManager.Instance != null)
                {
                    GameManager.Instance.ChangeThreat(effect.amount);
                }
                return false;

            case EventEffectType.ThreatReset:
                if (GameManager.Instance != null)
                {
                    GameManager.Instance.SetThreat(0);
                }
                return false;

            case EventEffectType.OpenShop:
                // 第 10-5/10-6 小步：打开线上黑市商店弹窗（半透明面板，露出背景和顶栏）。
                OpenEventShop();
                return false;

            case EventEffectType.EnterBattle:
                // 第 13-6 步：接入真实战斗流程（按事件所在区域随机取普通/精英战斗阵容），直接切到战斗场景。
                // 返回 true 表示这条效果已经接管了流程（切场景），后面的效果和结果回调都不再执行。
                StartEventBattle(effect.battleVariant);
                return true;

            case EventEffectType.AddRandomProgram:
                AddRandomProgram(CardRarity.Common, false, "获得程序");
                return false;

            case EventEffectType.AddRandomRarityProgram:
                AddRandomProgram(effect.rarity, true, "获得程序");
                return false;

            case EventEffectType.AddSpecificCard:
                AddSpecificCard();
                return false;

            case EventEffectType.RemoveRandomCard:
                RemoveRandomCard();
                return false;

            case EventEffectType.LoseRandomCard:
                RemoveRandomCard();
                return false;

            case EventEffectType.CopyRandomCard:
                CopyRandomCard();
                return false;

            case EventEffectType.ChangeRandomCard:
                ChangeRandomCard();
                return false;

            case EventEffectType.RemoveSpecificCard:
                AskPlayerToPickCard("选择要移除的程序", "选择一张程序将它从程序库中移除。",
                    "选择了要移除的程序。", (pickedCard) =>
                    {
                        RemoveCardFromDeck(pickedCard);
                        notes.Add("失去的程序：" + GetCardName(pickedCard));
                        RunNext();
                    });
                return true;

            case EventEffectType.CopySpecificCard:
                AskPlayerToPickCard("选择要复制的程序", "选择一张程序将它复制一份加入程序库。",
                    "选择了要复制的程序。", (pickedCard) =>
                    {
                        if (GameManager.Instance != null && GameManager.Instance.Deck != null && pickedCard != null)
                        {
                            GameManager.Instance.Deck.Add(pickedCard);
                        }
                        notes.Add("复制的程序：" + GetCardName(pickedCard));
                        RunNext();
                    });
                return true;

            case EventEffectType.GainRandomEquipment:
                GainRandomEquipment(effect.equipmentTier);
                return false;

            default:
                return false;
        }
    }

    /// <summary>
    /// 获得一张程序加入程序库。
    /// 参数 rarity：想要的品质；参数 respectRarity：true 时按 rarity 抽（缺该品质时由 PickRandomCardOfRarity 兜底），
    /// false 时从整个程序池随机抽一张（品质随机，不显示牌名）。
    /// 参数 notePrefix：写进补充说明的前缀。没有返回值。
    /// </summary>
    void AddRandomProgram(CardRarity rarity, bool respectRarity, string notePrefix)
    {
        if (GameManager.Instance == null)
        {
            return;
        }

        CardData picked = null;
        if (respectRarity)
        {
            // 第 12-10 小步：按 Ban 词条过滤掉被禁用的程序后再按品质抽。
            List<CardData> allowedPool = new List<CardData>();
            if (GameManager.Instance.programPool != null)
            {
                foreach (CardData card in GameManager.Instance.programPool)
                {
                    if (card != null && GameManager.Instance.IsCardAllowedByBan(card))
                    {
                        allowedPool.Add(card);
                    }
                }
            }
            picked = EventCatalog.PickRandomCardOfRarity(allowedPool, rarity);
        }
        else
        {
            List<CardData> pool = new List<CardData>();
            if (GameManager.Instance.programPool != null)
            {
                foreach (CardData card in GameManager.Instance.programPool)
                {
                    if (card != null && GameManager.Instance.IsCardAllowedByBan(card))
                    {
                        pool.Add(card);
                    }
                }
            }
            if (pool.Count > 0)
            {
                picked = pool[UnityEngine.Random.Range(0, pool.Count)];
            }
        }

        if (picked != null)
        {
            GameManager.Instance.Deck.Add(picked);
            notes.Add(notePrefix + "：" + GetCardName(picked));
        }
    }

    /// <summary>
    /// 把进入事件时抽定并显示在选项文字里的那张具体程序加入程序库。
    /// 没有返回值。程序没抽到时什么都不做。
    /// </summary>
    void AddSpecificCard()
    {
        if (GameManager.Instance == null || node == null || node.resolvedOptionCards == null)
        {
            return;
        }
        if (optionIndex < 0 || optionIndex >= node.resolvedOptionCards.Length)
        {
            return;
        }

        CardData card = node.resolvedOptionCards[optionIndex];
        if (card != null)
        {
            GameManager.Instance.Deck.Add(card);
        }
    }

    /// <summary>
    /// 随机移除程序库里 1 张程序。没有返回值。程序库为空时什么都不做。
    /// </summary>
    void RemoveRandomCard()
    {
        if (GameManager.Instance == null || GameManager.Instance.Deck == null || GameManager.Instance.Deck.Count == 0)
        {
            return;
        }

        int index = UnityEngine.Random.Range(0, GameManager.Instance.Deck.Count);
        CardData removed = GameManager.Instance.Deck[index];
        GameManager.Instance.Deck.RemoveAt(index);
        notes.Add("失去的程序：" + GetCardName(removed));
    }

    /// <summary>
    /// 随机复制程序库里 1 张程序加入程序库。没有返回值。程序库为空时什么都不做。
    /// </summary>
    void CopyRandomCard()
    {
        if (GameManager.Instance == null || GameManager.Instance.Deck == null || GameManager.Instance.Deck.Count == 0)
        {
            return;
        }

        int index = UnityEngine.Random.Range(0, GameManager.Instance.Deck.Count);
        CardData copied = GameManager.Instance.Deck[index];
        GameManager.Instance.Deck.Add(copied);
        notes.Add("复制的程序：" + GetCardName(copied));
    }

    /// <summary>
    /// 随机把程序库里 1 张程序变成同品质的另一张随机程序。
    /// 新牌从程序池里同品质、且“不是原来那张牌”的候选里随机挑，保证变化后不会还是同一张牌。
    /// 没有返回值。程序库为空时什么都不做；极端情况下没有其他同品质程序时保持不变并提示。
    /// </summary>
    void ChangeRandomCard()
    {
        if (GameManager.Instance == null || GameManager.Instance.Deck == null || GameManager.Instance.Deck.Count == 0)
        {
            return;
        }

        int index = UnityEngine.Random.Range(0, GameManager.Instance.Deck.Count);
        CardData originalCard = GameManager.Instance.Deck[index];

        // 同品质、且不是原来这张的候选程序。
        List<CardData> candidates = new List<CardData>();
        if (GameManager.Instance.programPool != null)
        {
            foreach (CardData card in GameManager.Instance.programPool)
            {
                if (card != null && card.rarity == originalCard.rarity && card != originalCard
                    && GameManager.Instance.IsCardAllowedByBan(card))
                {
                    candidates.Add(card);
                }
            }
        }

        if (candidates.Count == 0)
        {
            notes.Add("没有找到可替换的同品质程序，【" + GetCardName(originalCard) + "】保持不变。");
            return;
        }

        CardData newCard = candidates[UnityEngine.Random.Range(0, candidates.Count)];
        GameManager.Instance.Deck[index] = newCard;
        notes.Add("变化的程序：【" + GetCardName(originalCard) + "】→【" + GetCardName(newCard) + "】");
    }

    /// <summary>
    /// 弹出选牌弹窗让玩家选一张程序（不允许取消）。选完后执行回调。
    /// 参数 title/hint：弹窗标题和提示；参数 logText：选中时打印的控制台日志；
    /// 参数 onPicked：选中后的回调，参数是玩家选的程序。
    /// 没有返回值。弹窗为空或没有 Canvas 时会直接报错，不会进入卡死状态。
    /// </summary>
    void AskPlayerToPickCard(string title, string hint, string logText, Action<CardData> onPicked)
    {
        if (canvas == null)
        {
            Debug.LogError("事件结算需要选牌弹窗，但找不到当前场景的 Canvas。");
            RunNext();
            return;
        }

        CardPickerPopupController.Open(canvas, font, title, hint, (CardData pickedCard) =>
        {
            Debug.Log(logText + GetCardName(pickedCard));
            onPicked(pickedCard);
        }, null, false);
    }

    /// <summary>
    /// 从程序库中移除指定的那张程序（同名程序移除其中一张即可）。没有返回值。
    /// </summary>
    void RemoveCardFromDeck(CardData card)
    {
        if (GameManager.Instance == null || GameManager.Instance.Deck == null || card == null)
        {
            return;
        }
        // 用引用相等移除确保移除的是那一张；如果按值找不到（理论上不会），再按名字退而求其次。
        if (!GameManager.Instance.Deck.Remove(card))
        {
            for (int i = 0; i < GameManager.Instance.Deck.Count; i++)
            {
                if (GetCardName(GameManager.Instance.Deck[i]) == GetCardName(card))
                {
                    GameManager.Instance.Deck.RemoveAt(i);
                    break;
                }
            }
        }
    }

    /// <summary>
    /// <summary>
    /// 从硬件池里随机获得 1 件硬件加入已获得列表（第 10 步硬件唯一规则：只会抽玩家尚未拥有的；该档位抽光就往低档补，低档没有就空着）。
    /// 参数 tier：硬件档位（普通/强力/顶级）。没有返回值。候选为空时在补充说明里提示。
    /// </summary>
    void GainRandomEquipment(EquipmentTier tier)
    {
        if (GameManager.Instance == null)
        {
            return;
        }

        // 第 10 步硬件唯一规则：只在玩家本局尚未拥有的硬件里按档位抽；
        // 规则确认“抽光后依次往低档补，低档没有就空着”，所以只把 tier 以及比它低的档位放进候选优先级里。
        List<EquipmentTier> priorityList = BuildLowerTierPriority(tier);
        List<EquipmentData> candidates = GameManager.Instance.PickUniqueUnownedEquipments(
            GameManager.Instance.equipmentPool, priorityList.ToArray(), 1);

        if (candidates.Count == 0)
        {
            notes.Add("（可获得的硬件已经拿光了。）");
            return;
        }

        EquipmentData picked = candidates[0];
        GameManager.Instance.Hardwares.Add(picked);
        notes.Add("获得的硬件：" + picked.equipmentName);
    }

    /// <summary>
    /// 第 10 步硬件唯一规则：根据请求的档位，构造“从该档位开始依次往低档补”的优先级列表。
    /// Top → [Top, Strong, Normal]；Strong → [Strong, Normal]；Normal → [Normal]。
    /// 调用时机：GainRandomEquipment 里按事件要求的档位抽硬件时调用。
    /// </summary>
    static List<EquipmentTier> BuildLowerTierPriority(EquipmentTier tier)
    {
        List<EquipmentTier> list = new List<EquipmentTier>();
        list.Add(tier);
        if (tier == EquipmentTier.Top)
        {
            list.Add(EquipmentTier.Strong);
            list.Add(EquipmentTier.Normal);
        }
        else if (tier == EquipmentTier.Strong)
        {
            list.Add(EquipmentTier.Normal);
        }
        return list;
    }

    /// <summary>
    /// 第 10-6 小步：事件里“打开一次商店”选项的实际效果——打开线上黑市商店弹窗。
    /// 调用时机：ApplyEffect 处理 EventEffectType.OpenShop 时调用。
    /// 没有参数，也没有返回值。副作用：在事件所在 Canvas 上打开 ShopPopupController；
    /// 商店快照 key 按事件节点身份生成，同一事件节点重新打开内容不变。
    /// 如果拿不到 Canvas（例如纯逻辑测试里没传），就只在 notes 里留一句提示，不崩溃。
    /// </summary>
    void OpenEventShop()
    {
        if (GameManager.Instance == null)
        {
            return;
        }
        if (canvas == null)
        {
            notes.Add("（附近没有可以接入的黑市终端。）");
            return;
        }
        string shopKey = "event-" + (node != null ? node.sector + "-" + node.floorInSector + "-" + node.lane + "-" + node.eventId : "unknown");
        ShopPopupController.Open(canvas, font, shopKey, GameManager.Instance.currentSector);
    }

    /// <summary>
    /// 第 13-6 步：事件里“进入一场战斗”选项的实际效果——记好事件战斗上下文并切到 BattleScene。
    /// 调用时机：ApplyEffect 处理 EventEffectType.EnterBattle 时调用。
    /// 参数 variant：战斗变体（Normal 普通 / Enhanced 增强攻击+2并额外程序奖励 / EliteFirst 精英先行动并额外 120 信用点）。
    /// 没有返回值。副作用：写入 GameManager 的 inEventBattle / eventBattleVariant / pendingMapNode / resumePoint，
    /// 清空旧阵容（让 BattleManager.Start 按事件所在区域重新随机），然后加载 BattleScene。
    /// 为什么这里不调用战斗胜利推进节点：战斗胜利时 EnterBattleWin 会调用 CompletePendingNode 完成这个事件节点，
    /// 失败时走正常的失败流程清空本局，和普通战斗节点一致。
    /// </summary>
    void StartEventBattle(EventBattleVariant variant)
    {
        if (GameManager.Instance == null)
        {
            return;
        }

        GameManager.Instance.inEventBattle = true;
        GameManager.Instance.eventBattleVariant = variant;
        // 清掉上一场的阵容和最终 Boss 标记，让战斗场景按事件节点所在区域重新生成阵容。
        GameManager.Instance.savedBattleEnemyIds.Clear();
        GameManager.Instance.currentBattleIsFinalBoss = false;
        if (node != null)
        {
            GameManager.Instance.currentNode = node;
            GameManager.Instance.pendingMapNode = node;
        }
        // 战斗中暂时退出再继续游戏时，重新进入这场事件战斗。
        GameManager.Instance.resumePoint = ResumePoint.Battle;

        Debug.Log("事件选项进入战斗：" + variant + "（区域 " + GameManager.Instance.currentSector + "）。");
        SceneManager.LoadScene("BattleScene");
    }

    /// <summary>
    /// 所有效果执行完毕，把结果文本（选项的剧情结果 + 补充说明）拼好并回调给调用方。
    /// </summary>
    void Finish()
    {
        string result = option != null ? option.resultText : "";
        if (notes != null && notes.Count > 0)
        {
            if (!string.IsNullOrEmpty(result))
            {
                result += "\n\n";
            }
            result += string.Join("\n", notes);
        }

        Action<string> callback = onComplete;
        onComplete = null;
        if (callback != null)
        {
            callback(result);
        }
    }

    /// <summary>
    /// 取程序的显示名字：优先 cardName，空时退回资产名，避免空白。
    /// </summary>
    static string GetCardName(CardData card)
    {
        if (card == null)
        {
            return "";
        }
        return string.IsNullOrEmpty(card.cardName) ? card.name : card.cardName;
    }
}
