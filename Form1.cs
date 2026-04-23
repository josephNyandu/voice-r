using System.ComponentModel;
using System.Runtime.InteropServices;

namespace CtrlPModal;

public partial class Form1 : Form
{
    private const int HotkeyId = 1;
    private bool _hotkeyRegistered;
    private RecordWidgetForm? _widget;

    public Form1()
    {
        InitializeComponent();
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        if (DesignMode)
            return;

        // Ctrl+P global (bloque le même raccourci dans les autres apps tant que ce programme tourne).
        if (!NativeMethods.RegisterHotKey(
                Handle,
                HotkeyId,
                NativeMethods.ModControl,
                (uint)Keys.P))
        {
            var err = Marshal.GetLastWin32Error();
            AppLog.Error($"Échec RegisterHotKey Ctrl+P — code Win32 {err}");
            MessageBox.Show(
                this,
                $"Impossible d'enregistrer Ctrl+P (code Win32 : {err}).\n" +
                "Un autre programme utilise peut-être déjà ce raccourci.",
                "Ctrl+P Modal",
                MessageBoxButtons.OK,
                MessageBoxIcon.Warning);
            return;
        }

        _hotkeyRegistered = true;
        AppLog.Info("Hotkey Ctrl+P enregistré avec succès");
    }

    protected override void OnHandleDestroyed(EventArgs e)
    {
        if (_hotkeyRegistered && IsHandleCreated)
        {
            NativeMethods.UnregisterHotKey(Handle, HotkeyId);
            _hotkeyRegistered = false;
        }

        base.OnHandleDestroyed(e);
    }

    protected override void WndProc(ref Message m)
    {
        // Ne pas ouvrir ShowDialog depuis WndProc : la boucle de messages est en cours
        // et la modale peut ne pas s'afficher. On reporte sur la file UI.
        if (m.Msg == NativeMethods.WmHotkey && m.WParam == (IntPtr)HotkeyId)
        {
            if (IsHandleCreated)
                BeginInvoke(ShowRecordWidget);
            m.Result = IntPtr.Zero;
            return;
        }

        base.WndProc(ref m);
    }

    private void ShowRecordWidget()
    {
        if (_widget != null && !_widget.IsDisposed)
        {
            _widget.Activate();
            _widget.BringToFront();
            return;
        }

        AppLog.Debug("Ouverture du widget d'enregistrement (Ctrl+P)");
        _widget = new RecordWidgetForm();
        _widget.FormClosed += (_, _) =>
        {
            _widget = null;
            AppLog.Debug("Widget d'enregistrement fermé");
        };
        _widget.Show();
    }

    protected override void OnClosing(CancelEventArgs e)
    {
        AppLog.Debug("Fermeture de l'application principale");
        if (_hotkeyRegistered && IsHandleCreated)
        {
            NativeMethods.UnregisterHotKey(Handle, HotkeyId);
            _hotkeyRegistered = false;
        }

        base.OnClosing(e);
    }
}
