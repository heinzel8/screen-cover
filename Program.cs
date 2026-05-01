using System;
using System.Drawing;
using System.IO;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Windows.Forms;

class OverlayForm : Form
{
    bool dragging, dragMoved;
    Point dragCursor, dragForm;
    readonly Panel grip = new Panel();
    bool seeThrough;
    bool hoverMode;
    bool hovering;
    System.Windows.Forms.Timer? hoverTimer;
    double coverOpacity = 1.0;
    bool flashing;
    NotifyIcon tray = null!;
    ContextMenuStrip menu = null!;
    ToolStripMenuItem hoverItem = null!;

    static readonly Color TransKey = Color.FromArgb(1, 2, 3);

    protected override bool ShowWithoutActivation => true;

    protected override CreateParams CreateParams
    {
        get
        {
            var cp = base.CreateParams;
            cp.ExStyle |= 0x08000000; // WS_EX_NOACTIVATE
            return cp;
        }
    }

    static readonly string StateFile = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "cover", "state.json");

    record AppState(int X, int Y, int Width, int Height, bool SeeThrough, double Opacity, bool HoverMode);

    public OverlayForm()
    {
        FormBorderStyle = FormBorderStyle.None;
        BackColor = Color.Black;
        TopMost = true;
        ShowInTaskbar = false;
        StartPosition = FormStartPosition.Manual;

        var state = LoadState();
        Bounds = new Rectangle(state.X, state.Y, state.Width, state.Height);
        coverOpacity = state.Opacity;
        Opacity = state.Opacity;
        hoverMode = state.HoverMode;

        grip.Size = new Size(8, 8);
        grip.BackColor = Color.Black;
        grip.Cursor = Cursors.SizeNWSE;
        grip.Paint += OnGripPaint;
        Controls.Add(grip);

        MouseDown += OnMouseDown;
        MouseMove += DoDrag;
        MouseUp += EndDrag;
        MouseEnter += OnHoverEnter;

        grip.MouseDown += StartResize;
        grip.MouseMove += DoResize;
        grip.MouseUp += EndResize;
        grip.MouseEnter += OnHoverEnter;

        Resize += (_, __) =>
        {
            grip.Location = new Point(ClientSize.Width - grip.Width, ClientSize.Height - grip.Height);
            Invalidate();
        };
        grip.Location = new Point(ClientSize.Width - grip.Width, ClientSize.Height - grip.Height);

        Text = "Cover";
        KeyPreview = true;
        KeyDown += (_, e) => { if (e.KeyCode == Keys.Escape) Close(); };
        FormClosing += (_, __) => { SaveState(); hoverTimer?.Dispose(); tray.Dispose(); };

        menu = new ContextMenuStrip();
        hoverItem = new ToolStripMenuItem("Look through on hover") { CheckOnClick = true, Checked = hoverMode };
        hoverItem.CheckedChanged += OnHoverModeChanged;
        menu.Items.Add(hoverItem);
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add("Close", null, (_, __) => Close());

        ContextMenuStrip = menu;

        tray = new NotifyIcon
        {
            Icon = MakeIcon(),
            Text = "Cover — click to locate",
            Visible = true,
            ContextMenuStrip = menu
        };
        tray.MouseClick += (_, e) => { if (e.Button == MouseButtons.Left) Flash(); };

        Application.AddMessageFilter(new MouseWheelFilter(this));

        if (state.SeeThrough) ApplySeeThrough(true);
    }

    void OnHoverModeChanged(object? s, EventArgs e)
    {
        hoverMode = hoverItem.Checked;
        if (!hoverMode)
        {
            StopHoverTracking();
            if (hovering) { hovering = false; UpdateVisual(); }
        }
        else if (Bounds.Contains(Cursor.Position))
        {
            hovering = true;
            UpdateVisual();
            StartHoverTracking();
        }
        SaveState();
    }

    void OnHoverEnter(object? s, EventArgs e)
    {
        if (!hoverMode || hovering) return;
        hovering = true;
        UpdateVisual();
        StartHoverTracking();
    }

    void StartHoverTracking()
    {
        StopHoverTracking();
        hoverTimer = new System.Windows.Forms.Timer { Interval = 50 };
        hoverTimer.Tick += (_, __) =>
        {
            if (Bounds.Contains(Cursor.Position)) return;
            StopHoverTracking();
            hovering = false;
            UpdateVisual();
        };
        hoverTimer.Start();
    }

    void StopHoverTracking()
    {
        hoverTimer?.Stop();
        hoverTimer?.Dispose();
        hoverTimer = null;
    }

    internal void AdjustOpacity(int delta)
    {
        if (!Bounds.Contains(Cursor.Position)) return;
        if (seeThrough || hovering) return;
        coverOpacity = Math.Clamp(coverOpacity + (delta > 0 ? 0.05 : -0.05), 0.20, 1.0);
        Opacity = coverOpacity;
        SaveState();
    }

    void ApplySeeThrough(bool on)
    {
        seeThrough = on;
        UpdateVisual();
    }

    void UpdateVisual()
    {
        bool show = seeThrough || hovering;
        if (show)
        {
            TransparencyKey = TransKey;
            BackColor = TransKey;
            grip.BackColor = TransKey;
            Opacity = 0.2;
        }
        else
        {
            TransparencyKey = Color.Empty;
            BackColor = Color.Black;
            grip.BackColor = Color.Black;
            Opacity = coverOpacity;
        }
        grip.Invalidate();
        Invalidate();
    }

    void ToggleSeeThrough()
    {
        ApplySeeThrough(!seeThrough);
        SaveState();
    }

    [DllImport("user32.dll")] static extern bool SetForegroundWindow(IntPtr hWnd);

    protected override void WndProc(ref Message m)
    {
        const int WM_ACTIVATE = 0x0006;
        const int WA_ACTIVE = 1, WA_CLICKACTIVE = 2;
        if (m.Msg == WM_ACTIVATE)
        {
            int act = (int)(m.WParam.ToInt64() & 0xFFFF);
            if (act == WA_ACTIVE || act == WA_CLICKACTIVE)
            {
                IntPtr prev = m.LParam;
                if (prev != IntPtr.Zero)
                    BeginInvoke(() => SetForegroundWindow(prev));
            }
        }
        base.WndProc(ref m);
    }

    static Icon MakeIcon()
    {
        var bmp = new Bitmap(16, 16);
        using var g = Graphics.FromImage(bmp);
        g.FillRectangle(Brushes.Black, 0, 0, 16, 16);
        g.DrawRectangle(Pens.White, 0, 0, 15, 15);
        return Icon.FromHandle(bmp.GetHicon());
    }

    void Flash()
    {
        if (flashing) return;
        flashing = true;
        double baseOpacity = (seeThrough || hovering) ? 0.2 : coverOpacity;
        int step = 0;
        var t = new System.Windows.Forms.Timer { Interval = 150 };
        t.Tick += (_, __) =>
        {
            if (step >= 6) { t.Stop(); t.Dispose(); Opacity = baseOpacity; flashing = false; return; }
            Opacity = step % 2 == 0 ? 1.0 : 0.05;
            step++;
        };
        t.Start();
    }

    void OnGripPaint(object? s, PaintEventArgs e)
    {
        bool show = seeThrough || hovering;
        var c = show ? Color.White : Color.FromArgb(70, 70, 70);
        using var pen = new Pen(c, 1);
        e.Graphics.DrawRectangle(pen, 0, 0, grip.Width - 1, grip.Height - 1);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        if (seeThrough || hovering)
        {
            using var pen = new Pen(Color.White, 1);
            e.Graphics.DrawRectangle(pen, 0, 0, ClientSize.Width - 1, ClientSize.Height - 1);
        }
    }

    void OnMouseDown(object? s, MouseEventArgs e)
    {
        if (e.Button != MouseButtons.Left) return;
        dragging = true;
        dragMoved = false;
        dragCursor = Cursor.Position;
        dragForm = Location;
    }

    void DoDrag(object? s, MouseEventArgs e)
    {
        if (!dragging) return;
        var diff = new Size(Cursor.Position.X - dragCursor.X, Cursor.Position.Y - dragCursor.Y);
        if (diff.Width != 0 || diff.Height != 0) dragMoved = true;
        Location = new Point(dragForm.X + diff.Width, dragForm.Y + diff.Height);
    }

    void EndDrag(object? s, MouseEventArgs e)
    {
        if (!dragging) return;
        dragging = false;
        if (!dragMoved && !hoverMode) ToggleSeeThrough();
        else if (!dragMoved) { /* click in hover mode — ignore toggle */ }
        else SaveState();
    }

    bool resizing;
    Point resizeCursor;
    Size resizeForm;

    void StartResize(object? s, MouseEventArgs e)
    {
        if (e.Button != MouseButtons.Left) return;
        resizing = true;
        resizeCursor = Cursor.Position;
        resizeForm = Size;
    }

    void DoResize(object? s, MouseEventArgs e)
    {
        if (!resizing) return;
        int dw = Cursor.Position.X - resizeCursor.X;
        int dh = Cursor.Position.Y - resizeCursor.Y;
        Size = new Size(
            Math.Max(50, resizeForm.Width + dw),
            Math.Max(25, resizeForm.Height + dh)
        );
    }

    void EndResize(object? s, MouseEventArgs e)
    {
        if (!resizing) return;
        resizing = false;
        SaveState();
    }

    void SaveState()
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(StateFile)!);
            var state = new AppState(Location.X, Location.Y, Size.Width, Size.Height, seeThrough, coverOpacity, hoverMode);
            File.WriteAllText(StateFile, JsonSerializer.Serialize(state));
        }
        catch { }
    }

    static AppState LoadState()
    {
        try
        {
            if (File.Exists(StateFile))
            {
                var s = JsonSerializer.Deserialize<AppState>(File.ReadAllText(StateFile));
                if (s != null)
                    return s with { Opacity = s.Opacity > 0 ? s.Opacity : 1.0 };
            }
        }
        catch { }
        return Default();
    }

    static AppState Default() => new(100, 100, 400, 250, false, 1.0, false);

    [STAThread]
    static void Main()
    {
        Application.EnableVisualStyles();
        Application.Run(new OverlayForm());
    }
}

class MouseWheelFilter(OverlayForm form) : IMessageFilter
{
    const int WM_MOUSEWHEEL = 0x020A;

    public bool PreFilterMessage(ref Message m)
    {
        if (m.Msg == WM_MOUSEWHEEL)
        {
            int delta = (short)((m.WParam.ToInt64() >> 16) & 0xFFFF);
            form.AdjustOpacity(delta);
        }
        return false;
    }
}
