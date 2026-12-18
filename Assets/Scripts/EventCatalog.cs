using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 事件效果的种类。一个事件选项可以带多个效果，按列表顺序依次结算（9-E 接入结算逻辑时会用到）。
/// 这里只定义数据和分类，暂时不实现效果结算。
/// </summary>
public enum EventEffectType
{
    None,                    // 无变化（例如“原路离开”“原地不动”）
    Damage,                  // 扣生命（最低保留 1 点，不能扣死）
    Heal,                    // 回复生命（不超过上限）。原事件里的回血选项已改为 IncreaseMaxHealth，此枚举保留给以后其它效果使用
    IncreaseMaxHealth,       // 提高生命上限（同时把当前生命同步提高同样的数值，不会超过新上限）
    Credits,                 // 信用点增减：amount 正数是获得，负数是花费
    ThreatChange,            // 警戒值增减：amount 正数是升高，负数是降低
    ThreatReset,             // 警戒值清零（直接设为 0）
    OpenShop,                // 打开一次商店（黑市界面）
    AddRandomProgram,        // 随机获得 1 张程序（品质随机，不显示牌名）
    AddRandomRarityProgram,  // 获得 1 张指定品质的随机程序（rarity 字段指定品质，不显示牌名）
    AddSpecificCard,         // 获得进入事件时已确定的【XXX】（rarity 指定品质，牌名显示在选项文字里）
    RemoveRandomCard,        // 随机移除程序库里 1 张程序
    RemoveSpecificCard,      // 指定移除程序库里 1 张程序（玩家自己选，配合选牌弹窗）
    CopyRandomCard,          // 随机复制程序库里 1 张程序加入程序库
    CopySpecificCard,        // 指定复制程序库里 1 张程序（玩家自己选）
    ChangeRandomCard,        // 随机把程序库里 1 张程序变成同品质的另一张随机程序
    LoseRandomCard,          // 随机失去程序库里 1 张程序（和随机移除一样，只是剧情说法不同）
    GainRandomEquipment,     // 获得 1 件随机硬件（equipmentTier 指定普通/强力档位）
    EnterBattle              // 进入一场战斗（battleVariant 指定普通/增强/精英先手）
}

/// <summary>
/// 事件战斗的三种变体。
/// Normal：普通战斗（中立选项，胜利后照常给战斗奖励）；Enhanced：增强战斗（敌人攻击 +2，胜利后额外多 1 次程序三选一）；
/// EliteFirst：精英战斗（精英怪先行动，胜利后正常精英奖励 + 额外 120 信用点）。
/// </summary>
public enum EventBattleVariant
{
    None,        // 不是战斗选项
    Normal,      // 普通战斗
    Enhanced,    // 增强战斗
    EliteFirst   // 精英战斗，精英先手
}

/// <summary>
/// 硬件（装备）的档位，决定事件里“获得随机硬件”时从哪一档里抽，也用于商店栏位和 Boss 掉落。
/// Normal 普通硬件（编号 1~8，价格 60~90）、Strong 强力硬件（9~16，100~130）、Top 顶级硬件（17~24，140~160）。
/// 2026-12-17 第 10 步补上 Top（顶级），并给 EquipmentData.tier 复用这个枚举。
/// </summary>
public enum EquipmentTier
{
    Normal,  // 普通硬件
    Strong,  // 强力硬件
    Top      // 顶级硬件（2026-12-17 新增）
}

/// <summary>
/// 事件选项里的一条效果。只保存数据，所有字段都可以按效果类型选用：
///   amount：伤害/回血/信用点增减/警戒增减的数量；
///   rarity：程序品质（AddRandomRarityProgram、AddSpecificCard 用）；
///   equipmentTier：硬件档位（GainRandomEquipment 用）；
///   battleVariant：战斗变体（EnterBattle 用）。
/// 为什么用一个类把所有参数都放着：事件数据是手写在 EventCatalog 里的固定表，这样写起来直观，
/// 9-E 结算时按 type 判断再读对应字段即可，不用为每种效果建不同子类。
/// </summary>
[System.Serializable]
public class EventEffect
{
    public EventEffectType type = EventEffectType.None;

    [Tooltip("通用数值：扣血/回血/信用点增减/警戒增减的数量。负的信用点表示花费。")]
    public int amount = 0;

    [Tooltip("程序品质：AddRandomRarityProgram 指定随机什么品质，AddSpecificCard 指定进入事件时抽定什么品质。")]
    public CardRarity rarity = CardRarity.Common;

    [Tooltip("硬件档位：GainRandomEquipment 从普通硬件还是强力硬件里抽。")]
    public EquipmentTier equipmentTier = EquipmentTier.Normal;

    [Tooltip("战斗变体：EnterBattle 时决定是普通战斗、增强战斗还是精英先手。")]
    public EventBattleVariant battleVariant = EventBattleVariant.None;
}

/// <summary>
/// 事件的一个选项。text 是显示在选项按钮上的文字（玩家可见，按剧情口吻写，效果放小括号里）；
/// effects 是选完后要执行的效果列表；resultText 是选完后显示的结果说明。
/// </summary>
[System.Serializable]
public class EventOption
{
    [Tooltip("选项按钮上的文字（玩家可见，剧情口吻，效果放小括号里）。")]
    public string text = "";

    [Tooltip("选完后按顺序执行的效果列表。")]
    public List<EventEffect> effects = new List<EventEffect>();

    [Tooltip("选完后显示的结果说明文字。")]
    public string resultText = "";
}

/// <summary>
/// 一个未知事件的完整数据定义：编号、内部层级、标题、正文和若干选项。
/// 层级（tier）只供开发内部使用，不在界面上显示给玩家。
/// </summary>
[System.Serializable]
public class EventDefinition
{
    [Tooltip("事件编号，例如 N1、H3、G4。地图生成时把抽中的事件编号写进 MapNode.eventId。")]
    public string id = "";

    [Tooltip("内部开发层级：普通 / 高风险 / 高收益。只在控制台日志里显示，不显示给玩家。")]
    public EventTier tier = EventTier.Normal;

    [Tooltip("事件标题。")]
    public string title = "";

    [Tooltip("事件正文。")]
    public string body = "";

    [Tooltip("事件的选项列表，至少 2 个。")]
    public List<EventOption> options = new List<EventOption>();
}

/// <summary>
/// 事件总目录：保存 16 个定稿事件的数据（8 普通 / 4 高风险 / 4 高收益），并提供按编号查询、按层级取事件池、
/// 按品质从程序池里抽一张程序等工具方法。
/// 它是纯静态类，不需要挂在物体上，也不进 Inspector；9-D 的地图生成（MapGenerator）和进入事件时的
/// “确定显示牌名的具体程序”（GameManager）都会用到它。
/// </summary>
public static class EventCatalog
{
    // 所有事件的列表。懒加载一次后就一直保留，不重复创建。
    private static List<EventDefinition> allEvents;

    // 按层级分好的事件池（普通 / 高风险 / 高收益），也是懒加载。
    private static Dictionary<EventTier, List<EventDefinition>> eventsByTier;

    /// <summary>
    /// 取得全部 16 个事件定义。
    /// 调用时机：MapGenerator 抽事件、GameManager 解析事件、测试检查时调用。
    /// 返回值：全部事件列表（只读使用，不要修改里面的数据）。
    /// </summary>
    public static List<EventDefinition> AllEvents
    {
        get
        {
            if (allEvents == null)
            {
                BuildCatalog();
            }
            return allEvents;
        }
    }

    /// <summary>
    /// 按编号查找一个事件定义。
    /// 参数 id：事件编号，例如 "N1"、"H3"、"G4"。
    /// 返回值：找到返回事件定义；没找到返回 null。
    /// </summary>
    public static EventDefinition GetById(string id)
    {
        if (string.IsNullOrEmpty(id))
        {
            return null;
        }

        if (allEvents == null)
        {
            BuildCatalog();
        }

        for (int i = 0; i < allEvents.Count; i++)
        {
            if (allEvents[i].id == id)
            {
                return allEvents[i];
            }
        }
        return null;
    }

    /// <summary>
    /// 按内部层级取事件池。
    /// 参数 tier：普通 / 高风险 / 高收益。
    /// 返回值：这个层级的所有事件列表（顺序固定）。层级没有对应事件时返回空列表。
    /// </summary>
    public static List<EventDefinition> GetEventsByTier(EventTier tier)
    {
        if (allEvents == null)
        {
            BuildCatalog();
        }

        List<EventDefinition> pool;
        if (eventsByTier.TryGetValue(tier, out pool))
        {
            return pool;
        }
        return new List<EventDefinition>();
    }

    /// <summary>
    /// 取得某个选项里“需要进入事件时抽定具体程序”的那个效果（AddSpecificCard）。
    /// 调用时机：GameManager.EnsureEventOptionCardsResolved 进入事件时解析选项牌名，或 9-E 需要知道该选项的牌名时。
    /// 参数 option：要检查的事件选项。返回值：找到返回对应的效果；这个选项没有“显示牌名的具体程序”时返回 null。
    /// 为什么一个选项最多只有一个这种效果：16 个定稿事件里所有“获得【XXX】”的选项都只给一张程序，
    /// 所以 MapNode.resolvedOptionCards 用“选项下标 → 一张程序”就能一一对应。
    /// </summary>
    public static EventEffect FindSpecificCardEffect(EventOption option)
    {
        if (option == null || option.effects == null)
        {
            return null;
        }

        for (int i = 0; i < option.effects.Count; i++)
        {
            EventEffect effect = option.effects[i];
            if (effect != null && effect.type == EventEffectType.AddSpecificCard)
            {
                return effect;
            }
        }
        return null;
    }

    /// <summary>
    /// 从程序池里按指定品质随机抽一张程序。
    /// 调用时机：GameManager.EnsureEventOptionCardsResolved 解析“显示牌名的具体程序”时调用。
    /// 参数 pool：可用的程序池（通常是 GameManager.programPool）。
    /// 参数 rarity：想要的品质。池子里没有这个品质时，按 低级→中级→高级 的顺序找别的品质兜底；
    /// 整个池子都是空的时候返回 null。
    /// 返回值：抽中的程序，或 null。
    /// 为什么要兜底：目前卡池还没补齐（第 12 步才补全），可能没有中级/高级程序；
    /// 不兜底的话进入事件会拿到空牌名，所以池子里缺这个品质时先用别的品质顶上。
    /// </summary>
    public static CardData PickRandomCardOfRarity(List<CardData> pool, CardRarity rarity)
    {
        if (pool == null || pool.Count == 0)
        {
            return null;
        }

        // 先收集想要品质的程序。
        List<CardData> wanted = new List<CardData>();
        for (int i = 0; i < pool.Count; i++)
        {
            if (pool[i] != null && pool[i].rarity == rarity)
            {
                wanted.Add(pool[i]);
            }
        }
        if (wanted.Count > 0)
        {
            return wanted[Random.Range(0, wanted.Count)];
        }

        // 想要的品质没有，按 低级→中级→高级 的顺序找别的品质兜底。
        CardRarity[] fallbackOrder = { CardRarity.Common, CardRarity.Rare, CardRarity.Legendary };
        for (int r = 0; r < fallbackOrder.Length; r++)
        {
            List<CardData> candidates = new List<CardData>();
            for (int i = 0; i < pool.Count; i++)
            {
                if (pool[i] != null && pool[i].rarity == fallbackOrder[r])
                {
                    candidates.Add(pool[i]);
                }
            }
            if (candidates.Count > 0)
            {
                return candidates[Random.Range(0, candidates.Count)];
            }
        }

        return null;
    }

    /// <summary>
    /// 根据一个事件定义和选项下标，取出选项里显示牌名的具体程序的品质；没有这种效果时返回 null。
    /// 调用时机：9-E 生成选项按钮文字时拼接“获得【XXX】”会用到。
    /// </summary>
    public static bool TryGetSpecificCardRarity(EventDefinition definition, int optionIndex, out CardRarity rarity)
    {
        rarity = CardRarity.Common;
        if (definition == null || definition.options == null || optionIndex < 0 || optionIndex >= definition.options.Count)
        {
            return false;
        }

        EventEffect effect = FindSpecificCardEffect(definition.options[optionIndex]);
        if (effect == null)
        {
            return false;
        }

        rarity = effect.rarity;
        return true;
    }

    // ===== 构造事件数据（只在第一次访问时执行一次） =====

    /// <summary>
    /// 创建 16 个定稿事件并建立“按层级分类”的索引。
    /// 调用时机：AllEvents / GetById / GetEventsByTier 第一次被调用时自动执行。
    /// 注意：这里的编号、标题、选项效果与数值必须和规则文件“16 个事件定稿”保持一致，改动需要设计者确认。
    /// </summary>
    private static void BuildCatalog()
    {
        allEvents = new List<EventDefinition>();
        eventsByTier = new Dictionary<EventTier, List<EventDefinition>>();
        eventsByTier[EventTier.Normal] = new List<EventDefinition>();
        eventsByTier[EventTier.HighRisk] = new List<EventDefinition>();
        eventsByTier[EventTier.HighReward] = new List<EventDefinition>();

        // ========== 普通事件（8 个） ==========

        // N1【分叉的进程树】含糊三选一：随机移除 / 随机变化 / 随机复制。
        AddEvent(new EventDefinition
        {
            id = "N1",
            tier = EventTier.Normal,
            title = "分叉的进程树",
            body = "这个节点里跑着同一段程序的三份残影：一份卡死、一份错乱、一份在自我复制。你的权限只够对其中一份下手。",
            options = new List<EventOption>
            {
                MakeOption("终止卡死的那份（随机移除 1 张程序）", "那个僵死的进程被你结束了，程序库里少了一张程序。",
                    Effect(EventEffectType.RemoveRandomCard)),
                MakeOption("重编译错乱的那份（随机变化 1 张程序）", "错乱的代码被重写，一张程序变成了同品质的另一张程序。",
                    Effect(EventEffectType.ChangeRandomCard)),
                MakeOption("克隆自我复制的那份（随机复制 1 张程序）", "你复制了一份随机程序，程序库里多了一张同样的程序。",
                    Effect(EventEffectType.CopyRandomCard))
            }
        });

        // N2【追踪日志外溢】警戒 -3 带花费 / 警戒 +4 带收益 / 离开。
        AddEvent(new EventDefinition
        {
            id = "N2",
            tier = EventTier.Normal,
            title = "追踪日志外溢",
            body = "系统日志里有一段追踪记录正在往外泄露你的坐标。你可以花钱抹掉它，也可以顺着它反向抓一笔数据。",
            options = new List<EventOption>
            {
                MakeOption("买一次性跳板抹掉记录（花 20 信用点，警戒 -3）", "那段追踪记录被抹掉了，系统需要重新定位你。",
                    Effect(EventEffectType.Credits, -20), Effect(EventEffectType.ThreatChange, -3)),
                MakeOption("顺着日志反向抓取（获得 35 信用点，警戒 +4）", "你抓走了一笔数据，系统也注意到了你。",
                    Effect(EventEffectType.Credits, 35), Effect(EventEffectType.ThreatChange, 4)),
                MakeOption("原路离开（无变化）", "你没有碰那段日志。")
            }
        });

        // N3【旧硬件回收站】花 60 信用点买随机普通硬件 / 卖钱 / 提高生命上限。
        AddEvent(new EventDefinition
        {
            id = "N3",
            tier = EventTier.Normal,
            title = "旧硬件回收站",
            body = "终端里堆着一批拆下来的旧硬件，标价 60 信用点任挑一件；不想买也可以拆散件卖钱，或者留下散热片自己用。",
            options = new List<EventOption>
            {
                MakeOption("花 60 信用点挑一件（获得 1 件随机普通硬件）", "你挑走了一件还能用的旧硬件。",
                    Effect(EventEffectType.Credits, -60), Effect(EventEffectType.GainRandomEquipment, 0, CardRarity.Common, EquipmentTier.Normal)),
                MakeOption("拆散件卖钱（获得 25 信用点）", "你把散件打包卖给回收商，得到 25 信用点。",
                    Effect(EventEffectType.Credits, 25)),
                MakeOption("留下散热片（生命上限 +10）", "你把散热片装回本地，本地散热余量更足了，生命上限 +10。",
                    Effect(EventEffectType.IncreaseMaxHealth, 10))
            }
        });

        // 先做“指定移除/复制”类效果，让选牌弹窗先弹出：这样玩家在选牌途中暂时退出时，事件还没结算，
        // 回到事件时重新选选项不会重复扣血/重复花钱。效果顺序调整不影响最终结果。
        // N4 彻底销毁：先选牌移除，再扣 4 点生命。
        AddEvent(new EventDefinition
        {
            id = "N4",
            tier = EventTier.Normal,
            title = "残留的蠕虫样本",
            body = "隔离沙箱里封着一份没激活的蠕虫样本。可以直接封装，也可以让分析器解析出其中一张程序，或者彻底销毁；但清理反冲会伤到本地。",
            options = new List<EventOption>
            {
                MakeOption("封装样本（随机获得 1 张程序）", "你把蠕虫样本封装成了一张可以调用的程序。",
                    Effect(EventEffectType.AddRandomProgram)),
                MakeOption("提取已解析样本（获得【XXX】）", "分析器解析出了一张程序，你把它收进了程序库。",
                    Effect(EventEffectType.AddSpecificCard, 0, CardRarity.Common)),
                MakeOption("彻底销毁（指定移除 1 张程序，扣 4 点生命）", "你清掉了样本，顺手清理了一张程序，但清理反冲伤到了本地。",
                    Effect(EventEffectType.RemoveSpecificCard), Effect(EventEffectType.Damage, 4)),
                MakeOption("原地不动（无变化）", "你让沙箱保持原样。")
            }
        });

        // N5【可疑的镜像站点】普通战斗 / 增强战斗（攻击+2，额外 1 次程序奖励）/ 不接。
        AddEvent(new EventDefinition
        {
            id = "N5",
            tier = EventTier.Normal,
            title = "可疑的镜像站点",
            body = "一个镜像站点请你帮它跑负载测试。普通任务只是打一场普通战斗；加急任务会把它那边的防御程序也激活，但报酬更高。",
            options = new List<EventOption>
            {
                MakeOption("接普通跑腿（进入 1 场普通战斗）", "你接下了普通任务，打一场普通战斗。",
                    Effect(EventEffectType.EnterBattle, 0, CardRarity.Common, EquipmentTier.Normal, EventBattleVariant.Normal)),
                MakeOption("接加急跑腿（进入 1 场增强战斗，胜利后额外获得 1 次程序奖励）", "加急任务激活了对方的防御程序，敌人攻击更强，但胜利后能额外挑一次程序。",
                    Effect(EventEffectType.EnterBattle, 0, CardRarity.Common, EquipmentTier.Normal, EventBattleVariant.Enhanced)),
                MakeOption("不接（无变化）", "你没有理会它。")
            }
        });

        // N6【公共带宽节点】扣血换钱 / 扣血指定复制 / 提高生命上限。
        AddEvent(new EventDefinition
        {
            id = "N6",
            tier = EventTier.Normal,
            title = "公共带宽节点",
            body = "一段公共带宽被几个匿名节点占着，其中一个已经卡死。踢它下线能空出一截带宽，也能借这截带宽做一次镜像备份，但都会带来短时反冲。",
            options = new List<EventOption>
            {
                MakeOption("抢占带宽跑单（扣 3 点生命，获得 25 信用点）", "带宽反冲让你损失了 3 点生命，跑完这单赚到 25 信用点。",
                    Effect(EventEffectType.Damage, 3), Effect(EventEffectType.Credits, 25)),
                MakeOption("借带宽做镜像备份（扣 5 点生命，指定复制 1 张程序）", "你借带宽完成了一次镜像备份，反冲损失了 5 点生命。",
                    Effect(EventEffectType.CopySpecificCard), Effect(EventEffectType.Damage, 5)),
                MakeOption("退回安静模式（生命上限 +4）", "你把这截带宽让了出去，本地安静下来，生命上限 +4。",
                    Effect(EventEffectType.IncreaseMaxHealth, 4))
            }
        });

        // N7【过期补丁】提高生命上限+警戒-3 / 信用点 / 扣血打开商店。
        AddEvent(new EventDefinition
        {
            id = "N7",
            tier = EventTier.Normal,
            title = "过期补丁",
            body = "走廊尽头贴着一张已经过期的系统补丁公告，补丁文件还能用；旁边是上一位入侵者留下的应急工具包和一张临时市场通行证。",
            options = new List<EventOption>
            {
                MakeOption("安装补丁（生命上限 +8，警戒 -3）", "补丁修复了本地进程的几处毛病，生命上限 +8，追踪记录也淡了一点。",
                    Effect(EventEffectType.IncreaseMaxHealth, 8), Effect(EventEffectType.ThreatChange, -3)),
                MakeOption("剥离签名倒卖（获得 25 信用点）", "你把补丁的签名剥下来转手卖了 25 信用点。",
                    Effect(EventEffectType.Credits, 25)),
                MakeOption("用应急工具包换通行证（扣 5 点生命，打开一次商店）", "你为那张通行证付了 5 点生命的代价，现在可以逛一次线上黑市。",
                    Effect(EventEffectType.Damage, 5), Effect(EventEffectType.OpenShop))
            }
        });

        // N8【进程缓存溢出】花 15 警戒-3 / 收益 30 警戒+4 / 生命上限 6。
        AddEvent(new EventDefinition
        {
            id = "N8",
            tier = EventTier.Normal,
            title = "进程缓存溢出",
            body = "某个子系统的缓存已经溢出了，溢出的日志正在拖慢你的连接，但也暴露了它的内部结构。",
            options = new List<EventOption>
            {
                MakeOption("帮它清理缓存（花 15 信用点，警戒 -3）", "你花钱租了清理工具，把溢出的缓存冲掉，系统对你的记录变淡了。",
                    Effect(EventEffectType.Credits, -15), Effect(EventEffectType.ThreatChange, -3)),
                MakeOption("顺着溢出抓数据（获得 30 信用点，警戒 +4）", "你从溢出的日志里捞到 30 信用点，但动静被记录了下来。",
                    Effect(EventEffectType.Credits, 30), Effect(EventEffectType.ThreatChange, 4)),
                MakeOption("休息一下整理本地（生命上限 +6）", "你关掉几个后台进程，本地清爽了不少，生命上限 +6。",
                    Effect(EventEffectType.IncreaseMaxHealth, 6))
            }
        });

        // ========== 高风险事件（4 个） ==========

        // H1【深层端口渗透】扣 10 血得 240 信用点 / 得中级程序（显示牌名） / 离开。
        AddEvent(new EventDefinition
        {
            id = "H1",
            tier = EventTier.HighRisk,
            title = "深层端口渗透",
            body = "防火墙深处有一个未开放的深层端口，里面压着高价值数据；强行渗透会被追踪反冲，但也可以只偷听不深入。",
            options = new List<EventOption>
            {
                MakeOption("强行渗透（扣 10 点生命，获得 240 信用点）", "你卷走了端口里的数据，但追踪反冲也打到了你身上。",
                    Effect(EventEffectType.Damage, 10), Effect(EventEffectType.Credits, 240)),
                MakeOption("只做被动监听（获得【XXX】）", "你只靠监听截获了一张程序。",
                    Effect(EventEffectType.AddSpecificCard, 0, CardRarity.Rare)),
                MakeOption("绕路离开（无变化）", "你放弃了这个端口。")
            }
        });

        // H2【管理员密钥碎片】得高级程序且警戒+8 / 140 信用点且警戒+5 / 离开。
        AddEvent(new EventDefinition
        {
            id = "H2",
            tier = EventTier.HighRisk,
            title = "管理员密钥碎片",
            body = "临时目录里躺着一块管理员密钥碎片，旁边是最新版的入侵检测规则。拿走碎片会被记录，也可以只复制检测规则卖钱。",
            options = new List<EventOption>
            {
                MakeOption("偷走碎片（获得【XXX】，警戒 +8）", "你拿走碎片时触发了反制，但换到了一张程序。",
                    Effect(EventEffectType.AddSpecificCard, 0, CardRarity.Legendary), Effect(EventEffectType.ThreatChange, 8)),
                MakeOption("复制检测规则（获得 140 信用点，警戒 +5）", "你把检测规则打包卖掉，管理员的日志里也留下了你的痕迹。",
                    Effect(EventEffectType.Credits, 140), Effect(EventEffectType.ThreatChange, 5)),
                MakeOption("原样退出（无变化）", "你什么都没有动。")
            }
        });

        // H3【蜜罐节点】随机失去 1 张程序 + 260 信用点 + 警戒+8 / 静默退出。
        AddEvent(new EventDefinition
        {
            id = "H3",
            tier = EventTier.HighRisk,
            title = "蜜罐节点",
            body = "这个节点响应得过分热情，一看就是蜜罐。里面摆着的诱饵数据很值钱，触发警报后会随机清掉你一张程序。",
            options = new List<EventOption>
            {
                MakeOption("硬吃诱饵（随机失去 1 张程序，获得 260 信用点，警戒 +8）", "你拿走了诱饵，警报随即触发，一张程序被系统清除了。",
                    Effect(EventEffectType.LoseRandomCard), Effect(EventEffectType.Credits, 260), Effect(EventEffectType.ThreatChange, 8)),
                MakeOption("静默退出（无变化）", "你退出了蜜罐，什么都没拿。")
            }
        });

        // H4【过载的防火墙核心】扣 18 血 + 200 信用点 + 强力硬件 + 警戒+8 / 精英战斗（先手，额外 120 信用点）/ 离开。
        AddEvent(new EventDefinition
        {
            id = "H4",
            tier = EventTier.HighRisk,
            title = "过载的防火墙核心",
            body = "一段过载的防火墙核心正在满负荷运转，接入它能卷走大量数据，但过载反冲会持续冲击你的连接；也可以故意触发它的防御程序，打一场精英战。",
            options = new List<EventOption>
            {
                MakeOption("接入核心（扣 18 点生命，获得 200 信用点 + 1 件随机强力硬件，警戒 +8）", "你从核心卷走了数据和一件硬件，过载反冲伤到了你。",
                    Effect(EventEffectType.Damage, 18), Effect(EventEffectType.Credits, 200),
                    Effect(EventEffectType.GainRandomEquipment, 0, CardRarity.Common, EquipmentTier.Strong),
                    Effect(EventEffectType.ThreatChange, 8)),
                MakeOption("触发防御程序（进入 1 场精英战斗，精英先行动，胜利后额外获得 120 信用点）", "防御程序被激活，精英怪率先行动；打赢后除了正常奖励还额外拿到 120 信用点。",
                    Effect(EventEffectType.EnterBattle, 0, CardRarity.Common, EquipmentTier.Normal, EventBattleVariant.EliteFirst)),
                MakeOption("等它冷却（无变化）", "你放弃了核心。")
            }
        });

        // ========== 高收益事件（4 个） ==========

        // G1【黑市竞价席位】纯奖励二选一：中级程序+60 信用点 / 高级程序（都显示牌名）。
        AddEvent(new EventDefinition
        {
            id = "G1",
            tier = EventTier.HighReward,
            title = "黑市竞价席位",
            body = "黑市正在派发一批无主的程序数据包，两个供应商都愿意白送你一份，只能挑一个；两份货的清单就摊在交易台上，里面装的是什么一眼就能看清。",
            options = new List<EventOption>
            {
                MakeOption("领取中级程序包（获得【XXX】，额外获得 60 信用点）", "你接入数据包，拿到一张程序，还多领了 60 信用点。",
                    Effect(EventEffectType.AddSpecificCard, 0, CardRarity.Rare), Effect(EventEffectType.Credits, 60)),
                MakeOption("领取高级程序包（获得【XXX】）", "你接入数据包，拿到一张高级程序。",
                    Effect(EventEffectType.AddSpecificCard, 0, CardRarity.Legendary))
            }
        });

        // G2【系统重置指令】扣 10 血，警戒清零 / 不执行。
        AddEvent(new EventDefinition
        {
            id = "G2",
            tier = EventTier.HighReward,
            title = "系统重置指令",
            body = "你找到了一个残留的系统重置接口，执行重置可以把你的追踪记录全部清空，但也要付出一点本地资源。",
            options = new List<EventOption>
            {
                MakeOption("执行重置（扣 10 点生命，警戒清零）", "追踪记录被彻底清空，你的警戒值归零。",
                    Effect(EventEffectType.Damage, 10), Effect(EventEffectType.ThreatReset)),
                MakeOption("不执行（无变化）", "你放弃了重置接口。")
            }
        });

        // G3【加密数据保险库】花 100 得强力硬件 / 花 150 得随机高级程序 / 放弃。
        AddEvent(new EventDefinition
        {
            id = "G3",
            tier = EventTier.HighReward,
            title = "加密数据保险库",
            body = "一个加密数据保险库挂在暗网上出租，支付 100 信用点能租到一次破解工具，里面有一件成色不错的硬件；旁边还有个拍卖窗口，出价 150 信用点就能带走一张随机高级程序。",
            options = new List<EventOption>
            {
                MakeOption("花 100 信用点租工具（获得 1 件随机强力硬件）", "你租到工具，打开保险库拿到了一件强力硬件。",
                    Effect(EventEffectType.Credits, -100),
                    Effect(EventEffectType.GainRandomEquipment, 0, CardRarity.Common, EquipmentTier.Strong)),
                MakeOption("花 150 信用点竞拍（获得 1 张随机高级程序）", "你拍到了一张高级程序。",
                    Effect(EventEffectType.Credits, -150),
                    Effect(EventEffectType.AddRandomRarityProgram, 0, CardRarity.Legendary)),
                MakeOption("放弃（无变化）", "你放弃了保险库。")
            }
        });

        // G4【云端备份恢复】花 80 回血 20 且指定移除 / 指定交出换随机中级程序 / 放弃。
        AddEvent(new EventDefinition
        {
            id = "G4",
            tier = EventTier.HighReward,
            title = "云端备份恢复",
            body = "你找到一个还开着的云端备份接口，花 80 信用点就能调用一次，把本地恢复到更干净的状态；也可以直接交出一张程序去换一份随机中级程序。",
            options = new List<EventOption>
            {
                MakeOption("花 80 信用点恢复（生命上限 +20，指定移除 1 张程序）", "本地状态被恢复到干净状态，生命上限 +20，并清掉了一张程序。",
                    Effect(EventEffectType.RemoveSpecificCard), Effect(EventEffectType.Credits, -80), Effect(EventEffectType.IncreaseMaxHealth, 20)),
                MakeOption("指定交出 1 张程序（获得 1 张随机中级程序）", "你交出一张程序，换到了一份随机中级程序。",
                    Effect(EventEffectType.RemoveSpecificCard),
                    Effect(EventEffectType.AddRandomRarityProgram, 0, CardRarity.Rare)),
                MakeOption("放弃恢复（无变化）", "你关闭了接口。")
            }
        });
    }

    /// <summary>
    /// 把事件加到总列表并按层级放进对应的事件池。
    /// 调用时机：BuildCatalog 构造每个事件后调用。
    /// </summary>
    private static void AddEvent(EventDefinition definition)
    {
        allEvents.Add(definition);
        eventsByTier[definition.tier].Add(definition);
    }

    /// <summary>
    /// 创建一条效果的小工具方法，让上面的数据表写起来短一点。
    /// 参数 type：效果类型；参数 amount：数值；参数 rarity：程序品质；参数 equipmentTier：硬件档位；参数 battleVariant：战斗变体。
    /// 返回值：填好的 EventEffect。
    /// </summary>
    private static EventEffect Effect(EventEffectType type, int amount = 0, CardRarity rarity = CardRarity.Common,
        EquipmentTier equipmentTier = EquipmentTier.Normal, EventBattleVariant battleVariant = EventBattleVariant.None)
    {
        return new EventEffect
        {
            type = type,
            amount = amount,
            rarity = rarity,
            equipmentTier = equipmentTier,
            battleVariant = battleVariant
        };
    }

    /// <summary>
    /// 创建一个事件选项的小工具方法。
    /// 参数 text：选项文字；参数 resultText：结果说明；参数 effects：这个选项携带的若干效果。
    /// 返回值：填好的 EventOption。
    /// </summary>
    private static EventOption MakeOption(string text, string resultText, params EventEffect[] effects)
    {
        EventOption option = new EventOption();
        option.text = text;
        option.resultText = resultText;
        if (effects != null)
        {
            option.effects.AddRange(effects);
        }
        return option;
    }
}
