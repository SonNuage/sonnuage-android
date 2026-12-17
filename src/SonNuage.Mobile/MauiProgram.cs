using ZXing.Net.Maui.Controls;
using SonNuage.Mobile.Playback;
using SonNuage.Mobile.Services;
using SonNuage.UI;
using SonNuage.UI.Services;
using Microsoft.Extensions.Logging;

namespace SonNuage.Mobile;

public static class MauiProgram
{
    public static MauiApp CreateMauiApp()
    {
        var builder = MauiApp.CreateBuilder();
        builder.UseMauiApp<App>();
        // Scan du QR code d'un Jam (CameraX + ZXing.Net, sans services Google).
        builder.UseBarcodeReader();
        builder.Services.AddMauiBlazorWebView();
        builder.Logging.AddProvider(new CrashLoggerProvider());
#if DEBUG
        builder.Services.AddBlazorWebViewDeveloperTools();
#endif

        // Le journal de plantage et l'interface partagent les mêmes dernières actions.
        builder.Services.AddSingleton(CrashLog.Breadcrumbs);
        builder.Services.AddSingleton<IKeyValueStore, MobileStore>();
        builder.Services.AddSingleton<IServerEndpoint, AccountEndpoint>();
        builder.Services.AddSingleton<IPlatformInfo, MobilePlatform>();
        builder.Services.AddSingleton<AndroidPlayer>();
        // Un seul appareil du compte joue (téléphone, PC, onglet…). Les autres le pilotent (voir LinkedPlayer).
        builder.Services.AddSingleton<IPlayer>(sp => new LinkedPlayer(
            sp.GetRequiredService<AndroidPlayer>(), sp.GetRequiredService<AndroidPlayer>(), sp.GetRequiredService<ServerPlaybackLink>()));
        builder.Services.AddSingleton<LibraryBrowser>();
        builder.Services.AddSingleton<QueueStore>();
        builder.Services.AddSonNuageUi(multiAccount: true);
        // Connexion à Spotify sur le téléphone (OAuth en boucle locale) pour « Rejoindre un Jam ».
        builder.Services.AddSingleton(_ => SpotifyAuth.Create());
        builder.Services.AddSingleton<IMusicServiceAuth>(sp => sp.GetRequiredService<SpotifyLoopbackAuth>());
        builder.Services.AddSingleton<IJamScanner, JamScanner>();
        // Télé : connexion par QR code et recherche à la voix.
        builder.Services.AddSingleton<IPairingDisplay, PairingDisplay>();
        builder.Services.AddSingleton<IVoiceInput, VoiceInput>();
        builder.Services.AddSingleton<IVisualizerHost, VisualizerHost>();

        var app = builder.Build();
        // Le service de lecture peut démarrer seul (Android Auto) avant toute interface : comptes (migration comprise)
        // et réglages de lecture du compte actif sont chargés ici. Hors du thread principal : SecureStorage y reviendrait
        // et l'attente synchrone le bloquerait.
        var accounts = app.Services.GetRequiredService<AccountStore>();
        var settings = app.Services.GetRequiredService<PlaybackSettings>();
        Task.Run(async () =>
        {
            await accounts.LoadAsync();
            await settings.LoadAsync();
        }).GetAwaiter().GetResult();
        return app;
    }

    /// <summary>Application minimale qui affiche le rapport quand le démarrage normal a échoué.</summary>
    public static MauiApp CreateCrashApp()
    {
        var builder = MauiApp.CreateBuilder();
        builder.UseMauiApp<CrashApp>();
        return builder.Build();
    }
}
