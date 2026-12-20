// ============================================================================
// 【临时冒烟测试启动器 · 最终要删除】
//
// 这个文件配合 Assets/Scripts/TemporarySmokeTestRunner.cs 使用，是为了不依赖鼠标和 MCP 的
// Play 控制，让开发者点一下菜单就能自动跑一遍快速冒烟测试。
// 最终交付前整份删除。
//
// 负责什么：在 Unity 顶部菜单 “Tools/临时测试/运行快速冒烟测试（最终删除）” 里设置一个
// EditorPrefs 标记，然后让编辑器进入 Play 模式；运行时的 TemporarySmokeTestRunner 会读取这个标记
// 自动开始检查，跑完自己退出 Play，并把结果写到 Temp/SmokeTestResult.txt。
//
// 放在 Assets/Editor 文件夹里，只在编辑器里运行，不会进入打包后的游戏。
// ============================================================================

using UnityEditor;
using UnityEngine;

/// <summary>
/// 临时冒烟测试的编辑器菜单入口。最终要删除。
/// </summary>
public static class TemporarySmokeTestLauncher
{
    /// <summary>
    /// 菜单入口：请求运行一次冒烟测试并进入 Play 模式。
    /// 调用时机：开发者在 Unity 顶部菜单点击 Tools/临时测试/运行快速冒烟测试（最终删除）。
    /// 没有参数，也没有返回值。
    /// 副作用：写入 EditorPrefs 标记（测试结束由 Runner 自动清掉），并让编辑器进入播放模式。
    /// </summary>
    [MenuItem("Tools/临时测试/运行快速冒烟测试（最终删除）")]
    public static void StartTemporarySmokeTest()
    {
        if (EditorApplication.isPlaying || EditorApplication.isPlayingOrWillChangePlaymode)
        {
            Debug.LogWarning("[临时冒烟测试] 当前已经在播放模式或正在切换，请先停止再点菜单。");
            return;
        }

        EditorPrefs.SetBool(TemporarySmokeTestRunner.RequestFlagKey, true);
        EditorApplication.EnterPlaymode();
        Debug.Log("[临时冒烟测试] 已请求进入 Play 模式，测试完成后会自动退出，结果见 Temp/SmokeTestResult.txt。");
    }

    /// <summary>
    /// 辅助菜单：如果上次测试中途手动停止了 Play，标记可能残留，点这个可以手动清掉。
    /// 调用时机：开发者在测试异常中断后点击 Tools/临时测试/清除冒烟测试标记（最终删除）。
    /// </summary>
    [MenuItem("Tools/临时测试/清除冒烟测试标记（最终删除）")]
    public static void ClearTemporarySmokeTestFlag()
    {
        EditorPrefs.SetBool(TemporarySmokeTestRunner.RequestFlagKey, false);
        Debug.Log("[临时冒烟测试] 已清除运行标记。");
    }
}
