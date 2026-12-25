using System.IO;
using Tiron.Appli;
using Tiron.Audio;
using Tiron.Reunions;
using Xunit;

namespace Tiron.Tests;

public class EssaisDuSon
{
    static readonly Peripherique Notre = new("n", "Haut-parleurs"), Casque = new("c", "Casque"), Ecran = new("e", "Écran");

    static Peripherique? Regarder(Egarement x, double secondes, float notre, float casque, float ecran = 0)
    {
        Peripherique? r = null;
        for (var i = 0; i < secondes * Egarement.Cadence; i++) r = x.Regarder(notre, "n", [(Notre, notre), (Casque, casque), (Ecran, ecran)]);
        return r;
    }

    [Fact]
    public void Signale_l_appareil_qui_joue_quand_le_notre_se_tait()
    {
        var x = new Egarement();
        Assert.Null(Regarder(x, 7, 0, 0.2f));
        Assert.Equal(Casque, Regarder(x, 1, 0, 0.2f));
        Assert.False(x.DejaEntendu);
    }

    [Fact]
    public void Ne_dit_rien_tant_que_le_notre_donne_du_son()
    {
        var x = new Egarement();
        Assert.Null(Regarder(x, 60, 0.1f, 0.5f));
        Assert.True(x.DejaEntendu);
        // Un seul son de notre côté remet le compte à zéro.
        Assert.Null(Regarder(x, 7, 0, 0.5f));
        Assert.Null(Regarder(x, 0.25, 0.1f, 0.5f));
        Assert.Null(Regarder(x, 7, 0, 0.5f));
    }

    [Fact]
    public void Un_silence_partage_n_est_pas_une_alerte() => Assert.Null(Regarder(new(), 300, 0, 0));

    [Fact]
    public void Des_sons_isoles_ne_prouvent_rien()
    {
        var x = new Egarement();
        for (var minute = 0; minute < 20; minute++)
        {
            Assert.Null(Regarder(x, 1, 0, 0.5f));
            Assert.Null(Regarder(x, 59, 0, 0));
        }
    }

    [Fact]
    public void Prend_celui_qui_s_entend_le_plus_et_respecte_un_refus()
    {
        var x = new Egarement();
        Regarder(x, 4, 0, 0, 0.3f);
        Assert.Equal(Casque, Regarder(x, 10, 0, 0.3f));
        x.Ecarter("c");
        Assert.Equal(Ecran, Regarder(x, 0.25, 0, 0.3f));
        x.Ecarter("e");
        Assert.Null(Regarder(x, 20, 0, 0.3f, 0.3f));
    }

    [Fact]
    public void Repart_de_zero_apres_une_pause()
    {
        var x = new Egarement();
        Assert.NotNull(Regarder(x, 10, 0, 0.3f));
        x.Reprendre();
        Assert.Null(Regarder(x, 7, 0, 0.3f));
    }

    [Fact]
    public void Lire_les_niveaux_ne_plante_jamais()
    {
        // Les machines de GitHub n'ont aucun appareil audio.
        using var sorties = new Niveaux(true); using var micros = new Niveaux(false);
        Assert.All(sorties.Lire().Concat(micros.Lire()), n => Assert.InRange(n.Niveau, 0, 1));
    }

    [Fact]
    public void Le_diagnostic_masque_les_noms_et_les_chemins()
    {
        var t = Diagnostic.Masquer(@"Accès refusé : c:\users\hugo\AppData\x, par Hugo sur PC-DE-HUGO ; hugolien, Moi", @"C:\Users\Hugo", "Hugo", "PC-DE-HUGO", "Moi", "");
        Assert.Equal(@"Accès refusé : %USERPROFILE%\AppData\x, par (masqué) sur (masqué) ; hugolien, Moi", t);
    }

    [Theory]
    [InlineData(@"System.IO.IOException: Could not find file 'D:\Notes d'équipe\Secret.mp3'.", "System.IO.IOException: Could not find file (masqué).")]
    [InlineData(@"L'accès au chemin d'accès 'D:\Secret' est refusé.", "L'accès au chemin d'accès (masqué) est refusé.")]
    [InlineData(@"Illisible : D:\Point secret.wav", "Illisible : (masqué)")]
    [InlineData(@"Refusé par \\serveur\secret", "Refusé par (masqué)")]
    [InlineData("Hôte inconnu. (secret.exemple.fr:443) https://exemple.fr/secret.ics", "Hôte inconnu. (masqué) (masqué)")]
    [InlineData(@"   at Tiron.Appli.App.Main() in D:\a\Tiron\App.xaml.cs:line 40", @"   at Tiron.Appli.App.Main() in D:\a\Tiron\App.xaml.cs:line 40")]
    public void Le_diagnostic_masque_ce_que_citent_les_erreurs(string avant, string apres) => Assert.Equal(apres, Diagnostic.SansNoms(avant));

    [Fact]
    public void Le_diagnostic_ne_dit_rien_des_reunions()
    {
        var racine = Directory.CreateTempSubdirectory("tiron").FullName;
        try
        {
            var r = new Reunion
            {
                Titre = "Titresecret", Date = new(2026, 1, 5, 10, 0, 0), Duree = 60, Notes = "Notesecrete", Invites = ["Invitesecret"], Dossier = Path.Combine(racine, "Dossiersecret"),
                Locuteurs = [new() { Id = 1, Nom = "Nomsecret" }], Repliques = [new() { Debut = 0, Fin = 2, Locuteur = 1, Texte = "Textesecret", Voie = Voie.Ordinateur }]
            };
            r.Enregistrer();
            var t = Diagnostic.Dernieres(racine);
            Assert.Contains("1 passage(s) par la voie Ordinateur, 1 voix, son absent", t);
            Assert.DoesNotContain("secret", t, StringComparison.OrdinalIgnoreCase);
        }
        finally { Directory.Delete(racine, true); }
    }
}
