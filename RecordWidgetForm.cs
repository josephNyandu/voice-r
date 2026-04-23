using System.Diagnostics;
using System.Drawing.Drawing2D;
using NAudio.Wave;

namespace CtrlPModal;

internal sealed class RecordWidgetForm : Form
{
    private static string NotesDirectory =>
        Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments),
            "CtrlPModal", "Notes");

    // ── UI ──────────────────────────────────────────────────
    private readonly Label _timerLabel = new();
    private readonly Label _status = new();
    private readonly BufferedPanel _vuPanel = new();
    private readonly Button _btnRecord;
    private readonly Button _btnPause;
    private readonly Button _btnStop;

    // ── Recording state ─────────────────────────────────────
    private readonly System.Windows.Forms.Timer _clock = new() { Interval = 80 };
    private readonly Stopwatch _sw = new();
    private WaveInEvent? _waveIn;
    private WaveFileWriter? _writer;
    private bool _isRecording;
    private bool _isPaused;
    private string? _recPath;
    private float _peak;

    // ── Drag ────────────────────────────────────────────────
    private bool _dragging;
    private Point _dragOffset;

    // ── Library form ────────────────────────────────────────
    private AudioNoteForm? _library;

    // ── Transcription Mistral (temps réel) ──────────────────
    private MistralRealtimeTranscriber? _mistralTx;
    private readonly MonoLinearResampler44100To16000 _txResample = new();

    public RecordWidgetForm()
    {
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint
               | ControlStyles.DoubleBuffer | ControlStyles.ResizeRedraw, true);

        FormBorderStyle = FormBorderStyle.None;
        ShowInTaskbar = true;
        TopMost = true;
        BackColor = UiTheme.Void;
        ClientSize = new Size(370, 264);
        StartPosition = FormStartPosition.Manual;
        var wa = Screen.PrimaryScreen!.WorkingArea;
        Location = new Point(wa.Right - Width - 24, wa.Bottom - Height - 24);
        Opacity = 0.97;

        _btnRecord = Btn("●  REC", UiTheme.Coral, UiTheme.CoralHover, UiTheme.Void, 106);
        _btnPause  = Btn("‖  Pause", UiTheme.Ash, UiTheme.Rail, UiTheme.SignalAmber, 106);
        _btnStop   = Btn("■  Stop", UiTheme.Ash, UiTheme.Rail, UiTheme.Cream, 106);

        BuildUi();

        _btnRecord.Click += OnRecord;
        _btnPause.Click  += OnPause;
        _btnStop.Click   += OnStopClick;
        _btnPause.Enabled = false;
        _btnStop.Enabled  = false;

        _clock.Tick += OnTick;
        Shown += (_, _) =>
        {
            Directory.CreateDirectory(NotesDirectory);
            _clock.Start();
        };
        FormClosing += OnClosing;
        Paint += OnPaintChrome;
    }

    // ═════════════════════════════════════════════════════════
    //  Layout
    // ═════════════════════════════════════════════════════════

    private void BuildUi()
    {
        // ── Header (drag zone) ──────────────────────────────
        var header = new Panel
        {
            Dock = DockStyle.Top,
            Height = 42,
            BackColor = Color.Transparent,
            Cursor = Cursors.SizeAll,
        };

        var title = new Label
        {
            Text = "●  CABINE VOCALE",
            AutoSize = true,
            Location = new Point(16, 13),
            ForeColor = UiTheme.Volt,
            Font = UiTheme.Mono(8f, FontStyle.Bold),
            BackColor = Color.Transparent,
            Cursor = Cursors.SizeAll,
        };

        var btnClose = new Label
        {
            Text = "✕",
            AutoSize = true,
            ForeColor = UiTheme.CreamMuted,
            Font = UiTheme.Display(10f),
            Cursor = Cursors.Hand,
            BackColor = Color.Transparent,
        };
        btnClose.Location = new Point(ClientSize.Width - 28, 12);
        btnClose.Click += (_, _) => Close();
        btnClose.MouseEnter += (_, _) => btnClose.ForeColor = UiTheme.Coral;
        btnClose.MouseLeave += (_, _) => btnClose.ForeColor = UiTheme.CreamMuted;

        var btnLib = new Label
        {
            Text = "→",
            AutoSize = true,
            ForeColor = UiTheme.VoltDim,
            Font = UiTheme.Display(12f, FontStyle.Bold),
            Cursor = Cursors.Hand,
            BackColor = Color.Transparent,
        };
        btnLib.Location = new Point(ClientSize.Width - 44, 11);
        btnLib.Click += (_, _) => OpenLibrary();
        btnLib.MouseEnter += (_, _) => btnLib.ForeColor = UiTheme.Volt;
        btnLib.MouseLeave += (_, _) => btnLib.ForeColor = UiTheme.VoltDim;

        void StartDrag(object? s, MouseEventArgs e)
        {
            if (e.Button == MouseButtons.Left)
            {
                _dragging = true;
                _dragOffset = new Point(Cursor.Position.X - Location.X,
                                        Cursor.Position.Y - Location.Y);
            }
        }
        void MoveDrag(object? s, MouseEventArgs e)
        {
            if (_dragging)
                Location = new Point(Cursor.Position.X - _dragOffset.X,
                                     Cursor.Position.Y - _dragOffset.Y);
        }
        void EndDrag(object? s, MouseEventArgs e) => _dragging = false;

        header.MouseDown += StartDrag;
        header.MouseMove += MoveDrag;
        header.MouseUp   += EndDrag;
        title.MouseDown  += StartDrag;
        title.MouseMove  += MoveDrag;
        title.MouseUp    += EndDrag;

        header.Paint += (_, e) =>
        {
            using var pen = new Pen(UiTheme.Rail, 1f);
            e.Graphics.DrawLine(pen, 16, header.Height - 1,
                                header.Width - 16, header.Height - 1);
        };

        header.Controls.Add(title);
        header.Controls.Add(btnClose);
        header.Controls.Add(btnLib);

        // ── Footer (library link) ─────────────────────────────
        var footer = new Panel
        {
            Dock = DockStyle.Bottom,
            Height = 36,
            BackColor = Color.FromArgb(14, 14, 20),
            Cursor = Cursors.Hand,
        };
        var footerLabel = new Label
        {
            Text = "♫  VOIR MES PRISES   →",
            AutoSize = false,
            Dock = DockStyle.Fill,
            TextAlign = ContentAlignment.MiddleCenter,
            ForeColor = UiTheme.VoltDim,
            Font = UiTheme.Mono(8.5f, FontStyle.Bold),
            BackColor = Color.Transparent,
            Cursor = Cursors.Hand,
        };
        footerLabel.Click += (_, _) => OpenLibrary();
        footerLabel.MouseEnter += (_, _) => footerLabel.ForeColor = UiTheme.Volt;
        footerLabel.MouseLeave += (_, _) => footerLabel.ForeColor = UiTheme.VoltDim;
        footer.Click += (_, _) => OpenLibrary();
        footer.MouseEnter += (_, _) => footerLabel.ForeColor = UiTheme.Volt;
        footer.MouseLeave += (_, _) => footerLabel.ForeColor = UiTheme.VoltDim;
        footer.Paint += (_, e) =>
        {
            using var pen = new Pen(UiTheme.Rail, 1f);
            e.Graphics.DrawLine(pen, 16, 0, footer.Width - 16, 0);
        };
        footer.Controls.Add(footerLabel);

        // ── Body ────────────────────────────────────────────
        var body = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            RowCount = 4,
            Padding = new Padding(28, 6, 28, 8),
            BackColor = Color.Transparent,
        };
        body.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
        body.RowStyles.Add(new RowStyle(SizeType.AutoSize));       // 0 timer
        body.RowStyles.Add(new RowStyle(SizeType.Absolute, 22));   // 1 VU
        body.RowStyles.Add(new RowStyle(SizeType.AutoSize));       // 2 status
        body.RowStyles.Add(new RowStyle(SizeType.Absolute, 54));   // 3 buttons

        _timerLabel.Text = "00:00";
        _timerLabel.Font = UiTheme.Mono(42f, FontStyle.Bold);
        _timerLabel.ForeColor = UiTheme.Volt;
        _timerLabel.AutoSize = true;
        _timerLabel.Anchor = AnchorStyles.None;
        _timerLabel.BackColor = Color.Transparent;

        _vuPanel.Dock = DockStyle.Fill;
        _vuPanel.Margin = new Padding(6, 3, 6, 3);
        _vuPanel.Paint += OnPaintVu;

        _status.Text = "Prêt.";
        _status.AutoSize = true;
        _status.Anchor = AnchorStyles.None;
        _status.ForeColor = UiTheme.CreamMuted;
        _status.Font = UiTheme.Editorial(9f);
        _status.BackColor = Color.Transparent;
        _status.Margin = new Padding(0, 4, 0, 6);

        var btnFlow = new FlowLayoutPanel
        {
            FlowDirection = FlowDirection.LeftToRight,
            WrapContents = false,
            AutoSize = true,
            BackColor = Color.Transparent,
        };
        btnFlow.Controls.AddRange(new Control[] { _btnRecord, _btnPause, _btnStop });
        var btnHost = new Panel { Dock = DockStyle.Fill, BackColor = Color.Transparent };
        btnHost.Controls.Add(btnFlow);
        btnHost.Layout += (_, _) =>
        {
            btnFlow.Location = new Point(
                (btnHost.Width - btnFlow.PreferredSize.Width) / 2,
                (btnHost.Height - btnFlow.PreferredSize.Height) / 2);
        };

        body.Controls.Add(_timerLabel, 0, 0);
        body.Controls.Add(_vuPanel, 0, 1);
        body.Controls.Add(_status, 0, 2);
        body.Controls.Add(btnHost, 0, 3);

        Controls.Add(body);
        Controls.Add(footer);
        Controls.Add(header);
    }

    // ═════════════════════════════════════════════════════════
    //  Chrome
    // ═════════════════════════════════════════════════════════

    private void OnPaintChrome(object? sender, PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;

        using (var bg = new SolidBrush(UiTheme.Ink))
            g.FillRectangle(bg, ClientRectangle);

        var borderColor = _isRecording ? UiTheme.Coral : UiTheme.VoltDim;
        using var pen = new Pen(borderColor, 2f);
        g.DrawRectangle(pen, 1, 1, ClientSize.Width - 3, ClientSize.Height - 3);

        UiTheme.PaintHudCorners(g, ClientRectangle, borderColor, 6f, 16f);
    }

    // ═════════════════════════════════════════════════════════
    //  Recording
    // ═════════════════════════════════════════════════════════

    private async void OnRecord(object? sender, EventArgs e)
    {
        if (WaveIn.DeviceCount == 0)
        {
            AppLog.Warn("Tentative d'enregistrement sans micro");
            MessageBox.Show(this, "Aucun micro détecté.",
                "Microphone", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }

        MistralRealtimeTranscriber? pendingTx = null;
        try
        {
            Directory.CreateDirectory(NotesDirectory);
            _recPath = Path.Combine(NotesDirectory,
                $"note_{DateTime.Now:yyyyMMdd_HHmmss}.wav");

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
                    AppLog.Info("Session de transcription Mistral ouverte.");
                }
                catch (Exception ex)
                {
                    AppLog.Warn("Transcription Mistral indisponible.", ex);
                    LiveTranscriptHub.ReportError(ex.Message);
                    if (pendingTx != null)
                        await pendingTx.DisposeAsync().ConfigureAwait(false);
                    pendingTx = null;
                    _mistralTx = null;
                }
            }
            else
            {
                AppLog.Warn("Aucune clé Mistral (MISTRAL_API_KEY ou champ Réglages) — audio seul.");
            }

            var deviceIdx = 0;
            var fmt = new WaveFormat(44100, 16, 1);
            _writer = new WaveFileWriter(_recPath, fmt);
            _waveIn = new WaveInEvent
            {
                DeviceNumber = deviceIdx,
                WaveFormat = fmt,
                BufferMilliseconds = 50,
            };
            _waveIn.DataAvailable += OnData;
            _waveIn.RecordingStopped += OnRecStopped;
            _waveIn.StartRecording();

            _isRecording = true;
            _isPaused = false;
            _sw.Restart();

            _status.Text = _mistralTx != null
                ? "Enregistrement + transcription…"
                : "Enregistrement — parlez.";
            _status.ForeColor = UiTheme.Coral;
            SyncButtons();
            Invalidate();

            AppLog.Info("Enregistrement démarré — device #{Idx}, fichier {Path}",
                deviceIdx, _recPath);
        }
        catch (Exception ex)
        {
            AppLog.Error("Échec du démarrage de l'enregistrement", ex);
            _recPath = null;
            if (pendingTx != null)
                await pendingTx.DisposeAsync().ConfigureAwait(false);
            if (_mistralTx != null)
            {
                try { await _mistralTx.DisposeAsync().ConfigureAwait(false); }
                catch { /* ignore */ }

                _mistralTx = null;
            }

            Cleanup();
            MessageBox.Show(this, $"Impossible de démarrer :\n{ex.Message}",
                "Erreur", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }

    private void OnPause(object? sender, EventArgs e)
    {
        if (!_isRecording) return;

        if (_isPaused)
        {
            _isPaused = false;
            _sw.Start();
            _status.Text = "Enregistrement repris.";
            _status.ForeColor = UiTheme.Coral;
            AppLog.Info("Enregistrement repris");
        }
        else
        {
            _isPaused = true;
            _sw.Stop();
            _status.Text = "Pause.";
            _status.ForeColor = UiTheme.SignalAmber;
            AppLog.Info("Enregistrement en pause à {Elapsed}", _sw.Elapsed);
        }

        _btnPause.Text = _isPaused ? "▶  Repr." : "‖  Pause";
    }

    private void OnStopClick(object? sender, EventArgs e)
    {
        AppLog.Info("Arrêt demandé — durée {Elapsed}", _sw.Elapsed);
        StopSafe();
    }

    private void OnData(object? sender, WaveInEventArgs e)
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

        if (!_isPaused && _writer != null)
            _writer.Write(e.Buffer, 0, e.BytesRecorded);

        if (!_isPaused && _mistralTx is { IsRunning: true })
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
        if (InvokeRequired)
        {
            BeginInvoke(() => OnRecStopped(sender, e));
            return;
        }

        _ = FinalizeRecordingAsync(e);
    }

    private async Task FinalizeRecordingAsync(StoppedEventArgs e)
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
            AppLog.Error("Arrêt transcription Mistral", ex);
            LiveTranscriptHub.ReportError(ex.Message);
        }

        _txResample.Reset();

        var saved = _recPath;
        try { _writer?.Flush(); } catch { /* ignore */ }
        _writer?.Dispose();
        _writer = null;
        _waveIn?.Dispose();
        _waveIn = null;
        _isRecording = false;
        _isPaused = false;
        _sw.Stop();
        _peak = 0;
        _recPath = null;

        if (e.Exception != null)
        {
            AppLog.Error("Erreur à l'arrêt de l'enregistrement", e.Exception);
            _status.Text = "Erreur : " + e.Exception.Message;
            _status.ForeColor = UiTheme.Coral;
        }
        else
        {
            AppLog.Info("Enregistrement terminé — {Path}", saved ?? "(inconnu)");
            _status.Text = "Sauvegardé.";
            _status.ForeColor = UiTheme.Volt;
        }

        _timerLabel.Text = "00:00";
        _btnPause.Text = "‖  Pause";
        SyncButtons();
        Invalidate();
    }

    private void StopSafe()
    {
        if (_waveIn == null) return;
        try { _waveIn.StopRecording(); }
        catch (Exception ex)
        {
            AppLog.Error("Erreur lors de l'arrêt de l'enregistrement", ex);
            MessageBox.Show(this, ex.Message, "Arrêt",
                MessageBoxButtons.OK, MessageBoxIcon.Warning);
            Cleanup();
        }
    }

    private void Cleanup()
    {
        try { _waveIn?.StopRecording(); } catch { /* ignore */ }
        try { _writer?.Dispose(); } catch { /* ignore */ }
        _writer = null;
        try { _waveIn?.Dispose(); } catch { /* ignore */ }
        _waveIn = null;
        _isRecording = false;
        _isPaused = false;
        _sw.Stop();
        _peak = 0;
    }

    private void SyncButtons()
    {
        _btnRecord.Enabled = !_isRecording;
        _btnPause.Enabled = _isRecording;
        _btnStop.Enabled = _isRecording;
    }

    // ═════════════════════════════════════════════════════════
    //  Timer & VU
    // ═════════════════════════════════════════════════════════

    private void OnTick(object? sender, EventArgs e)
    {
        if (_isRecording)
        {
            var el = _sw.Elapsed;
            _timerLabel.Text = $"{(int)el.TotalMinutes:00}:{el.Seconds:00}";
        }
        _vuPanel.Invalidate();
    }

    private void OnPaintVu(object? sender, PaintEventArgs e)
    {
        var g = e.Graphics;
        var r = _vuPanel.ClientRectangle;

        using (var bg = new SolidBrush(Color.FromArgb(26, 26, 34)))
            g.FillRectangle(bg, r);

        var p = Math.Clamp(_peak, 0f, 1f);
        if (p < 0.005f) return;

        var w = (int)(r.Width * p);
        if (w < 2) return;

        var c = p > 0.85f ? UiTheme.Coral
              : p > 0.55f ? UiTheme.SignalAmber
              : UiTheme.Volt;

        using var fill = new SolidBrush(c);
        g.FillRectangle(fill, r.Left, r.Top + 3, w, r.Height - 6);

        using var glow = new SolidBrush(Color.FromArgb(40, c));
        g.FillRectangle(glow, r.Left, r.Top, w, r.Height);
    }

    // ═════════════════════════════════════════════════════════
    //  Library
    // ═════════════════════════════════════════════════════════

    private void OpenLibrary()
    {
        if (_library != null && !_library.IsDisposed)
        {
            _library.Activate();
            _library.BringToFront();
            return;
        }
        _library = new AudioNoteForm();
        _library.FormClosed += (_, _) => _library = null;
        _library.Show();
    }

    // ═════════════════════════════════════════════════════════
    //  Cleanup
    // ═════════════════════════════════════════════════════════

    private void OnClosing(object? sender, FormClosingEventArgs e)
    {
        AppLog.Debug("Fermeture du widget d'enregistrement");
        _clock.Stop();
        _clock.Dispose();
        if (_isRecording) StopSafe();
        Cleanup();
    }

    // ═════════════════════════════════════════════════════════
    //  Helpers
    // ═════════════════════════════════════════════════════════

    private static Button Btn(string text, Color bg, Color hover, Color fg, int width)
    {
        var b = new Button
        {
            Text = text,
            Size = new Size(width, 40),
            FlatStyle = FlatStyle.Flat,
            BackColor = bg,
            ForeColor = fg,
            Font = UiTheme.Display(9f, FontStyle.Bold),
            Cursor = Cursors.Hand,
            Margin = new Padding(0, 0, 6, 0),
        };
        b.FlatAppearance.BorderSize = 0;
        var baseBg = bg;
        b.MouseEnter += (_, _) => { if (b.Enabled) b.BackColor = hover; };
        b.MouseLeave += (_, _) => b.BackColor = baseBg;
        return b;
    }

    private sealed class BufferedPanel : Panel
    {
        public BufferedPanel() => SetStyle(
            ControlStyles.AllPaintingInWmPaint |
            ControlStyles.UserPaint |
            ControlStyles.OptimizedDoubleBuffer, true);
    }
}
