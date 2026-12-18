using System.IO;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEngine;

/// <summary>
/// 一键打包 Windows 独立版（封包）的编辑器脚本。
/// 负责什么：把 Build Settings 里已启用的 4 个场景（主菜单、地图、战斗、休息）打成 Windows 64 位可执行程序，输出到项目根目录的 Build 文件夹。
/// 挂在哪里：编辑器脚本，放在 Assets/Editor 下，只在 Unity 编辑器里起作用，不会被打进最终游戏。
/// 和哪些脚本配合：读取 ProjectSettings/EditorBuildSettings.asset 里的场景列表；可以在菜单 Tools/打包/打包 Windows 独立版 手动点击，
/// 也可以用 Unity 命令行 -batchmode -executeMethod HackCardGameBuild.BuildWindows 自动执行。
/// </summary>
public static class HackCardGameBuild
{
    // 打包输出目录（相对项目根目录）。
    private const string OutputDirectory = "Build/Windows";
    // 打包出来的可执行文件名（不含扩展名）。
    private const string ExecutableName = "HackCardGame.exe";

    /// <summary>
    /// 菜单入口：点击后开始打 Windows 64 位包。
    /// 调用时机：Unity 编辑器顶部菜单 Tools/打包/打包 Windows 独立版。
    /// 没有参数和返回值。副作用：在 Build/Windows 下生成 exe 和配套数据文件，并在控制台打印结果。
    /// </summary>
    [MenuItem("Tools/打包/打包 Windows 独立版")]
    public static void BuildWindowsFromMenu()
    {
        bool success = BuildWindows();
        if (success)
        {
            EditorUtility.DisplayDialog("打包完成", "Windows 版已输出到：" + OutputDirectory, "好");
        }
        else
        {
            EditorUtility.DisplayDialog("打包失败", "请查看 Console 里的红色报错信息。", "好");
        }
    }

    /// <summary>
    /// 真正执行打包的方法，菜单和命令行都调用它。
    /// 调用时机：菜单点击，或 Unity 命令行 -executeMethod HackCardGameBuild.BuildWindows。
    /// 没有参数，没有方法返回值（命令行下失败时用 EditorApplication.Exit 退出码表示失败）。
    /// 副作用：创建输出目录，如果场景列表为空则中断；调用 BuildPipeline.BuildPlayer 生成 exe。
    /// </summary>
    public static void BuildWindowsCommandLine()
    {
        bool success = BuildWindows();
        if (!success)
        {
            // 命令行模式下用非 0 退出码让外部脚本知道打包失败了。
            EditorApplication.Exit(1);
        }
    }

    /// <summary>
    /// 打包核心逻辑，返回是否成功。
    /// 调用时机：上面两个方法调用。
    /// 返回值：true 表示打包成功，false 表示失败（场景为空或 BuildReport 结果不是 Succeeded）。
    /// 副作用：可能创建输出目录并写入打包文件。
    /// </summary>
    public static bool BuildWindows()
    {
        // 收集 Build Settings 里已经勾选的场景，保持原有顺序（主菜单必须是第一个，游戏启动默认进主菜单）。
        var scenes = new System.Collections.Generic.List<string>();
        foreach (EditorBuildSettingsScene scene in EditorBuildSettings.scenes)
        {
            if (scene != null && scene.enabled)
            {
                scenes.Add(scene.path);
            }
        }

        if (scenes.Count == 0)
        {
            Debug.LogError("打包失败：Build Settings 里没有任何已启用的场景。");
            return false;
        }

        // 输出目录不存在就创建。
        if (!Directory.Exists(OutputDirectory))
        {
            Directory.CreateDirectory(OutputDirectory);
        }

        // 配置 Windows 64 位打包参数：目标平台 StandaloneWindows64，输出到 exe 路径。
        BuildPlayerOptions options = new BuildPlayerOptions
        {
            scenes = scenes.ToArray(),
            locationPathName = Path.Combine(OutputDirectory, ExecutableName),
            target = BuildTarget.StandaloneWindows64,
            options = BuildOptions.None
        };

        BuildReport report = BuildPipeline.BuildPlayer(options);
        if (report == null || report.summary.result != BuildResult.Succeeded)
        {
            Debug.LogError("打包失败，结果：" + (report != null ? report.summary.result.ToString() : "无报告"));
            return false;
        }

        Debug.Log("打包成功：" + options.locationPathName + "，大小 " + report.summary.totalSize + " 字节，耗时 " + report.summary.totalTime);
        return true;
    }
}
