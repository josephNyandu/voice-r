namespace CtrlPModal;

/// <summary>
/// Mono 16-bit PCM 44100 Hz → 16 kHz (interpolation linéaire), sortie par blocs.
/// </summary>
internal sealed class MonoLinearResampler44100To16000
{
    private readonly List<short> _pending = new();
    private double _readPos;

    public void Reset()
    {
        _pending.Clear();
        _readPos = 0;
    }

    public void AddPcm16Le(ReadOnlySpan<byte> pcm441)
    {
        for (var i = 0; i + 1 < pcm441.Length; i += 2)
        {
            var s = (short)(pcm441[i] | (pcm441[i + 1] << 8));
            _pending.Add(s);
        }
    }

    /// <summary>Duplique le dernier échantillon pour permettre l'interpolation en fin de flux.</summary>
    public void PadEndForFlush()
    {
        if (_pending.Count == 0) return;
        var last = _pending[^1];
        for (var i = 0; i < 128; i++)
            _pending.Add(last);
    }

    /// <summary>
    /// Remplit <paramref name="dst"/> (PCM s16le mono 16 kHz). Retourne le nombre d'octets écrits.
    /// </summary>
    public int TryTakePcm16Le16000(Span<byte> dst, bool endOfStream)
    {
        const double Ratio = 44100.0 / 16000.0;
        var outSamples = dst.Length / 2;
        var written = 0;
        for (var o = 0; o < outSamples; o++)
        {
            var pos = _readPos;
            var i0 = (int)Math.Floor(pos);
            var frac = pos - i0;
            if (i0 + 1 >= _pending.Count)
            {
                if (!endOfStream)
                    break;
                if (_pending.Count == 0)
                    break;
                if (i0 >= _pending.Count)
                    i0 = _pending.Count - 1;
                var last = _pending[i0];
                BitConverter.TryWriteBytes(dst.Slice(written, 2), last);
                written += 2;
                _readPos = _pending.Count;
                continue;
            }

            var s0 = _pending[i0];
            var s1 = _pending[i0 + 1];
            var v = (1 - frac) * s0 + frac * s1;
            var sample = (short)Math.Clamp((int)Math.Round(v), short.MinValue, short.MaxValue);
            BitConverter.TryWriteBytes(dst.Slice(written, 2), sample);
            written += 2;
            _readPos += Ratio;
        }

        PruneConsumed();
        return written;
    }

    private void PruneConsumed()
    {
        var drop = (int)Math.Floor(_readPos);
        if (drop <= 0) return;
        if (drop >= _pending.Count)
        {
            _pending.Clear();
            _readPos = 0;
            return;
        }

        _pending.RemoveRange(0, drop);
        _readPos -= drop;
    }
}
