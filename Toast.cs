using System.Drawing.Drawing2D;

namespace WindBrowser;

/// <summary>
/// Mały komunikat na dole okna (zamiast okien z wyjątkami): przyjazny tekst, opcjonalny przycisk akcji,
/// znika sam po kilku sekundach.
/// </summary>
internal sealed class ToastControl : ChromeControl, IAnimated
{
    private readonly System.Windows.Forms.Timer _hide = new() { Interval = 9000 };
    private string _text = "", _action = "";
    private Action? _onAction;
    private RectangleF _actionRect, _closeRect;
    private bool _hoverAction, _hoverClose, _leaving;
    private float _t = 1f; // 0 = schowany pod dolną krawędzią, 1 = na miejscu

    public ToastControl()
    {
        Visible = false;
        _hide.Tick += (_, _) => HideToast();
    }

    public void ShowToast(string text, string action = "", Action? onAction = null)
    {
        _text = text;
        _action = action;
        _onAction = onAction;

        var s = Sc;
        var textW = TextRenderer.MeasureText(text, UiFonts.Ui).Width;
        var actionW = action.Length > 0 ? TextRenderer.MeasureText(action, UiFonts.UiBold).Width + 28 * s : 0;
        var width = (int)Math.Min(Math.Max(360 * s, 40 * s + textW + actionW + 40 * s), (Parent?.ClientSize.Width ?? 900) - 40 * s);
        Size = new Size(width, (int)(50 * s));
        BackColor = Theme.Menu;
        Backdrop = Theme.Menu;
        Position();
        try
        {
            using var path = Gfx.Round(new RectangleF(0, 0, Width, Height), Height / 2f);
            Region = new Region(path);
        }
        catch
        {
            // prostokątny też może być
        }
        _leaving = false;
        if (!AnimClock.Enabled) _t = 1f;
        else
        {
            if (!Visible) _t = 0f;
            AnimClock.Request(this);
        }
        Position();
        Visible = true;
        BringToFront();
        _hide.Stop();
        _hide.Start();
        Invalidate();
    }

    public void Position()
    {
        if (Parent == null) return;
        Left = (Parent.ClientSize.Width - Width) / 2;
        var rest = Parent.ClientSize.Height - Height - (int)(28 * Sc);
        Top = rest + (int)((1f - AnimClock.EaseOut(_t)) * (Height + 30 * Sc));
    }

    /// <summary>Komunikat wjeżdża od dołu i tak samo znika.</summary>
    public bool Step(float dt)
    {
        if (IsDisposed || !Visible) return false;
        _t = Math.Clamp(_t + (_leaving ? -dt / 0.24f : dt / 0.36f), 0f, 1f);
        Position();
        if (!_leaving) return _t < 1f;
        if (_t > 0f) return true;
        Visible = false;
        return false;
    }

    public void HideToast()
    {
        _hide.Stop();
        if (!Visible) return;
        if (AnimClock.Enabled)
        {
            _leaving = true;
            AnimClock.Request(this);
        }
        else Visible = false;
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            AnimClock.Cancel(this);
            _hide.Dispose();
        }
        base.Dispose(disposing);
    }

    protected override void PaintChrome(PaintEventArgs e)
    {
        var g = e.Graphics;
        Begin(g);
        var s = Sc;
        using (var border = new Pen(Color.FromArgb(170, Theme.Separator), 1.5f))
        using (var path = Gfx.Round(new RectangleF(0.75f, 0.75f, Width - 1.5f, Height - 1.5f), Height / 2f))
            g.DrawPath(border, path);

        _closeRect = new RectangleF(Width - 40f * s, (Height - 28f * s) / 2f, 28f * s, 28f * s);
        var right = _closeRect.X - 6f * s;

        if (_action.Length > 0)
        {
            var w = TextRenderer.MeasureText(_action, UiFonts.UiBold).Width + 24f * s;
            _actionRect = new RectangleF(right - w, (Height - 32f * s) / 2f, w, 32f * s);
            using var path = Gfx.Round(_actionRect, 16f * s);
            using var fill = new SolidBrush(_hoverAction ? Theme.ChipHover : Theme.Chip);
            g.FillPath(fill, path);
            using var tb = new SolidBrush(Theme.Accent);
            g.DrawString(_action, UiFonts.UiBold, tb, _actionRect, Gfx.CenterFmt);
            right = _actionRect.X - 8f * s;
        }
        else
        {
            _actionRect = RectangleF.Empty;
        }

        using var text = new SolidBrush(Theme.Text);
        g.DrawString(_text, UiFonts.Ui, text, new RectangleF(22f * s, 0, right - 22f * s, Height), Gfx.LeftFmt);

        if (_hoverClose)
        {
            using var hover = new SolidBrush(Theme.ButtonHover);
            g.FillEllipse(hover, _closeRect);
        }
        Icons.Draw(g, IconKind.Close, RectangleF.Inflate(_closeRect, -8f * s, -8f * s), Theme.TextDim);
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        var a = !_actionRect.IsEmpty && _actionRect.Contains(e.Location);
        var c = _closeRect.Contains(e.Location);
        if (a != _hoverAction || c != _hoverClose)
        {
            _hoverAction = a;
            _hoverClose = c;
            Cursor = a || c ? Cursors.Hand : Cursors.Default;
            Invalidate();
        }
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        base.OnMouseLeave(e);
        _hoverAction = _hoverClose = false;
        Invalidate();
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        if (_closeRect.Contains(e.Location)) HideToast();
        else if (!_actionRect.IsEmpty && _actionRect.Contains(e.Location))
        {
            var action = _onAction;
            HideToast();
            action?.Invoke();
        }
    }
}
