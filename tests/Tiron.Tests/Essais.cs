using System.IO;
using System.IO.Compression;
using System.Net;
using System.Net.Http;
using System.Security.Cryptography;
using System.Xml.Linq;
using Tiron.Appli;
using Tiron.Parole;
using Tiron.Reunions;
using Xunit;

namespace Tiron.Tests;

public class EssaisDuTexte
{
    [Theory]
    [InlineData("Bonjour.  Ça va ?", "Bonjour. Ça va\u00A0?")]
    [InlineData("Vraiment?", "Vraiment\u00A0?")]
    [InlineData("Il est 14:30, d'accord.", "Il est 14:30, d'accord.")]
    [InlineData("Да, конечно.", "")]
    [InlineData("...", "")]
    [InlineData("Le café de Łódź à Hà Nội", "Le café de Łódź à Hà Nội")]
    public void Soigne(string brut, string net) => Assert.Equal(net, Reconnaissance.Soigner(brut));

    [Fact]
    public void Coupe_en_phrases_sans_se_laisser_prendre_aux_abreviations()
    {
        string[] jetons = [" M.", " Martin", " paie", " 3", ".", "5", " euros", ".", " Et", " toi", "?"];
        float[] temps = [0, .2f, .5f, 1, 1.1f, 1.2f, 1.4f, 2, 2.5f, 2.8f, 3];
        var p = Reconnaissance.EnPhrases(jetons, temps, "", 3.5);
        Assert.Equal(["M. Martin paie 3.5 euros.", "Et toi\u00A0?"], p.Select(x => x.Texte));
        Assert.Equal((0, 2.5), (p[0].Debut, p[0].Fin));
        Assert.Equal((2.5, 3.5), (p[1].Debut, p[1].Fin));
    }

    [Fact]
    public void Corrige_les_mots_entiers_et_les_plus_longs_d_abord()
    {
        var c = new Corrections([("pont", "Pont"), ("ponts suspendus", "Ponts Suspendus"), ("prix", "$1")]);
        Assert.Equal("Les Ponts Suspendus, un Pont, le pontier, le $1", c.Appliquer("Les ponts-suspendus, un PONT, le pontier, le prix"));
    }

    [Theory]
    [InlineData("on se retrouve donc mardi prochain à dix heures", true)]
    [InlineData("se retrouve donc mardi prochain dix heures", true)]
    [InlineData("moi je ne serai pas là mardi, désolé", false)]
    [InlineData("oui d'accord", false)]
    public void Reconnait_l_echo_des_haut_parleurs(string micro, bool echo) =>
        Assert.Equal(echo, Echos.Ressemble(micro, "Bon, on se retrouve donc mardi prochain à dix heures, d'accord ? Oui."));

    [Theory]
    [InlineData("aux politiciens.", "et qui vont", "aux politiciens")]
    [InlineData("Je crois...", "et qui vont", "Je crois...")]
    [InlineData("C'est fini.", "Et après", "C'est fini.")]
    public void Raccorde_une_phrase_coupee_par_une_respiration(string avant, string suite, string attendu)
    {
        var a = new Replique { Texte = avant, Fin = 5 };
        Session.Raccorder(a, new() { Texte = suite, Debut = 5.5 });
        Assert.Equal(attendu, a.Texte);
    }

    [Fact]
    public void Aplatit_a_longueur_egale()
    {
        const string t = "Élection\u00A0: l’œuvre 😀 Çà";
        Assert.Equal(t.Length, Recherches.Aplatir(t).Length);
        Assert.StartsWith("election : l'", Recherches.Aplatir(t));
        Assert.EndsWith("ca", Recherches.Aplatir(t));
    }
}

public class EssaisDesVoix
{
    static float[] Voix(int qui, Random h, double bruit)
    {
        var v = Enumerable.Range(0, 64).Select(i => (float)((i % 4 == qui ? 1 : 0) + bruit * (h.NextDouble() - 0.5))).ToArray();
        return Regroupement.Normer(v);
    }

    [Fact]
    public void Retrouve_les_personnes_et_garde_leur_numero()
    {
        var h = new Random(1); var r = new Regroupement();
        int[] ordre = [0, 1, 0, 2, 1, 1, 0, 2, 2, 0];
        var direct = ordre.Select(q => r.Ajouter(Voix(q, h, 0.8), 3)).ToArray();
        Assert.Equal(ordre, direct);
        Assert.Equal(ordre, r.Reprendre());
    }

    [Fact]
    public void Un_mot_isole_n_ouvre_pas_une_nouvelle_voix()
    {
        var h = new Random(2); var r = new Regroupement();
        r.Ajouter(Voix(0, h, 0.1), 4);
        Assert.Equal(0, r.Ajouter(Voix(3, h, 0.1), 0.6));
        Assert.Equal(1, r.Nombre);
        Assert.Equal([0, 0], r.Reprendre());
    }

    [Fact]
    public void Rien_que_des_mots_brefs_ne_fait_pas_planter()
    {
        var h = new Random(3); var r = new Regroupement();
        r.Ajouter(Voix(0, h, 0.1), 0.5); r.Ajouter(Voix(1, h, 0.1), 0.5);
        Assert.Equal([0, 0], r.Reprendre());
        Assert.Empty(new Regroupement().Reprendre());
    }

    [Fact]
    public void Une_reunion_d_une_journee_se_range_en_quelques_secondes()
    {
        var h = new Random(4); var r = new Regroupement();
        for (var i = 0; i < 1500; i++) r.Ajouter(Voix(i % 4, h, 1.5), 3);
        var t = System.Diagnostics.Stopwatch.StartNew();
        Assert.Equal(4, r.Reprendre().Distinct().Count());
        Assert.True(t.Elapsed < TimeSpan.FromSeconds(20), $"{t.Elapsed}");
    }
}

public sealed class EssaisDesReunions : IDisposable
{
    readonly string _dossier = Directory.CreateTempSubdirectory("tiron").FullName;
    public void Dispose() => Directory.Delete(_dossier, true);

    Reunion Exemple() => new()
    {
        Titre = "Point <hebdo> & budget", Date = new(2026, 1, 5, 14, 30, 0), Duree = 3725, Dossier = _dossier,
        Locuteurs = [new() { Id = 0, Nom = "Moi" }, new() { Id = 1, Nom = "Léa" }],
        Repliques =
        [
            new() { Debut = 0, Fin = 3, Locuteur = 1, Texte = "Bonjour à tous." }, new() { Debut = 4, Fin = 6, Locuteur = 1, Texte = "On commence ?" },
            new() { Debut = 7, Fin = 27, Locuteur = 0, Texte = string.Join(" ", Enumerable.Repeat("allons-y", 30)) }, new() { Debut = 3700, Fin = 3701, Locuteur = 1, Texte = "Fin." }
        ]
    };

    [Fact]
    public void S_enregistre_et_se_relit()
    {
        var r = Exemple(); r.Enregistrer();
        var relue = Reunion.Ouvrir(_dossier)!;
        Assert.Equal(r.Titre, relue.Titre);
        Assert.Equal(r.Repliques.Select(x => (x.Debut, x.Locuteur, x.Texte)), relue.Repliques.Select(x => (x.Debut, x.Locuteur, x.Texte)));
        Assert.Contains("Léa", File.ReadAllText(Path.Combine(_dossier, Reunion.NomFichier)));
    }

    [Fact]
    public void Un_fichier_abime_ne_fait_pas_planter()
    {
        File.WriteAllText(Path.Combine(_dossier, Reunion.NomFichier), "{ \"Titre\": ");
        Assert.Null(Reunion.Ouvrir(_dossier));
        Assert.Null(Reunion.Ouvrir(Path.Combine(_dossier, "absent")));
    }

    [Fact]
    public void Deux_reunions_dans_la_meme_minute_ont_chacune_leur_dossier()
    {
        var d = new DateTime(2026, 1, 5, 9, 5, 0);
        Assert.Equal(["2026-01-05 09h05", "2026-01-05 09h05 (2)"], new[] { Reunion.NouveauDossier(_dossier, d), Reunion.NouveauDossier(_dossier, d) }.Select(Path.GetFileName));
    }

    [Fact]
    public void Reunit_ce_qu_une_personne_dit_a_la_suite()
    {
        Assert.Equal(["Bonjour à tous. On commence ?", Exemple().Repliques[2].Texte, "Fin."], Exemple().Tours().Select(t => t.Texte));
        Assert.Equal([2, 1, 1], Tour.Decouper(Exemple().Repliques).Select(t => t.Count));
    }

    [Fact]
    public void Exporte_en_texte_et_en_sous_titres()
    {
        var r = Exemple();
        Assert.Contains("[1:01:40] Léa : Fin.", Exports.Texte(r));
        Assert.Contains("# Point \\<hebdo> & budget", Exports.Markdown(r));
        var srt = Exports.Srt(r);
        Assert.StartsWith("1\r\n00:00:00,000 --> 00:00:03,000\r\nBonjour à tous.\r\n\r\n", srt);
        Assert.Contains("01:01:40,000 --> 01:01:41,000", srt);
        Assert.All(srt.Split("\r\n"), l => Assert.True(l.Length <= 60, l));
        Assert.StartsWith("WEBVTT\n\n00:00:00.000 --> ", Exports.Vtt(r));
    }

    [Fact]
    public void Exporte_un_document_Word_valide()
    {
        var r = Exemple(); r.Repliques[0].Texte = "Un \u0001 contrôle, un 😀 et un < b.";
        var f = Path.Combine(_dossier, "x.docx");
        Exports.Ecrire(r, f);
        using var zip = ZipFile.OpenRead(f);
        foreach (var e in zip.Entries) using (var s = e.Open()) XDocument.Load(s);
        using var d = zip.GetEntry("word/document.xml")!.Open();
        Assert.Contains("Un  contrôle, un 😀 et un < b.", XDocument.Load(d).Root!.Value);
    }
}

public sealed class EssaisDuTelechargement : IDisposable
{
    readonly string _dossier = Directory.CreateTempSubdirectory("tiron").FullName;
    static readonly byte[] Contenu = [.. Enumerable.Range(0, 500_000).Select(i => (byte)(i * 7))];
    public void Dispose() => Directory.Delete(_dossier, true);

    sealed class Serveur(byte[] contenu) : HttpMessageHandler
    {
        public readonly List<long?> Debuts = [];
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage r, CancellationToken a)
        {
            var de = r.Headers.Range?.Ranges.First().From;
            Debuts.Add(de);
            return Task.FromResult(new HttpResponseMessage(de is null ? HttpStatusCode.OK : HttpStatusCode.PartialContent) { Content = new ByteArrayContent(contenu[(int)(de ?? 0)..]) });
        }
    }

    static FichierModele Attendu => new("m.onnx", Contenu.Length, Convert.ToHexStringLower(SHA256.HashData(Contenu)));

    [Fact]
    public async Task Reprend_ou_il_s_etait_arrete()
    {
        await File.WriteAllBytesAsync(Path.Combine(_dossier, "m.onnx.partiel"), Contenu[..123_456]);
        var m = new Modeles(_dossier, [Attendu]); var s = new Serveur(Contenu);
        Assert.False(m.Prets); Assert.Equal(Contenu.Length - 123_456, m.Manque);
        await m.TelechargerAsync(null, default, s);
        Assert.True(m.Prets); Assert.Equal([123_456], s.Debuts);
        Assert.Equal(Contenu, await File.ReadAllBytesAsync(Path.Combine(_dossier, "m.onnx")));
    }

    [Fact]
    public async Task Refuse_et_efface_un_fichier_qui_n_est_pas_le_bon()
    {
        var faux = (byte[])Contenu.Clone(); faux[1000] ^= 1;
        var m = new Modeles(_dossier, [Attendu]);
        await Assert.ThrowsAsync<InvalidDataException>(() => m.TelechargerAsync(null, default, new Serveur(faux)));
        Assert.False(m.Prets); Assert.Empty(Directory.GetFiles(_dossier));
    }
}

/// <summary>
/// La chaîne entière sur deux phrases du corpus FLEURS (CC BY 4.0). Demande les modèles : ceux de TIRON_MODELES,
/// ou à défaut ceux que l'application a déjà téléchargés. Chez GitHub, ils sont téléchargés par le code de l'application.
/// </summary>
public class EssaisDeBoutEnBout
{
    internal static readonly string Dossier = Environment.GetEnvironmentVariable("TIRON_MODELES") ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Oceryon", "Tiron", "modeles");

    internal static async Task<Modeles> ModelesAsync()
    {
        var m = new Modeles(Dossier);
        if (!m.Prets && Environment.GetEnvironmentVariable("GITHUB_ACTIONS") == "true") await m.TelechargerAsync(null, default);
        Assert.SkipUnless(m.Prets, "Modèles absents.");
        return m;
    }

    static string Extrait(int n) => Path.Combine(AppContext.BaseDirectory, "extraits", $"phrase{n}.flac");

    [Fact]
    public async Task Transcrit_deux_personnes()
    {
        var m = await ModelesAsync();
        using var s = new Session(m, new Reunion(), [Voie.Fichier], new Reglage(null));
        foreach (var n in new[] { 1, 2, 1 })
        {
            foreach (var bloc in Audio.Fichier.Lire(Extrait(n))) s.Recevoir(Voie.Fichier, bloc);
            s.Recevoir(Voie.Fichier, new float[16000]);
        }
        s.Terminer();
        var texte = string.Join(" ", s.Reunion.Repliques.Select(r => r.Texte)).ToLowerInvariant();
        foreach (var mot in MotsAttendus) Assert.Contains(mot, texte);
        Assert.Equal(2, s.Reunion.Repliques.Select(r => r.Locuteur).Distinct().Count());
        Assert.Equal(s.Reunion.Repliques[0].Locuteur, s.Reunion.Repliques[^1].Locuteur);
    }

    [Fact]
    public async Task Retire_du_micro_ce_que_jouent_les_haut_parleurs()
    {
        var m = await ModelesAsync();
        var bande = Path.Combine(Path.GetTempPath(), $"tiron-{Guid.NewGuid():N}.wav");
        using (var s = new Session(m, new Reunion(), [Voie.Micro, Voie.Ordinateur], new Reglage("Moi"), File.Create(bande)))
        {
            float[] ordinateur = [.. Audio.Fichier.Lire(Extrait(1)).SelectMany(x => x), .. new float[16000 * 12]];
            // Le micro : le haut-parleur affaibli, un dixième de seconde plus tard ; puis la personne elle-même.
            var moi = Audio.Fichier.Lire(Extrait(2)).SelectMany(x => x).ToArray();
            var micro = new float[ordinateur.Length];
            for (var i = 1600; i < micro.Length; i++) micro[i] = ordinateur[i - 1600] * 0.3f;
            var depuis = ordinateur.Length - 16000 * 11;
            for (var i = 0; i < moi.Length && depuis + i < micro.Length; i++) micro[depuis + i] += moi[i];
            for (var i = 0; i < micro.Length; i += 1600)
            {
                s.Recevoir(Voie.Micro, micro[i..Math.Min(micro.Length, i + 1600)]);
                s.Recevoir(Voie.Ordinateur, ordinateur[i..Math.Min(micro.Length, i + 1600)]);
            }
            s.Terminer();
            Assert.Contains(s.Reunion.Repliques, r => r.Voie == Voie.Ordinateur);
            Assert.Contains(s.Reunion.Repliques, r => r.Voie == Voie.Micro);
            Assert.All(s.Reunion.Repliques.Where(r => r.Voie == Voie.Micro), r => { Assert.True(r.Debut > depuis / 16000.0 - 2, r.Texte); Assert.Equal("Moi", s.Reunion.NomDe(r.Locuteur)); });
        }
        var duree = Audio.Fichier.Duree(bande);
        var reste = Audio.Fichier.Compresser(bande);
        try { Assert.EndsWith(".m4a", reste); Assert.InRange((Audio.Fichier.Duree(reste) - duree).TotalSeconds, -0.5, 0.5); }
        finally { File.Delete(reste); }
    }

    static readonly string[] MotsAttendus = ["afrique du sud", "le fleuron des parcs", "les voyageurs à destination", "économies considérables", "ou le tabac"];
}
