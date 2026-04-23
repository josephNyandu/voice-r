using System.Diagnostics;
using System.Drawing.Drawing2D;
using NAudio.Wave;

namespace CtrlPModal;

internal sealed class DictationBarForm : Form
{
    private enum BarState { Idle, Recording, Disconnected }

    // ── State ────────────────────────────────────────
    private BarState _state = BarState.Idle;
    private bool _isSignedIn = true;

    // ── Sizes ────────────────────────────────────────
    private const int BarWidth = 340;
    private const int IdleHeight = 48;
    private const int RecHeight = 52;
    private const int DiscoHeight = 114;
    private const int Radius = 24;

    // ── Animation ────────────────────────────────────
    private readonly System.Windows.Forms.Timer _animTimer = new() { Interval = 50 };
    private double _animPhase;
    private float _peak;

    // ── Recording ────────────────────────────────────
    private readonly Stopwatch _sw = new();
    private WaveInEvent? _waveIn;
    private WaveFileWriter? _writer;
    private string? _recPath;

    // ── Transcription ────────────────────────────────
    private MistralRealtimeTranscriber? _mistralTx;
    private readonly MonoLinearResampler44100To16000 _txResample = new();

    // ── Hover / Hit zones ────────────────────────────
    private Rectangle _closeZone;
    private Rectangle _stopZone;
    private Rectangle _signInZone;
    private bool _hoverClose, _hoverStop, _hoverSignIn, _hoverBar;

    // ── Drag ─────────────────────────────────────────
    private bool _dragging;
    private Point _dragOffset;

    // ── Library ──────────────────────────────────────
    private AudioNoteForm? _library;

    private static string NotesDir =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments),
            "CtrlPModal", "Notes");

    // ═════════════════════════════════════════════════
    //  Constructor
    // ═════════════════════════════════════════════════

    public DictationBarForm()
    {
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint
               | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);

        FormBorderStyle = FormBorderStyle.None;
        ShowInTaskbar = false;
        TopMost = true;
        StartPosition = FormStartPosition.Manual;
        BackColor = Color.Magenta;
        TransparencyKey = Color.Magenta;

        ApplyLayout();

        _animTimer.Tick += (_, _) => { _animPhase += 0.18; Invalidate(); };

        Shown += (_, _) => { Directory.CreateDirectory(NotesDir); _animTimer.Start(); };
        FormClosing += OnFormClosing;
        Paint += OnPaintBar;
        MouseDown += OnMDown;
        MouseMove += OnMMove;
        MouseUp += (_, _) => _dragging = false;
        MouseLeave += (_, _) => { _hoverClose = _hoverStop = _hoverSignIn = _hoverBar = false; Invalidate(); };
        MouseClick += OnMClick;

        BuildContextMenu();
    }

    // ═════════════════════════════════════════════════
    //  Public API
    // ═════════════════════════════════════════════════

    public void ToggleDictation()
    {
        if (_state == BarState.Disconnected) return;
        if (_state == BarState.Idle) StartRec();
        else StopSafe();
    }

    public void SetConnected(bool connected)
    {
        _isSignedIn = connected;
        if (!connected && _state == BarState.Recording) StopSafe();
        SetState(connected ? BarState.Idle : BarState.Disconnected);
    }

    // ═════════════════════════════════════════════════
    //  State management
    // ═════════════════════════════════════════════════

    private void SetState(BarState s)
    {
        if (_state == s) return;
        _state = s;
        ApplyLayout();
        Invalidate();
    }

    private void ApplyLayout()
    {
        int h = _state switch
        {
            BarState.Recording => RecHeight,
            BarState.Disconnected => DiscoHeight,
            _ => IdleHeight
        };
        int w = _state == BarState.Disconnected ? 370 : BarWidth;
        ClientSize = new Size(w, h);

        var wa = Screen.PrimaryScreen!.WorkingArea;
        int bottomY = wa.Bottom - 32;
        Location = new Point(wa.Left + (wa.Width - w) / 2, bottomY - h);

        // hit zones
        _closeZone = new Rectangle(0, 0, 48, h);
        _stopZone = new Rectangle(w - 90, 0, 90, h);
        _signInZone = new Rectangle(w / 2 - 55, h - 40, 110, 32);
    }

    // ═════════════════════════════════════════════════
    //  Painting
    // ═════════════════════════════════════════════════

    private void OnPaintBar(object? sender, PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;
        g.Clear(Color.Magenta);

        var rect = new Rectangle(0, 0, ClientSize.Width, ClientSize.Height);
        int r = _state == BarState.Disconnected ? 16 : Radius;

        using var pill = RoundedRectHelper.RoundedRect(rect, r);

        // Background gradient
        using (var bg = new LinearGradientBrush(rect,
            Color.FromArgb(26, 26, 34), UiTheme.Ink, LinearGradientMode.Vertical))
            g.FillPath(bg, pill);

        // Border
        var borderColor = _state switch
        {
            BarState.Recording => UiTheme.Coral,
            BarState.Disconnected => UiTheme.DisconnectOrange,
            _ => _hoverBar ? UiTheme.VoltDim : UiTheme.Rail
        };
        using (var pen = new Pen(borderColor, 1.6f))
            g.DrawPath(pen, pill);

        // Content
        switch (_state)
        {
            case BarState.Idle: PaintIdle(g, rect); break;
            case BarState.Recording: PaintRecording(g, rect); break;
            case BarState.Disconnected: PaintDisconnected(g, rect); break;
        }
    }

    private void PaintIdle(Graphics g, Rectangle r)
    {
        // Pulsing dot
        float alpha = 0.45f + 0.55f * (float)((Math.Sin(_animPhase * 0.7) + 1.0) / 2.0);
        var dotColor = Color.FromArgb((int)(alpha * 255), UiTheme.Volt);
        float cx = 28f, cy = r.Height / 2f;
        using (var b = new SolidBrush(dotColor))
            g.FillEllipse(b, cx - 5, cy - 5, 10, 10);
        // Glow
        using (var gb = new SolidBrush(Color.FromArgb((int)(alpha * 40), UiTheme.Volt)))
            g.FillEllipse(gb, cx - 10, cy - 10, 20, 20);

        // Text
        var text = "Click or hold Ctrl + Win to start dictating";
        using var font = UiTheme.Display(9f, FontStyle.Bold);
        var col = _hoverBar ? UiTheme.Cream : UiTheme.CreamMuted;
        var textRect = new Rectangle(44, 0, r.Width - 54, r.Height);
        TextRenderer.DrawText(g, text, font, textRect, col,
            TextFormatFlags.VerticalCenter | TextFormatFlags.Left | TextFormatFlags.EndEllipsis);
    }

    private void PaintRecording(Graphics g, Rectangle r)
    {
        // ── Close button (left) ──
        var xCol = _hoverClose ? UiTheme.Coral : UiTheme.CreamMuted;
        using (var pen = new Pen(xCol, 2f))
        {
            float cx2 = 24f, cy2 = r.Height / 2f;
            g.DrawLine(pen, cx2 - 5, cy2 - 5, cx2 + 5, cy2 + 5);
            g.DrawLine(pen, cx2 + 5, cy2 - 5, cx2 - 5, cy2 + 5);
        }

        // Separator
        using (var sp = new Pen(UiTheme.Rail, 1f))
            g.DrawLine(sp, 48, 10, 48, r.Height - 10);

        // ── Center: timer + equalizer ──
        var elapsed = _sw.Elapsed;
        var timerText = $"{(int)elapsed.TotalMinutes:00}:{elapsed.Seconds:00}";
        using var timerFont = UiTheme.Mono(14f, FontStyle.Bold);
        var timerRect = new Rectangle(54, 0, 100, r.Height);
        TextRenderer.DrawText(g, timerText, timerFont, timerRect, UiTheme.Volt,
            TextFormatFlags.VerticalCenter | TextFormatFlags.Left);

        // Equalizer bars
        float barX = 164f;
        float barW = 4f;
        float gap = 6f;
        float maxH = r.Height * 0.55f;
        float baseY = r.Height / 2f;
        for (int i = 0; i < 5; i++)
        {
            double phase = _animPhase * 1.6 + i * 1.1;
            float norm = 0.2f + 0.8f * (float)((Math.Sin(phase) + 1.0) / 2.0);
            float peakMod = Math.Max(0.2f, Math.Min(1f, _peak * 4f));
            float h = maxH * norm * peakMod;
            var barColor = h / maxH > 0.7f ? UiTheme.Coral : UiTheme.Volt;
            g.FillRoundedBar(barX + i * (barW + gap), baseY - h / 2, barW, h, 2, barColor);
        }

        // Separator
        using (var sp2 = new Pen(UiTheme.Rail, 1f))
            g.DrawLine(sp2, r.Width - 90, 10, r.Width - 90, r.Height - 10);

        // ── Stop button (right) ──
        var stopCol = _hoverStop ? UiTheme.CoralHover : UiTheme.Coral;
        float sx = r.Width - 54f, sy = r.Height / 2f;
        using (var sb = new SolidBrush(stopCol))
            g.FillRectangle(sb, sx - 6, sy - 6, 12, 12);

        using var stopFont = UiTheme.Display(8f, FontStyle.Bold);
        var stopRect = new Rectangle(r.Width - 90, 0, 90, r.Height);
        TextRenderer.DrawText(g, "Stop", stopFont, stopRect, _hoverStop ? UiTheme.CoralHover : UiTheme.Cream,
            TextFormatFlags.VerticalCenter | TextFormatFlags.HorizontalCenter);
    }

    private void PaintDisconnected(Graphics g, Rectangle r)
    {
        // Warning icon (triangle)
        float cx = r.Width / 2f;
        using (var wp = new Pen(UiTheme.DisconnectOrange, 2f))
        {
            var tri = new PointF[] {
                new(cx, 14), new(cx - 12, 38), new(cx + 12, 38)
            };
            g.DrawPolygon(wp, tri);
        }
        using var excFont = UiTheme.Display(10f, FontStyle.Bold);
        TextRenderer.DrawText(g, "!", excFont, new Rectangle((int)cx - 6, 18, 12, 18),
            UiTheme.DisconnectOrange, TextFormatFlags.HorizontalCenter);

        // Message
        using var msgFont = UiTheme.Display(8.5f, FontStyle.Bold);
        var msgRect = new Rectangle(16, 42, r.Width - 32, 20);
        TextRenderer.DrawText(g, "You have been signed out.", msgFont, msgRect,
            UiTheme.Cream, TextFormatFlags.HorizontalCenter);

        using var subFont = UiTheme.Editorial(8f);
        var subRect = new Rectangle(16, 60, r.Width - 32, 16);
        TextRenderer.DrawText(g, "Open the app and sign in to use Flow.", subFont, subRect,
            UiTheme.CreamMuted, TextFormatFlags.HorizontalCenter);

        // Sign In button
        var btnRect = _signInZone;
        using var btnPath = RoundedRectHelper.RoundedRect(btnRect, 12);
        var btnBorder = _hoverSignIn ? UiTheme.Volt : UiTheme.VoltDim;
        var btnBg = _hoverSignIn ? Color.FromArgb(30, UiTheme.Volt) : Color.Transparent;
        using (var bb = new SolidBrush(btnBg)) g.FillPath(bb, btnPath);
        using (var bp = new Pen(btnBorder, 1.5f)) g.DrawPath(bp, btnPath);
        using var btnFont = UiTheme.Display(8f, FontStyle.Bold);
        TextRenderer.DrawText(g, "Sign In", btnFont, btnRect,
            _hoverSignIn ? UiTheme.Volt : UiTheme.VoltDim,
            TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
    }

    // ═════════════════════════════════════════════════
    //  Recording
    // ═════════════════════════════════════════════════

    private async void StartRec()
    {
        if (_state == BarState.Recording) return;
        if (WaveIn.DeviceCount == 0)
        {
            AppLog.Warn("Aucun micro détecté");
            return;
        }

        MistralRealtimeTranscriber? pendingTx = null;
        try
        {
            Directory.CreateDirectory(NotesDir);
            _recPath = Path.Combine(NotesDir, $"note_{DateTime.Now:yyyyMMdd_HHmmss}.wav");

            LiveTranscriptHub.BeginNewSession();
            _txResample.Reset();

            var apiKey = TranscriptionConfig.EffectiveApiKey;
            if (!string.IsNullOrWhiteSpace(apiKey))
            {
                pendingTx = new MistralRealtimeTranscriber();
                try
                {
                    await pendingTx.StartAsync(apiKey).ConfigureAwait(false);
                    _mistralTx = pendingTx;
                    pendingTx = null;
                }
                catch (Exception ex)
                {
                    AppLog.Warn("Transcription Mistral indisponible.", ex);
                    LiveTranscriptHub.ReportError(ex.Message);
                    if (pendingTx != null) await pendingTx.DisposeAsync().ConfigureAwait(false);
                    pendingTx = null;
                    _mistralTx = null;
                }
            }

            var fmt = new WaveFormat(44100, 16, 1);
            _writer = new WaveFileWriter(_recPath, fmt);
            _waveIn = new WaveInEvent { DeviceNumber = 0, WaveFormat = fmt, BufferMilliseconds = 50 };
            _waveIn.DataAvailable += OnAudioData;
            _waveIn.RecordingStopped += OnRecStopped;
            _waveIn.StartRecording();

            _sw.Restart();
            SetState(BarState.Recording);
            AppLog.Info("Dictée démarrée — {Path}", _recPath);
        }
        catch (Exception ex)
        {
            AppLog.Error("Échec démarrage dictée", ex);
            _recPath = null;
            if (pendingTx != null) await pendingTx.DisposeAsync().ConfigureAwait(false);
            if (_mistralTx != null)
            {
                try { await _mistralTx.DisposeAsync().ConfigureAwait(false); } catch { }
                _mistralTx = null;
            }
            Cleanup();
        }
    }

    private void StopSafe()
    {
        if (_waveIn == null) return;
        try { _waveIn.StopRecording(); }
        catch (Exception ex)
        {
            AppLog.Error("Erreur arrêt enregistrement", ex);
            Cleanup();
            SetState(BarState.Idle);
        }
    }

    private void OnAudioData(object? sender, WaveInEventArgs e)
    {
        if (e.BytesRecorded <= 0) return;
        float max = 0;
        for (var i = 0; i < e.BytesRecorded - 1; i += 2)
        {
            var sample = (short)(e.Buffer[i] | (e.Buffer[i + 1] << 8));
            var abs = Math.Abs(sample / 32768f);
            if (abs > max) max = abs;
        }
        _peak = max;
        _writer?.Write(e.Buffer, 0, e.BytesRecorded);

        if (_mistralTx is { IsRunning: true })
        {
            _txResample.AddPcm16Le(e.Buffer.AsSpan(0, e.BytesRecorded));
            Span<byte> blk = stackalloc byte[9600];
            while (true)
            {
                var n = _txResample.TryTakePcm16Le16000(blk, endOfStream: false);
                if (n <= 0) break;
                _mistralTx.EnqueuePcm16Le16k(blk[..n].ToArray());
            }
        }
    }

    private void OnRecStopped(object? sender, StoppedEventArgs e)
    {
        if (InvokeRequired) { BeginInvoke(() => OnRecStopped(sender, e)); return; }
        _ = FinalizeAsync(e);
    }

    private async Task FinalizeAsync(StoppedEventArgs e)
    {
        try
        {
            if (_mistralTx != null)
            {
                _txResample.PadEndForFlush();
                var buf = new byte[9600];
                while (true)
                {
                    var n = _txResample.TryTakePcm16Le16000(buf, endOfStream: true);
                    if (n <= 0) break;
                    _mistralTx.EnqueuePcm16Le16k(buf[..n].ToArray());
                }
                await _mistralTx.DrainAndStopAsync().ConfigureAwait(false);
                await _mistralTx.DisposeAsync().ConfigureAwait(false);
                _mistralTx = null;
            }
        }
        catch (Exception ex)
        {
            AppLog.Error("Arrêt transcription", ex);
            LiveTranscriptHub.ReportError(ex.Message);
        }

        _txResample.Reset();
        try { _writer?.Flush(); } catch { }
        _writer?.Dispose(); _writer = null;
        _waveIn?.Dispose(); _waveIn = null;
        _sw.Stop();
        _peak = 0;

        var saved = _recPath;
        _recPath = null;
        AppLog.Info("Dictée terminée — {Path}", saved ?? "(?)");
        SetState(BarState.Idle);
    }

    private void Cleanup()
    {
        try { _waveIn?.StopRecording(); } catch { }
        try { _writer?.Dispose(); } catch { }
        _writer = null;
        try { _waveIn?.Dispose(); } catch { }
        _waveIn = null;
        _sw.Stop();
        _peak = 0;
    }

    // ═════════════════════════════════════════════════
    //  Mouse
    // ═════════════════════════════════════════════════

    private void OnMDown(object? sender, MouseEventArgs e)
    {
        if (e.Button == MouseButtons.Left && !HitAnyButton(e.Location))
        {
            _dragging = true;
            _dragOffset = new Point(Cursor.Position.X - Location.X, Cursor.Position.Y - Location.Y);
        }
    }

    private void OnMMove(object? sender, MouseEventArgs e)
    {
        if (_dragging)
        {
            Location = new Point(Cursor.Position.X - _dragOffset.X, Cursor.Position.Y - _dragOffset.Y);
            return;
        }

        bool changed = false;
        bool newBar = ClientRectangle.Contains(e.Location);
        if (newBar != _hoverBar) { _hoverBar = newBar; changed = true; }

        if (_state == BarState.Recording)
        {
            bool nc = _closeZone.Contains(e.Location);
            bool ns = _stopZone.Contains(e.Location);
            if (nc != _hoverClose || ns != _hoverStop) changed = true;
            _hoverClose = nc; _hoverStop = ns;
            Cursor = nc || ns ? Cursors.Hand : Cursors.SizeAll;
        }
        else if (_state == BarState.Disconnected)
        {
            bool nsi = _signInZone.Contains(e.Location);
            if (nsi != _hoverSignIn) changed = true;
            _hoverSignIn = nsi;
            Cursor = nsi ? Cursors.Hand : Cursors.SizeAll;
        }
        else
        {
            Cursor = Cursors.Hand;
        }

        if (changed) Invalidate();
    }

    private void OnMClick(object? sender, MouseEventArgs e)
    {
        if (e.Button != MouseButtons.Left) return;

        switch (_state)
        {
            case BarState.Idle:
                StartRec();
                break;
            case BarState.Recording:
                if (_closeZone.Contains(e.Location)) { StopSafe(); }
                else if (_stopZone.Contains(e.Location)) { StopSafe(); }
                break;
            case BarState.Disconnected:
                if (_signInZone.Contains(e.Location)) SetConnected(true);
                break;
        }
    }

    private bool HitAnyButton(Point p) => _state switch
    {
        BarState.Recording => _closeZone.Contains(p) || _stopZone.Contains(p),
        BarState.Disconnected => _signInZone.Contains(p),
        _ => true // idle: whole bar is a button
    };

    // ═════════════════════════════════════════════════
    //  Context menu
    // ═════════════════════════════════════════════════

    private void BuildContextMenu()
    {
        var cm = new ContextMenuStrip();
        cm.BackColor = UiTheme.Ink;
        cm.ForeColor = UiTheme.Cream;
        cm.Renderer = new ToolStripProfessionalRenderer(new DarkColorTable());

        var miLib = new ToolStripMenuItem("♫  Voir mes prises");
        miLib.Click += (_, _) => OpenLibrary();
        cm.Items.Add(miLib);

        cm.Items.Add(new ToolStripSeparator());

        var miDisco = new ToolStripMenuItem("⚠  Simuler déconnexion");
        miDisco.Click += (_, _) => SetConnected(!_isSignedIn);
        cm.Items.Add(miDisco);

        cm.Items.Add(new ToolStripSeparator());

        var miClose = new ToolStripMenuItem("✕  Fermer");
        miClose.Click += (_, _) => Close();
        cm.Items.Add(miClose);

        ContextMenuStrip = cm;
    }

    private void OpenLibrary()
    {
        if (_library != null && !_library.IsDisposed) { _library.Activate(); return; }
        _library = new AudioNoteForm();
        _library.FormClosed += (_, _) => _library = null;
        _library.Show();
    }

    // ═════════════════════════════════════════════════
    //  Cleanup
    // ═════════════════════════════════════════════════

    private void OnFormClosing(object? sender, FormClosingEventArgs e)
    {
        _animTimer.Stop();
        _animTimer.Dispose();
        if (_state == BarState.Recording) StopSafe();
        Cleanup();
    }

    // ═════════════════════════════════════════════════
    //  Dark context menu helper
    // ═════════════════════════════════════════════════

    private sealed class DarkColorTable : ProfessionalColorTable
    {
        public override Color MenuBorder => UiTheme.Rail;
        public override Color MenuItemBorder => UiTheme.VoltDim;
        public override Color MenuItemSelected => UiTheme.Ash;
        public override Color MenuStripGradientBegin => UiTheme.Ink;
        public override Color MenuStripGradientEnd => UiTheme.Ink;
        public override Color MenuItemSelectedGradientBegin => UiTheme.Ash;
        public override Color MenuItemSelectedGradientEnd => UiTheme.Ash;
        public override Color MenuItemPressedGradientBegin => UiTheme.Ash;
        public override Color MenuItemPressedGradientEnd => UiTheme.Ash;
        public override Color ToolStripDropDownBackground => UiTheme.Ink;
        public override Color ImageMarginGradientBegin => UiTheme.Ink;
        public override Color ImageMarginGradientMiddle => UiTheme.Ink;
        public override Color ImageMarginGradientEnd => UiTheme.Ink;
        public override Color SeparatorDark => UiTheme.Rail;
        public override Color SeparatorLight => UiTheme.Ash;
    }
}

// ═════════════════════════════════════════════════════
//  Graphics extension for rounded bars
// ═════════════════════════════════════════════════════

internal static class GraphicsBarExt
{
    internal static void FillRoundedBar(this Graphics g, float x, float y, float w, float h, float r, Color? color = null)
    {
        if (h < 1 || w < 1) return;
        r = Math.Min(r, Math.Min(w, h) / 2f);
        using var path = new GraphicsPath();
        path.AddArc(x, y, r * 2, r * 2, 180, 90);
        path.AddArc(x + w - r * 2, y, r * 2, r * 2, 270, 90);
        path.AddArc(x + w - r * 2, y + h - r * 2, r * 2, r * 2, 0, 90);
        path.AddArc(x, y + h - r * 2, r * 2, r * 2, 90, 90);
        path.CloseFigure();
        using var brush = new SolidBrush(color ?? Color.White);
        g.FillPath(brush, path);
    }
}
