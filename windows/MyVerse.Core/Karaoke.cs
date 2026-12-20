namespace MyVerse;

public sealed partial class Regie
{
    public bool KaraokeActif => donnees.Reglages.Karaoke;

    /// <summary>Recompose le chant en cours sans changer de programme ni modifier les paroles enregistrées.</summary>
    public void ActiverKaraoke(bool actif)
    {
        if (KaraokeActif == actif) return;
        donnees.Reglages.Karaoke = actif;
        donnees.SauverReglages();
        ActualiserChant();
        if (cibleRetiree is CibleChant cc) cibleRetiree = cc with { Ligne = 0 };
        AgendaChange?.Invoke();
        TraductionChange?.Invoke();
        Signaler();
    }

    public static string[] LignesChant(Section s) =>
        s.Text.Split(new[] { '\r', '\n' }, StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);

    // Même ordre pour le programme, la navigation hors programme et la télécommande.
    IEnumerable<DiapoAgenda> DiaposChant(Chant c)
    {
        for (int i = 0; i < c.Sections.Count; i++)
        {
            var section = c.Sections[i];
            string nom = section.Label.Length > 0 ? section.Label : $"Strophe {i + 1}";
            if (!KaraokeActif)
            {
                yield return new DiapoAgenda(nom, section.Text, new CibleChant(c.Id, i));
                continue;
            }
            var lignes = LignesChant(section);
            for (int j = 0; j < lignes.Length; j++)
                yield return new DiapoAgenda($"{nom} · {j + 1}/{lignes.Length}", lignes[j], new CibleChant(c.Id, i, j));
        }
    }

    DiapoAgenda? VoisineChant(CibleChant cc, int sens)
    {
        if (Trouver(cc.Id) is not { } c) return null;
        var d = DiaposChant(c).ToList();
        int i = d.FindIndex(x => x.Cible == cc);
        return i >= 0 && i + sens >= 0 && i + sens < d.Count ? d[i + sens] : null;
    }

    /// <summary>La deuxième ligne peut commencer une autre strophe, jamais le chant suivant.</summary>
    EtatEcran? EcranChant(CibleChant cible, out CibleChant position)
    {
        position = cible with { Ligne = 0 };
        var c = Trouver(cible.Id);
        int i = cible.I;
        if (c == null || i < 0 || i >= c.Sections.Count) return null;
        var e = Neutre() with { Mode = "chant" };
        if (!KaraokeActif)
            return e with
            {
                Lignes = c.Sections[i].Text.Split('\n').Where(l => l.Trim().Length > 0).ToArray(),
                Second = SecondChant(c, i)
            };

        var lignes = LignesChant(c.Sections[i]);
        while (lignes.Length == 0 && i + 1 < c.Sections.Count)
            lignes = LignesChant(c.Sections[++i]);
        if (lignes.Length == 0) return null;
        int j = Math.Clamp(cible.Ligne, 0, lignes.Length - 1);
        position = new CibleChant(c.Id, i, j);
        string? suite = lignes.ElementAtOrDefault(j + 1);
        for (int k = i + 1; suite == null && k < c.Sections.Count; k++)
            suite = LignesChant(c.Sections[k]).FirstOrDefault();
        return e with { Karaoke = true, Lignes = suite == null ? new[] { lignes[j] } : new[] { lignes[j], suite } };
    }

    bool PlacerChant(CibleChant cc)
    {
        var e = EcranChant(cc, out var position);
        if (e == null) return false;
        Cible = position;
        Etat = e with { Calques = Etat.Calques, Rang = Etat.Rang };
        return true;
    }

    void ActualiserChant()
    {
        if (Cible is CibleChant cc) PlacerChant(cc);
    }
}
