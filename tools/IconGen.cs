using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.IO;

internal static class IconGen
{
    private static void Main(string[] args)
    {
        string outPath = args.Length > 0 ? args[0] : "app.ico";
        string previewPath = args.Length > 1 ? args[1] : "";

        int[] sizes = new int[] { 16, 20, 24, 32, 40, 48, 64, 128, 256 };
        byte[][] pngs = new byte[sizes.Length][];
        for (int i = 0; i < sizes.Length; i++) pngs[i] = Render(sizes[i]);

        using (FileStream fs = new FileStream(outPath, FileMode.Create, FileAccess.Write))
        using (BinaryWriter bw = new BinaryWriter(fs))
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
                bw.Write((uint)pngs[i].Length);
                bw.Write((uint)offset);
                offset += pngs[i].Length;
            }
            for (int i = 0; i < pngs.Length; i++) bw.Write(pngs[i]);
        }

        if (previewPath.Length > 0)
        {
            using (Bitmap b = new Bitmap(256, 256))
            using (Graphics g = Graphics.FromImage(b))
            {
                g.Clear(Color.FromArgb(245, 245, 245));
                using (MemoryStream ms = new MemoryStream(pngs[pngs.Length - 1]))
                using (Image img = Image.FromStream(ms))
                {
                    g.DrawImage(img, 0, 0, 256, 256);
                }
                b.Save(previewPath, ImageFormat.Png);
            }
        }

        Console.WriteLine("icon written: " + Path.GetFullPath(outPath));
    }

    private static byte[] Render(int size)
    {
        using (Bitmap bmp = new Bitmap(size, size))
        {
            using (Graphics g = Graphics.FromImage(bmp))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
                g.Clear(Color.Transparent);

                RectangleF bg = new RectangleF(0.5f, 0.5f, size - 1f, size - 1f);
                using (GraphicsPath path = RoundRect(bg, size * 0.22f))
                using (LinearGradientBrush br = new LinearGradientBrush(
                           new PointF(0, 0), new PointF(size, size),
                           Color.FromArgb(255, 74, 141, 255),
                           Color.FromArgb(255, 24, 69, 196)))
                {
                    g.FillPath(br, path);
                }

                // subtle highlight at the top
                using (GraphicsPath inner = RoundRect(new RectangleF(0.5f, 0.5f, size - 1f, size * 0.5f), size * 0.2f))
                using (SolidBrush hi = new SolidBrush(Color.FromArgb(38, 255, 255, 255)))
                {
                    g.FillPath(hi, inner);
                }

                float fontSize = size * 0.54f;
                using (Font f = new Font("Segoe MDL2 Assets", fontSize, FontStyle.Regular, GraphicsUnit.Pixel))
                using (SolidBrush wb = new SolidBrush(Color.White))
                {
                    string glyph = "\uE740"; // FullScreen
                    SizeF m = g.MeasureString(glyph, f);
                    g.DrawString(glyph, f, wb, (size - m.Width) / 2f, (size - m.Height) / 2f + size * 0.01f);
                }
            }

            using (MemoryStream ms = new MemoryStream())
            {
                bmp.Save(ms, ImageFormat.Png);
                return ms.ToArray();
            }
        }
    }

    private static GraphicsPath RoundRect(RectangleF r, float radius)
    {
        GraphicsPath p = new GraphicsPath();
        float d = radius * 2f;
        if (d > r.Width) d = r.Width;
        if (d > r.Height) d = r.Height;
        p.AddArc(r.X, r.Y, d, d, 180, 90);
        p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
        p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
        p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
        p.CloseFigure();
        return p;
    }
}
