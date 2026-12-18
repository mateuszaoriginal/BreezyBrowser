namespace WindBrowser;

/// <summary>Nakłada motyw na okna dialogowe i menu.</summary>
internal static class Skin
{
    public static void Apply(Form form, Theme theme)
    {
        form.BackColor = theme.PageBack;
        form.ForeColor = theme.Text;
        foreach (Control c in form.Controls) Style(c, theme);
        form.HandleCreated += (_, _) => Dwm.ApplyTitle(form, theme);
        if (form.IsHandleCreated) Dwm.ApplyTitle(form, theme);
    }

    private static void Style(Control c, Theme t)
    {
        switch (c)
        {
            case TextBox tb:
                tb.BackColor = t.Pill;
                tb.ForeColor = t.Text;
                tb.BorderStyle = BorderStyle.FixedSingle;
                break;

            case ComboBox cb:
                cb.BackColor = t.Pill;
                cb.ForeColor = t.Text;
                cb.FlatStyle = FlatStyle.Flat;
                break;

            case Button b:
                b.UseVisualStyleBackColor = false;
                b.FlatStyle = FlatStyle.Flat;
                b.BackColor = t.Menu;
                b.ForeColor = t.Text;
                b.FlatAppearance.BorderColor = t.PillBorder;
                b.FlatAppearance.MouseOverBackColor = t.MenuHover;
                b.Cursor = Cursors.Hand;
                break;

            case ListView lv:
                StyleList(lv, t);
                break;

            default:
                c.BackColor = c is Panel or GroupBox ? t.PageBack : c.BackColor;
                c.ForeColor = t.Text;
                break;
        }

        foreach (Control child in c.Controls) Style(child, t);
    }

    private static void StyleList(ListView lv, Theme t)
    {
        lv.BackColor = t.Pill;
        lv.ForeColor = t.Text;
        lv.BorderStyle = BorderStyle.None;
        lv.OwnerDraw = true;

        lv.DrawColumnHeader += (_, e) =>
        {
            using var bg = new SolidBrush(t.Menu);
            e.Graphics.FillRectangle(bg, e.Bounds);
            using var line = new Pen(t.Separator);
            e.Graphics.DrawLine(line, e.Bounds.Left, e.Bounds.Bottom - 1, e.Bounds.Right, e.Bounds.Bottom - 1);
            TextRenderer.DrawText(e.Graphics, e.Header?.Text ?? "", lv.Font,
                new Rectangle(e.Bounds.X + 8, e.Bounds.Y, e.Bounds.Width - 12, e.Bounds.Height),
                t.TextDim, TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
        };
        lv.DrawItem += (_, e) => e.DrawDefault = true;
        lv.DrawSubItem += (_, e) => e.DrawDefault = true;
    }
}

internal sealed class ThemedColors : ProfessionalColorTable
{
    private readonly Theme _t;

    public ThemedColors(Theme t)
    {
        _t = t;
        UseSystemColors = false;
    }

    public override Color ToolStripDropDownBackground => _t.Menu;
    public override Color ImageMarginGradientBegin => _t.Menu;
    public override Color ImageMarginGradientMiddle => _t.Menu;
    public override Color ImageMarginGradientEnd => _t.Menu;
    public override Color MenuBorder => _t.Separator;
    public override Color MenuItemBorder => _t.MenuHover;
    public override Color MenuItemSelected => _t.MenuHover;
    public override Color MenuItemSelectedGradientBegin => _t.MenuHover;
    public override Color MenuItemSelectedGradientEnd => _t.MenuHover;
    public override Color MenuItemPressedGradientBegin => _t.MenuHover;
    public override Color MenuItemPressedGradientMiddle => _t.MenuHover;
    public override Color MenuItemPressedGradientEnd => _t.MenuHover;
    public override Color SeparatorDark => _t.Separator;
    public override Color SeparatorLight => _t.Separator;
}

internal sealed class ThemedRenderer : ToolStripProfessionalRenderer
{
    private readonly Theme _t;

    public ThemedRenderer(Theme t) : base(new ThemedColors(t))
    {
        _t = t;
        RoundedEdges = false;
    }

    private static float Scale(Control? c) => (c?.DeviceDpi ?? 96) / 96f;

    protected override void OnRenderToolStripBackground(ToolStripRenderEventArgs e)
    {
        using var b = new SolidBrush(_t.Menu);
        e.Graphics.FillRectangle(b, e.AffectedBounds);
    }

    protected override void OnRenderImageMargin(ToolStripRenderEventArgs e)
    {
        // bez osobnego pasa na ikony – tło menu jest jednolite
    }

    /// <summary>
    /// Zaokrąglona ramka menu. Na Windows 11 rysuje ją system (razem z cieniem), więc tu nic nie dodajemy;
    /// na starszym Windows kształt okna wycina MenuStyle (Region), a ramkę rysujemy sami.
    /// </summary>
    protected override void OnRenderToolStripBorder(ToolStripRenderEventArgs e)
    {
        if (Dwm.Win11) return;
        var g = e.Graphics;
        Gfx.Smooth(g);
        var r = new RectangleF(0.5f, 0.5f, e.ToolStrip.Width - 1.5f, e.ToolStrip.Height - 1.5f);
        using var path = Gfx.Round(r, 10f * Scale(e.ToolStrip));
        using var pen = new Pen(_t.Separator, 1f);
        g.DrawPath(pen, path);
    }

    protected override void OnRenderMenuItemBackground(ToolStripItemRenderEventArgs e)
    {
        if (!e.Item.Enabled) return;
        var amount = MenuHighlight.Amount(e.Item); // płynne podświetlenie: 0 → 1 w ok. 120 ms
        if (amount < 0.02f) return;
        var g = e.Graphics;
        Gfx.Smooth(g);
        var sc = Scale(e.ToolStrip);
        var r = new RectangleF(4f * sc, 1f * sc, e.Item.Width - 8f * sc, e.Item.Height - 2f * sc);
        using var path = Gfx.Round(r, 7f * sc);
        using var b = new SolidBrush(AnimClock.Fade(_t.MenuHover, amount));
        g.FillPath(b, path);
        if (amount > 0.05f)
        {
            // cienka turkusowo-biała obwódka, jak na pozostałych elementach Breezy
            using var pen = new Pen(AnimClock.Fade(Color.FromArgb(120, _t.HoverBorder), amount), 1f);
            g.DrawPath(pen, path);
        }
    }

    protected override void OnRenderSeparator(ToolStripSeparatorRenderEventArgs e)
    {
        var sc = Scale(e.ToolStrip);
        var y = e.Item.Height / 2;
        using var pen = new Pen(_t.Separator, 1f);
        e.Graphics.DrawLine(pen, 12f * sc, y, e.Item.Width - 12f * sc, y);
    }

    protected override void OnRenderItemText(ToolStripItemTextRenderEventArgs e)
    {
        e.TextColor = e.Item.Enabled ? _t.Text : _t.TextDim;
        base.OnRenderItemText(e);
    }

    protected override void OnRenderArrow(ToolStripArrowRenderEventArgs e)
    {
        e.ArrowColor = _t.TextDim;
        base.OnRenderArrow(e);
    }
}

/// <summary>Małe okienko z jednym polem tekstowym (nazwa profilu, nazwa zakładki).</summary>
internal static class Prompt
{
    public static string? Show(IWin32Window owner, Theme theme, string title, string label, string initial = "")
    {
        using var form = new Form
        {
            Text = title,
            FormBorderStyle = FormBorderStyle.FixedDialog,
            StartPosition = FormStartPosition.CenterParent,
            MaximizeBox = false,
            MinimizeBox = false,
            ShowInTaskbar = false,
            AutoScaleDimensions = new SizeF(96F, 96F),
            AutoScaleMode = AutoScaleMode.Dpi,
            Font = new Font("Segoe UI", 9.5f),
            ClientSize = new Size(400, 140),
        };

        var lbl = new Label { Text = label, Location = new Point(20, 18), AutoSize = true };
        var box = new TextBox { Text = initial, Location = new Point(20, 46), Width = 360 };
        var ok = new Button { Text = "OK", DialogResult = DialogResult.OK, Location = new Point(206, 92), Size = new Size(84, 32) };
        var cancel = new Button { Text = "Anuluj", DialogResult = DialogResult.Cancel, Location = new Point(296, 92), Size = new Size(84, 32) };
        form.Controls.AddRange(new Control[] { lbl, box, ok, cancel });
        form.AcceptButton = ok;
        form.CancelButton = cancel;
        Skin.Apply(form, theme);

        form.Shown += (_, _) =>
        {
            box.Focus();
            box.SelectAll();
        };

        return form.ShowDialog(owner) == DialogResult.OK && box.Text.Trim().Length > 0
            ? box.Text.Trim()
            : null;
    }
}
