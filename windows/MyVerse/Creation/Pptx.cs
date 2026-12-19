using System.IO.Compression;
using System.Xml.Linq;

namespace MyVerse.Ui.Creation;

/// <summary>Présentation 16:9, zones de texte PowerPoint éditables, images incorporées.
/// La lecture se limite aux fichiers de cet éditeur, sans ouvrir de lien externe.</summary>
internal static class Pptx
{
    internal const int Limite = 200;
    const string P = "http://schemas.openxmlformats.org/presentationml/2006/main";
    const string A = "http://schemas.openxmlformats.org/drawingml/2006/main";
    const string R = "http://schemas.openxmlformats.org/officeDocument/2006/relationships";
    const string Ns = "xmlns:p=\"" + P + "\" xmlns:a=\"" + A + "\" xmlns:r=\"" + R + "\"";
    const string Groupe = """
        <p:nvGrpSpPr><p:cNvPr id="1" name=""/><p:cNvGrpSpPr/><p:nvPr/></p:nvGrpSpPr>
        <p:grpSpPr><a:xfrm><a:off x="0" y="0"/><a:ext cx="0" cy="0"/><a:chOff x="0" y="0"/><a:chExt cx="0" cy="0"/></a:xfrm></p:grpSpPr>
        """;
    const string Rectangle = """<a:prstGeom prst="rect"><a:avLst/></a:prstGeom>""";
    const string Plein = """<a:xfrm><a:off x="0" y="0"/><a:ext cx="12192000" cy="6858000"/></a:xfrm>""";
    static string Rel(int n, string type, string chemin) =>
        $"""<Relationship Id="rId{n}" Type="{R}/{type}" Target="{chemin}"/>""";
    static string Liens(string xml) => $"""<Relationships xmlns="http://schemas.openxmlformats.org/package/2006/relationships">{xml}</Relationships>""";
    static string Partie(string nom, string type) =>
        $"""<Override PartName="/ppt/{nom}.xml" ContentType="application/vnd.openxmlformats-officedocument.presentationml.{type}+xml"/>""";

    static string Zone(Diapositive.Bloc b)
    {
        string lignes = string.Concat(b.Contenu.ReplaceLineEndings("\n").Split('\n').Select(l =>
            $"""
            <a:p><a:pPr algn="ctr"><a:buNone/></a:pPr><a:r>
            <a:rPr lang="fr-CA" sz="{b.Taille * 50}" b="{(b.Gras ? 1 : 0)}">
            <a:solidFill><a:srgbClr val="{b.Couleur}"/></a:solidFill><a:latin typeface="Arial"/></a:rPr>
            <a:t>{System.Security.SecurityElement.Escape(l)}</a:t></a:r></a:p>
            """));
        return $"""
            <p:sp><p:nvSpPr><p:cNvPr id="{(b.Gras ? 4 : 5)}" name="{(b.Gras ? "Titre" : "Texte")}"/><p:cNvSpPr txBox="1"/><p:nvPr/></p:nvSpPr>
            <p:spPr><a:xfrm><a:off x="762000" y="{b.Y * 6350}"/><a:ext cx="10668000" cy="{b.H * 6350}"/></a:xfrm>
            {Rectangle}<a:noFill/><a:ln><a:noFill/></a:ln></p:spPr>
            <p:txBody><a:bodyPr lIns="0" tIns="0" rIns="0" bIns="0" anchor="ctr"><a:normAutofit/></a:bodyPr><a:lstStyle/>{lignes}</p:txBody></p:sp>
            """;
    }

    static string Fond(Diapositive d)
    {
        if (d.Photo == null) return "";
        var photo = $"""
            <p:pic><p:nvPicPr><p:cNvPr id="2" name="Image"/><p:cNvPicPr/><p:nvPr/></p:nvPicPr>
            <p:blipFill><a:blip r:embed="rId2"/><a:stretch><a:fillRect/></a:stretch></p:blipFill>
            <p:spPr>{Plein}{Rectangle}</p:spPr></p:pic>
            """;
        if (string.IsNullOrWhiteSpace(d.Titre + d.Texte)) return photo;
        return photo + $"""
            <p:sp><p:nvSpPr><p:cNvPr id="3" name="Contraste"/><p:cNvSpPr/><p:nvPr/></p:nvSpPr><p:spPr>{Plein}{Rectangle}
            <a:solidFill><a:srgbClr val="000000"><a:alpha val="60000"/></a:srgbClr></a:solidFill></p:spPr></p:sp>
            """;
    }

    static string Theme()
    {
        string Tripler(string xml) => xml + xml + xml;
        const string remplissage = """<a:solidFill><a:schemeClr val="phClr"/></a:solidFill>""";
        const string police = """<a:latin typeface="Arial"/><a:ea typeface=""/><a:cs typeface=""/>""";
        string ligne = "<a:ln>" + remplissage + "</a:ln>";
        return $"""
            <a:theme xmlns:a="{A}" name="Siloé"><a:themeElements>
            <a:clrScheme name="Siloé"><a:dk1><a:srgbClr val="000000"/></a:dk1><a:lt1><a:srgbClr val="FFFFFF"/></a:lt1>
            <a:dk2><a:srgbClr val="101B38"/></a:dk2><a:lt2><a:srgbClr val="FBF6EA"/></a:lt2>
            <a:accent1><a:srgbClr val="F6D68A"/></a:accent1><a:accent2><a:srgbClr val="103D38"/></a:accent2>
            <a:accent3><a:srgbClr val="451932"/></a:accent3><a:accent4><a:srgbClr val="B9EACF"/></a:accent4>
            <a:accent5><a:srgbClr val="8B4819"/></a:accent5><a:accent6><a:srgbClr val="FFDF99"/></a:accent6>
            <a:hlink><a:srgbClr val="1249B0"/></a:hlink><a:folHlink><a:srgbClr val="5D3471"/></a:folHlink></a:clrScheme>
            <a:fontScheme name="Arial"><a:majorFont>{police}</a:majorFont><a:minorFont>{police}</a:minorFont></a:fontScheme>
            <a:fmtScheme name="Siloé"><a:fillStyleLst>{Tripler(remplissage)}</a:fillStyleLst>
            <a:lnStyleLst>{Tripler(ligne)}</a:lnStyleLst><a:effectStyleLst>{Tripler("<a:effectStyle><a:effectLst/></a:effectStyle>")}</a:effectStyleLst>
            <a:bgFillStyleLst>{Tripler(remplissage)}</a:bgFillStyleLst></a:fmtScheme></a:themeElements></a:theme>
            """;
    }

    internal static void Ecrire(string chemin, IReadOnlyList<Diapositive> pages)
    {
        string temporaire = chemin + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            using (var zip = ZipFile.Open(temporaire, ZipArchiveMode.Create)) Composer(zip, pages);
            File.Move(temporaire, chemin, true);
        }
        finally { File.Delete(temporaire); }
    }

    static void Composer(ZipArchive zip, IReadOnlyList<Diapositive> pages)
    {
        void Xml(string nom, string xml)
        {
            using var flux = zip.CreateEntry(nom).Open();
            XDocument.Parse(xml, LoadOptions.PreserveWhitespace).Save(flux, SaveOptions.DisableFormatting);
        }
        Xml("_rels/.rels", Liens(Rel(1, "officeDocument", "ppt/presentation.xml")));
        Xml("ppt/theme/theme1.xml", Theme());
        Xml("ppt/slideMasters/slideMaster1.xml", $"""
            <p:sldMaster {Ns}><p:cSld><p:spTree>{Groupe}</p:spTree></p:cSld>
            <p:clrMap bg1="lt1" tx1="dk1" bg2="lt2" tx2="dk2" accent1="accent1" accent2="accent2" accent3="accent3" accent4="accent4" accent5="accent5" accent6="accent6" hlink="hlink" folHlink="folHlink"/>
            <p:sldLayoutIdLst><p:sldLayoutId id="2147483649" r:id="rId1"/></p:sldLayoutIdLst></p:sldMaster>
            """);
        Xml("ppt/slideMasters/_rels/slideMaster1.xml.rels", Liens(Rel(1, "slideLayout", "../slideLayouts/slideLayout1.xml") + Rel(2, "theme", "../theme/theme1.xml")));
        Xml("ppt/slideLayouts/slideLayout1.xml", $"""
            <p:sldLayout {Ns} type="blank" preserve="1"><p:cSld name="Vide"><p:spTree>{Groupe}</p:spTree></p:cSld></p:sldLayout>
            """);
        Xml("ppt/slideLayouts/_rels/slideLayout1.xml.rels", Liens(Rel(1, "slideMaster", "../slideMasters/slideMaster1.xml")));
        var types = Partie("presentation", "presentation.main") + Partie("slideMasters/slideMaster1", "slideMaster") + Partie("slideLayouts/slideLayout1", "slideLayout");
        var liens = Rel(1, "slideMaster", "slideMasters/slideMaster1.xml");
        string ids = "";
        for (int i = 1; i <= pages.Count; i++)
        {
            var d = pages[i - 1];
            types += Partie($"slides/slide{i}", "slide");
            ids += $"""<p:sldId id="{255 + i}" r:id="rId{i + 1}"/>""";
            liens += Rel(i + 1, "slide", $"slides/slide{i}.xml");
            var rel = Rel(1, "slideLayout", "../slideLayouts/slideLayout1.xml");
            if (d.Photo != null)
            {
                rel += Rel(2, "image", $"../media/image{i}.jpg");
                using var photo = zip.CreateEntry($"ppt/media/image{i}.jpg", CompressionLevel.NoCompression).Open();
                photo.Write(d.Photo);
            }
            Xml($"ppt/slides/_rels/slide{i}.xml.rels", Liens(rel));
            Xml($"ppt/slides/slide{i}.xml", $"""
                <p:sld {Ns}><p:cSld name="Siloe-{d.Theme}">
                <p:bg><p:bgPr><a:solidFill><a:srgbClr val="{Diapositive.Styles[d.Theme].Fond}"/></a:solidFill></p:bgPr></p:bg>
                <p:spTree>{Groupe}{Fond(d)}{string.Concat(d.Blocs().Select(Zone))}</p:spTree></p:cSld></p:sld>
                """);
        }
        Xml("ppt/_rels/presentation.xml.rels", Liens(liens));
        Xml("ppt/presentation.xml", $"""
            <p:presentation {Ns}><p:sldMasterIdLst><p:sldMasterId id="2147483648" r:id="rId1"/></p:sldMasterIdLst>
            <p:sldIdLst>{ids}</p:sldIdLst><p:sldSz cx="12192000" cy="6858000" type="screen16x9"/><p:notesSz cx="6858000" cy="9144000"/></p:presentation>
            """);
        Xml("[Content_Types].xml", $"""
            <Types xmlns="http://schemas.openxmlformats.org/package/2006/content-types">
            <Default Extension="rels" ContentType="application/vnd.openxmlformats-package.relationships+xml"/>
            <Default Extension="xml" ContentType="application/xml"/><Default Extension="jpg" ContentType="image/jpeg"/>
            <Override PartName="/ppt/theme/theme1.xml" ContentType="application/vnd.openxmlformats-officedocument.theme+xml"/>{types}</Types>
            """);
    }

    internal static List<Diapositive> Lire(string chemin)
    {
        using var zip = ZipFile.OpenRead(chemin);
        var pages = new List<Diapositive>();
        XNamespace p = P, a = A, r = R;
        var erreur = new InvalidDataException("Choisissez un .pptx créé dans Siloé Stream et conservé dans son format d’origine.");
        long restant = 256L * 1024 * 1024;
        byte[] LirePartie(string nom, int max)
        {
            var fichier = zip.GetEntry(nom) ?? throw erreur;
            if (fichier.Length > max || (restant -= fichier.Length) < 0) throw erreur;
            using var flux = fichier.Open();
            var octets = new byte[(int)fichier.Length];
            flux.ReadExactly(octets);
            return octets;
        }
        XElement LireXml(string nom)
        {
            using var flux = new MemoryStream(LirePartie(nom, 512 * 1024));
            using var lecteur = System.Xml.XmlReader.Create(flux, new System.Xml.XmlReaderSettings { DtdProcessing = System.Xml.DtdProcessing.Prohibit });
            return XElement.Load(lecteur);
        }
        var ids = LireXml("ppt/presentation.xml").Descendants(p + "sldId").ToArray();
        if (ids.Length is 0 or > Limite) throw erreur;
        foreach (var id in ids)
        {
            int i = pages.Count + 1;
            if ((string?)id.Attribute(r + "id") != $"rId{i + 1}") throw erreur;
            var s = LireXml($"ppt/slides/slide{i}.xml").Element(p + "cSld") ?? throw erreur;
            string nom = (string?)s.Attribute("name") ?? "";
            if (!nom.StartsWith("Siloe-") || !int.TryParse(nom[6..], out int theme) || theme < 0 || theme >= Diapositive.Styles.Length) throw erreur;
            string Texte(string zone)
            {
                var champ = s.Descendants(p + "sp").FirstOrDefault(e => (string?)e.Descendants(p + "cNvPr").FirstOrDefault()?.Attribute("name") == zone);
                return champ == null ? "" : string.Join(Environment.NewLine, champ.Descendants(a + "p").Select(par => string.Concat(par.Descendants(a + "t").Select(t => t.Value))));
            }
            byte[]? photo = s.Descendants(p + "pic").Any() ? LirePartie($"ppt/media/image{i}.jpg", 8 * 1024 * 1024) : null;
            string titre = Texte("Titre"), corps = Texte("Texte");
            if (titre.Length > 180 || corps.Length > 3000) throw erreur;
            pages.Add(new Diapositive(titre, corps, theme, photo));
        }
        return pages;
    }
}
