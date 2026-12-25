using System.IO;
using System.IO.Compression;
using Tiron.Appli;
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

    static string Texte(Reunion r) => string.Join(" ", r.Repliques.Select(x => x.Texte));

    /// <summary>Un micro de téléphone donne des nombres de seize bits.</summary>
    static IEnumerable<float[]> CommeUnMicro() => Fichier.Lire(Extrait).Select(b => b.Select(x => MathF.Round(x * 32768) / 32768).ToArray());

    static async Task<Reunion> Entendre(Modeles m, string racine, bool plusTard)
    {
        using var e = Ecoute.DuMicro(m, new(null), racine, true, DateTime.Now, plusTard);
        foreach (var bloc in CommeUnMicro()) e.Recevoir(bloc);
        await e.DemarrerAsync();
        await e.TerminerAsync();
        return e.Reunion;
    }

    [Theory, InlineData(false), InlineData(true)]
    public async Task Ecrit_plus_tard_le_texte_est_le_meme(bool effacer)
    {
        var m = new Modeles(EssaisDeBoutEnBout.Dossier);
        if (!m.Prets) Assert.Skip("Modèles absents.");
        var direct = await Entendre(m, La("direct"), false);
        var r = await Entendre(m, La("plus-tard"), true);
        Assert.True(r.ResteAEcrire);
        Assert.Empty(r.Repliques);
        Assert.Equal("enregistrement.wav", r.Audio);
        // Rien du son ne s'est perdu, pas même un bit.
        Assert.Equal(CommeUnMicro().SelectMany(b => b), Fichier.Lire(r.CheminAudio!).SelectMany(b => b));
        Assert.Equal(direct.Duree, r.Duree, 0.1);
        using var e = Ecoute.DeNouveau(m, new(null), Reunion.Ouvrir(r.Dossier)!, effacer);
        var lu = new TaskCompletionSource(); e.FichierLu += lu.SetResult;
        await e.DemarrerAsync(); await lu.Task; await e.TerminerAsync();
        var ecrite = Reunion.Ouvrir(r.Dossier)!;
        Assert.Equal(Texte(direct), Texte(ecrite));
        Assert.False(ecrite.AEcrire);
        Assert.Equal(effacer ? null : "enregistrement.m4a", ecrite.Audio);
        Assert.False(File.Exists(Path.Combine(r.Dossier, "enregistrement.wav")));
    }

    [Fact]
    public async Task Le_PC_ecrit_le_son_que_le_telephone_lui_envoie()
    {
        if (!Emplacements.Modeles.Prets) Assert.Skip("Modèles absents.");
        var r = await Entendre(Emplacements.Modeles, La("telephone"), true);
        Paquet.Ecrire(r, La("envoi.tiron"));
        var recue = Paquet.Ouvrir(La("envoi.tiron"), La("pc"));
        Assert.True(recue.ResteAEcrire);
        using var e = new Enregistreur(Genre.Fichier, recue.CheminAudio);
        Assert.Equal(recue.Dossier, e.Reunion.Dossier);
        Assert.Equal(r.Titre, e.Reunion.Titre);
        var lu = new TaskCompletionSource(); e.FichierLu += lu.SetResult;
        await e.DemarrerAsync(); await lu.Task; await e.TerminerAsync();
        var ecrite = Reunion.Ouvrir(recue.Dossier)!;
        Assert.NotEmpty(ecrite.Repliques);
        Assert.False(ecrite.AEcrire);
        Assert.Equal("enregistrement.m4a", ecrite.Audio);
        Assert.Single(Directory.GetDirectories(La("pc")));
    }

    [Fact]
    public async Task Coupe_net_un_enregistrement_a_ecrire_se_retrouve()
    {
        using var e = Ecoute.DuMicro(new Modeles(La("rien")), new(null), La("coupe"), true, DateTime.Now, plusTard: true);
        await e.DemarrerAsync();
        for (var i = 0; i < 120; i++) e.Recevoir(new float[1600]);
        // Android arrête tout : rien n'est fermé.
        Directory.CreateDirectory(La("apres"));
        foreach (var f in Directory.GetFiles(e.Reunion.Dossier))
        {
            using var lu = new FileStream(f, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
            using var copie = File.Create(Path.Combine(La("apres"), Path.GetFileName(f)));
            lu.CopyTo(copie);
        }
        var r = Reunion.Ouvrir(La("apres"))!;
        Assert.True(r.EnCours);
        Ecoute.Clore(r);
        Assert.True(r.ResteAEcrire);
        Assert.False(r.EnCours);
        Assert.InRange(r.Duree, 7, 12.1);
        await e.AbandonnerAsync();
    }

    [Fact]
    public async Task Personne_ne_regarde_pas_d_apercu_mais_le_meme_texte()
    {
        var m = new Modeles(EssaisDeBoutEnBout.Dossier);
        if (!m.Prets) Assert.Skip("Modèles absents.");
        async Task<(int Apercus, string Texte)> Ecouter(bool regarde)
        {
            using var e = Ecoute.DuMicro(m, new(null), La(regarde ? "vu" : "cache"), true, DateTime.Now);
            var n = 0; e.Change += () => { if (e.Apercu.Length > 0) Interlocked.Increment(ref n); };
            e.Apercus = regarde;
            await e.DemarrerAsync();
            // Deux fois plus vite que la parole.
            foreach (var bloc in Fichier.Lire(Extrait).SelectMany(b => b.Chunk(1600))) { e.Recevoir(bloc); await Task.Delay(50); }
            await e.TerminerAsync();
            return (n, Texte(e.Reunion));
        }
        var (vu, cache) = (await Ecouter(true), await Ecouter(false));
        Assert.True(vu.Apercus > 0);
        Assert.Equal(0, cache.Apercus);
        Assert.Equal(vu.Texte, cache.Texte);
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
