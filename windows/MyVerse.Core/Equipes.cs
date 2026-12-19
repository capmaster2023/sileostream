using System.Text.Json;
using MyVerse.Audio;

namespace MyVerse;

/// <summary>Profil hebdomadaire local. Le programme reste éditable et la bibliothèque reste commune.
/// Aucun compte, clé de diffusion ou horaire de direct n'est copié.</summary>
public sealed class ProfilEquipe
{
    public string AgendaId { get; set; } = "";
    public string Recueil { get; set; } = "";
    public string Bible { get; set; } = "";
    public string Seconde { get; set; } = "";
    public bool Traduction { get; set; }
    public string Theme { get; set; } = "nuit";
    public string Presentation { get; set; } = "plein";
    public bool Karaoke { get; set; }
    public bool CameraEnVignette { get; set; }
    public double Taille { get; set; } = 1;
    public string EcranDefaut { get; set; } = "noir";
    public int LignesDiapo { get; set; }
    public AudioConfiguration Audio { get; set; } = new();
    public string SourceStream { get; set; } = "";
    public bool Aucune { get; set; }
    public Dictionary<string, SourceDisplay> Cameras { get; set; } = new();
    public List<string> Grille { get; set; } = new();
}

public sealed partial class Regie
{
    string FichierEquipes => Path.Combine(donnees.Dossier, "equipes.json");
    Dictionary<DayOfWeek, ProfilEquipe>? equipes;
    Dictionary<DayOfWeek, ProfilEquipe> Equipes => equipes ??= MyVerse.Donnees.Lire<Dictionary<DayOfWeek, ProfilEquipe>>(FichierEquipes) ?? new();
    public bool JourConfigure(DayOfWeek jour) => Equipes.ContainsKey(jour);
    public Agenda? ProgrammeEquipe(DayOfWeek jour) =>
        Equipes.TryGetValue(jour, out var p) && p != null ? Agendas.FirstOrDefault(a => a.Id == p.AgendaId) : null;

    // Un jour encore vierge ne reprend jamais le programme d’une autre équipe.
    // À la migration, conserver le programme courant s’il n’est lié à aucun jour.
    public bool PreparerEquipe(DayOfWeek jour, bool demarrage = false)
    {
        if (ProgrammeEquipe(jour) != null) return ChargerEquipe(jour);
        var programme = Agendas.FirstOrDefault(a => a.JourPreparation == jour && !UtiliseAilleurs(a.Id, jour));
        if (programme == null && demarrage && Agenda.JourPreparation == null && !UtiliseAilleurs(Agenda.Id, jour))
            programme = Agenda;
        if (programme == null)
        {
            var nom = new System.Globalization.CultureInfo("fr-FR").DateTimeFormat.GetDayName(jour);
            programme = NouvelAgenda("Équipe du " + nom);
        }
        if (programme.JourPreparation != jour)
        {
            programme.JourPreparation = jour;
            donnees.SauverAgendas();
        }
        if (Agenda.Id != programme.Id) ChoisirAgenda(programme.Id);
        return true;
    }

    public bool UtiliseAilleurs(string id, DayOfWeek jour) =>
        Equipes.Any(kv => kv.Key != jour && kv.Value?.AgendaId == id);

    ProfilEquipe ProfilActuel()
    {
        var r = donnees.Reglages;
        var cameras = Annonces.Where(a => a.Source?.Type is "camera" or "mycam").ToArray();
        return new ProfilEquipe
        {
            AgendaId = Agenda.Id, Recueil = r.Recueil, Bible = Bibles.IdPrincipale, Seconde = Bibles.IdSeconde,
            Theme = r.Theme, Taille = r.Taille, Presentation = r.Presentation, EcranDefaut = EcranDefaut,
            Karaoke = r.Karaoke, CameraEnVignette = r.CameraEnVignette,
            Traduction = r.Traduction.Afficher, LignesDiapo = r.LignesDiapo,
            Audio = r.Audio, SourceStream = r.MyStreamSource, Aucune = r.MyStreamAucune,
            Cameras = cameras.ToDictionary(a => a.Id, a => a.Source!),
            Grille = cameras.Where(a => a.Grille).Select(a => a.Id).ToList()
        };
    }

    public string EtatEquipe() => JsonSerializer.Serialize(new { Profil = ProfilActuel(), Programme = Agenda });

    public void EnregistrerEquipe(DayOfWeek jour, bool retirer = false)
    {
        var calendrier = new Dictionary<DayOfWeek, ProfilEquipe>(Equipes);
        if (retirer) calendrier.Remove(jour);
        else
        {
            var profil = ProfilActuel();
            profil.Audio = AudioConfiguration.Copy(profil.Audio);
            calendrier[jour] = profil;
        }
        MyVerse.Donnees.Ecrire(FichierEquipes, JsonSerializer.Serialize(calendrier, MyVerse.Donnees.Json));
        equipes = calendrier;
    }

    /// <summary>Appeler à l'ouverture ou au changement de date, hors direct et enregistrement.</summary>
    public bool ChargerEquipe(DayOfWeek jour)
    {
        if (ProgrammeEquipe(jour) is not { } agenda) return false;
        var p = Equipes[jour];
        var r = donnees.Reglages;
        if (p.Audio == null || p.Cameras == null || p.Grille == null || p.SourceStream == null ||
            p.Cameras.Values.Any(source => source == null) || p.Taille is < 0.5 or > 1.6 ||
            p.Presentation is not ("plein" or "bandeau")) return false;
        var audio = AudioConfiguration.Copy(p.Audio);
        audio.Normalize();
        var principale = Bibles.InfoDe(p.Bible) != null && Bibles.Charger(p.Bible) != null ? p.Bible : "lsg";
        var seconde = p.Seconde != principale && Bibles.InfoDe(p.Seconde) != null && Bibles.Charger(p.Seconde) != null ? p.Seconde : "";
        // Les services détiennent une référence à la configuration de son du PC.
        r.Audio.Version = audio.Version;
        r.Audio.Sons = audio.Sons;
        r.Audio.Eglise = audio.Eglise;
        r.Audio.Casque = audio.Casque;
        r.Audio.VirtualSounds = audio.VirtualSounds;
        r.Audio.Profiles = audio.Profiles;
        r.Audio.Direct = audio.Direct;
        r.Audio.DossierChoisi = audio.DossierChoisi;
        AudioConfiguration.DossierParDefautChoisi = audio.DossierChoisi;
        foreach (var a in Annonces.Where(a => a.Source?.Type is "camera" or "mycam"))
        {
            if (p.Cameras.TryGetValue(a.Id, out var source) && source.Type == a.Source?.Type)
                a.Source = source;
            a.Grille = p.Grille.Contains(a.Id);
        }
        r.MyStreamSource = Annonces.Any(a => a.Id == p.SourceStream && SourceStreamPossible(a.Source)) ? p.SourceStream : "";
        r.MyStreamAucune = p.Aucune || (p.SourceStream.Length > 0 && r.MyStreamSource.Length == 0);
        StreamSuitEglise = false;
        r.Recueil = p.Recueil;
        r.Theme = p.Theme;
        r.Taille = p.Taille;
        r.Presentation = p.Presentation;
        r.Karaoke = p.Karaoke;
        r.CameraEnVignette = p.CameraEnVignette;
        r.EcranDefaut = p.EcranDefaut;
        r.LignesDiapo = p.LignesDiapo;
        r.Traduction.Afficher = p.Traduction;
        Etat = Etat with { Theme = p.Theme, Taille = p.Taille, Presentation = p.Presentation };
        OublierReprise();
        r.Agenda = agenda.Id;
        Bibles.Choisir(principale);
        Bibles.DefinirSeconde(seconde);
        ActualiserChant();
        if (Cible is CibleDefaut) { Vider(false); MontrerDefaut(); }
        donnees.SauverReglages();
        AnnoncesModifiees();
        AgendaChange?.Invoke();
        Signaler();
        return true;
    }
}
