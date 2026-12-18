// ============================================================================
// 文件名：CardPoolBuilder.cs
// 所在目录：Assets/Editor/
// 负责什么：第 12 步的卡牌卡池批量生成器（编辑器菜单脚本，可重复运行）。
//           它把各 CardPoolData_* 数据文件里的“卡牌蓝图”变成真正的 Unity 资产，
//           统一放到 Assets/Data/Cards/ 目录下；已经存在的资产会被按蓝图覆盖更新，
//           不会重复生成一份新的。旧的 4 张卡牌资产会先被“搬家”到新目录（保留原来的 GUID，
//           这样场景和程序库里对它们的引用不会断），再按蓝图更新数值。
// 挂在哪里：这是编辑器脚本（放在 Assets/Editor 下），不挂在任何游戏物体上，只在菜单里运行。
// 和哪些脚本配合：CardPoolBlueprint（蓝图数据类）、CardPoolData_Common / _Exploit / _Firewall /
//                 _Worm / _MultiThread（各词条分组的卡牌数据表）、CardData（最终生成的资产类型）。
// 怎么用：菜单栏 Tools > 第12步 > 生成卡牌卡池（可重复运行），点一下即可，可以反复点。
// 为什么做成可重复运行：卡牌数值后续还可能调整，重跑一次就能把资产全部同步成规则表里的最新数值。
// ============================================================================

using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

/// <summary>
/// 第 12 步卡牌卡池生成器。只在编辑器里使用，不会进打包后的游戏。
/// </summary>
public static class CardPoolBuilder
{
    /// <summary>生成出来的卡牌资产统一存放的目录（相对项目根，Assets 内）。</summary>
    private const string CardsFolder = "Assets/Data/Cards";

    /// <summary>数据资产所在的父目录。Cards 目录不存在时会自动在它下面创建。</summary>
    private const string DataFolder = "Assets/Data";

    // ===== 下面的场景路径和旧卡路径，供“配置场景卡池与清理旧卡”菜单使用 =====

    /// <summary>主菜单场景路径。需要在这里配置开局程序库和事件程序池。</summary>
    private const string MainMenuScenePath = "Assets/Scenes/MainMenu.unity";

    /// <summary>地图场景路径。只需要配置事件程序池；配完后会重新打开它，保持编辑器界面和之前一样。</summary>
    private const string MapScenePath = "Assets/Scenes/MapScene.unity";

    /// <summary>休息区场景路径。需要配置开局程序库和事件程序池。</summary>
    private const string RestScenePath = "Assets/Scenes/RestScene.unity";

    /// <summary>战斗场景路径。需要配置事件程序池、奖励程序池（allCards）和兜底牌库（fallbackDeck），并清掉残留的旧抽牌堆引用。</summary>
    private const string BattleScenePath = "Assets/Scenes/BattleScene.unity";

    /// <summary>早期测试用的占位卡【Card_Bandwidth】的资产路径。第 12-3-6 小步要求删除。</summary>
    private const string LegacyCardBandwidthPath = "Assets/Data/Card_Bandwidth.asset";

    /// <summary>早期测试用的占位卡【Card_Mix】的资产路径。第 12-3-6 小步要求删除。</summary>
    private const string LegacyCardMixPath = "Assets/Data/Card_Mix.asset";

    /// <summary>
    /// 新规则下开局程序库的 8 张牌（按资产文件名列出，每重复写一次就是多一张同名牌）。
    /// 规则：3 张运行指令、3 张沙盒隔离、1 张穿透协议、1 张注入载荷，共 8 张。
    /// 为什么不按卡名匹配而要按资产名：同名卡只有一份资产，资产名是唯一的，名字改了也不会配错。
    /// </summary>
    private static readonly string[] StartingDeckAssetNames = new string[]
    {
        "Card_01_RunCommand",
        "Card_01_RunCommand",
        "Card_01_RunCommand",
        "Card_02_SandboxIsolation",
        "Card_02_SandboxIsolation",
        "Card_02_SandboxIsolation",
        "Card_21_PenetrationProtocol",
        "Card_22_InjectPayload"
    };

    /// <summary>
    /// 旧卡牌资产的“搬家对照表”。左边是旧路径，右边是搬家后的资产文件名（不含扩展名）。
    /// 为什么要用 AssetDatabase.MoveAsset 搬家而不是新建再删除：
    /// 场景里的 GameManager、BattleManager 都是按资产的 GUID 记住“引用的是哪张牌”的，
    /// 搬家会保留原 GUID，所以旧引用照样有效；如果新建一个再删旧的，引用就会变成丢失（Missing）。
    /// 已有 4 张旧卡（运行指令、沙盒隔离、蠕虫注入、守护进程）都在表里，搬家后继续按蓝图更新数值。
    /// </summary>
    private static readonly string[,] LegacyAssetMoves = new string[,]
    {
        { "Assets/Data/Card_Attack.asset", "Card_01_RunCommand" },
        { "Assets/Data/Card_Defend.asset", "Card_02_SandboxIsolation" },
        { "Assets/Data/Card_Poison.asset", "Card_35_WormInjection" },
        { "Assets/Data/Card_Summon.asset", "Card_44_GuardDaemon" }
    };

    /// <summary>
    /// 菜单入口：批量生成/更新全部卡牌资产。
    /// 调用时机：开发者在 Unity 顶部菜单点击 Tools/第12步/生成卡牌卡池（可重复运行）。
    /// 没有参数，也没有返回值。副作用：创建/更新 Assets/Data/Cards/ 下的 CardData 资产，保存工程资源并刷新资源窗口。
    /// </summary>
    [MenuItem("Tools/第12步/生成卡牌卡池（可重复运行）")]
    public static void GenerateCardPool()
    {
        // 先确保 Assets/Data/Cards 目录存在；不存在就创建，避免后续保存资产时报错。
        if (!AssetDatabase.IsValidFolder(CardsFolder))
        {
            if (!AssetDatabase.IsValidFolder(DataFolder))
            {
                AssetDatabase.CreateFolder("Assets", "Data");
            }
            AssetDatabase.CreateFolder(DataFolder, "Cards");
        }

        // 1. 先把旧的卡牌资产搬到新目录（保留 GUID），这样后面按新名字就能找到它并原地更新。
        MoveLegacyAssets();

        // 2. 汇总所有分组的蓝图数据。每个分组是一个数据文件，方便一小步一小步往卡池里加牌。
        List<CardBlueprint> blueprints = new List<CardBlueprint>();
        CollectAllBlueprints(blueprints);

        // 3. 第一遍：按蓝图创建或覆盖 CardData 资产。
        int createdCount = 0;
        int updatedCount = 0;
        Dictionary<string, CardData> builtAssets = new Dictionary<string, CardData>();
        foreach (CardBlueprint blueprint in blueprints)
        {
            if (blueprint == null || string.IsNullOrEmpty(blueprint.assetName))
            {
                continue;
            }

            string assetPath = CardsFolder + "/" + blueprint.assetName + ".asset";
            CardData card = AssetDatabase.LoadAssetAtPath<CardData>(assetPath);
            bool isNew = card == null;
            if (isNew)
            {
                // 新资产：用 ScriptableObject.CreateInstance 建一个 CardData 对象出来。
                card = ScriptableObject.CreateInstance<CardData>();
            }

            ApplyBlueprint(card, blueprint);

            if (isNew)
            {
                AssetDatabase.CreateAsset(card, assetPath);
                createdCount++;
            }
            else
            {
                EditorUtility.SetDirty(card);
                updatedCount++;
            }

            builtAssets[blueprint.assetName] = card;
        }

        // 4. 第二遍：把“授予临时牌”类效果里记着的目标资产名字，换成真正的资产引用。
        //    为什么要等第一遍全部建完再做：写蓝图的时候目标资产可能还没创建，只能先存名字，建好之后再查。
        foreach (CardBlueprint blueprint in blueprints)
        {
            if (blueprint == null || string.IsNullOrEmpty(blueprint.grantCardAssetName))
            {
                continue;
            }

            CardData card = null;
            if (!builtAssets.TryGetValue(blueprint.assetName, out card) || card == null)
            {
                continue;
            }

            CardData grantCard = null;
            if (!builtAssets.TryGetValue(blueprint.grantCardAssetName, out grantCard))
            {
                string grantPath = CardsFolder + "/" + blueprint.grantCardAssetName + ".asset";
                grantCard = AssetDatabase.LoadAssetAtPath<CardData>(grantPath);
            }

            if (grantCard == null)
            {
                Debug.LogWarning("卡牌【" + blueprint.cardName + "】要授予的临时牌资产找不到：" + blueprint.grantCardAssetName);
                continue;
            }

            foreach (CardEffect effect in card.effects)
            {
                if (effect != null && effect.effectType == CardEffectType.GrantCardToHand)
                {
                    effect.grantCard = grantCard;
                }
            }
            EditorUtility.SetDirty(card);
        }

        // 5. 保存所有资产改动，并刷新资源数据库，让 Unity 界面立刻看到新文件。
        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();

        Debug.Log("第12步卡池生成完成：新建 " + createdCount + " 张、更新 " + updatedCount
            + " 张，共处理 " + blueprints.Count + " 张（目录：" + CardsFolder + "）。");
    }

    /// <summary>
    /// 菜单入口：把生成的卡牌资产配置进 4 个场景，并清理掉两张早期占位卡。
    /// 调用时机：开发者点 Tools/第12步/配置场景卡池与清理旧卡（可重复运行）。
    /// 没有参数，也没有返回值。
    /// 副作用：
    ///   1. 依次打开并保存 MainMenu、RestScene、MapScene、BattleScene：
    ///      - 四个场景的 GameManager.programPool 都改成 51 张可获取程序（排除运行指令、沙盒隔离、噪声数据和临时辅助牌）；
    ///      - MainMenu、RestScene 的 GameManager.startingDeck 改成新规则 8 张开局程序；
    ///      - BattleScene 的 BattleManager.allCards 改成 51 张可获取程序、fallbackDeck 改成 8 张开局程序，
    ///        并把序列化残留的旧 drawPile / hand / discardPile 清空（防止旧引用指向被删掉的占位卡）；
    ///   2. 删除 Assets/Data/Card_Bandwidth.asset 和 Card_Mix.asset；
    ///   3. 最后重新打开 MapScene 并保存资源数据库。
    /// 为什么做成可重复运行：以后卡池有调整，重跑一次就能把场景引用全同步，不需要手动一个个拖。
    /// </summary>
    [MenuItem("Tools/第12步/配置场景卡池与清理旧卡（可重复运行）")]
    public static void ConfigureScenesAndCleanup()
    {
        // 先保存当前修改过的场景；如果用户在弹窗里点了取消，就整体放弃。
        if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())
        {
            Debug.Log("已取消配置场景卡池与清理旧卡，没有任何改动。");
            return;
        }

        // 汇总全部蓝图，再筛出“可获取”的 51 张程序（notObtainable 为 true 的排除：运行指令、沙盒隔离、噪声数据、临时带宽转接）。
        List<CardBlueprint> blueprints = new List<CardBlueprint>();
        CollectAllBlueprints(blueprints);
        List<CardData> obtainableCards = CollectCardsFromBlueprints(blueprints, true);
        if (obtainableCards.Count != 51)
        {
            Debug.LogWarning("可获取程序池应有 51 张，实际找到 " + obtainableCards.Count + " 张，请检查卡池是否生成完整。");
        }

        // 按资产名取出新规则开局程序库的 8 张牌。
        List<CardData> startingDeck = LoadStartingDeckCards();
        if (startingDeck.Count != 8)
        {
            Debug.LogWarning("开局程序库应有 8 张，实际找到 " + startingDeck.Count + " 张，请检查 CardPoolBuilder 是否已经生成过卡牌资产。");
        }

        // 依次处理 4 个场景：每个场景都重新 OpenScene(Single)，改完直接保存。
        ConfigureOneScene(MainMenuScenePath, obtainableCards, startingDeck, null);
        ConfigureOneScene(RestScenePath, obtainableCards, startingDeck, null);
        ConfigureOneScene(MapScenePath, obtainableCards, null, null);
        ConfigureOneScene(BattleScenePath, obtainableCards, null, startingDeck);

        // 先改完场景引用，再删除旧占位卡，避免删除后打开的场景里出现短暂的 Missing 引用。
        DeleteLegacyPlaceholderCard(LegacyCardBandwidthPath);
        DeleteLegacyPlaceholderCard(LegacyCardMixPath);

        // 保存所有改动，并重新打开 MapScene 作为收尾（和其他搭建菜单保持一致）。
        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();
        EditorSceneManager.OpenScene(MapScenePath, OpenSceneMode.Single);

        Debug.Log("场景卡池配置完成：4 个场景程序池 " + obtainableCards.Count + " 张，开局程序库 " + startingDeck.Count + " 张，旧占位卡已清理。");
    }

    /// <summary>
    /// 从蓝图列表里按资产路径取出对应 CardData 资产。
    /// 调用时机：ConfigureScenesAndCleanup 汇总可获取程序池时调用。
    /// 参数 blueprints：全部卡牌蓝图；参数 onlyObtainable：true 表示只要“可获取”的（排除 notObtainable 标记为 true 的牌）。
    /// 返回值：按蓝图顺序排列的资产列表（跳过找不到资产的项并打警告）。
    /// </summary>
    static List<CardData> CollectCardsFromBlueprints(List<CardBlueprint> blueprints, bool onlyObtainable)
    {
        List<CardData> cards = new List<CardData>();
        foreach (CardBlueprint blueprint in blueprints)
        {
            if (blueprint == null || string.IsNullOrEmpty(blueprint.assetName))
            {
                continue;
            }
            if (onlyObtainable && blueprint.notObtainable)
            {
                continue;
            }

            string assetPath = CardsFolder + "/" + blueprint.assetName + ".asset";
            CardData card = AssetDatabase.LoadAssetAtPath<CardData>(assetPath);
            if (card == null)
            {
                Debug.LogWarning("找不到卡牌资产：" + assetPath + "，请先执行“生成卡牌卡池”菜单。");
                continue;
            }
            cards.Add(card);
        }
        return cards;
    }

    /// <summary>
    /// 按 StartingDeckAssetNames 列表把 8 张开局程序加载出来。
    /// 调用时机：ConfigureScenesAndCleanup 准备开局程序库时调用。
    /// 返回值：8 张 CardData 的列表（找不到的项会打警告并被跳过）。
    /// </summary>
    static List<CardData> LoadStartingDeckCards()
    {
        List<CardData> startingDeck = new List<CardData>();
        foreach (string assetName in StartingDeckAssetNames)
        {
            string assetPath = CardsFolder + "/" + assetName + ".asset";
            CardData card = AssetDatabase.LoadAssetAtPath<CardData>(assetPath);
            if (card == null)
            {
                Debug.LogWarning("开局程序库引用的资产找不到：" + assetPath);
                continue;
            }
            startingDeck.Add(card);
        }
        return startingDeck;
    }

    /// <summary>
    /// 打开一个场景，更新里面 GameManager 和（战斗场景时）BattleManager 的卡池引用，然后保存场景。
    /// 调用时机：ConfigureScenesAndCleanup 依次处理 4 个场景时调用。
    /// 参数 scenePath：场景路径；参数 programPoolCards：要写入 GameManager.programPool 的可获取程序池；
    /// 参数 startingDeckCards：不为 null 时替换 GameManager.startingDeck（传 null 表示保持该场景原样）；
    /// 参数 battleFallbackDeck：不为 null 时同时更新 BattleManager.allCards / fallbackDeck 并清空旧牌堆引用。
    /// 没有返回值。副作用：修改并保存磁盘上的场景文件。
    /// </summary>
    static void ConfigureOneScene(string scenePath, List<CardData> programPoolCards, List<CardData> startingDeckCards, List<CardData> battleFallbackDeck)
    {
        EditorSceneManager.OpenScene(scenePath, OpenSceneMode.Single);

        // 每个场景都有一个 GameManager（或其他场景的会在运行时被销毁，但编辑器里每个场景各自保存一份配置）。
        GameManager gameManager = Object.FindObjectOfType<GameManager>();
        if (gameManager != null)
        {
            // 用 new List 直接替换，避免旧列表里残留被删掉的占位卡引用。
            gameManager.programPool = new List<CardData>(programPoolCards);
            if (startingDeckCards != null)
            {
                gameManager.startingDeck = new List<CardData>(startingDeckCards);
            }
            EditorUtility.SetDirty(gameManager);
        }
        else
        {
            Debug.LogWarning("场景 " + scenePath + " 里没有找到 GameManager，跳过配置。");
        }

        // 只有战斗场景才需要处理 BattleManager 的奖励池、兜底牌库和旧牌堆残留。
        if (battleFallbackDeck != null)
        {
            BattleManager battleManager = Object.FindObjectOfType<BattleManager>();
            if (battleManager != null)
            {
                battleManager.allCards = new List<CardData>(programPoolCards);
                battleManager.fallbackDeck = new List<CardData>(battleFallbackDeck);
                // 战斗开始时 BattleManager 会自己重新装填牌堆，这里只需要把场景文件里残留的旧引用清空。
                battleManager.drawPile.Clear();
                battleManager.hand.Clear();
                battleManager.discardPile.Clear();
                EditorUtility.SetDirty(battleManager);
            }
            else
            {
                Debug.LogWarning("场景 " + scenePath + " 里没有找到 BattleManager，跳过战斗相关配置。");
            }
        }

        EditorSceneManager.MarkSceneDirty(EditorSceneManager.GetActiveScene());
        EditorSceneManager.SaveScene(EditorSceneManager.GetActiveScene());
    }

    /// <summary>
    /// 删除一张旧占位卡资产（连同它的 .meta 一起删掉）。文件不存在时静默跳过。
    /// 调用时机：ConfigureScenesAndCleanup 在配置完所有场景之后调用。
    /// 参数 assetPath：要删除的资产路径。没有返回值。
    /// 为什么要先判断文件是否存在：菜单可重复运行，第二次运行时旧卡已经被删了，直接删会打无意义的警告。
    /// </summary>
    static void DeleteLegacyPlaceholderCard(string assetPath)
    {
        if (!System.IO.File.Exists(assetPath))
        {
            return;
        }
        bool deleted = AssetDatabase.DeleteAsset(assetPath);
        if (deleted)
        {
            Debug.Log("已删除旧占位卡：" + assetPath);
        }
        else
        {
            Debug.LogWarning("删除旧占位卡失败：" + assetPath);
        }
    }

    /// <summary>
    /// 把旧位置的卡牌资产搬到 Assets/Data/Cards/ 下，保留原来的 GUID。
    /// 调用时机：GenerateCardPool 一开始调用。
    /// 没有参数，也没有返回值。副作用：旧文件被移动到新目录并改名；目标位置已经存在同文件时就跳过。
    /// 为什么要判断目标是否已存在：菜单可以重复运行，第二次运行时旧文件已经被搬走了，不需要也不应该再搬。
    /// </summary>
    static void MoveLegacyAssets()
    {
        for (int i = 0; i < LegacyAssetMoves.GetLength(0); i++)
        {
            string oldPath = LegacyAssetMoves[i, 0];
            string newAssetName = LegacyAssetMoves[i, 1];
            string newPath = CardsFolder + "/" + newAssetName + ".asset";

            // 旧文件已经不在（说明已经搬过了），跳过。
            if (!System.IO.File.Exists(oldPath))
            {
                continue;
            }

            // 新位置已经有同名文件：说明是新版资产，旧文件只是残留，删掉旧文件即可。
            if (System.IO.File.Exists(newPath))
            {
                AssetDatabase.DeleteAsset(oldPath);
                continue;
            }

            string moveError = AssetDatabase.MoveAsset(oldPath, newPath);
            if (!string.IsNullOrEmpty(moveError))
            {
                Debug.LogError("旧卡牌资产搬家失败：" + oldPath + " → " + newPath + "，原因：" + moveError);
            }
            else
            {
                Debug.Log("旧卡牌资产已搬到新目录（GUID 保留）：" + oldPath + " → " + newPath);
            }
        }
    }

    /// <summary>
    /// 收集所有分组的卡牌蓝图。
    /// 调用时机：GenerateCardPool 在搬家之后调用。
    /// 参数 list：汇总用的列表，各分组往里面追加。
    /// 为什么每个分组单独调用一次而不是全写在这里：卡池一共 54 张牌，拆到不同的小文件里，
    /// 后续一小步只改一个文件，不容易一次性写太多导致出错，也方便核对每个词条各有多少张。
    /// </summary>
    static void CollectAllBlueprints(List<CardBlueprint> list)
    {
        CardPoolData_Common.Append(list);
        CardPoolData_Exploit.Append(list);
        CardPoolData_Firewall.Append(list);
        CardPoolData_Worm.Append(list);
        CardPoolData_MultiThread.Append(list);
    }

    /// <summary>
    /// 按蓝图把一张 CardData 资产的所有字段填好。
    /// 调用时机：GenerateCardPool 遍历每张蓝图时调用。
    /// 参数 card：要填写/覆盖的资产；参数 blueprint：对应的蓝图数据。
    /// 没有返回值。副作用：直接修改 card 的各字段（包括把旧的 damage/defense 清零，统一走 effects）。
    /// </summary>
    static void ApplyBlueprint(CardData card, CardBlueprint blueprint)
    {
        card.cardName = blueprint.cardName;
        card.description = blueprint.description;
        card.rarity = blueprint.rarity;
        card.computeCost = blueprint.computeCost;
        card.bandwidthCost = blueprint.bandwidthCost;
        card.targetType = blueprint.targetType;

        // 第 12-10 小步：旧的 damage / defense 字段已从 CardData 删除（全部改用 effects）。

        // 词条列表按蓝图重新填一遍。为什么要新建列表：直接往旧列表里加会重复。
        card.tags = new List<CardTag>();
        if (blueprint.tags != null)
        {
            foreach (CardTag tag in blueprint.tags)
            {
                card.tags.Add(tag);
            }
        }

        // 效果列表：每个效果都深拷贝一份新的 CardEffect，避免蓝图里的模板效果被资产引用串改。
        card.effects = new List<CardEffect>();
        if (blueprint.effects != null)
        {
            foreach (CardEffect template in blueprint.effects)
            {
                if (template == null)
                {
                    continue;
                }
                card.effects.Add(CopyEffect(template));
            }
        }

        card.selfRetain = blueprint.selfRetain;
        card.oneTime = blueprint.oneTime;
        card.notObtainable = blueprint.notObtainable;
    }

    /// <summary>
    /// 深拷贝一条效果：把 CardEffect 里的每个字段都复制到新对象里。
    /// 调用时机：ApplyBlueprint 填 effects 时调用。
    /// 参数 source：蓝图里的模板效果。返回值：字段完全一样的新 CardEffect。
    /// 为什么要深拷贝：CardEffect 是 class（引用类型），如果直接共享同一个对象，
    /// 以后修改某个资产的效果字段会把蓝图数据甚至别的牌一起改掉。
    /// 注意：grantCard 这里先不复制，由 GenerateCardPool 第二遍统一按资产名绑定。
    /// </summary>
    static CardEffect CopyEffect(CardEffect source)
    {
        CardEffect copy = new CardEffect();
        copy.effectType = source.effectType;
        copy.amount = source.amount;
        copy.summonHealth = source.summonHealth;
        copy.summonActions = source.summonActions;
        copy.durationTurns = source.durationTurns;
        copy.hitCount = source.hitCount;
        copy.bonusAmount = source.bonusAmount;
        copy.bonusCondition = source.bonusCondition;
        copy.fallbackAmount = source.fallbackAmount;
        copy.secondTriggerKeepsStacks = source.secondTriggerKeepsStacks;
        copy.maxTriggersPerTurn = source.maxTriggersPerTurn;
        copy.oneTime = source.oneTime;
        copy.everyTurns = source.everyTurns;
        copy.grantCard = null;
        copy.retain = source.retain;
        copy.triggerOnlyOnPoison = source.triggerOnlyOnPoison;
        copy.summonTaunt = source.summonTaunt;
        return copy;
    }
}
