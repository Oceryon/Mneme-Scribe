using System.IO;
using System.Net.Http;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using Microsoft.Win32;
using Tiron.Agenda;
using Tiron.Audio;
using Tiron.Parole;

namespace Tiron.Appli;

public partial class Accueil : UserControl
{
    readonly FenetrePrincipale _fenetre;
    CancellationTokenSource? _telechargement;
    readonly DispatcherTimer _horloge = new() { Interval = TimeSpan.FromMinutes(1) };
    Task<Lecture>? _lecture;
    RendezVous? _choisie;
    bool _parCode, _choisieALaMain;

    public Accueil(FenetrePrincipale fenetre)
    {
        InitializeComponent();
        _fenetre = fenetre;
        // L'accueil reste souvent ouvert : la réunion proposée suit l'heure.
        _horloge.Tick += (_, _) => _ = ChercherLaReunionAsync();
        IsVisibleChanged += (_, _) => _horloge.IsEnabled = IsVisible;
        Actualiser();
    }

    // ---- La réunion de l'agenda ----

    async Task ChercherLaReunionAsync()
    {
        var voulus = Agendas.Voulus;
        Reunions.Visibility = ReunionTexte.Visibility = voulus ? Visibility.Visible : Visibility.Collapsed;
        if (!voulus) { _lecture = null; Reunions.ItemsSource = null; return; }
        if (Reunions.ItemsSource is null) Poser([new("Lecture de l'agenda…", null)], null);
        var l = await (_lecture = Agendas.LireAsync(DateTime.Today));
        // Un choix fait à la main tient tant que la réunion est encore là.
        var choisie = _choisieALaMain ? l.Reunions.FirstOrDefault(r => r == _choisie || r.Titre == _choisie?.Titre && r.Debut == _choisie.Debut) : RendezVous.EnCours(l.Reunions, DateTime.Now);
        var rien = l.Reunions.Count > 0 ? "Aucune" : l.Soucis.Count > 0 ? $"Aucune. {l.Soucis[0]}" : "Aucune aujourd'hui";
        Poser([new(rien, null), .. l.Reunions.Select(r => new Ligne(Agendas.Decrire(r), r))], choisie);
    }

    void Poser(List<Ligne> lignes, RendezVous? choisie)
    {
        _parCode = true;
        Reunions.ItemsSource = lignes;
        Reunions.SelectedItem = lignes.Find(x => x.Reunion is not null && ReferenceEquals(x.Reunion, choisie)) ?? lignes[0];
        _choisie = choisie;
        _parCode = false;
    }

    void ReunionChoisie(object s, SelectionChangedEventArgs e)
    {
        if (_parCode || Reunions.SelectedItem is not Ligne l) return;
        (_choisie, _choisieALaMain) = (l.Reunion, true);
    }

    /// <summary>La réunion à associer à la transcription qui commence ; attend l'agenda s'il est encore en lecture.</summary>
    internal async Task<RendezVous?> ReunionAsync()
    {
        if (_lecture is { IsCompleted: false } enCours && !_choisieALaMain) return RendezVous.EnCours((await enCours).Reunions, DateTime.Now);
        // L'accueil a pu rester ouvert depuis tout à l'heure : ce qu'il proposait seul est revu à l'heure qu'il est.
        var choix = _choisieALaMain ? _choisie : _lecture is { IsCompletedSuccessfully: true } l ? RendezVous.EnCours(l.Result.Reunions, DateTime.Now) : null;
        _choisieALaMain = false;
        return choix;
    }

    internal void Actualiser()
    {
        var r = Reglages.Actuels;
        _parCode = true;
        Remplir(Micros, Captation.Micros, r.Micro);
        Remplir(Sorties, Captation.Sorties, r.Sortie);
        Seul.IsChecked = r.SeulAuMicro; Garder.IsChecked = r.GarderLeSon;
        _parCode = false;
        _ = ChercherLaReunionAsync();
        var prets = Emplacements.Modeles.Prets;
        Modele.Visibility = prets ? Visibility.Collapsed : Visibility.Visible;
        Essayer.IsEnabled = Cartes.IsEnabled = prets && !_fenetre.Occupe;
        if (!prets && _telechargement is null)
            ModeleTexte.Text = $"Tiron a besoin de son modèle de parole : {Emplacements.Modeles.Manque / 1e6:0} Mo à télécharger une fois. Ensuite, il transcrit sans Internet.";
    }

    static void Remplir(ComboBox liste, Func<IReadOnlyList<Peripherique>> lire, string? choisi)
    {
        var tous = new List<Peripherique> { new("", "Celui de Windows, même s'il change") };
        try { tous.AddRange(lire()); } catch (System.Runtime.InteropServices.COMException e) { Emplacements.Noter(e); }
        // Un périphérique choisi puis débranché reste choisi : il sera repris dès son retour.
        if (choisi is not null && !tous.Exists(p => p.Id == choisi)) tous.Add(new(choisi, "Celui choisi la dernière fois (débranché)"));
        liste.ItemsSource = tous;
        liste.SelectedItem = tous.Find(p => p.Id == choisi) ?? tous[0];
    }

    void PeripheriqueChoisi(object s, SelectionChangedEventArgs e)
    {
        if (_parCode || ((ComboBox)s).SelectedItem is not Peripherique p) return;
        var id = p.Id.Length > 0 ? p.Id : null;
        if (ReferenceEquals(s, Micros)) Reglages.Actuels.Micro = id; else Reglages.Actuels.Sortie = id;
        Reglages.Actuels.Enregistrer();
    }

    void OptionChangee(object s, RoutedEventArgs e)
    {
        (Reglages.Actuels.SeulAuMicro, Reglages.Actuels.GarderLeSon) = (Seul.IsChecked == true, Garder.IsChecked == true);
        Reglages.Actuels.Enregistrer();
    }

    async void EnLigne(object s, RoutedEventArgs e) => await _fenetre.LancerAsync(Genre.EnLigne);
    async void SurPlace(object s, RoutedEventArgs e) => await _fenetre.LancerAsync(Genre.SurPlace);
    async void Ordinateur(object s, RoutedEventArgs e) => await _fenetre.LancerAsync(Genre.Ordinateur);

    void EssayerLeSon(object s, RoutedEventArgs e)
    {
        new FenetreEssai { Owner = _fenetre }.ShowDialog();
        // L'essai a pu changer d'appareil.
        Actualiser();
    }

    async void UnFichier(object s, RoutedEventArgs e)
    {
        var motifs = string.Join(";", Fichier.Extensions.Select(x => "*" + x));
        var d = new OpenFileDialog { Title = "Fichiers à transcrire", Multiselect = true, Filter = $"Audio et vidéo|{motifs}|Tous les fichiers|*.*" };
        if (d.ShowDialog(_fenetre) == true) await _fenetre.TranscrireAsync(d.FileNames);
    }

    internal async Task TranscrireAsync(string fichier)
    {
        if (Emplacements.Modeles.Prets) await _fenetre.TranscrireAsync([fichier]);
    }

    async void Telecharger(object s, RoutedEventArgs e)
    {
        if (_telechargement is not null) { _telechargement.Cancel(); return; }
        using var arret = _telechargement = new();
        ModeleBouton.Content = "Suspendre"; ModeleBarre.Visibility = Visibility.Visible;
        try
        {
            await Emplacements.Modeles.TelechargerAsync(new Progress<Avancement>(a =>
            {
                if (_telechargement is null) return;
                ModeleBarre.Value = (double)a.Recus / a.Total;
                ModeleTexte.Text = $"Téléchargement du modèle de parole : {a.Recus / 1e6:0} Mo sur {a.Total / 1e6:0}.";
            }), arret.Token);
            _telechargement = null;
        }
        catch (OperationCanceledException) when (arret.IsCancellationRequested) { _telechargement = null; }
        catch (Exception x) when (x is IOException or HttpRequestException or OperationCanceledException or InvalidDataException or UnauthorizedAccessException)
        {
            Emplacements.Noter(x);
            _telechargement = null;
            Actualiser();
            ModeleTexte.Text = $"Le téléchargement s'est arrêté : {x.Message} Ce qui est déjà arrivé est gardé.";
            ModeleBouton.Content = "Reprendre";
            return;
        }
        ModeleBouton.Content = "Reprendre"; ModeleBarre.Visibility = Visibility.Collapsed;
        Actualiser();
    }
}
