namespace MyVerse;

/// <summary>File mono partagée entre le micro et la transcription. Une lecture consomme
/// uniquement les échantillons envoyés au moteur, avec quatre secondes de contexte.</summary>
public sealed class TamponVoix
{
    readonly int hz, recouvrement;
    readonly List<float> audio = new();
    int contexte;
    bool deborde;

    public TamponVoix(int frequence, int secondesContexte = 4)
    {
        hz = Math.Max(1, frequence);
        recouvrement = Math.Clamp(secondesContexte, 0, 12) * hz;
    }
    public double SecondesNouvelles { get { lock (audio) return (audio.Count - contexte) / (double)hz; } }

    public void Ajouter(float[] bloc)
    {
        lock (audio)
        {
            audio.AddRange(bloc);
            // Borne la mémoire même si la machine se met en veille ou si le moteur se bloque.
            if (audio.Count > 60 * hz)
            {
                audio.RemoveRange(0, audio.Count - 45 * hz);
                contexte = 0;
                deborde = true;
            }
        }
    }

    public float[] Lire(out bool perte)
    {
        lock (audio)
        {
            perte = deborde;
            deborde = false;
            if (audio.Count == contexte) return Array.Empty<float>();
            int n = Math.Min(audio.Count, 16 * hz);
            var extrait = new float[n];
            audio.CopyTo(0, extrait, 0, n);
            contexte = Math.Min(n, recouvrement);
            audio.RemoveRange(0, n - contexte);
            return extrait;
        }
    }
}
