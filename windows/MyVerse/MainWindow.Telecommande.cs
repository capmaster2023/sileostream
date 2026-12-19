using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;

namespace MyVerse.Ui;

/// <summary>
/// Siloé Stream 1.5.0, design « Télécommande » :
/// - trois pages dans la barre de gauche (Culte, Bibliothèque, Son) ; la Bibliothèque a ses onglets (Bible, Chants, Médias) ;
/// - en bas, la télécommande, la même sur toutes les pages : ce qui est à l'écran (petit aperçu, titre, « Refrain, 2 sur 6 »),
///   Précédent, le gros Suivant, Noir, Effacer ;
/// - à droite, les outils de l'écran repliés en lignes (Style, Taille, Coin, Écran de repos, Raccourcis) : un clic ouvre la ligne.
/// </summary>
public partial class MainWindow
{
    readonly List<(ToggleButton Tete, FrameworkElement Corps)> tiroirs = new();
    /// <summary>Signature de la barre de progression (nombre de diapositives, position) : elle n'est refaite que si elle change.</summary>
    string signatureProgres = "";

    static readonly Dictionary<string, string> NomsFonds = new()
    {
        ["aube"] = "Aube", ["lin"] = "Lin", ["ciel"] = "Ciel", ["nuit"] = "Nuit", ["noir"] = "Noir", ["vert"] = "Vert", ["transparent"] = "Transparent",
    };

    bool changementKaraoke;

    void ChangerKaraoke(bool actif)
    {
        changementKaraoke = true;
        try { R.ActiverKaraoke(actif); }
        finally { changementKaraoke = false; }
    }

    void InitTelecommande()
    {
        Tiroir(TiroirStyle, CorpsStyle);
        Tiroir(TiroirTaille, CorpsTaille);
        Tiroir(TiroirRepos, CarteDefaut);
        Tiroir(TiroirAide, CorpsAide);
        KaraokeChants.Click += (_, _) => ChangerKaraoke(KaraokeChants.IsChecked == true);
        KaraokeStyle.Click += (_, _) => ChangerKaraoke(KaraokeStyle.IsChecked == true);
        Taille.ValueChanged += (_, _) => MajOutils();
        MajOutils();
    }

    /// <summary>Une ligne d'outil : un clic ouvre son contenu juste dessous, et referme la ligne ouverte avant.</summary>
    void Tiroir(ToggleButton tete, FrameworkElement corps)
    {
        tiroirs.Add((tete, corps));
        tete.Checked += (_, _) =>
        {
            corps.Visibility = Visibility.Visible;
            foreach (var (t, _) in tiroirs) if (t != tete) t.IsChecked = false;
        };
        tete.Unchecked += (_, _) => corps.Visibility = Visibility.Collapsed;
    }

    /// <summary>Les valeurs écrites au bout des lignes d'outils : le fond, la taille, l'écran de repos.</summary>
    void MajOutils()
    {
        var reg = App.Donnees.Reglages;
        if (KaraokeStyle.IsChecked != reg.Karaoke || KaraokeChants.IsChecked != reg.Karaoke)
        {
            KaraokeStyle.IsChecked = KaraokeChants.IsChecked = reg.Karaoke;
            if (chantOuvert != null) OuvrirChant(chantOuvert);
        }
        TiroirStyleValeur.Text = NomsFonds.TryGetValue(reg.Theme ?? "", out var n) ? n : reg.Theme ?? "";
        if (reg.Presentation == "bandeau") TiroirStyleValeur.Text += ", bandeau";
        TiroirTailleValeur.Text = Math.Round(Taille.Value * 100) + " %";
    }

    /// <summary>
    /// La télécommande, à gauche : ce qui est à l'écran (le titre de l'élément, « Refrain, 2 sur 6 »)
    /// et une petite barre par diapositive de l'élément (les passées et celle à l'écran en rouge).
    /// </summary>
    void MajTelecommande(EtatEcran e)
    {
        var cur = R.ElementCourant;
        int? pos = cur != null && R.Agenda.Elements.Contains(cur) ? R.PositionAgenda(cur) : null;
        IReadOnlyList<DiapoAgenda>? diapos = null;
        if (cur != null && pos != null)
        {
            try { diapos = R.Diapos(cur); }
            catch (Exception x) { Journal.Erreur("télécommande", x); }
        }
        bool rien = e.Rien;
        if (noir) { BarreTitre.Text = "Écran noir"; BarreSous.Text = "Touche B ou Suivant pour rallumer"; }
        else if (cur != null && diapos is { Count: > 0 } d && pos is int p && p >= 0 && p < d.Count)
        {
            BarreTitre.Text = TitreElement(cur);
            BarreSous.Text = d.Count > 1 ? $"{NomDiapo(cur, d[p])}, {p + 1} sur {d.Count}" : NomDiapo(cur, d[p]);
        }
        else if (rien) { BarreTitre.Text = "Rien à l'écran"; BarreSous.Text = R.Cible is CibleDefaut ? "Écran de repos : " + R.LibelleEcranDefaut : "Suivant ou un clic sur une image"; }
        else
        {
            var a = AEcran(e);
            BarreTitre.Text = a.Length > 0 ? char.ToUpperInvariant(a[0]) + a[1..] : "À l'écran";
            BarreSous.Text = e.Mode == "media" ? "Média" : e.Ref is { Length: > 0 } r && r != BarreTitre.Text ? r : "";
        }
        if (!noir && e.Karaoke && R.Cible is CibleChant cc)
            BarreSous.Text = $"Karaoké · ligne {cc.Ligne + 1} de la strophe {cc.I + 1}";
        BarreTitre.ToolTip = BarreTitre.Text;
        BarreSous.Visibility = BarreSous.Text.Length > 0 ? Visibility.Visible : Visibility.Collapsed;

        // une barre par diapositive (au-delà de 14, une seule barre qui se remplit)
        int n = diapos?.Count ?? 0, k = pos ?? -1;
        string sig = noir ? "noir" : n + "|" + k;
        if (sig == signatureProgres) return;
        signatureProgres = sig;
        BarreProgres.Children.Clear();
        if (noir || n <= 1 || k < 0) { BarreProgres.Visibility = Visibility.Collapsed; return; }
        BarreProgres.Visibility = Visibility.Visible;
        if (n <= 14)
        {
            for (int i = 0; i < n; i++)
                BarreProgres.Children.Add(new Border
                {
                    Width = 20, Height = 4, CornerRadius = new CornerRadius(2), Margin = new Thickness(0, 0, 4, 0),
                    Background = Pinceau(i <= k ? "Ecran" : "Nuit3"),
                });
        }
        else
        {
            var fond = new Grid { Width = 160, Height = 4 };
            fond.Children.Add(new Border { CornerRadius = new CornerRadius(2), Background = Pinceau("Nuit3") });
            fond.Children.Add(new Border { CornerRadius = new CornerRadius(2), Background = Pinceau("Ecran"), HorizontalAlignment = HorizontalAlignment.Left, Width = 160.0 * (k + 1) / n });
            BarreProgres.Children.Add(fond);
        }
    }

    /// <summary>1.5.1 : sans carte graphique (dessin par le processeur), le grand aperçu du culte perd aussi l'ombre floue du texte.</summary>
    public void ModeLeger()
    {
        CulteRendu.Leger = true;
        Journal.Info("affichage léger : le grand aperçu du culte sans ombre floue (plus rapide sans carte graphique)");
    }

    // ------------------------------------------------------------ pour le test automatique
    public string TestTelecommande => BarreTitre.Text + " / " + BarreSous.Text;
    /// <summary>Ouvre (ou referme) une ligne d'outil : « style », « taille », « repos », « aide ».</summary>
    public void TestTiroir(string nom, bool ouvert)
    {
        var t = nom switch { "style" => TiroirStyle, "taille" => TiroirTaille, "repos" => TiroirRepos, _ => TiroirAide };
        t.IsChecked = ouvert;
    }
}
