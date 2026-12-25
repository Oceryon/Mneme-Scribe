using System.ComponentModel;
using System.Windows;

namespace Tiron.Appli;

/// <summary>Un travail de quelques secondes à quelques minutes, avec son avancement, qu'on peut arrêter.</summary>
public partial class FenetreTravail : Window
{
    readonly CancellationTokenSource _arret = new();
    bool _fini;

    FenetreTravail(string quoi) { InitializeComponent(); Quoi.Text = quoi; }

    /// <returns>Le résultat, ou rien si la personne a annulé. Une erreur du travail est relancée ici.</returns>
    internal static T? Faire<T>(Window parent, string quoi, Func<IProgress<double>, CancellationToken, T> travail) where T : class
    {
        var f = new FenetreTravail(quoi) { Owner = parent };
        T? resultat = null; Exception? erreur = null;
        f.Loaded += async (_, _) =>
        {
            var avance = new Progress<double>(x => f.Barre.Value = x);
            try { resultat = await Task.Run(() => travail(avance, f._arret.Token)); }
            catch (OperationCanceledException) when (f._arret.IsCancellationRequested) { }
            catch (Exception e) { erreur = e; }
            f._fini = true;
            f.Close();
        };
        f.ShowDialog();
        f._arret.Dispose();
        if (erreur is not null) System.Runtime.ExceptionServices.ExceptionDispatchInfo.Throw(erreur);
        return resultat;
    }

    void Arreter(object s, RoutedEventArgs e) => Close();

    protected override void OnClosing(CancelEventArgs e)
    {
        base.OnClosing(e);
        if (_fini) return;
        // La fenêtre attend que le travail se soit vraiment arrêté.
        e.Cancel = true;
        BoutonArret.IsEnabled = false;
        _arret.Cancel();
    }
}
