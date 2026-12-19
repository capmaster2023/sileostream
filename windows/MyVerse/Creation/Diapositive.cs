using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace MyVerse.Ui.Creation;

// Une diapo est immuable. Corriger le brouillon ne modifie jamais la diapo déjà à l'antenne.
internal sealed record Diapositive(string Titre = "", string Texte = "", int Theme = 0, byte[]? Photo = null)
{
    internal static readonly (string Nom, string Fond, string Titre, string Texte)[] Styles =
    {
        ("Minuit", "101B38", "F6D68A", "FFFFFF"),
        ("Ivoire", "FBF6EA", "8B4819", "172B40"),
        ("Forêt", "103D38", "B9EACF", "FFFFFF"),
        ("Bordeaux", "451932", "FFDCAD", "FFFFFF"),
        ("Noir", "000000", "FFFFFF", "FFFFFF")
    };
    internal bool Vide => Photo == null && string.IsNullOrWhiteSpace(Titre + Texte);
    internal string Nom => (Titre + "\n" + Texte).Trim().Split('\n')[0].Trim() is { Length: > 0 } t ? t : Photo == null ? "Sans titre" : "Image";
    internal const int Largeur = 1920, Hauteur = 1080;
    internal record Bloc(string Contenu, bool Gras, string Couleur, int Y, int H, int Taille);
    internal IEnumerable<Bloc> Blocs()
    {
        bool titre = !string.IsNullOrWhiteSpace(Titre), texte = !string.IsNullOrWhiteSpace(Texte);
        var style = Styles[Theme];
        if (titre) yield return Ajuster(Titre, true, Photo == null ? style.Titre : "FFDF99", texte ? 70 : 90, texte ? 275 : 900, texte ? 116 : 158);
        if (texte) yield return Ajuster(Texte, false, Photo == null ? style.Texte : "FFFFFF", titre ? 370 : 90, titre ? 625 : 900, 90);
    }

    static Bloc Ajuster(string texte, bool gras, string couleur, int y, int hauteur, int taille)
    {
        var bloc = new Bloc(texte, gras, couleur, y, hauteur, taille);
        var test = Champ(bloc);
        for (int f = taille; f >= 12; f -= 2)
        {
            test.FontSize = f;
            test.Measure(new Size(1680, double.PositiveInfinity));
            if (test.DesiredSize.Height <= hauteur) return bloc with { Taille = f };
        }
        throw new InvalidDataException("Trop de lignes. Répartissez le texte sur plusieurs diapositives.");
    }

    static SolidColorBrush Couleur(string hex) => new((Color)ColorConverter.ConvertFromString("#" + hex));
    static TextBlock Champ(Bloc b) => new()
    {
        Text = b.Contenu, FontFamily = new FontFamily("Arial"), FontSize = b.Taille,
        FontWeight = b.Gras ? FontWeights.Bold : FontWeights.Normal, Foreground = Couleur(b.Couleur),
        TextWrapping = TextWrapping.Wrap, TextAlignment = TextAlignment.Center, VerticalAlignment = VerticalAlignment.Center
    };

    static BitmapImage LireImage(Stream flux)
    {
        var image = new BitmapImage();
        image.BeginInit();
        image.CacheOption = BitmapCacheOption.OnLoad;
        image.StreamSource = flux;
        image.DecodePixelWidth = Largeur;
        image.EndInit();
        image.Freeze();
        return image;
    }

    static RenderTargetBitmap Dessiner(FrameworkElement grille, int largeur)
    {
        grille.Measure(new Size(Largeur, Hauteur));
        grille.Arrange(new Rect(0, 0, Largeur, Hauteur));
        grille.UpdateLayout();
        var image = new RenderTargetBitmap(largeur, largeur * 9 / 16, largeur / 20.0, largeur / 20.0, PixelFormats.Pbgra32);
        image.Render(grille);
        image.Freeze();
        return image;
    }

    internal static byte[] PhotoDepuis(string fichier)
    {
        using var flux = File.OpenRead(fichier);
        var dessin = new Grid { Background = Brushes.Black };
        dessin.Children.Add(new Image { Source = LireImage(flux), Stretch = Stretch.Uniform });
        var jpeg = new JpegBitmapEncoder { QualityLevel = 92 };
        jpeg.Frames.Add(BitmapFrame.Create(Dessiner(dessin, Largeur)));
        using var sortie = new MemoryStream();
        jpeg.Save(sortie);
        return sortie.ToArray();
    }

    internal BitmapSource ImageDiapo(int largeur = Largeur)
    {
        var grille = new Grid { Background = Couleur(Styles[Theme].Fond) };
        if (Photo != null)
        {
            using var flux = new MemoryStream(Photo, false);
            grille.Children.Add(new Image { Source = LireImage(flux), Stretch = Stretch.Uniform });
            if (!string.IsNullOrWhiteSpace(Titre + Texte))
                grille.Children.Add(new Border { Background = new SolidColorBrush(Color.FromArgb(153, 0, 0, 0)) });
        }
        foreach (var b in Blocs())
            grille.Children.Add(new Border { Margin = new Thickness(120, b.Y, 120, Hauteur - b.Y - b.H), Child = Champ(b) });
        return Dessiner(grille, largeur);
    }
}
