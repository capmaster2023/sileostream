using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;

namespace MyVerse;

/// <summary>
/// Siloé Stream 2.2.0 : la recherche vocale (le micro de la barre de recherche). Le texte reconnu (Whisper, sur le PC) devient
/// une recherche : en mode Bible, les références dites à voix haute (« Jean chapitre 3 verset 16 », « Romains 8, 28 à 30 ») d'abord,
/// puis les versets dont les mots ressemblent à ce qui a été entendu (toutes les Bibles installées) ; en mode Chant, les chants
/// dont les paroles contiennent le plus de mots entendus (n'importe où dans le chant, fautes et mots « à l'oreille » tolérés).
/// </summary>
public static class RechercheVocale
{
    public const string Chant = "chant", Bible = "bible";

    static readonly Regex Crochets = new(@"\[[^\]]*\]|\([^)]*\)|\*[^*]*\*|♪+", RegexOptions.Compiled);
    static readonly Regex Espaces = new(@"\s+", RegexOptions.Compiled);

    /// <summary>Le texte de Whisper sans ses annotations (« [Musique] », « (applaudissements) », « ♪ »).</summary>
    public static string Nettoyer(string? texte)
    {
        var t = Crochets.Replace(texte ?? "", " ");
        t = Espaces.Replace(t, " ").Trim();
        // une hallucination fréquente de Whisper sur du silence ou de la musique
        if (Regex.IsMatch(t, @"^(sous-titr|merci d'avoir regard|thanks for watching|abonnez-vous)", RegexOptions.IgnoreCase)) return "";
        return t;
    }

    // Whisper écrit parfois « Jean chapitre trois, verset seize » en toutes lettres.
    static readonly string[] Petits = "zéro un deux trois quatre cinq six sept huit neuf dix onze douze treize quatorze quinze seize dix-sept dix-huit dix-neuf".Split(' ');

    static string NombreFrancais(int n)
    {
        if (n < 20) return Petits[n];
        if (n >= 100) return n == 100 ? "cent" : "cent-" + NombreFrancais(n - 100);
        int baseDix = n >= 80 ? 80 : n >= 60 ? 60 : n / 10 * 10;
        string dizaine = baseDix switch { 20 => "vingt", 30 => "trente", 40 => "quarante", 50 => "cinquante", 60 => "soixante", _ => "quatre-vingt" };
        int reste = n - baseDix;
        if (reste == 0) return n == 80 ? dizaine + "s" : dizaine;
        return dizaine + (baseDix != 80 && (reste == 1 || reste == 11) ? "-et-" : "-") + NombreFrancais(reste);
    }

    static readonly Dictionary<string, int> Nombres = Enumerable.Range(1, 176).ToDictionary(NombreFrancais, n => n);
    static readonly Regex NombreDit = new(@"\b(?:" + string.Join("|", Nombres.Keys.OrderByDescending(x => x.Length))
        .Replace("-", @"[-\s]+") + @")\b", RegexOptions.Compiled | RegexOptions.IgnoreCase);

    static string EnChiffres(string texte) => NombreDit.Replace(texte,
        m => Nombres[Regex.Replace(m.Value.ToLowerInvariant(), @"[-\s]+", "-")].ToString());

    static readonly Regex Plage = new(@"(\d+)\s*(?:à|a|au|jusqu'au|jusqu'à|jusqu’à|jusqu’au|-|–|to|through)\s*(\d+)", RegexOptions.Compiled | RegexOptions.IgnoreCase);
    static readonly Regex MotsInutiles = new(@"\b(chapitres?|chap|versets?|chapter|verses?|sura|mstari|umurongo|igice)\b\.?", RegexOptions.Compiled | RegexOptions.IgnoreCase);
    static readonly Regex Jetons = new(@"\d+(?:-\d+)?|[\p{L}][\p{L}'’]*", RegexOptions.Compiled);
    static readonly HashSet<string> Ordinaux = new(StringComparer.OrdinalIgnoreCase)
        { "1", "2", "3", "premier", "première", "premiere", "1er", "1re", "deuxième", "deuxieme", "second", "seconde", "troisième", "troisieme", "i", "ii", "iii", "first", "third" };

    /// <summary>
    /// Les références bibliques dites dans le texte, écrites pour la recherche (« jean 3 16-18 », « 1 jean 1 9 ») : un nom de livre
    /// (avec « premier », « 2 »… devant), un chapitre, peut-être un verset ou une suite de versets.
    /// </summary>
    public static List<string> References(string texte)
    {
        var t = MotsInutiles.Replace(EnChiffres(texte), " ");
        t = Plage.Replace(t, "$1-$2");
        var j = Jetons.Matches(t).Select(m => m.Value).ToList();
        static bool Nombre(string s) => char.IsDigit(s[0]);
        var l = new List<string>();
        for (int i = 1; i < j.Count; i++)
        {
            // un chapitre : un nombre juste après un mot
            if (!Nombre(j[i]) || Nombre(j[i - 1])) continue;
            string nums = j[i] + (i + 1 < j.Count && Nombre(j[i + 1]) ? " " + j[i + 1] : "");
            string? trouve = null;
            var simple = j[i - 1] + " " + nums;
            if (i >= 2 && Ordinaux.Contains(j[i - 2]) && Livres.Lire(j[i - 2] + " " + simple) is not null) trouve = j[i - 2] + " " + simple;
            else if (Livres.Lire(simple) is not null) trouve = simple;
            // un livre en deux mots (« Cantique des cantiques 2 ») : les deux derniers mots
            else if (i >= 3 && Livres.Lire(j[i - 3] + " " + j[i - 2] + " " + simple) is not null) trouve = j[i - 3] + " " + j[i - 2] + " " + simple;
            if (trouve != null)
            {
                l.RemoveAll(x => string.Equals(x, trouve, StringComparison.OrdinalIgnoreCase));
                l.Add(trouve);
            }
        }
        return l;
    }

    // les petits mots ne disent rien du chant
    static readonly HashSet<string> Vides = new()
    {
        "les", "des", "une", "est", "que", "qui", "dans", "pour", "avec", "sur", "pas", "par", "mon", "ton", "son", "nos", "vos", "ses", "mes", "tes",
        "ils", "elle", "nous", "vous", "tout", "tous", "mais", "aux", "the", "and", "you", "for", "are", "with", "his", "her", "our", "your", "this", "that",
        "was", "him", "its", "all", "not", "but", "cet", "cette", "ces", "leur", "leurs", "comme", "plus", "car",
    };

    sealed class MotsDuChant { public string Texte = ""; public HashSet<string> Mots = new(); public HashSet<string>? Sons; }
    static readonly ConditionalWeakTable<Chant, MotsDuChant> cache = new();

    static MotsDuChant Mots(Chant c)
    {
        var texte = c.Title + "\n" + string.Join("\n", c.Sections.Select(s => s.Text));
        if (cache.TryGetValue(c, out var m) && m.Texte == texte) return m;
        m = new MotsDuChant { Texte = texte, Mots = Recherche.Mots(texte).ToHashSet() };
        cache.AddOrUpdate(c, m);
        return m;
    }

    /// <summary>Les chants qui contiennent le plus de mots entendus (note de 0 à 1) et la ligne qui en contient le plus.</summary>
    public static List<(Chant C, double Note, string Extrait)> ChantsProches(IEnumerable<Chant> chants, string texte, int limite = 6)
    {
        var q = Recherche.Mots(texte).Where(w => w.Length >= 3 && !Vides.Contains(w)).Distinct().ToList();
        var res = new List<(Chant, double, string)>();
        if (q.Count < 2) return res;
        var sons = q.Select(Recherche.Son).ToList();
        foreach (var c in chants)
        {
            var m = Mots(c);
            if (m.Mots.Count == 0) continue;
            double note = 0;
            for (int i = 0; i < q.Count; i++)
            {
                var w = q[i];
                if (m.Mots.Contains(w)) { note += 1; continue; }
                int tol = w.Length >= 6 ? 2 : 1;
                bool proche = false;
                foreach (var x in m.Mots)
                    if (Math.Abs(x.Length - w.Length) <= tol && Recherche.Distance(w, x, tol) <= tol) { proche = true; break; }
                if (!proche)
                {
                    m.Sons ??= m.Mots.Select(Recherche.Son).ToHashSet();
                    proche = m.Sons.Contains(sons[i]);
                }
                if (proche) note += 0.75;
            }
            double ratio = note / q.Count;
            if (ratio >= 0.45 && note >= 1.5) res.Add((c, ratio, Extrait(c, q)));
        }
        return res.OrderByDescending(x => x.Item2).Take(limite).ToList();
    }

    static string Extrait(Chant c, List<string> q)
    {
        string meilleure = "";
        int max = -1;
        foreach (var ligne in c.Sections.SelectMany(s => s.Text.Split('\n')).Select(l => l.Trim()).Where(l => l.Length > 0))
        {
            int n = Recherche.Mots(ligne).Count(q.Contains);
            if (n > max) { max = n; meilleure = ligne; }
        }
        return meilleure;
    }

    /// <summary>Toutes les Bibles installées (principale d'abord), pour chercher un verset lu dans n'importe quelle langue.</summary>
    static List<Bible> ToutesLesBibles(Regie regie)
    {
        var l = regie.Bibles.Versions();
        foreach (var info in regie.Bibles.Toutes())
            if (l.All(b => b.Id != info.Id) && regie.Bibles.Charger(info.Id) is { } b) l.Add(b);
        return l;
    }

    public const string Auto = "auto";
    public const string Kirundi = "kirundi";
    public sealed record Analyse(List<ResultatCommande> Resultats, ResultatCommande? Ouvrir)
    {
        public Ref? Contexte { get; init; }
    }

    public static List<ResultatCommande> Chercher(Regie regie, string entendu, string mode, string? recueil, int limite = 8)
        => Analyser(regie, entendu, mode, recueil, limite).Resultats;

    /// <summary>Une citation explicite prime sur les ressemblances. Dans le doute, proposer sans naviguer.</summary>
    public static Analyse Analyser(Regie regie, string entendu, string mode, string? recueil, int limite = 8, Ref? contexte = null)
    {
        var texte = Nettoyer(entendu);
        var res = new List<ResultatCommande>();
        if (texte.Length == 0 || limite <= 0) return new(res, null);
        var principale = regie.Bibles.Principale;
        if (mode == Kirundi)
        {
            // Ce mode écoute exclusivement des références, jamais les mots du sermon.
            var citations = BibleKirundi.References(texte, principale, ref contexte);
            foreach (var r in citations.AsEnumerable().Reverse().Distinct().Take(limite))
            {
                var lignes = principale.Versets(r.B, r.C);
                res.Add(new ResultatCommande("BIBLE", Livres.Libelle(r.B, r.C, r.V1, r.V2),
                    r.V1 == 0 ? $"Chapitre entier · {lignes.Count} versets" : lignes[r.V1 - 1], Ref: r));
            }
            // Un nouveau chapitre seul ne doit pas rouvrir un ancien verset du tampon.
            var dernier = res.FirstOrDefault();
            return new(res, dernier?.Ref is { V1: > 0 } v && contexte is Ref c && c.B == v.B && c.C == v.C ? dernier : null)
                { Contexte = contexte };
        }
        if (mode != Chant)
        {
            // La plus récente d'abord : le début peut appartenir à l'extrait précédent.
            foreach (var citation in References(texte).AsEnumerable().Reverse())
            {
                if (Livres.Lire(citation) is not Ref r) continue;
                if (principale.NombreChapitres(r.B) == 1 && r.C > 1 && r.V1 == 0)
                    r = new Ref(r.B, 1, r.C, r.C);
                if (principale.Borner(r) is not Ref valide || (r.V1 > 0 && valide != r)) continue;
                if (res.Any(x => x.Ref == r)) continue;
                var lignes = principale.Versets(r.B, r.C);
                res.Add(new ResultatCommande("BIBLE", Livres.Libelle(r.B, r.C, r.V1, r.V2),
                    r.V1 == 0 ? $"Chapitre entier · {lignes.Count} versets" : lignes[r.V1 - 1], Ref: r));
                if (res.Count == limite) break;
            }
            if (res.Count > 0) return new(res, res.FirstOrDefault(x => x.Ref is { V1: > 0 }));
        }
        if (mode != Bible && texte.Any(char.IsDigit))
        {
            var numero = Regex.Match(texte, @"\b(?:chant|cantique|hymne)\s*(?:numéro|n°)?\s*(\d+)\b", RegexOptions.IgnoreCase);
            var commande = numero.Success ? "chant " + numero.Groups[1].Value : texte;
            res.AddRange(regie.Commande(commande, recueil, false).Where(x => x.ChantId != null).Take(limite));
            if (res.Count > 0) return new(res, numero.Success && res.Count == 1 ? res[0] : null);
        }

        var mots = Recherche.Mots(texte);
        var candidats = new List<(ResultatCommande Resultat, double Score, bool Sur)>();
        if (mode != Chant && mots.Count >= 3)
        {
            foreach (var v in Recherche.Chercher(ToutesLesBibles(regie), texte, Math.Max(2, limite), out _))
            {
                var r = new Ref(v.B, v.C, v.V, v.V);
                var item = new ResultatCommande("BIBLE", Livres.Libelle(v.B, v.C, v.V), v.Texte, Ref: r);
                // La recherche biblique accorde jusqu'à 30 % de bonus aux mots consécutifs.
                candidats.Add((item, v.Note / 1.3, v.Note >= 1.02 && mots.Distinct().Count() >= 5 && principale.Borner(r) == r));
            }
        }
        if (mode != Bible)
        {
            int utiles = mots.Where(w => w.Length >= 3 && !Vides.Contains(w)).Distinct().Count();
            foreach (var (c, note, extrait) in ChantsProches(regie.Chants.ToArray(), texte))
            {
                var item = new ResultatCommande("CHANT", c.Title, (c.Author.Length > 0 ? c.Author + " · " : "") + "« " + extrait + " »", ChantId: c.Id);
                candidats.Add((item, note, utiles >= 3 && note >= 0.85));
            }
            if (candidats.Count == 0 && texte.Length >= 3 && mode == Chant)
                res.AddRange(regie.Filtrer(texte, null).Take(limite).Select(c => new ResultatCommande("CHANT", c.Title, c.Author, ChantId: c.Id)));
        }
        var tries = candidats.OrderByDescending(x => x.Score).ToList();
        res.AddRange(tries.Take(limite).Select(x => x.Resultat));
        bool net = tries.Count > 0 && tries[0].Sur && (tries.Count == 1 || tries[0].Score - tries[1].Score >= 0.08);
        return new(res, net ? tries[0].Resultat : null);
    }
}
