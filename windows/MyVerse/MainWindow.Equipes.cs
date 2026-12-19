using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;

namespace MyVerse.Ui;

public partial class MainWindow
{
    DateTime dernierJour = DateTime.Today;
    bool attenteEquipe;
    static readonly string[] NomsEquipes = { "Dimanche", "Lundi", "Mardi", "Mercredi", "Jeudi", "Vendredi", "Samedi" };

    void InitEquipes()
    {
        EquipesBtn.Click += (_, _) => MenuEquipes();
        minuterieHorloge.Tick += (_, _) =>
        {
            var aujourdhui = DateTime.Today;
            if (aujourdhui == dernierJour && !attenteEquipe) return;
            bool nouveau = dernierJour != aujourdhui;
            dernierJour = aujourdhui;
            attenteEquipe = R.JourConfigure(aujourdhui.DayOfWeek);
            if (!attenteEquipe) return;
            if (EquipeOccupee())
            {
                if (nouveau) Toast("Changement d’équipe en attente de la fin du direct, de l’enregistrement ou de la projection.");
                return;
            }
            ChargerJour(aujourdhui.DayOfWeek);
        };
    }

    bool EquipeOccupee() => App.Direct.EnDirect || App.Audio.Recorder.AnyBusy || App.Audio.DestinationsActives.Count > 0
        || !IsEnabled || editionChant || R.Etat.AvecCalques || (!R.Etat.Vide && R.Cible is not CibleDefaut);

    void MenuEquipes()
    {
        if (!ComptesPc.EstAdmin) return;
        var m = new ContextMenu();
        m.Items.Add(new MenuItem { Header = "Programme, Bible, recueil, projection, son et caméras", IsEnabled = false });
        m.Items.Add(new Separator());
        foreach (int i in new[] { 1, 2, 3, 4, 5, 6, 0 })
        {
            var jour = (DayOfWeek)i;
            string nom = NomsEquipes[i];
            var programme = R.ProgrammeEquipe(jour);
            bool present = R.JourConfigure(jour);
            var ligne = new MenuItem
            {
                Header = nom + (jour == DateTime.Today.DayOfWeek ? " (aujourd’hui)" : "") + "    ·    " +
                    (programme?.Nom ?? (present ? "Programme supprimé" : "Non configuré")),
                FontWeight = jour == DateTime.Today.DayOfWeek ? FontWeights.Bold : FontWeights.Normal
            };
            ligne.Items.Add(Article("Enregistrer les réglages actuels pour " + nom.ToLowerInvariant(), () =>
            {
                var autre = Enum.GetValues<DayOfWeek>().FirstOrDefault(j => j != jour && R.ProgrammeEquipe(j)?.Id == R.Agenda.Id, jour);
                string partage = autre == jour ? "" : $"\n\nLe programme est aussi utilisé le {NomsEquipes[(int)autre].ToLowerInvariant()}. Créez un nouveau culte pour avoir deux listes distinctes.";
                if (!Dialogue.Confirmer(this, $"{nom} chaque semaine\n\nLe programme « {R.Agenda.Nom} » reste modifiable. Les réglages actuels de Bible, recueil, projection, son et caméras seront mémorisés. Pour les mettre à jour, réenregistrez ce jour." + partage,
                    present ? "Remplacer le profil" : "Enregistrer")) return;
                SauverJour(jour, false);
            }));
            if (programme != null) ligne.Items.Add(Article("Charger maintenant", () => ChargerJour(jour)));
            if (present) ligne.Items.Add(Article("Désactiver ce jour", () =>
            {
                if (Dialogue.Confirmer(this, $"Retirer le profil du {nom.ToLowerInvariant()} ? Le programme reste disponible.", "Désactiver"))
                    SauverJour(jour, true);
            }));
            m.Items.Add(ligne);
        }
        Ouvrir(m, EquipesBtn, PlacementMode.Bottom);
    }

    void SauverJour(DayOfWeek jour, bool retirer)
    {
        try
        {
            R.EnregistrerEquipe(jour, retirer);
            if (jour == DateTime.Today.DayOfWeek) attenteEquipe = false;
            Toast(NomsEquipes[(int)jour] + (retirer ? " · profil désactivé." : " · profil enregistré pour chaque semaine."));
        }
        catch (Exception e) { Journal.Erreur("profil d’équipe", e); Toast("Enregistrement impossible. " + e.Message); }
    }

    void ChargerJour(DayOfWeek jour)
    {
        if (EquipeOccupee()) { Toast("Terminez le direct, l’enregistrement ou la projection avant de changer d’équipe."); return; }
        attenteEquipe = false;
        try
        {
            if (!R.ChargerEquipe(jour)) { Toast("Le programme de cette équipe est introuvable."); return; }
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
            Toast($"Équipe du {NomsEquipes[(int)jour].ToLowerInvariant()} · {R.Agenda.Nom}");
        }
        catch (Exception e) { Journal.Erreur("chargement de l’équipe", e); Toast("Vérifiez le profil de cette équipe. " + e.Message); }
    }
}
