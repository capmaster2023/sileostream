package ca.siloestream.app

/** Livres de la BKC dans l'ordre de Books, indépendamment de la traduction affichée. */
object BibleKirundi {
    val noms = listOf(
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
    )
    private val livres = noms.mapIndexed { b, s -> s.lowercase() to b }.toMap()
    private val alias = mapOf(
        "yohani" to "yohana", "yohanna" to "yohana", "abaroma" to "roma", "abakorinto" to "korinto",
        "abagalatiya" to "galatiya", "abanyefeso" to "efeso", "abafilipi" to "filipi", "abakolosayi" to "kolosayi",
        "abatesalonike" to "tesalonike", "abanyatesalonike" to "tesalonike", "abaheburani" to "abaheburayo",
        "ivyahishuriwe" to "ivyahishuwe", "zabuli" to "zaburi", "samueli" to "samweli",
    )
    private val unites = listOf(
        "mbere rimwe umwe imwe kimwe mwe", "kabiri ibiri babiri bibiri biri", "gatatu itatu batatu bitatu tatu",
        "kane ine bane bine", "gatanu itanu batanu bitanu tanu", "gatandatu itandatu batandatu bitandatu tandatu",
        "indwi ndwi", "umunani munani", "icenda cenda icyenda"
    ).flatMapIndexed { i, s -> s.split(" ").map { it to i + 1 } }.toMap()
    private val chapitres = setOf("igice", "gice", "ikigabane", "kigabane", "chapitre")
    private val versets = setOf("umurongo", "murongo", "imirongo", "mirongo", "verset", "versets")
    private val liens = setOf("ca", "c", "cya", "wa", "w", "ya", "y", "rya", "ka", "uwa", "ica", "kigira", "ugira", "ku", "k", "mu", "muri", "kuri", "kuva")
    private val colles = Regex("""\b(mirongw?|n|na|w|c|y)(?=ibiri\b|itatu\b|ine\b|itanu\b|itandatu\b|indwi\b|umunani\b|icenda\b|icumi\b|ijana\b|umwe\b|gatatu\b|gatanu\b|gatandatu\b|kabiri\b|kane\b|rimwe\b)""")
    private val jetons = Regex("""[a-z]+|\d+|[-–]""")
    val vocabulaire = ArrayList(noms + listOf("igice", "umurongo", "imirongo", "mbere", "kabiri", "gatatu",
        "kane", "gatanu", "gatandatu", "indwi", "umunani", "icenda", "icumi", "mirongo", "ijana"))

    data class Resultat(val trouvailles: List<Detecteur.Trouvaille>, val contexte: Ref?)

    fun trouver(texte: String, bible: BibleTexte, precedent: Ref?): Resultat {
        val t = jetons.findAll(colles.replace(Books.normRef(texte), "$1 ")).map { it.value }.toList()
        fun mot(pos: Int) = t.getOrNull(pos).orEmpty()
        var contexte = precedent
        val res = mutableListOf<Detecteur.Trouvaille>()
        var k = 0
        fun liens() { val fin = k + 4; while (k < fin && mot(k) in BibleKirundi.liens) k++ }
        fun marqueur() = mot(k) in versets && !(mot(k) == "mirongo" && mot(k + 1) in unites)
        fun nombre(): Int {
            mot(k).toIntOrNull()?.let { k++; return if (it in 1..176) it else -1 }
            var n = 0
            if (mot(k) in listOf("ijana", "jana")) {
                n = 100; k++
                if (mot(k) !in listOf("na", "n")) return n
                k++
            }
            when (mot(k)) {
                "icumi", "cumi" -> { n += 10; k++ }
                "mirongo", "mirong", "mirongw" -> {
                    val d = unites[mot(k + 1)] ?: return -1
                    if (d < 2) return -1
                    n += d * 10; k += 2
                }
            }
            if (n % 100 > 0) {
                if (mot(k) !in listOf("na", "n")) return n
                k++
            }
            val u = unites[mot(k)] ?: return if (n > 0) -1 else 0
            k++
            return n + u
        }
        var i = 0
        var finPrecedente = 0
        while (i < t.size) {
            val pos = i++
            k = i
            var nom = alias[mot(pos)] ?: mot(pos)
            if ("1 $nom" in livres) {
                var j = pos - 1
                if (mot(j) in listOf("ca", "c", "ya", "rya", "ku", "kwa")) j--
                var rang = if (j >= finPrecedente) unites[mot(j)] ?: mot(j).toIntOrNull() else null
                if (rang == null && mot(k) in listOf("wa", "ya", "rya", "ca", "ubwa", "uwa")) {
                    rang = unites[mot(k + 1)] ?: mot(k + 1).toIntOrNull()
                    if (rang != null) k += 2
                }
                if (rang != null) nom = "$rang $nom"
                else if (nom != "yohana") { contexte = null; continue }
            }
            val b = livres[nom] ?: contexte?.b ?: continue
            if (nom in livres) {
                contexte = Ref(b, 0, 0, 0)
                if (nom == "ivyakozwe" && mot(k) == "n" && mot(k + 1) == "intumwa") k += 2
                if (nom == "indirimbo" && mot(k) in listOf("y", "ya") && mot(k + 1) in listOf("salomo", "indirimbo")) k += 2
                liens()
            } else {
                if (nom !in chapitres && nom !in versets) continue
                k = pos
            }
            var c = contexte?.c ?: 0
            val chapitre = mot(k) in chapitres
            if (chapitre) { k++; liens() }
            if (chapitre || !marqueur()) {
                c = nombre()
                if (c <= 0) {
                    if (chapitre) contexte = Ref(b, 0, 0, 0)
                    continue
                }
                liens()
            } else if (bible.chapitres(b) == 1) c = 1
            if (c <= 0) continue
            val verset = marqueur()
            if (verset) { k++; liens() }
            var v = nombre()
            if (!chapitre && !verset && v == 0 && c > 1 && bible.chapitres(b) == 1) { v = c; c = 1 }
            var fin = v
            if (v > 0 && mot(k) in listOf("-", "–", "gushika", "gushikira", "kugeza", "kugera")) {
                k++; liens()
                if (marqueur()) { k++; liens() }
                fin = nombre()
            }
            i = maxOf(i, k)
            finPrecedente = k
            if (bible.versets(b, c).isEmpty()) { contexte = null; continue }
            contexte = Ref(b, c, 0, 0)
            if (v < 0 || (verset && v == 0) || fin < v) continue
            val r = Ref(b, c, v, fin)
            if (v == 0 || bible.borner(r) == r) res.add(Detecteur.Trouvaille(r, v > 0, k))
        }
        return Resultat(res, contexte)
    }
}
