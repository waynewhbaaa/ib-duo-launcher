using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

internal static class Ink
{
    internal static readonly Color Back = C(0x0c121c), Card = C(0x131e2b), Edge = C(0x263546),
        Soft = C(0x1c2a3a), Hot = C(0x26394d), White = C(0xeff5fb), Muted = C(0xa4b5c8),
        Quiet = C(0x8296ad), Green = C(0x4fe4be), Blue = C(0x93baff), Amber = C(0xffc27b),
        Danger = C(0xff9d99);
#if PEER
    internal static readonly Color Accent = Blue;
#else
    internal static readonly Color Accent = Green;
#endif
    internal static Color C(int hex) => Color.FromArgb(hex >> 16, (hex >> 8) & 255, hex & 255);
    internal static Color Mix(Color a, Color b, int alpha)
    {
        int m = 100 - alpha;
        return Color.FromArgb((a.R * m + b.R * alpha) / 100, (a.G * m + b.G * alpha) / 100,
                              (a.B * m + b.B * alpha) / 100);
    }
    internal static GraphicsPath Round(RectangleF rect, float radius)
    {
        var path = new GraphicsPath();
        float d = Math.Min(Math.Min(rect.Width, rect.Height), radius * 2);
        path.AddArc(rect.X, rect.Y, d, d, 180, 90);
        path.AddArc(rect.Right - d, rect.Y, d, d, 270, 90);
        path.AddArc(rect.Right - d, rect.Bottom - d, d, d, 0, 90);
        path.AddArc(rect.X, rect.Bottom - d, d, d, 90, 90);
        path.CloseFigure();
        return path;
    }
    internal static void Box(Graphics g, RectangleF r, float radius, Color fill, Color stroke)
    {
        using (var path = Round(r, radius))
        using (var brush = new SolidBrush(fill))
        using (var pen = new Pen(stroke))
        {
            g.FillPath(brush, path);
            if (stroke.A != 0) g.DrawPath(pen, path);
        }
    }
}

internal sealed class Board : Panel
{
    internal readonly float Zoom;
    internal Action<Graphics> Painter;
    readonly Dictionary<string, Font> fonts = new Dictionary<string, Font>();
    internal Board(float scale)
    {
        DoubleBuffered = true;
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer, true);
        BackColor = Ink.Back;
        Zoom = scale;
    }
    internal int Px(float v) => (int)Math.Round(v * Zoom);
    internal Rectangle R(float x, float y, float w, float h) => new Rectangle(Px(x), Px(y), Px(w), Px(h));
    internal Font Face(int size, bool bold=false, bool latin=false)
    {
        string key = size.ToString() + (bold ? "b" : "") + (latin ? "e" : "");
        if (!fonts.ContainsKey(key))
            fonts.Add(key, new Font(latin ? "Segoe UI" : "Microsoft YaHei UI", size * Zoom,
                      bold ? FontStyle.Bold : FontStyle.Regular, GraphicsUnit.Pixel));
        return fonts[key];
    }
    internal void TextAt(Graphics g, string value, int x, int y, int w, int h, int fontSize,
                       Color fg, bool bold=false, int align=0, bool latin=false)
    {
        TextRenderer.DrawText(g, value, Face(fontSize, bold, latin), R(x,y,w,h), fg,
            TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding | TextFormatFlags.SingleLine |
            TextFormatFlags.EndEllipsis | TextFormatFlags.VerticalCenter | TextFormatFlags.PreserveGraphicsClipping |
            (align == 1 ? TextFormatFlags.HorizontalCenter : align == 2 ? TextFormatFlags.Right : TextFormatFlags.Left));
    }
    internal void Box(Graphics g, int x, int y, int w, int h, Color bg, Color border, int radius=11)
        => Ink.Box(g, R(x,y,w,h), Zoom*radius, bg, border);

    internal void Line(Graphics g, int x1, int y1, int x2, int y2, Color color, float thickness = 1)
    {
        using (var pen = new Pen(color, Math.Max(1, Zoom * thickness)))
            g.DrawLine(pen, Px(x1), Px(y1), Px(x2), Px(y2));
    }
    internal void Dot(Graphics g, int x, int y, int d, Color c)
    {
        using (var b = new SolidBrush(c)) g.FillEllipse(b, R(x,y,d,d));
    }
    internal void Mark(Graphics g, int x, int y)
    {
        for (int i = 0; i < 2; i++)
        {
            int left = x + i * 14;
            using (var b = new SolidBrush(i == 0 ? Ink.White : Ink.Accent))
                g.FillPolygon(b, new[] {new Point(Px(left + 9), Px(y)), new Point(Px(left + 19), Px(y)),
                    new Point(Px(left + 10), Px(y + 24)), new Point(Px(left), Px(y + 24))});
        }
    }
    protected override void OnPaint(PaintEventArgs e)
    {
        e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
        Painter?.Invoke(e.Graphics);
        base.OnPaint(e);
    }
    protected override void Dispose(bool disposing)
    {
        if (disposing) foreach (var font in fonts.Values) font.Dispose();
        base.Dispose(disposing);
    }
}

internal enum Tone { Soft, Primary, Quiet, Stop, Chosen, Tab, TabOn }
internal sealed class ActionButton : Button
{
    readonly Board board;
    bool hover, down;
    internal Tone Mode;
    internal ActionButton(Board owner, string name, string label, Rectangle bounds, Tone tone, Action callback)
    {
        board = owner;
        Name = name;
        Text = label;
        AccessibleName = label;
        AccessibleRole = AccessibleRole.PushButton;
        Mode = tone;
        Bounds = bounds;
        FlatStyle = FlatStyle.Flat;
        FlatAppearance.BorderSize = 0;
        UseVisualStyleBackColor = false;
        Cursor = Cursors.Hand;
        DoubleBuffered = true;
        BackColor = Ink.Back;
        Click += (s,e) => callback();
        owner.Controls.Add(this);
    }
    internal void UpdateButton(string label, Tone tone)
    {
        if (Text == label && tone == Mode) return;
        Mode = tone;
        AccessibleName = Text = label;
        Invalidate();
    }
    protected override void OnMouseEnter(EventArgs e){ hover = true; Invalidate(); base.OnMouseEnter(e); }
    protected override void OnMouseLeave(EventArgs e){ hover = down = false; Invalidate(); base.OnMouseLeave(e); }
    protected override void OnMouseDown(MouseEventArgs e){ down = true; Invalidate(); base.OnMouseDown(e); }
    protected override void OnMouseUp(MouseEventArgs e){ down = false; Invalidate(); base.OnMouseUp(e); }
    protected override void OnGotFocus(EventArgs e){ base.OnGotFocus(e); Invalidate(); }
    protected override void OnLostFocus(EventArgs e){ base.OnLostFocus(e); Invalidate(); }
    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        bool tab = Mode == Tone.Tab || Mode == Tone.TabOn;
        g.Clear(tab || Mode == Tone.Quiet ? Ink.Back : Ink.Card);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        Color fill = Ink.Soft, color = Ink.White, edge = Ink.Edge;
        if (Mode == Tone.Primary) { fill = Ink.Accent; color = Ink.Back; edge = fill; }
        if (Mode == Tone.Quiet || tab) { fill = edge = Ink.Back; color = Ink.Muted; }
        if (Mode == Tone.Chosen || Mode == Tone.Stop)
        {
            color = Mode == Tone.Stop ? Ink.Danger : Ink.Accent;
            fill = Ink.Mix(Ink.Card, color, 10);
            edge = Ink.Mix(Ink.Card, color, Mode == Tone.Stop ? 28 : 65);
        }
        if (Mode == Tone.TabOn) color = Ink.White;
        if (!Enabled) { fill = Ink.Mix(Ink.Card, Ink.Soft, 45); edge = Ink.Edge; color = Ink.Quiet; }
        else if (hover || down)
        {
            fill = Ink.Mix(fill, down ? Ink.Back : Ink.White, down ? 12 : 7);
            if (tab || Mode == Tone.Quiet) color = Ink.White;
        }
        if (Focused && ShowFocusCues) edge = Ink.White;
        Ink.Box(g, new RectangleF(1,1,Width-2,Height-2), board.Zoom*7, fill, edge);
        TextRenderer.DrawText(g, Text, board.Face(tab ? 15 : 14, Mode != Tone.Tab && Mode != Tone.Quiet),
            ClientRectangle, color, TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding |
            TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine);
        if (Mode == Tone.TabOn)
        {
            using (var b = new SolidBrush(Ink.Accent))
                g.FillRectangle(b, Width / 2 - board.Px(14), Height - board.Px(3), board.Px(28), board.Px(3));
        }
    }
}
