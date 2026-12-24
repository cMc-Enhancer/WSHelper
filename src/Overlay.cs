using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;
using System.Windows.Forms;

namespace WSHelper
{
    internal static class Theme
    {
        public static readonly Color Base = Color.FromArgb(18, 22, 31);
        public static readonly Color Panel = Color.FromArgb(30, 36, 47);
        public static readonly Color Border = Color.FromArgb(55, 65, 80);
        public static readonly Color Ink = Color.FromArgb(244, 247, 252);
        public static readonly Color Muted = Color.FromArgb(165, 178, 198);
        public static readonly Color Mint = Color.FromArgb(84, 229, 187);
        public static readonly Color Amber = Color.FromArgb(255, 194, 102);
        public static readonly Color Red = Color.FromArgb(255, 111, 109);

        public static GraphicsPath Rounded(Rectangle rect, int radius)
        {
            var path = new GraphicsPath();
            int d = radius * 2;
            path.AddArc(rect.Left, rect.Top, d, d, 180, 90);
            path.AddArc(rect.Right - d, rect.Top, d, d, 270, 90);
            path.AddArc(rect.Right - d, rect.Bottom - d, d, d, 0, 90);
            path.AddArc(rect.Left, rect.Bottom - d, d, d, 90, 90);
            path.CloseFigure();
            return path;
        }

        public static void Box(Graphics g, Rectangle r, Color fill, Color edge, int radius)
        {
            using (var path = Rounded(r, radius))
            using (var brush = new SolidBrush(fill))
            using (var pen = new Pen(edge))
            {
                g.FillPath(brush, path);
                g.DrawPath(pen, path);
            }
        }

        public static void Text(Graphics g, string text, int x, int y, int width, int height,
                                int pixels, Color color, bool bold = false, bool center = false,
                                string name = "Microsoft YaHei UI")
        {
            using (var font = new Font(name, pixels, bold ? FontStyle.Bold : FontStyle.Regular, GraphicsUnit.Pixel))
                TextRenderer.DrawText(g, text, font, new Rectangle(x, y, width, height), color,
                    TextFormatFlags.NoPadding | TextFormatFlags.SingleLine | TextFormatFlags.VerticalCenter |
                    TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis |
                    (center ? TextFormatFlags.HorizontalCenter : TextFormatFlags.Left));
        }
    }

    internal static class OverlaySize
    {
        public const int Min = 75, Max = 250;
        public static int Clamp(int percent) { return Math.Max(Min, Math.Min(Max, percent)); }
        public static Size Pixels(int percent)
        {
            return Pixels(percent,new Size(224,58));
        }
        public static Size Pixels(int percent, Size basis)
        {
            int p = Clamp(percent);
            return new Size((basis.Width * p + 50) / 100, (basis.Height * p + 50) / 100);
        }

        public static int Drag(int initial, int dx, int dy, bool fromLeft, bool centered)
        {
            return Drag(initial, dx, dy, fromLeft, centered, new Size(224,58));
        }
        public static int Drag(int initial, int dx, int dy, bool fromLeft, bool centered, Size basis)
        {
            // A centered overlay expands on both sides of its fixed midpoint.
            double delta = Math.Abs(dx) >= Math.Abs(dy)
                ? dx * (fromLeft ? -1 : 1) * (centered ? 2 : 1) / (double)basis.Width
                : dy / (double)basis.Height;
            return Clamp(initial + (int)Math.Round(delta * 100));
        }
    }

    // The corner handles scaling independently from dragging the main window.
    internal sealed class ResizeGrip : WindowLayer
    {
        private Point origin;
        private int initial;
        private bool hover, left, centered;
        private readonly FloatingPanel overlay;
        public bool Dragging { get; private set; }
        public bool FromLeft { get { return left; } }

        public ResizeGrip(FloatingPanel owner)
        {
            overlay = owner;
            AutoScaleMode = AutoScaleMode.None;
            FormBorderStyle = FormBorderStyle.None;
            StartPosition = FormStartPosition.Manual;
            ShowInTaskbar = false;
            DoubleBuffered = true;
            BackColor = Theme.Base;
            ClientSize = new Size(19,19);
        }

        protected override CreateParams CreateParams
        {
            get
            {
                var cp = base.CreateParams;
                cp.ExStyle |= 0x08000080; // NOACTIVATE | TOOLWINDOW
                return cp;
            }
        }

        public void Follow(bool fromLeft, bool isCentered)
        {
            Target=overlay.Target;
            if (!Dragging) centered = isCentered;
            if (!Dragging && (left != fromLeft || Region == null))
            {
                left = fromLeft;
                Cursor = left ? Cursors.SizeNESW : Cursors.SizeNWSE;
                using (var path = new GraphicsPath())
                {
                    path.AddPolygon(new[] { new Point(1,18), new Point(18,1), new Point(18,8),
                        new Point(15,14), new Point(9,18) });
                    if (left) using (var mirror = new Matrix(-1,0,0,1,19,0)) path.Transform(mirror);
                    Region = new Region(path);
                }
            }
            var pos = new Point(left ? overlay.Left : overlay.Right - Width, overlay.Bottom - Height);
            if (Location != pos) Location = pos;
            if (!Visible) Show(overlay);
            Stack();
        }

        protected override void OnMouseEnter(EventArgs e) { hover = true; Invalidate(); }
        protected override void OnMouseLeave(EventArgs e) { hover = false; Invalidate(); }
        protected override void OnMouseDown(MouseEventArgs e)
        {
            if (e.Button != MouseButtons.Left) return;
            if (e.Clicks == 2) { overlay.ChangeSize(100, true); return; }
            origin = PointToScreen(e.Location);
            initial = overlay.Percent;
            Dragging = true;
            Capture = true;
            Invalidate();
        }
        protected override void OnMouseMove(MouseEventArgs e)
        {
            if (!Dragging) return;
            Point current = PointToScreen(e.Location);
            int size = OverlaySize.Drag(initial, current.X - origin.X, current.Y - origin.Y, left, centered, overlay.Basis);
            overlay.ChangeSize(size, false);
        }
        protected override void OnMouseUp(MouseEventArgs e)
        {
            if (e.Button == MouseButtons.Left) Finish();
        }
        protected override void OnMouseCaptureChanged(EventArgs e)
        {
            if (!Capture) Finish();
            base.OnMouseCaptureChanged(e);
        }
        private void Finish()
        {
            if (!Dragging) return;
            Dragging = false;
            Capture = false;
            overlay.ChangeSize(overlay.Percent, true);
            Invalidate();
        }
        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            if (left) { g.TranslateTransform(19,0); g.ScaleTransform(-1,1); }
            using (var pen = new Pen(hover || Dragging ? Theme.Ink : Theme.Mint, 2))
            {
                pen.StartCap = pen.EndCap = LineCap.Round;
                g.DrawLine(pen, 6, 15, 15, 6);
                g.DrawLine(pen, 11, 15, 15, 11);
            }
        }
    }

    internal abstract class FloatingPanel : WindowLayer
    {
        internal const int Free = 3;
        private bool moving, moved;
        private Point pressPoint, initialLocation;
        private Point? custom;
        public Point? Offset {get;set;}
        public Point? CustomPosition
        {
            get { return custom; }
            set
            {
                custom=value;
                Offset=value.HasValue && !ClientLimit.IsEmpty ?
                    (Point?)new Point(value.Value.X-ClientLimit.X,value.Value.Y-ClientLimit.Y) : null;
            }
        }
        internal void RestoreOffset(string[] lines,int start)
        {
            int x,y;
            if(lines.Length>=start+2 && int.TryParse(lines[start],out x) && int.TryParse(lines[start+1],out y)
                && x>=0 && y>=0 && x<32768 && y<32768) Offset=new Point(x,y);
        }
        internal string OffsetX {get {return Offset.HasValue?Offset.Value.X.ToString():"";}}
        internal string OffsetY {get {return Offset.HasValue?Offset.Value.Y.ToString():"";}}
        public event Action PositionSaved;
        public Size Basis {get; private set;}
        private readonly ResizeGrip grip;
        private Rectangle anchor, screen;
        private int position;
        private bool locked;
        public bool Interacting { get { return moving || grip.Dragging; } }
        public int Percent { get; private set; }
        public event Action<bool> ScaleChanged;
        public bool LeftGrip { get { return grip.FromLeft; } }
        protected Rectangle ClientLimit { get; set; }

        protected FloatingPanel(int width,int height)
        {
            Basis = new Size(width,height);
            AutoScaleMode = AutoScaleMode.None;
            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.Manual;
            BackColor = Theme.Base;
            Opacity = 0.96;
            DoubleBuffered = true;
            grip = new ResizeGrip(this);
            ChangeSize(100, false);
        }

        protected bool Bind(Game game)
        {
            if(!Available(game))
            {
                if(Visible) Hide();
                return false;
            }
            if(Target!=game.Handle && Visible) Hide();
            if(Interacting && Target==game.Handle && ClientLimit!=game.Bounds)
            {
                Hide();return false;
            }
            Target=game.Handle;
            ClientLimit=game.Bounds;
            if(!Offset.HasValue && custom.HasValue)
                CustomPosition=KeepVisible(custom.Value,Size,ClientLimit);
            if(Offset.HasValue) custom=new Point(ClientLimit.X+Offset.Value.X,ClientLimit.Y+Offset.Value.Y);
            return true;
        }
        protected override CreateParams CreateParams
        {
            get
            {
                var cp = base.CreateParams;
                // Keep game focus. Only a locked overlay passes clicks through.
                cp.ExStyle |= 0x08080080;
                if (locked) cp.ExStyle |= 0x20;
                return cp;
            }
        }

        protected int S(int n) { return (n * Percent + 50) / 100; }

        internal static Point KeepVisible(Point p, Size size, Rectangle area)
        {
            return new Point(Math.Max(area.Left, Math.Min(area.Right - size.Width, p.X)),
                             Math.Max(area.Top, Math.Min(area.Bottom - size.Height, p.Y)));
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            if (e.Button != MouseButtons.Left || locked || grip.Dragging) return;
            pressPoint = PointToScreen(e.Location);
            initialLocation = Location;
            moved = false;
            moving = true;
            Capture = true;
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            if (!moving) return;
            var cursor = PointToScreen(e.Location);
            int dx = cursor.X - pressPoint.X, dy = cursor.Y - pressPoint.Y;
            if (!moved && Math.Abs(dx) < 3 && Math.Abs(dy) < 3) return;
            moved = true;
            var next = new Point(initialLocation.X + dx, initialLocation.Y + dy);
            Location = ClientLimit.IsEmpty ? next : KeepVisible(next,Size,ClientLimit);
            grip.Follow(false, false);
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            if (e.Button == MouseButtons.Left) EndMove();
        }

        protected override void OnMouseCaptureChanged(EventArgs e)
        {
            if (!Capture) EndMove();
            base.OnMouseCaptureChanged(e);
        }

        private void EndMove()
        {
            if (!moving) return;
            moving = false;
            Capture = false;
            if (!moved) return;
            position = Free;
            screen = ClientLimit.IsEmpty ? Screen.FromRectangle(Bounds).WorkingArea : ClientLimit;
            CustomPosition = KeepVisible(Location, Size, screen);
            if (Visible) Arrange();
            if (PositionSaved != null) PositionSaved();
        }

        public void ChangeSize(int percent, bool save)
        {
            percent = OverlaySize.Clamp(percent);
            if(!ClientLimit.IsEmpty)
                percent=Math.Max(OverlaySize.Min,Math.Min(percent,Math.Min(ClientLimit.Width*100/Basis.Width,ClientLimit.Height*100/Basis.Height)));
            if (percent == Percent && !save) return;
            if (percent != Percent)
            {
                Percent = percent;
                ResizePanel();
            }
            if (ScaleChanged != null) ScaleChanged(save);
        }

        protected void SetBasis(Size basis)
        {
            if (Basis == basis) return;
            Basis = basis;
            ResizePanel();
        }

        private void ResizePanel()
        {
            ClientSize = OverlaySize.Pixels(Percent,Basis);
            using (var path = Theme.Rounded(ClientRectangle, Math.Min(14,S(14)))) Region = new Region(path);
            if (Visible) Arrange();
            Invalidate();
        }

        protected virtual Point DefaultLocation(Rectangle screen, Rectangle anchor, int position)
        {
            int x = position == 1 ? screen.Right - Width - 16 : anchor.Left + (anchor.Width - Width) / 2;
            int y = position == 0 ? anchor.Top + 8 : position==2 ? screen.Y+(screen.Height-Height)/2 : screen.Top + 12;
            return new Point(x,y);
        }

        protected void Arrange()
        {
            if (moving) {Stack();grip.Stack();return;}
            if(Target==IntPtr.Zero || ClientLimit.IsEmpty) return;
            if(!ClientLimit.Contains(new Rectangle(ClientLimit.Location,Size)))
            {
                int limit=Math.Min(ClientLimit.Width*100/Basis.Width,ClientLimit.Height*100/Basis.Height);
                if(limit<OverlaySize.Min) {if(Visible) Hide();return;}
                ChangeSize(limit,false);
            }
            var wanted = position == Free && CustomPosition.HasValue
                ? CustomPosition.Value : DefaultLocation(screen,anchor,position);
            var point = KeepVisible(wanted, Size, screen);
            if (Location != point) Location = point;
            if (!Visible) Show();
            Stack();
            if (locked) grip.Hide();
            else grip.Follow(position == 1 || wanted.X > point.X, position != 1 && position != Free && point.X == wanted.X);
        }

        protected void ConfigureLayout(int placement, Rectangle area, bool sizeLocked)
        {
            if (Interacting) return;
            position = placement;
            anchor = position == Free && CustomPosition.HasValue ? new Rectangle(CustomPosition.Value, Size) : area;
            screen = ClientLimit.IsEmpty ? Screen.FromRectangle(anchor).WorkingArea : ClientLimit;
            if (locked != sizeLocked)
            {
                locked = sizeLocked;
                if (IsHandleCreated) UpdateStyles();
            }
            Cursor = locked ? Cursors.Default : Cursors.SizeAll;
        }

        protected override void OnVisibleChanged(EventArgs e)
        {
            if (!Visible && grip != null && !grip.IsDisposed) grip.Hide();
            base.OnVisibleChanged(e);
        }
        protected override void Dispose(bool disposing)
        {
            if (disposing && grip != null && !grip.IsDisposed) grip.Dispose();
            base.Dispose(disposing);
        }
    }

    internal sealed class Overlay : FloatingPanel
    {
        private long left;
        private bool started, preview, expired, bright;
        private string status, identity;
        private Color accent;

        public Overlay() : base(224,58) { }

        public void Display(Game game, Countdown timer, long now, int placement, bool failed, bool sizeLocked)
        {
            if(!Bind(game)) return;
            ConfigureLayout(placement,game.Bounds,sizeLocked);
            preview = timer == null;
            expired = !preview && timer.LastHit >= 0 && timer.Left(now) == 0;
            bright = expired && ((now - timer.LastHit - Countdown.Duration) / 500) % 2 == 0;
            if (preview)
            {
                left = Countdown.Duration;
                started = true;
                accent = Theme.Mint;
                status = "尺寸预览";
            }
            else
            {
                left = timer.Left(now);
                started = timer.LastHit >= 0;
                identity = "PID " + game.Pid;
                accent = failed ? Theme.Amber : !started ? Theme.Mint :
                         left <= 5000 ? Theme.Red : left <= 10000 ? Theme.Amber : Theme.Mint;
                status = failed ? "画面不可用" : left > 0 ? "命中倒计时" : started ? "时间已到" :
                         timer.Active ? "等待命中" : "等待切入";
            }
            Arrange();
            Invalidate();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            Theme.Box(g, new Rectangle(0, 0, Width - 1, Height - 1),
                bright ? Color.FromArgb(67, 28, 38) : Theme.Base, bright ? Theme.Red : Theme.Border, Math.Min(14,S(14)));
            var circle = new Rectangle(S(13), S(12), S(34), S(34));
            using (var track = new Pen(Theme.Border, S(3))) g.DrawEllipse(track, circle);
            using (var pen = new Pen(accent, S(3)))
            {
                pen.StartCap = pen.EndCap = LineCap.Round;
                if (left > 0) g.DrawArc(pen, circle, -90, 360f * left / Countdown.Duration);
                else if (!started) g.DrawArc(pen, circle, -90, 90);
            }
            Theme.Text(g, "HP", S(12), S(11), S(36), S(36), S(13), accent, true, true, "Segoe UI");
            Theme.Text(g, status, S(59), S(7), S(78), S(23), S(14), Theme.Ink, true);
            string caption = preview ? Width + " × " + Height : identity;
            Theme.Text(g, caption, S(59), S(28), S(81), S(21), S(12), Theme.Muted, false, false, "Segoe UI");
            if (expired)
            {
                using (var cross = new Pen(bright ? Theme.Red : Color.FromArgb(108,58,66), S(5)))
                {
                    cross.StartCap = cross.EndCap = LineCap.Round;
                    g.DrawLine(cross,S(163),S(16),S(189),S(42));
                    g.DrawLine(cross,S(189),S(16),S(163),S(42));
                }
                return;
            }
            string value = started ? (Math.Ceiling(left / 100.0) / 10).ToString("0.0", CultureInfo.InvariantCulture) : "--.-";
            Theme.Text(g, value, S(137), 0, S(78), Height, S(30), accent, true, true, "Consolas");
        }
    }
}
