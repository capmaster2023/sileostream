using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;

namespace MyVerse.Ui;

public partial class MainWindow
{
    DateTime dernierJour = DateTime.Today;
    bool attenteEquipe;
    static readonly string[] NomsEquipes = { "Dimanche", "Lundi", "Mardi", "Mercredi", "Jeudi", "Vendredi", "Samedi" };

    DayOfWeek jourEquipe = DateTime.Today.DayOfWeek;
    string? referenceEquipe;
    string NomEquipe => "Équipe du " + NomsEquipes[(int)jourEquipe].ToLowerInvariant();
    bool EquipeModifiee => referenceEquipe != null && referenceEquipe != R.EtatEquipe();

    internal void MarquerEquipeEnregistree()
    {
        referenceEquipe = R.EtatEquipe();
        EnregistrerEquipeBtn.Visibility = Visibility.Collapsed;
        AgendaTitre.Text = NomEquipe;
    }

    internal void VerifierEquipe()
    {
        bool changement = ComptesPc.EstAdmin && EquipeModifiee;
        EnregistrerEquipeBtn.Visibility = changement ? Visibility.Visible : Visibility.Collapsed;
    }

    void InitEquipes()
    {
        EquipesBtn.Click += (_, _) => MenuEquipes(EquipesBtn);
        EnregistrerEquipeBtn.Click += (_, _) => SauverJour();
        R.AgendaChange += VerifierEquipe;
        R.Change += VerifierEquipe;
        minuterieHorloge.Tick += (_, _) =>
        {
            // Les modifications du mélangeur ne lèvent pas toutes un événement de régie.
            VerifierEquipe();
            var maintenant = DateTime.Today;
            bool nouveau = dernierJour != maintenant;
            if (nouveau)
            {
                dernierJour = maintenant;
                attenteEquipe = jourEquipe != maintenant.DayOfWeek;
            }
            if (!attenteEquipe) return;
            if (EquipeOccupee() || EquipeModifiee)
            {
                if (nouveau) Toast("L’équipe changera après la fin du direct et l’enregistrement des modifications.");
                return;
            }
            ChargerJour(maintenant.DayOfWeek);
        };
    }

    bool EquipeOccupee() => DiapoActive != null || App.Direct.EnDirect || App.Audio.Recorder.AnyBusy || App.Audio.DestinationsActives.Count > 0
        || !IsEnabled || editionChant || R.Etat.AvecCalques || (!R.Etat.Vide && R.Cible is not CibleDefaut);

    void MenuEquipes(Button ancre)
    {
        if (!ComptesPc.EstAdmin) { MenuAgendas(); return; }
        var m = new ContextMenu();
        foreach (int i in new[] { 1, 2, 3, 4, 5, 6, 0 })
        {
            var jour = (DayOfWeek)i;
            var nom = NomsEquipes[i] + (jour == DateTime.Today.DayOfWeek ? "   (aujourd’hui)" : "");
            var ligne = Article(nom, () => ChargerJour(jour), jour == jourEquipe);
            ligne.ToolTip = R.ProgrammeEquipe(jour)?.Nom ?? "Préparer cette équipe";
            m.Items.Add(ligne);
        }
        m.Items.Add(new Separator());
        m.Items.Add(Article("Gérer les programmes…", MenuAgendas));
        if (R.JourConfigure(jourEquipe))
            m.Items.Add(Article("Désactiver ce profil…", () =>
            {
                if (!Dialogue.Confirmer(this, $"Retirer les réglages de l’équipe du {NomsEquipes[(int)jourEquipe].ToLowerInvariant()} ? Le programme reste disponible.", "Désactiver")) return;
                try { R.EnregistrerEquipe(jourEquipe, true); MarquerEquipeEnregistree(); }
                catch (Exception ex) { Toast(ex.Message); }
            }));
        Ouvrir(m, ancre, ancre == AgendaMenu ? PlacementMode.Bottom : PlacementMode.Right);
    }

    internal bool SauverJour()
    {
        if (!ComptesPc.EstAdmin) return false;
        try
        {
            R.EnregistrerEquipe(jourEquipe);
            MarquerEquipeEnregistree();
            Toast(NomEquipe + " · programme, Bible, chants, projection, son et caméras enregistrés.");
            return true;
        }
        catch (Exception e) { Journal.Erreur("profil d’équipe", e); Toast("Enregistrement impossible. " + e.Message); return false; }
    }

    internal void ChargerJour(DayOfWeek jour)
    {
        if (jour == jourEquipe) { attenteEquipe = false; return; }
        if (EquipeOccupee()) { Toast("Terminez le direct, l’enregistrement ou la projection avant de changer d’équipe."); return; }
        if (EquipeModifiee && (!Dialogue.Confirmer(this, $"Enregistrer les modifications avant de quitter « {NomEquipe} » ?", "Enregistrer et changer", "Rester ici") || !SauverJour())) return;
        attenteEquipe = false;
        try
        {
            if (!R.PreparerEquipe(jour)) { Toast("Le profil de cette équipe est illisible."); return; }
            jourEquipe = jour;
            elementChoisi = null;
            MarquerEquipeEnregistree();
            App.Audio.Apply();
            PageSon.RechargerEquipe();
            bool avant = chargement;
            chargement = true;
            try
            {
                var reg = App.Donnees.Reglages;
                Presentation.SelectedItem = Presentation.Items.OfType<ComboBoxItem>().FirstOrDefault(i => (string)i.Tag == reg.Presentation) ?? Presentation.Items[0];
                Taille.Value = Math.Clamp(reg.Taille, Taille.Minimum, Taille.Maximum);
                Qc.Clear();
                NumChant.Clear();
                OuvrirChant(null);
                ListeChantsMaj();
                MajTraduction();
                MajOutils();
            }
            finally { chargement = avant; }
            MarquerEquipeEnregistree();
            Toast($"Équipe du {NomsEquipes[(int)jour].ToLowerInvariant()} · {R.Agenda.Nom}");
        }
        catch (Exception e) { Journal.Erreur("chargement de l’équipe", e); Toast("Vérifiez le profil de cette équipe. " + e.Message); }
    }
}
