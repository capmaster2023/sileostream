using System.Net.Http;
using System.Text;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Threading;
using MyVerse.Audio;
using MyVerse.Ui.Audio;
using NAudio.CoreAudioApi;
using NAudio.Wave;
using Whisper.net;

namespace MyVerse.Ui.Voix;

/// <summary>Les réglages de la recherche vocale (micro, langue, modèle).</summary>
public sealed class ReglagesVoix
{
    /// <summary>L'identifiant Windows du micro ; vide : celui de Windows par défaut ; « ordinateur » : ce que joue l'ordinateur.</summary>
    public string Peripherique { get; set; } = "";
    /// <summary>« auto » ou un code de langue de Whisper (fr, en, sw, ln…).</summary>
    public string Langue { get; set; } = "auto";
    /// <summary>« base » (rapide, 142 Mo) ou « small » (plus précis, 466 Mo).</summary>
    public string Modele { get; set; } = "base";

    static string Fichier => Path.Combine(App.Donnees.Dossier, "voix.json");
    public static ReglagesVoix Lire()
    {
        try { if (File.Exists(Fichier)) return JsonSerializer.Deserialize<ReglagesVoix>(File.ReadAllText(Fichier)) ?? new(); }
        catch (Exception e) { Journal.Erreur("réglages de la recherche vocale", e); }
        return new();
    }
    public void Sauver()
    {
        try { File.WriteAllText(Fichier, JsonSerializer.Serialize(this)); } catch (Exception e) { Journal.Erreur("réglages de la recherche vocale", e); }
    }
}

/// <summary>
/// Le modèle de reconnaissance (Whisper de OpenAI, version whisper.cpp, licence MIT) : téléchargé une seule fois (avec l'accord de
/// l'utilisateur) dans le dossier des données ; ensuite tout se fait sur le PC, sans Internet.
/// </summary>
public static class ModeleVoix
{
    public static string Dossier => Path.Combine(App.Donnees.Dossier, "modeles");
    public static string Chemin(string nom) => Path.Combine(Dossier, $"ggml-{nom}.bin");
    public static string Taille(string nom) => nom == RechercheVocale.Kirundi ? "292 Mo" : nom == "small" ? "466 Mo" : "142 Mo";
    public static bool Present(string nom) => File.Exists(Chemin(nom)) && new FileInfo(Chemin(nom)).Length > 50_000_000;

    static WhisperFactory? usine;
    static string usineNom = "";
    static readonly object verrou = new();

    public static WhisperFactory Usine(string nom)
    {
        lock (verrou)
        {
            if (usine != null && usineNom == nom) return usine;
            usine?.Dispose();
            usine = WhisperFactory.FromPath(Chemin(nom));
            usineNom = nom;
            // pas de WhisperFactory.GetRuntimeInfo() : dans Whisper.net 1.8.1, il corrompt la mémoire (plantage 0xC0000374)
            Journal.Info("recherche vocale : modèle " + nom + " chargé");
            return usine;
        }
    }

    /// <summary>Télécharge le modèle depuis le dépôt officiel de whisper.cpp (Hugging Face), dans un fichier à part puis remplacé d'un coup.</summary>
    public static async Task TelechargerAsync(string nom, IProgress<double> progres, CancellationToken annuler)
    {
        Directory.CreateDirectory(Dossier);
        var url = $"https://huggingface.co/ggerganov/whisper.cpp/resolve/main/ggml-{nom}.bin";
        var partiel = Chemin(nom) + ".part";
        using var http = new HttpClient { Timeout = Timeout.InfiniteTimeSpan };
        http.DefaultRequestHeaders.UserAgent.ParseAdd("SiloeStream/" + App.Version);
        using var r = await http.GetAsync(url, HttpCompletionOption.ResponseHeadersRead, annuler);
        r.EnsureSuccessStatusCode();
        long total = r.Content.Headers.ContentLength ?? -1;
        await using (var source = await r.Content.ReadAsStreamAsync(annuler))
        await using (var f = new FileStream(partiel, FileMode.Create, FileAccess.Write, FileShare.None, 1 << 20, true))
        {
            var t = new byte[1 << 20];
            long lu = 0;
            int n;
            while ((n = await source.ReadAsync(t, annuler)) > 0)
            {
                await f.WriteAsync(t.AsMemory(0, n), annuler);
                lu += n;
                if (total > 0) progres.Report((double)lu / total);
            }
            if (total > 0 && lu != total) throw new IOException("Téléchargement incomplet : recommencez.");
        }
        File.Move(partiel, Chemin(nom), true);
    }

    // Une annulation peut précéder de peu la libération native du processeur précédent.
    static readonly SemaphoreSlim moteur = new(1, 1);

    public static Task LibererKirundiAsync() => Task.Run(async () =>
    {
        await moteur.WaitAsync();
        try { VoixKirundi.Liberer(); }
        finally { moteur.Release(); }
    });

    /// <summary>Le texte entendu (16 kHz mono).</summary>
    public static Task<string> ReconnaitreAsync(float[] son, string modele, string langue, string mode, CancellationToken annuler) => Task.Run(async () =>
    {
        await moteur.WaitAsync(annuler);
        try
        {
            if (son.Length < 16000) Array.Resize(ref son, 16000);
            if (mode == RechercheVocale.Kirundi)
            {
                lock (verrou) { usine?.Dispose(); usine = null; }
                return VoixKirundi.Transcrire(son, annuler);
            }
            var b = Usine(modele).CreateBuilder().WithThreads(Math.Clamp(Environment.ProcessorCount - 1, 1, 8)).WithNoContext().WithLanguage(langue);
            // Ne pas suggérer de références précises : Whisper pourrait les répéter dans un silence.
            if (mode == RechercheVocale.Bible && langue == "fr") b = b.WithPrompt("Lecture biblique, chapitre et verset.");
            using var p = b.Build();
            var sb = new StringBuilder();
            await foreach (var s in p.ProcessAsync(son, annuler)) sb.Append(s.Text).Append(' ');
            return sb.ToString().Trim();
        }
        finally { moteur.Release(); }
    }, annuler);
}

/// <summary>L'écoute d'un micro (ou de ce que joue l'ordinateur), gardée en mémoire en mono.</summary>
public sealed class EcouteMicro : IDisposable
{
    readonly IWaveIn capture;
    readonly WaveFormat format;
    readonly TamponVoix mono;
    public double NiveauDb { get; private set; } = -90;
    public string? Erreur { get; private set; }

    public EcouteMicro(string peripherique, int secondesContexte = 4)
    {
        if (peripherique == "ordinateur") capture = new WasapiLoopbackCapture();
        else
        {
            var e = new MMDeviceEnumerator();
            var d = peripherique.Length > 0 ? e.GetDevice(peripherique) : e.GetDefaultAudioEndpoint(DataFlow.Capture, Role.Console);
            capture = new WasapiCapture(d);
        }
        format = capture.WaveFormat;
        mono = new TamponVoix(format.SampleRate, secondesContexte);
        capture.DataAvailable += (_, a) => Recevoir(a.Buffer, a.BytesRecorded);
        capture.RecordingStopped += (_, a) => { Erreur = a.Exception?.Message ?? "capture interrompue"; };
        try { capture.StartRecording(); }
        catch { capture.Dispose(); throw; }
    }

    public double Secondes => mono.SecondesNouvelles;

    static readonly Guid Flottant = new("00000003-0000-0010-8000-00aa00389b71");

    void Recevoir(byte[] b, int n)
    {
        int ch = Math.Max(1, format.Channels), octets = Math.Max(1, format.BitsPerSample / 8);
        bool flottant = format.Encoding == WaveFormatEncoding.IeeeFloat || format is WaveFormatExtensible x && x.SubFormat == Flottant;
        int images = n / (octets * ch);
        var t = new float[images];
        float crete = 0;
        for (int i = 0; i < images; i++)
        {
            float somme = 0;
            for (int c = 0; c < ch; c++)
            {
                int o = (i * ch + c) * octets;
                somme += octets switch
                {
                    4 when flottant => BitConverter.ToSingle(b, o),
                    4 => BitConverter.ToInt32(b, o) / 2147483648f,
                    3 => (b[o] | b[o + 1] << 8 | (sbyte)b[o + 2] << 16) / 8388608f,
                    2 => BitConverter.ToInt16(b, o) / 32768f,
                    _ => 0,
                };
            }
            t[i] = somme / ch;
            crete = Math.Max(crete, Math.Abs(t[i]));
        }
        mono.Ajouter(t);
        NiveauDb = crete > 1e-5 ? 20 * Math.Log10(crete) : -90;
    }

    /// <summary>Le son entendu, en 16 kHz mono (ce que Whisper attend).</summary>
    public float[] Son16k() => Son16k(out _);
    public float[] Son16k(out bool perte)
    {
        float[] s = mono.Lire(out perte);
        int de = Math.Max(1, format.SampleRate);
        if (de == 16000) return s;
        // un passe-bas simple (moyenne glissante) puis une interpolation linéaire
        int fenetre = Math.Max(1, (int)Math.Round(de / 16000.0));
        var f = s;
        if (fenetre > 1)
        {
            f = new float[s.Length];
            double somme = 0;
            for (int i = 0; i < s.Length; i++)
            {
                somme += s[i];
                if (i >= fenetre) somme -= s[i - fenetre];
                f[i] = (float)(somme / Math.Min(i + 1, fenetre));
            }
        }
        int n = (int)((long)s.Length * 16000 / de);
        var r = new float[n];
        double pas = de / 16000.0;
        for (int i = 0; i < n; i++)
        {
            double x = i * pas;
            int k = (int)x;
            double a = x - k;
            r[i] = k + 1 < f.Length ? (float)(f[k] * (1 - a) + f[k + 1] * a) : f[Math.Min(k, f.Length - 1)];
        }
        return r;
    }

    public void Dispose()
    {
        try { capture.StopRecording(); } catch (Exception) { }
        try { capture.Dispose(); } catch (Exception) { }
    }
}

/// <summary>
/// Écoute continue sur le PC. Ouvre les résultats fiables dans la bibliothèque sans les projeter.
/// </summary>
public sealed class RechercheVocaleWindow : FenetreDialogue
{
    static Brush P(string c) => MainWindow.Pinceau(c);
    static Style S(string c) => MainWindow.Style_(c);

    readonly ReglagesVoix r = ReglagesVoix.Lire();
    readonly StackPanel choix = new(), ecoute = new(), modele = new(), resultats = new();
    readonly TextBlock etat = new() { FontSize = 16, FontWeight = FontWeights.Bold, TextWrapping = TextWrapping.Wrap };
    readonly TextBlock entendu = new() { FontSize = 13.5, FontStyle = FontStyles.Italic, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 12, 0, 6) };
    readonly ProgressBar temps = new() { Height = 6, Margin = new Thickness(0, 10, 0, 0) };
    readonly ProgressBar telechargement = new() { Height = 8, Maximum = 1, Margin = new Thickness(0, 10, 0, 0), Visibility = Visibility.Collapsed };
    readonly TextBlock texteModele = new() { FontSize = 13.5, TextWrapping = TextWrapping.Wrap, LineHeight = 20 };
    readonly Vumetre vumetre = new(10) { Margin = new Thickness(0, 12, 0, 0) };
    readonly Button maintenant, arreter, encore, changerMode;
    readonly Button telechargerKirundi;
    readonly StackPanel rang = new() { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 12, 0, 0) };
    readonly StackPanel reglagesWhisper = new();
    Ref? contexte;
    long finContexte;
    bool EnKirundi => mode == RechercheVocale.Kirundi;
    string Ecoute => EnKirundi ? "Bible · Kirundi · écoute en continu" : "Écoute en continu";
    readonly TextBlock avertissement = new() { TextWrapping = TextWrapping.Wrap, Foreground = P("Danger") };
    ResultatCommande? derniere;
    string modeleActif = "base";
    public event Action<bool>? EcouteChange;
    public void ArreterDepuisRegie()
    {
        Arreter();
        etat.Text = "Écoute arrêtée.";
        MajBoutons();
    }
    public bool EnCours => micro != null || travail != null;
    readonly DispatcherTimer tic = new() { Interval = TimeSpan.FromMilliseconds(50) };
    string mode = RechercheVocale.Chant;
    EcouteMicro? micro;
    CancellationTokenSource? travail;
    bool reconnaissance;

    public RechercheVocaleWindow()
    {
        Title = "Recherche vocale";
        Width = 560;
        SizeToContent = SizeToContent.Height;
        MaxHeight = Math.Max(480, SystemParameters.WorkArea.Height - 60);
        ResizeMode = ResizeMode.CanMinimize;
        ShowInTaskbar = true;
        Background = P("Page");
        var racine = new StackPanel { Margin = new Thickness(24, 20, 24, 20) };

        // ------------------------------------------------------------ « Chant ou Bible ? »
        choix.Children.Add(new TextBlock { Text = "Écoute en continu", Style = S("Titre2") });
        choix.Children.Add(new TextBlock { Text = "Le micro reste ouvert jusqu’à l’arrêt. Les résultats fiables s’ouvrent dans la bibliothèque. Vous gardez la main sur la projection.", Style = S("Muet"), FontSize = 13.5, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 6, 0, 14) });
        var deux = new UniformGrid { Columns = 2 };
        Button Grand(string titre, string sous, Geometry icone, string couleur, string m)
        {
            var pile = new StackPanel { HorizontalAlignment = HorizontalAlignment.Center };
            var i = SonUi.Icone(icone, P(couleur), 34, 2);
            i.HorizontalAlignment = HorizontalAlignment.Center;
            pile.Children.Add(i);
            pile.Children.Add(new TextBlock { Text = titre, FontSize = 18, FontWeight = FontWeights.ExtraBold, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 10, 0, 2) });
            pile.Children.Add(new TextBlock { Text = sous, FontSize = 12.5, Foreground = P("Brume"), TextAlignment = TextAlignment.Center, TextWrapping = TextWrapping.Wrap, MaxWidth = 200 });
            var b = new Button { Style = S("Btn"), Content = pile, Height = 150, Margin = new Thickness(0, 0, 8, 0), Padding = new Thickness(10) };
            b.Click += (_, _) => Commencer(m);
            return b;
        }
        deux.Children.Add(Grand("Chant", "Les paroles chantées par l'assemblée ou la chorale", SonUi.Musique, "TypeChant", RechercheVocale.Chant));
        var bible = Grand("Bible", "Une référence citée (« Jean 3, 16 ») ou un verset lu pendant la prédication", (Geometry)FindResource("IconeBible"), "TypeLecture", RechercheVocale.Bible);
        bible.Margin = new Thickness(8, 0, 0, 0);
        deux.Children.Add(bible);
        var auto = new Button { Style = S("BtnOr"), Content = "Écouter la Bible et les chants", Height = 46, Margin = new Thickness(0, 0, 0, 12) };
        auto.Click += (_, _) => Commencer(RechercheVocale.Auto);
        choix.Children.Add(auto);
        choix.Children.Add(deux);
        var kirundi = new Button { Style = S("Btn"), Content = "Bible · Kirundi", Height = 44, Margin = new Thickness(0, 12, 0, 0) };
        kirundi.Click += (_, _) => Commencer(RechercheVocale.Kirundi);
        choix.Children.Add(kirundi);
        choix.Children.Add(new TextBlock { Text = "Références uniquement. Dites « Yohana igice ca gatatu, umurongo wa cumi na gatandatu » pour Jean 3:16.",
            Style = S("Muet"), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 6, 0, 0) });
        racine.Children.Add(choix);

        // ------------------------------------------------------------ le modèle à télécharger (une fois)
        modele.Visibility = Visibility.Collapsed;
        modele.Children.Add(new TextBlock { Text = "Un téléchargement, une seule fois", Style = S("Titre2") });
        modele.Children.Add(texteModele);
        var rapide = new Button { Style = S("BtnOr"), Content = "Télécharger (rapide, 142 Mo)", Height = 40, Padding = new Thickness(14, 0, 14, 0) };
        var precis = new Button { Style = S("Btn"), Content = "Plus précis (466 Mo)", Height = 40, Padding = new Thickness(14, 0, 14, 0), Margin = new Thickness(10, 0, 0, 0) };
        rapide.Click += (_, _) => Telecharger("base");
        precis.Click += (_, _) => Telecharger("small");
        rang.Children.Add(rapide);
        rang.Children.Add(precis);
        modele.Children.Add(rang);
        telechargerKirundi = new Button { Style = S("BtnOr"), Content = "Télécharger le modèle kirundi (292 Mo)", Height = 40, Margin = new Thickness(0, 12, 0, 0) };
        telechargerKirundi.Click += (_, _) => Telecharger(RechercheVocale.Kirundi);
        modele.Children.Add(telechargerKirundi);
        modele.Children.Add(telechargement);
        var retour = new Button { Style = S("Btn"), Content = "Annuler et revenir aux modes d’écoute", Height = 36, Margin = new Thickness(0, 8, 0, 0) };
        retour.Click += (_, _) => Demander();
        modele.Children.Add(retour);
        racine.Children.Add(modele);

        // ------------------------------------------------------------ l'écoute
        ecoute.Visibility = Visibility.Collapsed;
        ecoute.Children.Add(etat);
        ecoute.Children.Add(vumetre);
        ecoute.Children.Add(temps);
        ecoute.Children.Add(avertissement);
        ecoute.Children.Add(new TextBlock { Text = "Les résultats fiables s’ouvrent sans être projetés. Arrêter coupe le micro.", Style = S("Muet"), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 8, 0, 0) });
        var boutons = new WrapPanel { Margin = new Thickness(0, 14, 0, 0) };
        maintenant = new Button { Style = S("BtnOr"), Content = "Chercher maintenant", Height = 38, Padding = new Thickness(14, 0, 14, 0), Margin = new Thickness(0, 0, 8, 8) };
        arreter = new Button { Style = S("Btn"), Content = "Arrêter", Height = 38, Padding = new Thickness(14, 0, 14, 0), Margin = new Thickness(0, 0, 8, 8) };
        encore = new Button { Style = S("BtnOr"), Content = "Écouter encore", Height = 38, Padding = new Thickness(14, 0, 14, 0), Margin = new Thickness(0, 0, 8, 8) };
        changerMode = new Button { Style = S("Btn"), Height = 38, Padding = new Thickness(14, 0, 14, 0), Margin = new Thickness(0, 0, 8, 8) };
        maintenant.Click += (_, _) => Analyser();
        arreter.Click += (_, _) => ArreterDepuisRegie();
        encore.Click += (_, _) => Commencer(mode);
        changerMode.Click += (_, _) => Demander();
        boutons.Children.Add(maintenant);
        boutons.Children.Add(arreter);
        boutons.Children.Add(encore);
        boutons.Children.Add(changerMode);
        ecoute.Children.Add(boutons);
        ecoute.Children.Add(entendu);
        ecoute.Children.Add(resultats);
        racine.Children.Add(ecoute);

        // ------------------------------------------------------------ réglages
        var reglages = new Expander { Header = "Réglages de l'écoute", Margin = new Thickness(0, 16, 0, 0), FontSize = 13.5 };
        var pr = new StackPanel { Margin = new Thickness(0, 6, 0, 0) };
        pr.Children.Add(Libelle("Micro"));
        var micros = new ComboBox { MinHeight = 34 };
        micros.Items.Add(new ComboBoxItem { Content = "Le micro de Windows par défaut", Tag = "" });
        try { foreach (var d in PeripheriquesAudio.Lister().Entrees) micros.Items.Add(new ComboBoxItem { Content = d.Name, Tag = d.Id }); } catch (Exception e) { Journal.Erreur("micros", e); }
        micros.Items.Add(new ComboBoxItem { Content = "Ce que joue l'ordinateur (vidéo, YouTube…)", Tag = "ordinateur" });
        micros.SelectedIndex = Math.Max(0, micros.Items.Cast<ComboBoxItem>().ToList().FindIndex(i => (string)i.Tag == r.Peripherique));
        micros.SelectionChanged += (_, _) => { r.Peripherique = (string)((ComboBoxItem)micros.SelectedItem).Tag; r.Sauver(); };
        pr.Children.Add(micros);
        pr.Children.Add(reglagesWhisper);
        reglagesWhisper.Children.Add(Libelle("Langue"));
        var langues = new ComboBox { MinHeight = 34 };
        foreach (var (code, nom) in new[] { ("auto", "Reconnue toute seule"), ("fr", "Français"), ("en", "Anglais"), ("sw", "Swahili"), ("ln", "Lingala"), ("es", "Espagnol"), ("pt", "Portugais"), ("ht", "Créole haïtien") })
            langues.Items.Add(new ComboBoxItem { Content = nom, Tag = code });
        langues.SelectedIndex = Math.Max(0, langues.Items.Cast<ComboBoxItem>().ToList().FindIndex(i => (string)i.Tag == r.Langue));
        langues.SelectionChanged += (_, _) => { r.Langue = (string)((ComboBoxItem)langues.SelectedItem).Tag; r.Sauver(); };
        reglagesWhisper.Children.Add(langues);
        reglagesWhisper.Children.Add(new TextBlock { Text = "Pour les références en kirundi, choisissez « Bible · Kirundi » à l’ouverture du micro.", FontSize = 12, Foreground = P("Brume"), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 4, 0, 0) });
        reglagesWhisper.Children.Add(Libelle("Précision"));
        var precision = new ComboBox { MinHeight = 34 };
        precision.Items.Add(new ComboBoxItem { Content = "Rapide (modèle de 142 Mo)", Tag = "base" });
        precision.Items.Add(new ComboBoxItem { Content = "Plus précis, plus lent (466 Mo)", Tag = "small" });
        precision.SelectedIndex = r.Modele == "small" ? 1 : 0;
        precision.SelectionChanged += (_, _) => { r.Modele = (string)((ComboBoxItem)precision.SelectedItem).Tag; r.Sauver(); };
        reglagesWhisper.Children.Add(precision);
        pr.Children.Add(Libelle("Le micro et le modèle choisis s’appliquent à la prochaine écoute."));
        reglages.Content = pr;
        racine.Children.Add(reglages);

        Content = new ScrollViewer { Content = racine, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
        etat.Foreground = P("Blanc");
        entendu.Foreground = P("Brume");
        texteModele.Foreground = P("Brume");
        tic.Tick += (_, _) => Battre();
        Closed += (_, _) => { tic.Stop(); Arreter(); };
        MajBoutons();
    }

    static TextBlock Libelle(string t) => new() { Text = t, FontSize = 12, FontWeight = FontWeights.SemiBold, Foreground = P("Brume"), Margin = new Thickness(0, 10, 0, 4) };

    /// <summary>Repart de la question « Chant ou Bible ? ».</summary>
    public void Demander()
    {
        Arreter();
        reglagesWhisper.Visibility = Visibility.Visible;
        telechargement.Visibility = Visibility.Collapsed;
        choix.Visibility = Visibility.Visible;
        ecoute.Visibility = modele.Visibility = Visibility.Collapsed;
    }

    void MajBoutons()
    {
        bool ecoutant = micro != null;
        maintenant.Visibility = arreter.Visibility = ecoutant || reconnaissance ? Visibility.Visible : Visibility.Collapsed;
        maintenant.IsEnabled = ecoutant && !reconnaissance && micro!.Secondes >= 0.5;
        encore.Visibility = !ecoutant && !reconnaissance ? Visibility.Visible : Visibility.Collapsed;
        changerMode.Content = "Changer de mode";
        changerMode.Visibility = encore.Visibility;
        vumetre.Visibility = temps.Visibility = ecoutant ? Visibility.Visible : Visibility.Collapsed;
    }

    void Commencer(string m)
    {
        Arreter();
        mode = m;
        choix.Visibility = Visibility.Collapsed;
        rang.Visibility = reglagesWhisper.Visibility = EnKirundi ? Visibility.Collapsed : Visibility.Visible;
        telechargerKirundi.Visibility = EnKirundi ? Visibility.Visible : Visibility.Collapsed;
        if (EnKirundi ? !VoixKirundi.Present : !ModeleVoix.Present(r.Modele) && !ModeleVoix.Present(r.Modele == "base" ? "small" : "base"))
        {
            texteModele.Text = "Pour reconnaître la voix sur ce PC (ensuite sans Internet, rien n'est envoyé nulle part), Siloé Stream télécharge une fois le modèle de reconnaissance Whisper (whisper.cpp, licence MIT) depuis son dépôt officiel sur Hugging Face. Le modèle rapide suffit d'habitude ; le plus précis reconnaît mieux le chant.";
            if (EnKirundi)
                texteModele.Text = "Siloé Stream télécharge Omnilingual ASR depuis GitHub (sherpa-onnx). Ensuite la voix est traitée sur ce PC, même hors connexion. Les versets s’ouvrent dans la Bible principale.";
            modele.Visibility = Visibility.Visible;
            ecoute.Visibility = Visibility.Collapsed;
            return;
        }
        if (!EnKirundi && !ModeleVoix.Present(r.Modele)) r.Modele = r.Modele == "base" ? "small" : "base";
        modele.Visibility = Visibility.Collapsed;
        ecoute.Visibility = Visibility.Visible;
        resultats.Children.Clear();
        entendu.Text = "";
        avertissement.Text = "";
        modeleActif = r.Modele;
        try { micro = new EcouteMicro(r.Peripherique, EnKirundi ? 9 : 4); }
        catch (Exception e)
        {
            Journal.Erreur("recherche vocale : micro", e);
            etat.Text = "Le micro ne s'ouvre pas : " + e.Message + " (choisissez-en un autre dans les réglages ci-dessous).";
            etat.Foreground = P("Danger");
            MajBoutons();
            return;
        }
        etat.Foreground = P("Blanc");
        etat.Text = Ecoute + "…";
        temps.Maximum = 3;
        temps.Value = 0;
        tic.Start();
        EcouteChange?.Invoke(true);
        MajBoutons();
    }

    void Battre()
    {
        if (micro == null) return;
        if (micro.Erreur is string erreur)
        {
            Arreter();
            etat.Text = "Le micro s'est arrêté : " + erreur;
            etat.Foreground = P("Danger");
            MajBoutons();
            return;
        }
        vumetre.Niveau(micro.NiveauDb);
        double s = micro.Secondes;
        temps.Value = Math.Min(s, temps.Maximum);
        maintenant.IsEnabled = !reconnaissance && s >= 0.5;
        if (!reconnaissance && s >= temps.Maximum) Analyser();
    }

    void Arreter()
    {
        tic.Stop();
        var precedent = travail;
        travail = null;
        precedent?.Cancel();
        if (EnKirundi && micro != null) _ = ModeleVoix.LibererKirundiAsync();
        contexte = null;
        finContexte = 0;
        micro?.Dispose();
        micro = null;
        reconnaissance = false;
        derniere = null;
        EcouteChange?.Invoke(false);
    }

    async void Analyser()
    {
        if (micro == null || reconnaissance || micro.Secondes < 0.5) return;
        reconnaissance = true;
        maintenant.IsEnabled = false;
        var session = micro;
        using var analyse = new CancellationTokenSource();
        travail = analyse;
        var jeton = analyse.Token;
        var langue = r.Langue;
        var nom = modeleActif;
        var type = mode;
        var rec = App.Donnees.Reglages.Recueil;
        etat.Text = Ecoute + " · analyse en cours…";
        try
        {
            var son = session.Son16k(out bool perte);
            if (perte)
            {
                Journal.Info("recherche vocale : retard supérieur à une minute");
                contexte = null;
                avertissement.Text = "Analyse trop lente. Un passage audio a été perdu.";
            }
            string texte = son.Any(x => Math.Abs(x) > 0.0001f)
                ? await ModeleVoix.ReconnaitreAsync(son, nom, langue, type, jeton) : "";
            jeton.ThrowIfCancellationRequested();
            var propre = RechercheVocale.Nettoyer(texte);
            etat.Text = Ecoute + "…";
            if (propre.Length == 0) return;
            var ancien = Environment.TickCount64 < finContexte ? contexte : null;
            var reponse = await Task.Run(() => RechercheVocale.Analyser(App.Regie, propre, type, rec.Length > 0 ? rec : null, contexte: ancien), jeton);
            jeton.ThrowIfCancellationRequested();
            if (EnKirundi)
            {
                contexte = reponse.Contexte;
                if (contexte != ancien || reponse.Resultats.Count > 0) finContexte = Environment.TickCount64 + 45_000;
                entendu.Text = contexte is Ref c ? BibleKirundi.Nom(c.B) + (c.C > 0 ? " " + c.C : "") +
                    (reponse.Ouvrir?.Ref is Ref v ? ":" + v.V1 + (v.V2 > v.V1 ? "–" + v.V2 : "") : " · en attente de la suite…")
                    : "En attente d’une référence en kirundi…";
            }
            else entendu.Text = "Entendu : « " + propre + " »";
            if (reponse.Resultats.Count > 0) Resultats(reponse.Resultats);
            if (reponse.Ouvrir is { } cible && Owner is MainWindow mw)
            {
                if (derniere == null || cible.Ref != derniere.Ref || cible.ChantId != derniere.ChantId)
                {
                    derniere = cible;
                    mw.ExecuterResultat(cible, "aller");
                }
                etat.Text = Ecoute + " · " + cible.Titre;
            }
            else if (reponse.Resultats.Count > 0) etat.Text = Ecoute + " · à confirmer";
        }
        catch (OperationCanceledException) when (jeton.IsCancellationRequested) { }
        catch (Exception e)
        {
            if (jeton.IsCancellationRequested) return;
            Journal.Erreur("recherche vocale : reconnaissance", e);
            etat.Text = "Écoute en continu · nouvel essai après une erreur";
        }
        finally
        {
            if (travail == analyse)
            {
                travail = null;
                reconnaissance = false;
                MajBoutons();
            }
        }
    }

    void Resultats(List<ResultatCommande> l)
    {
        resultats.Children.Clear();
        var mw = Application.Current.MainWindow as MainWindow;
        foreach (var x in l)
        {
            var g = new Grid { Margin = new Thickness(0, 0, 0, 6) };
            g.ColumnDefinitions.Add(new ColumnDefinition());
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            var txt = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            txt.Children.Add(new TextBlock { Text = x.Titre, FontWeight = FontWeights.Bold, FontSize = 14.5, TextTrimming = TextTrimming.CharacterEllipsis, Foreground = P("Blanc") });
            txt.Children.Add(new TextBlock { Text = x.Sous, FontSize = 12.5, Foreground = P("Brume"), TextTrimming = TextTrimming.CharacterEllipsis });
            g.Children.Add(txt);
            var b = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            Button B(string t, string tip, string style, string action)
            {
                var bt = new Button { Style = S(style), Content = t, Height = 30, Padding = new Thickness(10, 0, 10, 0), Margin = new Thickness(6, 0, 0, 0), ToolTip = tip };
                bt.Click += (_, _) => mw?.ExecuterResultat(x, action);
                b.Children.Add(bt);
                return bt;
            }
            B("Y aller", "L'ouvrir dans la Bibliothèque (sans le montrer)", "BtnPetit", "aller");
            B("Montrer", "Le montrer tout de suite à l'écran", "BtnPetitOr", "montrer");
            B("+", "L'ajouter au programme du culte", "BtnPetit", "ajouter");
            Grid.SetColumn(b, 1);
            g.Children.Add(b);
            resultats.Children.Add(new Border { Background = P("Encre"), BorderBrush = P("Nuit3"), BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(10), Padding = new Thickness(12, 8, 10, 8), Child = g, Margin = new Thickness(0, 0, 0, 6) });
        }
    }

    async void Telecharger(string nom)
    {
        if (travail != null) return;
        telechargement.Visibility = Visibility.Visible;
        telechargement.Value = 0;
        texteModele.Text = $"Téléchargement du modèle ({ModeleVoix.Taille(nom)})… Vous pouvez continuer à utiliser Siloé Stream.";
        using var chargement = new CancellationTokenSource();
        travail = chargement;
        try
        {
            var progres = new Progress<double>(v =>
            {
                if (travail != chargement) return;
                telechargement.Value = v;
                if (nom == RechercheVocale.Kirundi && v >= 0.8) texteModele.Text = "Installation du modèle kirundi sur ce PC…";
            });
            if (nom == RechercheVocale.Kirundi) await VoixKirundi.TelechargerAsync(progres, chargement.Token);
            else await ModeleVoix.TelechargerAsync(nom, progres, chargement.Token);
            chargement.Token.ThrowIfCancellationRequested();
            travail = null;
            if (nom != RechercheVocale.Kirundi) { r.Modele = nom; r.Sauver(); }
            telechargement.Visibility = Visibility.Collapsed;
            Commencer(mode);
        }
        catch (OperationCanceledException) { }
        catch (Exception e)
        {
            if (chargement.IsCancellationRequested) return;
            travail = null;
            Journal.Erreur("recherche vocale : téléchargement du modèle", e);
            texteModele.Text = "Le téléchargement a échoué : " + e.Message + " (Internet ?). Réessayez.";
            telechargement.Visibility = Visibility.Collapsed;
        }
    }
}
