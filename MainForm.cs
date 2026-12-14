using System.ComponentModel;
using System.Diagnostics;
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;
using System.Text;

namespace FenetresTransparentes;

internal sealed class MainForm : Form
{
    private static readonly Color Bg = Color.FromArgb(42, 8, 13, 27);
    private static readonly Color CardColor = Color.FromArgb(78, 12, 28, 48);
    private static readonly Color Cyan = Color.FromArgb(72, 230, 246);
    private static readonly Color Violet = Color.FromArgb(165, 112, 255);
    private static readonly Color Pale = Color.FromArgb(242, 248, 255);
    private static readonly Color Muted = Color.FromArgb(150, 174, 196);
    private readonly System.Windows.Forms.Timer _backgroundPulse = new() { Interval = 40 };
    private double _phase;
    private readonly FlowLayoutPanel _list = new()
    {
        AutoScroll = true, BackColor = Bg, Dock = DockStyle.Fill,
        FlowDirection = FlowDirection.TopDown, Padding = new Padding(4, 8, 12, 8), WrapContents = false
    };
    private readonly TextBox _search = new()
    {
        PlaceholderText = "Rechercher une fenêtre...", Width = 260,
        BackColor = CardColor, ForeColor = Pale, BorderStyle = BorderStyle.None
    };
    private readonly Label _status = new()
    {
        AutoSize = false, Dock = DockStyle.Fill, ForeColor = Muted,
        TextAlign = ContentAlignment.MiddleLeft, Padding = new Padding(8, 0, 8, 0)
    };
    private readonly Label _count = new() { AutoSize = true, ForeColor = Muted, Padding = new Padding(0, 10, 8, 0) };
    private readonly Button _restoreAll;
    private readonly Dictionary<IntPtr, OriginalState> _original = new();
    private readonly Dictionary<IntPtr, byte> _applied = new();
    private readonly Dictionary<IntPtr, int> _drafts = new();
    private readonly HashSet<IntPtr> _glassApplied = new();
    private List<WindowInfo> _detected = new();

    public MainForm()
    {
        Text = "NEXUS | Contrôle des fenêtres";
        Size = new Size(1120, 760);
        MinimumSize = new Size(900, 620);
        StartPosition = FormStartPosition.CenterScreen;
        FormBorderStyle = FormBorderStyle.Sizable;
        DoubleBuffered = true;
        BackColor = Bg;
        ForeColor = Pale;
        Font = new Font("Segoe UI", 9);
        EnableAcrylicBackdrop();
        _backgroundPulse.Tick += (_, _) =>
        {
            _phase += 0.018;
            Invalidate();
        };
        _backgroundPulse.Start();

        var root = new TableLayoutPanel { Dock = DockStyle.Fill, BackColor = Bg, Padding = new Padding(18, 14, 18, 10), ColumnCount = 1, RowCount = 4 };
        root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        root.RowStyles.Add(new RowStyle(SizeType.Absolute, 112));
        root.RowStyles.Add(new RowStyle(SizeType.Absolute, 62));
        root.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        root.RowStyles.Add(new RowStyle(SizeType.Absolute, 34));
        root.Controls.Add(CreateHeader(), 0, 0);

        var toolbar = new FlowLayoutPanel { Dock = DockStyle.Fill, BackColor = Bg, Padding = new Padding(0, 10, 0, 0), WrapContents = false };
        toolbar.Controls.Add(new Label { Text = "FENÊTRES DÉTECTÉES", AutoSize = true, ForeColor = Cyan, Font = new Font("Segoe UI", 9, FontStyle.Bold), Padding = new Padding(0, 10, 4, 0) });
        toolbar.Controls.Add(_count);
        toolbar.Controls.Add(_search);
        var refresh = Button("ACTUALISER", Cyan, Bg, 112);
        _restoreAll = Button("TOUT RESTAURER", Color.FromArgb(255, 180, 90), Bg, 142);
        refresh.Click += (_, _) => RefreshWindows();
        _restoreAll.Click += (_, _) => RestoreAll();
        toolbar.Controls.Add(refresh);
        toolbar.Controls.Add(_restoreAll);
        _search.TextChanged += (_, _) => RenderCards();
        _list.SizeChanged += (_, _) => ResizeCards();
        root.Controls.Add(toolbar, 0, 1);
        root.Controls.Add(_list, 0, 2);
        root.Controls.Add(_status, 0, 3);
        Controls.Add(root);
        RefreshWindows();
    }

    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        _backgroundPulse.Stop();
        var errors = RestoreWindows(_original.Keys.ToArray());
        if (errors.Count > 0)
        {
            MessageBox.Show(this, "Certaines fenêtres n'ont pas pu être restaurées.\n\n" + string.Join("\n", errors),
                "Restauration incomplète", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            e.Cancel = true;
        }
        base.OnFormClosing(e);
    }

    protected override void OnPaintBackground(PaintEventArgs e)
    {
        using var brush = new SolidBrush(Bg);
        e.Graphics.FillRectangle(brush, ClientRectangle);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
        var pulse = (float)((Math.Sin(_phase) + 1) * 0.5);
        var center = new PointF(ClientSize.Width - 170, 145);
        using var glow = new SolidBrush(Color.FromArgb((int)(28 + pulse * 22), Violet));
        e.Graphics.FillEllipse(glow, center.X - 90, center.Y - 90, 180, 180);
        center = new PointF(110, ClientSize.Height - 70);
        using var cyanGlow = new SolidBrush(Color.FromArgb((int)(18 + pulse * 18), Cyan));
        e.Graphics.FillEllipse(cyanGlow, center.X - 120, center.Y - 120, 240, 240);
    }

    private void EnableAcrylicBackdrop()
    {
        var margin = new Margins { Left = -1, Top = -1, Right = -1, Bottom = -1 };
        DwmExtendFrameIntoClientArea(Handle, ref margin);
        int backdropType = 4;
        DwmSetWindowAttribute(Handle, 38, ref backdropType, sizeof(int));
    }

    private Panel CreateHeader()
    {
        var panel = new Panel { Dock = DockStyle.Fill, BackColor = CardColor };
        panel.Paint += (_, e) =>
        {
            using var brush = new LinearGradientBrush(panel.ClientRectangle,
                Color.FromArgb(118, 26, 48, 92),
                Color.FromArgb(118, 28, 25, 64),
                LinearGradientMode.Horizontal);
            e.Graphics.FillRectangle(brush, panel.ClientRectangle);
            using var cyanGlow = new LinearGradientBrush(panel.ClientRectangle,
                Color.FromArgb(220, Cyan), Color.FromArgb(220, Violet),
                LinearGradientMode.Horizontal);
            using var border = new Pen(Color.FromArgb(105, Cyan));
            e.Graphics.DrawRectangle(border, 0, 0, panel.Width - 1, panel.Height - 1);
            using var glow = new Pen(cyanGlow, 3);
            e.Graphics.DrawLine(glow, 0, 0, 0, panel.Height);
        };
        panel.Controls.Add(new Label { Text = "NEXUS", AutoSize = true, BackColor = Color.Transparent, ForeColor = Pale, Font = new Font("Segoe UI", 25, FontStyle.Bold), Location = new Point(24, 14) });
        panel.Controls.Add(new Label { Text = "CONTRÔLE DE TRANSPARENCE DES FENÊTRES", AutoSize = true, BackColor = Color.Transparent, ForeColor = Cyan, Font = new Font("Segoe UI", 9, FontStyle.Bold), Location = new Point(27, 68) });
        var online = new Label { Text = "SYSTEM ONLINE  //  WINDOWS CONTROL", AutoSize = true, BackColor = Color.Transparent, ForeColor = Muted, Font = new Font("Consolas", 9) };
        panel.Controls.Add(online);
        panel.Resize += (_, _) => online.Location = new Point(panel.ClientSize.Width - online.Width - 22, 42);
        return panel;
    }

    private static Button Button(string text, Color color, Color background, int width)
    {
        var button = new Button
        {
            Text = text, Width = width, Height = 34, AutoSize = false,
            BackColor = background, ForeColor = color, FlatStyle = FlatStyle.Flat,
            UseVisualStyleBackColor = false, Font = new Font("Segoe UI", 8, FontStyle.Bold),
            Cursor = Cursors.Hand, Margin = new Padding(7, 0, 0, 0)
        };
        button.FlatAppearance.BorderColor = Color.FromArgb(70, color);
        button.FlatAppearance.MouseOverBackColor = Color.FromArgb(35, color);
        return button;
    }

    private void RefreshWindows()
    {
        _detected = EnumerateWindows().ToList();
        var alive = _detected.Select(w => w.Handle).ToHashSet();
        foreach (var handle in _drafts.Keys.Where(h => !alive.Contains(h)).ToArray()) _drafts.Remove(handle);
        _count.Text = $"// {_detected.Count:00}";
        _status.Text = $"SYSTÈME PRÊT  •  {_detected.Count} fenêtre(s) visible(s) détectée(s)";
        RenderCards();
    }

    private void RenderCards()
    {
        _list.SuspendLayout();
        _list.Controls.Clear();
        var query = _search.Text.Trim();
        foreach (var window in _detected.Where(w => query.Length == 0 ||
            w.Title.Contains(query, StringComparison.CurrentCultureIgnoreCase) ||
            w.Process.Contains(query, StringComparison.CurrentCultureIgnoreCase)))
            _list.Controls.Add(CreateCard(window, CardWidth()));
        _list.ResumeLayout();
        _restoreAll.Enabled = _original.Count > 0;
        if (_detected.Count == 0) _status.Text = "Aucune fenêtre détectée. Cliquez sur ACTUALISER pour réessayer.";
    }

    private int CardWidth() => Math.Max(620, _list.ClientSize.Width - SystemInformation.VerticalScrollBarWidth - 34);

    private void ResizeCards()
    {
        foreach (Control card in _list.Controls) card.Width = CardWidth();
    }

    private Panel CreateCard(WindowInfo window, int width)
    {
        var card = new Panel { Width = width, Height = 138, Margin = new Padding(0, 0, 0, 12), BackColor = CardColor, Padding = new Padding(12) };
        card.Paint += (_, e) =>
        {
            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            using var fill = new LinearGradientBrush(card.ClientRectangle,
                Color.FromArgb(105, 24, 48, 78),
                Color.FromArgb(82, 20, 30, 70),
                LinearGradientMode.Horizontal);
            e.Graphics.FillRectangle(fill, card.ClientRectangle);
            using var edge = new LinearGradientBrush(card.ClientRectangle,
                Color.FromArgb(150, Cyan),
                Color.FromArgb(120, Violet),
                LinearGradientMode.Horizontal);
            using var pen = new Pen(edge, 1.2f);
            e.Graphics.DrawRectangle(pen, 0, 0, card.Width - 1, card.Height - 1);
        };
        var grid = new TableLayoutPanel { Dock = DockStyle.Fill, BackColor = CardColor, Padding = new Padding(8, 4, 8, 4), ColumnCount = 3, RowCount = 2 };
        grid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 65));
        grid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 16));
        grid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 19));
        grid.RowStyles.Add(new RowStyle(SizeType.Absolute, 40));
        grid.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        grid.Controls.Add(new Label { Text = window.Title, Dock = DockStyle.Fill, AutoEllipsis = true, ForeColor = Pale, Font = new Font("Segoe UI", 11, FontStyle.Bold), TextAlign = ContentAlignment.MiddleLeft }, 0, 0);
        grid.Controls.Add(new Label { Text = window.Process.ToUpperInvariant(), Dock = DockStyle.Fill, AutoEllipsis = true, ForeColor = Muted, Font = new Font("Consolas", 9), TextAlign = ContentAlignment.MiddleRight }, 2, 0);

        var current = ReadOpacity(window.Handle);
        var initial = _drafts.TryGetValue(window.Handle, out var draft) ? draft : current ?? 100;
        var slider = new TrackBar { Dock = DockStyle.Fill, BackColor = CardColor, Minimum = 10, Maximum = 100, TickFrequency = 10, Value = Math.Clamp(initial, 10, 100), Enabled = current.HasValue, AutoSize = false, Height = 42, Margin = new Padding(0, 4, 8, 0) };
        var percent = new Label { Dock = DockStyle.Fill, Text = $"{slider.Value}%", ForeColor = Cyan, Font = new Font("Consolas", 15, FontStyle.Bold), TextAlign = ContentAlignment.MiddleCenter };
        var actions = new FlowLayoutPanel { Dock = DockStyle.Fill, BackColor = CardColor, FlowDirection = FlowDirection.RightToLeft, WrapContents = false };
        var apply = Button("APPLIQUER", Cyan, CardColor, 88);
        var reset = Button("RESTAURER", Muted, CardColor, 88);
        apply.Enabled = current.HasValue;
        reset.Enabled = _original.ContainsKey(window.Handle);
        actions.Controls.Add(reset);
        actions.Controls.Add(apply);
        slider.ValueChanged += (_, _) => { percent.Text = $"{slider.Value}%"; _drafts[window.Handle] = slider.Value; };
        apply.Click += (_, _) => ApplyToWindow(window.Handle, slider.Value);
        reset.Click += (_, _) => RestoreOne(window.Handle);
        grid.Controls.Add(slider, 0, 1);
        grid.Controls.Add(percent, 1, 1);
        grid.Controls.Add(actions, 2, 1);
        card.Controls.Add(grid);
        return card;
    }

    private static IEnumerable<WindowInfo> EnumerateWindows()
    {
        var result = new List<WindowInfo>();
        var ownPid = (uint)Environment.ProcessId;
        EnumWindows((handle, _) =>
        {
            if (!IsWindowVisible(handle) || GetWindowTextLength(handle) == 0) return true;
            var title = new StringBuilder(GetWindowTextLength(handle) + 1);
            if (GetWindowText(handle, title, title.Capacity) == 0) return true;
            GetWindowThreadProcessId(handle, out var pid);
            if (pid != ownPid) result.Add(new WindowInfo(handle, title.ToString(), ProcessName(pid)));
            return true;
        }, IntPtr.Zero);
        return result;
    }

    private static string ProcessName(uint pid)
    {
        try { using var process = Process.GetProcessById((int)pid); return process.ProcessName; }
        catch (ArgumentException) { return "Inconnu"; }
        catch (InvalidOperationException) { return "Inconnu"; }
        catch (Win32Exception) { return "Inconnu"; }
    }

    private int? ReadOpacity(IntPtr handle)
    {
        if (_applied.TryGetValue(handle, out var applied)) return (int)Math.Round(applied * 100.0 / 255);
        if ((GetWindowLongPtr(handle, GwlExStyle).ToInt64() & WsExLayered) == 0) return 100;
        if (!GetLayeredWindowAttributes(handle, out _, out var alpha, out var flags)) return null;
        return (flags & LwaAlpha) != 0 ? (int)Math.Round(alpha * 100.0 / 255) : 100;
    }

    private void ApplyToWindow(IntPtr handle, int percent)
    {
        string message;
        try
        {
            ApplyOpacity(handle, (byte)Math.Round(percent * 255.0 / 100));
            if (SetGlassEffect(handle, true))
            {
                _glassApplied.Add(handle);
                message = $"VERRE DÉPOLI APPLIQUÉ  •  {Description(handle)}  •  {percent}%";
            }
            else
            {
                message = $"OPACITÉ APPLIQUÉE  •  {Description(handle)}  •  {percent}%  •  Filtre indisponible sur cette fenêtre";
            }
        }
        catch (InvalidOperationException ex) { message = $"ÉCHEC  •  {Description(handle)} : {ex.Message}"; }
        catch (Win32Exception ex) { message = $"ÉCHEC  •  {Description(handle)} : {ex.Message}"; }
        RefreshWindows();
        _status.Text = message;
    }

    private static bool SetGlassEffect(IntPtr handle, bool enabled)
    {
        var policy = new AccentPolicy
        {
            State = enabled ? AccentEnableAcrylicBlurBehind : AccentDisabled,
            GradientColor = enabled ? GlassTint : 0
        };
        var policySize = Marshal.SizeOf<AccentPolicy>();
        var policyPointer = Marshal.AllocHGlobal(policySize);
        try
        {
            Marshal.StructureToPtr(policy, policyPointer, false);
            var data = new WindowCompositionAttributeData
            {
                Attribute = WcaAccentPolicy,
                Data = policyPointer,
                SizeOfData = policySize
            };
            return SetWindowCompositionAttribute(handle, ref data);
        }
        catch (EntryPointNotFoundException) { return false; }
        finally { Marshal.FreeHGlobal(policyPointer); }
    }

    private void ApplyOpacity(IntPtr handle, byte alpha)
    {
        if (!IsWindow(handle)) throw new InvalidOperationException("La fenêtre n'existe plus.");
        if (!_original.ContainsKey(handle))
        {
            var style = GetWindowLongPtr(handle, GwlExStyle).ToInt64();
            var layered = (style & WsExLayered) != 0;
            uint key = 0, flags = 0;
            byte oldAlpha = 255;
            if (layered && !GetLayeredWindowAttributes(handle, out key, out oldAlpha, out flags))
                throw new InvalidOperationException("Cette fenêtre gère elle-même sa transparence et ne peut pas être modifiée sans risque.");
            _original.Add(handle, new OriginalState(style, layered, key, oldAlpha, flags));
        }
        var state = _original[handle];
        var styleNow = GetWindowLongPtr(handle, GwlExStyle).ToInt64();
        var added = (styleNow & WsExLayered) == 0;
        if (added && !SetLong(handle, GwlExStyle, new IntPtr(styleNow | WsExLayered))) throw LastError("Impossible de modifier le style de la fenêtre");
        if (!SetLayeredWindowAttributes(handle, 0, alpha, LwaAlpha))
        {
            var error = LastError("Impossible d'appliquer l'opacité");
            if (added && SetLong(handle, GwlExStyle, new IntPtr(state.Style))) _original.Remove(handle);
            throw error;
        }
        _applied[handle] = alpha;
    }

    private void RestoreOne(IntPtr handle)
    {
        var errors = RestoreWindows(new[] { handle });
        var message = errors.Count == 0 ? $"FENÊTRE RESTAURÉE  •  {Description(handle)}" : string.Join(" | ", errors);
        RefreshWindows();
        _status.Text = message;
    }

    private void RestoreAll()
    {
        var handles = _original.Keys.ToArray();
        var errors = RestoreWindows(handles);
        RefreshWindows();
        _status.Text = errors.Count == 0 ? $"ÉTAT INITIAL RESTAURÉ  •  {handles.Length} fenêtre(s)" : string.Join(" | ", errors);
    }

    private List<string> RestoreWindows(IEnumerable<IntPtr> handles)
    {
        var errors = new List<string>();
        foreach (var handle in handles)
        {
            if (!_original.TryGetValue(handle, out var state)) continue;
            if (!IsWindow(handle)) { _original.Remove(handle); _applied.Remove(handle); _drafts.Remove(handle); _glassApplied.Remove(handle); continue; }
            var glassRestored = !_glassApplied.Contains(handle) || SetGlassEffect(handle, false);
            if (glassRestored) _glassApplied.Remove(handle);
            var ok = state.Layered
                ? SetLayeredWindowAttributes(handle, state.ColorKey, state.Alpha, state.Flags)
                : SetLong(handle, GwlExStyle, new IntPtr(state.Style));
            if (ok && glassRestored) { _original.Remove(handle); _applied.Remove(handle); _drafts.Remove(handle); }
            else
            {
                if (!ok) errors.Add($"{Description(handle)} : {LastError("Impossible de restaurer la fenêtre").Message}");
                if (!glassRestored) errors.Add($"{Description(handle)} : impossible de désactiver le filtre de verre dépoli");
            }
        }
        return errors;
    }

    private static string Description(IntPtr handle)
    {
        var title = new StringBuilder(GetWindowTextLength(handle) + 1);
        GetWindowText(handle, title, title.Capacity);
        return title.Length > 0 ? title.ToString() : $"Fenêtre {handle}";
    }

    private static Win32Exception LastError(string message) => new(Marshal.GetLastWin32Error(), message);
    private readonly record struct WindowInfo(IntPtr Handle, string Title, string Process);
    private readonly record struct OriginalState(long Style, bool Layered, uint ColorKey, byte Alpha, uint Flags);
    [StructLayout(LayoutKind.Sequential)]
    private struct AccentPolicy
    {
        public int State;
        public int Flags;
        public uint GradientColor;
        public int AnimationId;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct WindowCompositionAttributeData
    {
        public int Attribute;
        public IntPtr Data;
        public int SizeOfData;
    }

    private const int WcaAccentPolicy = 19;
    private const int AccentDisabled = 0;
    private const int AccentEnableAcrylicBlurBehind = 4;
    private const uint GlassTint = 0xCC2B2016;
    private const int GwlExStyle = -20;
    private const long WsExLayered = 0x00080000L;
    private const uint LwaAlpha = 2;
    private delegate bool EnumProc(IntPtr handle, IntPtr lParam);
    private struct Margins
    {
        public int Left;
        public int Right;
        public int Top;
        public int Bottom;
    }

    [DllImport("dwmapi.dll")]
    private static extern int DwmExtendFrameIntoClientArea(IntPtr handle, ref Margins margins);

    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(IntPtr handle, int attribute, ref int value, int valueSize);

    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SetWindowCompositionAttribute(IntPtr handle, ref WindowCompositionAttributeData data);

    [DllImport("user32.dll", SetLastError = true)] [return: MarshalAs(UnmanagedType.Bool)] private static extern bool EnumWindows(EnumProc callback, IntPtr lParam);
    [DllImport("user32.dll")] [return: MarshalAs(UnmanagedType.Bool)] private static extern bool IsWindowVisible(IntPtr handle);
    [DllImport("user32.dll")] [return: MarshalAs(UnmanagedType.Bool)] private static extern bool IsWindow(IntPtr handle);
    [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)] private static extern int GetWindowText(IntPtr handle, StringBuilder text, int maxCount);
    [DllImport("user32.dll", SetLastError = true)] private static extern int GetWindowTextLength(IntPtr handle);
    [DllImport("user32.dll", SetLastError = true)] private static extern uint GetWindowThreadProcessId(IntPtr handle, out uint pid);
    [DllImport("user32.dll", EntryPoint = "GetWindowLongPtrW", SetLastError = true)] private static extern IntPtr GetWindowLong64(IntPtr handle, int index);
    [DllImport("user32.dll", EntryPoint = "GetWindowLongW", SetLastError = true)] private static extern int GetWindowLong32(IntPtr handle, int index);
    [DllImport("user32.dll", EntryPoint = "SetWindowLongPtrW", SetLastError = true)] private static extern IntPtr SetWindowLong64(IntPtr handle, int index, IntPtr value);
    [DllImport("user32.dll", EntryPoint = "SetWindowLongW", SetLastError = true)] private static extern int SetWindowLong32(IntPtr handle, int index, int value);
    [DllImport("user32.dll", SetLastError = true)] [return: MarshalAs(UnmanagedType.Bool)] private static extern bool SetLayeredWindowAttributes(IntPtr handle, uint colorKey, byte alpha, uint flags);
    [DllImport("user32.dll", SetLastError = true)] [return: MarshalAs(UnmanagedType.Bool)] private static extern bool GetLayeredWindowAttributes(IntPtr handle, out uint colorKey, out byte alpha, out uint flags);

    private static IntPtr GetLong(IntPtr h, int i) => IntPtr.Size == 8 ? GetWindowLong64(h, i) : new IntPtr(GetWindowLong32(h, i));
    private static IntPtr GetWindowLongPtr(IntPtr h, int i) => GetLong(h, i);
    private static bool SetLong(IntPtr h, int i, IntPtr v)
    {
        Marshal.SetLastPInvokeError(0);
        var old = IntPtr.Size == 8 ? SetWindowLong64(h, i, v) : new IntPtr(SetWindowLong32(h, i, v.ToInt32()));
        return old != IntPtr.Zero || Marshal.GetLastPInvokeError() == 0;
    }
}
