using SonNuage.Mobile.Playback;

namespace SonNuage.Mobile.Tests;

public sealed class SpectrumTests
{
    private const int Rate = 48_000;

    [Theory]
    [InlineData(100, 0, 16)]
    [InlineData(1_000, 30, 40)]
    [InlineData(10_000, 56, 64)]
    public void A_note_raises_the_bands_at_its_pitch_only(int hertz, int from, int to)
    {
        var fft = new byte[1024];
        fft[2 * (int)Math.Round(hertz * 1024.0 / Rate)] = 100;
        var bands = new byte[64];

        Spectrum.Write(fft, new byte[1024], Rate, bands, new byte[128]);

        var raised = Enumerable.Range(0, 64).Where(i => bands[i] > 0).ToList();
        Assert.NotEmpty(raised);
        Assert.All(raised, i => Assert.InRange(i, from, to - 1));
    }

    [Fact]
    public void Silence_gives_nothing_and_the_wave_is_thinned_out()
    {
        var bands = new byte[64];
        var points = new byte[128];
        Spectrum.Write(new byte[1024], Enumerable.Range(0, 1024).Select(i => (byte)(i / 8)).ToArray(), Rate, bands, points);

        Assert.All(bands, b => Assert.Equal(0, b));
        Assert.Equal(Enumerable.Range(0, 128).Select(i => (byte)i), points);
    }
}
