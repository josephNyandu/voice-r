using System.Drawing.Drawing2D;

namespace CtrlPModal;

/// <summary>Bouton contour volt sur fond sombre (partagé par les modales).</summary>
internal sealed class StyledOutlineButton : Button
{
    public StyledOutlineButton()
    {
        FlatStyle = FlatStyle.Flat;
        FlatAppearance.BorderSize = 0;
        ForeColor = UiTheme.Volt;
        BackColor = UiTheme.Ink;
        Font = UiTheme.Display(9.5f, FontStyle.Bold);
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer, true);
    }

    protected override void OnMouseEnter(EventArgs e)
    {
        base.OnMouseEnter(e);
        BackColor = Color.FromArgb(40, 55, 22);
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        base.OnMouseLeave(e);
        BackColor = UiTheme.Ink;
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        var r = ClientRectangle;
        r.Inflate(-1, -1);
        using var path = RoundedRectHelper.RoundedRect(r, 6);
        using var b = new SolidBrush(BackColor);
        g.FillPath(b, path);
        var border = Enabled ? UiTheme.Volt : Color.FromArgb(80, 80, 90);
        using var pen = new Pen(border, 2f);
        g.DrawPath(pen, path);
        var fg = Enabled ? ForeColor : UiTheme.CreamMuted;
        TextRenderer.DrawText(
            g,
            Text,
            Font,
            ClientRectangle,
            fg,
            TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.WordBreak);
    }
}

internal static class RoundedRectHelper
{
    internal static GraphicsPath RoundedRect(Rectangle bounds, int radius)
    {
        var d = radius * 2;
        var path = new GraphicsPath();
        path.AddArc(bounds.Left, bounds.Top, d, d, 180, 90);
        path.AddArc(bounds.Right - d, bounds.Top, d, d, 270, 90);
        path.AddArc(bounds.Right - d, bounds.Bottom - d, d, d, 0, 90);
        path.AddArc(bounds.Left, bounds.Bottom - d, d, d, 90, 90);
        path.CloseFigure();
        return path;
    }
}
