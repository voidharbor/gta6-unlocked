using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.Windows.Forms;

namespace Gta6Ps5Launcher
{
    // A see-through stats panel in the bottom right corner of the main screen. It never takes focus
    // and mouse clicks go straight through it to the game picture underneath.
    internal sealed class StatsOverlay : Form
    {
        Font font, bigFont;
        float scale = 1f;

        public StatsOverlay()
        {
            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.Manual;
            TopMost = true;
            Text = "GTA 6 PS5 Launcher stats";
            scale = WinTools.PrimaryDpi() / 96f;
            font = new Font("Consolas", 15f * scale, FontStyle.Regular, GraphicsUnit.Pixel);
            bigFont = new Font("Consolas", 24f * scale, FontStyle.Bold, GraphicsUnit.Pixel);
        }

        protected override CreateParams CreateParams
        {
            get
            {
                var cp = base.CreateParams;
                cp.ExStyle |= Native.WS_EX_LAYERED | Native.WS_EX_TRANSPARENT | Native.WS_EX_NOACTIVATE | Native.WS_EX_TOOLWINDOW | Native.WS_EX_TOPMOST;
                return cp;
            }
        }

        protected override bool ShowWithoutActivation => true;

        const int WM_MOUSEACTIVATE = 0x21, MA_NOACTIVATE = 3;
        protected override void WndProc(ref Message m)
        {
            if (m.Msg == WM_MOUSEACTIVATE) { m.Result = new IntPtr(MA_NOACTIVATE); return; }
            base.WndProc(ref m);
        }

        public void SetLines(IList<OverlayLine> lines)
        {
            if (IsDisposed) return;
            if (!IsHandleCreated) CreateHandle();
            int padX = (int)(14 * scale), padY = (int)(10 * scale), gap = (int)(3 * scale);
            int width = 0, height = padY * 2;
            var heights = new List<int>();
            using (var fmt = (StringFormat)StringFormat.GenericTypographic.Clone())
            {
                fmt.FormatFlags |= StringFormatFlags.MeasureTrailingSpaces;
                using (var probe = new Bitmap(1, 1))
                using (var mg = Graphics.FromImage(probe))
                {
                    mg.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
                    foreach (var l in lines)
                    {
                        var f = l.Big ? bigFont : font;
                        var sz = mg.MeasureString(l.Text, f, PointF.Empty, fmt);
                        int h = (int)Math.Ceiling(f.GetHeight(mg));
                        heights.Add(h);
                        width = Math.Max(width, (int)Math.Ceiling(sz.Width));
                        height += h + gap;
                    }
                }
                width += padX * 2;
                height -= lines.Count > 0 ? gap : 0;
                width = Math.Max(width, (int)(120 * scale));

                using (var bmp = new Bitmap(width, height, PixelFormat.Format32bppArgb))
                {
                    using (var g = Graphics.FromImage(bmp))
                    {
                        g.Clear(Color.Transparent);
                        g.SmoothingMode = SmoothingMode.AntiAlias;
                        g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
                        using (var path = Rounded(new Rectangle(0, 0, width - 1, height - 1), (int)(8 * scale)))
                        using (var back = new SolidBrush(Color.FromArgb(178, 10, 12, 16)))
                        using (var edge = new Pen(Color.FromArgb(70, 255, 255, 255)))
                        {
                            g.FillPath(back, path);
                            g.DrawPath(edge, path);
                        }
                        int y = padY;
                        for (int i = 0; i < lines.Count; i++)
                        {
                            using (var b = new SolidBrush(lines[i].Color))
                                g.DrawString(lines[i].Text, lines[i].Big ? bigFont : font, b, padX, y, fmt);
                            y += heights[i] + gap;
                        }
                    }
                    var screen = Screen.PrimaryScreen.Bounds;
                    int margin = (int)(24 * scale);
                    var pos = new Point(screen.Right - width - margin, screen.Bottom - height - margin);
                    Present(bmp, pos);
                }
            }
            Native.SetWindowPos(Handle, Native.HWND_TOPMOST, 0, 0, 0, 0, Native.SWP_NOMOVE | Native.SWP_NOSIZE | Native.SWP_NOACTIVATE);
        }

        void Present(Bitmap bmp, Point pos)
        {
            IntPtr screenDc = Native.GetDC(IntPtr.Zero);
            IntPtr memDc = Native.CreateCompatibleDC(screenDc);
            IntPtr hBitmap = IntPtr.Zero, old = IntPtr.Zero;
            try
            {
                hBitmap = bmp.GetHbitmap(Color.FromArgb(0));
                old = Native.SelectObject(memDc, hBitmap);
                var size = new Native.SIZE(bmp.Width, bmp.Height);
                var src = new Native.POINT(0, 0);
                var dst = new Native.POINT(pos.X, pos.Y);
                var blend = new Native.BLENDFUNCTION { BlendOp = 0, BlendFlags = 0, SourceConstantAlpha = 255, AlphaFormat = 1 };
                Native.UpdateLayeredWindow(Handle, screenDc, ref dst, ref size, memDc, ref src, 0, ref blend, 2);
            }
            finally
            {
                Native.ReleaseDC(IntPtr.Zero, screenDc);
                if (hBitmap != IntPtr.Zero)
                {
                    Native.SelectObject(memDc, old);
                    Native.DeleteObject(hBitmap);
                }
                Native.DeleteDC(memDc);
            }
        }

        static GraphicsPath Rounded(Rectangle r, int radius)
        {
            int d = radius * 2;
            var p = new GraphicsPath();
            p.AddArc(r.Left, r.Top, d, d, 180, 90);
            p.AddArc(r.Right - d, r.Top, d, d, 270, 90);
            p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
            p.AddArc(r.Left, r.Bottom - d, d, d, 90, 90);
            p.CloseFigure();
            return p;
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) { font?.Dispose(); bigFont?.Dispose(); }
            base.Dispose(disposing);
        }
    }
}
