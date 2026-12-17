using Android.Views;
using AndroidX.Media3.Common;
using AndroidX.Media3.Database;
using AndroidX.Media3.DataSource;
using AndroidX.Media3.DataSource.Cache;
using AndroidX.Media3.ExoPlayer;
using AndroidX.Media3.ExoPlayer.Source;
using SonNuage.Mobile.Playback;
using SonNuage.UI.Services;
using AudioVisualizer = Android.Media.Audiofx.Visualizer;

namespace SonNuage.Mobile.Services;

/// <summary>
/// Visualiseur plein écran sur une télé. Le son vient de l'analyseur d'Android, branché sur notre seul lecteur. La vidéo
/// d'ambiance joue sous la webview, dans sa propre surface : la puce vidéo l'affiche en 4K, alors que l'interface d'une
/// télé n'est dessinée qu'en 1080p.
/// </summary>
public sealed class VisualizerHost : IVisualizerHost
{
    private const int Bands = 64;
    private const int Points = 128;
    private const long VideoCacheBytes = 4L * 1024 * 1024 * 1024;
    private const int VideoRetries = 3;
    private static readonly TimeSpan VideoPause = TimeSpan.FromMilliseconds(500);
    private static SimpleCache? _videoCache;

    private CancellationTokenSource? _sound;
    private SurfaceView? _surface;
    private IExoPlayer? _video;
    private int _videoRequest;
    private DateTime _videoReleased;

    public bool Available => TvDisplay.IsTv;

    public Task StartSoundAsync() => MainThread.InvokeOnMainThreadAsync(async () =>
    {
        _sound?.Cancel();
        if (TvDisplay.View is not { } view || PlaybackService.AudioSessionId is not { } session) return;
        try
        {
            // Android range l'analyse du son avec le micro, même pour son propre lecteur.
            if (await Permissions.RequestAsync<Permissions.Microphone>() != PermissionStatus.Granted) return;
        }
        catch (PermissionException)
        {
            return; // APK téléphone installé sur une télé : il ne déclare pas cette permission.
        }
        var stop = _sound = new CancellationTokenSource();
        _ = Task.Run(() => ListenAsync(view, session, stop.Token));
    });

    private static async Task ListenAsync(Android.Webkit.WebView view, int session, CancellationToken stop)
    {
        try
        {
            using var analyser = new AudioVisualizer(session);
            analyser.SetCaptureSize(1024);
            analyser.SetEnabled(true);
            var rate = analyser.SamplingRate / 1000;
            var fft = new byte[1024];
            var wave = new byte[1024];
            var sent = new byte[Bands + Points];
            using var timer = new PeriodicTimer(TimeSpan.FromMilliseconds(33));
            while (await timer.WaitForNextTickAsync(stop))
            {
                if (analyser.GetFft(fft) != 0 || analyser.GetWaveForm(wave) != 0) continue;
                Spectrum.Write(fft, wave, rate, sent.AsSpan(0, Bands), sent.AsSpan(Bands));
                var script = $"window.sonnuageVisualizer&&sonnuageVisualizer.sound('{Convert.ToBase64String(sent)}')";
                view.Post(() => view.EvaluateJavascript(script, null));
            }
            analyser.SetEnabled(false);
            analyser.Release();
        }
        catch (System.OperationCanceledException)
        {
        }
        catch (Exception ex)
        {
            // Analyseur absent ou refusé par la télé : le dessin bouge tout seul.
            Android.Util.Log.Warn("SonNuage", $"Visualiseur sans le son : {ex.Message}");
        }
    }

    public Task PlayVideoAsync(string url, string key) => MainThread.InvokeOnMainThreadAsync(() =>
    {
        var request = ++_videoRequest;
        return OpenVideoAsync(url, key, request, 0);
    });

    private async Task OpenVideoAsync(string url, string key, int request, int attempt)
    {
        // Une télé n'a pas la mémoire de deux vidéos 4K : l'ancienne doit être fermée, et sa surface rendue, avant d'ouvrir la suivante.
        ReleaseVideo();
        var wait = _videoReleased + VideoPause * (attempt + 1) - DateTime.UtcNow;
        if (wait > TimeSpan.Zero) await Task.Delay(wait);
        if (request != _videoRequest || TvDisplay.View is not { Parent: ViewGroup parent } view) return;
        var context = view.Context!;
        _videoCache ??= new SimpleCache(new Java.IO.File(context.CacheDir, "ambiences"), new LeastRecentlyUsedCacheEvictor(VideoCacheBytes), new StandaloneDatabaseProvider(context));
        var source = new CacheDataSource.Factory()
            .SetCache(_videoCache)!
            .SetUpstreamDataSourceFactory(new DefaultHttpDataSource.Factory().SetUserAgent("SonNuage-Android")!)!;
        // Petit tampon : en 4K, la mémoire d'une télé se remplit vite.
        var load = new DefaultLoadControl.Builder().SetBufferDurationsMs(5_000, 10_000, 1_000, 2_000)!.SetTargetBufferBytes(48 * 1024 * 1024)!.Build();
        _video = new ExoPlayerBuilder(context).SetMediaSourceFactory(new DefaultMediaSourceFactory(source))!.SetLoadControl(load)!.Build()!;
        _video.RepeatMode = PlayerConst.RepeatOne;
        _video.TrackSelectionParameters = _video.TrackSelectionParameters!.BuildUpon()!.SetTrackTypeDisabled(C.TrackTypeAudio, true)!.Build()!;
        _video.AddListener(new VideoErrors(error =>
        {
            Android.Util.Log.Warn("SonNuage", $"Vidéo d'ambiance, essai {attempt + 1} : {error}");
            if (request == _videoRequest && attempt < VideoRetries) _ = OpenVideoAsync(url, key, request, attempt + 1);
        }));
        _surface = new SurfaceView(context);
        parent.AddView(_surface, 0);
        // Le conteneur de MAUI ne place que ses propres vues.
        _surface.Layout(0, 0, view.Width, view.Height);
        _video.SetVideoSurfaceView(_surface);
        view.SetBackgroundColor(Android.Graphics.Color.Transparent);
        _video.SetMediaItem(new MediaItem.Builder().SetUri(url)!.SetCustomCacheKey(key)!.Build()!);
        _video.Prepare();
        _video.PlayWhenReady = true;
    }

    public Task StopVideoAsync() => MainThread.InvokeOnMainThreadAsync(() =>
    {
        _videoRequest++;
        ReleaseVideo();
    });

    private void ReleaseVideo()
    {
        if (_video is null) return;
        _video.Release();
        _video = null;
        if (_surface?.Parent is ViewGroup parent) parent.RemoveView(_surface);
        _surface = null;
        _videoReleased = DateTime.UtcNow;
        TvDisplay.View?.SetBackgroundColor(Android.Graphics.Color.Black);
    }

    public Task StopAsync()
    {
        _sound?.Cancel();
        _sound = null;
        return StopVideoAsync();
    }

    private sealed class VideoErrors(Action<string> failed) : Java.Lang.Object, IPlayerListener
    {
        public void OnPlayerError(PlaybackException? error) => failed(error?.Cause?.Message ?? error?.Message ?? "");
    }
}
