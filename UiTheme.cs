using System.Drawing.Drawing2D;

namespace CtrlPModal;

/// <summary>
/// Direction esthétique : « cabine de diffusion nocturne » — utilitaire broadcast,
/// contraste fort, signal volt + alerte corail, pas de palette générique violet/blanc.
/// </summary>
internal static class UiTheme
{
    internal static readonly Color Void = Color.FromArgb(11, 11, 14);
    internal static readonly Color Ink = Color.FromArgb(18, 18, 24);
    internal static readonly Color Ash = Color.FromArgb(36, 36, 46);
    internal static readonly Color Rail = Color.FromArgb(58, 58, 72);
    internal static readonly Color Cream = Color.FromArgb(244, 235, 216);
    internal static readonly Color CreamMuted = Color.FromArgb(168, 158, 142);
    internal static readonly Color Volt = Color.FromArgb(210, 255, 77);
    internal static readonly Color VoltDim = Color.FromArgb(120, 150, 40);
    internal static readonly Color Coral = Color.FromArgb(255, 92, 77);
    internal static readonly Color CoralHover = Color.FromArgb(255, 130, 118);
    internal static readonly Color CoralPress = Color.FromArgb(200, 58, 48);
    internal static readonly Color SignalAmber = Color.FromArgb(255, 168, 36);
    internal static readonly Color VoltGlow = Color.FromArgb(60, 210, 255, 77);
    internal static readonly Color InkLight = Color.FromArgb(28, 28, 36);
    internal static readonly Color DisconnectOrange = Color.FromArgb(255, 140, 50);

    internal static Font Display(float sizeInPoints, FontStyle style = FontStyle.Bold)
    {
        foreach (var family in new[] { "Bahnschrift SemiBold", "Bahnschrift", "Franklin Gothic Medium", "Corbel" })
        {
            try
            {
                return new Font(family, sizeInPoints, style, GraphicsUnit.Point);
            }
            catch (ArgumentException)
            {
                /* essai suivant */
            }
        }

        return new Font(FontFamily.GenericSansSerif, sizeInPoints, style, GraphicsUnit.Point);
    }

    internal static Font Editorial(float sizeInPoints, FontStyle style = FontStyle.Regular)
    {
        foreach (var family in new[] { "Cambria", "Constantia", "Georgia", "Palatino Linotype" })
        {
            try
            {
                return new Font(family, sizeInPoints, style, GraphicsUnit.Point);
            }
            catch (ArgumentException)
            {
                /* essai suivant */
            }
        }

        return new Font(FontFamily.GenericSerif, sizeInPoints, style, GraphicsUnit.Point);
    }

    internal static Font Mono(float sizeInPoints, FontStyle style = FontStyle.Regular)
    {
        foreach (var family in new[] { "Cascadia Mono", "Cascadia Code", "Consolas" })
        {
            try
            {
                return new Font(family, sizeInPoints, style, GraphicsUnit.Point);
            }
            catch (ArgumentException)
            {
                /* essai suivant */
            }
        }

        return new Font(FontFamily.GenericMonospace, sizeInPoints, style, GraphicsUnit.Point);
    }

    /// <summary>Fond d’en-tête : dégradé sombre + bandes diagonales « signal ».</summary>
    internal static void PaintBroadcastHeader(Graphics g, Rectangle bounds)
    {
        g.SmoothingMode = SmoothingMode.AntiAlias;
        using (var brush = new LinearGradientBrush(
                   bounds,
                   Color.FromArgb(26, 22, 18),
                   Color.FromArgb(8, 10, 22),
                   LinearGradientMode.Vertical))
        {
            g.FillRectangle(brush, bounds);
        }

        using var stripePen = new Pen(Color.FromArgb(35, SignalAmber), 3f);
        for (var x = -bounds.Height; x < bounds.Width + bounds.Height; x += 26)
        {
            g.DrawLine(stripePen, x, bounds.Bottom, x + bounds.Height, bounds.Top);
        }

        using (var veil = new SolidBrush(Color.FromArgb(140, Void)))
        {
            g.FillRectangle(veil, bounds);
        }

        using (var foot = new SolidBrush(Color.FromArgb(160, Volt)))
        {
            g.FillRectangle(foot, bounds.Left, bounds.Bottom - 3, bounds.Width, 3);
        }
    }

    /// <summary>Bande verticale « signal » à gauche (diagonales ambrées).</summary>
    internal static void PaintSignalColumn(Graphics g, Rectangle bounds)
    {
        g.SmoothingMode = SmoothingMode.AntiAlias;
        using (var b = new LinearGradientBrush(
                   bounds,
                   Color.FromArgb(28, 24, 20),
                   Color.FromArgb(8, 10, 18),
                   LinearGradientMode.Vertical))
        {
            g.FillRectangle(b, bounds);
        }

        using var pen = new Pen(Color.FromArgb(42, SignalAmber), 2f);
        for (var x = -bounds.Height; x < bounds.Width + bounds.Height; x += 16)
            g.DrawLine(pen, x, bounds.Bottom, x + bounds.Height, bounds.Top);

        using var edge = new Pen(Color.FromArgb(200, Volt), 1f);
        g.DrawLine(edge, bounds.Right - 1, bounds.Top, bounds.Right - 1, bounds.Bottom);
    }

    /// <summary>Texture légère type grain / poussière optique.</summary>
    internal static void PaintOpticalGrain(Graphics g, Rectangle bounds, int seed)
    {
        var rnd = new Random(seed);
        using var b = new SolidBrush(Color.FromArgb(10, 255, 255, 255));
        for (var i = 0; i < 420; i++)
        {
            var x = bounds.Left + rnd.Next(bounds.Width);
            var y = bounds.Top + rnd.Next(bounds.Height);
            g.FillEllipse(b, x, y, 1.2f, 1.2f);
        }
    }

    internal static void PaintHudCorners(Graphics g, Rectangle client, Color color, float inset = 10f, float len = 22f)
    {
        using var pen = new Pen(color, 2f) { LineJoin = LineJoin.Miter };
        g.SmoothingMode = SmoothingMode.AntiAlias;
        var r = Rectangle.Inflate(client, -1, -1);
        var i = inset;
        var L = len;
        g.DrawLine(pen, r.Left + i, r.Top + i, r.Left + i + L, r.Top + i);
        g.DrawLine(pen, r.Left + i, r.Top + i, r.Left + i, r.Top + i + L);
        g.DrawLine(pen, r.Right - i, r.Top + i, r.Right - i - L, r.Top + i);
        g.DrawLine(pen, r.Right - i, r.Top + i, r.Right - i, r.Top + i + L);
        g.DrawLine(pen, r.Left + i, r.Bottom - i, r.Left + i + L, r.Bottom - i);
        g.DrawLine(pen, r.Left + i, r.Bottom - i, r.Left + i, r.Bottom - i - L);
        g.DrawLine(pen, r.Right - i, r.Bottom - i, r.Right - i - L, r.Bottom - i);
        g.DrawLine(pen, r.Right - i, r.Bottom - i, r.Right - i, r.Bottom - i - L);
    }
}
