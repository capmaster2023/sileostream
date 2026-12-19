using Microsoft.Win32;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;

namespace MyVerse.Ui.Creation;

internal partial class PagePowerPoint : UserControl
{
    readonly MainWindow fenetre;
    readonly DispatcherTimer pause = new() { Interval = TimeSpan.FromMilliseconds(180) };
    List<Diapositive> pages = new() { new() };
    int index;
    bool charge = true, modifie;
    string fichier = "";
    internal PagePowerPoint(MainWindow fenetre)
    {
        this.fenetre = fenetre;
        InitializeComponent();
        Theme.ItemsSource = Diapositive.Styles.Select(s => s.Nom).ToArray();
        pause.Tick += (_, _) => Dessiner();
        Selectionner(0);
        ActualiserDirect(null, false);
    }

    void MajNom() => Nom.Text = "PowerPoint   /   " + (fichier == "" ? "Sans titre" : Path.GetFileName(fichier)) + (modifie ? " *" : "");
    string Libelle(int i) => $"{i + 1:00}    {pages[i].Nom}";
    void Selectionner(int i, bool reconstruire = true)
    {
        charge = true;
        index = i;
        if (reconstruire)
        {
            Liste.Items.Clear();
            for (int j = 0; j < pages.Count; j++)
                Liste.Items.Add(new TextBlock { Text = Libelle(j), TextTrimming = TextTrimming.CharacterEllipsis });
        }
        Liste.SelectedIndex = i;
        Liste.ScrollIntoView(Liste.SelectedItem);
        Titre.Text = pages[i].Titre;
        Corps.Text = pages[i].Texte;
        Theme.SelectedIndex = pages[i].Theme;
        Position.Text = $"Aperçu   ·   {i + 1} / {pages.Count}";
        charge = false;
        MajNom();
        Dessiner();
        ActualiserDirect(fenetre.DiapoActive, fenetre.EcranNoir);
    }

    void Choix(object sender, SelectionChangedEventArgs e)
    {
        if (!charge && Liste.SelectedIndex >= 0 && Liste.SelectedIndex != index) Selectionner(Liste.SelectedIndex, false);
    }

    void Modifier(object sender, RoutedEventArgs e)
    {
        if (charge) return;
        pages[index] = pages[index] with { Titre = Titre.Text, Texte = Corps.Text, Theme = Math.Max(0, Theme.SelectedIndex) };
        ((TextBlock)Liste.Items[index]).Text = Libelle(index);
        modifie = true;
        MajNom();
        pause.Stop();
        pause.Start();
    }

    void Dessiner()
    {
        pause.Stop();
        var d = pages[index];
        Enlever.Visibility = d.Photo == null ? Visibility.Collapsed : Visibility.Visible;
        Theme.IsEnabled = d.Photo == null;
        try
        {
            Apercu.Source = d.ImageDiapo(960);
            Indication.Text = d.Vide ? "Écrivez un titre, un texte ou ajoutez une image." :
                "Les modifications restent dans l’aperçu jusqu’au clic sur « Afficher ».";
            Afficher.IsEnabled = !d.Vide;
        }
        catch (Exception ex) { Apercu.Source = null; Afficher.IsEnabled = false; Indication.Text = ex.Message; }
    }

    void Inserer(Diapositive d)
    {
        if (pages.Count >= Pptx.Limite) { fenetre.Toast($"Maximum de {Pptx.Limite} diapositives."); return; }
        pages.Insert(index + 1, d);
        modifie = true;
        Selectionner(index + 1);
    }
    void Ajouter(object sender, RoutedEventArgs e) => Inserer(new Diapositive(Theme: pages[index].Theme));
    void Dupliquer(object sender, RoutedEventArgs e) => Inserer(pages[index]);
    void Retirer(object sender, RoutedEventArgs e)
    {
        if (pages.Count <= 1 || !Dialogue.Confirmer(fenetre, "Supprimer cette diapositive ?", "Supprimer")) return;
        pages.RemoveAt(index);
        modifie = true;
        Selectionner(Math.Min(index, pages.Count - 1));
    }
    void Deplacer(int sens)
    {
        int i = index + sens;
        (pages[i], pages[index]) = (pages[index], pages[i]);
        modifie = true;
        Selectionner(i);
    }
    void Haut(object sender, RoutedEventArgs e) => Deplacer(-1);
    void Bas(object sender, RoutedEventArgs e) => Deplacer(1);
    void ImageFond(object sender, RoutedEventArgs e)
    {
        var dlg = new OpenFileDialog { Filter = "Images|*.jpg;*.jpeg;*.png;*.bmp" };
        if (dlg.ShowDialog(fenetre) != true) return;
        try
        {
            pages[index] = pages[index] with { Photo = Diapositive.PhotoDepuis(dlg.FileName) };
            modifie = true;
            Selectionner(index);
        }
        catch (Exception ex) { fenetre.Toast("Image illisible. " + ex.Message); }
    }
    void SansImage(object sender, RoutedEventArgs e)
    {
        pages[index] = pages[index] with { Photo = null };
        modifie = true;
        Selectionner(index);
    }

    internal bool Quitter()
    {
        if (!modifie) return true;
        return MessageBox.Show(fenetre, "Enregistrer la présentation avant de la fermer ?", "PowerPoint",
            MessageBoxButton.YesNoCancel, MessageBoxImage.Question) switch
        {
            MessageBoxResult.Yes => Sauver(),
            MessageBoxResult.No => true,
            _ => false
        };
    }
    internal void Remplacer(List<Diapositive> autres, string nom)
    {
        fenetre.FinDiaporama();
        pages = autres;
        fichier = nom;
        modifie = false;
        Selectionner(0);
    }
    void Nouveau(object sender, RoutedEventArgs e)
    {
        if (Quitter()) Remplacer(new() { new() }, "");
    }
    void Ouvrir(object sender, RoutedEventArgs e)
    {
        var dlg = new OpenFileDialog { Title = "Ouvrir une présentation créée avec Siloé Stream", Filter = "PowerPoint de Siloé Stream|*.pptx" };
        if (dlg.ShowDialog(fenetre) != true || !Quitter()) return;
        try { Remplacer(Pptx.Lire(dlg.FileName), dlg.FileName); }
        catch (Exception ex) { fenetre.Toast("Ouverture impossible. " + ex.Message); }
    }
    void Enregistrer(object sender, RoutedEventArgs e) => Sauver();
    bool Sauver()
    {
        var dlg = new SaveFileDialog { Filter = "Présentation PowerPoint|*.pptx", DefaultExt = ".pptx",
            FileName = fichier == "" ? "Présentation.pptx" : fichier };
        if (dlg.ShowDialog(fenetre) != true) return false;
        try
        {
            Pptx.Ecrire(dlg.FileName, pages);
            modifie = false;
            fichier = dlg.FileName;
            MajNom();
            fenetre.Toast("Présentation enregistrée.");
            return true;
        }
        catch (Exception ex) { fenetre.Toast("Enregistrement impossible. " + ex.Message); return false; }
    }

    internal void ActualiserDirect(MainWindow.ProjectionDiapo? active, bool noir)
    {
        Arreter.IsEnabled = active != null;
        Monter.IsEnabled = active == null && index > 0;
        Descendre.IsEnabled = active == null && index < pages.Count - 1;
        Supprimer.IsEnabled = active == null && pages.Count > 1;
        Ajout.IsEnabled = Copie.IsEnabled = active == null;
        Statut.Text = active == null ? "Prêt à diffuser" : (noir ? "Noir   ·   " : "En direct   ·   ") + active.Libelle;
    }
    void Lancer(object sender, RoutedEventArgs e) => Montrer((SortieDiapo)(Destination.SelectedIndex + 1));
    void Stop(object sender, RoutedEventArgs e) => fenetre.FinDiaporama();
    internal void Montrer(SortieDiapo sortie)
    {
        if (Destination.SelectedIndex < 0) return;
        if (pages[index].Vide) { fenetre.Toast("Cette diapositive est vide."); return; }
        try
        {
            var image = pages[index].ImageDiapo();
            fenetre.ProjeterDiapo(new MainWindow.ProjectionDiapo(image, index, pages.Count, sortie));
            if (sortie.HasFlag(SortieDiapo.Eglise) && fenetre.Ecran == null)
                fenetre.Toast("La projection est fermée. Choisissez l’écran de l’église en haut.");
            else if (sortie.HasFlag(SortieDiapo.MyStream) && App.CameraVirtuelle == null)
                fenetre.Toast("MyStream reçoit la diapositive, mais MyVirtualCam est indisponible pour Zoom.");
        }
        catch (Exception ex) { fenetre.Toast("Affichage impossible. " + ex.Message); }
    }
    internal void Avancer(int sens)
    {
        var direct = fenetre.DiapoActive;
        int prochain = (direct?.Index ?? index) + sens;
        if (prochain < 0 || prochain >= pages.Count) { fenetre.Toast(sens > 0 ? "Dernière diapositive." : "Première diapositive."); return; }
        Selectionner(prochain, false);
        if (direct != null) Montrer(direct.Sortie);
    }
    internal bool Touche(KeyEventArgs e)
    {
        switch (e.Key)
        {
            case Key.Right or Key.PageDown or Key.Space: Avancer(1); return true;
            case Key.Left or Key.PageUp: Avancer(-1); return true;
            case Key.S when Keyboard.Modifiers == ModifierKeys.Control: Sauver(); return true;
            default: return false;
        }
    }
}
