// ============================================================================
// 这个脚本负责全项目统一的字体入口（永久规则）。
// 本项目所有界面文字都必须使用 Assets/Art/SIMHEI.TTF，不允许悄悄换成 Arial 或 LegacyRuntime。
// 它不挂在任何物体上，只提供静态方法给运行时生成的文字（按钮、弹窗、提示框、意图角标等）调用。
// 和哪些脚本配合：BattleUITest、BuffTooltipController、SummonTooltipController、
// BackpackPanelController、SettingsPopupController、EventPanelController、MapUIController、TopBarController 等所有会动态创建 Text 的脚本。
// 为什么要有这个类：以前每个脚本各写一份“拿拖入的字体，没有就用内置字体”的代码，
// 容易漏改、悄悄退回不含中文的内置字体；集中到这里后，以后新增文字只要调 GameFonts.GetFont 就不会跑偏。
// ============================================================================

using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// 全项目统一字体工具类。负责找到 SIMHEI 字体，并在场景里找不到时明确报错提示。
/// </summary>
public static class GameFonts
{
    // 统一字体的资源路径。编辑器脚本和规则文档都以这个路径为准。
    public const string SimHeiAssetPath = "Assets/Art/SIMHEI.TTF";

    // 运行时缓存：scene 场景里的字体资源在同一个进程里可以复用，避免每次建文字都满场景查找。
    private static Font cachedSimHeiFont;

    /// <summary>
    /// 判断一个字体是不是项目统一要求的 SIMHEI 字体。
    /// 参数 font：要判断的字体，可以为 null。返回值：名称里包含 simhei（不区分大小写）返回 true。
    /// 为什么用名字判断而不是比较引用：编辑器里同一份 TTF 可能被不同场景以不同引用方式加载，名字判断更稳。
    /// </summary>
    public static bool IsSimHei(Font font)
    {
        return font != null && !string.IsNullOrEmpty(font.name)
            && font.name.ToLowerInvariant().Contains("simhei");
    }

    /// <summary>
    /// 获取项目统一的中文字体 SIMHEI。
    /// 调用时机：所有运行时动态创建 Text 的脚本都调用它（例如 CreateText、CreateFloatingText、提示框构造函数）。
    /// 参数 preferred：调用方手头已有的字体（例如 Inspector 拖入的 chineseFont、场景文字的 font），可以为 null。
    /// 返回值：始终优先返回 SIMHEI；如果整个场景都找不到 SIMHEI，会打红色错误日志并使用内置字体兜底避免程序崩溃。
    /// 为什么优先检查名字而不是直接信任 preferred：防止旧场景或老预制体里残留了 Arial/LegacyRuntime，被直接传进来继续用。
    /// </summary>
    public static Font GetFont(Font preferred = null)
    {
        // 1. 调用方给的字体如果是 SIMHEI，直接用，并记进缓存。
        if (IsSimHei(preferred))
        {
            cachedSimHeiFont = preferred;
            return preferred;
        }

        // 2. 上次已经找到过 SIMHEI，直接复用。
        if (IsSimHei(cachedSimHeiFont))
        {
            return cachedSimHeiFont;
        }

        // 3. 从顶栏的位置文字上找：顶栏在五个界面都有，且规则要求它用 SIMHEI。
        TopBarController topBar = Object.FindObjectOfType<TopBarController>();
        if (topBar != null && topBar.locationText != null && IsSimHei(topBar.locationText.font))
        {
            cachedSimHeiFont = topBar.locationText.font;
            return cachedSimHeiFont;
        }

        // 4. 从场景里任意一段文字上找 SIMHEI。
        Text[] sceneTexts = Object.FindObjectsOfType<Text>();
        foreach (Text text in sceneTexts)
        {
            if (text != null && IsSimHei(text.font))
            {
                cachedSimHeiFont = text.font;
                return cachedSimHeiFont;
            }
        }

        // 5. 场景里实在找不到 SIMHEI：不允许悄悄换字体，必须打错误日志提示开发缺字体。
        Debug.LogError("找不到统一字体 " + SimHeiAssetPath + "（SIMHEI），界面文字暂时退回内置字体。请检查场景/预制体的字体引用。");

        if (preferred != null)
        {
            return preferred;
        }

        return Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
    }

    /// <summary>
    /// 场景切换或重新进入 Play 模式时清空静态字体缓存，避免拿到上一次运行留下的旧对象。
    /// 调用时机：Unity 加载第一个场景后自动调用一次。
    /// </summary>
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void ResetCache()
    {
        cachedSimHeiFont = null;
    }
}
