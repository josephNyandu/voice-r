using System.Diagnostics;
using System.Drawing.Drawing2D;
using NAudio.Wave;

namespace CtrlPModal;

internal sealed class AudioNoteForm : Form
{
    private static string NotesDirectory =>
        Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments),
            "CtrlPModal",
            "Notes");

    // ── Sidebar infrastructure ──────────────────────────────
    private readonly Panel _sidebar = new();
    private readonly Panel _contentHost = new();
    private readonly Panel _pageLibrary = new();
    private readonly Panel _pageSettings = new();
    private readonly Panel _pageTranscript = new();
    private readonly Label[] _navLabels = new Label[3];
    private readonly Panel[] _navIndicators = new Panel[3];
    private int _activeNav;

    // ── Library controls ────────────────────────────────────
    private readonly BufferedPanel _recordingsPanel = new();
    private readonly BufferedPanel _progressPanel = new();

    // ── Settings controls ───────────────────────────────────
    private readonly ComboBox _devices = new();
    private readonly TrackBar _volumeSlider = new();
    private readonly TextBox _mistralApiKey = new();
    private readonly RichTextBox _transcriptRtb = new();

    // ── Shared ──────────────────────────────────────────────
    private readonly System.Windows.Forms.Timer _clock = new() { Interval = 80 };

    private WaveOutEvent? _waveOut;
    private AudioFileReader? _reader;
    private bool _isPlaying;

    private readonly List<RecordingItem> _recordings = new();
    private int _selectedRecIdx = -1;
    private int _playingRecIdx = -1;
    private int _hoveredRecIdx = -1;
    private int _hoveredBtn = -1;
    private const int RowHeight = 48;
    private const int InlineBtnSize = 28;

    public AudioNoteForm()
    {
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.DoubleBuffer, true);
        UpdateStyles();

        Text = "Prises vocales";
        FormBorderStyle = FormBorderStyle.Sizable;
        StartPosition = FormStartPosition.CenterScreen;
        MaximizeBox = true;
        MinimizeBox = true;
        ShowInTaskbar = true;
        TopMost = false;
        BackColor = UiTheme.Void;
        Font = UiTheme.Editorial(9.5f);
        ClientSize = new Size(700, 540);
        MinimumSize = new Size(560, 400);

        var chrome = new Panel
        {
            Dock = DockStyle.Fill,
            Padding = new Padding(6),
            BackColor = UiTheme.Void,
        };
        chrome.Paint += (_, e) =>
        {
            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            UiTheme.PaintHudCorners(e.Graphics, chrome.ClientRectangle, UiTheme.VoltDim, 6f, 18f);
        };

        var shell = new Panel { Dock = DockStyle.Fill, BackColor = UiTheme.Ink };

        BuildSidebar();

        _contentHost.Dock = DockStyle.Fill;
        _contentHost.BackColor = UiTheme.Ink;

        BuildLibraryPage();
        BuildSettingsPage();
        BuildTranscriptPage();

        _contentHost.Controls.Add(_pageLibrary);
        _contentHost.Controls.Add(_pageSettings);
        _contentHost.Controls.Add(_pageTranscript);

        LiveTranscriptHub.TextAppended += OnTranscriptDelta;
        LiveTranscriptHub.SessionReset += OnTranscriptReset;
        LiveTranscriptHub.TranscriptionCompleted += OnTranscriptCompleted;
        LiveTranscriptHub.TranscriptionError += OnTranscriptError;

        shell.Controls.Add(_contentHost);
        shell.Controls.Add(_sidebar);
        chrome.Controls.Add(shell);
        Controls.Add(chrome);

        SwitchNav(0);

        _clock.Tick += Clock_Tick;
        Shown += (_, _) =>
        {
            Directory.CreateDirectory(NotesDirectory);
            PopulateDevices();
            RefreshRecordingsList();
            _transcriptRtb.Text = LiveTranscriptHub.CurrentText;
            _clock.Start();
        };
        FormClosing += OnFormClosing;
    }

    // ═══════════════════════════════════════════════════════════
    //  Sidebar
    // ═══════════════════════════════════════════════════════════

    private void BuildSidebar()
    {
        _sidebar.Dock = DockStyle.Left;
        _sidebar.Width = 172;
        _sidebar.BackColor = Color.FromArgb(14, 14, 20);

        // ── Brand ─────────────────────────────────────────
        var brand = new Panel { Dock = DockStyle.Top, Height = 58, BackColor = Color.Transparent };
        var brandIcon = new Label
        {
            Text = "♫",
            AutoSize = true,
            Location = new Point(20, 18),
            ForeColor = UiTheme.Volt,
            Font = UiTheme.Display(13f, FontStyle.Bold),
            BackColor = Color.Transparent,
        };
        var brandName = new Label
        {
            Text = "CtrlPModal",
            AutoSize = true,
            Location = new Point(42, 20),
            ForeColor = UiTheme.Cream,
            Font = UiTheme.Display(11f, FontStyle.Bold),
            BackColor = Color.Transparent,
        };
        brand.Controls.Add(brandName);
        brand.Controls.Add(brandIcon);
        brand.Paint += (_, e) =>
        {
            using var pen = new Pen(Color.FromArgb(36, UiTheme.Rail));
            e.Graphics.DrawLine(pen, 18, brand.Height - 1, brand.Width - 12, brand.Height - 1);
        };

        // ── Nav items ─────────────────────────────────────
        var navHost = new Panel
        {
            Dock = DockStyle.Top,
            Height = 136,
            BackColor = Color.Transparent,
        };

        string[] navNames = ["♫  Prises", "✎  Texte", "⚙  Réglages"];
        for (var i = 0; i < 3; i++)
        {
            var item = new Panel
            {
                Location = new Point(0, 10 + i * 40),
                Size = new Size(172, 36),
                BackColor = Color.Transparent,
                Cursor = Cursors.Hand,
            };

            var indicator = new Panel
            {
                Location = new Point(0, 0),
                Size = new Size(3, 36),
                BackColor = Color.Transparent,
            };
            _navIndicators[i] = indicator;

            var label = new Label
            {
                Text = navNames[i],
                AutoSize = false,
                Location = new Point(20, 0),
                Size = new Size(150, 36),
                TextAlign = ContentAlignment.MiddleLeft,
                Font = UiTheme.Editorial(9.5f),
                ForeColor = UiTheme.CreamMuted,
                BackColor = Color.Transparent,
                Cursor = Cursors.Hand,
            };
            _navLabels[i] = label;

            item.Controls.Add(label);
            item.Controls.Add(indicator);

            var idx = i;
            var itemRef = item;
            item.Click += (_, _) => SwitchNav(idx);
            label.Click += (_, _) => SwitchNav(idx);
            item.MouseEnter += (_, _) =>
            {
                if (idx != _activeNav)
                {
                    label.ForeColor = UiTheme.Cream;
                    itemRef.BackColor = Color.FromArgb(24, 24, 32);
                }
            };
            item.MouseLeave += (_, _) =>
            {
                if (idx != _activeNav)
                {
                    label.ForeColor = UiTheme.CreamMuted;
                    itemRef.BackColor = Color.Transparent;
                }
            };
            label.MouseEnter += (_, _) =>
            {
                if (idx != _activeNav)
                {
                    label.ForeColor = UiTheme.Cream;
                    itemRef.BackColor = Color.FromArgb(24, 24, 32);
                }
            };
            label.MouseLeave += (_, _) =>
            {
                if (idx != _activeNav)
                {
                    label.ForeColor = UiTheme.CreamMuted;
                    itemRef.BackColor = Color.Transparent;
                }
            };

            navHost.Controls.Add(item);
        }

        // ── Footer ────────────────────────────────────────
        var footer = new Panel { Dock = DockStyle.Bottom, Height = 40, BackColor = Color.Transparent };
        footer.Paint += (_, e) =>
        {
            using var pen = new Pen(Color.FromArgb(36, UiTheme.Rail));
            e.Graphics.DrawLine(pen, 18, 0, footer.Width - 12, 0);
        };
        footer.Controls.Add(new Label
        {
            AutoSize = true,
            Text = $".NET {Environment.Version.Major} — Serilog",
            ForeColor = Color.FromArgb(70, 66, 58),
            Font = UiTheme.Mono(7f),
            BackColor = Color.Transparent,
            Location = new Point(20, 14),
        });

        _sidebar.Controls.Add(footer);
        _sidebar.Controls.Add(navHost);
        _sidebar.Controls.Add(brand);

        _sidebar.Paint += (_, e) =>
        {
            using var pen = new Pen(Color.FromArgb(40, UiTheme.Rail));
            e.Graphics.DrawLine(pen, _sidebar.Width - 1, 0, _sidebar.Width - 1, _sidebar.Height);
        };
    }

    private void SwitchNav(int idx)
    {
        _activeNav = idx;

        _pageLibrary.Visible = idx == 0;
        _pageTranscript.Visible = idx == 1;
        _pageSettings.Visible = idx == 2;

        for (var i = 0; i < 3; i++)
        {
            _navLabels[i].ForeColor = i == idx ? UiTheme.Cream : UiTheme.CreamMuted;
            _navLabels[i].Font = i == idx
                ? UiTheme.Editorial(9.5f, FontStyle.Bold)
                : UiTheme.Editorial(9.5f);
            _navIndicators[i].BackColor = i == idx ? UiTheme.Volt : Color.Transparent;
            _navLabels[i].Parent!.BackColor = i == idx
                ? Color.FromArgb(24, 24, 32)
                : Color.Transparent;
        }

        if (idx == 0)
            RefreshRecordingsList();

        AppLog.Debug("Nav active : {Nav}", idx switch
        {
            0 => "PRISES",
            1 => "TEXTE",
            _ => "RÉGLAGES",
        });
    }

    // ═══════════════════════════════════════════════════════════
    //  Page 2 — Library (recordings + playback)
    // ═══════════════════════════════════════════════════════════

    private void BuildLibraryPage()
    {
        _pageLibrary.Dock = DockStyle.Fill;
        _pageLibrary.BackColor = UiTheme.Ink;

        var pageHeader = new Panel { Dock = DockStyle.Top, Height = 44, BackColor = Color.Transparent };
        pageHeader.Controls.Add(new Label
        {
            Text = "AUJOURD'HUI",
            AutoSize = true,
            Location = new Point(18, 16),
            ForeColor = UiTheme.CreamMuted,
            Font = UiTheme.Mono(8f, FontStyle.Bold),
            BackColor = Color.Transparent,
        });

        var layout = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            RowCount = 2,
            Padding = new Padding(0, 0, 0, 10),
            BackColor = UiTheme.Ink,
        };
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 20));

        _recordingsPanel.Dock = DockStyle.Fill;
        _recordingsPanel.BackColor = UiTheme.Ink;
        _recordingsPanel.AutoScroll = true;
        _recordingsPanel.Paint += RecordingsPanel_Paint;
        _recordingsPanel.MouseClick += RecordingsPanel_MouseClick;
        _recordingsPanel.MouseMove += RecordingsPanel_MouseMove;
        _recordingsPanel.MouseLeave += (_, _) =>
        {
            if (_hoveredRecIdx != -1 || _hoveredBtn != -1)
            {
                _hoveredRecIdx = -1;
                _hoveredBtn = -1;
                _recordingsPanel.Invalidate();
            }
        };

        _progressPanel.Dock = DockStyle.Fill;
        _progressPanel.Margin = new Padding(18, 2, 18, 2);
        _progressPanel.Cursor = Cursors.Hand;
        _progressPanel.Paint += ProgressPanel_Paint;
        _progressPanel.MouseClick += ProgressPanel_Click;

        layout.Controls.Add(_recordingsPanel, 0, 0);
        layout.Controls.Add(_progressPanel, 0, 1);

        _pageLibrary.Controls.Add(layout);
        _pageLibrary.Controls.Add(pageHeader);
    }

    // ═══════════════════════════════════════════════════════════
    //  Page 3 — Settings
    // ═══════════════════════════════════════════════════════════

    private void BuildSettingsPage()
    {
        _pageSettings.Dock = DockStyle.Fill;
        _pageSettings.BackColor = UiTheme.Ink;

        var pageHeader = new Panel { Dock = DockStyle.Top, Height = 44, BackColor = Color.Transparent };
        pageHeader.Controls.Add(new Label
        {
            Text = "RÉGLAGES",
            AutoSize = true,
            Location = new Point(18, 16),
            ForeColor = UiTheme.CreamMuted,
            Font = UiTheme.Mono(8f, FontStyle.Bold),
            BackColor = Color.Transparent,
        });

        var layout = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            RowCount = 11,
            Padding = new Padding(18, 8, 18, 10),
            BackColor = UiTheme.Ink,
        };
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));       // 0: mic header
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));       // 1: combo
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 28));   // 2: spacer
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));       // 3: volume header
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));       // 4: slider
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 28));   // 5: spacer
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));       // 6: Mistral header
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));       // 7: Mistral hint
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));       // 8: clé API
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 16));   // 9: spacer
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));  // 10: logs + fill

        var lblMicSection = SectionHeader("ENTRÉE MICRO");

        _devices.DropDownStyle = ComboBoxStyle.DropDownList;
        _devices.Dock = DockStyle.Fill;
        _devices.Margin = new Padding(0, 6, 0, 0);
        _devices.FlatStyle = FlatStyle.Flat;
        _devices.BackColor = UiTheme.Ash;
        _devices.ForeColor = UiTheme.Cream;

        var lblVolSection = SectionHeader("VOLUME DE LECTURE");

        _volumeSlider.Minimum = 0;
        _volumeSlider.Maximum = 100;
        _volumeSlider.Value = 80;
        _volumeSlider.TickFrequency = 10;
        _volumeSlider.Dock = DockStyle.Fill;
        _volumeSlider.Height = 36;
        _volumeSlider.BackColor = UiTheme.Ink;
        _volumeSlider.Margin = new Padding(0, 6, 0, 0);
        _volumeSlider.Scroll += (_, _) =>
        {
            if (_waveOut != null) _waveOut.Volume = _volumeSlider.Value / 100f;
        };

        var lblMistralSection = SectionHeader("TRANSCRIPTION MISTRAL");
        var lblMistralHint = new Label
        {
            AutoSize = true,
            Text = "Laisser vide pour utiliser la variable d'environnement MISTRAL_API_KEY.",
            ForeColor = UiTheme.CreamMuted,
            Font = UiTheme.Editorial(8.5f),
            Margin = new Padding(0, 2, 0, 0),
            BackColor = Color.Transparent,
        };

        _mistralApiKey.Dock = DockStyle.Fill;
        _mistralApiKey.Margin = new Padding(0, 6, 0, 0);
        _mistralApiKey.Height = 32;
        _mistralApiKey.BorderStyle = BorderStyle.FixedSingle;
        _mistralApiKey.BackColor = UiTheme.Ash;
        _mistralApiKey.ForeColor = UiTheme.Cream;
        _mistralApiKey.Font = UiTheme.Mono(9f);
        _mistralApiKey.UseSystemPasswordChar = true;
        _mistralApiKey.TextChanged += (_, _) =>
        {
            TranscriptionConfig.ApiKeyOverride = string.IsNullOrWhiteSpace(_mistralApiKey.Text)
                ? null
                : _mistralApiKey.Text.Trim();
        };

        var logPanel = new FlowLayoutPanel
        {
            FlowDirection = FlowDirection.TopDown,
            Dock = DockStyle.Fill,
            WrapContents = false,
            BackColor = Color.Transparent,
        };
        var lblLogSection = SectionHeader("JOURNALISATION");
        var logPath = AppLog.FilePath ?? "(non initialisé)";
        var logDir = Path.GetDirectoryName(logPath) ?? logPath;
        var lblLogPath = new Label
        {
            AutoSize = true,
            Text = logDir,
            ForeColor = UiTheme.CreamMuted,
            Font = UiTheme.Mono(8.5f),
            Margin = new Padding(0, 8, 0, 0),
            BackColor = Color.Transparent,
            Cursor = Cursors.Hand,
        };
        lblLogPath.Click += (_, _) =>
        {
            if (Directory.Exists(logDir))
                Process.Start(new ProcessStartInfo { FileName = logDir, UseShellExecute = true });
        };
        logPanel.Controls.Add(lblLogSection);
        logPanel.Controls.Add(lblLogPath);

        layout.Controls.Add(lblMicSection, 0, 0);
        layout.Controls.Add(_devices, 0, 1);
        layout.Controls.Add(new Panel { BackColor = Color.Transparent }, 0, 2);
        layout.Controls.Add(lblVolSection, 0, 3);
        layout.Controls.Add(_volumeSlider, 0, 4);
        layout.Controls.Add(new Panel { BackColor = Color.Transparent }, 0, 5);
        layout.Controls.Add(lblMistralSection, 0, 6);
        layout.Controls.Add(lblMistralHint, 0, 7);
        layout.Controls.Add(_mistralApiKey, 0, 8);
        layout.Controls.Add(new Panel { BackColor = Color.Transparent }, 0, 9);
        layout.Controls.Add(logPanel, 0, 10);

        _pageSettings.Controls.Add(layout);
        _pageSettings.Controls.Add(pageHeader);
    }

    // ═══════════════════════════════════════════════════════════
    //  Page — Transcription temps réel
    // ═══════════════════════════════════════════════════════════

    private void BuildTranscriptPage()
    {
        _pageTranscript.Dock = DockStyle.Fill;
        _pageTranscript.Visible = false;
        _pageTranscript.BackColor = UiTheme.Ink;

        var pageHeader = new Panel { Dock = DockStyle.Top, Height = 44, BackColor = Color.Transparent };
        pageHeader.Controls.Add(new Label
        {
            Text = "TRANSCRIPTION",
            AutoSize = true,
            Location = new Point(18, 16),
            ForeColor = UiTheme.CreamMuted,
            Font = UiTheme.Mono(8f, FontStyle.Bold),
            BackColor = Color.Transparent,
        });

        var toolbar = new Panel
        {
            Dock = DockStyle.Top,
            Height = 48,
            Padding = new Padding(18, 8, 18, 8),
            BackColor = Color.Transparent,
        };
        var btnClear = new Button
        {
            Text = "Effacer",
            AutoSize = true,
            FlatStyle = FlatStyle.Flat,
            ForeColor = UiTheme.Cream,
            BackColor = UiTheme.Ash,
            Font = UiTheme.Display(9f, FontStyle.Bold),
            Cursor = Cursors.Hand,
            Padding = new Padding(14, 6, 14, 6),
        };
        btnClear.FlatAppearance.BorderSize = 0;
        btnClear.Click += (_, _) =>
        {
            _transcriptRtb.Clear();
            LiveTranscriptHub.ClearAll();
        };
        toolbar.Controls.Add(btnClear);

        var body = new Panel
        {
            Dock = DockStyle.Fill,
            Padding = new Padding(18, 0, 18, 18),
            BackColor = UiTheme.Ink,
        };

        _transcriptRtb.Dock = DockStyle.Fill;
        _transcriptRtb.ReadOnly = true;
        _transcriptRtb.BorderStyle = BorderStyle.None;
        _transcriptRtb.BackColor = Color.FromArgb(22, 22, 30);
        _transcriptRtb.ForeColor = UiTheme.Cream;
        _transcriptRtb.Font = UiTheme.Editorial(10.5f);
        _transcriptRtb.DetectUrls = false;
        _transcriptRtb.ScrollBars = RichTextBoxScrollBars.Vertical;
        _transcriptRtb.Margin = Padding.Empty;

        body.Controls.Add(_transcriptRtb);
        _pageTranscript.Controls.Add(body);
        _pageTranscript.Controls.Add(toolbar);
        _pageTranscript.Controls.Add(pageHeader);
    }

    private void OnTranscriptDelta(string chunk)
    {
        if (InvokeRequired)
        {
            BeginInvoke(() => OnTranscriptDelta(chunk));
            return;
        }

        _transcriptRtb.AppendText(chunk);
        _transcriptRtb.SelectionStart = _transcriptRtb.TextLength;
        _transcriptRtb.ScrollToCaret();
    }

    private void OnTranscriptReset()
    {
        if (InvokeRequired)
        {
            BeginInvoke(OnTranscriptReset);
            return;
        }

        _transcriptRtb.Clear();
    }

    private void OnTranscriptCompleted()
    {
        if (InvokeRequired)
        {
            BeginInvoke(OnTranscriptCompleted);
            return;
        }

        var prev = _transcriptRtb.ForeColor;
        _transcriptRtb.SelectionStart = _transcriptRtb.TextLength;
        _transcriptRtb.SelectionColor = UiTheme.CreamMuted;
        _transcriptRtb.AppendText(Environment.NewLine + "— fin de session —" + Environment.NewLine);
        _transcriptRtb.SelectionColor = prev;
        _transcriptRtb.SelectionStart = _transcriptRtb.TextLength;
        _transcriptRtb.ScrollToCaret();
    }

    private void OnTranscriptError(string message)
    {
        if (InvokeRequired)
        {
            BeginInvoke(() => OnTranscriptError(message));
            return;
        }

        var prev = _transcriptRtb.ForeColor;
        _transcriptRtb.SelectionStart = _transcriptRtb.TextLength;
        _transcriptRtb.SelectionColor = UiTheme.Coral;
        _transcriptRtb.AppendText(Environment.NewLine + "Erreur : " + message + Environment.NewLine);
        _transcriptRtb.SelectionColor = prev;
        _transcriptRtb.SelectionStart = _transcriptRtb.TextLength;
        _transcriptRtb.ScrollToCaret();
    }

    // ═══════════════════════════════════════════════════════════
    //  Devices
    // ═══════════════════════════════════════════════════════════

    private void PopulateDevices()
    {
        _devices.Items.Clear();
        for (var i = 0; i < WaveIn.DeviceCount; i++)
        {
            var name = WaveIn.GetCapabilities(i).ProductName;
            _devices.Items.Add(name);
            AppLog.Debug("Périphérique audio #{Index} : {Device}", i, name);
        }

        if (_devices.Items.Count == 0)
        {
            _devices.Items.Add("(aucun micro détecté)");
            AppLog.Warn("Aucun périphérique d'entrée audio détecté");
        }
        else
        {
            _devices.SelectedIndex = 0;
            AppLog.Info("{Count} périphérique(s) audio détecté(s)", _devices.Items.Count);
        }
    }

    // ═══════════════════════════════════════════════════════════
    //  Playback
    // ═══════════════════════════════════════════════════════════

    private void PlayRecording(int idx)
    {
        if (idx < 0 || idx >= _recordings.Count) return;
        var item = _recordings[idx];
        if (!File.Exists(item.FilePath)) return;

        StopPlayback();
        _selectedRecIdx = idx;
        _playingRecIdx = idx;
        try
        {
            _reader = new AudioFileReader(item.FilePath);
            _waveOut = new WaveOutEvent();
            _waveOut.Volume = _volumeSlider.Value / 100f;
            _waveOut.PlaybackStopped += WaveOut_PlaybackStopped;
            _waveOut.Init(_reader);
            _waveOut.Play();
            _isPlaying = true;
            _recordingsPanel.Invalidate();

            AppLog.Info("Lecture démarrée — {File}, durée {Duration}",
                Path.GetFileName(item.FilePath), _reader.TotalTime);
        }
        catch (Exception ex)
        {
            AppLog.Error("Échec de la lecture audio", ex);
            StopPlayback();
            _isPlaying = false;
            MessageBox.Show(this, ex.Message, "Lecture", MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
    }

    private void StopPlaybackInline()
    {
        StopPlayback();
        _isPlaying = false;
        _playingRecIdx = -1;
        _progressPanel.Invalidate();
        _recordingsPanel.Invalidate();
    }

    private void WaveOut_PlaybackStopped(object? sender, StoppedEventArgs e)
    {
        void End()
        {
            StopPlayback();
            _isPlaying = false;
            _playingRecIdx = -1;
            _progressPanel.Invalidate();
            _recordingsPanel.Invalidate();
        }

        if (InvokeRequired) BeginInvoke(End);
        else End();
    }

    private void StopPlayback()
    {
        try { _waveOut?.Stop(); } catch { /* ignore */ }
        _waveOut?.Dispose();
        _waveOut = null;
        _reader?.Dispose();
        _reader = null;
    }

    private void ProgressPanel_Click(object? sender, MouseEventArgs e)
    {
        if (_reader == null || !_isPlaying) return;
        var ratio = Math.Clamp((float)e.X / Math.Max(1, _progressPanel.Width), 0f, 1f);
        try { _reader.CurrentTime = TimeSpan.FromSeconds(ratio * _reader.TotalTime.TotalSeconds); }
        catch { /* ignore */ }
        _progressPanel.Invalidate();
    }

    // ═══════════════════════════════════════════════════════════
    //  Recordings list (custom-drawn with inline buttons)
    // ═══════════════════════════════════════════════════════════

    private void RefreshRecordingsList(string? selectPath = null)
    {
        _recordings.Clear();
        _selectedRecIdx = -1;
        if (!Directory.Exists(NotesDirectory))
        {
            _recordingsPanel.Invalidate();
            return;
        }

        var files = Directory.GetFiles(NotesDirectory, "*.wav")
            .OrderByDescending(File.GetCreationTime)
            .ToArray();

        for (var i = 0; i < files.Length; i++)
        {
            _recordings.Add(new RecordingItem(files[i]));
            if (selectPath != null && files[i].Equals(selectPath, StringComparison.OrdinalIgnoreCase))
                _selectedRecIdx = i;
        }

        if (_selectedRecIdx < 0 && _recordings.Count > 0)
            _selectedRecIdx = 0;

        _recordingsPanel.AutoScrollMinSize = new Size(0, _recordings.Count * RowHeight);
        _recordingsPanel.Invalidate();
    }

    private void DeleteRecording(int idx)
    {
        if (idx < 0 || idx >= _recordings.Count) return;
        var item = _recordings[idx];
        var name = Path.GetFileName(item.FilePath);

        if (MessageBox.Show(this,
                $"Supprimer « {name} » ?",
                "Confirmer",
                MessageBoxButtons.YesNo, MessageBoxIcon.Warning) != DialogResult.Yes)
            return;

        if (_isPlaying && _playingRecIdx == idx)
        {
            StopPlayback();
            _isPlaying = false;
            _playingRecIdx = -1;
        }

        try
        {
            File.Delete(item.FilePath);
            AppLog.Info("Fichier supprimé : {File}", name);
        }
        catch (Exception ex)
        {
            AppLog.Error("Échec de la suppression de {File}", ex);
            MessageBox.Show(this, ex.Message, "Erreur", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }

        RefreshRecordingsList();
    }

    private Rectangle GetRowBounds(int idx)
    {
        var scrollY = _recordingsPanel.AutoScrollPosition.Y;
        return new Rectangle(0, idx * RowHeight + scrollY, _recordingsPanel.ClientSize.Width, RowHeight);
    }

    private Rectangle GetPlayBtnRect(Rectangle row)
    {
        var x = row.Right - InlineBtnSize * 3 - 22;
        var y = row.Top + (row.Height - InlineBtnSize) / 2;
        return new Rectangle(x, y, InlineBtnSize, InlineBtnSize);
    }

    private Rectangle GetStopBtnRect(Rectangle row)
    {
        var x = row.Right - InlineBtnSize * 2 - 15;
        var y = row.Top + (row.Height - InlineBtnSize) / 2;
        return new Rectangle(x, y, InlineBtnSize, InlineBtnSize);
    }

    private Rectangle GetDeleteBtnRect(Rectangle row)
    {
        var x = row.Right - InlineBtnSize - 8;
        var y = row.Top + (row.Height - InlineBtnSize) / 2;
        return new Rectangle(x, y, InlineBtnSize, InlineBtnSize);
    }

    private void RecordingsPanel_Paint(object? sender, PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;

        using var bgBrush = new SolidBrush(UiTheme.Ink);
        g.FillRectangle(bgBrush, _recordingsPanel.ClientRectangle);

        if (_recordings.Count == 0)
        {
            TextRenderer.DrawText(g, "Aucun enregistrement.",
                UiTheme.Editorial(10f, FontStyle.Italic),
                _recordingsPanel.ClientRectangle,
                UiTheme.CreamMuted,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
            return;
        }

        var timeFont = UiTheme.Mono(8.5f);
        var nameFont = UiTheme.Editorial(9.5f);
        var durFont = UiTheme.Mono(8f);
        var iconFont = UiTheme.Display(11f, FontStyle.Bold);

        for (var i = 0; i < _recordings.Count; i++)
        {
            var row = GetRowBounds(i);
            if (row.Bottom < 0 || row.Top > _recordingsPanel.ClientSize.Height)
                continue;

            var selected = i == _selectedRecIdx;
            var hovered = i == _hoveredRecIdx;

            if (selected || hovered)
            {
                using var rowBg = new SolidBrush(
                    selected ? Color.FromArgb(26, 26, 36) :
                    Color.FromArgb(22, 22, 30));
                g.FillRectangle(rowBg, row);
            }

            if (selected)
            {
                using var accent = new SolidBrush(UiTheme.Volt);
                g.FillRectangle(accent, row.Left, row.Top + 8, 3, row.Height - 16);
            }

            using var sep = new Pen(Color.FromArgb(18, UiTheme.Rail));
            g.DrawLine(sep, row.Left + 18, row.Bottom - 1, row.Right - 18, row.Bottom - 1);

            var rec = _recordings[i];

            var timeRect = new Rectangle(row.Left + 18, row.Top, 60, row.Height);
            TextRenderer.DrawText(g, rec.TimeStamp, timeFont, timeRect,
                Color.FromArgb(120, 114, 102),
                TextFormatFlags.VerticalCenter | TextFormatFlags.Left);

            var nameEnd = row.Right - InlineBtnSize * 3 - 34;
            var nameRect = new Rectangle(row.Left + 84, row.Top, nameEnd - row.Left - 84, row.Height);
            TextRenderer.DrawText(g, rec.DisplayName, nameFont, nameRect,
                selected ? UiTheme.Cream : Color.FromArgb(210, 200, 186),
                TextFormatFlags.VerticalCenter | TextFormatFlags.Left | TextFormatFlags.EndEllipsis);

            var playRect = GetPlayBtnRect(row);
            var stopRect = GetStopBtnRect(row);
            var delRect = GetDeleteBtnRect(row);

            var isPlayingThis = _isPlaying && _playingRecIdx == i;
            var playHover = hovered && _hoveredBtn == 0;
            var stopHover = hovered && _hoveredBtn == 1;
            var delHover = hovered && _hoveredBtn == 2;

            if (hovered || isPlayingThis)
            {
                if (playHover)
                {
                    using var pbg = new SolidBrush(Color.FromArgb(34, 44, 20));
                    g.FillRectangle(pbg, playRect);
                }
                TextRenderer.DrawText(g, "▶", iconFont, playRect,
                    isPlayingThis ? UiTheme.Volt : (playHover ? UiTheme.Volt : UiTheme.VoltDim),
                    TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);

                if (stopHover && isPlayingThis)
                {
                    using var sbg = new SolidBrush(Color.FromArgb(30, 30, 40));
                    g.FillRectangle(sbg, stopRect);
                }
                TextRenderer.DrawText(g, "■", iconFont, stopRect,
                    isPlayingThis ? (stopHover ? UiTheme.Cream : UiTheme.CreamMuted) : Color.FromArgb(44, 44, 54),
                    TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);

                if (delHover)
                {
                    using var dbg = new SolidBrush(Color.FromArgb(50, 18, 16));
                    g.FillRectangle(dbg, delRect);
                }
                TextRenderer.DrawText(g, "✕", iconFont, delRect,
                    delHover ? UiTheme.Coral : Color.FromArgb(80, 76, 68),
                    TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
            }
            else
            {
                var durRect = new Rectangle(row.Right - 62, row.Top, 52, row.Height);
                TextRenderer.DrawText(g, rec.Duration, durFont, durRect,
                    Color.FromArgb(90, 86, 78),
                    TextFormatFlags.VerticalCenter | TextFormatFlags.Right);
            }
        }
    }

    private void RecordingsPanel_MouseClick(object? sender, MouseEventArgs e)
    {
        var scrollY = _recordingsPanel.AutoScrollPosition.Y;
        var idx = (e.Y - scrollY) / RowHeight;
        if (idx < 0 || idx >= _recordings.Count) return;

        _selectedRecIdx = idx;

        var row = GetRowBounds(idx);
        var playRect = GetPlayBtnRect(row);
        var stopRect = GetStopBtnRect(row);
        var delRect = GetDeleteBtnRect(row);

        if (playRect.Contains(e.Location))
            PlayRecording(idx);
        else if (stopRect.Contains(e.Location) && _isPlaying && _playingRecIdx == idx)
            StopPlaybackInline();
        else if (delRect.Contains(e.Location))
            DeleteRecording(idx);

        _recordingsPanel.Invalidate();
    }

    private void RecordingsPanel_MouseMove(object? sender, MouseEventArgs e)
    {
        var scrollY = _recordingsPanel.AutoScrollPosition.Y;
        var idx = (e.Y - scrollY) / RowHeight;

        var newHovered = (idx >= 0 && idx < _recordings.Count) ? idx : -1;
        var newBtn = -1;

        if (newHovered >= 0)
        {
            var row = GetRowBounds(newHovered);
            if (GetPlayBtnRect(row).Contains(e.Location))
                newBtn = 0;
            else if (GetStopBtnRect(row).Contains(e.Location))
                newBtn = 1;
            else if (GetDeleteBtnRect(row).Contains(e.Location))
                newBtn = 2;

            _recordingsPanel.Cursor = newBtn >= 0 ? Cursors.Hand : Cursors.Default;
        }
        else
        {
            _recordingsPanel.Cursor = Cursors.Default;
        }

        if (newHovered != _hoveredRecIdx || newBtn != _hoveredBtn)
        {
            _hoveredRecIdx = newHovered;
            _hoveredBtn = newBtn;
            _recordingsPanel.Invalidate();
        }
    }

    // ═══════════════════════════════════════════════════════════
    //  Clock / painting
    // ═══════════════════════════════════════════════════════════

    private void Clock_Tick(object? sender, EventArgs e)
    {
        if (_isPlaying && _reader != null)
        {
            try { _progressPanel.Invalidate(); }
            catch { /* reader disposed between checks */ }
        }
    }

    private void ProgressPanel_Paint(object? sender, PaintEventArgs e)
    {
        var g = e.Graphics;
        var r = _progressPanel.ClientRectangle;

        using (var bg = new SolidBrush(Color.FromArgb(26, 26, 34)))
            g.FillRectangle(bg, r);

        if (_reader == null || _reader.TotalTime.TotalSeconds < 0.1) return;

        var ratio = Math.Clamp(
            (float)(_reader.CurrentTime.TotalSeconds / _reader.TotalTime.TotalSeconds), 0f, 1f);
        var w = (int)(r.Width * ratio);
        if (w < 1) return;

        using var fill = new SolidBrush(UiTheme.Volt);
        g.FillRectangle(fill, r.Left, r.Top + 4, w, r.Height - 8);

        using var head = new SolidBrush(UiTheme.Cream);
        g.FillEllipse(head, r.Left + w - 5, r.Top + (r.Height - 10) / 2, 10, 10);
    }

    // ═══════════════════════════════════════════════════════════
    //  Cleanup
    // ═══════════════════════════════════════════════════════════

    private void OnFormClosing(object? sender, FormClosingEventArgs e)
    {
        AppLog.Debug("Fermeture de la bibliothèque vocale");
        LiveTranscriptHub.TextAppended -= OnTranscriptDelta;
        LiveTranscriptHub.SessionReset -= OnTranscriptReset;
        LiveTranscriptHub.TranscriptionCompleted -= OnTranscriptCompleted;
        LiveTranscriptHub.TranscriptionError -= OnTranscriptError;
        _clock.Stop();
        _clock.Dispose();
        StopPlayback();
    }

    // ═══════════════════════════════════════════════════════════
    //  Helpers
    // ═══════════════════════════════════════════════════════════

    private static Label Lbl(string text, Color fg, Font? font = null, Padding? margin = null)
    {
        return new Label
        {
            AutoSize = true,
            Text = text,
            ForeColor = fg,
            Font = font ?? UiTheme.Editorial(9.5f),
            BackColor = Color.Transparent,
            Margin = margin ?? Padding.Empty,
        };
    }

    private static Label SectionHeader(string text)
    {
        return new Label
        {
            AutoSize = true,
            Text = text,
            ForeColor = UiTheme.Volt,
            Font = UiTheme.Mono(8f, FontStyle.Bold),
            BackColor = Color.Transparent,
            Margin = new Padding(0, 4, 0, 0),
        };
    }

    // ═══════════════════════════════════════════════════════════
    //  Nested types
    // ═══════════════════════════════════════════════════════════

    private sealed class RecordingItem
    {
        public string FilePath { get; }
        public string DisplayName { get; }
        public string Duration { get; }
        public string TimeStamp { get; }

        public RecordingItem(string filePath)
        {
            FilePath = filePath;
            DisplayName = Path.GetFileNameWithoutExtension(filePath);
            TimeStamp = File.GetCreationTime(filePath).ToString("HH:mm");
            var dur = "--:--";
            try
            {
                using var r = new WaveFileReader(filePath);
                var t = r.TotalTime;
                dur = $"{(int)t.TotalMinutes:00}:{t.Seconds:00}";
            }
            catch { /* ignore */ }
            Duration = dur;
        }
    }

    private sealed class BufferedPanel : Panel
    {
        public BufferedPanel()
        {
            SetStyle(
                ControlStyles.AllPaintingInWmPaint |
                ControlStyles.UserPaint |
                ControlStyles.OptimizedDoubleBuffer, true);
        }
    }
}
