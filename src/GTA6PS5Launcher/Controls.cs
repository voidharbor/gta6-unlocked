using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace Gta6Ps5Launcher
{
    internal static class Theme
    {
        public static readonly Color Back = Color.FromArgb(15, 18, 22);
        public static readonly Color Surface = Color.FromArgb(25, 29, 36);
        public static readonly Color SurfaceHover = Color.FromArgb(36, 42, 51);
        public static readonly Color Border = Color.FromArgb(48, 55, 66);
        public static readonly Color Line = Color.FromArgb(34, 39, 47);
        public static readonly Color Fore = Color.FromArgb(231, 234, 238);
        public static readonly Color Muted = Color.FromArgb(138, 148, 160);
        public static readonly Color Dim = Color.FromArgb(92, 100, 112);
        public static readonly Color Accent = Color.FromArgb(224, 64, 123);
        public static readonly Color AccentHover = Color.FromArgb(236, 92, 144);
        public static readonly Color AccentDown = Color.FromArgb(190, 46, 100);
        public static readonly Color AccentDim = Color.FromArgb(92, 42, 64);
        public static readonly Color StopBack = Color.FromArgb(58, 64, 74);
        public static readonly Color StopHover = Color.FromArgb(72, 79, 90);
        public static readonly Color Good = Color.FromArgb(61, 214, 140);
        public static readonly Color Warn = Color.FromArgb(242, 181, 68);
        public static readonly Color Bad = Color.FromArgb(240, 100, 100);
    }

    // A key with optional Ctrl, Alt and Shift, stored as text like "F10" or "Ctrl+Shift+O".
    internal struct Hotkey
    {
        public Keys Key;
        public bool Ctrl, Alt, Shift;

        public static readonly Hotkey Default = new Hotkey { Key = Keys.F10 };

        public uint Modifiers => (Alt ? Native.MOD_ALT : 0) | (Ctrl ? Native.MOD_CONTROL : 0) | (Shift ? Native.MOD_SHIFT : 0);

        public override string ToString()
        {
            var parts = new List<string>();
            if (Ctrl) parts.Add("Ctrl");
            if (Alt) parts.Add("Alt");
            if (Shift) parts.Add("Shift");
            parts.Add(KeyName(Key));
            return string.Join("+", parts);
        }

        static string KeyName(Keys k)
        {
            if (k >= Keys.D0 && k <= Keys.D9) return ((int)(k - Keys.D0)).ToString();
            return k.ToString();
        }

        public static bool TryParse(string text, out Hotkey hk)
        {
            hk = new Hotkey();
            if (string.IsNullOrWhiteSpace(text)) return false;
            var parts = text.Split('+');
            for (int i = 0; i < parts.Length - 1; i++)
            {
                switch (parts[i].Trim().ToLowerInvariant())
                {
                    case "ctrl": hk.Ctrl = true; break;
                    case "alt": hk.Alt = true; break;
                    case "shift": hk.Shift = true; break;
                    default: return false;
                }
            }
            string last = parts[parts.Length - 1].Trim();
            if (last.Length == 1 && char.IsDigit(last[0])) last = "D" + last;
            if (!Enum.TryParse(last, true, out Keys key) || key == Keys.None) return false;
            hk.Key = key;
            return IsAllowed(hk);
        }

        // Plain letters, digits and typing keys need a modifier, or they would fire while typing.
        public static bool IsAllowed(Hotkey hk)
        {
            if (hk.Key == Keys.None || hk.Key == Keys.ShiftKey || hk.Key == Keys.ControlKey || hk.Key == Keys.Menu) return false;
            bool needsModifier = (hk.Key >= Keys.A && hk.Key <= Keys.Z) || (hk.Key >= Keys.D0 && hk.Key <= Keys.D9) ||
                                 hk.Key == Keys.Space || hk.Key == Keys.Enter || hk.Key == Keys.Tab || hk.Key == Keys.Back ||
                                 hk.Key == Keys.Escape || (hk.Key >= Keys.Oem1 && hk.Key <= Keys.Oem102);
            return !needsModifier || hk.Ctrl || hk.Alt || hk.Shift;
        }
    }

    // Click it, then press the key you want.
    internal sealed class HotkeyBox : Button
    {
        Hotkey value = Hotkey.Default;
        bool capturing;

        public event EventHandler CaptureStarted;
        public event EventHandler CaptureEnded;
        public event EventHandler ValueChanged;

        public Hotkey Value
        {
            get => value;
            set { this.value = value; if (!capturing) Text = value.ToString(); }
        }

        public HotkeyBox()
        {
            FlatStyle = FlatStyle.Flat;
            BackColor = Theme.Surface;
            ForeColor = Theme.Fore;
            UseVisualStyleBackColor = false;
            Cursor = Cursors.Hand;
            FlatAppearance.BorderColor = Theme.Border;
            FlatAppearance.MouseOverBackColor = Theme.SurfaceHover;
            Text = value.ToString();
        }

        protected override void OnClick(EventArgs e)
        {
            base.OnClick(e);
            if (capturing) return;
            capturing = true;
            Text = "Press a key";
            FlatAppearance.BorderColor = Theme.Accent;
            CaptureStarted?.Invoke(this, EventArgs.Empty);
        }

        void EndCapture()
        {
            if (!capturing) return;
            capturing = false;
            Text = value.ToString();
            FlatAppearance.BorderColor = Theme.Border;
            CaptureEnded?.Invoke(this, EventArgs.Empty);
        }

        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            if (!capturing) return base.ProcessCmdKey(ref msg, keyData);
            Keys key = keyData & Keys.KeyCode;
            if (key == Keys.ShiftKey || key == Keys.ControlKey || key == Keys.Menu || key == Keys.LWin || key == Keys.RWin) return true;
            if (key == Keys.Escape && (keyData & Keys.Modifiers) == 0) { EndCapture(); return true; }
            var hk = new Hotkey
            {
                Key = key,
                Ctrl = (keyData & Keys.Control) != 0,
                Alt = (keyData & Keys.Alt) != 0,
                Shift = (keyData & Keys.Shift) != 0,
            };
            if (!Hotkey.IsAllowed(hk)) { Text = "Add Ctrl, Alt or Shift"; return true; }
            value = hk;
            EndCapture();
            ValueChanged?.Invoke(this, EventArgs.Empty);
            return true;
        }

        protected override void OnLostFocus(EventArgs e)
        {
            base.OnLostFocus(e);
            EndCapture();
        }
    }

    internal sealed class Dot : Control
    {
        Color color = Theme.Dim;

        public Color DotColor { get => color; set { color = value; Invalidate(); } }

        public Dot()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint, true);
            BackColor = Theme.Back;
            Size = new Size(10, 10);
            TabStop = false;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            using (var b = new SolidBrush(color))
                e.Graphics.FillEllipse(b, 0.5f, 0.5f, Width - 1.5f, Height - 1.5f);
        }
    }

    internal sealed class IconBox : Control
    {
        public Image Image { get; set; }

        public IconBox()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint, true);
            BackColor = Theme.Back;
            TabStop = false;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            if (Image == null) return;
            e.Graphics.InterpolationMode = InterpolationMode.HighQualityBicubic;
            e.Graphics.PixelOffsetMode = PixelOffsetMode.HighQuality;
            e.Graphics.DrawImage(Image, ClientRectangle);
        }
    }
}
