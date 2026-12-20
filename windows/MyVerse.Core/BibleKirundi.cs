using System.Text.RegularExpressions;

namespace MyVerse;

/// <summary>Références parlées. L'ordre des noms BKC est celui de Livres.
/// Les versets sont toujours lus et vérifiés dans la Bible installée.</summary>
public static class BibleKirundi
{
    // https://www.bible.com/versions/3264-bkc-bibiliya-mu-kirundi-coroshe
    static readonly string[] Noms =
    {
        "Itanguriro", "Kuvayo", "Abalewi", "Guharura", "Gusubiramwo", "Yosuwa",
        "Abacamanza", "Rusi", "1 Samweli", "2 Samweli", "1 Abami", "2 Abami",
        "1 Ngoma", "2 Ngoma", "Ezira", "Nehemiya", "Esiteri", "Yobu",
        "Zaburi", "Imigani", "Umusiguzi", "Indirimbo", "Yesaya", "Yeremiya",
        "Intimba", "Ezekiyeli", "Daniyeli", "Hoseya", "Yoweli", "Amosi",
        "Obadiya", "Yona", "Mika", "Nahumu", "Habakuki", "Zefaniya",
        "Hagayi", "Zakariya", "Malaki", "Matayo", "Mariko", "Luka",
        "Yohana", "Ivyakozwe", "Roma", "1 Korinto", "2 Korinto", "Galatiya",
        "Efeso", "Filipi", "Kolosayi", "1 Tesalonike", "2 Tesalonike", "1 Timoteyo",
        "2 Timoteyo", "Tito", "Filemoni", "Abaheburayo", "Yakobo", "1 Petero",
        "2 Petero", "1 Yohana", "2 Yohana", "3 Yohana", "Yuda", "Ivyahishuwe",
    };
    public static string Nom(int b) => Noms[b];

    static readonly Dictionary<string, int> LivresParNom = Noms.Select((s, b) => (s, b))
        .ToDictionary(p => Texte.Norm(p.s), p => p.b);
    static readonly Dictionary<string, string> Alias = new()
    {
        ["yohani"] = "yohana", ["yohanna"] = "yohana", ["abaroma"] = "roma",
        ["abakorinto"] = "korinto", ["abagalatiya"] = "galatiya", ["abanyefeso"] = "efeso",
        ["abafilipi"] = "filipi", ["abakolosayi"] = "kolosayi", ["abatesalonike"] = "tesalonike",
        ["abanyatesalonike"] = "tesalonike", ["abaheburani"] = "abaheburayo",
        ["ivyahishuriwe"] = "ivyahishuwe", ["zabuli"] = "zaburi", ["samueli"] = "samweli"
    };

    static int Unite(string s) => s switch
    {
        "mbere" or "rimwe" or "umwe" or "imwe" or "kimwe" or "mwe" => 1,
        "kabiri" or "ibiri" or "babiri" or "bibiri" or "biri" => 2,
        "gatatu" or "itatu" or "batatu" or "bitatu" or "tatu" => 3,
        "kane" or "ine" or "bane" or "bine" => 4,
        "gatanu" or "itanu" or "batanu" or "bitanu" or "tanu" => 5,
        "gatandatu" or "itandatu" or "batandatu" or "bitandatu" or "tandatu" => 6,
        "indwi" or "ndwi" => 7, "umunani" or "munani" => 8,
        "icenda" or "cenda" or "icyenda" => 9,
        _ => 0
    };
    static int Ordre(string s) => s switch { "1" => 1, "2" => 2, "3" => 3, _ => Unite(s) };
    static bool Chapitre(string s) => s is "igice" or "gice" or "ikigabane" or "kigabane" or "chapitre";
    static bool Verset(string s) => s is "umurongo" or "murongo" or "imirongo" or "mirongo" or "verset" or "versets";
    static bool Lien(string s) => s is "ca" or "c" or "cya" or "wa" or "w" or "ya" or "y" or "rya" or "ka"
        or "uwa" or "ica" or "kigira" or "ugira" or "hagati" or "ku" or "k" or "mu" or "muri" or "kuri" or "kuva";

    // Découper aussi les contractions rendues sans apostrophe par un moteur vocal.
    static readonly Regex Mots = new(@"[a-z]+|\d+|[-–]", RegexOptions.Compiled);
    static readonly Regex Colles = new(@"\b(mirongw?|n|na|w|c|y)(?=ibiri\b|itatu\b|ine\b|itanu\b|itandatu\b|indwi\b|umunani\b|icenda\b|icumi\b|ijana\b|umwe\b|gatatu\b|gatanu\b|gatandatu\b|kabiri\b|kane\b|rimwe\b)", RegexOptions.Compiled);

    sealed class Lecture(string texte)
    {
        readonly string[] mots = Mots.Matches(Colles.Replace(Texte.Norm(texte), "$1 ")).Select(m => m.Value).ToArray();
        string Mot(int i) => i >= 0 && i < mots.Length ? mots[i] : "";
        void Liens(ref int i)
        {
            int fin = i + 4;
            while (i < fin && Lien(Mot(i))) i++;
        }

        // En kirundi, une centaine, une dizaine et une unité sont reliées par na / n’.
        // Si l’extrait se termine sur « cumi na », attendre la suite au lieu d’ouvrir le verset 10.
        int Nombre(ref int i)
        {
            if (int.TryParse(Mot(i), out int chiffre)) { i++; return chiffre is >= 1 and <= 176 ? chiffre : -1; }
            int n = 0;
            if (Mot(i) is "ijana" or "jana")
            {
                n = 100; i++;
                if (Mot(i) is not ("na" or "n")) return n;
                i++;
            }
            if (Mot(i) is "icumi" or "cumi") { n += 10; i++; }
            else if (Mot(i) is "mirongo" or "mirongw" or "mirong")
            {
                int d = Unite(Mot(i + 1));
                if (d < 2) return -1;
                n += 10 * d;
                i += 2;
            }
            if (n % 100 > 0)
            {
                if (Mot(i) is not ("na" or "n")) return n;
                i++;
            }
            int u = Unite(Mot(i));
            if (u == 0) return n > 0 ? -1 : 0;
            i++;
            return n + u;
        }

        int Livre(int position, int finPrecedente, ref int suite)
        {
            string nom = Alias.GetValueOrDefault(Mot(position), Mot(position));
            if (LivresParNom.ContainsKey("1 " + nom))
            {
                int avant = position - 1;
                if (Mot(avant) is "ca" or "c" or "ya" or "rya" or "ku" or "kwa") avant--;
                // Dans « Itanguriro 1:1 Yohana 3:16 », le dernier 1 est déjà consommé.
                int rang = avant >= finPrecedente ? Ordre(Mot(avant)) : 0;
                if (rang == 0 && Mot(suite) is "wa" or "ya" or "rya" or "ca" or "ubwa" or "uwa")
                {
                    rang = Ordre(Mot(suite + 1));
                    if (rang > 0) suite += 2;
                }
                if (rang != 0) return LivresParNom.GetValueOrDefault(rang + " " + nom, -1);
                if (nom != "yohana") return -1;
            }
            if (nom == "ivyakozwe" && Mot(suite) == "n" && Mot(suite + 1) == "intumwa") suite += 2;
            if (nom == "indirimbo" && Mot(suite) is "ya" or "y" && Mot(suite + 1) is "salomo" or "indirimbo") suite += 2;
            return LivresParNom.GetValueOrDefault(nom, -1);
        }

        public List<Ref> Lire(Bible bible, ref Ref? contexte)
        {
            var refs = new List<Ref>();
            int finPrecedente = 0;
            for (int i = 0; i < mots.Length; i++)
            {
                int k = i + 1;
                int b = Livre(i, finPrecedente, ref k);
                bool livre = b >= 0;
                if (livre)
                {
                    contexte = new Ref(b, 0, 0, 0);
                    Liens(ref k);
                }
                else
                {
                    if (contexte is not Ref ancien || !(Chapitre(Mot(i)) || Verset(Mot(i)))) continue;
                    b = ancien.B;
                    k = i;
                }
                int c = contexte?.C ?? 0;
                bool chapitre = Chapitre(Mot(k));
                if (chapitre) { k++; Liens(ref k); }
                // Mirongo ibiri signifie vingt. Ku mirongo ya ... introduit les versets.
                bool suiteVerset = Verset(Mot(k)) && !(Mot(k) == "mirongo" && Unite(Mot(k + 1)) > 0);
                if (!suiteVerset || chapitre)
                {
                    c = Nombre(ref k);
                    if (c <= 0 || c > 176)
                    {
                        if (chapitre) contexte = new Ref(b, 0, 0, 0);
                        continue;
                    }
                    Liens(ref k);
                }
                else if (bible.NombreChapitres(b) == 1) c = 1;
                if (c == 0) continue;

                bool marqueur = Verset(Mot(k)) && !(Mot(k) == "mirongo" && Unite(Mot(k + 1)) > 0);
                if (marqueur) { k++; Liens(ref k); }
                int v = Nombre(ref k);
                if (!chapitre && !marqueur && v == 0 && c > 1 && bible.NombreChapitres(b) == 1)
                {
                    v = c;
                    c = 1;
                }
                int fin = v;
                if (v > 0 && Mot(k) is "-" or "–" or "gushika" or "gushikira" or "kugeza" or "kugera")
                {
                    k++; Liens(ref k);
                    if (Verset(Mot(k))) { k++; Liens(ref k); }
                    fin = Nombre(ref k);
                }
                i = Math.Max(i, k - 1);
                finPrecedente = k;
                if (bible.Versets(b, c).Count == 0) { contexte = null; continue; }
                contexte = new Ref(b, c, 0, 0);
                if (v < 0 || (marqueur && v == 0) || fin < v) continue;
                var r = new Ref(b, c, v, fin);
                if (v != 0 && bible.Borner(r) != r) continue;
                refs.Add(r);
            }
            return refs;
        }
    }

    public static List<Ref> References(string texte, Bible bible, ref Ref? contexte)
        => new Lecture(texte).Lire(bible, ref contexte);
}
