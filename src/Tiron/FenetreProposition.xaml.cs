using System.Windows;
using System.Windows.Threading;
using Tiron.Agenda;

namespace Tiron.Appli;

/// <summary>En bas à droite, sans prendre le clavier : « cette réunion commence, la transcrire ? ». S'efface d'elle-même au bout de cinq minutes.</summary>
public partial class FenetreProposition : Window
{
    readonly DispatcherTimer _fin = new() { Interval = TimeSpan.FromMinutes(5) };
    internal event Action<Genre>? Acceptee;
    /// <summary>Ne plus proposer pour ce logiciel.</summary>
    internal event Action? Ecartee;

    /// <param name="r">La réunion de l'agenda, si elle est connue.</param>
    /// <param name="appel">Le logiciel où un appel a commencé, si c'est lui qui a donné l'alerte.</param>
    internal FenetreProposition(RendezVous? r, Appel? appel)
    {
        InitializeComponent();
        var ou = appel is null ? "" : $"appel en cours dans {appel.Application}";
        Reunion.Text = r is { Titre.Length: > 0 } ? r.Titre : appel is null ? "Une réunion commence" : $"Un appel commence dans {appel.Application}";
        Detail.Text = r is null ? $"{DateTime.Now:HH'h'mm}" : string.Join(" · ", new[] { $"{r.Debut:HH'h'mm} à {r.Fin:HH'h'mm}", r.Invites.Count switch { 0 => "", 1 => "avec " + r.Invites[0], var n => $"{n} invités" }, ou }.Where(t => t.Length > 0));
        if (appel is not null)
        {
            BoutonEnLigne.Content = "La transcrire";
            BoutonSurPlace.Visibility = Visibility.Collapsed;
            BoutonJamais.Visibility = Visibility.Visible;
            JamaisTexte.Text = $"Ne plus le demander pour {appel.Application}";
        }
        SizeChanged += (_, _) => { var z = SystemParameters.WorkArea; (Left, Top) = (z.Right - ActualWidth - 12, z.Bottom - ActualHeight - 12); };
        _fin.Tick += (_, _) => Close();
        _fin.Start();
        Closed += (_, _) => _fin.Stop();
    }

    void EnLigne(object s, RoutedEventArgs e) { Close(); Acceptee?.Invoke(Genre.EnLigne); }
    void SurPlace(object s, RoutedEventArgs e) { Close(); Acceptee?.Invoke(Genre.SurPlace); }
    void Jamais(object s, RoutedEventArgs e) { Close(); Ecartee?.Invoke(); }
    void Non(object s, RoutedEventArgs e) => Close();
}
