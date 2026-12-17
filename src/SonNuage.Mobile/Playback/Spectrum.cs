namespace SonNuage.Mobile.Playback;

/// <summary>Son capté par l'analyseur d'Android, réduit à ce que dessine le visualiseur.</summary>
public static class Spectrum
{
    private const double LowHz = 40;
    private const double HighHz = 14_000;

    /// <param name="fft">Format de <c>Visualizer.getFft</c> : parties réelle et imaginaire signées, une paire par fréquence.</param>
    /// <param name="wave">Onde, 8 bits non signés.</param>
    /// <param name="sampleRate">En hertz.</param>
    /// <param name="bands">Niveaux du grave à l'aigu, répartis comme l'oreille (échelle logarithmique).</param>
    public static void Write(ReadOnlySpan<byte> fft, ReadOnlySpan<byte> wave, int sampleRate, Span<byte> bands, Span<byte> points)
    {
        var bins = fft.Length / 2;
        var step = (double)sampleRate / fft.Length;
        for (var b = 0; b < bands.Length; b++)
        {
            var from = (int)(LowHz * Math.Pow(HighHz / LowHz, (double)b / bands.Length) / step);
            var to = (int)(LowHz * Math.Pow(HighHz / LowHz, (double)(b + 1) / bands.Length) / step);
            from = Math.Clamp(from, 1, bins - 1);
            to = Math.Clamp(to, from, bins - 1);
            var loudest = 0.0;
            for (var i = from; i <= to; i++)
            {
                var re = (sbyte)fft[2 * i];
                var im = (sbyte)fft[2 * i + 1];
                loudest = Math.Max(loudest, Math.Sqrt(re * re + im * im));
            }
            // Les aigus portent bien moins d'énergie : on les relève un peu.
            var db = 20 * Math.Log10(1 + loudest * (1 + 2.0 * b / bands.Length));
            bands[b] = (byte)Math.Clamp(db / 44 * 255, 0, 255);
        }
        for (var i = 0; i < points.Length; i++) points[i] = wave[i * wave.Length / points.Length];
    }
}
