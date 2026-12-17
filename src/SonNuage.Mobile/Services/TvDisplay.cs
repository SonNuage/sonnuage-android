using Android.App;
using Android.Content;
using Android.Content.Res;
using Android.Webkit;

namespace SonNuage.Mobile.Services;

/// <summary>
/// Taille de l'interface sur une télé. Une télé 1080p annonce 960 × 540 points : l'interface y est énorme. On fait
/// mettre la page en forme sur une largeur plus grande, que la WebView réduit ensuite à l'écran.
/// </summary>
public static class TvDisplay
{
    private const string WidthKey = "sonnuage.tv.width";
    private const int DefaultWidth = 1280;

    private static WeakReference<Android.Webkit.WebView>? _view;

    /// <summary>Largeurs de mise en page (points CSS), de la plus grosse interface à la plus petite.</summary>
    public static IReadOnlyList<(string LabelKey, int Width)> Sizes { get; } =
        [("tv.largest", 960), ("tv.large", 1120), ("tv.normal", DefaultWidth), ("tv.small", 1536), ("tv.smallest", 1920)];

    public static bool IsTv { get; } =
        (Android.App.Application.Context.GetSystemService(Context.UiModeService) as UiModeManager)?.CurrentModeType == UiMode.TypeTelevision;

    /// <summary>La webview, sur une télé et tant qu'elle est à l'écran.</summary>
    public static Android.Webkit.WebView? View => _view is not null && _view.TryGetTarget(out var view) && view.IsAttachedToWindow ? view : null;

    public static int Width
    {
        get => Preferences.Default.Get(WidthKey, DefaultWidth);
        set => Preferences.Default.Set(WidthKey, value);
    }

    /// <summary>À appeler avant le chargement de la page : index.html lit la largeur dans l'agent utilisateur.</summary>
    public static void Configure(Android.Webkit.WebView view)
    {
        if (!IsTv) return;
        var settings = view.Settings;
        settings.UseWideViewPort = true;
        settings.LoadWithOverviewMode = true;
        settings.UserAgentString += $" SonNuageTV/{Width}";
        _view = new WeakReference<Android.Webkit.WebView>(view);
    }

    /// <summary>
    /// Pendant la lecture, une télé ne se croit pas inactive : sans cela, elle affiche son économiseur d'écran puis
    /// s'éteint, musique comprise. Ne joue que si SonNuage est à l'écran.
    /// </summary>
    public static void KeepAwake(bool playing)
    {
        if (_view is not null && _view.TryGetTarget(out var view) && view.KeepScreenOn != playing) view.KeepScreenOn = playing;
    }

    /// <summary>Touche Retour : l'interface s'en charge (sonnuageTvBack, dans tv.js), sinon <paramref name="leave"/>.</summary>
    public static void Back(Action leave)
    {
        if (_view is null || !_view.TryGetTarget(out var view) || !view.IsAttachedToWindow)
        {
            leave();
            return;
        }
        view.EvaluateJavascript("!!(window.sonnuageTvBack && window.sonnuageTvBack())", new Answer(handled =>
        {
            if (!handled) leave();
        }));
    }

    private sealed class Answer(Action<bool> done) : Java.Lang.Object, IValueCallback
    {
        public void OnReceiveValue(Java.Lang.Object? value) => done(value?.ToString() == "true");
    }
}
