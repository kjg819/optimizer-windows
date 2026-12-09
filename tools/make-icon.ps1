param(
    [string]$Output = ""
)

# Optimizer 앱 아이콘 생성 (다크 라운드 사각형 + 액센트 게이지 링)
# 외부 이미지 없이 GDI+ 로 그려서 7개 크기를 담은 .ico 를 만든다.

Add-Type -AssemblyName System.Drawing

$root = Split-Path -Parent $PSScriptRoot
if ([string]::IsNullOrWhiteSpace($Output)) {
    $Output = Join-Path $root "src\Optimizer.App\Assets\Optimizer.ico"
}

$source = @'
using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;

public static class OptimizerIcon
{
    static readonly Color Bg = ColorTranslator.FromHtml("#141821");
    static readonly Color BorderColor = ColorTranslator.FromHtml("#2C3342");
    static readonly Color Accent = ColorTranslator.FromHtml("#4C8DFF");
    static readonly Color AccentDeep = ColorTranslator.FromHtml("#2F63C9");

    static GraphicsPath RoundRect(float x, float y, float w, float h, float r)
    {
        var p = new GraphicsPath();
        float d = r * 2f;
        p.AddArc(x, y, d, d, 180, 90);
        p.AddArc(x + w - d, y, d, d, 270, 90);
        p.AddArc(x + w - d, y + h - d, d, d, 0, 90);
        p.AddArc(x, y + h - d, d, d, 90, 90);
        p.CloseFigure();
        return p;
    }

    public static Bitmap Render(int size)
    {
        var bmp = new Bitmap(size, size, PixelFormat.Format32bppArgb);
        using (var g = Graphics.FromImage(bmp))
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            g.Clear(Color.Transparent);

            float pad = size * 0.02f;
            using (var plate = RoundRect(pad, pad, size - 2f * pad, size - 2f * pad, size * 0.24f))
            {
                using (var bgBrush = new SolidBrush(Bg))
                    g.FillPath(bgBrush, plate);

                if (size >= 24)
                {
                    using (var pen = new Pen(BorderColor, Math.Max(1f, size * 0.012f)))
                        g.DrawPath(pen, plate);
                }
            }

            float stroke = size * 0.135f;
            float inset = size * 0.26f;
            var ringRect = new RectangleF(inset, inset, size - 2f * inset, size - 2f * inset);
            using (var pen = new Pen(Accent, stroke))
            {
                pen.StartCap = LineCap.Round;
                pen.EndCap = LineCap.Round;
                g.DrawArc(pen, ringRect, 130f, 280f);
            }

            if (size >= 32)
            {
                float dot = size * 0.13f;
                using (var brush = new SolidBrush(AccentDeep))
                    g.FillEllipse(brush, size / 2f - dot / 2f, size / 2f - dot / 2f, dot, dot);
            }
        }
        return bmp;
    }

    static byte[] DibFrame(Bitmap bmp, int size)
    {
        int maskRow = ((size + 31) / 32) * 4;
        using (var ms = new MemoryStream())
        using (var bw = new BinaryWriter(ms))
        {
            bw.Write((uint)40);
            bw.Write(size);
            bw.Write(size * 2);
            bw.Write((ushort)1);
            bw.Write((ushort)32);
            bw.Write((uint)0);
            bw.Write((uint)(size * size * 4));
            bw.Write(0);
            bw.Write(0);
            bw.Write((uint)0);
            bw.Write((uint)0);

            for (int y = size - 1; y >= 0; y--)
            {
                for (int x = 0; x < size; x++)
                {
                    Color c = bmp.GetPixel(x, y);
                    bw.Write(c.B);
                    bw.Write(c.G);
                    bw.Write(c.R);
                    bw.Write(c.A);
                }
            }

            var zeros = new byte[maskRow];
            for (int y = 0; y < size; y++)
                bw.Write(zeros);

            bw.Flush();
            return ms.ToArray();
        }
    }

    public static void Save(string path, int[] sizes)
    {
        var frames = new byte[sizes.Length][];
        for (int i = 0; i < sizes.Length; i++)
        {
            using (var bmp = Render(sizes[i]))
                frames[i] = DibFrame(bmp, sizes[i]);
        }

        string dir = Path.GetDirectoryName(path);
        if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir))
            Directory.CreateDirectory(dir);

        using (var fs = File.Create(path))
        using (var bw = new BinaryWriter(fs))
        {
            bw.Write((ushort)0);
            bw.Write((ushort)1);
            bw.Write((ushort)sizes.Length);

            int offset = 6 + 16 * sizes.Length;
            for (int i = 0; i < sizes.Length; i++)
            {
                int s = sizes[i];
                bw.Write((byte)(s >= 256 ? 0 : s));
                bw.Write((byte)(s >= 256 ? 0 : s));
                bw.Write((byte)0);
                bw.Write((byte)0);
                bw.Write((ushort)1);
                bw.Write((ushort)32);
                bw.Write((uint)frames[i].Length);
                bw.Write((uint)offset);
                offset += frames[i].Length;
            }

            foreach (var frame in frames)
                bw.Write(frame);
        }
    }
}
'@

if (-not ("OptimizerIcon" -as [type])) {
    Add-Type -TypeDefinition $source -ReferencedAssemblies System.Drawing
}

$sizes = @(16, 24, 32, 48, 64, 128, 256)
[OptimizerIcon]::Save($Output, $sizes)

$length = (Get-Item $Output).Length
Write-Host ("생성: {0} ({1} KB, {2}개 크기)" -f $Output, [math]::Round($length / 1KB, 1), $sizes.Count)
