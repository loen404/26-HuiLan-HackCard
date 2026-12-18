using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// 全局背景图加载与挂载工具（第 14 步美术接入）。
/// 负责什么：统一从 Resources/Backgrounds 读取 8 张背景图，并在各场景/弹窗的 Canvas 最底层铺一张全屏背景。
/// 挂在哪里：纯静态工具类，不需要挂在任何物体上。
/// 和哪些脚本配合：BattleUITest（战斗背景按区域和战斗类型切换）、MapUIController（地图背景）、
/// MainMenuController（主菜单背景）、ShopPopupController（线上黑市背景）。
/// 为什么放 Resources：打包后也能直接按短路径 Resources.Load 找到图片，不用在每个场景里手动拖引用。
/// </summary>
public static class GameBackgrounds
{
    // 所有背景图在 Resources 下的统一目录名（对应 Assets/Resources/Backgrounds/）。
    private const string ResourceFolder = "Backgrounds/";

    // 主菜单背景文件名（不含扩展名，Resources.Load 不区分 png 和 jpg）。
    public const string MainMenu = "bg_mainmenu";
    // 地图背景。
    public const string Map = "bg_map";
    // 休息区背景。
    public const string Rest = "bg_rest";
    // 线上黑市背景。
    public const string Shop = "bg_shop";
    // 一区、二区、三区普通战斗背景。
    public const string BattleZone1 = "bg_battle_zone1";
    public const string BattleZone2 = "bg_battle_zone2";
    public const string BattleZone3 = "bg_battle_zone3";
    // 精英/Boss 战斗背景。
    public const string BattleBoss = "bg_battle_boss";
    // 最终 Boss 战斗背景。
    public const string BattleFinal = "bg_battle_final";

    /// <summary>
    /// 按短文件名读取背景 Sprite。找不到时返回 null（调用方会保留原来的纯色底，不会报空引用）。
    /// 调用时机：各界面初始化时调用一次。
    /// 参数 resourceName：上面定义的文件名常量。返回值：Sprite 或 null。
    /// </summary>
    public static Sprite Load(string resourceName)
    {
        if (string.IsNullOrEmpty(resourceName))
        {
            return null;
        }
        Sprite sprite = Resources.Load<Sprite>(ResourceFolder + resourceName);
        if (sprite == null)
        {
            Debug.LogWarning("没有找到背景图：Assets/Resources/Backgrounds/" + resourceName);
        }
        return sprite;
    }

    /// <summary>
    /// 在指定 Canvas 下创建一张铺满全屏的背景 Image，并放到同层级第一个子物体（最底层）。
    /// 调用时机：各界面初始化时调用。
    /// 参数 canvas：目标 Canvas；参数 resourceName：背景文件名；参数 siblingIndex：要放到的层级下标（默认 0）。
    /// 返回值：创建好的 GameObject；如果 canvas 为空或图片不存在则返回 null。
    /// </summary>
    public static GameObject CreateFullScreenBackground(Canvas canvas, string resourceName, int siblingIndex = 0)
    {
        if (canvas == null)
        {
            return null;
        }
        Sprite sprite = Load(resourceName);
        if (sprite == null)
        {
            return null;
        }
        GameObject bg = new GameObject("SceneBackgroundImage", typeof(RectTransform), typeof(Image));
        bg.transform.SetParent(canvas.transform, false);
        RectTransform rect = bg.GetComponent<RectTransform>();
        rect.anchorMin = Vector2.zero;
        rect.anchorMax = Vector2.one;
        rect.offsetMin = Vector2.zero;
        rect.offsetMax = Vector2.zero;
        Image image = bg.GetComponent<Image>();
        image.sprite = sprite;
        image.color = Color.white;
        image.preserveAspect = false;
        image.raycastTarget = false;
        bg.transform.SetSiblingIndex(Mathf.Max(0, siblingIndex));
        return bg;
    }

    /// <summary>
    /// 根据战斗类型和区域挑选战斗背景文件名。
    /// 调用时机：BattleUITest.Awake 里建背景时调用。
    /// 参数 kind：普通/精英/Boss；参数 sector：1~3 区域；参数 isFinalBoss：是否最终 Boss。
    /// 返回值：背景文件名常量。精英和一二区 Boss 共用 Boss 背景，最终 Boss 用最终 Boss 背景。
    /// </summary>
    public static string PickBattleBackground(BattleManager.BattleKind kind, int sector, bool isFinalBoss)
    {
        if (isFinalBoss || (kind == BattleManager.BattleKind.Boss && sector >= 3))
        {
            return BattleFinal;
        }
        if (kind == BattleManager.BattleKind.Boss || kind == BattleManager.BattleKind.Elite)
        {
            return BattleBoss;
        }
        if (sector == 2)
        {
            return BattleZone2;
        }
        if (sector == 3)
        {
            return BattleZone3;
        }
        return BattleZone1;
    }
}
