using System.Text;
using SonNuage.UI.Services;
using ZXing.QrCode;

namespace SonNuage.Mobile.Services;

/// <summary>Sur une télé, les écrans de connexion proposent un QR code à scanner avec le téléphone.</summary>
public sealed class PairingDisplay : IPairingDisplay
{
    /// <summary>Marge blanche demandée par la norme autour du code, en modules.</summary>
    private const int Margin = 4;

    public bool Available => TvDisplay.IsTv;

    public QrImage Draw(string text)
    {
        var hints = new Dictionary<ZXing.EncodeHintType, object> { [ZXing.EncodeHintType.MARGIN] = Margin };
        // Taille minimale demandée : une case par module.
        var matrix = new QRCodeWriter().encode(text, ZXing.BarcodeFormat.QR_CODE, 1, 1, hints);
        var path = new StringBuilder();
        for (var y = 0; y < matrix.Height; y++)
        {
            for (var x = 0; x < matrix.Width; x++)
            {
                if (!matrix[x, y]) continue;
                var start = x;
                while (x + 1 < matrix.Width && matrix[x + 1, y]) x++;
                path.Append($"M{start} {y}h{x - start + 1}v1H{start}z");
            }
        }
        return new QrImage(matrix.Width, path.ToString());
    }
}
