using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace CampusAutoLogin
{
    public static class ThemeColors
    {
        public static readonly Color PageBg = Color.FromArgb(245, 247, 250);
        public static readonly Color CardBg = Color.White;
        public static readonly Color CardBorder = Color.FromArgb(226, 232, 240);
        public static readonly Color TextPrimary = Color.FromArgb(15, 23, 42);
        public static readonly Color TextSecondary = Color.FromArgb(100, 116, 139);
        public static readonly Color Primary = Color.FromArgb(37, 99, 235);
        public static readonly Color PrimaryHover = Color.FromArgb(29, 78, 216);
        public static readonly Color PrimaryPressed = Color.FromArgb(30, 64, 175);
        public static readonly Color SuccessText = Color.FromArgb(21, 128, 61);
        public static readonly Color SuccessBg = Color.FromArgb(220, 252, 231);
        public static readonly Color WarnText = Color.FromArgb(180, 83, 9);
        public static readonly Color WarnBg = Color.FromArgb(254, 243, 199);
        public static readonly Color DangerText = Color.FromArgb(185, 28, 28);
        public static readonly Color DangerBg = Color.FromArgb(254, 226, 226);
        public static readonly Color InfoText = Color.FromArgb(29, 78, 216);
        public static readonly Color InfoBg = Color.FromArgb(219, 234, 254);
        public static readonly Color SwitchOff = Color.FromArgb(203, 213, 225);
        public static readonly Color InputBg = Color.FromArgb(248, 250, 252);
    }

    public static class DrawingHelper
    {
        public static GraphicsPath CreateRoundedRect(Rectangle rect, int radius)
        {
            GraphicsPath path = new GraphicsPath();
            int d = radius * 2;
            if (d > rect.Width) d = rect.Width;
            if (d > rect.Height) d = rect.Height;
            if (d <= 0)
            {
                path.AddRectangle(rect);
                return path;
            }
            path.AddArc(rect.X, rect.Y, d, d, 180, 90);
            path.AddArc(rect.Right - d, rect.Y, d, d, 270, 90);
            path.AddArc(rect.Right - d, rect.Bottom - d, d, d, 0, 90);
            path.AddArc(rect.X, rect.Bottom - d, d, d, 90, 90);
            path.CloseFigure();
            return path;
        }
    }

    public class CardPanel : Panel
    {
        public int CornerRadius { get; set; }

        public CardPanel()
        {
            CornerRadius = 10;
            BackColor = ThemeColors.CardBg;
            DoubleBuffered = true;
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.ResizeRedraw, true);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            Rectangle bounds = new Rectangle(0, 0, Width - 1, Height - 1);
            using (SolidBrush parentBrush = new SolidBrush(Parent != null ? Parent.BackColor : ThemeColors.PageBg))
            {
                e.Graphics.FillRectangle(parentBrush, ClientRectangle);
            }
            using (GraphicsPath path = DrawingHelper.CreateRoundedRect(bounds, CornerRadius))
            using (SolidBrush fill = new SolidBrush(BackColor))
            using (Pen border = new Pen(ThemeColors.CardBorder, 1f))
            {
                e.Graphics.FillPath(fill, path);
                e.Graphics.DrawPath(border, path);
            }
        }
    }

    public enum ButtonVariant
    {
        Primary,
        Secondary,
        DangerOutline
    }

    public class RoundedButton : Button
    {
        public ButtonVariant Variant { get; set; }
        public int CornerRadius { get; set; }
        private bool _hovering;
        private bool _pressed;

        public RoundedButton()
        {
            Variant = ButtonVariant.Primary;
            CornerRadius = 8;
            FlatStyle = FlatStyle.Flat;
            FlatAppearance.BorderSize = 0;
            Cursor = Cursors.Hand;
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer, true);
        }

        protected override void OnMouseEnter(EventArgs e)
        {
            _hovering = true;
            Invalidate();
            base.OnMouseEnter(e);
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            _hovering = false;
            _pressed = false;
            Invalidate();
            base.OnMouseLeave(e);
        }

        protected override void OnMouseDown(MouseEventArgs mevent)
        {
            _pressed = true;
            Invalidate();
            base.OnMouseDown(mevent);
        }

        protected override void OnMouseUp(MouseEventArgs mevent)
        {
            _pressed = false;
            Invalidate();
            base.OnMouseUp(mevent);
        }

        protected override void OnPaint(PaintEventArgs pevent)
        {
            Graphics g = pevent.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.Clear(Parent != null ? Parent.BackColor : ThemeColors.CardBg);

            Color bg;
            Color fg;
            Color border;

            if (!Enabled)
            {
                bg = Color.FromArgb(226, 232, 240);
                fg = Color.FromArgb(148, 163, 184);
                border = Color.FromArgb(203, 213, 225);
            }
            else if (Variant == ButtonVariant.Primary)
            {
                bg = _pressed ? ThemeColors.PrimaryPressed : (_hovering ? ThemeColors.PrimaryHover : ThemeColors.Primary);
                fg = Color.White;
                border = bg;
            }
            else if (Variant == ButtonVariant.DangerOutline)
            {
                bg = _pressed ? Color.FromArgb(254, 202, 202) : (_hovering ? ThemeColors.DangerBg : Color.White);
                fg = ThemeColors.DangerText;
                border = Color.FromArgb(252, 165, 165);
            }
            else
            {
                bg = _pressed ? Color.FromArgb(226, 232, 240) : (_hovering ? Color.FromArgb(241, 245, 249) : Color.White);
                fg = ThemeColors.TextPrimary;
                border = Color.FromArgb(203, 213, 225);
            }

            Rectangle rect = new Rectangle(0, 0, Width - 1, Height - 1);
            using (GraphicsPath path = DrawingHelper.CreateRoundedRect(rect, CornerRadius))
            using (SolidBrush fill = new SolidBrush(bg))
            using (Pen pen = new Pen(border, 1f))
            {
                g.FillPath(fill, path);
                g.DrawPath(pen, path);
            }

            TextRenderer.DrawText(
                g,
                Text,
                Font,
                ClientRectangle,
                fg,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine);
        }
    }

    public class ToggleSwitch : Control
    {
        private bool _checked;

        public event EventHandler CheckedChanged;

        public bool Checked
        {
            get { return _checked; }
            set
            {
                if (_checked != value)
                {
                    _checked = value;
                    Invalidate();
                    if (CheckedChanged != null)
                    {
                        CheckedChanged(this, EventArgs.Empty);
                    }
                }
            }
        }

        public ToggleSwitch()
        {
            Size = new Size(44, 24);
            Cursor = Cursors.Hand;
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                     ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw | ControlStyles.Selectable, true);
        }

        protected override void OnClick(EventArgs e)
        {
            base.OnClick(e);
            if (Enabled)
            {
                Checked = !Checked;
            }
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            base.OnKeyDown(e);
            if (Enabled && (e.KeyCode == Keys.Space || e.KeyCode == Keys.Enter))
            {
                Checked = !Checked;
                e.Handled = true;
            }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.Clear(Parent != null ? Parent.BackColor : ThemeColors.CardBg);

            int h = Height - 2;
            int w = Width - 2;
            Rectangle track = new Rectangle(1, 1, w, h);
            int radius = h / 2;

            Color trackColor = !Enabled
                ? Color.FromArgb(226, 232, 240)
                : (_checked ? ThemeColors.Primary : ThemeColors.SwitchOff);

            using (GraphicsPath path = DrawingHelper.CreateRoundedRect(track, radius))
            using (SolidBrush brush = new SolidBrush(trackColor))
            {
                g.FillPath(brush, path);
            }

            int pad = Math.Max(2, h / 8);
            int knobSize = h - pad * 2;
            int knobX = _checked ? (track.Right - knobSize - pad) : (track.X + pad);
            int knobY = track.Y + pad;
            using (SolidBrush knobBrush = new SolidBrush(Color.White))
            {
                g.FillEllipse(knobBrush, knobX, knobY, knobSize, knobSize);
            }
        }
    }

    public class StatusBadge : Control
    {
        private Color _badgeBg = ThemeColors.InfoBg;
        private Color _badgeFg = ThemeColors.InfoText;
        private Color _dotColor = ThemeColors.Primary;

        public StatusBadge()
        {
            Font = new Font("Microsoft YaHei UI", 8.5f, FontStyle.Bold);
            Size = new Size(96, 26);
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                     ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        }

        public void SetState(string label, Color bg, Color fg, Color dot)
        {
            Text = label;
            _badgeBg = bg;
            _badgeFg = fg;
            _dotColor = dot;
            Invalidate();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.Clear(Parent != null ? Parent.BackColor : ThemeColors.PageBg);

            Rectangle rect = new Rectangle(0, 0, Width - 1, Height - 1);
            using (GraphicsPath path = DrawingHelper.CreateRoundedRect(rect, Height / 2))
            using (SolidBrush fill = new SolidBrush(_badgeBg))
            {
                g.FillPath(fill, path);
            }

            int dotSize = Math.Max(6, Height / 3);
            int dotX = Math.Max(8, Height / 3);
            int dotY = (Height - dotSize) / 2;
            using (SolidBrush dotBrush = new SolidBrush(_dotColor))
            {
                g.FillEllipse(dotBrush, dotX, dotY, dotSize, dotSize);
            }

            int textLeft = dotX + dotSize + 4;
            Rectangle textRect = new Rectangle(textLeft, 0, Width - textLeft - 6, Height);
            TextRenderer.DrawText(
                g,
                Text,
                Font,
                textRect,
                _badgeFg,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine);
        }
    }

    public static class AppIconFactory
    {
        [DllImport("user32.dll", SetLastError = true)]
        private static extern bool DestroyIcon(IntPtr hIcon);

        public static Icon CreateStatusIcon(Color? dotColor)
        {
            using (Bitmap bmp = new Bitmap(32, 32))
            using (Graphics g = Graphics.FromImage(bmp))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.Clear(Color.Transparent);

                using (GraphicsPath bg = DrawingHelper.CreateRoundedRect(new Rectangle(1, 1, 29, 29), 7))
                using (SolidBrush brush = new SolidBrush(ThemeColors.Primary))
                {
                    g.FillPath(brush, bg);
                }

                // 绘制简洁 Wi-Fi 信号弧线
                using (Pen whitePen = new Pen(Color.White, 2.4f))
                {
                    whitePen.StartCap = LineCap.Round;
                    whitePen.EndCap = LineCap.Round;
                    g.DrawArc(whitePen, 6, 8, 20, 20, 225, 90);
                    g.DrawArc(whitePen, 10, 12, 12, 12, 225, 90);
                }
                using (SolidBrush dotBrush = new SolidBrush(Color.White))
                {
                    g.FillEllipse(dotBrush, 14, 20, 4, 4);
                }

                if (dotColor.HasValue)
                {
                    using (SolidBrush border = new SolidBrush(Color.White))
                    using (SolidBrush status = new SolidBrush(dotColor.Value))
                    {
                        g.FillEllipse(border, 20, 20, 11, 11);
                        g.FillEllipse(status, 22, 22, 7, 7);
                    }
                }

                IntPtr hIcon = bmp.GetHicon();
                try
                {
                    using (Icon temp = Icon.FromHandle(hIcon))
                    {
                        return (Icon)temp.Clone();
                    }
                }
                finally
                {
                    DestroyIcon(hIcon);
                }
            }
        }
    }
}
