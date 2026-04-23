namespace CtrlPModal;

static class Program
{
    [STAThread]
    static void Main()
    {
        ApplicationConfiguration.Initialize();
        AppLog.Init();
        AppLog.Info("Démarrage de l'application.");

        Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);
        Application.ThreadException += (_, e) =>
        {
            AppLog.Error("Exception sur le fil UI (ThreadException).", e.Exception);
            try
            {
                MessageBox.Show(
                    $"Une erreur s'est produite. Détails enregistrés dans le fichier journal :\n\n{AppLog.FilePath}\n\n{e.Exception.Message}",
                    "CtrlPModal — erreur",
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Error);
            }
            catch
            {
                /* ignore */
            }
        };

        AppDomain.CurrentDomain.UnhandledException += (_, e) =>
        {
            var ex = e.ExceptionObject as Exception;
            AppLog.Error("Exception non gérée (AppDomain).", ex);
        };

        Application.Run(new Form1());
        AppLog.Info("Arrêt normal.");
        AppLog.CloseAndFlush();
    }
}
