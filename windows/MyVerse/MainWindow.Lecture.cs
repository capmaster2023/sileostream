using System.Windows;
using System.Windows.Controls;

namespace MyVerse.Ui;

public partial class MainWindow
{
    double policeLecture = 19;
    bool choixDuLivre;
    readonly List<(Ref Passage, DateTime Heure)> historique = new();

    void InitLecture()
    {
        LivreChoisi.ItemsSource = Enumerable.Range(0, Livres.Nombre).Select(i => Livres.Nom(i)).ToList();
        LivreChoisi.SelectionChanged += (_, _) =>
        {
            if (!choixDuLivre && LivreChoisi.SelectedIndex >= 0) LireChapitre(LivreChoisi.SelectedIndex, 1);
        };
        PoliceMoins.Click += (_, _) => ZoomLecture(-1);
        PolicePlus.Click += (_, _) => ZoomLecture(1);
        ProjeterLecture.Click += (_, _) => { if (sel is Ref s && s.V1 > 0) AfficherVerset(s); };
        ArretMicro.Click += (_, _) => voix?.ArreterDepuisRegie();
    }

    void LireChapitre(int livre, int chapitre)
    {
        Q.Clear();
        minuterieQ.Stop();
        recherches++;
        OuvrirChapitre(livre, chapitre);
    }

    void AfficherChapitres(int livre, int chapitre, int n)
    {
        choixDuLivre = true;
        LivreChoisi.SelectedIndex = livre;
        choixDuLivre = false;
        ChapitresLivre.Children.Clear();
        for (int i = 1; i <= n; i++)
        {
            int numero = i;
            var b = new Button { Style = Style_("BtnLivre"), Content = i.ToString(), Height = 34,
                ToolTip = Livres.Libelle(livre, i) };
            b.Click += (_, _) => LireChapitre(livre, numero);
            ChapitresLivre.Children.Add(b);
            if (i == chapitre)
            {
                b.Background = Pinceau("Primaire");
                b.Foreground = Pinceau("SurPrimaire");
                b.FontWeight = FontWeights.Bold;
            }
        }
        DefilChapitres.ScrollToVerticalOffset(Math.Max(0, ((chapitre - 1) / 5 - 2) * 38));
    }

    void ZoomLecture(int sens)
    {
        policeLecture = Math.Clamp(policeLecture + sens, 14, 30);
        PoliceMoins.IsEnabled = policeLecture > 14;
        PolicePlus.IsEnabled = policeLecture < 30;
        foreach (var ligne in Versets.Children.OfType<Border>())
            if (ligne.Child is Grid g)
                foreach (var t in g.Children.OfType<TextBlock>().Where(t => Grid.GetColumn(t) == 3))
                {
                    t.FontSize = policeLecture;
                    t.LineHeight = policeLecture * 1.55;
                }
    }

    void MemoriserCitation(Ref passage)
    {
        historique.RemoveAll(x => x.Passage == passage);
        historique.Insert(0, (passage, DateTime.Now));
        if (historique.Count > 3) historique.RemoveAt(3);
        Citations.Children.Clear();
        foreach (var (r, heure) in historique)
        {
            var bt = new Button { Style = Style_("BtnPlat"), HorizontalContentAlignment = HorizontalAlignment.Left,
                Content = $"{heure:HH:mm}     {Livres.Libelle(r.B, r.C, r.V1, r.V2)}", ToolTip = "Relire sans projeter" };
            bt.Click += (_, _) => { if (PagePermise("bible")) AllerAuVerset(r); };
            Citations.Children.Add(bt);
        }
        HistoriqueVoix.Visibility = ongletBible ? Visibility.Visible : Visibility.Collapsed;
    }
}
