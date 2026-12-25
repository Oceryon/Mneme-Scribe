using System.Windows;
using System.Windows.Threading;
using Velopack;

namespace Mneme.Appli;

static class Programme
{
    [STAThread]
    static void Main(string[] args)
    {
        // À faire avant tout le reste : l'installateur et les mises à jour relancent l'exécutable avec leurs propres arguments.
        VelopackApp.Build().OnBeforeUninstallFastCallback(_ => Emplacements.EffacerLesModeles()).Run();
        using var unique = new Mutex(true, @"Local\MnemeScribe" + Emplacements.Suffixe, out var premier);
        using var appel = new EventWaitHandle(false, EventResetMode.AutoReset, @"Local\MnemeScribe.Montrer" + Emplacements.Suffixe);
        // Déjà ouverte : on la ramène devant, deux enregistrements en même temps n'ont pas de sens.
        if (!premier) { appel.Set(); return; }
        var app = new App(args.FirstOrDefault(System.IO.File.Exists));
        app.InitializeComponent();
        var veille = ThreadPool.RegisterWaitForSingleObject(appel, (_, _) => app.Dispatcher.BeginInvoke(app.Montrer), null, Timeout.Infinite, false);
        app.Run();
        veille.Unregister(null);
    }
}

public partial class App : Application
{
    readonly string? _fichier;
    public App(string? fichier) => _fichier = fichier;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        DispatcherUnhandledException += Imprevu;
        var r = Reglages.Actuels;
        ThemeMode = r.Theme switch { "clair" => ThemeMode.Light, "sombre" => ThemeMode.Dark, _ => ThemeMode.System };
        var f = new FenetrePrincipale(_fichier);
        MainWindow = f;
        f.Show();
    }

    public void Montrer()
    {
        if (MainWindow is not { } f) return;
        if (f.WindowState == WindowState.Minimized) f.WindowState = WindowState.Normal;
        f.Activate();
    }

    static void Imprevu(object s, DispatcherUnhandledExceptionEventArgs e)
    {
        Emplacements.Noter(e.Exception);
        MessageBox.Show($"Quelque chose s'est mal passé :\n\n{e.Exception.Message}\n\nLe détail est dans « {Emplacements.Journal} ». Ce qui est déjà transcrit est enregistré.", "Mnémé Scribe", MessageBoxButton.OK, MessageBoxImage.Warning);
        e.Handled = true;
    }
}
