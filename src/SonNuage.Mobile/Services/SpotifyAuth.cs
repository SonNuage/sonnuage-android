using SonNuage.UI.Services;

namespace SonNuage.Mobile.Services;

/// <summary>
/// Connexion à Spotify sur le téléphone : celle de SonNuage.UI (<see cref="SpotifyLoopbackAuth"/>, partagée avec l'appli
/// de bureau), avec la page de connexion dans un onglet système. Revenu dans l'appli sans redirection (onglet fermé,
/// connexion abandonnée), l'attente s'arrête vite au lieu d'occuper le bouton cinq minutes.
/// </summary>
public static class SpotifyAuth
{
    public static SpotifyLoopbackAuth Create()
    {
        var auth = new SpotifyLoopbackAuth(async url =>
            await MainThread.InvokeOnMainThreadAsync(() => Browser.Default.OpenAsync(url, BrowserLaunchMode.SystemPreferred)));
        Platform.ActivityStateChanged += (_, e) =>
        {
            if (e.State is ActivityState.Paused or ActivityState.Stopped) auth.LeftApp();
            else if (e.State == ActivityState.Resumed) auth.ReturnedToApp();
        };
        return auth;
    }
}
