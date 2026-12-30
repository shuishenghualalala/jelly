using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;

namespace Jelly.Services;

public static class TagIconFactory
{
    static readonly int[] IconSizes = [256, 64, 48, 32, 24, 16];

    public static void EnsureRootIcon(string path)
    {
        EnsureDir(path);
        SaveMultiSizeIco(path, RenderTagGlyphBitmap);
    }

    public static void EnsureDotIcon(string path, Color color)
    {
        EnsureDir(path);
        SaveMultiSizeIco(path, size => RenderDotBitmap(size, color));
    }

    public static void EnsureFolderBadgeIcon(string path, IReadOnlyList<Color> dotColors)
    {
        EnsureDir(path);
        SaveMultiSizeIco(path, size => RenderFolderBadgeBitmap(size, dotColors));
    }

    public static void EnsureFolderSolidIcon(string path, Color tint, IReadOnlyList<Color> allDotColors)
    {
        EnsureDir(path);
        SaveMultiSizeIco(path, size => RenderFolderSolidBitmap(size, tint, allDotColors));
    }

    static void EnsureDir(string filePath)
    {
        var dir = Path.GetDirectoryName(filePath);
        if (!string.IsNullOrEmpty(dir))
            Directory.CreateDirectory(dir);
    }

    static void SaveMultiSizeIco(string filePath, Func<int, Bitmap> renderer)
    {
        var pngBuffers = new List<byte[]>(IconSizes.Length);
        foreach (int size in IconSizes)
        {
            using var bmp = renderer(size);
            using var ms = new MemoryStream();
            bmp.Save(ms, ImageFormat.Png);
            pngBuffers.Add(ms.ToArray());
        }

        string tempPath = filePath + ".tmp";
        using (var fs = new FileStream(tempPath, FileMode.Create, FileAccess.Write, FileShare.Read))
        using (var bw = new BinaryWriter(fs))
        {
            bw.Write((short)0);
            bw.Write((short)1);
            bw.Write((short)IconSizes.Length);

            int offset = 6 + (16 * IconSizes.Length);
            for (int i = 0; i < IconSizes.Length; i++)
            {
                int sz = IconSizes[i];
                byte[] data = pngBuffers[i];
                bw.Write((byte)(sz >= 256 ? 0 : sz));
                bw.Write((byte)(sz >= 256 ? 0 : sz));
                bw.Write((byte)0);
                bw.Write((byte)0);
                bw.Write((short)1);
                bw.Write((short)32);
                bw.Write(data.Length);
                bw.Write(offset);
                offset += data.Length;
            }

            foreach (var buf in pngBuffers)
                bw.Write(buf);
        }

        try
        {
            File.Move(tempPath, filePath, overwrite: true);
        }
        catch
        {
            try { File.Delete(tempPath); } catch { }
        }
    }

    static Bitmap RenderDotBitmap(int size, Color color)
    {
        var bmp = new Bitmap(size, size, PixelFormat.Format32bppArgb);
        using var g = Graphics.FromImage(bmp);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.PixelOffsetMode = PixelOffsetMode.HighQuality;
        g.Clear(Color.Transparent);

        float pad = Math.Max(1f, size * 0.14f);
        float d = size - pad * 2f;

        using (var brush = new LinearGradientBrush(
            new RectangleF(pad, pad, d, d),
            Lighten(color, 0.20f),
            Darken(color, 0.10f),
            LinearGradientMode.Vertical))
        {
            g.FillEllipse(brush, pad, pad, d, d);
        }

        using (var pen = new Pen(Color.FromArgb(95, Darken(color, 0.32f)), Math.Max(0.8f, size * 0.045f)))
        {
            g.DrawEllipse(pen, pad, pad, d, d);
        }

        return bmp;
    }

    static Bitmap RenderTagGlyphBitmap(int size)
    {
        var bmp = new Bitmap(size, size, PixelFormat.Format32bppArgb);
        using var g = Graphics.FromImage(bmp);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.PixelOffsetMode = PixelOffsetMode.HighQuality;
        g.Clear(Color.Transparent);

        float s = size;
        using (var path = new GraphicsPath())
        {
            float x0 = s * 0.12f;
            float y0 = s * 0.17f;
            float xMid = s * 0.50f;
            float x1 = s * 0.89f;
            float y1 = s * 0.83f;
            float r = s * 0.09f;

            path.AddLine(x0 + r, y0, xMid, y0);
            path.AddLine(xMid, y0, x1 - r * 0.15f, s * 0.50f);
            path.AddLine(x1 - r * 0.15f, s * 0.50f, xMid, y1);
            path.AddLine(xMid, y1, x0 + r, y1);
            path.AddArc(x0, y1 - r * 2, r * 2, r * 2, 90, 90);
            path.AddLine(x0, y1 - r, x0, y0 + r);
            path.AddArc(x0, y0, r * 2, r * 2, 180, 90);
            path.CloseFigure();

            using var brush = new LinearGradientBrush(
                new RectangleF(0, 0, s, s),
                Color.FromArgb(255, 224, 92),
                Color.FromArgb(255, 179, 20),
                LinearGradientMode.ForwardDiagonal);
            g.FillPath(brush, path);

            using var pen = new Pen(Color.FromArgb(110, 175, 110, 0), Math.Max(0.9f, s * 0.03f));
            g.DrawPath(pen, path);
        }

        float holeR = s * 0.075f;
        float hx = s * 0.29f;
        float hy = s * 0.50f;
        using (var hole = new SolidBrush(Color.White))
            g.FillEllipse(hole, hx - holeR, hy - holeR, holeR * 2, holeR * 2);

        if (size >= 24)
        {
            float dotR = s * 0.09f;
            Color[] dots = [Color.FromArgb(255, 69, 58), Color.FromArgb(48, 209, 88), Color.FromArgb(10, 132, 255)];
            float sx = s * 0.49f;
            float sy = s * 0.24f;
            for (int i = 0; i < dots.Length; i++)
            {
                float cx = sx + i * dotR * 1.4f;
                float cy = sy + i * dotR * 0.65f;
                using var wb = new SolidBrush(Color.White);
                g.FillEllipse(wb, cx - dotR * 1.18f, cy - dotR * 1.18f, dotR * 2.36f, dotR * 2.36f);
                using var db = new SolidBrush(dots[i]);
                g.FillEllipse(db, cx - dotR, cy - dotR, dotR * 2, dotR * 2);
            }
        }

        return bmp;
    }

    static Bitmap RenderFolderBadgeBitmap(int size, IReadOnlyList<Color> dotColors)
    {
        return RenderFolderCore(
            size,
            tabColor: Color.FromArgb(236, 174, 42),
            bodyTop: Color.FromArgb(255, 224, 122),
            bodyBottom: Color.FromArgb(245, 190, 62),
            dotColors: dotColors,
            drawDots: true);
    }

    static Bitmap RenderFolderSolidBitmap(int size, Color tint, IReadOnlyList<Color> allDotColors)
    {
        var extraDots = new List<Color>();
        for (int i = 1; i < allDotColors.Count && extraDots.Count < 3; i++)
            extraDots.Add(allDotColors[i]);
        return RenderFolderCore(
            size,
            tabColor: Darken(tint, 0.16f),
            bodyTop: Lighten(tint, 0.22f),
            bodyBottom: Darken(tint, 0.06f),
            dotColors: extraDots,
            drawDots: extraDots.Count > 0);
    }

    static Bitmap RenderFolderCore(
        int size,
        Color tabColor,
        Color bodyTop,
        Color bodyBottom,
        IReadOnlyList<Color> dotColors,
        bool drawDots)
    {
        var bmp = new Bitmap(size, size, PixelFormat.Format32bppArgb);
        using var g = Graphics.FromImage(bmp);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.PixelOffsetMode = PixelOffsetMode.HighQuality;
        g.Clear(Color.Transparent);

        float s = size;
        float left = s * 0.06f;
        float right = s * 0.94f;
        float top = s * 0.17f;
        float bodyTopY = s * 0.29f;
        float bottom = s * 0.87f;
        float w = right - left;
        float r = Math.Max(1.5f, s * 0.07f);

        using (var backPath = new GraphicsPath())
        {
            float tabRight = left + w * 0.44f;
            backPath.AddArc(left, top, r * 2, r * 2, 180, 90);
            backPath.AddLine(left + r, top, tabRight - r * 0.5f, top);
            backPath.AddLine(tabRight - r * 0.5f, top, tabRight + s * 0.07f, bodyTopY);
            backPath.AddLine(tabRight + s * 0.07f, bodyTopY, right - r, bodyTopY);
            backPath.AddArc(right - r * 2, bodyTopY, r * 2, r * 2, 270, 90);
            backPath.AddLine(right, bodyTopY + r, right, bottom - r);
            backPath.AddArc(right - r * 2, bottom - r * 2, r * 2, r * 2, 0, 90);
            backPath.AddLine(right - r, bottom, left + r, bottom);
            backPath.AddArc(left, bottom - r * 2, r * 2, r * 2, 90, 90);
            backPath.CloseFigure();

            using var tb = new SolidBrush(tabColor);
            g.FillPath(tb, backPath);
        }

        if (size >= 24)
        {
            using var sheet = new SolidBrush(Color.FromArgb(235, 255, 255, 255));
            g.FillRectangle(sheet, left + w * 0.08f, bodyTopY - s * 0.025f, w * 0.84f, s * 0.08f);
        }

        float flapTop = bodyTopY + s * 0.03f;
        using (var frontPath = CreateRoundRect(left, flapTop, w, bottom - flapTop, r))
        {
            using var brush = new LinearGradientBrush(
                new RectangleF(left, flapTop, w, bottom - flapTop),
                bodyTop, bodyBottom, LinearGradientMode.Vertical);
            g.FillPath(brush, frontPath);

            using var highlight = new Pen(Color.FromArgb(100, 255, 255, 255), Math.Max(0.8f, s * 0.025f));
            g.DrawLine(highlight, left + r, flapTop + s * 0.015f, right - r, flapTop + s * 0.015f);

            using var border = new Pen(Color.FromArgb(80, Darken(bodyBottom, 0.35f)), Math.Max(0.8f, s * 0.028f));
            g.DrawPath(border, frontPath);
        }

        if (drawDots && dotColors.Count > 0)
        {
            int count = Math.Min(3, dotColors.Count);
            float dotD = count == 1 ? s * 0.38f : s * 0.31f;
            float ring = Math.Max(1.2f, s * 0.05f);
            float step = dotD * 0.56f;
            float baseRight = right + s * 0.02f;
            float cy = bottom - dotD * 0.45f;

            for (int i = count - 1; i >= 0; i--)
            {
                float cx = baseRight - dotD - (count - 1 - i) * step;
                float dy = cy - dotD * 0.5f;

                using var wb = new SolidBrush(Color.White);
                g.FillEllipse(wb, cx - ring, dy - ring, dotD + ring * 2, dotD + ring * 2);

                using var db = new LinearGradientBrush(
                    new RectangleF(cx, dy, dotD, dotD),
                    Lighten(dotColors[i], 0.16f),
                    Darken(dotColors[i], 0.12f),
                    LinearGradientMode.Vertical);
                g.FillEllipse(db, cx, dy, dotD, dotD);

                using var dp = new Pen(Color.FromArgb(90, Darken(dotColors[i], 0.35f)), Math.Max(0.6f, s * 0.02f));
                g.DrawEllipse(dp, cx, dy, dotD, dotD);
            }
        }

        return bmp;
    }

    static GraphicsPath CreateRoundRect(float x, float y, float w, float h, float r)
    {
        var path = new GraphicsPath();
        float d = Math.Min(r * 2, Math.Min(w, h));
        if (d <= 0.1f)
        {
            path.AddRectangle(new RectangleF(x, y, w, h));
            return path;
        }
        path.AddArc(x, y, d, d, 180, 90);
        path.AddArc(x + w - d, y, d, d, 270, 90);
        path.AddArc(x + w - d, y + h - d, d, d, 0, 90);
        path.AddArc(x, y + h - d, d, d, 90, 90);
        path.CloseFigure();
        return path;
    }

    static Color Lighten(Color c, float amount) => Color.FromArgb(
        c.A,
        Math.Min(255, (int)(c.R + (255 - c.R) * amount)),
        Math.Min(255, (int)(c.G + (255 - c.G) * amount)),
        Math.Min(255, (int)(c.B + (255 - c.B) * amount)));

    static Color Darken(Color c, float amount) => Color.FromArgb(
        c.A,
        Math.Max(0, (int)(c.R * (1f - amount))),
        Math.Max(0, (int)(c.G * (1f - amount))),
        Math.Max(0, (int)(c.B * (1f - amount))));
}
