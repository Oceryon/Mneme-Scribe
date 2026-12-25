using System.IO;
using System.IO.Compression;
using Tiron.Audio;
using Tiron.Parole;
using Tiron.Reunions;
using Xunit;

namespace Tiron.Tests;

/// <summary>Ce que le téléphone et le PC se partagent : les fichiers « .tiron », et l'écoute d'une seule voie.</summary>
public sealed class EssaisDuTelephone : IDisposable
{
    readonly string _la = Directory.CreateTempSubdirectory("tiron-tel-").FullName;
    public void Dispose() => Directory.Delete(_la, true);
    string La(string nom) => Path.Combine(_la, nom);
    static string Extrait => Path.Combine(AppContext.BaseDirectory, "extraits", "phrase1.flac");

    Reunion Une()
    {
        var r = new Reunion { Titre = "Fête", Date = new(2026, 12, 25, 18, 30, 0), Dossier = Reunion.NouveauDossier(La("avant"), new(2026, 12, 25, 18, 30, 0)), Notes = "Penser au gâteau", Audio = "original.flac" };
        File.Copy(Extrait, Path.Combine(r.Dossier, r.Audio));
        r.Locuteurs.Add(new() { Id = 1, Nom = "Camille" });
        r.Repliques.Add(new() { Locuteur = 1, Debut = 0, Fin = 2, Texte = "Bonsoir à tous.", Voie = Voie.Micro });
        r.Moments.Add(1);
        r.Enregistrer();
        return r;
    }

    [Theory, InlineData(true), InlineData(false)]
    public void Un_fichier_tiron_fait_l_aller_retour(bool avecSon)
    {
        var r = Une();
        Paquet.Ecrire(r, La("Fête.tiron"), avecSon);
        var la = Paquet.Ouvrir(La("Fête.tiron"), La("apres"));
        Assert.Equal((r.Titre, r.Date, r.Notes, "Camille", "Bonsoir à tous."), (la.Titre, la.Date, la.Notes, la.NomDe(1), la.Repliques[0].Texte));
        Assert.Equal(r.Moments, la.Moments);
        Assert.Equal(avecSon, la.CheminAudio is not null);
        if (avecSon) Assert.Equal(File.ReadAllBytes(Extrait), File.ReadAllBytes(la.CheminAudio!));
        // Relue du disque, elle est la même : elle a bien été rangée.
        Assert.Equal("Fête", Reunion.Ouvrir(la.Dossier)!.Titre);
    }

    [Fact]
    public void Un_fichier_tiron_ne_dit_pas_d_ou_vient_le_son()
    {
        var r = Une();
        r.Audio = Extrait;
        Paquet.Ecrire(r, La("a.tiron"));
        using var zip = ZipFile.OpenRead(La("a.tiron"));
        using var l = new StreamReader(zip.GetEntry(Reunion.NomFichier)!.Open());
        Assert.DoesNotContain("extraits", l.ReadToEnd());
    }

    [Theory]
    [InlineData("../../dehors.wav")]
    [InlineData("C:\\\\Windows\\\\win.ini")]
    [InlineData("original.flac/../x")]
    public void Un_fichier_recu_ne_designe_rien_hors_de_son_dossier(string audio)
    {
        using (var zip = ZipFile.Open(La("mal.tiron"), ZipArchiveMode.Create))
        {
            using (var e = new StreamWriter(zip.CreateEntry(Reunion.NomFichier).Open())) e.Write($$"""{ "Version": 1, "Titre": "x", "Date": "2026-01-05T10:00:00", "Audio": "{{audio}}", "Repliques": [], "Locuteurs": [] }""");
            using (var e = new StreamWriter(zip.CreateEntry("../../dehors.wav").Open())) e.Write("rien");
        }
        var r = Paquet.Ouvrir(La("mal.tiron"), La("apres"));
        Assert.Null(r.Audio);
        Assert.Equal([Path.Combine(r.Dossier, Reunion.NomFichier)], Directory.GetFiles(La("apres"), "*", SearchOption.AllDirectories));
        Assert.Empty(Directory.GetFiles(_la, "dehors*", SearchOption.AllDirectories));
    }

    [Fact]
    public void Un_autre_fichier_est_refuse_sans_rien_laisser()
    {
        File.WriteAllText(La("faux.tiron"), "bonjour");
        Assert.Throws<InvalidDataException>(() => Paquet.Ouvrir(La("faux.tiron"), La("apres")));
        ZipFile.Open(La("vide.tiron"), ZipArchiveMode.Create).Dispose();
        Assert.Throws<InvalidDataException>(() => Paquet.Ouvrir(La("vide.tiron"), La("apres")));
        Assert.False(Directory.Exists(La("apres")));
    }

    [Fact]
    public void Les_corrections_se_lisent_et_se_remplacent()
    {
        var liste = Corrections.Ajouter("jit si = Jitsi\n\nsans egal", "Jit Si", "Jitsi Meet");
        Assert.Equal([("Jit Si", "Jitsi Meet")], Corrections.Lire(liste));
    }

    [Fact]
    public async Task L_ecoute_ne_perd_rien_meme_terminee_avant_le_modele()
    {
        var m = new Modeles(EssaisDeBoutEnBout.Dossier);
        if (!m.Prets) Assert.Skip("Modèles absents.");
        using var e = Ecoute.DuMicro(m, new(null), La("direct"), true, DateTime.Now);
        foreach (var bloc in Fichier.Lire(Extrait)) e.Recevoir(bloc);
        _ = e.DemarrerAsync();
        await e.TerminerAsync();
        Assert.Contains("afrique du sud", string.Join(" ", e.Reunion.Repliques.Select(r => r.Texte)).ToLowerInvariant());
        Assert.False(e.Reunion.EnCours);
        Assert.Equal("enregistrement.m4a", Path.GetFileName(e.Reunion.CheminAudio));
    }

    [Fact]
    public async Task Une_pause_ne_compte_pas()
    {
        var m = new Modeles(EssaisDeBoutEnBout.Dossier);
        if (!m.Prets) Assert.Skip("Modèles absents.");
        using var e = Ecoute.DuMicro(m, new(null), La("pause"), false, DateTime.Now);
        e.Recevoir(new float[16000]);
        e.EnPause = true; e.Recevoir(new float[160000]); e.EnPause = false;
        e.Recevoir(new float[16000]);
        Assert.Equal(2, e.Position, 1);
        await e.DemarrerAsync();
        await e.TerminerAsync();
        Assert.Null(e.Reunion.CheminAudio);
    }

    [Fact]
    public async Task Une_reecriture_abandonnee_laisse_l_ancien_texte()
    {
        var m = new Modeles(EssaisDeBoutEnBout.Dossier);
        if (!m.Prets) Assert.Skip("Modèles absents.");
        var r = Une();
        using var e = Ecoute.DeNouveau(m, new(null), r);
        var lu = new TaskCompletionSource(); e.FichierLu += lu.SetResult;
        await e.DemarrerAsync(); await lu.Task;
        await e.AbandonnerAsync();
        Assert.Equal("Bonsoir à tous.", Reunion.Ouvrir(r.Dossier)!.Repliques.Single().Texte);
    }
}
