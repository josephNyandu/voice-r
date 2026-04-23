using System.Net.WebSockets;
using System.Text;
using System.Text.Json;
using System.Threading.Channels;

namespace CtrlPModal;

/// <summary>
/// Client WebSocket pour <c>/v1/audio/transcriptions/realtime</c> (Mistral, modèle Voxtral realtime).
/// </summary>
internal sealed class MistralRealtimeTranscriber : IAsyncDisposable
{
    private const string Model = "voxtral-mini-transcribe-realtime-2602";

    private readonly Channel<byte[]> _outgoing = Channel.CreateUnbounded<byte[]>(
        new UnboundedChannelOptions { SingleReader = true, SingleWriter = false });

    private ClientWebSocket? _ws;
    private CancellationTokenSource? _runCts;
    private Task? _receiveTask;
    private Task? _sendTask;
    private volatile bool _started;

    public bool IsRunning => _started && _ws?.State == WebSocketState.Open;

    public async Task StartAsync(string apiKey, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(apiKey))
            throw new ArgumentException("Clé API vide.", nameof(apiKey));

        await DisposeAsync().ConfigureAwait(false);

        _runCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        var ct = _runCts.Token;

        _ws = new ClientWebSocket();
        _ws.Options.SetRequestHeader("Authorization", "Bearer " + apiKey.Trim());

        var uri = new Uri(
            "wss://api.mistral.ai/v1/audio/transcriptions/realtime?model=" + Uri.EscapeDataString(Model));

        await _ws.ConnectAsync(uri, ct).ConfigureAwait(false);

        await WaitSessionCreatedAsync(_ws, ct).ConfigureAwait(false);

        const string update = "{\"type\":\"session.update\",\"session\":{\"audio_format\":{\"encoding\":\"pcm_s16le\",\"sample_rate\":16000}}}";
        await SendUtf8Async(_ws, update, ct).ConfigureAwait(false);

        _receiveTask = Task.Run(() => ReceiveLoopAsync(_ws), CancellationToken.None);
        _sendTask = Task.Run(() => SendLoopAsync(_ws, _runCts.Token), CancellationToken.None);
        _started = true;
    }

    public void EnqueuePcm16Le16k(byte[] chunk)
    {
        if (!_started || chunk.Length == 0) return;
        _outgoing.Writer.TryWrite(chunk);
    }

    /// <summary>Termine l'envoi audio, envoie flush/end et attend les tâches réseau.</summary>
    public async Task DrainAndStopAsync()
    {
        if (!_started) return;
        _outgoing.Writer.TryComplete();
        try
        {
            if (_sendTask != null)
                await _sendTask.ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            AppLog.Debug("SendLoop fin : {Msg}", ex.Message);
        }

        if (_receiveTask != null)
        {
            var finished = await Task.WhenAny(_receiveTask, Task.Delay(15000)).ConfigureAwait(false);
            if (finished != _receiveTask)
                AppLog.Warn("Délai dépassé en attendant la fin de la transcription Mistral.");
        }

        try { _runCts?.Cancel(); } catch { /* ignore */ }
    }

    public async ValueTask DisposeAsync()
    {
        _started = false;
        _outgoing.Writer.TryComplete();
        try { _runCts?.Cancel(); } catch { /* ignore */ }

        try
        {
            if (_sendTask != null)
                await _sendTask.ConfigureAwait(false);
        }
        catch { /* ignore */ }

        try
        {
            if (_receiveTask != null)
                await _receiveTask.ConfigureAwait(false);
        }
        catch { /* ignore */ }

        if (_ws != null)
        {
            try
            {
                if (_ws.State == WebSocketState.Open || _ws.State == WebSocketState.CloseReceived)
                    await _ws.CloseAsync(WebSocketCloseStatus.NormalClosure, "", CancellationToken.None)
                        .ConfigureAwait(false);
            }
            catch { /* ignore */ }

            _ws.Dispose();
            _ws = null;
        }

        _runCts?.Dispose();
        _runCts = null;
        _sendTask = null;
        _receiveTask = null;

        while (_outgoing.Reader.TryRead(out _)) { /* abandon */ }
    }

    private static async Task WaitSessionCreatedAsync(ClientWebSocket ws, CancellationToken ct)
    {
        while (!ct.IsCancellationRequested)
        {
            var msg = await ReceiveFullTextMessageAsync(ws, ct).ConfigureAwait(false);
            using var doc = JsonDocument.Parse(msg);
            var root = doc.RootElement;
            if (!root.TryGetProperty("type", out var typeEl))
                continue;
            var type = typeEl.GetString();
            if (type == "session.created")
                return;
            if (type == "error")
                throw new InvalidOperationException(FormatError(root));
        }

        throw new OperationCanceledException();
    }

    private static string FormatError(JsonElement root)
    {
        try
        {
            if (root.TryGetProperty("error", out var err) && err.ValueKind == JsonValueKind.Object)
            {
                if (err.TryGetProperty("message", out var msg))
                {
                    if (msg.ValueKind == JsonValueKind.String)
                        return msg.GetString() ?? "Erreur API";
                    if (msg.ValueKind == JsonValueKind.Object &&
                        msg.TryGetProperty("detail", out var d) &&
                        d.ValueKind == JsonValueKind.String)
                        return d.GetString() ?? "Erreur API";
                }
            }
        }
        catch { /* ignore */ }

        return "Erreur temps réel Mistral.";
    }

    private static async Task ReceiveLoopAsync(ClientWebSocket ws)
    {
        try
        {
            while (ws.State == WebSocketState.Open)
            {
                string msg;
                try
                {
                    msg = await ReceiveFullTextMessageAsync(ws, CancellationToken.None).ConfigureAwait(false);
                }
                catch (WebSocketException)
                {
                    break;
                }

                using var doc = JsonDocument.Parse(msg);
                var root = doc.RootElement;
                if (!root.TryGetProperty("type", out var typeEl))
                    continue;
                var type = typeEl.GetString();
                switch (type)
                {
                    case "transcription.text.delta":
                        if (root.TryGetProperty("text", out var tx) &&
                            tx.ValueKind == JsonValueKind.String)
                        {
                            var piece = tx.GetString();
                            if (!string.IsNullOrEmpty(piece))
                                LiveTranscriptHub.Append(piece);
                        }

                        break;
                    case "transcription.done":
                        LiveTranscriptHub.ReportDone();
                        return;
                    case "error":
                        LiveTranscriptHub.ReportError(FormatError(root));
                        return;
                }
            }
        }
        catch (Exception ex)
        {
            AppLog.Error("Réception transcription Mistral", ex);
            LiveTranscriptHub.ReportError(ex.Message);
        }
    }

    private async Task SendLoopAsync(ClientWebSocket ws, CancellationToken ct)
    {
        try
        {
            await foreach (var chunk in _outgoing.Reader.ReadAllAsync(ct).ConfigureAwait(false))
            {
                if (chunk.Length == 0)
                    continue;
                if (ws.State != WebSocketState.Open)
                    break;
                var b64 = Convert.ToBase64String(chunk);
                var json = "{\"type\":\"input_audio.append\",\"audio\":\"" + b64 + "\"}";
                await SendUtf8Async(ws, json, ct).ConfigureAwait(false);
            }
        }
        catch (OperationCanceledException) { /* fin normale */ }
        catch (ChannelClosedException) { /* ok */ }
        catch (Exception ex)
        {
            AppLog.Error("Envoi audio transcription Mistral", ex);
            LiveTranscriptHub.ReportError(ex.Message);
        }

        try
        {
            if (ws.State == WebSocketState.Open)
            {
                await SendUtf8Async(ws, "{\"type\":\"input_audio.flush\"}", CancellationToken.None)
                    .ConfigureAwait(false);
                await SendUtf8Async(ws, "{\"type\":\"input_audio.end\"}", CancellationToken.None)
                    .ConfigureAwait(false);
            }
        }
        catch (Exception ex)
        {
            AppLog.Debug("Flush/end WS : {Msg}", ex.Message);
        }
    }

    private static async Task SendUtf8Async(ClientWebSocket ws, string text, CancellationToken ct)
    {
        var bytes = Encoding.UTF8.GetBytes(text);
        await ws.SendAsync(bytes.AsMemory(), WebSocketMessageType.Text, endOfMessage: true, ct)
            .ConfigureAwait(false);
    }

    private static async Task<string> ReceiveFullTextMessageAsync(ClientWebSocket ws, CancellationToken ct)
    {
        var rented = new byte[65536];
        using var ms = new MemoryStream();
        ValueWebSocketReceiveResult r;
        do
        {
            r = await ws.ReceiveAsync(rented.AsMemory(), ct).ConfigureAwait(false);
            if (r.MessageType == WebSocketMessageType.Close)
                throw new WebSocketException(WebSocketError.ConnectionClosedPrematurely);
            ms.Write(rented, 0, r.Count);
        } while (!r.EndOfMessage);

        return Encoding.UTF8.GetString(ms.GetBuffer(), 0, (int)ms.Length);
    }
}
