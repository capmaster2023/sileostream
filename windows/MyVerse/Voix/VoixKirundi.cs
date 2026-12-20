using System.Formats.Tar;
using System.Security.Cryptography;
using ICSharpCode.SharpZipLib.BZip2;
using SherpaOnnx;

namespace MyVerse.Ui.Voix;

/// <summary>Omnilingual ASR CTC v2. Seul le téléchargement du modèle utilise Internet.</summary>
internal static class VoixKirundi
{
    const string Url = "https://github.com/k2-fsa/sherpa-onnx/releases/download/asr-models/sherpa-onnx-omnilingual-asr-1600-languages-300M-ctc-v2-int8-2026-02-05.tar.bz2";
    const long Octets = 292313120;
    const string Empreinte = "951b32409aade32bd525310bb39e9666773ba3fc611a39e817f620936d76c631";
    static string Dossier => Path.Combine(ModeleVoix.Dossier, "omnilingual-300m-v2-int8");
    const string Modele = "model.int8.onnx", Jetons = "tokens.txt";
    static bool Complet(string dir) => new FileInfo(Path.Combine(dir, Modele)) is { Exists: true, Length: > 100_000_000 }
        && new FileInfo(Path.Combine(dir, Jetons)) is { Exists: true, Length: > 0 };
    public static bool Present => Complet(Dossier);
    internal static string Exemple => Path.Combine(Dossier, "fr.wav");

    public static Task TelechargerAsync(IProgress<double> progres, CancellationToken annuler, bool test = false) => Task.Run(async () =>
    {
        using var delai = CancellationTokenSource.CreateLinkedTokenSource(annuler);
        delai.CancelAfter(TimeSpan.FromMinutes(30));
        var ct = delai.Token;
        var racine = Path.Combine(ModeleVoix.Dossier, "kirundi-" + Guid.NewGuid().ToString("N"));
        var paquet = Path.Combine(racine, "modele.tar.bz2");
        var fichiers = Path.Combine(racine, "modele");
        Directory.CreateDirectory(fichiers);
        try
        {
            using var http = new HttpClient();
            http.DefaultRequestHeaders.UserAgent.ParseAdd("SiloeStream/" + App.Version);
            using var reponse = await http.GetAsync(Url, HttpCompletionOption.ResponseHeadersRead, ct);
            reponse.EnsureSuccessStatusCode();
            using var empreinte = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
            byte[] bloc = new byte[256 * 1024];
            long lu = 0;
            await using (var source = await reponse.Content.ReadAsStreamAsync(ct))
            await using (var fichier = File.Create(paquet))
            {
                int n;
                while ((n = await source.ReadAsync(bloc, ct)) > 0)
                {
                    lu += n;
                    if (lu > Octets) throw new InvalidDataException("Taille de modèle inattendue.");
                    empreinte.AppendData(bloc, 0, n);
                    await fichier.WriteAsync(bloc.AsMemory(0, n), ct);
                    progres.Report(0.8 * lu / Octets);
                }
            }
            if (lu != Octets || !Convert.ToHexString(empreinte.GetHashAndReset()).Equals(Empreinte, StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException("Le modèle reçu est incomplet ou endommagé.");

            // Lire uniquement les deux fichiers attendus. Aucun chemin de l’archive n'est utilisé comme destination.
            using (var source = File.OpenRead(paquet))
            using (var zip = new BZip2InputStream(source))
            using (var tar = new TarReader(zip))
            {
                while (tar.GetNextEntry() is { } entree)
                {
                    ct.ThrowIfCancellationRequested();
                    var nom = Path.GetFileName(entree.Name);
                    if (nom != Modele && nom != Jetons && !(test && nom == "fr.wav")) continue;
                    if (entree.DataStream is not { } donnees || entree.Length > 600_000_000) throw new InvalidDataException(nom);
                    using var sortie = File.Create(Path.Combine(fichiers, nom));
                    int n;
                    while ((n = donnees.Read(bloc, 0, bloc.Length)) > 0)
                    {
                        ct.ThrowIfCancellationRequested();
                        sortie.Write(bloc, 0, n);
                        progres.Report(0.8 + 0.19 * source.Position / Octets);
                    }
                }
            }
            ct.ThrowIfCancellationRequested();
            if (!Complet(fichiers)) throw new InvalidDataException("Modèle kirundi incomplet.");
            if (!Present)
            {
                if (Directory.Exists(Dossier)) Directory.Move(Dossier, Dossier + ".incomplet-" + Guid.NewGuid().ToString("N"));
                Directory.Move(fichiers, Dossier);
            }
            progres.Report(1);
        }
        catch (OperationCanceledException) when (!annuler.IsCancellationRequested)
        {
            throw new TimeoutException("Le téléchargement du modèle a pris trop de temps.");
        }
        finally
        {
            try { Directory.Delete(racine, true); } catch (IOException) { }
        }
    }, annuler);

    // Les appels et la libération passent par le sémaphore de ModeleVoix.
    static OfflineRecognizer? moteur;

    public static string Transcrire(float[] son, CancellationToken ct)
    {
        if (moteur == null)
        {
            if (!Present) throw new FileNotFoundException("Le modèle kirundi est absent.");
            var config = new OfflineRecognizerConfig();
            config.FeatConfig.SampleRate = 16000;
            config.ModelConfig.Omnilingual.Model = Path.Combine(Dossier, Modele);
            config.ModelConfig.Tokens = Path.Combine(Dossier, Jetons);
            config.ModelConfig.NumThreads = Math.Clamp(Environment.ProcessorCount - 1, 1, 4);
            config.ModelConfig.Provider = "cpu";
            moteur = new OfflineRecognizer(config);
        }
        ct.ThrowIfCancellationRequested();
        using var flux = moteur.CreateStream();
        flux.AcceptWaveform(16000, son);
        moteur.Decode(flux);
        ct.ThrowIfCancellationRequested();
        return flux.Result.Text.Trim();
    }

    public static void Liberer()
    {
        moteur?.Dispose();
        moteur = null;
    }
}
