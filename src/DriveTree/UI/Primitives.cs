using System.Drawing.Drawing2D;
using System.ComponentModel;

namespace DriveTree.UI;

internal enum ButtonStyle
{
    Primary,
    Secondary,
    Soft,
    Ghost,
    Danger
}

/// <summary>Custom-painted rounded button that keeps native keyboard and accessibility behavior.</summary>
internal sealed class RoundedButton : Button
{
    private bool _hover;
    private bool _pressed;

    public RoundedButton()
    {
        SetStyle(
            ControlStyles.UserPaint |
            ControlStyles.AllPaintingInWmPaint |
            ControlStyles.OptimizedDoubleBuffer |
            ControlStyles.ResizeRedraw |
            ControlStyles.SupportsTransparentBackColor,
            true);
        FlatStyle = FlatStyle.Flat;
        FlatAppearance.BorderSize = 0;
        BackColor = Color.White;
        ForeColor = Theme.Ink;
        Font = Theme.ButtonFont;
        UseVisualStyleBackColor = false;
        UseMnemonic = false;
        Cursor = Cursors.Hand;
        TabStop = true;
        Height = 38;
        AccessibleRole = AccessibleRole.PushButton;
    }

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    [Browsable(false)]
    public ButtonStyle Style { get; set; } = ButtonStyle.Secondary;

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    [Browsable(false)]
    public int CornerRadius { get; set; } = 10;

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    [Browsable(false)]
    public float FontPointSize { get; set; } = 9.2f;

    protected override void OnMouseEnter(EventArgs e)
    {
        _hover = true;
        Invalidate();
        base.OnMouseEnter(e);
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        _hover = false;
        _pressed = false;
        Invalidate();
        base.OnMouseLeave(e);
    }

    protected override void OnMouseDown(MouseEventArgs mevent)
    {
        if (mevent.Button == MouseButtons.Left)
        {
            _pressed = true;
            Invalidate();
        }
        base.OnMouseDown(mevent);
    }

    protected override void OnMouseUp(MouseEventArgs mevent)
    {
        _pressed = false;
        Invalidate();
        base.OnMouseUp(mevent);
    }

    protected override void OnEnabledChanged(EventArgs e)
    {
        Invalidate();
        base.OnEnabledChanged(e);
    }

    protected override void OnGotFocus(EventArgs e)
    {
        Invalidate();
        base.OnGotFocus(e);
    }

    protected override void OnLostFocus(EventArgs e)
    {
        Invalidate();
        base.OnLostFocus(e);
    }

    protected override void OnTextChanged(EventArgs e)
    {
        Invalidate();
        base.OnTextChanged(e);
    }

    protected override void OnPaint(PaintEventArgs pevent)
    {
        var g = pevent.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.Clear(BackColor);

        var (normal, hover, pressed, text, border) = Colors();
        var fill = !Enabled ? DisabledFill() : _pressed ? pressed : _hover ? hover : normal;
        var textColor = !Enabled ? DisabledText() : text;

        var rect = new RectangleF(0.5f, 0.5f, Width - 1f, Height - 1f);
        var radius = Theme.S(this, CornerRadius);
        var borderWidth = border == Color.Transparent || (!Enabled && Style != ButtonStyle.Primary) ? 0f : 1f;
        Theme.DrawRounded(g, rect, radius, fill, border, borderWidth);

        if (Focused && ShowFocusCues)
        {
            var focusRect = RectangleF.Inflate(rect, -Theme.S(this, 3), -Theme.S(this, 3));
            using var focusPath = Theme.RoundedRect(focusRect, Math.Max(2, radius - Theme.S(this, 3)));
            using var pen = new Pen(Theme.Alpha(text == Color.White ? Color.White : Theme.Accent, 190), Math.Max(1f, Theme.S(this, 1.2f)))
            {
                DashStyle = DashStyle.Dot
            };
            g.DrawPath(pen, focusPath);
        }

        using var font = new Font(Font.FontFamily, FontPointSize, FontStyle.Bold, GraphicsUnit.Point);
        Theme.DrawCenter(g, Text, font, textColor, new RectangleF(Theme.S(this, 8), 0, Width - Theme.S(this, 16), Height));
    }

    private (Color Normal, Color Hover, Color Pressed, Color Text, Color Border) Colors() => Style switch
    {
        ButtonStyle.Primary => (Theme.Accent, Color.FromArgb(28, 94, 232), Theme.AccentPressed, Color.White, Color.Transparent),
        ButtonStyle.Soft => (Theme.AccentSoft, Color.FromArgb(219, 233, 255), Color.FromArgb(205, 224, 255), Theme.AccentDark, Color.Transparent),
        ButtonStyle.Ghost => (Color.White, Theme.AccentSofter, Theme.AccentSoft, Theme.Accent, Color.Transparent),
        ButtonStyle.Danger => (Theme.Red, Color.FromArgb(204, 56, 64), Color.FromArgb(182, 46, 54), Color.White, Color.Transparent),
        _ => (Color.White, Theme.SurfaceSoft, Theme.AccentSofter, Theme.Ink, Theme.BorderStrong)
    };

    private Color DisabledFill() => Style switch
    {
        ButtonStyle.Primary => Color.FromArgb(188, 204, 239),
        ButtonStyle.Secondary => Theme.SurfaceSoft,
        _ => Theme.SurfaceSoft
    };

    private Color DisabledText() => Style == ButtonStyle.Primary ? Color.White : Theme.Subtle;
}

/// <summary>Base class for owner-drawn controls. Painting is fully double buffered.</summary>
internal abstract class BufferedControl : Control
{
    protected BufferedControl()
    {
        SetStyle(
            ControlStyles.UserPaint |
            ControlStyles.AllPaintingInWmPaint |
            ControlStyles.OptimizedDoubleBuffer |
            ControlStyles.ResizeRedraw,
            true);
        BackColor = Theme.Background;
        Font = Theme.BodyFont;
        DoubleBuffered = true;
    }

    protected float S(float value) => Theme.S(this, value);

    protected int Si(float value) => Theme.Si(this, value);

    protected RectangleF CardBounds => new(0.5f, 0.5f, Width - 1f, Height - 1f);
}
