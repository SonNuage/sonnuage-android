using Android.App;
using Android.Content;
using Android.Graphics;
using Android.Graphics.Drawables;
using Android.Media;
using Android.OS;
using Android.Speech;
using Android.Util;
using Android.Views;
using Android.Widget;
using SonNuage.UI.Services;
using Color = Android.Graphics.Color;
using Orientation = Android.Widget.Orientation;
using Toast = Android.Widget.Toast;

#if SONNUAGE_TV
// Dans l'APK télé seulement : celui des téléphones n'a pas à demander le micro.
[assembly: UsesPermission(Android.Manifest.Permission.RecordAudio)]
[assembly: UsesFeature("android.hardware.microphone", Required = false)]
#endif

namespace SonNuage.Mobile.Services;

/// <summary>
/// Dictée sur une télé, par le service de reconnaissance du système. SonNuage écoute lui-même plutôt que d'ouvrir l'écran
/// de dictée de Google : quand cet écran est devant, l'attente de « OK Google » (même appli) lui reprend le micro, et
/// il ne répond jamais. Sur un téléphone, le clavier a déjà sa touche micro.
/// </summary>
public sealed class VoiceInput : IVoiceInput
{
    public bool Available { get; } =
#if SONNUAGE_TV
        TvDisplay.IsTv && SpeechRecognizer.IsRecognitionAvailable(Android.App.Application.Context);
#else
        false;
#endif

    public Task<string?> ListenAsync(string prompt, string language) => MainThread.InvokeOnMainThreadAsync(async () =>
    {
        if (await Permissions.RequestAsync<Permissions.Microphone>() != PermissionStatus.Granted)
        {
            Toast.MakeText(Android.App.Application.Context, Resource.String.voice_permission, ToastLength.Long)?.Show();
            return null;
        }
        if (Platform.CurrentActivity is not { IsFinishing: false } activity) return null;
        using var session = new VoiceSession(activity, prompt, Tag(language));
        return await session.Result;
    });

    /// <summary>La langue de l'interface, avec le pays de l'appareil s'il la parle (« fr » → « fr-FR »).</summary>
    private static string Tag(string language) =>
        Java.Util.Locale.Default is { } device && device.Language == language ? device.ToLanguageTag() : language;
}

/// <summary>Une dictée et sa fenêtre. OK : terminer la phrase, ou réessayer après un échec. Retour : annuler.</summary>
internal sealed class VoiceSession : Java.Lang.Object, IRecognitionListener
{
    private readonly TaskCompletionSource<string?> _result = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly Context _context;
    private readonly string _prompt;
    private readonly string _language;
    private readonly Dialog _dialog;
    private readonly TextView _text;
    private readonly TextView _hint;
    private readonly Android.Views.View _level;
    private readonly AudioManager? _audio;
    private readonly AudioFocusRequestClass _focus;
    private SpeechRecognizer? _recognizer;
    private float _loudest;

    public Task<string?> Result => _result.Task;

    public VoiceSession(Activity activity, string prompt, string language)
    {
        _context = activity;
        _prompt = prompt;
        _language = language;
        _audio = (AudioManager?)activity.GetSystemService(Context.AudioService);
        // La musique se met en pause pendant l'écoute, et reprend ensuite (voir PlaybackService).
        _focus = new AudioFocusRequestClass.Builder(AudioFocus.GainTransientExclusive)
            .SetAudioAttributes(new AudioAttributes.Builder().SetUsage(AudioUsageKind.Assistant)!.SetContentType(AudioContentType.Speech)!.Build()!)!
            .Build()!;

        _level = new Android.Views.View(activity) { Background = Shape(Color.ParseColor("#ffcc5c"), 100) };
        _text = new TextView(activity) { TextSize = 22 };
        _text.SetTextColor(Color.White);
        _hint = new TextView(activity) { TextSize = 13 };
        _hint.SetTextColor(Color.ParseColor("#b3b3b3"));
        var texts = new LinearLayout(activity) { Orientation = Orientation.Vertical };
        texts.AddView(_text);
        texts.AddView(_hint);
        var row = new LinearLayout(activity) { Orientation = Orientation.Horizontal, Background = Shape(Color.ParseColor("#282828"), 12) };
        row.SetGravity(GravityFlags.CenterVertical);
        row.SetPadding(Dp(28), Dp(22), Dp(28), Dp(22));
        row.AddView(_level, new LinearLayout.LayoutParams(Dp(20), Dp(20)) { RightMargin = Dp(28) });
        row.AddView(texts, new LinearLayout.LayoutParams(0, ViewGroup.LayoutParams.WrapContent, 1));

        _dialog = new Dialog(activity);
        _dialog.RequestWindowFeature((int)WindowFeatures.NoTitle);
        _dialog.SetContentView(row);
        _dialog.Window?.SetBackgroundDrawable(new ColorDrawable(Color.Transparent));
        _dialog.Window?.SetLayout(Dp(560), ViewGroup.LayoutParams.WrapContent);
        _dialog.CancelEvent += (_, _) => _result.TrySetResult(null);
        _dialog.KeyPress += OnKey;
        _dialog.Show();
        Listen();
    }

    private void Listen()
    {
        _text.Text = _prompt;
        _hint.SetText(Resource.String.voice_listening);
        _level.Visibility = ViewStates.Visible;
        _loudest = float.MinValue;
        _audio?.RequestAudioFocus(_focus);
        _recognizer = SpeechRecognizer.CreateSpeechRecognizer(_context)!;
        _recognizer.SetRecognitionListener(this);
        _recognizer.StartListening(new Intent(RecognizerIntent.ActionRecognizeSpeech)
            .PutExtra(RecognizerIntent.ExtraLanguageModel, RecognizerIntent.LanguageModelWebSearch)
            .PutExtra(RecognizerIntent.ExtraLanguage, _language)
            .PutExtra(RecognizerIntent.ExtraPartialResults, true)
            .PutExtra(RecognizerIntent.ExtraMaxResults, 1));
    }

    private void Stop()
    {
        _recognizer?.Destroy();
        _recognizer = null;
        _audio?.AbandonAudioFocusRequest(_focus);
    }

    private void Fail(int message)
    {
        Stop();
        _text.SetText(message);
        _hint.SetText(Resource.String.voice_retry);
        _level.Visibility = ViewStates.Invisible;
    }

    private void OnKey(object? sender, DialogKeyEventArgs e)
    {
        e.Handled = e.KeyCode is Keycode.DpadCenter or Keycode.Enter or Keycode.NumpadEnter;
        // L'appui qui a ouvert la fenêtre peut s'y terminer : seul un appui commencé ici compte.
        if (!e.Handled || e.Event is not { Action: KeyEventActions.Down, RepeatCount: 0 }) return;
        if (_recognizer is null) Listen();
        else _recognizer.StopListening();
    }

    public void OnRmsChanged(float rmsdB)
    {
        _loudest = Math.Max(_loudest, rmsdB);
        _level.ScaleX = _level.ScaleY = 1 + Math.Clamp(rmsdB, 0, 10) / 10;
    }

    public void OnPartialResults(Bundle? partialResults)
    {
        if (First(partialResults) is { } text) _text.Text = text;
    }

    public void OnResults(Bundle? results)
    {
        if (First(results) is { } text) _result.TrySetResult(text);
        else Fail(Resource.String.voice_nothing);
    }

    public void OnError(SpeechRecognizerError error)
    {
        if (_recognizer is null) return;
        Log.Warn("SonNuage", $"Dictée : {error}, niveau maximal {_loudest}");
        Fail(error switch
        {
            SpeechRecognizerError.NoMatch or SpeechRecognizerError.SpeechTimeout => Resource.String.voice_nothing,
            SpeechRecognizerError.Network or SpeechRecognizerError.NetworkTimeout or SpeechRecognizerError.Server => Resource.String.voice_network,
            _ => Resource.String.voice_failed,
        });
    }

    public void OnReadyForSpeech(Bundle? @params) { }
    public void OnBeginningOfSpeech() { }
    public void OnBufferReceived(byte[]? buffer) { }
    public void OnEndOfSpeech() { }
    public void OnEvent(int eventType, Bundle? @params) { }

    private static string? First(Bundle? bundle) =>
        bundle?.GetStringArrayList(SpeechRecognizer.ResultsRecognition)?.FirstOrDefault()?.Trim() is { Length: > 0 } text ? text : null;

    private GradientDrawable Shape(Color color, int radius)
    {
        var shape = new GradientDrawable();
        shape.SetColor(color);
        shape.SetCornerRadius(Dp(radius));
        return shape;
    }

    private int Dp(int value) => (int)(value * (_context.Resources?.DisplayMetrics?.Density ?? 1));

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            Stop();
            _dialog.Dismiss();
        }
        base.Dispose(disposing);
    }
}
