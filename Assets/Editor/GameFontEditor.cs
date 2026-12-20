// ============================================================================
// 这个脚本是编辑器端统一字体加载工具（永久规则配套）。
// 所有 Assets/Editor 下的搭建脚本（主菜单、地图、共享顶栏、休息场景等）需要给文字设字体时，
// 都统一调用 GameFontEditor.LoadSimHei()，不要再用 Resources.GetBuiltinResource<Font>(...)。
// 本脚本只在 Unity 编辑器里使用，不会被打包进游戏。
// ============================================================================

using UnityEditor;
using UnityEngine;

/// <summary>
/// 编辑器端统一字体加载工具。只提供静态方法，不需要挂载。
/// </summary>
public static class GameFontEditor
{
    // 统一字体资源路径，和运行时 GameFonts.SimHeiAssetPath 保持一致。
    public const string SimHeiAssetPath = "Assets/Art/SIMHEI.TTF";

    /// <summary>
    /// 从工程里加载 SIMHEI 字体资源。
    /// 调用时机：编辑器搭建菜单脚本创建 Text 之前调用一次，然后把返回的字体传给所有 CreateText。
    /// 返回值：SIMHEI 字体；文件不存在时返回 null 并打警告，提醒检查资源路径。
    /// 为什么不使用内置字体兜底：内置字体不含中文字形，静默兜底会让中文变成方块而且不容易发现。
    /// </summary>
    public static Font LoadSimHei()
    {
        Font font = AssetDatabase.LoadAssetAtPath<Font>(SimHeiAssetPath);
        if (font == null)
        {
            Debug.LogWarning("没有找到统一字体 " + SimHeiAssetPath + "，生成的界面文字可能显示不正常，请检查字体文件是否存在。");
        }

        return font;
    }
}
