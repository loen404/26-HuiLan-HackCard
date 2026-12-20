// ============================================================================
// 文件名：MonsterDatabase.cs
// 所在目录：Assets/Scripts/
// 负责什么：第 13 步怪物数据表。把“一种怪物的编号、显示名、生命上限、是否自带嘲讽、普通循环、
//           狂暴循环、循环随机配置”打包成一个 MonsterTemplate，集中注册；运行时靠 CreateEnemy
//           按编号动态创建一只带 EnemyStatus 的怪物物体（给 13-5 战斗阵容和 13-2 召唤意图用）。
// 挂在哪里：静态类，不挂任何物体，不是 MonoBehaviour。
// 和哪些脚本配合：EnemyStatus（被创建出来的怪物组件）、CombatTypes（EnemyTurnData/EnemyActionData）、
//                 BattleManager（召唤意图、切换狂暴循环、13-5 阵容生成）。
// 字体/注释规则：详细中文注释，面向零基础。
// ============================================================================

using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 一种怪物的“设计数据”（模板），和场景里具体的 EnemyStatus 实例分开：
/// 模板只读、可重复使用；每次 CreateEnemy 都会按模板新建一只独立的 EnemyStatus，
/// 这样召唤出两只同种小怪时它们各自有自己的生命、护盾和循环进度，互不影响。
/// </summary>
public class MonsterTemplate
{
    public string id = "";                 // 怪物编号（英文字母标识，例如 "port_sentinel"），召唤和阵容都按它查
    public string displayName = "";        // 怪物显示名（例如“端口哨兵”），目前只用于日志
    public int maxHealth = 20;             // 生命上限（已按 0.8 缩放后的最终数值）
    public bool hasTaunt = false;          // 出场是否自带永久嘲讽 buff（日志清理者、追踪模块为 true）
    public List<EnemyTurnData> cycle = new List<EnemyTurnData>();           // 普通行动循环（A 套）
    public List<EnemyTurnData> enrageCycle = null;                          // 半血狂暴循环，null 表示没有狂暴机制
    public bool randomizeCycles = false;                                    // 是否启用循环随机（索引核心为 true）
    public List<EnemyTurnData> alternateCycle = null;                       // 循环随机的另一套循环（B 套）
}

/// <summary>
/// 怪物数据表。第 13-4 小步会在静态构造函数里把规则里的 15 种怪物都注册进来；
/// 在那之前表是空的， BattleManager 召唤未知编号时会打警告并跳过，不会崩溃。
/// </summary>
public static class MonsterDatabase
{
    // 编号 → 模板 的字典。用字典而不是列表，按编号查找是 O(1)，写起来也直观。
    private static readonly Dictionary<string, MonsterTemplate> templates = new Dictionary<string, MonsterTemplate>();

    /// <summary>
    /// 注册（或覆盖）一种怪物模板。
    /// 调用时机：13-4 注册 15 种怪物时调用；临时冒烟测试注册测试模板时也可以调用。
    /// 参数 template：怪物模板；id 为空的对象会被忽略。
    /// 没有返回值。副作用：写入或覆盖 templates 里同编号的条目。
    /// </summary>
    public static void Register(MonsterTemplate template)
    {
        if (template == null || string.IsNullOrEmpty(template.id))
        {
            return;
        }
        templates[template.id] = template;
    }

    /// <summary>
    /// 按编号取怪物模板；找不到返回 null。
    /// 调用时机：BattleManager 召唤意图需要先判断场上有几只同编号小怪时调用。
    /// 参数 enemyId：怪物编号。返回值：找到返回模板，找不到返回 null。
    /// </summary>
    public static MonsterTemplate Get(string enemyId)
    {
        if (string.IsNullOrEmpty(enemyId))
        {
            return null;
        }
        MonsterTemplate template;
        if (templates.TryGetValue(enemyId, out template))
        {
            return template;
        }
        return null;
    }

    /// <summary>
    /// 从数据表里移除一种怪物模板（临时冒烟测试用完测试模板后清理用）。
    /// 调用时机：临时冒烟测试注册了 test_puppet 之类测试模板，跑完后调用本方法移除，避免污染正式数据表。
    /// 参数 enemyId：要移除的怪物编号。没有返回值。副作用：编号存在时从 templates 里删除。
    /// </summary>
    public static void Unregister(string enemyId)
    {
        if (!string.IsNullOrEmpty(enemyId) && templates.ContainsKey(enemyId))
        {
            templates.Remove(enemyId);
        }
    }

    /// <summary>
    /// 判断数据表里有没有某个编号的怪物。
    /// 调用时机：阵容生成或测试检查时调用。
    /// 参数 enemyId：怪物编号。返回值：已注册返回 true。
    /// </summary>
    public static bool Contains(string enemyId)
    {
        return !string.IsNullOrEmpty(enemyId) && templates.ContainsKey(enemyId);
    }

    /// <summary>
    /// 按编号动态创建一只新的怪物物体（带 EnemyStatus 组件），并按模板填好生命、循环、嘲讽等字段。
    /// 调用时机：BattleManager 执行召唤意图时、13-5 生成战斗阵容时调用。
    /// 参数 enemyId：要创建的怪物编号；参数 parent：新物体挂到哪个父物体下（传 null 就挂在场景根）。
    /// 返回值：新建的 EnemyStatus；编号不存在时返回 null（调用方要判空）。
    /// 副作用：在场景里新增一个 GameObject；模板里的循环会深拷贝一份，保证每只怪物互不影响。
    /// </summary>
    public static EnemyStatus CreateEnemy(string enemyId, Transform parent)
    {
        MonsterTemplate template = Get(enemyId);
        if (template == null)
        {
            return null;
        }

        GameObject enemyObject = new GameObject("Enemy_" + template.id);
        if (parent != null)
        {
            enemyObject.transform.SetParent(parent, false);
        }

        EnemyStatus status = enemyObject.AddComponent<EnemyStatus>();
        status.enemyId = template.id;
        status.enemyName = string.IsNullOrEmpty(template.displayName) ? template.id : template.displayName;
        status.MaxHealth = template.maxHealth;
        status.CurrentHealth = template.maxHealth;
        status.patternCycle = CloneCycle(template.cycle);
        status.enragePatternCycle = CloneCycle(template.enrageCycle);
        status.randomizeCycles = template.randomizeCycles;
        status.alternatePatternCycle = CloneCycle(template.alternateCycle);
        if (template.hasTaunt)
        {
            // 出场自带永久无层数嘲讽（规则：日志清理者、追踪模块）。
            status.AddTaunt();
        }
        return status;
    }

    /// <summary>
    /// 深拷贝一套行动循环，避免多只怪物共用同一个 List 导致切换狂暴循环等运行时修改互相影响。
    /// 调用时机：CreateEnemy 里复制模板循环时调用。
    /// 参数 source：模板里的循环（可为 null）。返回值：全新的一份列表；source 为 null 时返回空列表。
    /// </summary>
    static List<EnemyTurnData> CloneCycle(List<EnemyTurnData> source)
    {
        List<EnemyTurnData> copy = new List<EnemyTurnData>();
        if (source == null)
        {
            return copy;
        }

        foreach (EnemyTurnData turn in source)
        {
            if (turn == null)
            {
                continue;
            }
            EnemyTurnData newTurn = new EnemyTurnData();
            if (turn.actions != null)
            {
                foreach (EnemyActionData action in turn.actions)
                {
                    if (action != null)
                    {
                        newTurn.actions.Add(CloneAction(action));
                    }
                }
            }
            copy.Add(newTurn);
        }
        return copy;
    }

    /// <summary>
    /// 拷贝一条怪物行动数据（EnemyActionData 里都是值类型和字符串字段，逐字段复制即可）。
    /// 调用时机：CloneCycle 里复制每一条行动时调用。
    /// 参数 source：模板里的行动。返回值：一份新的同内容行动数据。
    /// </summary>
    static EnemyActionData CloneAction(EnemyActionData source)
    {
        EnemyActionData copy = new EnemyActionData();
        copy.intent = source.intent;
        copy.amount = source.amount;
        copy.hitCount = source.hitCount;
        copy.buffType = source.buffType;
        copy.buffTarget = source.buffTarget;
        copy.durationTurns = source.durationTurns;
        copy.specialId = source.specialId;
        copy.supportScope = source.supportScope;
        copy.summonEnemyId = source.summonEnemyId;
        copy.summonMaxAlive = source.summonMaxAlive;
        copy.summonFallbackAllyShield = source.summonFallbackAllyShield;
        return copy;
    }

    // ===== 第 13-4 小步：15 种怪物的正式数据（数值为 0.8 缩放并向下取整后的最终版） =====

    /// <summary>
    /// 静态构造函数：第一次使用 MonsterDatabase 时由 .NET 自动调用一次，把 15 种正式怪物全部注册进字典。
    /// 为什么放在静态构造函数里：这样不用在任何场景里手动挂物体或拖引用，战斗开始、召唤、测试都能直接按编号取到。
    /// </summary>
    static MonsterDatabase()
    {
        RegisterAllMonsters();
    }

    /// <summary>
    /// 数据表里目前注册了多少种怪物（含测试期间临时注册的）。供临时冒烟测试快速判断注册是否完整。
    /// </summary>
    public static int TemplateCount
    {
        get { return templates.Count; }
    }

    // ----- 下面是一组构造怪物行动的简短小工具，只为让 15 种怪物的数据像表格一样好读、好改 -----

    /// <summary>把若干条行动打包成“一个回合”。</summary>
    static EnemyTurnData Turn(params EnemyActionData[] actions)
    {
        EnemyTurnData turn = new EnemyTurnData();
        if (actions != null)
        {
            foreach (EnemyActionData action in actions)
            {
                if (action != null)
                {
                    turn.actions.Add(action);
                }
            }
        }
        return turn;
    }

    /// <summary>构造“攻击”行动：damage 是单段伤害，hitCount 是段数（默认 1 段）。</summary>
    static EnemyActionData Atk(int damage, int hitCount = 1)
    {
        return new EnemyActionData { intent = EnemyIntent.Attack, amount = damage, hitCount = hitCount };
    }

    /// <summary>构造“防御”行动：amount 是护盾量；scope 决定给自己加还是给友方加（默认只给自己）。</summary>
    static EnemyActionData Defend(int amount, EnemySupportScope scope = EnemySupportScope.None)
    {
        return new EnemyActionData { intent = EnemyIntent.Defend, amount = amount, supportScope = scope };
    }

    /// <summary>构造“给自己加强化”行动：stacks 层、持续 turns 回合。</summary>
    static EnemyActionData StrengthSelf(int stacks, int turns)
    {
        return new EnemyActionData
        {
            intent = EnemyIntent.Buff,
            buffType = BuffType.Strength,
            buffTarget = EnemyActionTarget.Self,
            amount = stacks,
            durationTurns = turns,
            supportScope = EnemySupportScope.None
        };
    }

    /// <summary>构造“给友方怪物加强化”行动：stacks 层、持续 turns 回合；scope 决定是含自己（AllAllies）还是不含自己（OtherAllies）。</summary>
    static EnemyActionData StrengthAllies(int stacks, int turns, EnemySupportScope scope)
    {
        return new EnemyActionData
        {
            intent = EnemyIntent.Buff,
            buffType = BuffType.Strength,
            buffTarget = EnemyActionTarget.Self,
            amount = stacks,
            durationTurns = turns,
            supportScope = scope
        };
    }

    /// <summary>构造“给玩家施加虚弱”行动：持续 turns 回合（虚弱没有层数，amount 固定填 1 只是让 buff 条目存在）。</summary>
    static EnemyActionData WeakenPlayer(int turns)
    {
        return new EnemyActionData
        {
            intent = EnemyIntent.Buff,
            buffType = BuffType.Weaken,
            buffTarget = EnemyActionTarget.Player,
            amount = 1,
            durationTurns = turns
        };
    }

    /// <summary>构造“给玩家施加蠕虫”行动：stacks 层，没有持续时间（turns = -1）。</summary>
    static EnemyActionData PoisonPlayer(int stacks)
    {
        return new EnemyActionData
        {
            intent = EnemyIntent.Buff,
            buffType = BuffType.Poison,
            buffTarget = EnemyActionTarget.Player,
            amount = stacks,
            durationTurns = -1
        };
    }

    /// <summary>构造“往玩家待抽程序堆塞垃圾牌【噪声数据】”行动：count 张。</summary>
    static EnemyActionData Noise(int count)
    {
        return new EnemyActionData { intent = EnemyIntent.Unknown, specialId = "noise", amount = count };
    }

    /// <summary>构造“蓄力”行动：本回合什么都不做，界面显示问号。</summary>
    static EnemyActionData Charge()
    {
        return new EnemyActionData { intent = EnemyIntent.Unknown, specialId = "charge" };
    }

    /// <summary>
    /// 构造“召唤小怪”行动：summonId 是要召唤的怪物编号，maxAlive 是场上同编号小怪的数量上限，
    /// fallbackShield 是达到上限时改为给所有友方加的护盾（0 表示不做兜底）。
    /// </summary>
    static EnemyActionData SummonEnemy(string summonId, int maxAlive, int fallbackShield = 0)
    {
        return new EnemyActionData
        {
            intent = EnemyIntent.Summon,
            summonEnemyId = summonId,
            summonMaxAlive = maxAlive,
            summonFallbackAllyShield = fallbackShield
        };
    }

    /// <summary>
    /// 把规则里最终定稿的 15 种怪物（9 普通怪 / 3 精英 / 3 个区域 Boss）按编号注册进数据表。
    /// 数值全部按“设计者 2026-12-18 给出的缩放后最终表”填写，不要再乘 0.8。
    /// 每个区域的普通怪分两类：单体素质高（单独出现，如端口哨兵）和素质较差（群聚出现，如嗅探爬虫/日志清理者）。
    /// </summary>
    static void RegisterAllMonsters()
    {
        // ===================== 一区 =====================

        // 端口哨兵（普通・单体强）：生命 28；循环 3 回合：攻7 → 攻4+防4 → 攻9。
        Register(new MonsterTemplate
        {
            id = "port_sentinel",
            displayName = "端口哨兵",
            maxHealth = 28,
            cycle = new List<EnemyTurnData>
            {
                Turn(Atk(7)),
                Turn(Atk(4), Defend(4)),
                Turn(Atk(9))
            }
        });

        // 日志清理者（普通・群聚弱）：生命 19；循环 2 回合：攻4 → 防4；出场自带嘲讽。
        Register(new MonsterTemplate
        {
            id = "log_cleaner",
            displayName = "日志清理者",
            maxHealth = 19,
            hasTaunt = true,
            cycle = new List<EnemyTurnData>
            {
                Turn(Atk(4)),
                Turn(Defend(4))
            }
        });

        // 嗅探爬虫（普通・群聚弱）：生命 16；循环 2 回合：攻4 → 给自己强化 1 层（持续 2 回合）。
        Register(new MonsterTemplate
        {
            id = "sniff_crawler",
            displayName = "嗅探爬虫",
            maxHealth = 16,
            cycle = new List<EnemyTurnData>
            {
                Turn(Atk(4)),
                Turn(StrengthSelf(1, 2))
            }
        });

        // 看门狗（精英，携带 1 只嗅探爬虫）：生命 46；
        // 普通循环：攻8 → 攻8+给其他友方（携带的爬虫）加盾3 → 攻8+防6；
        // 半血狂暴：攻9+给全体友方（含自己）强化1层(2回合) → 攻11 → 攻8+防8。
        Register(new MonsterTemplate
        {
            id = "watchdog",
            displayName = "看门狗",
            maxHealth = 46,
            cycle = new List<EnemyTurnData>
            {
                Turn(Atk(8)),
                Turn(Atk(8), Defend(3, EnemySupportScope.OtherAllies)),
                Turn(Atk(8), Defend(6))
            },
            enrageCycle = new List<EnemyTurnData>
            {
                Turn(Atk(9), StrengthAllies(1, 2, EnemySupportScope.AllAllies)),
                Turn(Atk(11)),
                Turn(Atk(8), Defend(8))
            }
        });

        // 边界网关（一区 Boss）：生命 72；
        // 普通循环：攻9 → 防9+给自己强化1层(2回合) → 攻6×2；
        // 半血狂暴：攻11+给玩家1回合虚弱 → 防12+给玩家塞1张【噪声数据】 → 攻8×2。
        Register(new MonsterTemplate
        {
            id = "boundary_gateway",
            displayName = "边界网关",
            maxHealth = 72,
            cycle = new List<EnemyTurnData>
            {
                Turn(Atk(9)),
                Turn(Defend(9), StrengthSelf(1, 2)),
                Turn(Atk(6, 2))
            },
            enrageCycle = new List<EnemyTurnData>
            {
                Turn(Atk(11), WeakenPlayer(1)),
                Turn(Defend(12), Noise(1)),
                Turn(Atk(8, 2))
            }
        });

        // ===================== 二区 =====================

        // 加密守卫（普通・单体强）：生命 33；循环 3 回合：防8 → 攻8 → 攻6+防4。
        Register(new MonsterTemplate
        {
            id = "crypto_guard",
            displayName = "加密守卫",
            maxHealth = 33,
            cycle = new List<EnemyTurnData>
            {
                Turn(Defend(8)),
                Turn(Atk(8)),
                Turn(Atk(6), Defend(4))
            }
        });

        // 蜜罐诱饵（普通・群聚弱）：生命 17；循环 2 回合：攻3 → 给玩家施加 2 层蠕虫。
        Register(new MonsterTemplate
        {
            id = "honeypot",
            displayName = "蜜罐诱饵",
            maxHealth = 17,
            cycle = new List<EnemyTurnData>
            {
                Turn(Atk(3)),
                Turn(PoisonPlayer(2))
            }
        });

        // 权限校验器（普通・群聚弱）：生命 20；循环 3 回合：攻4 → 给玩家 2 层蠕虫 + 1 回合虚弱 → 攻4。
        Register(new MonsterTemplate
        {
            id = "permission_checker",
            displayName = "权限校验器",
            maxHealth = 20,
            cycle = new List<EnemyTurnData>
            {
                Turn(Atk(4)),
                Turn(PoisonPlayer(2), WeakenPlayer(1)),
                Turn(Atk(4))
            }
        });

        // 审计官（精英・能召唤）：生命 56；
        // 普通循环：攻8 → 召唤 1 只蜜罐诱饵（同种最多 2 只）→ 攻9+防6；
        // 半血狂暴：攻8+给全体友方（含自己）加盾4 → 召唤 1 只蜜罐诱饵 → 攻11+给玩家1回合虚弱。
        Register(new MonsterTemplate
        {
            id = "auditor",
            displayName = "审计官",
            maxHealth = 56,
            cycle = new List<EnemyTurnData>
            {
                Turn(Atk(8)),
                Turn(SummonEnemy("honeypot", 2)),
                Turn(Atk(9), Defend(6))
            },
            enrageCycle = new List<EnemyTurnData>
            {
                Turn(Atk(8), Defend(4, EnemySupportScope.AllAllies)),
                Turn(SummonEnemy("honeypot", 2)),
                Turn(Atk(11), WeakenPlayer(1))
            }
        });

        // 索引核心（二区 Boss）：生命 88；循环随机两套（每轮结束在 A/B 间随机选下一轮）：
        // A 套：攻11 → 防11 → 攻6×2；
        // B 套：蓄力 → 攻17+给玩家1回合虚弱 → 给玩家塞2张垃圾牌 + 防8。
        Register(new MonsterTemplate
        {
            id = "index_core",
            displayName = "索引核心",
            maxHealth = 88,
            randomizeCycles = true,
            cycle = new List<EnemyTurnData>
            {
                Turn(Atk(11)),
                Turn(Defend(11)),
                Turn(Atk(6, 2))
            },
            alternateCycle = new List<EnemyTurnData>
            {
                Turn(Charge()),
                Turn(Atk(17), WeakenPlayer(1)),
                Turn(Noise(2), Defend(8))
            }
        });

        // ===================== 三区 =====================

        // 反制程序（普通・单体强）：生命 36；循环 3 回合：攻9 → 攻12 → 攻6×2。
        Register(new MonsterTemplate
        {
            id = "counter_program",
            displayName = "反制程序",
            maxHealth = 36,
            cycle = new List<EnemyTurnData>
            {
                Turn(Atk(9)),
                Turn(Atk(12)),
                Turn(Atk(6, 2))
            }
        });

        // 追踪模块（普通・群聚弱）：生命 20；循环 2 回合：攻4×2 → 防4；出场自带嘲讽。
        Register(new MonsterTemplate
        {
            id = "tracker_module",
            displayName = "追踪模块",
            maxHealth = 20,
            hasTaunt = true,
            cycle = new List<EnemyTurnData>
            {
                Turn(Atk(4, 2)),
                Turn(Defend(4))
            }
        });

        // 入侵检测探针（普通・群聚弱）：生命 22；循环 2 回合：攻4 → 给玩家 2 层蠕虫 + 1 回合虚弱。
        Register(new MonsterTemplate
        {
            id = "ids_probe",
            displayName = "入侵检测探针",
            maxHealth = 22,
            cycle = new List<EnemyTurnData>
            {
                Turn(Atk(4)),
                Turn(PoisonPlayer(2), WeakenPlayer(1))
            }
        });

        // 核心加密锁（精英・素质较差但带 2 只追踪模块）：生命 48；
        // 普通循环：防9 → 给全体友方（含自己）加盾4 + 给其他友方（携带的小怪）强化1层(3回合) → 攻7+给玩家1回合虚弱；
        // 半血狂暴：给全体友方加盾6 → 攻8×2 → 攻7+给玩家塞1张垃圾牌。
        Register(new MonsterTemplate
        {
            id = "core_crypto_lock",
            displayName = "核心加密锁",
            maxHealth = 48,
            cycle = new List<EnemyTurnData>
            {
                Turn(Defend(9)),
                Turn(Defend(4, EnemySupportScope.AllAllies), StrengthAllies(1, 3, EnemySupportScope.OtherAllies)),
                Turn(Atk(7), WeakenPlayer(1))
            },
            enrageCycle = new List<EnemyTurnData>
            {
                Turn(Defend(6, EnemySupportScope.AllAllies)),
                Turn(Atk(8, 2)),
                Turn(Atk(7), Noise(1))
            }
        });

        // 中央防火墙核心（最终 Boss）：生命 120；
        // 普通循环 4 回合：攻12+给玩家1回合虚弱 → 召唤1只反制程序（同种最多2只）→ 蓄力 → 攻19+防8；
        // 半血狂暴 4 回合：攻12+虚弱1 → 召唤反制程序（最多2只；场上同种已满时改为给全体友方加盾6）→ 塞2张垃圾牌+防14 → 攻9×2 + 给全体友方强化2层(3回合)。
        Register(new MonsterTemplate
        {
            id = "central_firewall_core",
            displayName = "中央防火墙核心",
            maxHealth = 120,
            cycle = new List<EnemyTurnData>
            {
                Turn(Atk(12), WeakenPlayer(1)),
                Turn(SummonEnemy("counter_program", 2)),
                Turn(Charge()),
                Turn(Atk(19), Defend(8))
            },
            enrageCycle = new List<EnemyTurnData>
            {
                Turn(Atk(12), WeakenPlayer(1)),
                Turn(SummonEnemy("counter_program", 2, 6)),
                Turn(Noise(2), Defend(14)),
                Turn(Atk(9, 2), StrengthAllies(2, 3, EnemySupportScope.AllAllies))
            }
        });
    }
}
