using System.Runtime.CompilerServices;

namespace MyVerse;

public sealed partial class Regie
{
    // Les strophes peuvent être modifiées sur place, même pendant la préparation d'un culte.
    sealed record IndexSection(string Texte, (string Ligne, List<string> Mots)[] Lignes);
    static readonly ConditionalWeakTable<Section, IndexSection> lignesSections = new();

    static (string Ligne, List<string> Mots)[] LignesDe(Section s)
    {
        var t = s.Text ?? "";
        if (lignesSections.TryGetValue(s, out var c) && ReferenceEquals(c.Texte, t)) return c.Lignes;
        var l = t.Split('\n').Select(x => (x.Trim(), Recherche.Mots(x))).Where(x => x.Item2.Count > 0).ToArray();
        lignesSections.AddOrUpdate(s, new IndexSection(t, l));
        return l;
    }

    // Coût minimal d'une suite de mots, y compris à cheval sur deux lignes ou deux diapositives.
    // Une seule comparaison par paire de mots distincts dans toute la bibliothèque.
    sealed class RequeteChant
    {
        readonly List<string> mots;
        readonly int[] tolerances;
        readonly Dictionary<(int, string), int> distances = new();
        const int Absent = 1_000_000;

        public RequeteChant(List<string> mots)
        {
            this.mots = mots;
            tolerances = mots.Select(q => q.Any(char.IsDigit) ? 0 :
                q.Length >= 7 ? 2 : q.Length >= 4 || (q.Length == 3 && mots.Count > 1) ? 1 : 0).ToArray();
        }

        int Cout(int i, string mot)
        {
            string q = mots[i];
            if (mot == q) return 0;
            if (q.Length < 3) return Absent;
            if (i == mots.Count - 1 && mot.StartsWith(q, StringComparison.Ordinal)) return 1;
            int tol = tolerances[i];
            if (tol == 0 || Math.Abs(q.Length - mot.Length) > tol) return Absent;
            if (distances.TryGetValue((i, mot), out int d)) return d;
            d = Recherche.Distance(q, mot, tol);
            return distances[(i, mot)] = d <= tol ? d * 4 : Absent;
        }

        public (int Cout, string Extrait)? Evaluer(IEnumerable<(string Ligne, List<string> Mots)> lignes)
        {
            if (mots.Count == 0) return null;
            var couts = new int[mots.Count + 1];
            Array.Fill(couts, Absent);
            couts[0] = 0;
            string extrait = "";
            int actifs = 0;
            foreach (var (ligne, tokens) in lignes)
                foreach (var mot in tokens)
                {
                    // En sens inverse pour ne pas utiliser la même occurrence deux fois.
                    for (int i = Math.Min(actifs, mots.Count - 1); i >= 0; i--)
                    {
                        if (couts[i] >= Absent) continue;
                        int cout = couts[i] + Cout(i, mot);
                        if (cout < couts[i + 1])
                        {
                            couts[i + 1] = cout;
                            actifs = Math.Max(actifs, i + 1);
                            if (i + 1 == mots.Count)
                            {
                                extrait = ligne;
                                if (cout == 0) return (0, extrait);
                            }
                        }
                        if (i > 0) couts[i]++; // mot supplémentaire entre deux mots cherchés
                    }
                }
            return couts[^1] < Absent ? (couts[^1], extrait) : null;
        }
    }

    public IEnumerable<(Chant C, string Extrait)> ParolesProches(List<string> q)
    {
        var recherche = new RequeteChant(q);
        var res = new List<(Chant C, string Extrait, int Cout)>();
        foreach (var c in Chants.ToArray())
        {
            var paroles = recherche.Evaluer(c.Sections.ToArray().SelectMany(LignesDe));
            var titre = recherche.Evaluer(new[] { (c.Title, Recherche.Mots(c.Title)) });
            if (titre is { } t && (paroles == null || t.Cout <= paroles.Value.Cout))
                res.Add((c, t.Extrait, t.Cout));
            else if (paroles is { } p) res.Add((c, p.Extrait, p.Cout));
        }
        return res.OrderBy(x => x.Cout).Select(x => (x.C, x.Extrait));
    }
}
