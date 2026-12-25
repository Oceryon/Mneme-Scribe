using System.Windows;
using System.Windows.Threading;
using Microsoft.Win32;
using Tiron.Agenda;
using Forms = System.Windows.Forms;

namespace Tiron.Appli;

/// <summary>
/// Près de l'horloge, quand la personne l'a demandé : regarde l'agenda, et propose de transcrire la réunion qui commence.
/// N'écoute rien et ne démarre rien d'elle-même.
/// </summary>
sealed class Veille : IDisposable
{
    readonly FenetrePrincipale _fenetre;
    readonly Forms.NotifyIcon _icone;
    readonly DispatcherTimer _horloge = new() { Interval = TimeSpan.FromSeconds(30) };
    readonly HashSet<(string, DateTime)> _proposees = [];
    FenetreProposition? _proposition;

    public Veille(FenetrePrincipale fenetre)
    {
        _fenetre = fenetre;
        using var image = Application.GetResourceStream(new Uri("pack://application:,,,/Ressources/tiron.ico")).Stream;
        var menu = new Forms.ContextMenuStrip();
        menu.Items.Add("Ouvrir Tiron", null, (_, _) => ((App)Application.Current).Montrer());
        menu.Items.Add("Quitter", null, (_, _) => _fenetre.Quitter());
        _icone = new() { Icon = new(image, Forms.SystemInformation.SmallIconSize), Text = "Tiron", ContextMenuStrip = menu, Visible = true };
        _icone.MouseClick += (_, e) => { if (e.Button == Forms.MouseButtons.Left) ((App)Application.Current).Montrer(); };
        _horloge.Tick += async (_, _) => await RegarderAsync();
        _horloge.Start();
        _ = RegarderAsync();
    }

    /// <summary>La première fois que la fenêtre se ferme sans que l'application s'arrête, on le dit.</summary>
    public void ExpliquerLeRetrait()
    {
        if (Reglages.Actuels.RetraitExplique) return;
        Reglages.Actuels.RetraitExplique = true;
        Reglages.Actuels.Enregistrer();
        _icone.ShowBalloonTip(8000, "Tiron reste près de l'horloge", "Il te proposera de transcrire tes prochaines réunions, et n'écoute rien d'ici là. Pour l'arrêter : clic droit sur son icône, Quitter.", Forms.ToolTipIcon.None);
    }

    async Task RegarderAsync()
    {
        if (_fenetre.Occupe || _proposition is not null || !Emplacements.Modeles.Prets) return;
        var lecture = await Agendas.LireAsync(DateTime.Today);
        // L'agenda a pris du temps à lire : la personne a pu lancer la transcription elle-même.
        if (_fenetre.Occupe || _proposition is not null || !_horloge.IsEnabled) return;
        if (RendezVous.AProposer(lecture.Reunions, DateTime.Now) is not { } r || !_proposees.Add((r.Titre, r.Debut))) return;
        _proposition = new(r);
        _proposition.Closed += (_, _) => _proposition = null;
        _proposition.Acceptee += async genre =>
        {
            ((App)Application.Current).Montrer();
            await _fenetre.LancerAsync(genre, reunion: r);
        };
        _proposition.Show();
    }

    public void Dispose()
    {
        _horloge.Stop();
        _proposition?.Close();
        _icone.Visible = false;
        _icone.Dispose();
    }

    // ---- Avec Windows ----

    const string Cle = @"Software\Microsoft\Windows\CurrentVersion\Run";
    public const string EnRetrait = "--en-retrait";
    static string Nom => "Tiron" + Emplacements.Suffixe;

    /// <summary>Tiron s'est appelé Mnémé Scribe : s'il s'ouvrait avec Windows, il continue sous son nouveau nom.</summary>
    public static void ReprendreMneme()
    {
        using var c = Registry.CurrentUser.OpenSubKey(Cle, true);
        if (c?.GetValue("Mnémé Scribe") is null) return;
        c.DeleteValue("Mnémé Scribe", false);
        AvecWindows = true;
    }

    public static bool AvecWindows
    {
        get { using var c = Registry.CurrentUser.OpenSubKey(Cle); return c?.GetValue(Nom) is not null; }
        set
        {
            using var c = Registry.CurrentUser.CreateSubKey(Cle);
            if (value) c.SetValue(Nom, $"\"{Environment.ProcessPath}\" {EnRetrait}"); else c.DeleteValue(Nom, false);
        }
    }
}
