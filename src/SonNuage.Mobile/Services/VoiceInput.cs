using Android.App;
using Android.Content;
using Android.Content.PM;
using Android.Speech;
using SonNuage.UI.Services;

namespace SonNuage.Mobile.Services;

/// <summary>
/// Dictée du système sur une télé (écran « Parlez maintenant » de Google). C'est lui qui écoute : SonNuage ne demande
/// pas l'accès au micro. Sur un téléphone, le clavier a déjà sa touche micro.
/// </summary>
public sealed class VoiceInput : IVoiceInput
{
    public const int RequestCode = 4711;

    /// <summary>Recherche vocale d'Android TV, choisie d'office quand une autre appli sait aussi dicter (sinon le système demande laquelle).</summary>
    private const string TvSearchPackage = "com.google.android.katniss";

    private static TaskCompletionSource<string?>? _pending;

    public bool Available { get; } = TvDisplay.IsTv && Handlers().Count > 0;

    public Task<string?> ListenAsync(string prompt, string language) => MainThread.InvokeOnMainThreadAsync(() =>
    {
        _pending?.TrySetResult(null);
        if (Platform.CurrentActivity is not { } activity) return Task.FromResult<string?>(null);
        var intent = new Intent(RecognizerIntent.ActionRecognizeSpeech)
            .PutExtra(RecognizerIntent.ExtraLanguageModel, RecognizerIntent.LanguageModelWebSearch)
            .PutExtra(RecognizerIntent.ExtraLanguage, Tag(language))
            .PutExtra(RecognizerIntent.ExtraPrompt, prompt)
            .PutExtra(RecognizerIntent.ExtraMaxResults, 1);
        if (Handlers().Any(h => h.ActivityInfo?.PackageName == TvSearchPackage)) intent.SetPackage(TvSearchPackage);
        var pending = _pending = new TaskCompletionSource<string?>(TaskCreationOptions.RunContinuationsAsynchronously);
        try
        {
            activity.StartActivityForResult(intent, RequestCode);
        }
        catch (ActivityNotFoundException)
        {
            pending.TrySetResult(null);
        }
        return pending.Task;
    });

    /// <summary>Résultat de la dictée, reçu par MainActivity.</summary>
    public static void Complete(Result result, Intent? data) =>
        _pending?.TrySetResult(result == Result.Ok ? data?.GetStringArrayListExtra(RecognizerIntent.ExtraResults)?.FirstOrDefault()?.Trim() : null);

    /// <summary>La langue de l'interface, avec le pays de l'appareil s'il la parle (« fr » → « fr-FR »).</summary>
    private static string Tag(string language) =>
        Java.Util.Locale.Default is { } device && device.Language == language ? device.ToLanguageTag() : language;

    private static IList<ResolveInfo> Handlers() =>
        Android.App.Application.Context.PackageManager?.QueryIntentActivities(new Intent(RecognizerIntent.ActionRecognizeSpeech), PackageInfoFlags.MatchDefaultOnly) ?? [];
}
