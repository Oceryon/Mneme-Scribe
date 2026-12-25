using System.Windows;
using System.Windows.Threading;
using Mneme.Agenda;

namespace Mneme.Appli;

/// <summary>En bas à droite, sans prendre le clavier : « cette réunion commence, la transcrire ? ». S'efface d'elle-même au bout de cinq minutes.</summary>
public partial class FenetreProposition : Window
{
    readonly DispatcherTimer _fin = new() { Interval = TimeSpan.FromMinutes(5) };
    internal event Action<Genre>? Acceptee;

    public FenetreProposition(RendezVous r)
    {
        InitializeComponent();
        Reunion.Text = r.Titre.Length > 0 ? r.Titre : "Une réunion commence";
        Detail.Text = string.Join(" · ", new[] { $"{r.Debut:HH'h'mm} à {r.Fin:HH'h'mm}", r.Invites.Count switch { 0 => "", 1 => "avec " + r.Invites[0], var n => $"{n} invités" } }.Where(t => t.Length > 0));
        SizeChanged += (_, _) => { var z = SystemParameters.WorkArea; (Left, Top) = (z.Right - ActualWidth - 12, z.Bottom - ActualHeight - 12); };
        _fin.Tick += (_, _) => Close();
        _fin.Start();
        Closed += (_, _) => _fin.Stop();
    }

    void EnLigne(object s, RoutedEventArgs e) { Close(); Acceptee?.Invoke(Genre.EnLigne); }
    void SurPlace(object s, RoutedEventArgs e) { Close(); Acceptee?.Invoke(Genre.SurPlace); }
    void Non(object s, RoutedEventArgs e) => Close();
}
