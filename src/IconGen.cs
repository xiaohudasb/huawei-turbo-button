using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;

class IconGen
{
    static Bitmap Draw(int s)
    {
        Bitmap bmp = new Bitmap(s, s, PixelFormat.Format32bppArgb);
        using (Graphics g = Graphics.FromImage(bmp))
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.Clear(Color.Transparent);
            float pad = Math.Max(1f, s * 0.04f);
            RectangleF r = new RectangleF(pad, pad, s - pad * 2, s - pad * 2);
            using (LinearGradientBrush b = new LinearGradientBrush(r, Color.FromArgb(255, 194, 75), Color.FromArgb(234, 88, 12), 90f))
            {
                g.FillEllipse(b, r);
            }
            using (Pen p = new Pen(Color.FromArgb(140, 255, 255, 255), Math.Max(1f, s * 0.035f)))
            {
                g.DrawEllipse(p, r);
            }
            float bx = s * 0.255f;
            float by = s * 0.09f;
            float bw = s * 0.49f;
            float bh = s * 0.62f;
            PointF[] pts = new PointF[]
            {
                new PointF(bx + bw * 0.62f, by),
                new PointF(bx + bw * 0.02f, by + bh * 0.60f),
                new PointF(bx + bw * 0.40f, by + bh * 0.60f),
                new PointF(bx + bw * 0.28f, by + bh),
                new PointF(bx + bw * 0.98f, by + bh * 0.38f),
                new PointF(bx + bw * 0.56f, by + bh * 0.38f)
            };
            g.FillPolygon(Brushes.White, pts);
        }
        return bmp;
    }

    static byte[] Png(Bitmap bmp)
    {
        using (MemoryStream ms = new MemoryStream())
        {
            bmp.Save(ms, ImageFormat.Png);
            return ms.ToArray();
        }
    }

    static void Main(string[] args)
    {
        if (args.Length < 1)
        {
            Console.WriteLine("usage: IconGen.exe out.ico");
            return;
        }
        int[] sizes = new int[] { 16, 24, 32, 48, 64, 128, 256 };
        byte[][] data = new byte[sizes.Length][];
        for (int i = 0; i < sizes.Length; i++)
        {
            using (Bitmap bmp = Draw(sizes[i])) data[i] = Png(bmp);
        }
        using (FileStream fs = File.Create(args[0]))
        using (BinaryWriter w = new BinaryWriter(fs))
        {
            w.Write((ushort)0);
            w.Write((ushort)1);
            w.Write((ushort)sizes.Length);
            int offset = 6 + 16 * sizes.Length;
            for (int i = 0; i < sizes.Length; i++)
            {
                w.Write((byte)(sizes[i] >= 256 ? 0 : sizes[i]));
                w.Write((byte)(sizes[i] >= 256 ? 0 : sizes[i]));
                w.Write((byte)0);
                w.Write((byte)0);
                w.Write((ushort)1);
                w.Write((ushort)32);
                w.Write((uint)data[i].Length);
                w.Write((uint)offset);
                offset += data[i].Length;
            }
            for (int i = 0; i < sizes.Length; i++) w.Write(data[i]);
        }
    }
}