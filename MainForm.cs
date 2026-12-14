using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;

namespace FenetresTransparentes;

internal sealed class MainForm : Form
{
    private readonly ListView _windows = new()
    {
        CheckBoxes = true,
        Dock = DockStyle.Fill,
        FullRowSelect = true,
        GridLines = true,
        MultiSelect = true,
        View = View.Details
    };

    private readonly TrackBar _opacity = new()
    {
        Minimum = 10,
        Maximum = 100,
        TickFrequency = 10,
        Value = 80,
        Width = 180,
        AutoSize = false,
        Height = 36
    };

    private readonly Label _opacityLabel = new()
    {
        AutoSize = true,
        TextAlign = ContentAlignment.MiddleLeft,
        Padding = new Padding(0, 10, 0, 0)
    };

    private readonly Label _status = new()
    {
        AutoSize = false,
        Dock = DockStyle.Fill,
        TextAlign = ContentAlignment.MiddleLeft,
        Padding = new Padding(8, 0, 8, 0)
    };

    private readonly Dictionary<IntPtr, OriginalWindowState> _originalStates = new();
    private readonly Dictionary<IntPtr, byte> _appliedOpacity = new();
    private readonly uint _ownProcessId = (uint)Environment.ProcessId;

    public MainForm()
    {
        Text = "Fenêtres transparentes";
        MinimumSize = new Size(720, 420);
        Size = new Size(900, 560);
        StartPosition = FormStartPosition.CenterScreen;

        _windows.Columns.Add("Fenêtre", 430);
        _windows.Columns.Add("Application", 220);
        _windows.Columns.Add("Opacité", 100);

        var toolbar = new FlowLayoutPanel
        {
            AutoSize = false,
            Dock = DockStyle.Fill,
            Height = 52,
            Padding = new Padding(8),
            WrapContents = false
        };

        var refreshButton = new Button { Text = "Actualiser", AutoSize = true };
        var applyButton = new Button { Text = "Appliquer", AutoSize = true };
        var restoreSelectedButton = new Button { Text = "Restaurer sélection", AutoSize = true };
        var restoreAllButton = new Button { Text = "Tout restaurer", AutoSize = true };

        refreshButton.Click += (_, _) => RefreshWindows();
        applyButton.Click += (_, _) => ApplyToCheckedWindows();
        restoreSelectedButton.Click += (_, _) => RestoreCheckedWindows();
        restoreAllButton.Click += (_, _) => RestoreAllWindows();
        _opacity.ValueChanged += (_, _) => UpdateOpacityLabel();

        toolbar.Controls.Add(new Label
        {
            Text = "Opacité :",
            AutoSize = true,
            Padding = new Padding(0, 10, 0, 0)
        });
        toolbar.Controls.Add(_opacity);
        toolbar.Controls.Add(_opacityLabel);
        toolbar.Controls.Add(refreshButton);
        toolbar.Controls.Add(applyButton);
        toolbar.Controls.Add(restoreSelectedButton);
        toolbar.Controls.Add(restoreAllButton);

        var layout = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            RowCount = 3
        };
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 56));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 32));
        layout.Controls.Add(toolbar, 0, 0);
        layout.Controls.Add(_windows, 0, 1);
        layout.Controls.Add(_status, 0, 2);
        Controls.Add(layout);

        UpdateOpacityLabel();
        RefreshWindows();
    }

    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        var errors = RestoreWindows(_originalStates.Keys.ToArray());
        if (errors.Count > 0)
        {
            MessageBox.Show(
                this,
                "Certaines fenêtres n'ont pas pu être restaurées. Fermez-les ou réessayez, puis quittez l'application.\n\n" +
                string.Join("\n", errors),
                "Restauration incomplète",
                MessageBoxButtons.OK,
                MessageBoxIcon.Warning);
            e.Cancel = true;
        }

        base.OnFormClosing(e);
    }

    private void UpdateOpacityLabel() => _opacityLabel.Text = $"{_opacity.Value}%";

    private void RefreshWindows()
    {
        var checkedHandles = _windows.CheckedItems
            .Cast<ListViewItem>()
            .Select(item => (IntPtr)item.Tag!)
            .ToHashSet();

        _windows.BeginUpdate();
        _windows.Items.Clear();
        foreach (var window in EnumerateWindows())
        {
            var item = new ListViewItem(window.Title)
            {
                Tag = window.Handle,
                Checked = checkedHandles.Contains(window.Handle)
            };
            item.SubItems.Add(window.ProcessName);
            item.SubItems.Add(GetOpacityText(window.Handle));
            _windows.Items.Add(item);
        }
        _windows.EndUpdate();
        _status.Text = $"{_windows.Items.Count} fenêtre(s) visible(s). Cochez celles à modifier.";
    }

    private static IEnumerable<WindowEntry> EnumerateWindows()
    {
        var result = new List<WindowEntry>();
        EnumWindows((handle, _) =>
        {
            if (!IsWindowVisible(handle) || handle == IntPtr.Zero)
            {
                return true;
            }

            var length = GetWindowTextLength(handle);
            if (length == 0)
            {
                return true;
            }

            var title = new StringBuilder(length + 1);
            if (GetWindowText(handle, title, title.Capacity) == 0)
            {
                return true;
            }

            GetWindowThreadProcessId(handle, out var processId);
            if (processId == (uint)Environment.ProcessId)
            {
                return true;
            }

            result.Add(new WindowEntry(handle, title.ToString(), GetProcessName(processId)));
            return true;
        }, IntPtr.Zero);
        return result;
    }

    private static string GetProcessName(uint processId)
    {
        try
        {
            using var process = Process.GetProcessById((int)processId);
            return process.ProcessName;
        }
        catch (ArgumentException)
        {
            return "Inconnu";
        }
        catch (InvalidOperationException)
        {
            return "Inconnu";
        }
        catch (Win32Exception)
        {
            return "Inconnu";
        }
    }

    private string GetOpacityText(IntPtr handle)
    {
        if (_appliedOpacity.TryGetValue(handle, out var applied))
        {
            return $"{(int)Math.Round(applied * 100.0 / 255)}%";
        }

        var exStyle = GetWindowLongPtr(handle, GwlExStyle).ToInt64();
        if ((exStyle & WsExLayered) == 0)
        {
            return "100%";
        }

        if (GetLayeredWindowAttributes(handle, out _, out var alpha, out var flags) && (flags & LwaAlpha) != 0)
        {
            return $"{(int)Math.Round(alpha * 100.0 / 255)}%";
        }

        return "Gérée par l’application";
    }

    private void ApplyToCheckedWindows()
    {
        var handles = GetCheckedHandles();
        if (handles.Length == 0)
        {
            _status.Text = "Cochez au moins une fenêtre.";
            return;
        }

        var errors = new List<string>();
        foreach (var handle in handles)
        {
            try
            {
                ApplyOpacity(handle, (byte)Math.Round(_opacity.Value * 255.0 / 100));
            }
            catch (InvalidOperationException ex)
            {
                errors.Add($"{GetWindowDescription(handle)} : {ex.Message}");
            }
            catch (Win32Exception ex)
            {
                errors.Add($"{GetWindowDescription(handle)} : {ex.Message}");
            }
        }

        RefreshWindows();
        _status.Text = errors.Count == 0
            ? $"Opacité appliquée à {handles.Length} fenêtre(s)."
            : $"Échec pour {errors.Count} fenêtre(s) : {string.Join(" | ", errors)}";
    }

    private void ApplyOpacity(IntPtr handle, byte alpha)
    {
        if (!IsWindow(handle))
        {
            throw new InvalidOperationException("La fenêtre n'existe plus.");
        }

        var addedLayeredStyle = false;
        if (!_originalStates.ContainsKey(handle))
        {
            var originalStyle = GetWindowLongPtr(handle, GwlExStyle).ToInt64();
            var wasLayered = (originalStyle & WsExLayered) != 0;
            uint originalColorKey = 0;
            byte originalAlpha = byte.MaxValue;
            uint originalFlags = 0;

            if (wasLayered && !GetLayeredWindowAttributes(handle, out originalColorKey, out originalAlpha, out originalFlags))
            {
                throw new InvalidOperationException(
                    "Cette fenêtre utilise une transparence gérée par l'application et ne peut pas être modifiée sans risque.");
            }

            _originalStates.Add(handle, new OriginalWindowState(originalStyle, wasLayered, originalColorKey, originalAlpha, originalFlags));
        }

        var state = _originalStates[handle];
        if (!state.WasLayered)
        {
            if (!TrySetWindowLongPtr(handle, GwlExStyle, new IntPtr(state.ExtendedStyle | WsExLayered)))
            {
                _originalStates.Remove(handle);
                throw LastWin32Exception("Impossible de modifier le style de la fenêtre");
            }
            addedLayeredStyle = true;
        }

        if (!SetLayeredWindowAttributes(handle, 0, alpha, LwaAlpha))
        {
            var error = LastWin32Exception("Impossible d'appliquer l'opacité");
            if (addedLayeredStyle)
            {
                TrySetWindowLongPtr(handle, GwlExStyle, new IntPtr(state.ExtendedStyle));
                _originalStates.Remove(handle);
            }
            throw error;
        }

        _appliedOpacity[handle] = alpha;
    }

    private void RestoreCheckedWindows()
    {
        var handles = GetCheckedHandles();
        if (handles.Length == 0)
        {
            _status.Text = "Cochez au moins une fenêtre à restaurer.";
            return;
        }

        var errors = RestoreWindows(handles);
        RefreshWindows();
        _status.Text = errors.Count == 0
            ? $"{handles.Length} fenêtre(s) restaurée(s)."
            : $"Restauration incomplète : {string.Join(" | ", errors)}";
    }

    private void RestoreAllWindows()
    {
        var handles = _originalStates.Keys.ToArray();
        var errors = RestoreWindows(handles);
        RefreshWindows();
        _status.Text = errors.Count == 0
            ? "Toutes les fenêtres modifiées ont été restaurées."
            : $"Restauration incomplète : {string.Join(" | ", errors)}";
    }

    private List<string> RestoreWindows(IEnumerable<IntPtr> handles)
    {
        var errors = new List<string>();
        foreach (var handle in handles)
        {
            if (!_originalStates.TryGetValue(handle, out var state))
            {
                continue;
            }

            if (!IsWindow(handle))
            {
                _originalStates.Remove(handle);
                _appliedOpacity.Remove(handle);
                continue;
            }

            var restored = state.WasLayered
                ? SetLayeredWindowAttributes(handle, state.ColorKey, state.Alpha, state.Flags)
                : TrySetWindowLongPtr(handle, GwlExStyle, new IntPtr(state.ExtendedStyle));

            if (restored)
            {
                _originalStates.Remove(handle);
                _appliedOpacity.Remove(handle);
            }
            else
            {
                errors.Add($"{GetWindowDescription(handle)} : {LastWin32Exception("Impossible de restaurer la fenêtre").Message}");
            }
        }
        return errors;
    }

    private IntPtr[] GetCheckedHandles() => _windows.CheckedItems
        .Cast<ListViewItem>()
        .Select(item => (IntPtr)item.Tag!)
        .ToArray();

    private static string GetWindowDescription(IntPtr handle)
    {
        var length = GetWindowTextLength(handle);
        var title = new StringBuilder(length + 1);
        GetWindowText(handle, title, title.Capacity);
        return title.Length > 0 ? title.ToString() : $"Fenêtre {handle}";
    }

    private static Win32Exception LastWin32Exception(string operation)
    {
        var error = Marshal.GetLastWin32Error();
        return new Win32Exception(error, operation);
    }

    private readonly record struct WindowEntry(IntPtr Handle, string Title, string ProcessName);

    private readonly record struct OriginalWindowState(
        long ExtendedStyle,
        bool WasLayered,
        uint ColorKey,
        byte Alpha,
        uint Flags);

    private const int GwlExStyle = -20;
    private const long WsExLayered = 0x00080000L;
    private const uint LwaAlpha = 0x00000002;

    private delegate bool EnumWindowsProc(IntPtr handle, IntPtr lParam);

    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool EnumWindows(EnumWindowsProc callback, IntPtr lParam);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool IsWindowVisible(IntPtr handle);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool IsWindow(IntPtr handle);

    [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern int GetWindowText(IntPtr handle, StringBuilder text, int maxCount);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern int GetWindowTextLength(IntPtr handle);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern uint GetWindowThreadProcessId(IntPtr handle, out uint processId);

    [DllImport("user32.dll", EntryPoint = "GetWindowLongPtrW", SetLastError = true)]
    private static extern IntPtr GetWindowLongPtr64(IntPtr handle, int index);

    [DllImport("user32.dll", EntryPoint = "GetWindowLongW", SetLastError = true)]
    private static extern int GetWindowLong32(IntPtr handle, int index);

    [DllImport("user32.dll", EntryPoint = "SetWindowLongPtrW", SetLastError = true)]
    private static extern IntPtr SetWindowLongPtr64(IntPtr handle, int index, IntPtr value);

    [DllImport("user32.dll", EntryPoint = "SetWindowLongW", SetLastError = true)]
    private static extern int SetWindowLong32(IntPtr handle, int index, int value);

    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SetLayeredWindowAttributes(IntPtr handle, uint colorKey, byte alpha, uint flags);

    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetLayeredWindowAttributes(IntPtr handle, out uint colorKey, out byte alpha, out uint flags);

    private static IntPtr GetWindowLongPtr(IntPtr handle, int index) =>
        IntPtr.Size == 8 ? GetWindowLongPtr64(handle, index) : new IntPtr(GetWindowLong32(handle, index));

    private static bool TrySetWindowLongPtr(IntPtr handle, int index, IntPtr value)
    {
        Marshal.SetLastPInvokeError(0);
        var previous = IntPtr.Size == 8
            ? SetWindowLongPtr64(handle, index, value)
            : new IntPtr(SetWindowLong32(handle, index, value.ToInt32()));
        return previous != IntPtr.Zero || Marshal.GetLastPInvokeError() == 0;
    }
}
