using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace RestaurantReviews
{
    internal sealed partial class NearbyWindow
    {
        private static readonly Color Accent = Color.FromArgb(140, 48, 82);
        private static readonly Color Ink = Color.FromArgb(65, 35, 45);
        private static readonly Color Muted = Color.FromArgb(103, 74, 85);
        private static readonly Color Canvas = Color.FromArgb(252, 243, 238);
        private static readonly Color Surface = Color.FromArgb(255, 252, 249);
        private static readonly Color Tint = Color.FromArgb(251, 234, 239);
        private static readonly Color Line = Color.FromArgb(233, 205, 214);
        private static readonly Color Gold = Color.FromArgb(137, 68, 38);
        private static readonly Color RowStripe = Color.FromArgb(255, 245, 243);
        private static readonly Color HeroPink = Color.FromArgb(252, 225, 231);

        private static Image ThemeImage(string name)
        {
            using (Stream stream = typeof(NearbyWindow).Assembly.GetManifestResourceStream(name))
            {
                if (stream == null) return null;
                using (Image image = Image.FromStream(stream)) return new Bitmap(image);
            }
        }

        private static PictureBox Artwork(Image image)
        {
            var art = new PictureBox { Image = image, BackColor = Color.Transparent, SizeMode = PictureBoxSizeMode.Zoom, TabStop = false };
            art.Disposed += delegate { if (image != null) image.Dispose(); };
            return art;
        }

        private static Font UiFont(float size, FontStyle style = FontStyle.Regular)
        {
            return new Font("Microsoft YaHei UI", size, style);
        }

        private int ScaleUi(int pixels)
        {
            return (int)Math.Round(pixels * CurrentAutoScaleDimensions.Height / 96f);
        }

        private static GraphicsPath RoundedPath(RectangleF bounds, float radius)
        {
            float diameter = Math.Min(radius * 2, Math.Min(bounds.Width, bounds.Height));
            var path = new GraphicsPath();
            if (diameter <= 1)
            {
                path.AddRectangle(bounds);
                return path;
            }
            path.AddArc(bounds.Left, bounds.Top, diameter, diameter, 180, 90);
            path.AddArc(bounds.Right - diameter, bounds.Top, diameter, diameter, 270, 90);
            path.AddArc(bounds.Right - diameter, bounds.Bottom - diameter, diameter, diameter, 0, 90);
            path.AddArc(bounds.Left, bounds.Bottom - diameter, diameter, diameter, 90, 90);
            path.CloseFigure();
            return path;
        }

        private sealed class ThemeCard : Panel
        {
            private readonly Color endColor;
            private readonly int radius;
            public bool Highlighted { get; set; }

            public ThemeCard(Color fill, int radius, Color endColor = default(Color))
            {
                this.radius = radius;
                this.endColor = endColor;
                BackColor = fill;
                SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            }

            protected override void OnPaintBackground(PaintEventArgs e)
            {
                using (var backdrop = new SolidBrush(Parent == null ? Canvas : Parent.BackColor))
                    e.Graphics.FillRectangle(backdrop, e.ClipRectangle);
                if (Width < 2 || Height < 2) return;
                e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
                float scale = e.Graphics.DpiX / 96f;
                float edge = scale / 2;
                var bounds = new RectangleF(edge, edge, Width - scale, Height - scale);
                using (var path = RoundedPath(bounds, radius * scale))
                using (Brush brush = SurfaceBrush(bounds))
                using (var border = new Pen(Highlighted ? Accent : Line, scale))
                {
                    e.Graphics.FillPath(brush, path);
                    e.Graphics.DrawPath(border, path);
                }
            }

            public void PaintInterior(Graphics graphics, Rectangle area, Point offset)
            {
                float scale = graphics.DpiX / 96f;
                var bounds = new RectangleF(scale / 2 - offset.X, scale / 2 - offset.Y, Width - scale, Height - scale);
                using (Brush brush = SurfaceBrush(bounds)) graphics.FillRectangle(brush, area);
            }

            private Brush SurfaceBrush(RectangleF bounds)
            {
                return endColor.IsEmpty ? (Brush)new SolidBrush(BackColor) : new LinearGradientBrush(bounds, BackColor, endColor, 8f);
            }
        }

        private enum ButtonTone { Primary, Secondary, Outline }

        private sealed class ThemeButton : Button
        {
            private bool hovered;
            private bool pressed;
            private ButtonTone tone;

            public ThemeButton()
            {
                SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer |
                    ControlStyles.ResizeRedraw, true);
            }

            public ButtonTone Tone
            {
                get { return tone; }
                set { if (tone != value) { tone = value; Invalidate(); } }
            }

            protected override void OnPaint(PaintEventArgs e)
            {
                if (Width < 3 || Height < 3) return;
                PaintBackdrop(e.Graphics);
                bool primary = Enabled && tone == ButtonTone.Primary;
                Color fill = primary ? Accent : tone == ButtonTone.Outline ? Surface : Tint;
                Color stroke = primary ? fill : Line;
                Color text = primary ? Color.White : tone == ButtonTone.Outline ? Ink : Accent;
                if (!Enabled)
                {
                    fill = Color.FromArgb(248, 239, 238);
                    text = Color.FromArgb(131, 103, 114);
                }
                else if (hovered || pressed)
                {
                    fill = primary ? (pressed ? Color.FromArgb(111, 33, 61) : Color.FromArgb(126, 40, 73)) :
                        (pressed ? Color.FromArgb(242, 214, 225) : Color.FromArgb(248, 224, 233));
                    if (primary) stroke = fill;
                }
                float scale = e.Graphics.DpiX / 96f;
                float edge = scale / 2;
                var bounds = new RectangleF(edge, edge, Width - scale, Height - scale);
                e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
                using (var path = RoundedPath(bounds, 8 * scale))
                using (var brush = new SolidBrush(fill))
                using (var pen = new Pen(stroke, scale))
                {
                    e.Graphics.FillPath(brush, path);
                    e.Graphics.DrawPath(pen, path);
                }
                if (Focused && ShowFocusCues)
                {
                    bounds.Inflate(-2 * scale, -2 * scale);
                    using (var path = RoundedPath(bounds, 6 * scale))
                    using (var pen = new Pen(primary ? Color.White : Accent, scale)) e.Graphics.DrawPath(pen, path);
                }
                var textBounds = Rectangle.Inflate(ClientRectangle, -(int)Math.Ceiling(5 * scale), 0);
                TextFormatFlags flags = TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter |
                    TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis;
                if (!ShowKeyboardCues) flags |= TextFormatFlags.HidePrefix;
                TextRenderer.DrawText(e.Graphics, Text, Font, textBounds, text, flags);
            }

            private void PaintBackdrop(Graphics graphics)
            {
                Point offset = Location;
                for (Control ancestor = Parent; ancestor != null; ancestor = ancestor.Parent)
                {
                    var card = ancestor as ThemeCard;
                    if (card != null) { card.PaintInterior(graphics, ClientRectangle, offset); return; }
                    offset.Offset(ancestor.Location);
                }
                Color background = Parent == null || Parent.BackColor.A != 255 ? Canvas : Parent.BackColor;
                using (var brush = new SolidBrush(background)) graphics.FillRectangle(brush, ClientRectangle);
            }

            protected override void OnMouseEnter(EventArgs e) { base.OnMouseEnter(e); hovered = true; Invalidate(); }
            protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); hovered = false; Invalidate(); }
            protected override void OnMouseDown(MouseEventArgs e) { base.OnMouseDown(e); pressed = e.Button == MouseButtons.Left; Invalidate(); }
            protected override void OnMouseUp(MouseEventArgs e) { base.OnMouseUp(e); pressed = false; Invalidate(); }
            protected override void OnMouseCaptureChanged(EventArgs e) { base.OnMouseCaptureChanged(e); pressed = false; Invalidate(); }
            protected override void OnKeyDown(KeyEventArgs e) { base.OnKeyDown(e); if (e.KeyCode == Keys.Space) { pressed = true; Invalidate(); } }
            protected override void OnKeyUp(KeyEventArgs e) { base.OnKeyUp(e); if (e.KeyCode == Keys.Space) { pressed = false; Invalidate(); } }
            protected override void OnLostFocus(EventArgs e) { base.OnLostFocus(e); pressed = false; Invalidate(); }
            protected override void OnGotFocus(EventArgs e) { base.OnGotFocus(e); Invalidate(); }
            protected override void OnEnabledChanged(EventArgs e) { base.OnEnabledChanged(e); pressed = hovered = false; Invalidate(); }
        }

        private static void ApplyWindowChrome(Form window)
        {
            window.Load += delegate
            {
                // Build every control at 96-DPI dimensions before WinForms applies the desktop scale.
                window.SuspendLayout();
                window.AutoScaleDimensions = new SizeF(96, 96);
                window.AutoScaleMode = AutoScaleMode.Dpi;
                window.ResumeLayout(true);
                window.PerformAutoScale();
            };
            window.HandleCreated += delegate
            {
                const int borderColor = 34, captionColor = 35, textColor = 36;
                SetChromeColor(window.Handle, borderColor, Line);
                SetChromeColor(window.Handle, captionColor, HeroPink);
                SetChromeColor(window.Handle, textColor, Ink);
            };
        }

        private static void SetChromeColor(IntPtr handle, int attribute, Color color)
        {
            int colorRef = ColorTranslator.ToWin32(color);
            DwmSetWindowAttribute(handle, attribute, ref colorRef, sizeof(int));
        }

        [DllImport("dwmapi.dll")]
        private static extern int DwmSetWindowAttribute(IntPtr handle, int attribute, ref int value, int size);
    }
}
