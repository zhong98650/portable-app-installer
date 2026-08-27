using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace AppInstaller.Ui
{
    internal static class UiGeometry
    {
        public static GraphicsPath RoundedRectangle(Rectangle bounds, int radius)
        {
            int diameter = Math.Max(2, Math.Min(radius * 2, Math.Min(bounds.Width, bounds.Height)));
            var path = new GraphicsPath();
            path.AddArc(bounds.Left, bounds.Top, diameter, diameter, 180, 90);
            path.AddArc(bounds.Right - diameter, bounds.Top, diameter, diameter, 270, 90);
            path.AddArc(bounds.Right - diameter, bounds.Bottom - diameter, diameter, diameter, 0, 90);
            path.AddArc(bounds.Left, bounds.Bottom - diameter, diameter, diameter, 90, 90);
            path.CloseFigure();
            return path;
        }
    }

    public class GlassPanel : Panel
    {
        public GlassPanel()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                     ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw |
                     ControlStyles.SupportsTransparentBackColor, true);
            BackColor = Color.Transparent;
            FillColor = Color.FromArgb(155, 14, 22, 38);
            BorderColor = Color.FromArgb(70, 255, 255, 255);
            CornerRadius = 18;
        }

        public Color FillColor { get; set; }
        public Color BorderColor { get; set; }
        public int CornerRadius { get; set; }

        protected override void OnPaint(PaintEventArgs e)
        {
            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            var bounds = new Rectangle(1, 1, Math.Max(1, Width - 3), Math.Max(1, Height - 3));
            using (var path = UiGeometry.RoundedRectangle(bounds, CornerRadius))
            using (var brush = new SolidBrush(FillColor))
            using (var pen = new Pen(BorderColor, 1F))
            {
                e.Graphics.FillPath(brush, path);
                e.Graphics.DrawPath(pen, path);
            }
            base.OnPaint(e);
        }
    }

    public class ModernButton : Button
    {
        private bool _hovered;
        private bool _pressed;

        public ModernButton()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                     ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw |
                     ControlStyles.Opaque, true);
            SetStyle(ControlStyles.SupportsTransparentBackColor, false);
            UseVisualStyleBackColor = false;
            FlatStyle = FlatStyle.Flat;
            FlatAppearance.BorderSize = 0;
            FlatAppearance.MouseOverBackColor = Color.Empty;
            FlatAppearance.MouseDownBackColor = Color.Empty;
            ForeColor = Color.White;
            Cursor = Cursors.Hand;
            CornerRadius = 10;
            // 使用已经与玻璃卡片混合后的不透明颜色，避免 WinForms 原生 Button
            // 在反复悬停时把半透明颜色叠加成纯白色。
            NormalColor = Color.FromArgb(111, 115, 127);
            HoverColor = Color.FromArgb(143, 146, 156);
            PressedColor = Color.FromArgb(141, 156, 179);
            BackColor = NormalColor;
        }

        public int CornerRadius { get; set; }
        public Color NormalColor { get; set; }
        public Color HoverColor { get; set; }
        public Color PressedColor { get; set; }

        protected override void OnMouseEnter(EventArgs e) { base.OnMouseEnter(e); _hovered = true; Invalidate(); }
        protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); _hovered = false; _pressed = false; Invalidate(); }
        protected override void OnMouseDown(MouseEventArgs e) { base.OnMouseDown(e); _pressed = true; Invalidate(); }
        protected override void OnMouseUp(MouseEventArgs e) { base.OnMouseUp(e); _pressed = false; Invalidate(); }

        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);
            if (Width <= 0 || Height <= 0) return;
            using (var path = UiGeometry.RoundedRectangle(
                new Rectangle(0, 0, Math.Max(1, Width - 1), Math.Max(1, Height - 1)), CornerRadius))
            {
                Region oldRegion = Region;
                Region = new Region(path);
                oldRegion?.Dispose();
            }
        }

        protected override void OnPaintBackground(PaintEventArgs e)
        {
            // Opaque + Region 保证每次悬停都从干净表面开始，不再向父控件请求透明重绘。
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            var bounds = new Rectangle(0, 0, Math.Max(1, Width - 1), Math.Max(1, Height - 1));
            Color surface = !Enabled ? Color.FromArgb(73, 77, 89) :
                       _pressed ? PressedColor : _hovered ? HoverColor : NormalColor;
            using (var path = UiGeometry.RoundedRectangle(bounds, CornerRadius))
            using (var brush = new SolidBrush(surface))
            using (var pen = new Pen(Color.FromArgb(155, 196, 207, 225), 1F))
            {
                e.Graphics.FillPath(brush, path);
                e.Graphics.DrawPath(pen, path);
            }
            TextRenderer.DrawText(e.Graphics, Text, Font, ClientRectangle,
                Enabled ? ForeColor : Color.FromArgb(155, ForeColor),
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter |
                TextFormatFlags.EndEllipsis | TextFormatFlags.NoPadding);
        }
    }

    public class ModernCheckBox : CheckBox
    {
        private bool _hovered;

        public ModernCheckBox()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                     ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw |
                     ControlStyles.SupportsTransparentBackColor, true);
            BackColor = Color.Transparent;
            ForeColor = Color.FromArgb(238, 242, 250);
            Cursor = Cursors.Hand;
            AutoSize = false;
            Height = 28;
        }

        protected override void OnMouseEnter(EventArgs e) { _hovered = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { _hovered = false; Invalidate(); base.OnMouseLeave(e); }

        protected override void OnPaint(PaintEventArgs e)
        {
            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            base.OnPaintBackground(e);
            var box = new Rectangle(1, (Height - 18) / 2, 18, 18);
            using (var path = UiGeometry.RoundedRectangle(box, 5))
            using (var brush = new SolidBrush(Checked ? Color.FromArgb(220, 91, 138, 255) :
                       _hovered ? Color.FromArgb(105, 255, 255, 255) : Color.FromArgb(65, 255, 255, 255)))
            using (var pen = new Pen(Color.FromArgb(115, 255, 255, 255)))
            {
                e.Graphics.FillPath(brush, path);
                e.Graphics.DrawPath(pen, path);
            }
            if (Checked)
            {
                using (var pen = new Pen(Color.White, 2F) { StartCap = LineCap.Round, EndCap = LineCap.Round })
                {
                    e.Graphics.DrawLines(pen, new[]
                    {
                        new Point(5, Height / 2), new Point(9, Height / 2 + 4), new Point(16, Height / 2 - 4)
                    });
                }
            }
            TextRenderer.DrawText(e.Graphics, Text, Font,
                new Rectangle(27, 0, Math.Max(0, Width - 27), Height), ForeColor,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);
        }
    }

    public class GlassTextField : UserControl
    {
        public GlassTextField()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                     ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw |
                     ControlStyles.SupportsTransparentBackColor, true);
            BackColor = Color.Transparent;
            Editor = new TextBox
            {
                BorderStyle = BorderStyle.None,
                BackColor = Color.FromArgb(35, 43, 61),
                ForeColor = Color.White,
                Font = new Font("Microsoft YaHei UI", 9.5F),
                TabStop = true
            };
            Controls.Add(Editor);
            Height = 36;
        }

        public TextBox Editor { get; }

        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);
            if (Editor == null) return;
            Editor.SetBounds(12, Math.Max(4, (Height - Editor.PreferredHeight) / 2),
                Math.Max(1, Width - 24), Editor.PreferredHeight);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            var bounds = new Rectangle(0, 0, Math.Max(1, Width - 1), Math.Max(1, Height - 1));
            using (var path = UiGeometry.RoundedRectangle(bounds, 10))
            using (var brush = new SolidBrush(Color.FromArgb(112, 9, 18, 34)))
            using (var pen = new Pen(Editor.Focused ? Color.FromArgb(175, 114, 157, 255) :
                       Color.FromArgb(66, 255, 255, 255), Editor.Focused ? 1.5F : 1F))
            {
                e.Graphics.FillPath(brush, path);
                e.Graphics.DrawPath(pen, path);
            }
        }
    }

    public class GlassProgressBar : Control
    {
        private int _value;

        public GlassProgressBar()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                     ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw |
                     ControlStyles.SupportsTransparentBackColor, true);
            BackColor = Color.Transparent;
            Height = 8;
        }

        public int Value
        {
            get => _value;
            set { _value = Math.Max(0, Math.Min(100, value)); Invalidate(); }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            var bounds = new Rectangle(0, 0, Math.Max(1, Width - 1), Math.Max(1, Height - 1));
            using (var path = UiGeometry.RoundedRectangle(bounds, Height / 2))
            using (var brush = new SolidBrush(Color.FromArgb(58, 255, 255, 255)))
                e.Graphics.FillPath(brush, path);

            int width = (int)Math.Round(bounds.Width * (_value / 100D));
            if (width > 2)
            {
                var fill = new Rectangle(bounds.X, bounds.Y, width, bounds.Height);
                using (var path = UiGeometry.RoundedRectangle(fill, Height / 2))
                using (var brush = new LinearGradientBrush(fill,
                    Color.FromArgb(235, 77, 132, 255), Color.FromArgb(235, 126, 204, 255), 0F))
                    e.Graphics.FillPath(brush, path);
            }
        }
    }
}
