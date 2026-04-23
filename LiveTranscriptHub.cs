namespace CtrlPModal;

/// <summary>
/// Diffuse le texte temps réel vers l'onglet Transcription (thread-safe).
/// </summary>
internal static class LiveTranscriptHub
{
    private static readonly object Gate = new();
    private static string _buffer = "";

    public static event Action<string>? TextAppended;
    public static event Action? SessionReset;
    public static event Action? TranscriptionCompleted;
    public static event Action<string>? TranscriptionError;

    public static string CurrentText
    {
        get { lock (Gate) return _buffer; }
    }

    public static void BeginNewSession()
    {
        lock (Gate) _buffer = "";
        Raise(SessionReset);
    }

    public static void ClearAll()
    {
        lock (Gate) _buffer = "";
        Raise(SessionReset);
    }

    public static void Append(string chunk)
    {
        if (string.IsNullOrEmpty(chunk)) return;
        lock (Gate) _buffer += chunk;
        Raise(TextAppended, chunk);
    }

    public static void ReportDone()
    {
        Raise(TranscriptionCompleted);
    }

    public static void ReportError(string message)
    {
        Raise(TranscriptionError, message);
    }

    private static void Raise(Action? evt)
    {
        if (evt == null) return;
        try { evt(); }
        catch (Exception ex) { AppLog.Debug("LiveTranscriptHub listener: {Msg}", ex.Message); }
    }

    private static void Raise(Action<string>? evt, string arg)
    {
        if (evt == null) return;
        try { evt(arg); }
        catch (Exception ex) { AppLog.Debug("LiveTranscriptHub listener: {Msg}", ex.Message); }
    }
}
