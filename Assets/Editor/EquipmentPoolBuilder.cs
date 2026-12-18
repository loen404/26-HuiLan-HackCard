// ============================================================================
// 文件名：EquipmentPoolBuilder.cs
// 所在目录：Assets/Editor/
// 负责什么：第 10 步 10-1 小步的硬件批量生成器（编辑器菜单脚本，可重复运行）。
//           它把 EquipmentBlueprintData 里的 24 件硬件蓝图变成真正的 EquipmentData 资产，
//           统一放到 Assets/Data/Equipments/ 目录下（文件名 equip_01_impact_nova.asset ~
//           equip_24_twin_executor.asset）；已经存在的资产会按蓝图覆盖更新，不会重复生成。
//           同时把 4 个场景里的 GameManager.equipmentPool 和 BattleScene 的 BattleManager.allEquipments
//           都配置成这 24 件硬件，并清掉场景里残留的临时测试硬件（散热风扇）。
// 挂在哪里：编辑器脚本（Assets/Editor），不挂在任何游戏物体上，只在菜单里运行。
// 和哪些脚本配合：HardwareBlueprint（蓝图类）、EquipmentBlueprintData（24 件硬件数据表）、
//                 EquipmentData（硬件资产类型，含 EquipmentTier / HardwareEffect 枚举）、
//                 GameManager（equipmentPool）、BattleManager（allEquipments）。
// 怎么用：菜单栏 Tools > 第10步 > 生成硬件资产并配置场景（可重复运行），点一下即可，可反复点。
// ============================================================================

using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

/// <summary>
/// 第 10 步硬件批量生成器。只在编辑器里使用，不会进打包后的游戏。
/// </summary>
public static class EquipmentPoolBuilder
{
    /// <summary>生成的硬件资产统一存放的目录（相对项目根，Assets 内）。</summary>
    private const string EquipmentsFolder = "Assets/Data/Equipments";

    /// <summary>数据资产所在的父目录。Equipments 目录不存在时会在它下面创建。</summary>
    private const string DataFolder = "Assets/Data";

    /// <summary>早期临时测试硬件（散热风扇）的资产路径，10-1 小步要求删除。</summary>
    private const string LegacyTestFanPath = "Assets/Data/Equip_Test_Fan.asset";

    // 四个场景路径（和 CardPoolBuilder 里的常量一致）。
    private const string MainMenuScenePath = "Assets/Scenes/MainMenu.unity";
    private const string MapScenePath = "Assets/Scenes/MapScene.unity";
    private const string RestScenePath = "Assets/Scenes/RestScene.unity";
    private const string BattleScenePath = "Assets/Scenes/BattleScene.unity";

    /// <summary>
    /// 菜单入口：批量生成/更新 24 件硬件资产，并把它们配进 4 个场景的硬件池。
    /// 调用时机：开发者在 Unity 顶部菜单点击 Tools/第10步/生成硬件资产并配置场景（可重复运行）。
    /// 没有参数，也没有返回值。
    /// 副作用：创建/更新 Assets/Data/Equipments/ 下的 EquipmentData 资产；删除测试硬件 Equip_Test_Fan；
    ///         修改并保存 4 个场景；最后重新打开 MapScene 并保存资源数据库。
    /// </summary>
    [MenuItem("Tools/第10步/生成硬件资产并配置场景（可重复运行）")]
    public static void GenerateEquipmentPoolAndConfigureScenes()
    {
        // 先保存当前修改过的场景；如果用户在弹窗里点了取消，就整体放弃。
        if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())
        {
            Debug.Log("已取消生成硬件资产并配置场景，没有任何改动。");
            return;
        }

        // 1. 确保 Assets/Data/Equipments 目录存在。
        if (!AssetDatabase.IsValidFolder(EquipmentsFolder))
        {
            if (!AssetDatabase.IsValidFolder(DataFolder))
            {
                AssetDatabase.CreateFolder("Assets", "Data");
            }
            AssetDatabase.CreateFolder(DataFolder, "Equipments");
        }

        // 2. 汇总 24 件硬件蓝图。
        List<HardwareBlueprint> blueprints = new List<HardwareBlueprint>();
        EquipmentBlueprintData.Append(blueprints);

        // 3. 按蓝图创建或更新 EquipmentData 资产。
        List<EquipmentData> builtEquipments = new List<EquipmentData>();
        int createdCount = 0;
        int updatedCount = 0;
        foreach (HardwareBlueprint blueprint in blueprints)
        {
            if (blueprint == null || string.IsNullOrEmpty(blueprint.assetName))
            {
                continue;
            }

            string assetPath = EquipmentsFolder + "/" + blueprint.assetName + ".asset";
            EquipmentData equipment = AssetDatabase.LoadAssetAtPath<EquipmentData>(assetPath);
            bool isNew = equipment == null;
            if (isNew)
            {
                equipment = ScriptableObject.CreateInstance<EquipmentData>();
            }

            equipment.number = blueprint.number;
            equipment.equipmentName = blueprint.equipmentName;
            equipment.tier = blueprint.tier;
            equipment.price = blueprint.price;
            equipment.effectType = blueprint.effectType;
            equipment.effectText = blueprint.effectText;
            equipment.description = blueprint.description;

            if (isNew)
            {
                AssetDatabase.CreateAsset(equipment, assetPath);
                createdCount++;
            }
            else
            {
                EditorUtility.SetDirty(equipment);
                updatedCount++;
            }

            builtEquipments.Add(equipment);
        }

        // 4. 把 24 件硬件配进 4 个场景的 GameManager.equipmentPool，以及 BattleScene 的 BattleManager.allEquipments。
        ConfigureSceneEquipmentPool(MainMenuScenePath, builtEquipments, false);
        ConfigureSceneEquipmentPool(RestScenePath, builtEquipments, false);
        ConfigureSceneEquipmentPool(MapScenePath, builtEquipments, false);
        ConfigureSceneEquipmentPool(BattleScenePath, builtEquipments, true);

        // 5. 删除早期测试硬件（散热风扇），场景里对它的引用已经在上面配置时被 24 件正式硬件覆盖掉了。
        if (System.IO.File.Exists(LegacyTestFanPath))
        {
            AssetDatabase.DeleteAsset(LegacyTestFanPath);
            Debug.Log("已删除旧测试硬件：" + LegacyTestFanPath);
        }

        // 6. 保存并回到 MapScene。
        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();
        EditorSceneManager.OpenScene(MapScenePath, OpenSceneMode.Single);

        Debug.Log("第10步硬件生成完成：新建 " + createdCount + " 件、更新 " + updatedCount
            + " 件，共 " + builtEquipments.Count + " 件（目录：" + EquipmentsFolder + "）；已配置 4 个场景硬件池。");
    }

    /// <summary>
    /// 打开一个场景，把 GameManager.equipmentPool（和战斗场景的 BattleManager.allEquipments）设置为 24 件硬件，
    /// 并清空 GameManager.Hardwares（确保玩家开局没有硬件；战斗场景里原来的测试硬件也会被清掉）。
    /// 调用时机：GenerateEquipmentPoolAndConfigureScenes 依次处理 4 个场景时调用。
    /// 参数 scenePath：场景路径；参数 equipments：24 件硬件列表；参数 configureBattleManager：true 时同时配置 BattleManager.allEquipments。
    /// 没有返回值。副作用：修改并保存磁盘上的场景文件。
    /// </summary>
    static void ConfigureSceneEquipmentPool(string scenePath, List<EquipmentData> equipments, bool configureBattleManager)
    {
        EditorSceneManager.OpenScene(scenePath, OpenSceneMode.Single);

        GameManager gameManager = Object.FindObjectOfType<GameManager>();
        if (gameManager != null)
        {
            // 用新列表整体替换，旧列表里残留的测试硬件引用随之清掉。
            gameManager.equipmentPool = new List<EquipmentData>(equipments);
            // 场景里预设的已获得硬件列表清空，避免一开局就带着测试硬件；玩家拿到硬件都靠奖励/事件/商店。
            gameManager.Hardwares = new List<EquipmentData>();
            EditorUtility.SetDirty(gameManager);
        }
        else
        {
            Debug.LogWarning("场景 " + scenePath + " 里没有找到 GameManager，跳过硬件池配置。");
        }

        if (configureBattleManager)
        {
            BattleManager battleManager = Object.FindObjectOfType<BattleManager>();
            if (battleManager != null)
            {
                battleManager.allEquipments = new List<EquipmentData>(equipments);
                EditorUtility.SetDirty(battleManager);
            }
            else
            {
                Debug.LogWarning("场景 " + scenePath + " 里没有找到 BattleManager，跳过 allEquipments 配置。");
            }
        }

        EditorSceneManager.MarkSceneDirty(EditorSceneManager.GetActiveScene());
        EditorSceneManager.SaveScene(EditorSceneManager.GetActiveScene());
    }
}
