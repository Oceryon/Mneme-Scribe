using System.Windows;
using System.Windows.Threading;
using Velopack;

namespace Tiron.Appli;

static class Programme
{
    [STAThread]
    static void Main(string[] args)
    {
        // À faire avant tout le reste : l'installateur et les mises à jour relancent l'exécutable avec leurs propres arguments.
        VelopackApp.Build()
            .OnAfterInstallFastCallback(_ => Association.Poser()).OnAfterUpdateFastCallback(_ => Association.Poser())
            .OnBeforeUninstallFastCallback(_ => { Association.Retirer(); Emplacements.EffacerLesModeles(); Veille.AvecWindows = false; }).Run();
        using var unique = new Mutex(true, @"Local\Tiron" + Emplacements.Suffixe, out var premier);
        using var appel = new EventWaitHandle(false, EventResetMode.AutoReset, @"Local\Tiron.Montrer" + Emplacements.Suffixe);
        // Déjà ouverte : on la ramène devant, deux enregistrements en même temps n'ont pas de sens.
        var fichier = args.FirstOrDefault(System.IO.File.Exists);
        if (!premier) { if (fichier is not null) Association.Confier(System.IO.Path.GetFullPath(fichier)); appel.Set(); return; }
        Emplacements.ReprendreMneme();
        var app = new App(fichier, args.Contains(Veille.EnRetrait));
        app.InitializeComponent();
        var veille = ThreadPool.RegisterWaitForSingleObject(appel, (_, _) => app.Dispatcher.BeginInvoke(app.Montrer), null, Timeout.Infinite, false);
        app.Run();
        veille.Unregister(null);
    }
}

public partial class App : Application
{
    readonly string? _fichier;
    readonly bool _enRetrait;
    Veille? _veille;
    public App(string? fichier, bool enRetrait) => (_fichier, _enRetrait) = (fichier, enRetrait);

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        DispatcherUnhandledException += Imprevu;
        var r = Reglages.Actuels;
        ThemeMode = r.Theme switch { "clair" => ThemeMode.Light, "sombre" => ThemeMode.Dark, _ => ThemeMode.System };
        var f = new FenetrePrincipale(_fichier);
        MainWindow = f;
        // À la fermeture de Windows, rien ne doit rester près de l'horloge à retenir la session.
        SessionEnding += (_, _) => f.PourDeBon = true;
        Exit += (_, _) => RetirerLIcone();
        Veiller();
        if (!_enRetrait || _veille is null) f.Show();
    }

    /// <summary>Met en place ou retire l'icône près de l'horloge, selon les réglages.</summary>
    internal void Veiller()
    {
        var voulue = Reglages.Actuels.Proposer;
        if (voulue == _veille is not null) return;
        if (voulue) _veille = new((FenetrePrincipale)MainWindow);
        else RetirerLIcone();
    }

    internal void RetirerLIcone() { _veille?.Dispose(); _veille = null; }

    /// <summary>Vrai si la fenêtre peut se fermer sans que l'application s'arrête.</summary>
    internal bool Retirer()
    {
        if (_veille is null) return false;
        _veille.ExpliquerLeRetrait();
        return true;
    }

    public void Montrer()
    {
        if (MainWindow is not { } f) return;
        if (!f.IsVisible) { f.Show(); ((FenetrePrincipale)f).Revenir(); }
        if (f.WindowState == WindowState.Minimized) f.WindowState = WindowState.Normal;
        f.Activate();
        if (Association.Reprendre() is { } confie) _ = ((FenetrePrincipale)f).PrendreAsync(confie);
    }

    static void Imprevu(object s, DispatcherUnhandledExceptionEventArgs e)
    {
        Emplacements.Noter(e.Exception);
        MessageBox.Show($"Quelque chose s'est mal passé :\n\n{e.Exception.Message}\n\nLe détail est dans « {Emplacements.Journal} ». Ce qui est déjà transcrit est enregistré.", "Tiron", MessageBoxButton.OK, MessageBoxImage.Warning);
        e.Handled = true;
    }
}
