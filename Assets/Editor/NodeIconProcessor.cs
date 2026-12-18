// ============================================================================
// 文件名：NodeIconProcessor.cs
// 所在目录：Assets/Editor/
// 负责什么：把美术给的“白底 JPG”地图节点图标，自动抠掉白色背景、裁掉四周多余白边、
//           缩放到统一 512x512 并导出为带透明通道的 PNG，放到 Assets/Art/Icons/Node/ 里。
// 挂在哪里：这是编辑器脚本（Editor 文件夹），不挂在任何游戏物体上，只在 Unity 菜单里运行。
// 和谁配合：处理后的 PNG 由 Unity 按 Sprite 导入，后续在地图界面（MapUIController）里
//           作为节点图标使用。原始 JPG 放在项目根目录的 ArtInbox/ 里，不放进 Assets，
//           这样 Unity 不会把草稿图也当成游戏资源导入。
// 怎么用：  菜单栏 Tools > 美术 > 处理节点图标抠图，点一下即可，可重复运行（每次覆盖旧结果）。
// ============================================================================

using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;

/// <summary>
/// 地图节点图标批量抠图工具（编辑器菜单脚本）。
/// 为什么不用外部 Python / PowerShell：项目机器上没有装 Python，PowerShell 调图像库又容易卡，
/// 而 Unity 自带 Texture2D.LoadImage 能直接解码 JPG，还能直接写 PNG，所以放在 Unity 里最省事。
/// </summary>
public static class NodeIconProcessor
{
    /// <summary>原始图片所在目录（相对项目根目录，故意放在 Assets 外，避免被 Unity 导入）。</summary>
    private const string RawFolder = "ArtInbox";

    /// <summary>处理后的透明 PNG 输出目录（相对项目根目录，位于 Assets 内，Unity 会自动导入）。</summary>
    private const string OutputFolder = "Assets/Art/Icons/Node";

    /// <summary>输出图片的边长（像素）。节点图标统一做成 512x512 的正方形，方便界面等比显示。</summary>
    private const int OutputSize = 512;

    /// <summary>主体占输出画布的比例，留出一圈透明边距，避免图标贴到画布边缘。</summary>
    private const float ContentFillRatio = 0.94f;

    /// <summary>
    /// 亮度（三个通道里最小的那个值）高于等于这个值就当作纯背景，直接全透明。
    /// 为什么要这个阈值：JPG 压缩后“白底”常常不是纯 255，而是 248~252 左右的灰白噪点，
    /// 不设阈值这些噪点会留下淡淡的半透明脏雾。
    /// </summary>
    private const int WhiteCutoff = 238;

    /// <summary>
    /// 透明度的最低阈值：算出的小数透明度低于它就当完全透明，避免背景残留极淡的噪点。
    /// </summary>
    private const float AlphaFloor = 0.06f;

    /// <summary>
    /// 原始图文件名和输出文件名的对应表（左边是 ArtInbox 里的文件名，右边是不带扩展名的输出名）。
    /// 顺序：精英怪、事件、休息、第三区域最终 Boss、第一/二区域 Boss、普通战斗。
    /// </summary>
    private static readonly string[,] FileList = new string[,]
    {
        { "node_elite_raw.jpg", "node_elite" },
        { "node_event_raw.jpg", "node_event" },
        { "node_rest_raw.jpg", "node_rest" },
        { "node_boss_final_raw.jpg", "node_boss_final" },
        { "node_boss_raw.jpg", "node_boss" },
        { "node_normal_raw.jpg", "node_normal" },
    };

    /// <summary>
    /// 菜单入口：Tools > 美术 > 处理节点图标抠图。
    /// 调用时机：设计师在 Unity 菜单栏点击时触发。
    /// 参数：无。
    /// 副作用：读取 ArtInbox 里的 JPG，在 Assets/Art/Icons/Node 下生成/覆盖 PNG，
    ///        并把这些 PNG 的导入设置改为 Sprite、开启透明通道，最后刷新资源数据库。
    /// </summary>
    [MenuItem("Tools/美术/处理节点图标抠图")]
    public static void ProcessAll()
    {
        // 把相对路径拼成绝对路径，方便直接读写文件
        string projectRoot = Path.GetDirectoryName(Application.dataPath);
        string rawDir = Path.Combine(projectRoot, RawFolder);
        string outDir = Path.Combine(Application.dataPath, "Art/Icons/Node");

        // 输出目录不存在就先建好（连同中间层文件夹）
        if (!Directory.Exists(outDir))
        {
            Directory.CreateDirectory(outDir);
        }

        int successCount = 0;
        for (int i = 0; i < FileList.GetLength(0); i++)
        {
            string rawName = FileList[i, 0];
            string outName = FileList[i, 1];
            string rawPath = Path.Combine(rawDir, rawName);

            if (!File.Exists(rawPath))
            {
                Debug.LogWarning($"[NodeIconProcessor] 找不到原始图片：{rawPath}，跳过 {outName}。");
                continue;
            }

            // 读取 JPG 字节并交给 Unity 解码成纹理
            byte[] rawBytes = File.ReadAllBytes(rawPath);
            Texture2D source = new Texture2D(2, 2, TextureFormat.RGBA32, false);
            if (!source.LoadImage(rawBytes, false))
            {
                Debug.LogError($"[NodeIconProcessor] 图片解码失败：{rawPath}。");
                Object.DestroyImmediate(source);
                continue;
            }

            // 抠白底 + 裁剪 + 缩放成 512x512
            Texture2D result = BuildTransparentIcon(source);
            Object.DestroyImmediate(source);

            // 导出 PNG 并覆盖旧文件
            string outPath = Path.Combine(outDir, outName + ".png");
            File.WriteAllBytes(outPath, result.EncodeToPNG());
            Object.DestroyImmediate(result);

            // 按相对 Assets 的路径设置 Sprite 导入参数
            string assetPath = $"Assets/Art/Icons/Node/{outName}.png";
            ConfigureAsSprite(assetPath);

            successCount++;
            Debug.Log($"[NodeIconProcessor] 已生成透明图标：{assetPath}");
        }

        // 统一刷新，让 Unity 识别新生成的 PNG 和设置
        AssetDatabase.Refresh();
        Debug.Log($"[NodeIconProcessor] 节点图标抠图完成，共 {successCount} 张。");
    }

    /// <summary>
    /// 把一张白底纹理处理成透明背景、居中、统一 512x512 的图标。
    /// 调用时机：ProcessAll 解码完原始图后调用。
    /// 参数 source：解码出来的原始纹理（白底 JPG）。
    /// 返回：新的 512x512 RGBA 纹理（背景透明，主体居中留边）。
    /// 不修改传入的 source。
    /// </summary>
    private static Texture2D BuildTransparentIcon(Texture2D source)
    {
        int w = source.width;
        int h = source.height;
        Color32[] srcPixels = source.GetPixels32();

        // 先把每个像素按“白底转透明”公式算出透明度，并记录主体包围盒
        Color32[] cutPixels = new Color32[w * h];
        int minX = w, minY = h, maxX = -1, maxY = -1;

        for (int y = 0; y < h; y++)
        {
            for (int x = 0; x < w; x++)
            {
                int index = y * w + x;
                Color32 c = srcPixels[index];

                // JPG 的白底常带一点灰白噪点（比如 248），先按阈值直接判为纯背景
                int minChannel = Mathf.Min(c.r, Mathf.Min(c.g, c.b));
                if (minChannel >= WhiteCutoff)
                {
                    cutPixels[index] = new Color32(0, 0, 0, 0);
                    continue;
                }

                // 核心公式（反预乘/Color to Alpha，背景是纯白）：
                // 一个像素看起来越“不白”，说明它越不透明。
                // alpha = 1 - 最小通道/255。例如纯红(255,0,0) alpha=1，淡灰(200,200,200) alpha≈0.22。
                float alpha = 1f - minChannel / 255f;
                if (alpha < AlphaFloor)
                {
                    cutPixels[index] = new Color32(0, 0, 0, 0);
                    continue;
                }

                // 再把混进去的白色“减掉”，还原物体本来的颜色，避免发光边缘残留一圈白边：
                // 原色 = (当前色 - 白色 * (1 - alpha)) / alpha
                float invAlpha = 1f / alpha;
                byte r = ClampToByte((c.r - 255f * (1f - alpha)) * invAlpha);
                byte g = ClampToByte((c.g - 255f * (1f - alpha)) * invAlpha);
                byte b = ClampToByte((c.b - 255f * (1f - alpha)) * invAlpha);
                byte a = ClampToByte(alpha * 255f);

                cutPixels[index] = new Color32(r, g, b, a);

                // 只有比较实心的像素才参与包围盒计算，防止极淡的噪点把包围盒撑大
                if (a >= 24)
                {
                    if (x < minX) minX = x;
                    if (x > maxX) maxX = x;
                    if (y < minY) minY = y;
                    if (y > maxY) maxY = y;
                }
            }
        }

        // 全图都是透明（图片空白）时兜底返回一个透明画布，避免后面越界
        if (maxX < minX || maxY < minY)
        {
            Texture2D empty = new Texture2D(OutputSize, OutputSize, TextureFormat.RGBA32, false);
            Color32[] clear = new Color32[OutputSize * OutputSize];
            for (int i = 0; i < clear.Length; i++) clear[i] = new Color32(0, 0, 0, 0);
            empty.SetPixels32(clear);
            empty.Apply();
            return empty;
        }

        // 包围盒宽高（多算 1 是因为 maxX/minX 是包含端点的坐标差）
        int boxW = maxX - minX + 1;
        int boxH = maxY - minY + 1;

        // 计算缩放到 512 画布时主体最多占多少像素（留一圈透明边距）
        float targetMaxSide = OutputSize * ContentFillRatio;
        float scale = Mathf.Min(targetMaxSide / boxW, targetMaxSide / boxH);

        // 计算缩放后主体在画布里的尺寸和居中偏移
        int destW = Mathf.Max(1, Mathf.RoundToInt(boxW * scale));
        int destH = Mathf.Max(1, Mathf.RoundToInt(boxH * scale));
        int offsetX = (OutputSize - destW) / 2;
        int offsetY = (OutputSize - destH) / 2;

        // 输出画布先全部填透明
        Color32[] dstPixels = new Color32[OutputSize * OutputSize];
        for (int i = 0; i < dstPixels.Length; i++) dstPixels[i] = new Color32(0, 0, 0, 0);

        // 用“预乘 alpha 后双线性采样”的方式缩放：
        // 先把颜色乘上透明度再插值，可以避免透明边缘和实心颜色混在一起时出现暗边或白边。
        for (int dy = 0; dy < destH; dy++)
        {
            // 把目标像素中心映射回原图坐标（原图 y 轴向上，和目标一致）
            float srcY = minY + (dy + 0.5f) / scale - 0.5f;
            for (int dx = 0; dx < destW; dx++)
            {
                float srcX = minX + (dx + 0.5f) / scale - 0.5f;

                // 取周围四个源像素做双线性插值
                int x0 = Mathf.FloorToInt(srcX);
                int y0 = Mathf.FloorToInt(srcY);
                float fx = srcX - x0;
                float fy = srcY - y0;

                Color premul = SamplePremultiplied(cutPixels, w, h, x0, y0, fx, fy);
                float outAlpha = premul.a;
                if (outAlpha <= 0.0001f)
                {
                    continue;
                }

                // 预乘颜色除以 alpha 还原成普通颜色
                byte r = ClampToByte(premul.r / outAlpha * 255f);
                byte g = ClampToByte(premul.g / outAlpha * 255f);
                byte b = ClampToByte(premul.b / outAlpha * 255f);
                byte a = ClampToByte(outAlpha * 255f);
                dstPixels[(offsetY + dy) * OutputSize + (offsetX + dx)] = new Color32(r, g, b, a);
            }
        }

        Texture2D output = new Texture2D(OutputSize, OutputSize, TextureFormat.RGBA32, false);
        output.SetPixels32(dstPixels);
        output.Apply();
        return output;
    }

    /// <summary>
    /// 在四个相邻像素之间做双线性采样，返回“预乘了透明度”的颜色（r,g,b 都在 0~1，已乘 alpha）。
    /// 调用时机：BuildTransparentIcon 缩放时对每个目标像素调用。
    /// 参数 cutPixels：已完成抠图的源像素数组；w/h：源图宽高；
    ///      x0/y0：左上角整数坐标；fx/fy：小数偏移（0~1）。
    /// 返回：四像素加权平均后的预乘颜色。越界的像素按完全透明处理，防止边缘出现多余颜色。
    /// </summary>
    private static Color SamplePremultiplied(Color32[] cutPixels, int w, int h, int x0, int y0, float fx, float fy)
    {
        Color c00 = ReadPremultiplied(cutPixels, w, h, x0, y0);
        Color c10 = ReadPremultiplied(cutPixels, w, h, x0 + 1, y0);
        Color c01 = ReadPremultiplied(cutPixels, w, h, x0, y0 + 1);
        Color c11 = ReadPremultiplied(cutPixels, w, h, x0 + 1, y0 + 1);

        Color bottom = Color.Lerp(c00, c10, fx);
        Color top = Color.Lerp(c01, c11, fx);
        return Color.Lerp(bottom, top, fy);
    }

    /// <summary>
    /// 读取单个源像素并返回预乘 alpha 的颜色（r,g,b 乘上 a，都在 0~1 之间）。
    /// 调用时机：SamplePremultiplied 取四邻域像素时调用。
    /// 参数：像素数组、宽高、坐标。
    /// 返回：预乘后的颜色；坐标越界时返回全透明黑色。
    /// </summary>
    private static Color ReadPremultiplied(Color32[] pixels, int w, int h, int x, int y)
    {
        if (x < 0 || x >= w || y < 0 || y >= h)
        {
            return new Color(0f, 0f, 0f, 0f);
        }
        Color32 c = pixels[y * w + x];
        float a = c.a / 255f;
        return new Color(c.r / 255f * a, c.g / 255f * a, c.b / 255f * a, a);
    }

    /// <summary>
    /// 把浮点数夹到 0~255 并四舍五入成字节，避免颜色溢出。
    /// 调用时机：抠图和缩放计算颜色时调用。
    /// 参数 value：计算出来的颜色分量（可能是负数或超过 255 的浮点数）。
    /// 返回：0~255 的字节。
    /// </summary>
    private static byte ClampToByte(float value)
    {
        int v = Mathf.RoundToInt(value);
        if (v < 0) v = 0;
        if (v > 255) v = 255;
        return (byte)v;
    }

    /// <summary>
    /// 把输出 PNG 的导入设置改成 Sprite 并开启透明通道。
    /// 为什么要有这一步：Unity 新导入的 PNG 默认是普通贴图（Texture），
    /// 而界面 Image 组件需要的是 Sprite；同时要打开 Alpha Is Transparency 防止边缘发黑/发白。
    /// 调用时机：每生成一张 PNG 后调用。
    /// 参数 assetPath：相对 Assets 的资源路径，例如 "Assets/Art/Icons/Node/node_elite.png"。
    /// 副作用：修改 TextureImporter 并重新导入该资源。
    /// </summary>
    private static void ConfigureAsSprite(string assetPath)
    {
        AssetDatabase.ImportAsset(assetPath, ImportAssetOptions.ForceUpdate);
        TextureImporter importer = AssetImporter.GetAtPath(assetPath) as TextureImporter;
        if (importer == null)
        {
            Debug.LogWarning($"[NodeIconProcessor] 找不到导入器：{assetPath}");
            return;
        }

        importer.textureType = TextureImporterType.Sprite;
        importer.spriteImportMode = SpriteImportMode.Single;
        importer.alphaIsTransparency = true;
        importer.mipmapEnabled = false;
        importer.maxTextureSize = 512;
        importer.textureCompression = TextureImporterCompression.Uncompressed;
        importer.filterMode = FilterMode.Bilinear;
        importer.SaveAndReimport();
    }
}
