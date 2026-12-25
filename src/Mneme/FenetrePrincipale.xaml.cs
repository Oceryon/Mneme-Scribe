using System.ComponentModel;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using Mneme.Audio;
using Mneme.Reunions;
using Velopack;
using Velopack.Sources;

namespace Mneme.Appli;

/// <summary>Une ligne de la liste de gauche.</summary>
sealed class Fiche : INotifyPropertyChanged
{
    public required string Dossier { get; init; }
    public required DateTime Date { get; init; }
    public string Titre { get; private set; } = "";
    public string Detail { get; private set; } = "";
    /// <summary>Tout ce qui se cherche, déjà sans accents ni majuscules.</summary>
    public string Texte { get; private set; } = "";
    public event PropertyChangedEventHandler? PropertyChanged;

    public static Fiche De(Reunion r) { var f = new Fiche { Dossier = r.Dossier, Date = r.Date }; f.Relire(r); return f; }

    public void Relire(Reunion r)
    {
        lock (r)
        {
            Titre = r.Titre.Length > 0 ? r.Titre : "Sans titre";
            Detail = r.EnCours ? "En cours…" : $"{Date:dd/MM/yyyy HH'h'mm} · {Duree(r.Duree)}";
            Texte = Recherches.Aplatir(Titre + "\n" + string.Join("\n", r.Repliques.Select(x => x.Texte)) + "\n" + string.Join("\n", r.Locuteurs.Select(l => l.Nom).Concat(r.Invites)) + "\n" + r.Lieu + "\n" + r.OrdreDuJour);
        }
        PropertyChanged?.Invoke(this, new(null));
    }

    static string Duree(double s) => s < 60 ? $"{s:0} s" : s < 3600 ? $"{s / 60:0} min" : $"{(int)(s / 3600)} h {(int)(s % 3600 / 60):00}";
}

public partial class FenetrePrincipale : Window
{
    readonly Accueil _accueil;
    readonly DispatcherTimer _frappe = new() { Interval = TimeSpan.FromMilliseconds(200) };
    List<Fiche> _fiches = [];
    PageTranscription? _direct;
    UpdateManager? _versions; UpdateInfo? _version;
    bool _fermer, _parCode;

    public FenetrePrincipale(string? fichier)
    {
        InitializeComponent();
        _accueil = new(this);
        Page.Content = _accueil;
        _frappe.Tick += (_, _) => { _frappe.Stop(); Filtrer(); };
        Loaded += async (_, _) =>
        {
            await ChargerAsync();
            if (fichier is not null) await _accueil.TranscrireAsync(fichier);
            await ChercherUneVersionAsync();
        };
    }

    // ---- La liste ----

    async Task ChargerAsync()
    {
        var racine = Reglages.Actuels.Dossier;
        _fiches = await Task.Run(() =>
        {
            if (!Directory.Exists(racine)) return [];
            var liste = new List<Fiche>();
            foreach (var d in Directory.EnumerateDirectories(racine))
            {
                if (Reunion.Ouvrir(d) is not { } r) continue;
                // Restée « en cours » : la dernière fois, le PC ou l'application s'est arrêté net.
                if (r.EnCours && d != _direct?.Reunion.Dossier) try { Enregistreur.Clore(r); } catch (Exception e) { Emplacements.Noter(e); }
                liste.Add(Fiche.De(r));
            }
            return liste;
        });
        Filtrer();
    }

    void Filtrer()
    {
        var mots = Recherches.Aplatir(Recherche.Text).Split(' ', StringSplitOptions.RemoveEmptyEntries);
        var choisi = (Page.Content as PageTranscription)?.Reunion.Dossier;
        _parCode = true;
        Liste.ItemsSource = _fiches.Where(f => mots.All(f.Texte.Contains)).OrderByDescending(f => f.Date).ToList();
        Liste.SelectedItem = Liste.Items.Cast<Fiche>().FirstOrDefault(f => f.Dossier == choisi);
        _parCode = false;
        ListeVide.Text = mots.Length > 0 ? "Rien de tel dans tes transcriptions." : "Tes transcriptions apparaîtront ici.";
        ListeVide.Visibility = Liste.Items.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    void RechercheChangee(object s, TextChangedEventArgs e) { _frappe.Stop(); _frappe.Start(); }

    void ChoixDansLaListe(object s, SelectionChangedEventArgs e)
    {
        if (_parCode || Liste.SelectedItem is not Fiche f) return;
        if (f.Dossier == _direct?.Reunion.Dossier) { Aller(_direct); return; }
        if (Reunion.Ouvrir(f.Dossier) is { } r) Aller(new PageTranscription(this, r, null) { AChercher = Recherche.Text.Trim() });
        else { MessageBox.Show(this, "Cette transcription est introuvable ou illisible.", Title); _fiches.Remove(f); Filtrer(); }
    }

    void Aller(object page)
    {
        if (ReferenceEquals(Page.Content, page)) return;
        (Page.Content as PageTranscription)?.Quitter();
        Page.Content = page;
        if (page is Accueil a) a.Actualiser();
    }

    void AllerALAccueil(object s, RoutedEventArgs e)
    {
        _parCode = true; Liste.SelectedItem = null; _parCode = false;
        Aller(_accueil);
    }

    /// <summary>À appeler quand une réunion a changé de titre, de durée ou de texte.</summary>
    internal void Rafraichir(Reunion r)
    {
        if (_fiches.Find(f => f.Dossier == r.Dossier) is { } f) f.Relire(r);
        else { _fiches.Add(Fiche.De(r)); Filtrer(); }
    }

    internal void Oublier(Reunion r)
    {
        _fiches.RemoveAll(f => f.Dossier == r.Dossier);
        AllerALAccueil(this, new());
        Filtrer();
    }

    // ---- Le direct ----

    internal bool Occupe => _direct is not null;

    internal async Task LancerAsync(Genre genre, string? fichier = null)
    {
        if (_direct is not null) { Aller(_direct); return; }
        Enregistreur e;
        try { e = new(genre, fichier); }
        catch (Exception x) when (x is IOException or UnauthorizedAccessException or System.Runtime.InteropServices.COMException or ArgumentException or InvalidOperationException)
        {
            Emplacements.Noter(x);
            MessageBox.Show(this, fichier is null ? $"Impossible de créer la transcription :\n\n{x.Message}" : $"Windows ne sait pas lire le son de « {Path.GetFileName(fichier)} ».", Title, MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }
        var page = _direct = new PageTranscription(this, e.Reunion, e);
        if (genre != Genre.Fichier) _ = AssocierAsync(e, page);
        Rafraichir(e.Reunion);
        Aller(page);
        Filtrer();
        try { await e.DemarrerAsync(); }
        catch (Exception x)
        {
            Emplacements.Noter(x);
            MessageBox.Show(this, $"La transcription n'a pas pu démarrer :\n\n{x.Message}", Title, MessageBoxButton.OK, MessageBoxImage.Warning);
            await page.TerminerAsync();
        }
    }

    /// <summary>Donne à la transcription le titre, les invités et l'ordre du jour de la réunion de l'agenda, dès qu'il est lu.</summary>
    async Task AssocierAsync(Enregistreur e, PageTranscription page)
    {
        var titre = e.Reunion.Titre;
        if (await _accueil.ReunionAsync() is not { } r) return;
        lock (e.Reunion)
        {
            var saisi = e.Reunion.Titre;
            e.Reunion.Reprendre(r);
            // Un titre écrit pendant que l'agenda se lisait compte plus que le sien.
            if (saisi != titre) e.Reunion.Titre = saisi;
        }
        page.DetailsChanges();
    }

    internal void DirectTermine(PageTranscription page)
    {
        if (ReferenceEquals(_direct, page)) _direct = null;
        Rafraichir(page.Reunion);
        if (_fermer) Close();
    }

    protected override async void OnClosing(CancelEventArgs e)
    {
        base.OnClosing(e);
        if (_direct is null) { (Page.Content as PageTranscription)?.Quitter(); return; }
        e.Cancel = true;
        if (_fermer || _direct.EnClôture) { _fermer = true; return; }
        if (MessageBox.Show(this, "Une transcription est en cours. La terminer et fermer ?", Title, MessageBoxButton.OKCancel, MessageBoxImage.Question) != MessageBoxResult.OK) return;
        _fermer = true;
        // La fermeture en cours doit d'abord finir d'être annulée.
        await Dispatcher.Yield(DispatcherPriority.Background);
        if (_direct is { } d) await d.TerminerAsync(); else Close();
    }

    // ---- Les fichiers déposés ----

    static string? FichierDe(DragEventArgs e) =>
        e.Data.GetData(DataFormats.FileDrop) is string[] and [var f, ..] && Fichier.Extensions.Contains(Path.GetExtension(f).ToLowerInvariant()) ? f : null;

    void SurvolDeFichier(object s, DragEventArgs e)
    {
        var bon = FichierDe(e) is not null && !Occupe && Emplacements.Modeles.Prets;
        e.Effects = bon ? DragDropEffects.Copy : DragDropEffects.None;
        e.Handled = true;
        Depot.Visibility = bon ? Visibility.Visible : Visibility.Collapsed;
    }

    protected override void OnDragLeave(DragEventArgs e) { base.OnDragLeave(e); Depot.Visibility = Visibility.Collapsed; }

    async void DepotDeFichier(object s, DragEventArgs e)
    {
        Depot.Visibility = Visibility.Collapsed;
        if (FichierDe(e) is { } f && !Occupe) await _accueil.TranscrireAsync(f);
    }

    // ---- Le reste ----

    void OuvrirLesReglages(object s, RoutedEventArgs e)
    {
        var avant = Reglages.Actuels.Dossier;
        new FenetreReglages { Owner = this }.ShowDialog();
        (Page.Content as PageTranscription)?.Redessiner();
        _accueil.Actualiser();
        if (avant != Reglages.Actuels.Dossier) _ = ChargerAsync();
    }

    async Task ChercherUneVersionAsync()
    {
        if (!Reglages.Actuels.ChercherLesVersions) return;
        try
        {
            var m = new UpdateManager(new GithubSource("https://github.com/Oceryon/Mneme-Scribe", null, false));
            if (!m.IsInstalled || await m.CheckForUpdatesAsync() is not { } v) return;
            await m.DownloadUpdatesAsync(v);
            (_versions, _version) = (m, v);
            NouvelleVersion.Content = $"Installer la version {v.TargetFullRelease.Version}";
            NouvelleVersion.Visibility = Visibility.Visible;
        }
        // Pas de connexion, ou GitHub indisponible : l'application n'en a pas besoin.
        catch (Exception e) { Emplacements.Noter(e); }
    }

    void InstallerLaVersion(object s, RoutedEventArgs e)
    {
        if (Occupe) { MessageBox.Show(this, "Termine d'abord la transcription en cours.", Title); return; }
        _versions!.ApplyUpdatesAndRestart(_version!);
    }
}
