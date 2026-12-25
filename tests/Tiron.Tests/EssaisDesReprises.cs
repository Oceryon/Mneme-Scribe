using System.IO;
using NAudio.Wave;
using Tiron.Audio;
using Tiron.Parole;
using Tiron.Reunions;
using Xunit;

namespace Tiron.Tests;

public class EssaisDesReprises
{
    static Replique R(double debut, double fin, int qui, string texte, Voie voie = Voie.Ordinateur) => new() { Debut = debut, Fin = fin, Locuteur = qui, Texte = texte, Voie = voie };

    static Reunion Une() => new()
    {
        Titre = "Point", Date = new(2026, 1, 5, 10, 0, 0), Duree = 60, Invites = ["Léa"], Notes = "Un", Moments = [12], Dossier = "x", Audio = "enregistrement.m4a",
        Locuteurs = [new() { Id = 0, Nom = "Moi" }, new() { Id = 1, Nom = "Léa" }, new() { Id = 2, Nom = "Personne 2" }],
        Repliques = [R(0, 10, 0, "Bonjour.", Voie.Micro), R(10, 20, 1, "On commence. Voilà le premier point."), R(20, 30, 2, "Merci.")]
    };

    [Fact]
    public void Reunit_deux_transcriptions()
    {
        var b = new Reunion
        {
            Titre = "Suite", Date = new(2026, 1, 5, 10, 5, 0), Duree = 30, Invites = ["léa", "Karim"], Notes = "Deux", Moments = [3],
            Locuteurs = [new() { Id = 0, Nom = "Moi" }, new() { Id = 1, Nom = "Personne 1" }, new() { Id = 2, Nom = "léa" }],
            Repliques = [R(1, 2, 1, "A."), R(2, 3, 2, "B."), R(3, 4, 0, "C.", Voie.Micro)]
        };
        var a = Une();
        var r = Assemblage.Reunir(a, b);
        Assert.Equal((90, "Point", null), (r.Duree, r.Titre, r.Audio));
        Assert.Equal([0, 10, 20, 61, 62, 63], r.Repliques.Select(x => x.Debut));
        // « Personne 1 » de la seconde n'est pas forcément quelqu'un de la première ; Léa et moi, si.
        Assert.Equal(["Moi", "Léa", "Personne 2", "Personne 1", "Léa", "Moi"], r.Repliques.Select(x => r.NomDe(x.Locuteur)));
        Assert.Equal(["Léa", "Karim"], r.Invites);
        Assert.Equal("Un\n\nDeux", r.Notes);
        Assert.Equal([12, 63], r.Moments);
        Assert.Equal(3, a.Repliques.Count);
        Assert.Equal(1, b.Repliques[0].Debut);
    }

    [Fact]
    public void Separe_au_milieu_d_une_replique()
    {
        var o = Une();
        var (avant, apres, t) = Assemblage.Separer(o, 1, 15)!.Value;
        Assert.Equal(["Bonjour.", "On commence."], avant.Repliques.Select(r => r.Texte));
        Assert.Equal(["Voilà le premier point.", "Merci."], apres.Repliques.Select(r => r.Texte));
        Assert.InRange(t, 12, 15);
        Assert.Equal((t, 60 - t), (avant.Duree, apres.Duree));
        Assert.Equal(0, apres.Repliques[0].Debut);
        Assert.Equal(20 - t, apres.Repliques[1].Debut, 2);
        Assert.Equal(["Moi", "Léa"], avant.Locuteurs.Select(l => l.Nom));
        Assert.Equal(["Léa", "Personne 2"], apres.Locuteurs.Select(l => l.Nom));
        Assert.Equal(("Point (suite)", "", 0), (apres.Titre, apres.Notes, apres.Invites.Count));
        Assert.Equal(o.Date.AddSeconds(t), apres.Date);
        Assert.Equal(("On commence. Voilà le premier point.", 60), (o.Repliques[1].Texte, o.Duree));
    }

    [Fact]
    public void Ne_separe_pas_au_premier_mot() => Assert.Null(Assemblage.Separer(Une(), 0, 2));

    [Fact]
    public void Separer_puis_reunir_redonne_le_meme_texte()
    {
        var (avant, apres, _) = Assemblage.Separer(Une(), 2, 0)!.Value;
        var r = Assemblage.Reunir(avant, apres);
        Assert.Equal(Une().Repliques.Select(x => (x.Debut, x.Fin, x.Texte)), r.Repliques.Select(x => (x.Debut, x.Fin, x.Texte)));
        Assert.Equal(60, r.Duree);
    }

    [Fact]
    public void Assemble_le_son_a_la_bonne_seconde()
    {
        var d = Directory.CreateTempSubdirectory("tiron-assemblage");
        try
        {
            // Un canal par voie, chacun à son niveau : 0,2 à gauche, 0,4 à droite ; puis un fichier à une seule voie, à 0,6.
            var (deux, une) = (Path.Combine(d.FullName, "a.wav"), Path.Combine(d.FullName, "b.wav"));
            using (var w = new WaveFileWriter(deux, new WaveFormat(16000, 16, 2))) for (var i = 0; i < 16000 * 4; i++) { w.WriteSample(0.2f); w.WriteSample(0.4f); }
            using (var w = new WaveFileWriter(une, new WaveFormat(16000, 16, 1))) for (var i = 0; i < 16000 * 3; i++) w.WriteSample(0.6f);
            // Le premier est plus court que sa durée annoncée ; du silence au milieu ; le dernier part de sa première seconde.
            var f = Fichier.Assembler([new(deux, 0, 5), new(null, 0, 2), new(une, 1, 1.5)], Path.Combine(d.FullName, "enregistrement.wav"), null, default);
            Assert.InRange(Fichier.Duree(f).TotalSeconds, 8.3, 8.8);
            var (g, dr) = (Fichier.Lire(f, 0).SelectMany(x => x).ToArray(), Fichier.Lire(f, 1).SelectMany(x => x).ToArray());
            // L'encodage AAC filtre le continu : on compare des niveaux absolus sur le WAV, si Windows l'a laissé tel quel, sinon la seule durée.
            if (Path.GetExtension(f) == ".wav") Assert.Equal(0.2f, g[16000], 2);
            Assert.Equal(g.Length, dr.Length);
        }
        finally { d.Delete(true); }
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Un_travail_annule_ou_rate_ne_laisse_rien(bool annule)
    {
        var racine = Directory.CreateTempSubdirectory("tiron-atelier").FullName;
        try
        {
            Reunion Ecrite(int minute)
            {
                var r = Une();
                r.Date = r.Date.AddMinutes(minute);
                r.Dossier = Reunion.NouveauDossier(racine, r.Date);
                r.Audio = "enregistrement.wav";
                if (minute > 0 && !annule) File.WriteAllText(Path.Combine(r.Dossier, r.Audio), "ceci n'est pas du son");
                else using (var w = new WaveFileWriter(Path.Combine(r.Dossier, r.Audio), new WaveFormat(16000, 16, 1))) for (var i = 0; i < 16000 * 60; i++) w.WriteSample(0.1f);
                r.Enregistrer();
                return r;
            }
            var (a, b) = (Ecrite(0), Ecrite(5));
            using var arret = new CancellationTokenSource();
            var avance = new Tout(() => { if (annule) arret.Cancel(); });
            Assert.ThrowsAny<Exception>(() => Appli.Atelier.Reunir(racine, a, b, avance, arret.Token));
            Assert.Equal([a.Dossier, b.Dossier], Directory.GetDirectories(racine).Order());
            Assert.All([a, b], r => Assert.Equal(3, Reunion.Ouvrir(r.Dossier)!.Repliques.Count));
        }
        finally { Directory.Delete(racine, true); }
    }

    sealed class Tout(Action faire) : IProgress<double> { public void Report(double x) => faire(); }

    [Fact]
    public void Chaque_voie_se_lit_a_part()
    {
        var f = Path.GetTempFileName() + ".wav";
        try
        {
            using (var w = new WaveFileWriter(f, new WaveFormat(16000, 16, 2))) for (var i = 0; i < 16000; i++) { w.WriteSample(0.2f); w.WriteSample(0.4f); }
            Assert.Equal(0.2f, Fichier.Lire(f, 0).First()[100], 2);
            Assert.Equal(0.4f, Fichier.Lire(f, 1).First()[100], 2);
            Assert.Equal(0.3f, Fichier.Lire(f).First()[100], 2);
            Assert.Equal(2, Fichier.Voies(f));
        }
        finally { File.Delete(f); }
    }

    [Fact]
    public void Decoupe_le_son_de_chaque_replique()
    {
        // Chaque échantillon porte son propre rang.
        var son = Enumerable.Range(0, 10).Select(b => Enumerable.Range(b * 8000, 8000).Select(i => (float)i).ToArray());
        Replique[] r = [R(1, 2, 1, "a"), R(1.5, 1.75, 1, "b"), R(4.9, 9, 1, "c"), R(20, 21, 1, "d")];
        var x = Rangement.Extraits(r, son).ToDictionary(e => e.Item1.Texte, e => e.Item2);
        Assert.Equal((16000, 16000f), (x["a"].Length, x["a"][0]));
        Assert.Equal((4000, 24000f), (x["b"].Length, x["b"][0]));
        Assert.Equal((1600, 78400f), (x["c"].Length, x["c"][0]));
        Assert.Empty(x["d"]);
    }

    /// <summary>Des voix tirées au hasard autour de quelques centres, avec des bribes qui ne ressemblent à personne.</summary>
    static List<(float[], double)> Voix(int personnes, int passages, float flou)
    {
        var h = new Random(3);
        float[] Hasard() => Regroupement.Normer([.. Enumerable.Range(0, 64).Select(_ => (float)(h.NextDouble() - 0.5))]);
        var centres = Enumerable.Range(0, personnes).Select(_ => Hasard()).ToArray();
        var tous = new List<(float[], double)>();
        for (var i = 0; i < passages; i++) { var b = Hasard(); tous.Add((Regroupement.Normer([.. centres[i % personnes].Select((v, k) => v + flou * b[k])]), 5)); }
        for (var i = 0; i < 3; i++) tous.Add((Hasard(), 2.2));
        return tous;
    }

    [Theory]
    [InlineData(2)]
    [InlineData(4)]
    [InlineData(7)]
    public void Retrouve_autant_de_voix_qu_on_lui_dit(int personnes)
    {
        // Assez floues pour que le seuil habituel en trouve trop.
        var tous = Voix(personnes, 70, 1.5f);
        var place = Regroupement.EnGroupes(tous, personnes);
        for (var i = 0; i < 70; i++) Assert.Equal(place[i % personnes], place[i]);
        Assert.Equal(personnes, place.Distinct().Count());
    }

    [Fact]
    public void Les_cas_limites_du_rangement()
    {
        Assert.Equal([0, 0], Regroupement.EnGroupes([(new float[] { 1, 0 }, 3), (new float[] { 0, 1 }, 3)], 1));
        Assert.Equal([0, 0], Regroupement.EnGroupes([(new float[] { 1, 0 }, 1), (new float[] { 0, 1 }, 1)], 2));
        // Deux voix seulement : en demander cinq n'en invente pas.
        Assert.InRange(Regroupement.EnGroupes(Voix(2, 40, 0.3f), 40).Distinct().Count(), 2, 40);
        Assert.Empty(Regroupement.EnGroupes([], 3));
    }

    [Fact]
    public async Task Le_rangement_rend_ses_erreurs_telles_quelles()
    {
        var m = await EssaisDeBoutEnBout.ModelesAsync();
        var d = Directory.CreateTempSubdirectory("tiron-rangement").FullName;
        try
        {
            var (abime, bon) = (Path.Combine(d, "abime.wav"), Path.Combine(d, "bon.wav"));
            File.WriteAllText(abime, "ceci n'est pas du son");
            using (var w = new WaveFileWriter(bon, new WaveFormat(16000, 16, 1))) for (var i = 0; i < 16000 * 40; i++) w.WriteSample((float)Math.Sin(i / 20.0) / 4);
            Replique[] r = [.. Enumerable.Range(0, 12).Select(i => R(i * 3, i * 3 + 2.5, 1, "a")), R(39.9, 40, 1, "bref"), R(90, 95, 1, "après la fin")];
            Assert.IsType<System.Runtime.InteropServices.COMException>(Record.Exception(() => Rangement.Chercher(m, r, abime, false, 2, null, default)), false);
            using var arret = new CancellationTokenSource();
            Assert.ThrowsAny<OperationCanceledException>(() => Rangement.Chercher(m, r, bon, false, 2, new Tout(arret.Cancel), arret.Token));
            Assert.Equal(r, Rangement.Chercher(m, r, bon, false, 2, null, default).Select(x => x.Replique));
        }
        finally { Directory.Delete(d, true); }
    }

    [Fact]
    public void Le_rangement_garde_les_noms_et_ce_qui_est_fige()
    {
        var r = Une();
        r.Repliques = [R(0, 10, 0, "a", Voie.Micro), R(10, 20, 1, "b"), R(20, 24, 1, "c"), R(30, 34, 1, "d"), R(40, 41, 2, "e")];
        r.Repliques[2].Fige = true;
        var p = r.Repliques;
        var geste = Retouche.Faire(r, "voix", () => Rangement.Appliquer(r, [(p[1], 0), (p[2], 1), (p[3], 1), (p[4], 0)]))!;
        // Le plus gros groupe garde Léa ; l'autre est quelqu'un de neuf ; « Personne 2 », sans phrase, disparaît.
        Assert.Equal(["Moi", "Léa", "Léa", "Personne 1", "Léa"], r.Repliques.Select(x => r.NomDe(x.Locuteur)));
        Assert.Equal(["Moi", "Léa", "Personne 1"], r.Locuteurs.Select(l => l.Nom));
        geste.Defaire();
        Assert.Equal(["Moi", "Léa", "Léa", "Léa", "Personne 2"], r.Repliques.Select(x => r.NomDe(x.Locuteur)));
        Assert.Equal(["Moi", "Léa", "Personne 2"], r.Locuteurs.Select(l => l.Nom));
    }
}
