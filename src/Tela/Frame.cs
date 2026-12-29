// ============================================================
//  NOAH PLAY - quadro de tela rapido
//  A mesma memoria serve ao GDI+ (desenho) e ao GDI (copia):
//  mandar o quadro para a tela vira um BitBlt, sem converter nada.
// ============================================================
using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;

namespace NoahPlay
{
    sealed class Frame : IDisposable
    {
        [StructLayout(LayoutKind.Sequential)]
        struct BitmapInfo
        {
            public int Size, Width, Height;
            public short Planes, BitCount;
            public int Compression, SizeImage, XPels, YPels, ClrUsed, ClrImportant, Colors;
        }

        [DllImport("gdi32.dll")] static extern IntPtr CreateCompatibleDC(IntPtr hdc);
        [DllImport("gdi32.dll")] static extern IntPtr CreateDIBSection(IntPtr hdc, ref BitmapInfo info, int usage, out IntPtr bits, IntPtr section, int offset);
        [DllImport("gdi32.dll")] static extern IntPtr SelectObject(IntPtr hdc, IntPtr obj);
        [DllImport("gdi32.dll")] static extern bool DeleteObject(IntPtr obj);
        [DllImport("gdi32.dll")] static extern bool DeleteDC(IntPtr hdc);
        [DllImport("gdi32.dll")] static extern bool GdiFlush();
        [DllImport("gdi32.dll")] static extern bool BitBlt(IntPtr dst, int x, int y, int w, int h, IntPtr src, int sx, int sy, int rop);
        [DllImport("gdi32.dll")] static extern bool PatBlt(IntPtr hdc, int x, int y, int w, int h, int rop);
        [DllImport("msimg32.dll")] static extern bool AlphaBlend(IntPtr dst, int x, int y, int w, int h, IntPtr src, int sx, int sy, int sw, int sh, int blend);
        const int SRCCOPY = 0x00CC0020, BLACKNESS = 0x00000042;
        const int PerPixelAlpha = 0x01FF0000; // AC_SRC_OVER, opacidade 255, AC_SRC_ALPHA

        public readonly int Width, Height;
        public readonly Bitmap Bmp;     // para desenhar com GDI+
        IntPtr dc, section, oldBitmap;

        public Frame(int width, int height)
        {
            Width = width;
            Height = height;
            try
            {
                var info = new BitmapInfo();
                info.Size = 40;
                info.Width = width;
                info.Height = -height; // de cima para baixo, como o GDI+
                info.Planes = 1;
                info.BitCount = 32;
                IntPtr bits;
                dc = CreateCompatibleDC(IntPtr.Zero);
                if (dc != IntPtr.Zero) section = CreateDIBSection(dc, ref info, 0, out bits, IntPtr.Zero, 0);
                else bits = IntPtr.Zero;
                if (section != IntPtr.Zero && bits != IntPtr.Zero)
                {
                    Bmp = new Bitmap(width, height, width * 4, PixelFormat.Format32bppPArgb, bits);
                    oldBitmap = SelectObject(dc, section);
                }
            }
            catch { }
            if (Bmp != null) return;
            // sem memoria compartilhada: um bitmap comum faz o mesmo, so que mais devagar
            ReleaseGdi();
            Bmp = new Bitmap(width, height, PixelFormat.Format32bppPArgb);
        }

        // copia exata de um pedaco de outro quadro opaco (feche antes os Graphics dos dois)
        public void CopyFrom(Frame src, Rectangle from, int x, int y)
        {
            if (dc != IntPtr.Zero && src.dc != IntPtr.Zero)
            {
                bool ok = BitBlt(dc, x, y, from.Width, from.Height, src.dc, from.X, from.Y, SRCCOPY);
                GdiFlush(); // o GDI+ vai mexer na mesma memoria em seguida
                if (ok) return;
            }
            using (Graphics g = Graphics.FromImage(Bmp))
            {
                g.CompositingMode = CompositingMode.SourceCopy;
                g.InterpolationMode = InterpolationMode.NearestNeighbor;
                g.PixelOffsetMode = PixelOffsetMode.Half;
                g.DrawImage(src.Bmp, new Rectangle(x, y, from.Width, from.Height), from, GraphicsUnit.Pixel);
            }
        }

        public void CopyFrom(Frame src)
        {
            CopyFrom(src, new Rectangle(0, 0, Width, Height), 0, 0);
        }

        // deixa um pedaco totalmente transparente
        public void Clear(Rectangle area)
        {
            if (dc != IntPtr.Zero)
            {
                bool ok = PatBlt(dc, area.X, area.Y, area.Width, area.Height, BLACKNESS); // zera as cores e o alfa
                GdiFlush();
                if (ok) return;
            }
            using (Graphics g = Graphics.FromImage(Bmp))
            {
                g.SetClip(area);
                g.Clear(Color.Transparent);
            }
        }

        // cola por cima, na mesma posicao, um pedaco de um quadro com transparencia
        public void DrawOver(Frame src, Rectangle area)
        {
            if (dc != IntPtr.Zero && src.dc != IntPtr.Zero)
            {
                bool ok = false;
                try { ok = AlphaBlend(dc, area.X, area.Y, area.Width, area.Height, src.dc, area.X, area.Y, area.Width, area.Height, PerPixelAlpha); }
                catch (Exception) { /* sem msimg32: usa o GDI+ abaixo */ }
                GdiFlush();
                if (ok) return;
            }
            using (Graphics g = Graphics.FromImage(Bmp))
            {
                g.InterpolationMode = InterpolationMode.NearestNeighbor;
                g.PixelOffsetMode = PixelOffsetMode.Half;
                g.DrawImage(src.Bmp, area, area, GraphicsUnit.Pixel);
            }
        }

        // manda para a tela (ou outro HDC); false = nao deu, use Show
        public bool BlitTo(IntPtr target, Rectangle from, int x, int y)
        {
            return dc != IntPtr.Zero && BitBlt(target, x, y, from.Width, from.Height, dc, from.X, from.Y, SRCCOPY);
        }

        public void Show(Graphics target, int x, int y)
        {
            bool done = false;
            if (dc != IntPtr.Zero)
            {
                IntPtr hdc = target.GetHdc();
                try { done = BlitTo(hdc, new Rectangle(0, 0, Width, Height), x, y); }
                finally { target.ReleaseHdc(hdc); }
            }
            if (!done) target.DrawImageUnscaled(Bmp, x, y);
        }

        public bool HasGdi { get { return dc != IntPtr.Zero; } }

        void ReleaseGdi()
        {
            try { if (dc != IntPtr.Zero && oldBitmap != IntPtr.Zero) SelectObject(dc, oldBitmap); } catch { }
            try { if (section != IntPtr.Zero) DeleteObject(section); } catch { }
            try { if (dc != IntPtr.Zero) DeleteDC(dc); } catch { }
            dc = IntPtr.Zero;
            section = IntPtr.Zero;
            oldBitmap = IntPtr.Zero;
        }

        public void Dispose()
        {
            try { Bmp.Dispose(); } catch { }
            ReleaseGdi();
        }
    }
}
