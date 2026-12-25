using System.Windows;
using System.Windows.Controls;
using Mneme.Agenda;
using Mneme.Reunions;

namespace Mneme.Appli;

/// <summary>Une ligne de la liste des réunions de l'agenda ; sans réunion, une ligne qui n'en choisit aucune.</summary>
sealed record Ligne(string Texte, RendezVous? Reunion);

/// <summary>Ce qui entoure la transcription : titre, lieu, invités, ordre du jour. Pris dans l'agenda, ou écrit à la main.</summary>
public partial class FenetreDetails : Window
{
    readonly Reunion _reunion;

    public FenetreDetails(Reunion reunion)
    {
        InitializeComponent();
        _reunion = reunion;
        lock (reunion) Montrer(reunion.Titre, reunion.Lieu, reunion.Invites, reunion.OrdreDuJour);
        DansLAgenda.Visibility = Agendas.Voulus ? Visibility.Visible : Visibility.Collapsed;
        if (Agendas.Voulus) Loaded += async (_, _) => await RemplirAsync();
    }

    void Montrer(string titre, string lieu, IEnumerable<string> invites, string ordre) =>
        (Titre.Text, Lieu.Text, Invites.Text, Ordre.Text) = (titre, lieu, string.Join("\r\n", invites), ordre.ReplaceLineEndings("\r\n"));

    async Task RemplirAsync()
    {
        Choix.ItemsSource = new[] { new Ligne("Lecture de l'agenda…", null) }; Choix.SelectedIndex = 0; Choix.IsEnabled = false;
        var l = await Agendas.LireAsync(_reunion.Date);
        var lignes = l.Reunions.Select(r => new Ligne(Agendas.Decrire(r), r)).ToList();
        lignes.Insert(0, new(lignes.Count > 0 ? "Choisir une réunion…" : "Aucune réunion trouvée", null));
        Choix.ItemsSource = lignes; Choix.SelectedIndex = 0; Choix.IsEnabled = lignes.Count > 1;
        Soucis.Text = string.Join(" ", l.Soucis);
        Soucis.Visibility = l.Soucis.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    void Choisie(object s, SelectionChangedEventArgs e)
    {
        if (Choix.SelectedItem is Ligne { Reunion: { } r }) Montrer(r.Titre.Length > 0 ? r.Titre : Titre.Text, r.Lieu, r.Invites, r.Description);
    }

    void Valider(object s, RoutedEventArgs e)
    {
        lock (_reunion)
        {
            if (Titre.Text.Trim() is { Length: > 0 } t) _reunion.Titre = t;
            _reunion.Lieu = Lieu.Text.Trim();
            _reunion.Invites = [.. Invites.Text.Split('\n').Select(x => x.Trim()).Where(x => x.Length > 0).Distinct()];
            _reunion.OrdreDuJour = Ordre.Text.ReplaceLineEndings("\n").Trim();
        }
        DialogResult = true;
    }
}
