namespace CtrlPModal;

partial class Form1
{
    private System.ComponentModel.IContainer components = null;

    private Label labelInfo;
    private Button buttonQuit;
    private Panel panelShell;

    protected override void Dispose(bool disposing)
    {
        if (disposing && components != null)
            components.Dispose();
        base.Dispose(disposing);
    }

    private void InitializeComponent()
    {
        labelInfo = new Label();
        buttonQuit = new Button();
        panelShell = new Panel();
        panelShell.SuspendLayout();
        SuspendLayout();
        //
        // panelShell
        //
        panelShell.BackColor = UiTheme.Ink;
        panelShell.Dock = DockStyle.Fill;
        panelShell.Padding = new Padding(20, 18, 20, 14);
        panelShell.Controls.Add(labelInfo);
        panelShell.Controls.Add(buttonQuit);
        //
        // labelInfo
        //
        labelInfo.AutoSize = false;
        labelInfo.Dock = DockStyle.Fill;
        labelInfo.Font = UiTheme.Editorial(10.2f);
        labelInfo.ForeColor = UiTheme.Cream;
        labelInfo.BackColor = Color.Transparent;
        labelInfo.Padding = new Padding(4, 8, 4, 12);
        labelInfo.Text =
            "Station d’écoute : raccourci global Ctrl + Win.\n" +
            "Chaque pression ouvre la cabine vocale (note audio).\n\n" +
            "Fermez cette fenêtre pour libérer le raccourci.";
        labelInfo.TextAlign = ContentAlignment.TopCenter;
        //
        // buttonQuit
        //
        buttonQuit.Dock = DockStyle.Bottom;
        buttonQuit.FlatStyle = FlatStyle.Flat;
        buttonQuit.FlatAppearance.BorderSize = 0;
        buttonQuit.Margin = new Padding(0, 10, 0, 0);
        buttonQuit.Size = new Size(416, 44);
        buttonQuit.Text = "Éteindre la station";
        buttonQuit.Cursor = Cursors.Hand;
        buttonQuit.BackColor = UiTheme.Coral;
        buttonQuit.ForeColor = UiTheme.Void;
        buttonQuit.Font = UiTheme.Display(9.5f, FontStyle.Bold);
        buttonQuit.UseVisualStyleBackColor = false;
        buttonQuit.MouseEnter += (_, _) => buttonQuit.BackColor = UiTheme.CoralHover;
        buttonQuit.MouseLeave += (_, _) => buttonQuit.BackColor = UiTheme.Coral;
        buttonQuit.Click += (_, _) => Close();
        //
        // Form1
        //
        AutoScaleDimensions = new SizeF(8F, 20F);
        AutoScaleMode = AutoScaleMode.Font;
        BackColor = UiTheme.Void;
        ClientSize = new Size(460, 248);
        Controls.Add(panelShell);
        MinimumSize = new Size(380, 220);
        StartPosition = FormStartPosition.CenterScreen;
        Text = "Ctrl + Win — station";
        panelShell.ResumeLayout(false);
        ResumeLayout(false);
    }
}
