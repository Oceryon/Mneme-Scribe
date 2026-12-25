using System.ComponentModel;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using Tiron.Audio;
using Tiron.Reunions;
using Velopack;
using Velopack.Sources;

namespace Tiron.Appli;

/// <summary>Une ligne de la liste de gauche.</summary>
sealed class Fiche : INotifyPropertyChanged
{
    public required string Dossier { get; init; }
    public required DateTime Date { get; init; }
    public string Titre { get; private set; } = "";
    public string Detail { get; private set; } = "";
    /// <summary>Tout ce qui se cherche, déjà sans accents ni majuscules.</summary>
    public string Texte { get; private set; } = "";
    /// <summary>La phrase où la recherche a trouvé, ou rien.</summary>
    public string Extrait { get; private set; } = "";
    /// <summary>L'intertitre sous lequel elle se range.</summary>
    public string Periode { get; set; } = "";
    string _original = "";
    public event PropertyChangedEventHandler? PropertyChanged;

    public bool Convient(string[] mots)
    {
        if (!mots.All(Texte.Contains)) return false;
        var extrait = Recherches.Extrait(Texte, _original, mots, Titre.Length);
        if (extrait != Extrait) { Extrait = extrait; PropertyChanged?.Invoke(this, new(nameof(Extrait))); }
        return true;
    }

    public static Fiche De(Reunion r) { var f = new Fiche { Dossier = r.Dossier, Date = r.Date }; f.Relire(r); return f; }

    public void Relire(Reunion r)
    {
        lock (r)
        {
            Titre = r.Titre.Length > 0 ? r.Titre : "Sans titre";
            Detail = r.EnCours ? "En cours…" : $"{Date:dd/MM/yyyy HH'h'mm} · {Duree(r.Duree)}";
            _original = Titre + "\n" + string.Join("\n", r.Repliques.Select(x => x.Texte)) + "\n" + string.Join("\n", r.Locuteurs.Select(l => l.Nom).Concat(r.Invites)) + "\n" + r.Lieu + "\n" + r.OrdreDuJour + "\n" + r.Notes;
            Texte = Recherches.Aplatir(_original);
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
    readonly Queue<string> _file = new();
    bool _fermer, _parCode;
    Task? _chargement;

    /// <summary>La prochaine fermeture arrête l'application, même si elle devait rester près de l'horloge.</summary>
    internal bool PourDeBon { get; set; }
    /// <summary>Fichiers qui attendent leur tour.</summary>
    internal int EnAttente => _file.Count;

    public FenetrePrincipale(string? fichier)
    {
        InitializeComponent();
        Places.Poser(this, Reglages.Actuels.Fenetre);
        _accueil = new(this);
        Page.Content = _accueil;
        _frappe.Tick += (_, _) => { _frappe.Stop(); Filtrer(); };
        Loaded += async (_, _) =>
        {
            await (_chargement ?? Charger());
            if (fichier is not null) await PrendreAsync(fichier);
            await ChercherUneVersionAsync();
        };
    }

    /// <summary>La fenêtre revient après être restée près de l'horloge, parfois des jours : la liste et la version se revoient.</summary>
    internal async void Revenir()
    {
        // Première ouverture : le chargement est déjà en route.
        if (_chargement is not { IsCompleted: true }) return;
        if (_direct is null) await Charger();
        if (_version is null) await ChercherUneVersionAsync();
    }

    // ---- La liste ----

    /// <summary>Relit le dossier. Jamais deux lectures à la fois : chacune peut clore une réunion interrompue ou effacer un vieux son.</summary>
    Task Charger()
    {
        return _chargement = Suivre(_chargement);
        async Task Suivre(Task? avant) { if (avant is not null) await avant; await ChargerAsync(); }
    }

    async Task ChargerAsync()
    {
        var (racine, jours) = (Reglages.Actuels.Dossier, Reglages.Actuels.JoursDuSon);
        _fiches = await Task.Run(() =>
        {
            if (!Directory.Exists(racine)) return [];
            var liste = new List<Fiche>();
            foreach (var d in Directory.EnumerateDirectories(racine))
            {
                if (Reunion.Ouvrir(d) is not { } r) continue;
                // Restée « en cours » : la dernière fois, le PC ou l'application s'est arrêté net.
                if (r.EnCours && d != _direct?.Reunion.Dossier) try { Ecoute.Clore(r); } catch (Exception e) { Emplacements.Noter(e); }
                if (Menage.Concerne(r, jours, DateTime.Now)) Menage.Faire(r);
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
        var maintenant = DateTime.Now;
        foreach (var f in _fiches) f.Periode = Periodes.De(f.Date, maintenant);
        var vue = new System.Windows.Data.ListCollectionView(_fiches.Where(f => f.Convient(mots)).OrderByDescending(f => f.Date).ToList());
        vue.GroupDescriptions.Add(new System.Windows.Data.PropertyGroupDescription(nameof(Fiche.Periode)));
        Liste.ItemsSource = vue;
        Liste.SelectedItem = Liste.Items.Cast<Fiche>().FirstOrDefault(f => f.Dossier == choisi);
        _parCode = false;
        ListeVide.Text = mots.Length > 0 ? "Rien de tel dans tes transcriptions." : "Tes transcriptions apparaîtront ici.";
        ListeVide.Visibility = Liste.Items.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    void RechercheChangee(object s, TextChangedEventArgs e) { _frappe.Stop(); _frappe.Start(); }

    void ChoixDansLaListe(object s, SelectionChangedEventArgs e)
    {
        if (!_parCode && Liste.SelectedItem is Fiche f) Ouvrir(f);
    }

    void Ouvrir(Fiche f)
    {
        if (f.Dossier == _direct?.Reunion.Dossier) { Aller(_direct); return; }
        if (Reunion.Ouvrir(f.Dossier) is { } r) Aller(new PageTranscription(this, r, null) { AChercher = Recherche.Text.Trim() });
        else { MessageBox.Show(this, "Cette transcription est introuvable ou illisible.", Title); _fiches.Remove(f); Filtrer(); }
    }

    /// <summary>La transcription du même nom qui a précédé celle-ci, comme celle de la semaine dernière pour une réunion régulière.</summary>
    internal (DateTime Date, Action Ouvrir)? Precedente(Reunion r)
    {
        var titre = Recherches.Aplatir(r.Titre.Trim());
        var avant = titre.Length == 0 ? null : _fiches.Where(f => f.Dossier != r.Dossier && f.Date < r.Date && Recherches.Aplatir(f.Titre.Trim()) == titre).MaxBy(f => f.Date);
        // La liste montre ensuite où l'on est.
        return avant is null ? null : (avant.Date, () => { Ouvrir(avant); Filtrer(); });
    }

    /// <summary>Les raccourcis valent où que soit le clavier dans la fenêtre.</summary>
    protected override void OnPreviewKeyDown(System.Windows.Input.KeyEventArgs e)
    {
        base.OnPreviewKeyDown(e);
        (Page.Content as PageTranscription)?.Touche(e);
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

    /// <summary>Les transcriptions du même moment, à six heures près, les plus proches d'abord : celles qu'un appel coupé a pu séparer.</summary>
    internal List<Fiche> Voisines(Reunion r) =>
        [.. _fiches.Where(f => f.Dossier != r.Dossier && f.Dossier != _direct?.Reunion.Dossier && (f.Date - r.Date).Duration() < TimeSpan.FromHours(6)).OrderBy(f => (f.Date - r.Date).Duration()).Take(6)];

    /// <summary>Des transcriptions en ont remplacé d'autres : la liste suit, et la première s'ouvre.</summary>
    internal void Remplacer(Reunion[] anciennes, List<Reunion> neuves, string apres)
    {
        _fiches.RemoveAll(f => anciennes.Any(r => r.Dossier == f.Dossier && !Directory.Exists(r.Dossier)));
        _fiches.AddRange(neuves.Select(Fiche.De));
        var page = new PageTranscription(this, neuves[0], null);
        Aller(page);
        Filtrer();
        // Windows peut refuser la Corbeille : un fichier ouvert ailleurs, un disque sans Corbeille.
        page.Offrir(anciennes.Any(r => Directory.Exists(r.Dossier)) ? "C'est fait, mais l'original n'a pas pu aller à la Corbeille : il est toujours dans la liste." : apres, "D'accord");
    }

    // ---- Le direct ----

    internal bool Occupe => _direct is not null;

    /// <summary>Transcrit ces fichiers l'un après l'autre.</summary>
    /// <summary>Un fichier donné au lancement, ou d'un double-clic.</summary>
    internal async Task PrendreAsync(string fichier) { if (Paquet.EnEstUn(fichier) || Emplacements.Modeles.Prets) await TranscrireAsync([fichier]); }

    /// <summary>Range les transcriptions venues d'ailleurs, et montre la dernière.</summary>
    async Task RecevoirAsync(List<string> paquets)
    {
        Reunion? derniere = null;
        List<string> aEcrire = [];
        foreach (var p in paquets)
            try
            {
                derniere = await Task.Run(() => Paquet.Ouvrir(p, Reglages.Actuels.Dossier)); Rafraichir(derniere);
                if (derniere.ResteAEcrire && Emplacements.Modeles.Prets) aEcrire.Add(derniere.CheminAudio!);
            }
            catch (Exception x) when (x is IOException or InvalidDataException or UnauthorizedAccessException)
            {
                Emplacements.Noter(x);
                MessageBox.Show(this, $"« {Path.GetFileName(p)} » ne s'ouvre pas :\n\n{x.Message}", Title, MessageBoxButton.OK, MessageBoxImage.Warning);
            }
        if (derniere is null) return;
        Recherche.Text = "";
        Filtrer();
        Liste.SelectedItem = Liste.Items.Cast<Fiche>().FirstOrDefault(f => f.Dossier == derniere.Dossier);
        // Le téléphone a gardé sa batterie : il n'a envoyé que le son.
        if (aEcrire.Count > 0) await TranscrireAsync(aEcrire);
    }

    internal async Task TranscrireAsync(IEnumerable<string> fichiers)
    {
        var recus = fichiers.ToLookup(Paquet.EnEstUn);
        if (recus[true].Any()) await RecevoirAsync([.. recus[true]]);
        fichiers = recus[false];
        if (!recus[false].Any()) return;
        // Vérifiés d'abord : un fichier illisible ne doit pas arrêter toute la série quand plus personne n'est devant l'écran.
        var tous = fichiers.Distinct().ToList();
        var illisibles = await Task.Run(() => tous.Where(f => { try { Fichier.Duree(f); return false; } catch (Exception x) { Emplacements.Noter(x); return true; } }).ToList());
        foreach (var f in tous.Except(illisibles)) if (!_file.Contains(f)) _file.Enqueue(f);
        if (illisibles.Count > 0) MessageBox.Show(this, $"Windows ne sait pas lire le son de :\n\n{string.Join("\n", illisibles.Select(Path.GetFileName))}", Title, MessageBoxButton.OK, MessageBoxImage.Warning);
        if (_direct is null && _file.TryDequeue(out var premier)) await LancerAsync(Genre.Fichier, premier);
    }

    internal void OublierLaFile() => _file.Clear();

    /// <param name="reunion">La réunion de l'agenda, si elle est déjà connue ; sinon, celle choisie à l'accueil.</param>
    /// <param name="montrer">Faux pour un fichier suivant, quand la personne regarde autre chose.</param>
    internal async Task LancerAsync(Genre genre, string? fichier = null, Agenda.RendezVous? reunion = null, bool montrer = true)
    {
        // Le chargement de la liste clôt les réunions restées « en cours » : il ne doit pas croiser celle qui commence.
        await (_chargement ?? Charger());
        if (_direct is not null)
        {
            if (fichier is not null && !_file.Contains(fichier)) _file.Enqueue(fichier);
            Aller(_direct);
            return;
        }
        Enregistreur e;
        try { e = new(genre, fichier); }
        catch (Exception x) when (x is IOException or UnauthorizedAccessException or System.Runtime.InteropServices.COMException or ArgumentException or InvalidOperationException)
        {
            Emplacements.Noter(x);
            MessageBox.Show(this, fichier is null ? $"Impossible de créer la transcription :\n\n{x.Message}" : $"Windows ne sait pas lire le son de « {Path.GetFileName(fichier)} ».", Title, MessageBoxButton.OK, MessageBoxImage.Warning);
            // Un fichier illisible n'arrête pas les suivants.
            if (_file.TryDequeue(out var autre)) await LancerAsync(Genre.Fichier, autre, montrer: montrer);
            return;
        }
        var page = _direct = new PageTranscription(this, e.Reunion, e);
        if (genre != Genre.Fichier) _ = AssocierAsync(e, page, reunion);
        Rafraichir(e.Reunion);
        if (montrer) Aller(page);
        Filtrer();
        if (genre != Genre.Fichier) { RaccourciActif = Brancher(true); page.Redessiner(); }
        try { await e.DemarrerAsync(); }
        catch (Exception x)
        {
            Emplacements.Noter(x);
            MessageBox.Show(this, $"La transcription n'a pas pu démarrer :\n\n{x.Message}", Title, MessageBoxButton.OK, MessageBoxImage.Warning);
            await page.TerminerAsync();
        }
    }

    /// <summary>Donne à la transcription le titre, les invités et l'ordre du jour de la réunion de l'agenda, dès qu'il est lu.</summary>
    async Task AssocierAsync(Enregistreur e, PageTranscription page, Agenda.RendezVous? connue)
    {
        var titre = e.Reunion.Titre;
        if ((connue ?? await _accueil.ReunionAsync()) is not { } r) return;
        lock (e.Reunion)
        {
            var saisi = e.Reunion.Titre;
            e.Reunion.Reprendre(r);
            // Un titre écrit pendant que l'agenda se lisait compte plus que le sien.
            if (saisi != titre) e.Reunion.Titre = saisi;
        }
        page.DetailsChanges();
    }

    // ---- Ctrl + Alt + M, quelle que soit la fenêtre devant ----

    const int Marquer = 1, AppelDeRaccourci = 0x312;
    System.Windows.Interop.HwndSource? _source;

    /// <summary>Faux si une autre application a déjà pris ce raccourci.</summary>
    internal bool RaccourciActif { get; private set; }

    /// <summary>Le raccourci n'est pris que le temps d'une écoute : le reste du temps, il est aux autres.</summary>
    bool Brancher(bool oui)
    {
        var h = new System.Windows.Interop.WindowInteropHelper(this).EnsureHandle();
        if (_source is null) { _source = System.Windows.Interop.HwndSource.FromHwnd(h); _source.AddHook(Entendre); }
        UnregisterHotKey(h, Marquer);
        const uint Alt = 1, Ctrl = 2, SansRepetition = 0x4000;
        return oui && RegisterHotKey(h, Marquer, Alt | Ctrl | SansRepetition, 'M');
    }

    nint Entendre(nint h, int message, nint w, nint l, ref bool traite)
    {
        if (message == AppelDeRaccourci && w == Marquer) { traite = true; _direct?.MarquerDeLoin(); }
        return 0;
    }

    [System.Runtime.InteropServices.LibraryImport("user32.dll")] [return: System.Runtime.InteropServices.MarshalAs(System.Runtime.InteropServices.UnmanagedType.Bool)] private static partial bool RegisterHotKey(nint fenetre, int numero, uint avec, uint touche);
    [System.Runtime.InteropServices.LibraryImport("user32.dll")] [return: System.Runtime.InteropServices.MarshalAs(System.Runtime.InteropServices.UnmanagedType.Bool)] private static partial bool UnregisterHotKey(nint fenetre, int numero);

    /// <summary>Attire l'œil sur la barre des tâches, sans prendre le premier plan.</summary>
    internal void Clignoter() { if (!IsActive) FlashWindow(new System.Windows.Interop.WindowInteropHelper(this).Handle, true); }
    [System.Runtime.InteropServices.LibraryImport("user32.dll")] [return: System.Runtime.InteropServices.MarshalAs(System.Runtime.InteropServices.UnmanagedType.Bool)] private static partial bool FlashWindow(nint fenetre, [System.Runtime.InteropServices.MarshalAs(System.Runtime.InteropServices.UnmanagedType.Bool)] bool inverser);

    internal void DirectTermine(PageTranscription page)
    {
        if (ReferenceEquals(_direct, page)) _direct = null;
        RaccourciActif = Brancher(false);
        Rafraichir(page.Reunion);
        if (_fermer) { Close(); return; }
        if (_file.TryDequeue(out var suivant)) _ = LancerAsync(Genre.Fichier, suivant, montrer: ReferenceEquals(Page.Content, page));
    }

    /// <summary>Arrête l'application, au lieu de la laisser près de l'horloge.</summary>
    internal void Quitter()
    {
        PourDeBon = true;
        // Une question peut être posée si une transcription est en cours : il faut voir la fenêtre.
        if (_direct is not null) ((App)Application.Current).Montrer();
        Close();
    }

    protected override async void OnClosing(CancelEventArgs e)
    {
        base.OnClosing(e);
        // Jamais montrée, elle n'a pas de place à retenir.
        if (IsVisible && Places.Lire(this) is var place && !place.AsSpan().SequenceEqual(Reglages.Actuels.Fenetre)) { Reglages.Actuels.Fenetre = place; Reglages.Actuels.Enregistrer(); }
        if (_direct is null)
        {
            (Page.Content as PageTranscription)?.Quitter();
            if (!PourDeBon && ((App)Application.Current).Retirer()) { e.Cancel = true; _fermer = false; Hide(); }
            return;
        }
        e.Cancel = true;
        if (_fermer || _direct.EnClôture) { _fermer = true; return; }
        if (MessageBox.Show(this, "Une transcription est en cours. La terminer et fermer ?", Title, MessageBoxButton.OKCancel, MessageBoxImage.Question) != MessageBoxResult.OK) { PourDeBon = false; return; }
        _fermer = true;
        _file.Clear();
        // La fermeture en cours doit d'abord finir d'être annulée.
        await Dispatcher.Yield(DispatcherPriority.Background);
        if (_direct is { } d) await d.TerminerAsync(); else Close();
    }

    // ---- Les fichiers déposés ----

    static List<string> FichiersDe(DragEventArgs e) =>
        e.Data.GetData(DataFormats.FileDrop) is string[] tous ? [.. tous.Where(f => Paquet.EnEstUn(f) || Fichier.Extensions.Contains(Path.GetExtension(f).ToLowerInvariant()))] : [];

    void SurvolDeFichier(object s, DragEventArgs e)
    {
        var fichiers = FichiersDe(e);
        var (combien, ranger) = (fichiers.Count, fichiers.TrueForAll(Paquet.EnEstUn));
        // Pendant un direct, non ; pendant un fichier, les autres prennent la suite.
        var bon = combien > 0 && (ranger || PeutTranscrire);
        DepotTexte.Text = ranger ? "Lâche ici pour ranger dans ta liste" : combien > 1 ? $"Lâche les {combien} fichiers pour les transcrire" : "Lâche le fichier pour le transcrire";
        e.Effects = bon ? DragDropEffects.Copy : DragDropEffects.None;
        e.Handled = true;
        Depot.Visibility = bon ? Visibility.Visible : Visibility.Collapsed;
    }

    protected override void OnDragLeave(DragEventArgs e) { base.OnDragLeave(e); Depot.Visibility = Visibility.Collapsed; }

    async void DepotDeFichier(object s, DragEventArgs e)
    {
        Depot.Visibility = Visibility.Collapsed;
        var fichiers = FichiersDe(e);
        await TranscrireAsync(PeutTranscrire ? fichiers : fichiers.Where(Paquet.EnEstUn));
    }

    bool PeutTranscrire => _direct is null or { DeFichier: true } && Emplacements.Modeles.Prets;

    // ---- Le reste ----

    void OuvrirLesReglages(object s, RoutedEventArgs e)
    {
        var avant = (Reglages.Actuels.Dossier, Reglages.Actuels.JoursDuSon);
        new FenetreReglages { Owner = this }.ShowDialog();
        (Page.Content as PageTranscription)?.Redessiner();
        _direct?.Apprendre();
        _accueil.Actualiser();
        ((App)Application.Current).Veiller();
        if (avant != (Reglages.Actuels.Dossier, Reglages.Actuels.JoursDuSon)) _ = Charger();
    }

    async Task ChercherUneVersionAsync()
    {
        if (!Reglages.Actuels.ChercherLesVersions) return;
        try
        {
            var m = new UpdateManager(new GithubSource("https://github.com/Oceryon/Tiron", null, false));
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
        // Cette commande arrête l'application net : l'icône près de l'horloge resterait affichée.
        ((App)Application.Current).RetirerLIcone();
        _versions!.ApplyUpdatesAndRestart(_version!);
    }
}
