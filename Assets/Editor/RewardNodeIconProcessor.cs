// ============================================================================
// 文件名：RewardNodeIconProcessor.cs
// 所在目录：Assets/Editor/
// 负责什么：把美术给的第 7 张地图节点图标（奖励节点，品红色/粉红色底 + 右下角水印）
//           抠成透明背景、裁掉水印和四周空白边、缩放到统一 512x512，并导出为带透明通道的 PNG
//           到 Assets/Art/Icons/Node/node_reward.png，按 Sprite 导入。
// 挂在哪里：编辑器脚本，不挂在任何游戏物体上，只在 Unity 菜单里运行。
// 和哪些脚本配合：处理后的 node_reward.png 后续会被 MapUIController 作为“奖励节点”图标使用。
//                 现有的 NodeIconProcessor 只处理白底 JPG，这张奖励节点原图是品红底 PNG，
//                 用白底公式会把品红色残留成脏边，所以单独写一个按“指定背景色”反混合的脚本。
// 怎么用：菜单栏 Tools > 美术 > 处理奖励节点图标抠图（品红底），可重复运行。
// 原始图：ArtInbox/node_reward_raw.png（放在 Assets 外，避免 Unity 把草稿也导入）。
// ============================================================================

using System.IO;
using UnityEditor;
using UnityEngine;

/// <summary>
/// 奖励节点图标抠图工具（编辑器菜单脚本）。
/// 原理：已知背景近似纯色（品红偏粉，约 RGB 241,53,128，带一点点噪点），
/// 用 Color-to-Alpha 反混合公式把背景色从像素里“减掉”，得到半透明边缘和还原后的主体颜色。
/// </summary>
public static class RewardNodeIconProcessor
{
    /// <summary>原始图路径（相对项目根，故意放在 Assets 外）。</summary>
    private const string RawPath = "ArtInbox/node_reward_raw.png";

    /// <summary>输出 PNG 相对 Assets 的路径。</summary>
    private const string OutputAssetPath = "Assets/Art/Icons/Node/node_reward.png";

    /// <summary>输出边长（像素）。和其他节点图标统一 512x512。</summary>
    private const int OutputSize = 512;

    /// <summary>主体在输出画布中的最大占比，留一圈透明边距。</summary>
    private const float ContentFillRatio = 0.94f;

    /// <summary>透明度低于这个阈值直接当完全透明，避免背景噪点留下脏雾。</summary>
    private const float AlphaFloor = 0.07f;

    /// <summary>
    /// 距离抠图的“噪声容差”（RGB 欧氏距离，0~441）。像素与背景色的距离小于这个值就当作纯背景噪点，完全透明。
    /// 原图背景品红带噪点（RGB 在 241±7 / 53±5 / 128±5 左右），距离约 10 以内；设 28 留足余量。
    /// </summary>
    private const float BackgroundNoiseTolerance = 28f;

    /// <summary>
    /// 距离抠图的“完全不透明距离”：像素与背景色距离大于等于这个值就当作完全不透明，直接保留原色。
    /// 为什么用距离而不是逐通道公式：原图主体是暗色金属（近黑）加青色/金色高光，
    /// 逐通道反混合会把暗色不透明像素误判成半透明并导致颜色偏绿发白；按整体距离判断则暗色主体距离很远，必然是 1。
    /// </summary>
    private const float MatteOpaqueDistance = 150f;

    /// <summary>反混合时每个像素计算 alpha 用的背景色（从原图四角取样得到的平均色）。</summary>
    private static readonly Color BackgroundColor = new Color(241f / 255f, 53f / 255f, 128f / 255f, 1f);

    /// <summary>
    /// 右下角“豆包 AI 生成”水印的清除范围（原图坐标，y 从下往上数，和 Unity GetPixels32 一致）。
    /// 原图 384x384：水印在顶部向下数 y≈363~375、x≈316~374，对应 Unity 坐标 y≈8~20、x≈316~374。
    /// 主体包围盒最高只到顶部向下数 y=342（Unity y=41），所以清掉 y&lt;=30 且 x&gt;=280 的区域是安全的。
    /// </summary>
    private const int WatermarkMaxUnityY = 30;
    private const int WatermarkMinX = 280;

    /// <summary>
    /// 菜单入口：Tools > 美术 > 处理奖励节点图标抠图（品红底）。
    /// 调用时机：开发者在 Unity 菜单栏点击时触发。
    /// 副作用：读取 ArtInbox/node_reward_raw.png，生成并覆盖 Assets/Art/Icons/Node/node_reward.png，
    ///         并设置为 Sprite 导入。
    /// </summary>
    [MenuItem("Tools/美术/处理奖励节点图标抠图（品红底）")]
    public static void Process()
    {
        string projectRoot = Path.GetDirectoryName(Application.dataPath);
        string rawFullPath = Path.Combine(projectRoot, RawPath);
        string outDir = Path.Combine(Application.dataPath, "Art/Icons/Node");
        if (!Directory.Exists(outDir))
        {
            Directory.CreateDirectory(outDir);
        }

        if (!File.Exists(rawFullPath))
        {
            Debug.LogError("[RewardNodeIconProcessor] 找不到原始图片：" + rawFullPath);
            return;
        }

        byte[] rawBytes = File.ReadAllBytes(rawFullPath);
        Texture2D source = new Texture2D(2, 2, TextureFormat.RGBA32, false);
        if (!source.LoadImage(rawBytes, false))
        {
            Debug.LogError("[RewardNodeIconProcessor] 图片解码失败：" + rawFullPath);
            Object.DestroyImmediate(source);
            return;
        }

        Texture2D result = BuildTransparentIcon(source);
        int srcWidth = source.width;
        int srcHeight = source.height;
        Object.DestroyImmediate(source);

        string outFullPath = Path.GetFullPath(OutputAssetPath);
        File.WriteAllBytes(outFullPath, result.EncodeToPNG());
        Object.DestroyImmediate(result);

        ConfigureAsSprite(OutputAssetPath);
        AssetDatabase.Refresh();

        Debug.Log("[RewardNodeIconProcessor] 奖励节点图标抠图完成：" + OutputAssetPath
            + "（原图 " + srcWidth + "x" + srcHeight + " → " + OutputSize + "x" + OutputSize + "）。");
    }

    /// <summary>
    /// 把品红底原图处理成透明背景、裁掉水印和空白、居中缩放到统一 512x512。
    /// 调用时机：Process 解码原图后调用。
    /// 参数 source：解码出的原图纹理。返回值：新的 512x512 RGBA 纹理。
    /// </summary>
    private static Texture2D BuildTransparentIcon(Texture2D source)
    {
        int w = source.width;
        int h = source.height;
        Color32[] srcPixels = source.GetPixels32();
        Color32[] cutPixels = new Color32[w * h];

        int minX = w, minY = h, maxX = -1, maxY = -1;

        for (int y = 0; y < h; y++)
        {
            for (int x = 0; x < w; x++)
            {
                int index = y * w + x;

                // 先把右下角水印区域直接抹成透明（在主体包围盒之外，不影响主体）。
                if (y <= WatermarkMaxUnityY && x >= WatermarkMinX)
                {
                    cutPixels[index] = new Color32(0, 0, 0, 0);
                    continue;
                }

                Color32 c = srcPixels[index];
                Color pixel = new Color(c.r / 255f, c.g / 255f, c.b / 255f, 1f);

                // 距离抠图：先算这个像素和背景色的 RGB 欧氏距离（单位换算成 0~255 的刻度，方便调参）。
                float dr = (c.r - BackgroundColor.r * 255f);
                float dg = (c.g - BackgroundColor.g * 255f);
                float db = (c.b - BackgroundColor.b * 255f);
                float distance = Mathf.Sqrt(dr * dr + dg * dg + db * db);

                // 距离在 [噪声容差, 完全不透明距离] 之间线性映射成透明度；
                // 小于容差算背景噪点（透明），大于上限算完全不透明（原色保留）。
                float alpha = Mathf.Clamp01((distance - BackgroundNoiseTolerance) / (MatteOpaqueDistance - BackgroundNoiseTolerance));

                if (alpha < AlphaFloor)
                {
                    cutPixels[index] = new Color32(0, 0, 0, 0);
                    continue;
                }

                float r;
                float g;
                float b;
                if (alpha >= 0.999f)
                {
                    // 完全不透明：直接保留原色，不参与反混合，避免暗色金属被拉偏颜色。
                    r = pixel.r;
                    g = pixel.g;
                    b = pixel.b;
                }
                else
                {
                    // 半透明边缘（主体和背景混合的抗锯齿像素）：减掉混进去的背景色，还原主体颜色，避免留粉边。
                    // 原色 = (当前色 - 背景色 × (1 - alpha)) / alpha
                    r = Mathf.Clamp01((pixel.r - BackgroundColor.r * (1f - alpha)) / alpha);
                    g = Mathf.Clamp01((pixel.g - BackgroundColor.g * (1f - alpha)) / alpha);
                    b = Mathf.Clamp01((pixel.b - BackgroundColor.b * (1f - alpha)) / alpha);
                }

                byte rb = ClampToByte(r * 255f);
                byte gb = ClampToByte(g * 255f);
                byte bb = ClampToByte(b * 255f);
                byte ab = ClampToByte(alpha * 255f);
                cutPixels[index] = new Color32(rb, gb, bb, ab);

                // 只有比较实心的像素参与裁剪包围盒，避免极淡的噪点把包围盒撑大。
                if (ab >= 24)
                {
                    if (x < minX) minX = x;
                    if (x > maxX) maxX = x;
                    if (y < minY) minY = y;
                    if (y > maxY) maxY = y;
                }
            }
        }

        // 兜底：整张图都透明时返回透明画布。
        if (maxX < minX || maxY < minY)
        {
            return MakeTransparentCanvas();
        }

        int boxW = maxX - minX + 1;
        int boxH = maxY - minY + 1;

        float targetMaxSide = OutputSize * ContentFillRatio;
        float scale = Mathf.Min(targetMaxSide / boxW, targetMaxSide / boxH);

        int destW = Mathf.Max(1, Mathf.RoundToInt(boxW * scale));
        int destH = Mathf.Max(1, Mathf.RoundToInt(boxH * scale));
        int offsetX = (OutputSize - destW) / 2;
        int offsetY = (OutputSize - destH) / 2;

        Color32[] dstPixels = new Color32[OutputSize * OutputSize];
        for (int i = 0; i < dstPixels.Length; i++) dstPixels[i] = new Color32(0, 0, 0, 0);

        // 用预乘 alpha 的双线性采样缩放，避免透明边缘出现暗边或亮边。
        for (int dy = 0; dy < destH; dy++)
        {
            float srcY = minY + (dy + 0.5f) / scale - 0.5f;
            for (int dx = 0; dx < destW; dx++)
            {
                float srcX = minX + (dx + 0.5f) / scale - 0.5f;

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

    /// <summary>生成一张全透明的 512x512 画布。</summary>
    private static Texture2D MakeTransparentCanvas()
    {
        Texture2D empty = new Texture2D(OutputSize, OutputSize, TextureFormat.RGBA32, false);
        Color32[] clear = new Color32[OutputSize * OutputSize];
        for (int i = 0; i < clear.Length; i++) clear[i] = new Color32(0, 0, 0, 0);
        empty.SetPixels32(clear);
        empty.Apply();
        return empty;
    }

    /// <summary>四邻域双线性采样，返回预乘 alpha 的颜色。</summary>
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

    /// <summary>读取单个像素的预乘颜色，越界返回全透明。</summary>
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

    /// <summary>把浮点颜色分量夹到 0~255 字节。</summary>
    private static byte ClampToByte(float value)
    {
        int v = Mathf.RoundToInt(value);
        if (v < 0) v = 0;
        if (v > 255) v = 255;
        return (byte)v;
    }

    /// <summary>把生成的 PNG 设置为 Sprite 导入并开启透明通道。</summary>
    private static void ConfigureAsSprite(string assetPath)
    {
        AssetDatabase.ImportAsset(assetPath, ImportAssetOptions.ForceUpdate);
        TextureImporter importer = AssetImporter.GetAtPath(assetPath) as TextureImporter;
        if (importer == null)
        {
            Debug.LogWarning("[RewardNodeIconProcessor] 找不到导入器：" + assetPath);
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
