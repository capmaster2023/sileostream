using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using QRCoder;

namespace MyVerse.Ui;

/// <summary>
/// Fenêtre « Téléphone » : code QR de jumelage, téléphones jumelés (révoquer), pare-feu Windows.
/// Le code QR n'est valable que tant que cette fenêtre est ouverte.
/// </summary>
public partial class TelephoneWindow : FenetreDialogue
{
    bool demande, dejaDemande, web = true;
    readonly System.Windows.Threading.DispatcherTimer rotation = new() { Interval = TimeSpan.FromMinutes(9) };

    public TelephoneWindow()
    {
        InitializeComponent();
        var t = App.Telephone;
        if (t.Port == 0)
        {
            QrAttente.Text = "Le module téléphone n'a pas pu démarrer (ports 47900 à 47909 occupés ?). Fermez les autres copies de Siloé Stream puis rouvrez Siloé Stream.";
        }
        else
        {
            foreach (var ip in Telephone.AdressesLocales()) Reseau.Items.Add(ip);
            if (Reseau.Items.Count > 0) Reseau.SelectedIndex = 0;
            Reseau.SelectionChanged += (_, _) => AfficherCode(true);
            Web.Click += (_, _) => AfficherCode(true);
            Appli.Click += (_, _) => AfficherCode(false);
            Renouveler.Click += (_, _) => AfficherCode(web);
            rotation.Tick += (_, _) => AfficherCode(web);
            AfficherCode(Reseau.Items.Count > 0);
        }
        Appareils();
        MajParefeu();
        t.Change += Changement;
        App.ParefeuChange += ParefeuChange;
        Closed += (_, _) =>
        {
            rotation.Stop();
            t.Change -= Changement;
            App.ParefeuChange -= ParefeuChange;
            t.FermerJumelage();
        };
        Fermer.Click += (_, _) => Close();
        ParefeuBtn.Click += (_, _) => DemanderParefeu();
        // comme la 3.x : à l'ouverture, la demande Windows s'affiche si l'autorisation manque
        Loaded += (_, _) => { if (App.Parefeu_ == "missing" && App.AutoTest == null) DemanderParefeu(); };
    }

    /// <summary>Le contrôle du pare-feu (au démarrage) vient de finir : mise à jour, et la demande Windows si besoin.</summary>
    void ParefeuChange()
    {
        Dispatcher.BeginInvoke(new Action(() =>
        {
            if (!IsLoaded) return;
            MajParefeu();
            if (App.Parefeu_ == "missing" && !dejaDemande && App.AutoTest == null) DemanderParefeu();
        }));
    }

    void Changement() => Dispatcher.BeginInvoke(new Action(() =>
    {
        if (!IsLoaded) return;
        Appareils();
        if (web && !App.Telephone.CodeWebActif && Reseau.SelectedItem != null) AfficherCode(true);
    }));

    void AfficherCode(bool navigateur)
    {
        var tel = App.Telephone;
        tel.FermerJumelage();
        web = navigateur;
        Web.Style = Style_(web ? "BtnOr" : "Btn");
        Appli.Style = Style_(web ? "Btn" : "BtnOr");
        Reseau.Visibility = web ? Visibility.Visible : Visibility.Collapsed;
        Consigne.Text = web
            ? "Sur le même Wi-Fi, scannez avec l’appareil photo, puis ouvrez le lien."
            : "Dans l’application Android Siloé Stream, touchez « Scanner le code QR ».";
        Details.Text = web
            ? "Un code par appareil. Autorisez l’affichage dans la liste ci-dessous. Utilisez un réseau de confiance, la connexion locale est en HTTP."
            : "Gardez cette fenêtre ouverte pendant le jumelage. L’application se reconnectera automatiquement.";
        var ip = Reseau.SelectedItem as string;
        Info.Text = ip != null ? $"{tel.NomPc} · {ip} · code renouvelé automatiquement" : "Connectez le PC au réseau Wi-Fi du téléphone.";
        var url = web ? tel.OuvrirJumelageWeb(ip) : tel.OuvrirJumelage();
        Qr.Source = null;
        QrAttente.Visibility = Visibility.Visible;
        QrAttente.Text = "Aucune adresse Wi-Fi disponible.";
        try
        {
            if (url != null)
            {
                Qr.Source = CodeQr(url);
                QrAttente.Visibility = Visibility.Collapsed;
            }
        }
        catch (Exception e) { QrAttente.Text = "Code QR indisponible."; Journal.Erreur("code QR", e); }
        rotation.Stop();
        rotation.Start();
    }

    /// <summary>Code QR (noir sur blanc, bien lisible par l'appareil photo).</summary>
    public static BitmapImage CodeQr(string texte)
    {
        using var gen = new QRCodeGenerator();
        using var data = gen.CreateQrCode(texte, QRCodeGenerator.ECCLevel.M);
        var png = new PngByteQRCode(data).GetGraphic(10);
        var bmp = new BitmapImage();
        bmp.BeginInit();
        bmp.CacheOption = BitmapCacheOption.OnLoad;
        bmp.StreamSource = new MemoryStream(png);
        bmp.EndInit();
        bmp.Freeze();
        return bmp;
    }

    void Appareils()
    {
        Liste.Children.Clear();
        var connectes = App.Telephone.Connectes();
        var liste = App.Telephone.Store.Liste();
        if (liste.Count == 0) { Liste.Children.Add(new TextBlock { Text = "Aucun téléphone jumelé.", Style = Style_("Muet") }); return; }
        foreach (var a in liste)
        {
            bool en = connectes.Contains(a.DeviceId);
            var ligne = new DockPanel();
            var x = new Button { Style = Style_("BtnDanger"), Content = "Révoquer" };
            var id = a.DeviceId;
            var nom = a.Nom;
            x.Click += (_, _) =>
            {
                if (Dialogue.Confirmer(this, $"Révoquer « {nom} » ? Il devra scanner un nouveau code.", "Révoquer")) App.Telephone.Revoquer(id);
                Appareils();
            };
            DockPanel.SetDock(x, Dock.Right);
            ligne.Children.Add(x);
            bool autorise = App.Telephone.Store.PeutAfficher(id);
            var droit = new Button
            {
                Style = Style_(autorise ? "BtnPetit" : "BtnPetitOr"),
                Content = autorise ? "Retirer l’affichage" : "Autoriser l’affichage",
                ToolTip = autorise ? "Passer en lecture seule" : "Autoriser les commandes du rôle choisi",
                Height = 34, MinWidth = 155, Margin = new Thickness(0, 0, 8, 0)
            };
            droit.Click += (_, _) => App.Telephone.AutoriserAffichage(id, !App.Telephone.Store.PeutAfficher(id));
            DockPanel.SetDock(droit, Dock.Right);
            ligne.Children.Add(droit);
            // 1.7.1 : le rôle du téléphone (Admin, Versets, Chants, Caméraman)
            var role = new ComboBox { Width = 130, Height = 32, Margin = new Thickness(0, 0, 8, 0), VerticalContentAlignment = VerticalAlignment.Center, ToolTip = "Ce que ce téléphone a le droit de faire" };
            foreach (var r in Roles.Tous) role.Items.Add(new ComboBoxItem { Content = Telephone.EstWeb(id) && r == Roles.Admin ? "Régie complète" : Roles.Nom(r), Tag = r });
            var actuel = App.Telephone.Store.Role(id);
            role.SelectedIndex = Array.IndexOf(Roles.Tous, actuel);
            role.SelectionChanged += (_, _) =>
            {
                if (role.SelectedItem is ComboBoxItem { Tag: string r } && r != App.Telephone.Store.Role(id)) App.Telephone.ChangerRole(id, r);
            };
            DockPanel.SetDock(role, Dock.Right);
            ligne.Children.Add(role);
            var point = new System.Windows.Shapes.Ellipse { Width = 9, Height = 9, Fill = Pinceau(en ? "Vert" : "Brume2"), VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 8, 0) };
            DockPanel.SetDock(point, Dock.Left);
            ligne.Children.Add(point);
            var t = new TextBlock { VerticalAlignment = VerticalAlignment.Center, TextWrapping = TextWrapping.Wrap };
            t.Inlines.Add(new System.Windows.Documents.Run(a.Nom.Length > 0 ? a.Nom : "Téléphone") { FontWeight = FontWeights.Bold });
            string vu = en ? " connecté" : DateTimeOffset.TryParse(a.VuLe, out var d) ? " vu le " + d.LocalDateTime.ToString("d MMMM yyyy à HH:mm", new System.Globalization.CultureInfo("fr-CA")) : "";
            t.Inlines.Add(new System.Windows.Documents.Run(vu) { Foreground = Pinceau(en ? "Vert" : "Brume2"), FontSize = 13 });
            ligne.Children.Add(t);
            Liste.Children.Add(new Border { Background = Pinceau("Nuit2"), CornerRadius = new CornerRadius(10), Padding = new Thickness(10, 8, 10, 8), Margin = new Thickness(0, 0, 0, 6), Child = ligne });
        }
    }

    void MajParefeu()
    {
        var p = App.Parefeu_;
        Parefeu.Text = p switch
        {
            "ok" => "Pare-feu Windows : autorisé.",
            "refused" => "Pare-feu : autorisation refusée. Le téléphone ne pourra pas se connecter. Cliquez « Autoriser dans le pare-feu » puis acceptez la demande Windows.",
            "error" => "Pare-feu : la règle n'a pas pu être ajoutée. Cliquez « Autoriser dans le pare-feu ».",
            "missing" => "Pare-feu : autorisation nécessaire pour le téléphone. Acceptez la demande de Windows (ou cliquez « Autoriser dans le pare-feu »).",
            "demande" => "Pare-feu : acceptez la demande de Windows…",
            _ => "Pare-feu : vérification…",
        };
        Parefeu.Foreground = p is "refused" or "error" or "missing" ? Pinceau("RougeTexte") : Pinceau("Brume2");
        ParefeuBtn.Visibility = p is "ok" or "demande" ? Visibility.Collapsed : Visibility.Visible;
    }

    async void DemanderParefeu()
    {
        if (demande) return;
        demande = true;
        dejaDemande = true;
        App.Parefeu_ = "demande";
        MajParefeu();
        var r = await Task.Run(MyVerse.Parefeu.Demander);
        Journal.Info("pare-feu Windows : " + r);
        App.Parefeu_ = r;
        demande = false;
        if (IsLoaded) MajParefeu();
        (Owner as MainWindow)?.MajTelephone();
    }
}
