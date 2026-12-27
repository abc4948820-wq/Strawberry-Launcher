using System;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;

internal static class UiScale
{
    public static float Factor = 1f;
    public static float Zoom = 1.8f;

    public static void Initialize()
    {
        Factor = 1f;
        Zoom = 1.8f;
        try
        {
            SetProcessDPIAware();
            using (Graphics g = Graphics.FromHwnd(IntPtr.Zero))
            {
                Factor = Math.Max(1f, g.DpiX / 96f);
            }

            // Keep the larger, sharper UI while still fitting smaller displays.
            Rectangle work = Screen.PrimaryScreen.WorkingArea;
            float fitHeight = work.Height * 0.94f / (Factor * 560f);
            float fitWidth = work.Width * 0.94f / (Factor * 860f);
            float maxZoom = Math.Min(1.8f, Math.Min(fitHeight, fitWidth));
            Zoom = Math.Max(0.25f, maxZoom);
        }
        catch
        {
            Factor = 1f;
            Zoom = 1.5f;
        }
    }

    public static int Px(float logical)
    {
        return (int)Math.Round(logical * Factor * Zoom);
    }

    public static float Pxf(float logical)
    {
        return logical * Factor * Zoom;
    }

    [DllImport("user32.dll")]
    static extern bool SetProcessDPIAware();
}

internal static class UiFonts
{
    public static Font Create(float logicalPt, FontStyle style)
    {
        return new Font("Microsoft YaHei UI", logicalPt * UiScale.Zoom, style, GraphicsUnit.Point);
    }

    public static Font Create(string family, float logicalPt, FontStyle style)
    {
        return new Font(family, logicalPt * UiScale.Zoom, style, GraphicsUnit.Point);
    }
}

internal static class UiDwm
{
    [DllImport("dwmapi.dll")]
    static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int value, int size);

    public const int CornerPreferenceRound = 2;
    public const int CornerPreferenceRoundSmall = 3;

    public static bool Apply(IntPtr handle)
    {
        try
        {
            if (Environment.OSVersion.Version.Build < 22000) return false;
            int pref = CornerPreferenceRound;
            int hr = DwmSetWindowAttribute(handle, 33, ref pref, 4);
            if (hr != 0) return false;
            // subtle border colour (COLORREF: 0x00BBGGRR)
            int border = (112 << 16) | (72 << 8) | 88;
            DwmSetWindowAttribute(handle, 34, ref border, 4);
            return true;
        }
        catch
        {
            return false;
        }
    }
}

internal static class UiColors
{
    public static readonly Color BgTop = Color.FromArgb(27, 20, 38);
    public static readonly Color BgBottom = Color.FromArgb(12, 10, 18);
    public static readonly Color LeftTop = Color.FromArgb(44, 27, 64);
    public static readonly Color LeftBottom = Color.FromArgb(22, 15, 32);
    public static readonly Color Card = Color.FromArgb(24, 22, 32);
    public static readonly Color CardBorder = Color.FromArgb(62, 52, 82);
    public static readonly Color Input = Color.FromArgb(16, 14, 23);
    public static readonly Color InputBorder = Color.FromArgb(70, 59, 94);
    public static readonly Color Accent = Color.FromArgb(236, 72, 153);
    public static readonly Color AccentDark = Color.FromArgb(219, 39, 119);
    public static readonly Color AccentLight = Color.FromArgb(244, 114, 182);
    public static readonly Color TextPrimary = Color.FromArgb(248, 245, 255);
    public static readonly Color TextSecondary = Color.FromArgb(188, 181, 203);
    public static readonly Color TextMuted = Color.FromArgb(142, 134, 160);
    public static readonly Color SecondaryButton = Color.FromArgb(43, 36, 57);
    public static readonly Color SecondaryHover = Color.FromArgb(58, 48, 78);
    public static readonly Color InfoPanel = Color.FromArgb(31, 27, 42);
}

internal static class UiDraw
{
    public static GraphicsPath RoundRect(RectangleF rect, float radius)
    {
        GraphicsPath path = new GraphicsPath();
        float d = radius * 2f;
        if (d > rect.Width) d = rect.Width;
        if (d > rect.Height) d = rect.Height;
        if (d <= 0f) { path.AddRectangle(rect); return path; }
        path.AddArc(rect.X, rect.Y, d, d, 180f, 90f);
        path.AddArc(rect.Right - d, rect.Y, d, d, 270f, 90f);
        path.AddArc(rect.Right - d, rect.Bottom - d, d, d, 0f, 90f);
        path.AddArc(rect.X, rect.Bottom - d, d, d, 90f, 90f);
        path.CloseFigure();
        return path;
    }

    public static void Glow(Graphics g, Rectangle area, Color color, int centerX, int centerY, int radius, int centerAlpha)
    {
        int r = Math.Max(1, radius);
        using (GraphicsPath path = new GraphicsPath())
        {
            path.AddEllipse(centerX - r, centerY - r, r * 2, r * 2);
            using (PathGradientBrush brush = new PathGradientBrush(path))
            {
                brush.CenterPoint = new PointF(centerX, centerY);
                brush.CenterColor = Color.FromArgb(centerAlpha, color);
                brush.SurroundColors = new Color[] { Color.FromArgb(0, color) };
                GraphicsState state = g.Save();
                g.SetClip(area);
                g.FillPath(brush, path);
                g.Restore(state);
            }
        }
    }

    public static void DrawIcon(Graphics g, int kind, RectangleF rect, Color color)
    {
        if (kind <= 0) return;
        float sw = Math.Max(1.4f, rect.Height / 10f);
        using (Pen pen = new Pen(color, sw))
        {
            pen.StartCap = LineCap.Round;
            pen.EndCap = LineCap.Round;
            pen.LineJoin = LineJoin.Round;
            float cx = rect.X + rect.Width / 2f;
            float cy = rect.Y + rect.Height / 2f;
            float s = Math.Min(rect.Width, rect.Height);
            if (kind == 1)
            {
                float top = cy - s * 0.30f;
                float bottom = cy + s * 0.16f;
                g.DrawLine(pen, cx, top, cx, bottom);
                g.DrawLines(pen, new PointF[] {
                    new PointF(cx - s * 0.20f, bottom - s * 0.16f),
                    new PointF(cx, bottom),
                    new PointF(cx + s * 0.20f, bottom - s * 0.16f)
                });
                g.DrawLine(pen, cx - s * 0.30f, bottom + s * 0.20f, cx + s * 0.30f, bottom + s * 0.20f);
            }
            else if (kind == 2)
            {
                float left = cx - s * 0.32f;
                float right = cx + s * 0.32f;
                float top = cy - s * 0.20f;
                float bottom = cy + s * 0.24f;
                g.DrawLines(pen, new PointF[] {
                    new PointF(left, bottom),
                    new PointF(left, top),
                    new PointF(cx - s * 0.06f, top),
                    new PointF(cx + s * 0.02f, top + s * 0.10f),
                    new PointF(right, top + s * 0.10f),
                    new PointF(right, bottom),
                    new PointF(left, bottom)
                });
            }
            else if (kind == 3)
            {
                float r = s * 0.30f;
                g.DrawEllipse(pen, cx - r, cy - r, r * 2f, r * 2f);
                g.DrawEllipse(pen, cx - r * 0.45f, cy - r, r * 0.9f, r * 2f);
                g.DrawLine(pen, cx - r, cy, cx + r, cy);
            }
        }
    }
}

internal static class WinDrag
{
    [DllImport("user32.dll")]
    static extern bool ReleaseCapture();
    [DllImport("user32.dll")]
    static extern IntPtr SendMessage(IntPtr hWnd, int msg, int wParam, int lParam);

    public static void Drag(Form form)
    {
        ReleaseCapture();
        SendMessage(form.Handle, 0xA1, 0x2, 0);
    }
}

internal class CardPanel : Panel
{
    public CardPanel()
    {
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw | ControlStyles.SupportsTransparentBackColor, true);
        BackColor = UiColors.Card;
    }

    protected override void OnResize(EventArgs e)
    {
        base.OnResize(e);
        if (Width > 0 && Height > 0)
        {
            using (GraphicsPath path = UiDraw.RoundRect(new RectangleF(0, 0, Width, Height), UiScale.Pxf(18f)))
                Region = new Region(path);
        }
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
        using (GraphicsPath path = UiDraw.RoundRect(new RectangleF(1f, 1f, Width - 2f, Height - 2f), UiScale.Pxf(18f)))
        using (Pen pen = new Pen(UiColors.CardBorder, Math.Max(1f, UiScale.Pxf(1.2f))))
            e.Graphics.DrawPath(pen, path);
    }
}

internal class InfoPanel : Panel
{
    public InfoPanel()
    {
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw | ControlStyles.SupportsTransparentBackColor, true);
        BackColor = Color.FromArgb(31, 27, 42);
    }

    protected override void OnResize(EventArgs e)
    {
        base.OnResize(e);
        if (Width > 0 && Height > 0)
        {
            using (GraphicsPath path = UiDraw.RoundRect(new RectangleF(0, 0, Width, Height), UiScale.Pxf(10f)))
                Region = new Region(path);
        }
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
        using (GraphicsPath path = UiDraw.RoundRect(new RectangleF(1f, 1f, Width - 2f, Height - 2f), UiScale.Pxf(10f)))
        using (Pen pen = new Pen(Color.FromArgb(55, 46, 74), Math.Max(1f, UiScale.Pxf(1f))))
            e.Graphics.DrawPath(pen, path);
        float left = UiScale.Pxf(13f);
        float top = UiScale.Pxf(12f);
        float size = UiScale.Pxf(13f);
        using (Pen pen = new Pen(UiColors.AccentLight, Math.Max(1.4f, UiScale.Pxf(1.4f))))
        {
            e.Graphics.DrawEllipse(pen, left, top, size, size);
            using (Font font = UiFonts.Create("Segoe UI", 7f, FontStyle.Bold))
                TextRenderer.DrawText(e.Graphics, "i", font, new Rectangle((int)left, (int)top - 1, (int)size, (int)size), UiColors.AccentLight,
                    TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
        }
    }
}

internal class DarkTextBox : Control
{
    readonly TextBox inner;
    bool focused;
    public int IconKind;

    public DarkTextBox()
    {
        inner = new TextBox();
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw | ControlStyles.SupportsTransparentBackColor, true);
        BackColor = Color.Transparent;
        inner.BorderStyle = BorderStyle.None;
        inner.BackColor = UiColors.Input;
        inner.ForeColor = UiColors.TextPrimary;
        inner.Font = UiFonts.Create(10f, FontStyle.Regular);
        inner.AutoSize = false;
        inner.Height = UiScale.Px(24f);
        inner.Enter += delegate { focused = true; Invalidate(); };
        inner.Leave += delegate { focused = false; Invalidate(); };
        Controls.Add(inner);
        Cursor = Cursors.IBeam;
        Click += delegate { inner.Focus(); };
    }

    public string Value
    {
        get { return inner.Text; }
        set { inner.Text = value; }
    }

    protected override void OnEnabledChanged(EventArgs e)
    {
        base.OnEnabledChanged(e);
        inner.Enabled = Enabled;
        Invalidate();
    }

    protected override void OnResize(EventArgs e)
    {
        base.OnResize(e);
        if (inner != null)
        {
            int left = UiScale.Px(IconKind > 0 ? 42f : 14f);
            int right = UiScale.Px(14f);
            int h = UiScale.Px(24f);
            inner.SetBounds(left, Math.Max(0, (Height - h) / 2), Math.Max(20, Width - left - right), h);
        }
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
        RectangleF rect = new RectangleF(1f, 1f, Width - 2f, Height - 2f);
        using (GraphicsPath path = UiDraw.RoundRect(rect, UiScale.Pxf(11f)))
        {
            using (SolidBrush fill = new SolidBrush(Enabled ? UiColors.Input : Color.FromArgb(23, 20, 30)))
                e.Graphics.FillPath(fill, path);
            using (Pen pen = new Pen(focused ? UiColors.Accent : UiColors.InputBorder, focused ? Math.Max(1.7f, UiScale.Pxf(1.8f)) : Math.Max(1f, UiScale.Pxf(1.1f))))
                e.Graphics.DrawPath(pen, path);
        }
        if (IconKind > 0)
        {
            float sz = UiScale.Pxf(18f);
            UiDraw.DrawIcon(e.Graphics, IconKind, new RectangleF(UiScale.Pxf(12f), (Height - sz) / 2f, sz, sz), focused ? UiColors.AccentLight : UiColors.TextMuted);
        }
    }
}

internal class RoundButton : Button
{
    public bool Primary;
    public int IconKind;
    bool hovered;
    bool pressed;

    public RoundButton()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw | ControlStyles.SupportsTransparentBackColor, true);
        FlatStyle = FlatStyle.Flat;
        FlatAppearance.BorderSize = 0;
        BackColor = Color.Transparent;
        UseMnemonic = false;
        ForeColor = Color.White;
        Font = UiFonts.Create(9.5f, FontStyle.Regular);
        Cursor = Cursors.Hand;
        MouseEnter += delegate { hovered = true; Invalidate(); };
        MouseLeave += delegate { hovered = false; pressed = false; Invalidate(); };
        MouseDown += delegate { pressed = true; Invalidate(); };
        MouseUp += delegate { pressed = false; Invalidate(); };
        EnabledChanged += delegate { Invalidate(); };
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
        RectangleF rect = new RectangleF(1f, 1f, Width - 2f, Height - 2f);
        using (GraphicsPath path = UiDraw.RoundRect(rect, UiScale.Pxf(11f)))
        {
            if (Primary)
            {
                if (!Enabled)
                {
                    using (SolidBrush b = new SolidBrush(Color.FromArgb(80, 62, 92))) e.Graphics.FillPath(b, path);
                }
                else
                {
                    Color top = pressed ? UiColors.AccentDark : (hovered ? UiColors.AccentLight : UiColors.Accent);
                    Color bottom = pressed ? Color.FromArgb(190, 30, 100) : (hovered ? UiColors.Accent : UiColors.AccentDark);
                    using (LinearGradientBrush b = new LinearGradientBrush(ClientRectangle, top, bottom, LinearGradientMode.Vertical))
                        e.Graphics.FillPath(b, path);
                }
            }
            else
            {
                Color bg = !Enabled ? Color.FromArgb(31, 27, 42) : (pressed ? Color.FromArgb(35, 29, 48) : (hovered ? UiColors.SecondaryHover : UiColors.SecondaryButton));
                using (SolidBrush b = new SolidBrush(bg)) e.Graphics.FillPath(b, path);
                using (Pen pen = new Pen(Color.FromArgb(78, 66, 100), Math.Max(1f, UiScale.Pxf(1f)))) e.Graphics.DrawPath(pen, path);
            }
        }
        Color textColor = Enabled ? Color.White : Color.FromArgb(140, 132, 156);
        if (IconKind > 0)
        {
            Size textSize = TextRenderer.MeasureText(Text, Font);
            float iconSize = UiScale.Pxf(18f);
            float gap = UiScale.Pxf(6f);
            float total = iconSize + gap + textSize.Width;
            float startX = (Width - total) / 2f;
            UiDraw.DrawIcon(e.Graphics, IconKind, new RectangleF(startX, (Height - iconSize) / 2f, iconSize, iconSize), textColor);
            TextRenderer.DrawText(e.Graphics, Text, Font, new Rectangle((int)(startX + iconSize + gap), 0, Width - (int)(startX + iconSize + gap), Height), textColor,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
        }
        else
        {
            TextRenderer.DrawText(e.Graphics, Text, Font, ClientRectangle, textColor,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
        }
    }
}

internal class WindowGlyphButton : Button
{
    public bool Plus;
    bool hovered;

    public WindowGlyphButton()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        FlatStyle = FlatStyle.Flat;
        FlatAppearance.BorderSize = 0;
        UseMnemonic = false;
        Cursor = Cursors.Hand;
        MouseEnter += delegate { hovered = true; Invalidate(); };
        MouseLeave += delegate { hovered = false; Invalidate(); };
    }

    protected override void OnResize(EventArgs e)
    {
        base.OnResize(e);
        if (Width > 0 && Height > 0)
        {
            using (GraphicsPath path = UiDraw.RoundRect(new RectangleF(0, 0, Width, Height), Math.Min(Width, Height) / 2f))
                Region = new Region(path);
        }
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
        Color bg = hovered ? UiColors.Accent : Color.FromArgb(40, 32, 55);
        using (SolidBrush b = new SolidBrush(bg))
            e.Graphics.FillEllipse(b, 0, 0, Width - 1, Height - 1);
        Color color = hovered ? Color.White : Color.FromArgb(205, 196, 218);
        using (Pen pen = new Pen(color, Math.Max(1.8f, UiScale.Pxf(1.8f))))
        {
            pen.StartCap = LineCap.Round;
            pen.EndCap = LineCap.Round;
            float cx = Width / 2f;
            float cy = Height / 2f;
            float d = UiScale.Pxf(4.5f);
            e.Graphics.DrawLine(pen, cx - d, cy, cx + d, cy);
            if (Plus) e.Graphics.DrawLine(pen, cx, cy - d, cx, cy + d);
        }
    }
}

internal class CloseButton : Button
{
    bool hovered;

    public CloseButton()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        FlatStyle = FlatStyle.Flat;
        FlatAppearance.BorderSize = 0;
        UseMnemonic = false;
        Cursor = Cursors.Hand;
        MouseEnter += delegate { hovered = true; Invalidate(); };
        MouseLeave += delegate { hovered = false; Invalidate(); };
    }

    protected override void OnResize(EventArgs e)
    {
        base.OnResize(e);
        if (Width > 0 && Height > 0)
        {
            using (GraphicsPath path = UiDraw.RoundRect(new RectangleF(0, 0, Width, Height), Math.Min(Width, Height) / 2f))
                Region = new Region(path);
        }
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
        Color bg = hovered ? UiColors.Accent : Color.FromArgb(40, 32, 55);
        using (SolidBrush b = new SolidBrush(bg))
            e.Graphics.FillEllipse(b, 0, 0, Width - 1, Height - 1);
        Color color = hovered ? Color.White : Color.FromArgb(205, 196, 218);
        using (Pen pen = new Pen(color, Math.Max(1.8f, UiScale.Pxf(1.8f))))
        {
            pen.StartCap = LineCap.Round;
            pen.EndCap = LineCap.Round;
            float cx = Width / 2f;
            float cy = Height / 2f;
            float d = UiScale.Pxf(4.5f);
            e.Graphics.DrawLine(pen, cx - d, cy - d, cx + d, cy + d);
            e.Graphics.DrawLine(pen, cx + d, cy - d, cx - d, cy + d);
        }
    }
}

internal class GlowProgressBar : Control
{
    int value;
    public int Value
    {
        get { return value; }
        set { this.value = Math.Max(0, Math.Min(100, value)); Invalidate(); }
    }

    public GlowProgressBar()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw | ControlStyles.SupportsTransparentBackColor, true);
        BackColor = Color.Transparent;
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
        RectangleF track = new RectangleF(0.5f, 0.5f, Width - 1f, Height - 1f);
        using (GraphicsPath path = UiDraw.RoundRect(track, Height / 2f))
        using (SolidBrush b = new SolidBrush(Color.FromArgb(43, 35, 57)))
            e.Graphics.FillPath(b, path);
        if (value <= 0) return;
        float w = (Width - 1f) * value / 100f;
        if (w < Height) w = Height;
        RectangleF fill = new RectangleF(0.5f, 0.5f, w, Height - 1f);
        using (GraphicsPath path = UiDraw.RoundRect(fill, Height / 2f))
        using (LinearGradientBrush b = new LinearGradientBrush(new RectangleF(0, 0, Math.Max(1f, w), Height), UiColors.AccentDark, UiColors.AccentLight, LinearGradientMode.Horizontal))
            e.Graphics.FillPath(b, path);
    }
}

internal class LoadingSpinner : Control
{
    System.Windows.Forms.Timer timer;
    float angle;
    public LoadingSpinner()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw | ControlStyles.SupportsTransparentBackColor, true);
        BackColor = Color.Transparent;
        timer = new System.Windows.Forms.Timer();
        timer.Interval = 30;
        timer.Tick += delegate { angle += 12f; if (angle >= 360f) angle -= 360f; Invalidate(); };
    }

    public void StartSpin() { timer.Start(); }
    public void StopSpin() { timer.Stop(); }

    protected override void OnPaint(PaintEventArgs e)
    {
        e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
        float m = Math.Max(2f, UiScale.Pxf(3f));
        float sw = Math.Max(2f, UiScale.Pxf(2f));
        using (Pen pen = new Pen(Color.FromArgb(55, 46, 74), sw))
            e.Graphics.DrawEllipse(pen, m, m, Width - m * 2 - 1, Height - m * 2 - 1);
        using (Pen pen = new Pen(UiColors.AccentLight, sw))
        {
            pen.StartCap = LineCap.Round;
            pen.EndCap = LineCap.Round;
            e.Graphics.DrawArc(pen, m, m, Width - m * 2 - 1, Height - m * 2 - 1, angle, 100f);
        }
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing && timer != null) timer.Dispose();
        base.Dispose(disposing);
    }
}

public class InstallerForm : Form
{
    readonly DarkTextBox urlBox;
    readonly DarkTextBox pathBox;
    readonly RoundButton browseButton;
    readonly RoundButton installButton;
    readonly RoundButton closeButton;
    readonly CloseButton windowCloseButton;
    readonly WindowGlyphButton windowZoomOutButton;
    readonly WindowGlyphButton windowZoomInButton;
    readonly GlowProgressBar progressBar;
    readonly LoadingSpinner spinner;
    readonly Label statusLabel;
    readonly Label percentLabel;
    readonly Label titleLabel;
    readonly Label subtitleLabel;
    readonly Label urlLabel;
    readonly Label dirLabel;
    readonly Label noteLabel;
    readonly Label footerLabel;
    readonly CardPanel card;
    readonly InfoPanel info;
    readonly Bitmap logoImage;
    bool installing;
    bool installed;
    string installedExe;
    bool nativeWindowBorder;
    bool layoutReady;

    public InstallerForm(string initialUrl, string initialDir)
    {
        Text = "Strawberry Launcher 安装程序";
        StartPosition = FormStartPosition.Manual;
        FormBorderStyle = FormBorderStyle.None;
        MaximizeBox = false;
        MinimizeBox = false;
        AutoScaleMode = AutoScaleMode.None;
        ClientSize = new Size(UiScale.Px(860f), UiScale.Px(560f));
        MinimumSize = new Size(UiScale.Px(860f), UiScale.Px(560f));
        Font = UiFonts.Create(9.5f, FontStyle.Regular);
        DoubleBuffered = true;
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        BackColor = UiColors.BgBottom;
        Paint += OnFormPaint;
        MouseDown += delegate(object s, MouseEventArgs e) { if (e.Button == MouseButtons.Left && e.X < UiScale.Px(300f)) WinDrag.Drag(this); };
        FormClosing += OnFormClosing;

        try
        {
            using (Icon icon = new Icon(Application.ExecutablePath, new Size(128, 128)))
            {
                if (icon != null) logoImage = icon.ToBitmap();
            }
        }
        catch { }
        if (logoImage == null)
        {
            try
            {
                using (Icon icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath))
                {
                    if (icon != null) logoImage = icon.ToBitmap();
                }
            }
            catch { }
        }

        titleLabel = new Label();
        titleLabel.Text = "安装 Strawberry Launcher";
        titleLabel.Font = UiFonts.Create(18f, FontStyle.Bold);
        titleLabel.ForeColor = UiColors.TextPrimary;
        titleLabel.BackColor = Color.Transparent;
        titleLabel.AutoSize = true;
        titleLabel.Location = new Point(328, 32);
        Controls.Add(titleLabel);

        subtitleLabel = new Label();
        subtitleLabel.Text = "在线安装程序 · 当前用户：" + Environment.UserName + " · 无需管理员权限";
        subtitleLabel.Font = UiFonts.Create(9.5f, FontStyle.Regular);
        subtitleLabel.ForeColor = UiColors.TextMuted;
        subtitleLabel.BackColor = Color.Transparent;
        subtitleLabel.AutoSize = true;
        subtitleLabel.Location = new Point(330, 68);
        Controls.Add(subtitleLabel);

        windowCloseButton = new CloseButton();
        windowCloseButton.Size = new Size(32, 32);
        windowCloseButton.Location = new Point(810, 22);
        windowCloseButton.Click += delegate { if (!installing) Close(); };
        Controls.Add(windowCloseButton);

        windowZoomOutButton = new WindowGlyphButton();
        windowZoomOutButton.Size = new Size(32, 32);
        windowZoomOutButton.AccessibleName = "缩小界面";
        windowZoomOutButton.Click += delegate { ChangeZoom(-0.1f); };
        Controls.Add(windowZoomOutButton);

        windowZoomInButton = new WindowGlyphButton();
        windowZoomInButton.Plus = true;
        windowZoomInButton.Size = new Size(32, 32);
        windowZoomInButton.AccessibleName = "放大界面";
        windowZoomInButton.Click += delegate { ChangeZoom(0.1f); };
        Controls.Add(windowZoomInButton);

        card = new CardPanel();
        card.Location = new Point(328, 100);
        card.Size = new Size(504, 250);
        Controls.Add(card);

        urlLabel = new Label();
        urlLabel.Text = "软件本体下载地址";
        urlLabel.ForeColor = UiColors.TextSecondary;
        urlLabel.BackColor = Color.Transparent;
        urlLabel.Font = UiFonts.Create(9.5f, FontStyle.Regular);
        urlLabel.AutoSize = true;
        urlLabel.Location = new Point(22, 18);
        card.Controls.Add(urlLabel);

        urlBox = new DarkTextBox();
        urlBox.IconKind = 3;
        urlBox.Location = new Point(22, 40);
        urlBox.Size = new Size(460, 40);
        urlBox.Value = initialUrl;
        card.Controls.Add(urlBox);

        dirLabel = new Label();
        dirLabel.Text = "安装目录";
        dirLabel.ForeColor = UiColors.TextSecondary;
        dirLabel.BackColor = Color.Transparent;
        dirLabel.Font = UiFonts.Create(9.5f, FontStyle.Regular);
        dirLabel.AutoSize = true;
        dirLabel.Location = new Point(22, 94);
        card.Controls.Add(dirLabel);

        pathBox = new DarkTextBox();
        pathBox.IconKind = 2;
        pathBox.Location = new Point(22, 116);
        pathBox.Size = new Size(356, 40);
        pathBox.Value = initialDir;
        card.Controls.Add(pathBox);

        browseButton = new RoundButton();
        browseButton.Text = "浏览";
        browseButton.IconKind = 2;
        browseButton.Location = new Point(388, 116);
        browseButton.Size = new Size(94, 40);
        browseButton.Click += OnBrowseClicked;
        card.Controls.Add(browseButton);

        info = new InfoPanel();
        info.Location = new Point(22, 174);
        info.Size = new Size(460, 58);
        card.Controls.Add(info);

        noteLabel = new Label();
        noteLabel.Text = "安装器会下载 ZIP 本体并写入卸载信息、快捷方式、文件关联和 strawberry:// 协议；卸载时保留用户数据。";
        noteLabel.ForeColor = UiColors.TextMuted;
        noteLabel.BackColor = UiColors.InfoPanel;
        noteLabel.Font = UiFonts.Create(8.5f, FontStyle.Regular);
        noteLabel.AutoSize = false;
        noteLabel.Location = new Point(34, 8);
        noteLabel.Size = new Size(414, 42);
        info.Controls.Add(noteLabel);

        progressBar = new GlowProgressBar();
        progressBar.Location = new Point(328, 374);
        progressBar.Size = new Size(504, 10);
        Controls.Add(progressBar);

        percentLabel = new Label();
        percentLabel.Text = "";
        percentLabel.ForeColor = UiColors.AccentLight;
        percentLabel.BackColor = Color.Transparent;
        percentLabel.Font = UiFonts.Create(9.5f, FontStyle.Bold);
        percentLabel.AutoSize = false;
        percentLabel.TextAlign = ContentAlignment.MiddleRight;
        percentLabel.Location = new Point(768, 392);
        percentLabel.Size = new Size(64, 20);
        Controls.Add(percentLabel);

        spinner = new LoadingSpinner();
        spinner.Size = new Size(16, 16);
        spinner.Location = new Point(328, 422);
        spinner.Visible = false;
        Controls.Add(spinner);

        statusLabel = new Label();
        statusLabel.Text = "点击“开始安装”下载并安装。";
        statusLabel.ForeColor = UiColors.TextSecondary;
        statusLabel.BackColor = Color.Transparent;
        statusLabel.Font = UiFonts.Create(9.5f, FontStyle.Regular);
        statusLabel.AutoSize = false;
        statusLabel.Location = new Point(350, 418);
        statusLabel.Size = new Size(482, 24);
        Controls.Add(statusLabel);

        footerLabel = new Label();
        footerLabel.Text = "Strawberry Launcher  ·  simplemcserver.com";
        footerLabel.ForeColor = Color.FromArgb(104, 96, 122);
        footerLabel.BackColor = Color.Transparent;
        footerLabel.AutoSize = true;
        footerLabel.Font = UiFonts.Create(8f, FontStyle.Regular);
        footerLabel.Location = new Point(328, 532);
        Controls.Add(footerLabel);

        closeButton = new RoundButton();
        closeButton.Text = "取消";
        closeButton.Location = new Point(610, 490);
        closeButton.Size = new Size(64, 38);
        closeButton.Click += OnCloseClicked;
        Controls.Add(closeButton);

        installButton = new RoundButton();
        installButton.Primary = true;
        installButton.IconKind = 1;
        installButton.Text = "开始安装";
        installButton.Location = new Point(682, 490);
        installButton.Size = new Size(150, 38);
        installButton.Click += OnInstallClicked;
        Controls.Add(installButton);

        layoutReady = true;
        ApplyResponsiveLayout();
    }

    static Point Pt(float x, float y)
    {
        return new Point(UiScale.Px(x), UiScale.Px(y));
    }

    static Size Sz(float width, float height)
    {
        return new Size(UiScale.Px(width), UiScale.Px(height));
    }

    void ApplyResponsiveLayout()
    {
        if (!layoutReady) return;
        float scale = UiScale.Factor * UiScale.Zoom;
        if (scale <= 0f) return;

        float w = Math.Max(860f, ClientSize.Width / scale);
        float h = Math.Max(560f, ClientSize.Height / scale);

        titleLabel.Location = Pt(328f, 32f);
        subtitleLabel.Location = Pt(330f, 68f);

        windowCloseButton.Location = Pt(w - 50f, 22f);
        windowCloseButton.Size = Sz(32f, 32f);
        windowZoomInButton.Location = Pt(w - 90f, 22f);
        windowZoomInButton.Size = Sz(32f, 32f);
        windowZoomOutButton.Location = Pt(w - 130f, 22f);
        windowZoomOutButton.Size = Sz(32f, 32f);

        float cardWidth = Math.Max(360f, w - 328f - 28f);
        card.Location = Pt(328f, 100f);
        card.Size = Sz(cardWidth, 250f);

        float infoWidth = cardWidth - 44f;
        urlLabel.Location = Pt(22f, 18f);
        urlBox.Location = Pt(22f, 40f);
        urlBox.Size = Sz(cardWidth - 44f, 40f);
        dirLabel.Location = Pt(22f, 94f);
        pathBox.Location = Pt(22f, 116f);
        pathBox.Size = Sz(cardWidth - 148f, 40f);
        browseButton.Location = Pt(cardWidth - 116f, 116f);
        browseButton.Size = Sz(94f, 40f);
        info.Location = Pt(22f, 174f);
        info.Size = Sz(infoWidth, 58f);
        noteLabel.Location = Pt(34f, 8f);
        noteLabel.Size = Sz(Math.Max(180f, infoWidth - 46f), 42f);

        progressBar.Location = Pt(328f, h - 186f);
        progressBar.Size = Sz(Math.Max(180f, w - 328f - 28f), 10f);
        percentLabel.Location = Pt(w - 28f - 64f, h - 168f);
        percentLabel.Size = Sz(64f, 20f);
        spinner.Location = Pt(328f, h - 138f);
        spinner.Size = Sz(16f, 16f);
        statusLabel.Location = Pt(350f, h - 142f);
        statusLabel.Size = Sz(Math.Max(180f, w - 350f - 28f), 24f);
        footerLabel.Location = Pt(328f, h - 28f);
        closeButton.Location = Pt(w - 250f, h - 70f);
        closeButton.Size = Sz(64f, 38f);
        installButton.Location = Pt(w - 178f, h - 70f);
        installButton.Size = Sz(150f, 38f);
        Invalidate();
    }

    void ChangeZoom(float delta)
    {
        float oldZoom = UiScale.Zoom;
        float target = (float)Math.Round((oldZoom + delta) * 100f) / 100f;
        float newZoom = Math.Max(0.25f, Math.Min(2.0f, target));
        if (Math.Abs(newZoom - oldZoom) < 0.001f) return;

        float oldScale = UiScale.Factor * oldZoom;
        float logicalWidth = ClientSize.Width / oldScale;
        float logicalHeight = ClientSize.Height / oldScale;
        float ratio = newZoom / oldZoom;

        UiScale.Zoom = newZoom;
        MinimumSize = Size.Empty;
        ClientSize = new Size(
            (int)Math.Round(logicalWidth * UiScale.Factor * newZoom),
            (int)Math.Round(logicalHeight * UiScale.Factor * newZoom));

        Font oldFormFont = Font;
        if (oldFormFont != null)
        {
            Font = new Font(oldFormFont.FontFamily, oldFormFont.Size * ratio, oldFormFont.Style, oldFormFont.Unit, oldFormFont.GdiCharSet, oldFormFont.GdiVerticalFont);
        }
        ScaleFonts(this, ratio);

        MinimumSize = new Size(UiScale.Px(860f), UiScale.Px(560f));
        ApplyResponsiveLayout();
        Invalidate(true);
    }

    static void ScaleFonts(Control parent, float ratio)
    {
        foreach (Control child in parent.Controls)
        {
            if (child.Font != null)
            {
                Font old = child.Font;
                child.Font = new Font(old.FontFamily, old.Size * ratio, old.Style, old.Unit, old.GdiCharSet, old.GdiVerticalFont);
            }
            if (child.HasChildren) ScaleFonts(child, ratio);
        }
    }

    protected override CreateParams CreateParams
    {
        get
        {
            CreateParams cp = base.CreateParams;
            cp.ClassStyle |= 0x20000; // CS_DROPSHADOW
            return cp;
        }
    }

    protected override void WndProc(ref Message m)
    {
        const int WM_NCHITTEST = 0x84;
        if (m.Msg == WM_NCHITTEST)
        {
            base.WndProc(ref m);
            if ((int)m.Result == 1)
            {
                Point pos = PointToClient(Cursor.Position);
                int grip = Math.Max(6, UiScale.Px(6f));
                bool left = pos.X < grip;
                bool right = pos.X >= ClientSize.Width - grip;
                bool top = pos.Y < grip;
                bool bottom = pos.Y >= ClientSize.Height - grip;

                if (left || right || top || bottom)
                {
                    if (left && top) m.Result = (IntPtr)13;          // HTTOPLEFT
                    else if (right && top) m.Result = (IntPtr)14;    // HTTOPRIGHT
                    else if (left && bottom) m.Result = (IntPtr)16;  // HTBOTTOMLEFT
                    else if (right && bottom) m.Result = (IntPtr)17; // HTBOTTOMRIGHT
                    else if (left) m.Result = (IntPtr)10;            // HTLEFT
                    else if (right) m.Result = (IntPtr)11;           // HTRIGHT
                    else if (top) m.Result = (IntPtr)12;             // HTTOP
                    else m.Result = (IntPtr)15;                      // HTBOTTOM
                    return;
                }

                // The custom title bar can be used to move the window too.
                if (pos.Y < UiScale.Px(84f) &&
                    !windowCloseButton.Bounds.Contains(pos) &&
                    !windowZoomInButton.Bounds.Contains(pos) &&
                    !windowZoomOutButton.Bounds.Contains(pos))
                {
                    m.Result = (IntPtr)2; // HTCAPTION
                    return;
                }
            }
            return;
        }
        base.WndProc(ref m);
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        nativeWindowBorder = UiDwm.Apply(Handle);
        if (nativeWindowBorder)
        {
            Region = null;
        }
        else
        {
            ApplyRegion();
        }
    }

    void ApplyRegion()
    {
        if (nativeWindowBorder) return;
        if (Width > 0 && Height > 0)
        {
            using (GraphicsPath path = UiDraw.RoundRect(new RectangleF(0, 0, Width, Height), UiScale.Pxf(14f)))
                Region = new Region(path);
        }
    }

    protected override void OnResize(EventArgs e)
    {
        base.OnResize(e);
        ApplyRegion();
        ApplyResponsiveLayout();
    }

    protected override void OnShown(EventArgs e)
    {
        Rectangle work = Screen.PrimaryScreen.WorkingArea;
        Location = new Point(work.Left + (work.Width - Width) / 2, work.Top + (work.Height - Height) / 2);
        base.OnShown(e);
        ActiveControl = installButton;
    }

    void OnFormClosing(object sender, FormClosingEventArgs e)
    {
        if (installing) e.Cancel = true;
    }

    void OnFormPaint(object sender, PaintEventArgs e)
    {
        Graphics g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;
        float f = UiScale.Factor * UiScale.Zoom;
        g.ScaleTransform(f, f);
        int logicalWidth = Math.Max(860, (int)Math.Round(ClientSize.Width / f));
        int logicalHeight = Math.Max(560, (int)Math.Round(ClientSize.Height / f));
        Rectangle logicalClient = new Rectangle(0, 0, logicalWidth, logicalHeight);
        Rectangle left = new Rectangle(0, 0, 300, logicalHeight);
        using (LinearGradientBrush bg = new LinearGradientBrush(logicalClient, UiColors.BgTop, UiColors.BgBottom, 35f))
            g.FillRectangle(bg, logicalClient);
        UiDraw.Glow(g, logicalClient, Color.FromArgb(236, 72, 153), logicalWidth - 40, 20, 260, 80);
        UiDraw.Glow(g, logicalClient, Color.FromArgb(139, 92, 246), 420, 600, 240, 55);
        GraphicsState saved = g.Save();
        g.SetClip(left);
        using (LinearGradientBrush leftBg = new LinearGradientBrush(left, UiColors.LeftTop, UiColors.LeftBottom, 70f))
            g.FillRectangle(leftBg, left);
        UiDraw.Glow(g, left, Color.FromArgb(236, 72, 153), 70, 80, 190, 105);
        UiDraw.Glow(g, left, Color.FromArgb(139, 92, 246), 240, 400, 210, 85);

        int cx = 150, cy = (int)Math.Round(logicalHeight * 0.568f);
        using (GraphicsPath planet = new GraphicsPath())
        {
            planet.AddEllipse(cx - 82, cy - 82, 164, 164);
            using (PathGradientBrush pb = new PathGradientBrush(planet))
            {
                pb.CenterPoint = new PointF(cx - 30, cy - 34);
                pb.CenterColor = Color.FromArgb(91, 64, 122);
                pb.SurroundColors = new Color[] { Color.FromArgb(32, 23, 49) };
                g.FillPath(pb, planet);
            }
            using (Pen pen = new Pen(Color.FromArgb(78, 60, 106), 1.2f))
                g.DrawPath(pen, planet);
        }
        using (Pen grid = new Pen(Color.FromArgb(46, 72, 58, 100), 1f))
        {
            g.DrawEllipse(grid, cx - 52, cy - 82, 104, 164);
            g.DrawEllipse(grid, cx - 18, cy - 82, 36, 164);
            g.DrawLine(grid, cx - 82, cy, cx + 82, cy);
            g.DrawEllipse(grid, cx - 82, cy - 42, 164, 84);
            g.DrawEllipse(grid, cx - 82, cy + 30, 164, 44);
        }
        GraphicsState orbit = g.Save();
        g.TranslateTransform(cx, cy);
        g.RotateTransform(-18f);
        using (Pen pen = new Pen(Color.FromArgb(120, 236, 72, 153), 1.5f))
        {
            pen.DashStyle = DashStyle.Custom;
            pen.DashPattern = new float[] { 4f, 3f };
            g.DrawEllipse(pen, -132, -42, 264, 84);
        }
        using (SolidBrush dot = new SolidBrush(UiColors.Accent))
            g.FillEllipse(dot, -14, -44, 9, 9);
        g.Restore(orbit);

        using (SolidBrush bubbleA = new SolidBrush(Color.FromArgb(236, 72, 153)))
        {
            using (GraphicsPath b = UiDraw.RoundRect(new RectangleF(28, 178, 78, 42), 12f))
                g.FillPath(bubbleA, b);
            g.FillPolygon(bubbleA, new PointF[] { new PointF(92, 216), new PointF(106, 230), new PointF(78, 220) });
            using (SolidBrush line = new SolidBrush(Color.FromArgb(255, 225, 242)))
            {
                g.FillRectangle(line, 42, 190, 46, 4);
                g.FillRectangle(line, 42, 202, 30, 4);
            }
        }
        using (SolidBrush bubbleB = new SolidBrush(Color.FromArgb(49, 42, 68)))
        {
            using (GraphicsPath b = UiDraw.RoundRect(new RectangleF(170, 150, 74, 40), 12f))
                g.FillPath(bubbleB, b);
            g.FillPolygon(bubbleB, new PointF[] { new PointF(190, 188), new PointF(178, 202), new PointF(210, 190) });
            using (SolidBrush line = new SolidBrush(Color.FromArgb(112, 100, 136)))
            {
                g.FillRectangle(line, 184, 162, 42, 4);
                g.FillRectangle(line, 184, 173, 26, 4);
            }
        }
        if (logoImage != null)
        {
            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
            g.DrawImage(logoImage, new Rectangle(32, 32, 44, 44));
        }
        if (!nativeWindowBorder)
        {
            using (GraphicsPath edge = UiDraw.RoundRect(new RectangleF(0.7f, 0.7f, logicalWidth - 1.4f, logicalHeight - 1.4f), 14f))
            using (Pen pen = new Pen(Color.FromArgb(92, 76, 120), 1.4f))
                g.DrawPath(pen, edge);
        }
        g.Restore(saved);
        g.ResetTransform();

        using (SolidBrush white = new SolidBrush(UiColors.TextPrimary))
        using (SolidBrush accent = new SolidBrush(UiColors.AccentLight))
        using (SolidBrush muted = new SolidBrush(UiColors.TextMuted))
        using (SolidBrush dim = new SolidBrush(Color.FromArgb(120, 110, 145)))
        using (Font tf = UiFonts.Create(18f, FontStyle.Bold))
        using (Font sf = UiFonts.Create(9.5f, FontStyle.Regular))
        using (Font tag = UiFonts.Create(9f, FontStyle.Regular))
        using (Font small = UiFonts.Create(8.5f, FontStyle.Regular))
        {
            g.DrawString("Strawberry", tf, white, UiScale.Pxf(84f), UiScale.Pxf(26f));
            g.DrawString("Launcher", sf, accent, UiScale.Pxf(86f), UiScale.Pxf(56f));
            g.DrawString("Minecraft Java 版启动器", tag, muted, UiScale.Pxf(34f), UiScale.Pxf(92f));
            g.DrawString("Windows x64  ·  在线安装", small, dim, UiScale.Pxf(34f), UiScale.Pxf(logicalHeight - 36f));
        }
    }

    void OnBrowseClicked(object sender, EventArgs e)
    {
        if (installing) return;
        using (FolderBrowserDialog dialog = new FolderBrowserDialog())
        {
            dialog.Description = "选择 Strawberry Launcher 安装目录";
            dialog.SelectedPath = pathBox.Value;
            dialog.ShowNewFolderButton = true;
            if (dialog.ShowDialog(this) == DialogResult.OK) pathBox.Value = dialog.SelectedPath;
        }
    }

    void OnCloseClicked(object sender, EventArgs e)
    {
        if (installing) return;
        Close();
    }

    void OnInstallClicked(object sender, EventArgs e)
    {
        if (installing) return;
        if (installed)
        {
            try
            {
                if (!string.IsNullOrEmpty(installedExe) && File.Exists(installedExe))
                    Process.Start(new ProcessStartInfo(installedExe) { WorkingDirectory = Path.GetDirectoryName(installedExe), UseShellExecute = true });
                Close();
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, "无法启动 Strawberry Launcher：" + ex.Message, "启动失败", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
            return;
        }

        string url = urlBox.Value.Trim();
        string dir = pathBox.Value.Trim();
        if (dir.Length == 0)
        {
            MessageBox.Show(this, "请填写安装目录。", "提示", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }
        try { dir = Path.GetFullPath(dir); } catch (Exception ex)
        {
            MessageBox.Show(this, "安装目录无效：" + ex.Message, "提示", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }
        Uri uri;
        if (!Uri.TryCreate(url, UriKind.Absolute, out uri) || (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps))
        {
            MessageBox.Show(this, "下载地址无效，必须是 http 或 https 地址。", "提示", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }

        installing = true;
        urlBox.Enabled = false;
        pathBox.Enabled = false;
        browseButton.Enabled = false;
        installButton.Enabled = false;
        closeButton.Enabled = false;
        windowCloseButton.Enabled = false;
        installButton.Text = "正在安装...";
        progressBar.Value = 0;
        percentLabel.Text = "";
        statusLabel.Text = "准备中...";
        spinner.Visible = true;
        spinner.StartSpin();
        Invalidate();

        Thread worker = new Thread(delegate()
        {
            try
            {
                InstallerLogic.Install(url, dir, delegate(int percent, string message)
                {
                    if (IsDisposed) return;
                    try
                    {
                        BeginInvoke((Action)delegate()
                        {
                            if (IsDisposed) return;
                            progressBar.Value = Math.Max(0, Math.Min(100, percent));
                            percentLabel.Text = percent + "%";
                            statusLabel.Text = message;
                        });
                    }
                    catch { }
                });
                if (!IsDisposed)
                {
                    try { BeginInvoke((Action)delegate() { OnInstallSucceeded(dir); }); } catch { }
                }
            }
            catch (Exception ex)
            {
                if (!IsDisposed)
                {
                    try { BeginInvoke((Action)delegate() { OnInstallFailed(ex); }); } catch { }
                }
            }
        });
        worker.IsBackground = true;
        worker.Start();
    }

    void OnInstallSucceeded(string dir)
    {
        installing = false;
        installed = true;
        installedExe = Path.Combine(dir, InstallerLogic.ExeName);
        progressBar.Value = 100;
        percentLabel.Text = "100%";
        statusLabel.Text = "安装完成：" + dir;
        spinner.StopSpin();
        spinner.Visible = false;
        installButton.Enabled = true;
        installButton.Text = "启动 Strawberry Launcher";
        installButton.IconKind = 0;
        closeButton.Enabled = true;
        closeButton.Text = "关闭";
        windowCloseButton.Enabled = true;
    }

    void OnInstallFailed(Exception ex)
    {
        installing = false;
        progressBar.Value = 0;
        percentLabel.Text = "";
        statusLabel.Text = "安装失败";
        spinner.StopSpin();
        spinner.Visible = false;
        installButton.Enabled = true;
        installButton.IconKind = 1;
        installButton.Text = "开始安装";
        urlBox.Enabled = true;
        pathBox.Enabled = true;
        browseButton.Enabled = true;
        closeButton.Enabled = true;
        windowCloseButton.Enabled = true;
        MessageBox.Show(this, "安装失败：\n" + ex.Message, "Strawberry Launcher", MessageBoxButtons.OK, MessageBoxIcon.Error);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            if (logoImage != null) logoImage.Dispose();
        }
        base.Dispose(disposing);
    }
}
