// ============================================================================
// 文件名：CardBaseProcessor.cs
// 所在目录：Assets/Editor/
// 负责什么：把美术给的三张“品质基底”原图（低级/中级/高级程序，品红色背景 + 右下角“豆包 AI 生成”水印）
//           抠成透明背景（卡片上半部分的品红窗口变透明、可以透出底层卡图；下半部分描述面板保留），
//           裁出卡片本体并拉伸/缩放到统一的 512x768（2:3），输出到 Assets/Resources/CardBases/ 下，
//           并按 Sprite 导入。运行时 CardVisualBuilder 会用 Resources.Load 读这三张基底。
// 挂在哪里：编辑器脚本，不挂在任何游戏物体上，只在 Unity 菜单里运行。
// 和哪些脚本配合：NodeIconProcessor / RewardNodeIconProcessor 是同一套“距离/颜色抠图 + 预乘双线性缩放”思路的参考；
//                 运行时由 CardVisualBuilder 读取输出后的 PNG。
// 为什么单独写一个：旧的 RewardNodeIconProcessor 固定输出 512x512 的正方形图标、背景色写死偏粉红，
//                 而卡牌基底是 512x768 的竖版图，品红底色也偏亮粉，且需要把小尺寸描边菱形保留下来。
// 怎么用：菜单栏 Tools > 美术 > 处理卡牌品质基底抠图（品红底），可重复运行。
// 原始图：ArtInbox/card_base_common.jpg、card_base_rare.jpg、card_base_legendary.jpg（放在 Assets 外，避免 Unity 当草稿导入）。
// ============================================================================

using System.IO;
using UnityEditor;
using UnityEngine;

/// <summary>
/// 卡牌品质基底抠图工具（编辑器菜单脚本）。
/// 原理：三张基底图都是“品红色背景（外部背景 + 卡片上半部分透明窗口）”+“实体卡片（金属边框、下半部描述面板、左右两个菱形消耗槽）”。
/// 品红色的特点是：R 明显大于 B 且红、蓝都明显高于绿色（r > b + 8、r - g > 45、b - g > 25、g < 150）；
/// 两个菱形消耗槽的描边是蓝/紫色（B 大于 R），不会被这个条件误判成品红，会完整保留下来。
/// 抠图后把卡片本体裁出来，再按像素位置缩放到 512x768，输出带透明通道的 PNG。
/// </summary>
public static class CardBaseProcessor
{
    /// <summary>原始图片所在目录（相对项目根目录，故意放在 Assets 外）。</summary>
    private const string RawFolder = "ArtInbox";

    /// <summary>处理后的透明 PNG 输出目录（相对项目根目录，位于 Resources 下，运行时可按名字直接加载）。</summary>
    private const string OutputFolder = "Assets/Resources/CardBases";

    /// <summary>输出图片宽高（像素）。按规则三张品质基底统一为 512x768（2:3）。</summary>
    private const int OutputWidth = 512;
    private const int OutputHeight = 768;

    /// <summary>
    /// 水印区域：原图底部右侧“豆包 AI 生成”白色字样。
    /// 原图 700x1024，Unity 坐标 y 从下往上时水印落在 y 约 15~36、x 约 576~682。
    /// 这个区域在卡片本体包围盒外面，我们在算包围盒和抠图时都跳过它（让它最终不在卡片范围内），防止把包围盒撑大。
    /// </summary>
    private const int WatermarkMaxUnityY = 70;
    private const int WatermarkMinX = 520;

    /// <summary>
    /// 原图文件名与输出资产名的对应表（左边是 ArtInbox 里的文件名，右边是输出不带扩展名的名字）。
    /// 顺序：低级程序（冷灰白/青框）、中级程序（深蓝+蓝色霓虹框）、高级程序（暗金+琥珀框）。
    /// </summary>
    private static readonly string[,] FileList = new string[,]
    {
        { "card_base_common.jpg", "card_base_common" },
        { "card_base_rare.jpg", "card_base_rare" },
        { "card_base_legendary.jpg", "card_base_legendary" },
    };

    /// <summary>
    /// 判断一个像素是不是“品红背景/品红窗口”，是的话抠成透明。
    /// 调用时机：BuildCardBase 逐像素处理时调用；临时冒烟测试也会用它验证抠图结果。
    /// 参数 c：原图像素颜色。返回值：是品红返回 true，需要透明。
    /// 为什么用这几个条件而不是单一距离：
    ///   1. 外部背景约 (201,47,159)、窗口内部约 (225,70,183)，两者颜色差不少，用固定参考色距离会把窗口误判成半透明残留；
    ///   2. 两个菱形描边是蓝/紫色（如 (147,44,177)、(40,75,175)），共同点是 B 大于 R，按“r > b”就能把它们排除在外，完整保留。
    /// </summary>
    public static bool IsMagenta(Color32 c)
    {
        return c.r > c.b + 8 && c.r - c.g > 45 && c.b - c.g > 25 && c.g < 150;
    }

    /// <summary>
    /// 菜单入口：Tools > 美术 > 处理卡牌品质基底抠图（品红底）。
    /// 调用时机：开发者在 Unity 菜单栏点击时触发。
    /// 副作用：读取 ArtInbox 下的三张基底原图，生成/覆盖 Assets/Resources/CardBases/ 下的三张透明 PNG，并设为 Sprite 导入。
    /// </summary>
    [MenuItem("Tools/美术/处理卡牌品质基底抠图（品红底）")]
    public static void ProcessAll()
    {
        string projectRoot = Path.GetDirectoryName(Application.dataPath);
        string rawDir = Path.Combine(projectRoot, RawFolder);
        string outDir = Path.Combine(Application.dataPath, "Resources/CardBases");
        if (!Directory.Exists(outDir))
        {
            Directory.CreateDirectory(outDir);
        }

        int success = 0;
        for (int i = 0; i < FileList.GetLength(0); i++)
        {
            string rawName = FileList[i, 0];
            string outName = FileList[i, 1];
            string rawPath = Path.Combine(rawDir, rawName);
            if (!File.Exists(rawPath))
            {
                Debug.LogWarning("[CardBaseProcessor] 找不到原始图片：" + rawPath + "，跳过。");
                continue;
            }

            byte[] rawBytes = File.ReadAllBytes(rawPath);
            Texture2D source = new Texture2D(2, 2, TextureFormat.RGBA32, false);
            if (!source.LoadImage(rawBytes, false))
            {
                Debug.LogError("[CardBaseProcessor] 图片解码失败：" + rawPath);
                Object.DestroyImmediate(source);
                continue;
            }

            Texture2D result = BuildCardBase(source);
            int srcW = source.width;
            int srcH = source.height;
            Object.DestroyImmediate(source);

            string outFullPath = Path.Combine(outDir, outName + ".png");
            File.WriteAllBytes(outFullPath, result.EncodeToPNG());
            Object.DestroyImmediate(result);

            string assetPath = "Assets/Resources/CardBases/" + outName + ".png";
            ConfigureAsSprite(assetPath);
            success++;
            Debug.Log("[CardBaseProcessor] 已生成卡牌基底：" + assetPath + "（原图 " + srcW + "x" + srcH + " → " + OutputWidth + "x" + OutputHeight + "）");
        }

        AssetDatabase.Refresh();
        Debug.Log("[CardBaseProcessor] 卡牌基底抠图完成，共 " + success + " 张。");
    }

    /// <summary>
    /// 把一张品红底基底原图处理成透明背景、裁出卡片本体、缩放到 512x768 的竖版纹理。
    /// 调用时机：ProcessAll 解码原图后调用。
    /// 参数 source：解码后的原图纹理。返回值：新的 512x768 RGBA 纹理（品红区域透明，卡片本体保留原色）。
    /// 不修改传入的 source。
    /// </summary>
    public static Texture2D BuildCardBase(Texture2D source)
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
                // 水印区域直接透明，并且不参与包围盒计算，防止把包围盒撑大。
                if (y < WatermarkMaxUnityY && x > WatermarkMinX)
                {
                    cutPixels[index] = new Color32(0, 0, 0, 0);
                    continue;
                }

                Color32 c = srcPixels[index];
                if (IsMagenta(c))
                {
                    cutPixels[index] = new Color32(0, 0, 0, 0);
                    continue;
                }

                // 非品红像素保留原色（alpha=255）。缩放时用预乘双线性采样，边缘会自然过渡，不会有粉边。
                cutPixels[index] = new Color32(c.r, c.g, c.b, 255);
                if (x < minX) minX = x;
                if (x > maxX) maxX = x;
                if (y < minY) minY = y;
                if (y > maxY) maxY = y;
            }
        }

        // 没有找到任何不透明像素（原图损坏）时返回全透明画布，避免越界。
        if (maxX < minX || maxY < minY)
        {
            Texture2D empty = new Texture2D(OutputWidth, OutputHeight, TextureFormat.RGBA32, false);
            Color32[] clear = new Color32[OutputWidth * OutputHeight];
            for (int i = 0; i < clear.Length; i++) clear[i] = new Color32(0, 0, 0, 0);
            empty.SetPixels32(clear);
            empty.Apply();
            return empty;
        }

        int boxW = maxX - minX + 1;
        int boxH = maxY - minY + 1;
        // 把卡片本体铺满输出画布：三张基底卡片宽高比都接近 2:3（约 0.67），缩放后基本无变形。
        float scaleX = (float)OutputWidth / boxW;
        float scaleY = (float)OutputHeight / boxH;

        Color32[] dstPixels = new Color32[OutputWidth * OutputHeight];
        for (int dy = 0; dy < OutputHeight; dy++)
        {
            // 目标像素中心映射回原图（原图 y 轴向上，与输出一致）。
            float srcY = minY + (dy + 0.5f) / scaleY - 0.5f;
            for (int dx = 0; dx < OutputWidth; dx++)
            {
                float srcX = minX + (dx + 0.5f) / scaleX - 0.5f;

                int x0 = Mathf.FloorToInt(srcX);
                int y0 = Mathf.FloorToInt(srcY);
                float fx = srcX - x0;
                float fy = srcY - y0;

                Color premul = SamplePremultiplied(cutPixels, w, h, x0, y0, fx, fy);
                float outAlpha = premul.a;
                if (outAlpha <= 0.0001f)
                {
                    dstPixels[dy * OutputWidth + dx] = new Color32(0, 0, 0, 0);
                    continue;
                }

                byte r = ClampToByte(premul.r / outAlpha * 255f);
                byte g = ClampToByte(premul.g / outAlpha * 255f);
                byte b = ClampToByte(premul.b / outAlpha * 255f);
                byte a = ClampToByte(outAlpha * 255f);
                dstPixels[dy * OutputWidth + dx] = new Color32(r, g, b, a);
            }
        }

        Texture2D output = new Texture2D(OutputWidth, OutputHeight, TextureFormat.RGBA32, false);
        output.SetPixels32(dstPixels);
        output.Apply();
        return output;
    }

    /// <summary>
    /// 在四个相邻像素之间做双线性采样，返回“预乘了透明度”的颜色。
    /// 调用时机：BuildCardBase 缩放时对每个目标像素调用。
    /// 参数 cutPixels：已完成抠图的源像素数组；w/h：源图宽高；x0/y0：左上角整数坐标；fx/fy：小数偏移（0~1）。
    /// 返回值：四像素加权平均后的预乘颜色；越界像素按完全透明处理。
    /// </summary>
    static Color SamplePremultiplied(Color32[] cutPixels, int w, int h, int x0, int y0, float fx, float fy)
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
    /// 读取单个源像素的预乘颜色。越界返回全透明。
    /// </summary>
    static Color ReadPremultiplied(Color32[] pixels, int w, int h, int x, int y)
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
    /// 把浮点颜色分量夹到 0~255 并四舍五入成字节。
    /// </summary>
    static byte ClampToByte(float value)
    {
        int v = Mathf.RoundToInt(value);
        if (v < 0) v = 0;
        if (v > 255) v = 255;
        return (byte)v;
    }

    /// <summary>
    /// 把输出 PNG 设置为 Sprite 导入并开启透明通道。
    /// 参数 assetPath：相对 Assets 的资源路径。
    /// 为什么 maxTextureSize 设 1024：输出是 512x768，若仍用 512 会把长边 768 压成 512，画质变糊。
    /// </summary>
    static void ConfigureAsSprite(string assetPath)
    {
        AssetDatabase.ImportAsset(assetPath, ImportAssetOptions.ForceUpdate);
        TextureImporter importer = AssetImporter.GetAtPath(assetPath) as TextureImporter;
        if (importer == null)
        {
            Debug.LogWarning("[CardBaseProcessor] 找不到导入器：" + assetPath);
            return;
        }
        importer.textureType = TextureImporterType.Sprite;
        importer.spriteImportMode = SpriteImportMode.Single;
        importer.alphaIsTransparency = true;
        importer.mipmapEnabled = false;
        importer.maxTextureSize = 1024;
        importer.textureCompression = TextureImporterCompression.Uncompressed;
        importer.filterMode = FilterMode.Bilinear;
        importer.SaveAndReimport();
    }
}
