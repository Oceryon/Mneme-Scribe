using Tiron.Agenda;
using Tiron.Parole;
using Tiron.Reunions;
using Xunit;

namespace Tiron.Tests;

public class EssaisDuSuivi
{
    static Reunion Exemple() => new()
    {
        Titre = "Point", Duree = 100, Locuteurs = [new() { Id = 1, Nom = "Léa" }, new() { Id = 2, Nom = "Karim" }],
        Repliques = [new() { Debut = 0, Fin = 10, Locuteur = 1, Texte = "Un." }, new() { Debut = 12, Fin = 42, Locuteur = 2, Texte = "Deux." }, new() { Debut = 50, Fin = 60, Locuteur = 1, Texte = "Trois." }]
    };

    [Theory]
    [InlineData("On passe par jit si demain.", "On passe par Jitsi demain.", "jit si", "Jitsi")]
    [InlineData("Le dossier erp avance.", "Le dossier ERP avance.", "erp", "ERP")]
    [InlineData("Voyez avec Monsieur Vibert, merci.", "Voyez avec Monsieur Wibaire, merci.", "Vibert", "Wibaire")]
    [InlineData("Jit si est ouvert.", "Jitsi est ouvert.", "Jit si", "Jitsi")]
    [InlineData("La base db deux tourne.", "La base DB2 tourne.", "db deux", "DB2")]
    public void Apprend_un_nom_d_une_correction(string avant, string apres, string entendu, string ecrit) => Assert.Equal((entendu, ecrit), Corrections.Deduire(avant, apres));

    [Theory]
    // Un accord, un mot courant, une majuscule de début de phrase : vrais ici, faux ailleurs.
    [InlineData("Il a fait les courses.", "Ils a fait les courses.")]
    [InlineData("Je suis allé voir.", "Je suis allée voir.")]
    [InlineData("oui c'est bon.", "Oui c'est bon.")]
    [InlineData("C'est tout. mais bon.", "C'est tout. Mais bon.")]
    // Une phrase réécrite, un ajout, une suppression, une ponctuation.
    [InlineData("Un deux trois quatre cinq.", "Alpha Beta Gamma Delta.")]
    [InlineData("On part demain.", "On part demain avec Léa.")]
    [InlineData("On part demain avec Léa.", "On part demain.")]
    [InlineData("On part demain", "On part demain.")]
    [InlineData("Le mot est a = b ici.", "Le mot est A=B ici.")]
    [InlineData("Pareil.", "Pareil.")]
    [InlineData("", "Léa")]
    public void N_apprend_rien_d_une_correction_qui_ne_vaut_qu_ici(string avant, string apres) => Assert.Null(Corrections.Deduire(avant, apres));

    [Fact]
    public void Rattache_un_moment_marque_a_ce_qui_se_disait()
    {
        var r = Exemple();
        Assert.Empty(r.Marques([0, 12, 50]));
        r.Moments = [30, 41, 50];
        Assert.Equal([1, 2], r.Marques([0, 12, 50]).Order());
        Assert.Empty(r.Marques([]));
        Assert.Contains("★ [00:12] Karim", Exports.Texte(r));
        Assert.DoesNotContain("★ [00:00]", Exports.Texte(r));
        Assert.Contains("★ **Karim**", Exports.Markdown(r));
    }

    [Fact]
    public void Compte_le_temps_de_parole()
    {
        var t = Exemple().TempsDeParole();
        Assert.Equal([("Karim", 30.0, 0.6), ("Léa", 20.0, 0.4)], t);
        Assert.Empty(new Reunion().TempsDeParole());
    }

    [Fact]
    public void Mesure_le_silence() => Assert.Equal((40, 15), (Exemple().SilenceA(100), new Reunion().SilenceA(15)));

    [Fact]
    public void Le_texte_pour_un_compte_rendu_commence_par_la_consigne()
    {
        var t = Exports.PourCompteRendu(Exemple());
        Assert.StartsWith("Voici la transcription automatique", t);
        Assert.EndsWith(Exports.Texte(Exemple()), t);
        Assert.DoesNotContain("\n\n\n", t.ReplaceLineEndings("\n"));
    }

    [Fact]
    public void Ne_propose_que_ce_qui_ressemble_a_une_reunion_et_qui_commence()
    {
        var h = new DateTime(2026, 12, 14, 14, 0, 0);
        var reunion = new RendezVous("Point", h, h.AddHours(1), ["Léa"], "", "");
        Assert.Equal(reunion, RendezVous.AProposer([reunion], h));
        Assert.Equal(reunion, RendezVous.AProposer([reunion], h.AddSeconds(-30)));
        Assert.Null(RendezVous.AProposer([reunion], h.AddMinutes(-5)));
        Assert.Null(RendezVous.AProposer([reunion], h.AddMinutes(15)));
        Assert.Null(RendezVous.AProposer([reunion with { Invites = [] }], h));
        Assert.NotNull(RendezVous.AProposer([reunion with { Invites = [], Lieu = "Teams" }], h));
        Assert.Null(RendezVous.AProposer([reunion with { Ecarte = true }], h));
    }

    [Fact]
    public void Les_notes_accompagnent_les_exports()
    {
        var r = Exemple();
        Assert.DoesNotContain("Notes :", Exports.Texte(r));
        r.Notes = " Rappeler Léa\nBudget à revoir\n ";
        Assert.Contains("Notes : \r\nRappeler Léa\r\nBudget à revoir\r\n", Exports.Texte(r));
        Assert.Contains("**Notes**", Exports.Markdown(r));
    }

    [Fact]
    public void Corrige_une_ancienne_transcription_et_sait_revenir_en_arriere()
    {
        var r = Exemple();
        r.Repliques[1].Texte = "On passe par jit si demain.";
        var changes = r.Corriger(new([("jit si", "Jitsi")]));
        var (passage, avant) = Assert.Single(changes);
        Assert.Equal("On passe par Jitsi demain.", passage.Texte);
        Assert.Equal("On passe par jit si demain.", avant);
        Assert.Empty(r.Corriger(new([("jit si", "Jitsi")])));
    }
}
