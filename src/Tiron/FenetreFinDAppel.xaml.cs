using System.ComponentModel;
using System.Windows;
using System.Windows.Threading;

namespace Tiron.Appli;

/// <summary>En bas à droite, sans prendre le clavier : l'appel est fini, la transcription aussi ? Sans réponse, elle se termine d'elle-même.</summary>
public partial class FenetreFinDAppel : Window
{
    readonly DispatcherTimer _seconde = new() { Interval = TimeSpan.FromSeconds(1) };
    int _reste;
    bool _parCode;
    internal event Action? Terminer, Continuer;

    /// <param name="secondes">Avant de terminer sans réponse ; 0 pour attendre la réponse.</param>
    internal FenetreFinDAppel(string application, int secondes)
    {
        InitializeComponent();
        _reste = secondes;
        Constat.Text = application == "le navigateur" ? "Le navigateur n'utilise plus le micro" : $"L'appel {application} semble fini";
        Dire();
        SizeChanged += (_, _) => { var z = SystemParameters.WorkArea; (Left, Top) = (z.Right - ActualWidth - 12, z.Bottom - ActualHeight - 12); };
        _seconde.Tick += (_, _) => { _reste--; if (_reste > 0) Dire(); else { Ranger(); Terminer?.Invoke(); } };
        if (secondes > 0) _seconde.Start();
    }

    void Dire() => Suite.Text = _reste > 0 ? $"Tiron écoute encore ton micro. Il termine la transcription dans {_reste} seconde{(_reste > 1 ? "s" : "")}." : "Tiron écoute encore ton micro. Terminer la transcription ?";

    /// <summary>Ferme sans rien répondre : l'appel a repris, ou la transcription est déjà finie.</summary>
    internal void Ranger() { _parCode = true; Close(); }

    void Oui(object s, RoutedEventArgs e) { Ranger(); Terminer?.Invoke(); }
    void Non(object s, RoutedEventArgs e) => Close();

    protected override void OnClosing(CancelEventArgs e)
    {
        base.OnClosing(e);
        _seconde.Stop();
        // Fermer par la croix, c'est vouloir continuer.
        if (!_parCode) Continuer?.Invoke();
    }
}
