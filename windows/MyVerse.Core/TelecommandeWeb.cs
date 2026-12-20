using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Nodes;

namespace MyVerse;

/// <summary>La télécommande du navigateur utilise la même session authentifiée que l'application.
/// Son invitation à usage unique reste distincte du jumelage Android.</summary>
public sealed partial class Telephone
{
    sealed record InvitationWeb(string Id, byte[] Secret, DateTime Fin);
    InvitationWeb? jumelageWeb;
    public static bool EstWeb(string id) => id.StartsWith("web-", StringComparison.Ordinal);
    public bool CodeWebActif { get { lock (phones) return jumelageWeb != null && jumelageWeb.Fin > DateTime.UtcNow; } }

    public string? OuvrirJumelageWeb(string? ip = null)
    {
        ip ??= AdressesLocales().FirstOrDefault();
        if (Port == 0 || ip == null || (ip != "127.0.0.1" && !AdressesLocales().Contains(ip))) return null;
        var invitation = new InvitationWeb("web-" + Hasard(16), RandomNumberGenerator.GetBytes(32), DateTime.UtcNow.AddMinutes(10));
        lock (phones) jumelageWeb = invitation;
        // Le fragment n'est transmis ni dans la requête HTTP ni dans son journal.
        return $"http://{ip}:{Port}/telecommande#pc={Uri.EscapeDataString(PcId)}&id={invitation.Id}&secret={B64(invitation.Secret)}";
    }

    bool Consommer(InvitationWeb? invitation)
    {
        lock (phones)
        {
            if (invitation == null || !ReferenceEquals(invitation, jumelageWeb) || invitation.Fin <= DateTime.UtcNow) return false;
            jumelageWeb = null;
            return true;
        }
    }

    public void AutoriserAffichage(string deviceId, bool autoriser)
    {
        store.AutoriserAffichage(deviceId, autoriser);
        List<Connexion> actives;
        lock (phones) actives = phones.Where(p => p.DeviceId == deviceId).ToList();
        foreach (var p in actives)
            _ = Envoyer(p, new JsonObject { ["t"] = "permissions", ["afficher"] = store.PeutAfficher(deviceId) });
        if (!autoriser && actives.Any(p => p.Camera)) Cameras.Deconnecte(deviceId);
        Prevenir();
    }

    static bool ModifieAffichage(string t) => t is "bible.show" or "song.show" or "display.show" or "agenda.show"
        or "next" or "prev" or "clear" or "noir" or "default.set" or "agenda.add" or "app.quit" or "compte.lier" or "compte.delier";

    // Aucune administration des comptes, du relais ou du processus depuis un navigateur.
    static bool CommandeWeb(string t) => t is "state.get" or "agenda.get" or "agenda.show" or "agenda.add"
        or "bible.livres" or "bible.preview" or "bible.search" or "bible.show" or "bible.dictee"
        or "song.open" or "song.search" or "song.show" or "display.list" or "display.show"
        or "next" or "prev" or "clear" or "noir" or "default.set" or "cam.info" or "cam.ack";

    static bool Local(TcpClient c, Dictionary<string, string> h, bool socket)
    {
        if (c.Client.LocalEndPoint is not IPEndPoint local || c.Client.RemoteEndPoint is not IPEndPoint autre) return false;
        var b = autre.Address.GetAddressBytes();
        bool prive = IPAddress.IsLoopback(autre.Address) || b.Length == 4 &&
            (b[0] == 10 || b[0] == 172 && b[1] is >= 16 and <= 31 || b[0] == 192 && b[1] == 168);
        if (!prive || h.GetValueOrDefault("Host") != local.ToString()) return false;
        return !socket || h.GetValueOrDefault("Origin") == "http://" + local;
    }

    async Task TelecommandePage(Stream s, string chemin, string hote)
    {
        var (fichier, type) = chemin switch
        {
            "/telecommande" or "/telecommande/" => ("index.html", "text/html"),
            "/telecommande/style.css" => ("style.css", "text/css"),
            "/telecommande/app.js" => ("app.js", "text/javascript"),
            "/telecommande/sha256.min.js" => ("sha256.min.js", "text/javascript"),
            _ => ("", "")
        };
        if (fichier.Length == 0) return;
        using var contenu = typeof(Telephone).Assembly.GetManifestResourceStream("Telecommande." + fichier);
        if (contenu == null) throw new FileNotFoundException(fichier);
        var h = Encoding.ASCII.GetBytes($"HTTP/1.1 200 OK\r\nContent-Type: {type}; charset=utf-8\r\nContent-Length: {contenu.Length}\r\n" +
            "Cache-Control: no-store\r\nReferrer-Policy: no-referrer\r\nX-Content-Type-Options: nosniff\r\n" +
            "Content-Security-Policy: default-src 'none'; script-src 'self'; style-src 'self'; connect-src 'self' ws://"+
            hote + "; img-src 'self' blob: data:; media-src 'self' blob:; frame-ancestors 'none'; base-uri 'none'; form-action 'none'\r\nConnection: close\r\n\r\n");
        await s.WriteAsync(h, fin.Token);
        await contenu.CopyToAsync(s, fin.Token);
    }
}
