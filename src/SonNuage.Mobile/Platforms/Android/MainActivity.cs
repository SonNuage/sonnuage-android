using Android;
using Android.App;
using Android.Content;
using Android.Content.PM;
using Android.OS;
using Android.Views;
using SonNuage.Mobile.Services;
using SonNuage.UI.Services;

namespace SonNuage.Mobile;

[Activity(
    Theme = "@style/Maui.SplashTheme",
    MainLauncher = true,
    // Une seule instance : un lien ouvert depuis l'appareil photo rejoint l'interface déjà ouverte.
    LaunchMode = LaunchMode.SingleTask,
    ConfigurationChanges = ConfigChanges.ScreenSize | ConfigChanges.Orientation | ConfigChanges.UiMode | ConfigChanges.ScreenLayout | ConfigChanges.SmallestScreenSize | ConfigChanges.Density)]
// Accueil d'une télé (Android TV, Google TV).
[IntentFilter([Intent.ActionMain], Categories = [Intent.CategoryLeanbackLauncher])]
// QR code d'une télé à connecter, lu par l'appareil photo du téléphone (PairingLink).
[IntentFilter([Intent.ActionView], Categories = [Intent.CategoryDefault, Intent.CategoryBrowsable], DataScheme = "sonnuage", DataHost = "pair")]
public sealed class MainActivity : MauiAppCompatActivity
{
    protected override void OnCreate(Bundle? savedInstanceState)
    {
        base.OnCreate(savedInstanceState);
        // La notification de lecture en a besoin à partir d'Android 13.
        if (OperatingSystem.IsAndroidVersionAtLeast(33) && CheckSelfPermission(Manifest.Permission.PostNotifications) != Permission.Granted)
        {
            RequestPermissions([Manifest.Permission.PostNotifications], 0);
        }
        // Ni au retour d'une activité recréée ni depuis les applis récentes : le lien a déjà été traité.
        if (savedInstanceState is null && Intent?.Flags.HasFlag(ActivityFlags.LaunchedFromHistory) != true) OpenLink(Intent);
    }

    protected override void OnNewIntent(Intent? intent)
    {
        base.OnNewIntent(intent);
        OpenLink(intent);
    }

    private static void OpenLink(Intent? intent)
    {
        if (intent?.Action == Intent.ActionView && intent.DataString is { } link)
            IPlatformApplication.Current?.Services.GetService<PairingRequests>()?.Open(link);
    }

    /// <summary>
    /// Touche Retour de la télécommande : d'abord l'interface (fermer, page précédente, menu), et seulement si elle n'a
    /// plus rien à en faire, l'accueil de la télé. La lecture continue.
    /// </summary>
    public override bool DispatchKeyEvent(KeyEvent? e)
    {
        if (e?.KeyCode != Keycode.Back || !TvDisplay.IsTv) return base.DispatchKeyEvent(e);
        if (e.Action != KeyEventActions.Up || e.IsCanceled) return true;
        TvDisplay.Back(() => MoveTaskToBack(true));
        return true;
    }

    protected override void OnActivityResult(int requestCode, Result resultCode, Intent? data)
    {
        base.OnActivityResult(requestCode, resultCode, data);
        if (requestCode == VoiceInput.RequestCode) VoiceInput.Complete(resultCode, data);
    }
}
