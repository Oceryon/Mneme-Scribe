using System.IO;
using System.Net.Http;
using System.Windows;
using System.Windows.Controls;
using Microsoft.Win32;
using Mneme.Audio;
using Mneme.Parole;

namespace Mneme.Appli;

public partial class Accueil : UserControl
{
    readonly FenetrePrincipale _fenetre;
    CancellationTokenSource? _telechargement;
    bool _parCode;

    public Accueil(FenetrePrincipale fenetre)
    {
        InitializeComponent();
        _fenetre = fenetre;
        Actualiser();
    }

    internal void Actualiser()
    {
        var r = Reglages.Actuels;
        _parCode = true;
        Remplir(Micros, Captation.Micros, r.Micro);
        Remplir(Sorties, Captation.Sorties, r.Sortie);
        Seul.IsChecked = r.SeulAuMicro; Garder.IsChecked = r.GarderLeSon;
        _parCode = false;
        var prets = Emplacements.Modeles.Prets;
        Modele.Visibility = prets ? Visibility.Collapsed : Visibility.Visible;
        Cartes.IsEnabled = prets && !_fenetre.Occupe;
        if (!prets && _telechargement is null)
            ModeleTexte.Text = $"Mnémé a besoin de son modèle de parole : {Emplacements.Modeles.Manque / 1e6:0} Mo à télécharger une fois. Ensuite, elle transcrit sans Internet.";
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

    async void UnFichier(object s, RoutedEventArgs e)
    {
        var motifs = string.Join(";", Fichier.Extensions.Select(x => "*" + x));
        var d = new OpenFileDialog { Title = "Fichier à transcrire", Filter = $"Audio et vidéo|{motifs}|Tous les fichiers|*.*" };
        if (d.ShowDialog(_fenetre) == true) await TranscrireAsync(d.FileName);
    }

    internal async Task TranscrireAsync(string fichier)
    {
        if (Emplacements.Modeles.Prets) await _fenetre.LancerAsync(Genre.Fichier, fichier);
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
