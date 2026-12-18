// 这个脚本负责把美术交来的"白底 JPG 节点图标"批量抠成带透明通道的 PNG，并顺手把导入设置配好。
// 它只放在编辑器里用（Assets/Editor 目录下的脚本不会打进游戏包），挂在任何物体上都不需要。
// 用法：Unity 顶部菜单点 Tools/美术/抠图：处理地图节点图标（去白底）。
// 它和 Assets/Art/Icons/Node/Source 里的原始图片、Assets/Art/Icons/Node 里的输出 PNG 打交道，
// 以后美术换图时，只要把新图覆盖到 Source 里再点一次菜单即可重新生成。

using System;
using System.IO;
using UnityEditor;
using UnityEngine;

public static class NodeIconCropper
{
    // 原始白底 JPG 所在的文件夹（放在 Assets 外不行，放这里方便版本管理）。
    private const string SourceFolder = "Assets/Art/Icons/Node/Source";

    // 抠好后的透明 PNG 输出到这个文件夹。
    private const string OutputFolder = "Assets/Art/Icons/Node";

    // 抠图时认为"接近纯白就是背景"的阈值：d 是像素离白色的距离（0=纯白，1=最黑）。
    // 背景扫描件/JPEG 压缩会有轻微灰白噪点（实测底色约 248,248,248），
    // 所以 d 小于这个值的一律当完全透明，避免留下脏点或灰雾。
    private const float WhiteCutoff = 0.06f;

    // 裁掉四周空白后，主体外面再留一点透明边距（按主体最长边的比例），
    // 这样图片贴到地图节点按钮上时不会顶到边。
    private const float MarginRatio = 0.06f;

    // 输出方形图标的边长（像素）。所有节点图标统一成 512x512，界面里不用再操心尺寸。
    private const int OutputSize = 512;

    // 菜单入口：设计者/开发者点一下就能重新处理 Source 里全部 JPG。
    // 无参数、无返回值；会生成 PNG 文件并触发 Unity 重新导入这些 PNG。
    [MenuItem("Tools/美术/抠图：处理地图节点图标（去白底）")]
    public static void ProcessAll()
    {
        // 输出目录不存在就先建好，免得写文件时找不到地方。
        Directory.CreateDirectory(OutputFolder);

        // 只处理 JPG 原图；按文件名排序，保证每次处理顺序一致、日志好对照。
        string[] sourceFiles = Directory.GetFiles(SourceFolder, "*.jpg");
        Array.Sort(sourceFiles, StringComparer.Ordinal);

        if (sourceFiles.Length == 0)
        {
            Debug.LogWarning("[节点图标抠图] Source 文件夹里没有找到 JPG 原图：" + SourceFolder);
            return;
        }

        foreach (string sourcePath in sourceFiles)
        {
            // 输出文件名沿用原文件名（node_elite.jpg -> node_elite.png），方便和节点类型对应。
            string baseName = Path.GetFileNameWithoutExtension(sourcePath);
            string outputPath = OutputFolder + "/" + baseName + ".png";

            if (CropOne(sourcePath, outputPath))
            {
                Debug.Log("[节点图标抠图] 已生成：" + outputPath);
            }
        }

        AssetDatabase.Refresh();
        Debug.Log("[节点图标抠图] 全部处理完成，共 " + sourceFiles.Length + " 张。");
    }

    /// <summary>
    /// 处理单张图片：把白底变透明 → 裁到主体 → 居中放进正方形 → 缩放到 512x512 → 存成 PNG 并配置 Sprite 导入。
    /// 参数 sourcePath：白底 JPG 的磁盘路径；outputPath：输出的 PNG 的 Unity 项目路径。
    /// 返回 true 表示成功，false 表示这张图读不出来被跳过（不会让后面的图跟着失败）。
    /// </summary>
    private static bool CropOne(string sourcePath, string outputPath)
    {
        // 直接用 File.ReadAllBytes + LoadImage 读原图，不受 Unity 导入设置影响，
        // 这样即使原图在 Unity 里被压缩过，抠图用的也是原始质量的像素。
        byte[] fileBytes = File.ReadAllBytes(sourcePath);
        Texture2D source = new Texture2D(2, 2, TextureFormat.RGBA32, false);
        if (!source.LoadImage(fileBytes))
        {
            Debug.LogError("[节点图标抠图] 无法读取图片：" + sourcePath);
            UnityEngine.Object.DestroyImmediate(source);
            return false;
        }

        Color32[] pixels = source.GetPixels32();
        int width = source.width;
        int height = source.height;

        // 第一步：去白底（分"纯白背景"和"光晕过渡区"两层处理）。
        // 为什么不用简单的"越白越透明"一刀切：那样会把图标自身偏浅的部分（比如休息图标浅绿色的外壳、
        // Boss 图案里深色盘面）也一起变成半透明，看起来像被洗掉了一层颜色。
        // 所以这里改成：
        //   1) 把接近纯白的像素当成背景种子（包括被主体包住的封闭白色区域，比如普通战斗图标里
        //      红色六边形边框和中间红剑之间的白色空隙）；
        //   2) 从种子向四周扩散一圈，把外发光那种"渐渐变白"的半透明光晕识别出来；
        //   3) 只有种子和光晕区才做透明 + 反混合，主体其他像素一律保持不透明、颜色原样保留。
        float cutoff = WhiteCutoff;

        // 第一小步：给整张图算"离白色多远"（0=纯白，1=完全不含白）。
        // 用 R、G、B 里最小的那个分量来算：纯白三通道都是 1，min=1；越鲜艳/越暗的像素 min 越小。
        float[] whiteness = new float[width * height];
        for (int i = 0; i < pixels.Length; i++)
        {
            Color32 c = pixels[i];
            float minChannel = Mathf.Min(c.r / 255f, Mathf.Min(c.g / 255f, c.b / 255f));
            whiteness[i] = 1f - minChannel;
        }

        // 第二小步：种子 = 接近纯白的像素，直接进队列准备扩散。
        // visited 记录哪些像素属于"背景或光晕区"，后面只对它们改透明度。
        bool[] isSoftBackground = new bool[width * height];
        System.Collections.Generic.Queue<int> queue = new System.Collections.Generic.Queue<int>();
        for (int i = 0; i < whiteness.Length; i++)
        {
            if (whiteness[i] <= cutoff)
            {
                isSoftBackground[i] = true;
                queue.Enqueue(i);
            }
        }

        // 扩散阈值：离白色距离小于等于这个值的像素会被跟着"染"成背景/光晕区。
        // 取 0.3 左右是为了包住外发光由白渐变到彩色的那一圈，又不会钻进主体内部较深的颜色里。
        const float GlowExpandThreshold = 0.3f;
        while (queue.Count > 0)
        {
            int index = queue.Dequeue();
            int x = index % width;
            int y = index / width;

            // 向上、下、左、右四个邻居扩散；不跨出图片边界。
            if (x > 0) TryExpand(index - 1, whiteness, isSoftBackground, queue, GlowExpandThreshold);
            if (x < width - 1) TryExpand(index + 1, whiteness, isSoftBackground, queue, GlowExpandThreshold);
            if (y > 0) TryExpand(index - width, whiteness, isSoftBackground, queue, GlowExpandThreshold);
            if (y < height - 1) TryExpand(index + width, whiteness, isSoftBackground, queue, GlowExpandThreshold);
        }

        // 第三小步：只对背景/光晕区算半透明并反混合，其余像素原样保留。
        // 反混合：原本 显示色 = 前景色 * alpha + 白色 * (1 - alpha)，
        // 所以 前景色 = (显示色 - 白色 * (1 - alpha)) / alpha；
        // 不反混合的话，半透明光晕边缘会残留发白的杂色。
        for (int i = 0; i < pixels.Length; i++)
        {
            if (!isSoftBackground[i])
            {
                // 主体像素：把 alpha 明确设为 255，颜色就是原图颜色，不做任何改动。
                Color32 opaque = pixels[i];
                pixels[i] = new Color32(opaque.r, opaque.g, opaque.b, 255);
                continue;
            }

            float d = whiteness[i];
            if (d <= cutoff)
            {
                // 纯白（或接近纯白）背景，直接全透明。
                pixels[i] = new Color32(0, 0, 0, 0);
                continue;
            }

            // 光晕过渡：离白色越远越不透明，到扩散阈值处恢复正常不透明度。
            float alpha = Mathf.Clamp01((d - cutoff) / (GlowExpandThreshold - cutoff));

            Color32 c = pixels[i];
            float r = c.r / 255f;
            float g = c.g / 255f;
            float b = c.b / 255f;
            float invAlpha = 1f / alpha;
            float fr = Mathf.Clamp01((r - (1f - alpha)) * invAlpha);
            float fg = Mathf.Clamp01((g - (1f - alpha)) * invAlpha);
            float fb = Mathf.Clamp01((b - (1f - alpha)) * invAlpha);

            pixels[i] = new Color32(
                (byte)(fr * 255f),
                (byte)(fg * 255f),
                (byte)(fb * 255f),
                (byte)(alpha * 255f));
        }

        // 第二步：找出真正有内容的像素范围，用来裁掉四周大片空白。
        // 只统计 alpha 大于 24（约 10%）的像素，避免 JPEG 边缘噪点把边界撑大。
        int minX = width, minY = height, maxX = -1, maxY = -1;
        for (int y = 0; y < height; y++)
        {
            for (int x = 0; x < width; x++)
            {
                if (pixels[y * width + x].a > 24)
                {
                    if (x < minX) minX = x;
                    if (x > maxX) maxX = x;
                    if (y < minY) minY = y;
                    if (y > maxY) maxY = y;
                }
            }
        }

        // 整张图全是透明（比如原图本来就是空白）就跳过，别生成一张空图。
        if (maxX < minX || maxY < minY)
        {
            Debug.LogWarning("[节点图标抠图] 图片里没有识别到主体，已跳过：" + sourcePath);
            UnityEngine.Object.DestroyImmediate(source);
            return false;
        }

        int contentWidth = maxX - minX + 1;
        int contentHeight = maxY - minY + 1;

        // 第三步：把主体放进一个正方形画布中央，四周按比例留透明边距。
        // 主体最长边加上两边边距后作为输出边长基准，这样不管原图是竖长还是横宽，图标都不会被切。
        int longestSide = Mathf.Max(contentWidth, contentHeight);
        int padding = Mathf.CeilToInt(longestSide * MarginRatio);
        int squareSide = longestSide + padding * 2;

        Color32[] squarePixels = new Color32[squareSide * squareSide];
        // 默认全部透明（结构体默认就是全 0，包括 alpha=0）。
        int offsetX = (squareSide - contentWidth) / 2;
        int offsetY = (squareSide - contentHeight) / 2;

        for (int y = 0; y < contentHeight; y++)
        {
            int srcRow = (minY + y) * width + minX;
            int dstRow = (offsetY + y) * squareSide + offsetX;
            for (int x = 0; x < contentWidth; x++)
            {
                squarePixels[dstRow + x] = pixels[srcRow + x];
            }
        }

        // 第四步：把正方形图缩放到统一的 512x512。
        // 这里手工做双线性插值（同时插值颜色和 alpha），避免依赖 Graphics.Blit 等可能需要渲染环境的接口。
        Color32[] finalPixels = new Color32[OutputSize * OutputSize];
        float scale = (float)squareSide / OutputSize;
        for (int y = 0; y < OutputSize; y++)
        {
            // 像素中心映射，减 0.5 是为了不让图像整体偏半个像素。
            float sy = (y + 0.5f) * scale - 0.5f;
            int y0 = Mathf.Clamp(Mathf.FloorToInt(sy), 0, squareSide - 1);
            int y1 = Mathf.Clamp(y0 + 1, 0, squareSide - 1);
            float ty = Mathf.Clamp01(sy - y0);

            for (int x = 0; x < OutputSize; x++)
            {
                float sx = (x + 0.5f) * scale - 0.5f;
                int x0 = Mathf.Clamp(Mathf.FloorToInt(sx), 0, squareSide - 1);
                int x1 = Mathf.Clamp(x0 + 1, 0, squareSide - 1);
                float tx = Mathf.Clamp01(sx - x0);

                // 四个角采样后先按 alpha 加权混合颜色，再单独插值 alpha，
                // 否则透明像素的黑色会渗进发光边缘，形成黑边。
                Color32 p00 = squarePixels[y0 * squareSide + x0];
                Color32 p10 = squarePixels[y0 * squareSide + x1];
                Color32 p01 = squarePixels[y1 * squareSide + x0];
                Color32 p11 = squarePixels[y1 * squareSide + x1];

                float w00 = (1f - tx) * (1f - ty);
                float w10 = tx * (1f - ty);
                float w01 = (1f - tx) * ty;
                float w11 = tx * ty;

                float a = p00.a * w00 + p10.a * w10 + p01.a * w01 + p11.a * w11;
                if (a <= 0.01f)
                {
                    finalPixels[y * OutputSize + x] = new Color32(0, 0, 0, 0);
                    continue;
                }

                // 按 alpha 加权求颜色，等价于预乘 alpha 的插值，能防止透明区域拖黑边。
                float r = (p00.r * p00.a * w00 + p10.r * p10.a * w10 + p01.r * p01.a * w01 + p11.r * p11.a * w11) / a;
                float g = (p00.g * p00.a * w00 + p10.g * p10.a * w10 + p01.g * p01.a * w01 + p11.g * p11.a * w11) / a;
                float b = (p00.b * p00.a * w00 + p10.b * p10.a * w10 + p01.b * p01.a * w01 + p11.b * p11.a * w11) / a;

                finalPixels[y * OutputSize + x] = new Color32(
                    (byte)Mathf.Clamp(r, 0f, 255f),
                    (byte)Mathf.Clamp(g, 0f, 255f),
                    (byte)Mathf.Clamp(b, 0f, 255f),
                    (byte)Mathf.Clamp(a, 0f, 255f));
            }
        }

        // 第五步：把处理好的像素写进新贴图并保存成 PNG（PNG 会完整保留 alpha 通道）。
        Texture2D output = new Texture2D(OutputSize, OutputSize, TextureFormat.RGBA32, false);
        output.SetPixels32(finalPixels);
        output.Apply();

        byte[] pngBytes = output.EncodeToPNG();
        File.WriteAllBytes(outputPath, pngBytes);

        // 用完的临时贴图要销毁，否则编辑器里会一直占着内存并报泄漏警告。
        UnityEngine.Object.DestroyImmediate(source);
        UnityEngine.Object.DestroyImmediate(output);

        // 第六步：把这枚 PNG 的导入设置配好——当成单张 Sprite、开启透明通道、最高 512。
        // 不配置的话 Unity 默认会当普通贴图，拖进 Image 组件时可能选不到或边缘发黑。
        AssetDatabase.ImportAsset(outputPath);
        TextureImporter importer = AssetImporter.GetAtPath(outputPath) as TextureImporter;
        if (importer != null)
        {
            importer.textureType = TextureImporterType.Sprite;
            importer.spriteImportMode = SpriteImportMode.Single;
            importer.alphaIsTransparency = true;
            importer.mipmapEnabled = false;
            importer.maxTextureSize = OutputSize;
            importer.textureCompression = TextureImporterCompression.Uncompressed;
            importer.SaveAndReimport();
        }

        return true;
    }

    /// <summary>
    /// 洪水填充用的小工具：如果邻居像素还没被标记成"背景/光晕区"，并且它离白色足够近
    /// （说明是外发光的渐变边缘或封闭白色空隙），就把它标记并加进队列，等下一轮继续扩散。
    /// 参数 index：邻居像素在数组里的下标；whiteness：每个像素离白色的距离；
    /// isSoftBackground：是否已标记为背景/光晕区的标记数组；queue：待处理的像素队列；
    /// maxDistance：允许被扩散到的最大"离白色距离"。
    /// 无返回值，会修改 isSoftBackground 和 queue。
    /// </summary>
    private static void TryExpand(int index, float[] whiteness, bool[] isSoftBackground,
        System.Collections.Generic.Queue<int> queue, float maxDistance)
    {
        if (isSoftBackground[index]) return;
        if (whiteness[index] > maxDistance) return;

        isSoftBackground[index] = true;
        queue.Enqueue(index);
    }
}
