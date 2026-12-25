using System.Windows;
using Microsoft.Win32;
using Tiron.Appli;
using Tiron.Reunions;
using Xunit;

namespace Tiron.Tests;

public class EssaisDesAppels
{
    static readonly DateTime H = new(2026, 1, 5, 10, 0, 0);
    static readonly Appel Teams = new("Teams", true), Discord = new("Discord", false);

    [Theory]
    [InlineData("MSTeams_8wekyb3d8bbwe", "Teams")]
    [InlineData("C:#Program Files#Zoom#bin#Zoom.exe", "Zoom")]
    [InlineData("C:#Users#x#AppData#Local#Discord#app-1.0.9#Discord.exe", "Discord")]
    [InlineData("C:#Program Files (x86)#Microsoft#Edge#Application#msedge.exe", "le navigateur")]
    [InlineData("C:#Outils#Tiron.exe", null)]
    [InlineData("C:#Outils#monzoom.exe", null)]
    [InlineData("Microsoft.WindowsSoundRecorder_8wekyb3d8bbwe", null)]
    public void Reconnait_le_logiciel(string cle, string? attendu) => Assert.Equal(attendu, Appels.Reconnaitre(cle)?.Application);

    [Fact]
    public void Lit_qui_se_sert_du_micro()
    {
        var nom = @"Software\Tiron.Essais\" + Guid.NewGuid().ToString("N");
        using var racine = Registry.CurrentUser.CreateSubKey(nom);
        try
        {
            var demarrage = DateTime.UtcNow.AddHours(-2);
            Noter("MSTeams_8wekyb3d8bbwe", -10, 0);
            Noter(@"NonPackaged\C:#a#Zoom.exe", -10, -5);        // Fini.
            Noter(@"NonPackaged\C:#a#Discord.exe", -10, 0);      // Fermé sans prévenir.
            Noter(@"NonPackaged\C:#a#chrome.exe", -10, 0);
            Noter(@"NonPackaged\C:#a#Slack.exe", -600, 0);       // D'avant le démarrage du PC.
            racine.CreateSubKey("5319275A.WhatsAppDesktop_cv1g1gvanyjgm").Dispose(); // Jamais servi.
            Assert.Equal(["Teams", "le navigateur"], Appels.Lire(racine, demarrage, p => p != "Discord.exe").Select(a => a.Application));

            void Noter(string cle, int debut, int fin)
            {
                using var c = racine.CreateSubKey(cle);
                c.SetValue("LastUsedTimeStart", DateTime.UtcNow.AddMinutes(debut).ToFileTimeUtc(), RegistryValueKind.QWord);
                c.SetValue("LastUsedTimeStop", fin == 0 ? 0L : DateTime.UtcNow.AddMinutes(fin).ToFileTimeUtc(), RegistryValueKind.QWord);
            }
        }
        finally { Registry.CurrentUser.DeleteSubKeyTree(nom); }
    }

    [Fact]
    public void Annonce_un_appel_une_seule_fois()
    {
        var d = new DebutDAppel();
        Assert.Null(d.Regarder([Teams], H, false));
        Assert.Null(d.Regarder([Teams], H.AddSeconds(5), false));
        Assert.Equal(Teams, d.Regarder([Teams], H.AddSeconds(10), false));
        Assert.Null(d.Regarder([Teams], H.AddSeconds(15), false));
        // Connexion perdue quinze secondes : le même appel.
        Assert.Null(d.Regarder([], H.AddSeconds(20), false));
        Assert.Null(d.Regarder([Teams], H.AddSeconds(30), false));
        Assert.Null(d.Regarder([Teams], H.AddSeconds(45), false));
        // Raccroché, puis un autre.
        Assert.Null(d.Regarder([], H.AddSeconds(70), false));
        Assert.Null(d.Regarder([Teams], H.AddSeconds(75), false));
        Assert.Equal(Teams, d.Regarder([Teams], H.AddSeconds(85), false));
    }

    [Fact]
    public void N_annonce_pas_un_appel_deja_transcrit()
    {
        var d = new DebutDAppel();
        for (var s = 0; s < 60; s += 5) Assert.Null(d.Regarder([Teams], H.AddSeconds(s), true));
        for (var s = 60; s < 120; s += 5) Assert.Null(d.Regarder([Teams], H.AddSeconds(s), false));
    }

    [Fact]
    public void Voit_la_fin_de_l_appel()
    {
        var f = new FinDAppel();
        Assert.Null(f.Regarder([], H, 999));                               // Aucun appel vu : rien à finir.
        Assert.Null(f.Regarder([Discord, Teams], H, 0));
        Assert.Null(f.Regarder([Discord], H.AddSeconds(15), 40));          // Peut-être une coupure.
        Assert.Null(f.Regarder([Discord], H.AddSeconds(25), 5));           // Les autres parlent encore.
        Assert.Equal(Teams, f.Regarder([Discord], H.AddSeconds(40), 40));  // Discord, resté ouvert, ne cache rien.
        f.Ecarter();
        Assert.Null(f.Regarder([], H.AddSeconds(60), 99));
        Assert.Null(f.Regarder([Teams], H.AddSeconds(70), 0));
        Assert.Equal(Teams, f.Regarder([], H.AddSeconds(100), 40));        // Un autre appel, fini à son tour.
    }

    [Fact]
    public void Le_silence_des_autres_ne_compte_pas_ma_voix()
    {
        var r = new Reunion { Repliques = [new() { Voie = Voie.Ordinateur, Fin = 10 }, new() { Voie = Voie.Micro, Fin = 50 }] };
        Assert.Equal(10, r.SilenceA(60));
        Assert.Equal(50, r.SilenceA(60, Voie.Ordinateur));
        Assert.Equal(60, new Reunion().SilenceA(60, Voie.Ordinateur));
    }

    [Theory]
    [InlineData(100, 100, true)]
    [InlineData(-1500, 100, true)]    // Sur le deuxième écran, à gauche.
    [InlineData(2500, 100, false)]    // Sur un écran débranché.
    [InlineData(100, -40, false)]     // Barre de titre hors d'atteinte.
    [InlineData(double.NaN, 0, false)]
    public void Remet_la_fenetre_a_sa_place(double x, double y, bool tient) => Assert.Equal(tient, Places.Tient([x, y, 800, 600, 0], new Rect(-1920, 0, 3840, 1080)));

    [Fact]
    public void Une_place_abimee_est_ignoree() => Assert.False(Places.Tient([1, 2], new Rect(0, 0, 1920, 1080)));

    [Fact]
    public void La_consigne_se_remplace()
    {
        var r = new Reunion { Titre = "Point" };
        Assert.StartsWith("Trois lignes, pas plus.\r\n\r\n", Exports.PourCompteRendu(r, "Trois lignes, pas plus.\n"));
        Assert.StartsWith("Voici la transcription", Exports.PourCompteRendu(r, "  "));
    }
}
