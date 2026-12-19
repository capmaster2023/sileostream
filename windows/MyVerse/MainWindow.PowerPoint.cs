using System.Windows;
using System.Windows.Media.Imaging;
using MyVerse.Ui.Creation;

namespace MyVerse.Ui;

[Flags]
internal enum SortieDiapo { Eglise = 1, MyStream = 2, LesDeux = 3 }

public partial class MainWindow
{
    internal sealed record ProjectionDiapo(BitmapSource Image, int Index, int Nombre, SortieDiapo Sortie)
    {
        public string Destination => Sortie switch
        {
            SortieDiapo.Eglise => "Église",
            SortieDiapo.MyStream => "Zoom / MyStream",
            _ => "Église + Zoom / MyStream"
        };
        public string Libelle => $"{Destination}  ·  {Index + 1} / {Nombre}";
    }
    internal ProjectionDiapo? DiapoActive { get; private set; }
    Cible? cibleAvantDiapo;
    bool DiapoSalle => DiapoActive?.Sortie.HasFlag(SortieDiapo.Eglise) == true;
    bool DiapoStream => DiapoActive?.Sortie.HasFlag(SortieDiapo.MyStream) == true;
    static readonly EtatEcran DiapoPleinEcran = new() { Mode = "media", Theme = "noir", Media = new SourceDisplay { Type = "image", Titre = "PowerPoint" } };
    EtatEcran EtatDiapo => noir ? new EtatEcran { Theme = "noir" } : DiapoPleinEcran;

    // Remplacement temporaire, après la sélection des sources. Une sortie non cochée
    // garde son programme, même lorsque MyStream suivait l'écran de l'église.
    internal void ProjeterDiapo(ProjectionDiapo diapo)
    {
        if (!PagePermise("powerpoint") || ConnexionAffichee) return;
        cibleAvantDiapo = R.Cible;
        noir = false;
        DiapoActive = diapo;
        MajEcran();
    }

    internal void FinDiaporama(bool actualiser = true)
    {
        if (DiapoActive == null) return;
        DiapoActive = null;
        cibleAvantDiapo = null;
        noir = false;
        if (actualiser) MajEcran();
    }

    void MajDiaporama()
    {
        if (PanneauPowerPoint.Child is PagePowerPoint page) page.ActualiserDirect(DiapoActive, noir);
        DirectDiapo.Visibility = DiapoActive == null ? Visibility.Collapsed : Visibility.Visible;
        if (DiapoActive is not { } active) return;
        DirectDiapo.Content = (noir ? "Noir" : "PowerPoint") + "   ·   " + active.Libelle;
        SuivProchain.Text = active.Index + 1 < active.Nombre ? $"Diapo {active.Index + 2}" : "Fin";
        EcranInfo.Text = DiapoSalle && ecran == null ? "Projection fermée" : active.Destination;
        BarreTitre.Text = noir ? "PowerPoint · Noir" : "PowerPoint";
        BarreTitre.ToolTip = active.Libelle;
        BarreSous.Text = active.Libelle;
        BarreSous.Visibility = Visibility.Visible;
        BarreProgres.Visibility = Visibility.Collapsed;
        signatureProgres = "";
        Pastille.Visibility = Visibility.Collapsed;

        if (DiapoSalle) EgliseInfo.Text = "PowerPoint · " + active.Libelle;
    }

    void NaviguerDiapo(int sens)
    {
        if ((DiapoActive != null || onglet == "powerpoint") && PanneauPowerPoint.Child is PagePowerPoint page)
            page.Avancer(sens);
        else R.Bouger(sens);
    }

    void RetirerDirect()
    {
        if (DiapoActive != null) FinDiaporama();
        else R.Effacer();
    }
}
