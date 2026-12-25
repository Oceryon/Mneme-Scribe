using System.IO;
using Tiron.Appli;
using Tiron.Parole;
using Tiron.Reunions;
using Xunit;

namespace Tiron.Tests;

/// <summary>Annuler un geste, couper un passage, ranger la liste, perdre le disque.</summary>
public class EssaisDesRetouches
{
    static Reunion Exemple() => new()
    {
        Locuteurs = [new() { Id = 1, Nom = "Léa" }, new() { Id = 2, Nom = "Karim" }],
        Repliques = [new() { Debut = 0, Fin = 10, Locuteur = 1, Texte = "Bonjour. On commence ? Oui, vas-y." }, new() { Debut = 12, Fin = 20, Locuteur = 2, Texte = "Deux." }, new() { Debut = 22, Fin = 30, Locuteur = 1, Texte = "Trois." }]
    };
    static string Etat(Reunion r) => string.Join("|", r.Locuteurs.Select(l => $"{l.Id}{l.Nom}")) + "\n" + string.Join("\n", r.Repliques.Select(x => $"{x.Debut} {x.Fin} {x.Locuteur} {x.Fige} {x.Texte}"));

    [Fact]
    public void Defait_une_fusion_une_coupe_et_une_suppression()
    {
        var r = Exemple(); var depart = Etat(r);
        void Aller(Action geste) { var x = Retouche.Faire(r, "essai", geste); Assert.NotNull(x); Assert.NotEqual(depart, Etat(r)); x.Defaire(); Assert.Equal(depart, Etat(r)); }
        Aller(() => { foreach (var x in r.Repliques) x.Locuteur = 2; r.Locuteurs.RemoveAt(0); });
        Aller(() => { r.Locuteurs.Add(new() { Id = 1000, Nom = "Inès" }); r.Couper(r.Repliques[0], 25).Locuteur = 1000; });
        Aller(() => r.Repliques.RemoveAt(1));
        Aller(() => r.Repliques.RemoveRange(0, 2));
        Aller(() => r.Locuteurs[1].Nom = "Hugo");
    }

    [Fact]
    public void Un_geste_sans_effet_ne_s_annule_pas()
    {
        var r = Exemple();
        Assert.Null(Retouche.Faire(r, "rien", () => { }));
        Assert.Null(Retouche.Faire(r, "rien", () => r.Couper(r.Repliques[1], 2)));
    }

    [Fact]
    public void Annuler_pendant_l_ecoute_garde_ce_qui_a_ete_dit_depuis()
    {
        var r = Exemple();
        var x = Retouche.Faire(r, "fusion", () => { foreach (var y in r.Repliques) y.Locuteur = 2; r.Locuteurs.RemoveAt(0); })!;
        r.Repliques.Add(new() { Debut = 40, Fin = 45, Locuteur = 2, Texte = "Et ensuite." });
        r.Repliques[1].Texte = "Deux, raccordé.";
        x.Defaire();
        Assert.Equal([1, 2, 1, 2], r.Repliques.Select(y => y.Locuteur));
        Assert.Equal("Et ensuite.", r.Repliques[^1].Texte);
        Assert.Equal("Deux, raccordé.", r.Repliques[1].Texte);
    }

    [Fact]
    public void Coupe_avant_le_mot_designe()
    {
        var r = Exemple();
        // Au milieu de « vas-y ».
        var suite = r.Couper(r.Repliques[0], 31);
        Assert.Equal(("Bonjour. On commence ? Oui,", "vas-y."), (r.Repliques[0].Texte, suite.Texte));
        Assert.Same(suite, r.Repliques[1]);
        Assert.Equal(r.Repliques[0].Fin, suite.Debut);
        Assert.InRange(suite.Debut, 7, 9);
        Assert.Equal(10, suite.Fin);
        Assert.Same(r.Repliques[0], r.Couper(r.Repliques[0], 3));
        Assert.Equal(4, r.Repliques.Count);
    }

    [Fact]
    public void Donne_la_suite_ou_une_seule_phrase_a_quelqu_un_d_autre()
    {
        var r = Exemple();
        r.AttribuerDepuis(r.Repliques[0], 10, [r.Repliques[2]], 2);
        Assert.Equal(["1 Bonjour.", "2 On commence ? Oui, vas-y.", "2 Deux.", "2 Trois."], r.Repliques.Select(x => $"{x.Locuteur} {x.Texte}"));
        r = Exemple();
        r.AttribuerLaPhrase(r.Repliques[0], 12, 2);
        Assert.Equal(["1 Bonjour.", "2 On commence ?", "1 Oui, vas-y.", "2 Deux.", "1 Trois."], r.Repliques.Select(x => $"{x.Locuteur} {x.Texte}"));
        Assert.True(r.Repliques.Zip(r.Repliques.Skip(1)).All(p => p.First.Fin <= p.Second.Debut));
        r = Exemple();
        r.AttribuerLaPhrase(r.Repliques[1], 0, 1);
        Assert.Equal([1, 1, 1], r.Repliques.Select(x => x.Locuteur));
    }

    [Fact]
    public void Un_clic_dans_le_texte_designe_la_bonne_lettre()
    {
        Exception? echec = null;
        var fil = new Thread(() =>
        {
            try
            {
                var r = Exemple(); r.Repliques[1].Locuteur = 1;
                var tour = new Tour(); tour.Remplir(r.Repliques, r, false);
                // « commence » est surligné : le texte est alors en trois morceaux.
                var p = new Paragraphe { Tour = tour, Cherche = "commence", FontSize = 15, Width = 170 };
                p.Measure(new(170, 1000)); p.Arrange(new(p.DesiredSize)); p.UpdateLayout();
                Assert.True(p.ActualHeight > 30, $"Deux lignes attendues : {p.ActualHeight}");
                foreach (var phrase in p.Inlines.OfType<System.Windows.Documents.Span>())
                {
                    var texte = ((Replique)phrase.Tag).Texte;
                    foreach (var run in phrase.Inlines.OfType<System.Windows.Documents.Run>())
                        for (var i = 0; i < run.Text.Length; i++)
                        {
                            var a = run.ContentStart.GetPositionAtOffset(i)!.GetCharacterRect(System.Windows.Documents.LogicalDirection.Forward);
                            var avant = new System.Windows.Documents.TextRange(phrase.ContentStart, run.ContentStart).Text.Length;
                            if (!char.IsLetter(run.Text[i])) continue;
                            Assert.True(p.Situer(new(a.X + 1, a.Y + a.Height / 2)), $"« {run.Text} », lettre {i}, {a}, hauteur {p.ActualHeight}");
                            Assert.Same(phrase.Tag, p.Cliquee);
                            Assert.Equal(Reunion.DebutDuMot(texte, avant + i), Reunion.DebutDuMot(texte, p.Position));
                        }
                }
            }
            catch (Exception e) { echec = e; }
        });
        fil.SetApartmentState(ApartmentState.STA); fil.Start(); fil.Join();
        if (echec is not null) throw new Xunit.Sdk.XunitException(echec.ToString());
    }

    [Theory]
    [InlineData("Il dit « jamais » et part.", 7, "« jamais » et part.")]
    [InlineData("On y va ? Oui.", 8, "va ? Oui.")] // Le point d'interrogation suit son mot.
    [InlineData("On y va ? Oui.", 7, "va ? Oui.")] // Une espace appartient au mot d'avant.
    [InlineData("Il dit « jamais » et part.", 10, "« jamais » et part.")]
    [InlineData("Il en reste 12 ici.", 13, "12 ici.")]
    [InlineData("Un deux.", 99, "deux.")]
    [InlineData("Un", 1, "Un")]
    [InlineData("", 0, "")]
    [InlineData("…", 1, "…")]
    public void Trouve_le_debut_du_mot(string texte, int position, string suite) => Assert.Equal(suite, texte[Reunion.DebutDuMot(texte, position)..]);

    [Theory]
    [InlineData("Bonjour. On commence ? Oui, vas-y.", 12, "On commence ? ")]
    [InlineData("Bonjour. On commence ? Oui, vas-y.", 2, "Bonjour. ")]
    [InlineData("Bonjour. On commence ? Oui, vas-y.", 30, "Oui, vas-y.")]
    [InlineData("C'est M. Vibert. Il arrive.", 10, "C'est M. Vibert. ")]
    [InlineData("Une seule", 4, "Une seule")]
    [InlineData("On y va. Bon, c'est dit.", 2, "On y va. ")]
    [InlineData("Il en faut 12. 5 suffiraient.", 20, "5 suffiraient.")]
    [InlineData("On part\u00A0? Oui.", 3, "On part\u00A0? ")]
    public void Trouve_la_phrase(string texte, int position, string attendue) { var (a, b) = Reunion.Phrase(texte, position); Assert.Equal(attendue, texte[a..b]); }

    [Theory]
    // Le vendredi 25 décembre 2026.
    [InlineData("2026-12-25", "Aujourd'hui")]
    [InlineData("2026-12-24", "Hier")]
    [InlineData("2026-12-21", "Cette semaine")]
    [InlineData("2026-12-20", "Plus tôt ce mois-ci")]
    [InlineData("2026-12-01", "Plus tôt ce mois-ci")]
    [InlineData("2026-11-30", "Novembre 2026")]
    [InlineData("2025-12-25", "Décembre 2025")]
    [InlineData("2026-08-02", "Août 2026")]
    [InlineData("2027-01-04", "Janvier 2027")]
    public void Range_par_periode(string date, string periode) => Assert.Equal(periode, Periodes.De(DateTime.Parse(date).AddHours(9), new(2026, 12, 25, 14, 0, 0)));

    [Fact]
    public void Un_micro_coupe_n_envoie_que_du_silence()
    {
        using var e = new Enregistreur(Genre.EnLigne);
        try
        {
            e.Recevoir(Voie.Micro, [0.5f, -0.5f]);
            e.MicroCoupe = true;
            e.Recevoir(Voie.Micro, [0.4f, 0.4f, 0.4f]);
            e.Recevoir(Voie.Ordinateur, [0.3f]);
            e.MicroCoupe = false;
            e.Recevoir(Voie.Micro, [0.2f]);
            // Autant de son, pour que les deux voies restent à la même heure.
            Assert.Equal([[0.5f, -0.5f], [0, 0, 0], [0.3f], [0.2f]], e.EnAttente.Select(x => x.Son));
        }
        finally { Directory.Delete(e.Reunion.Dossier, true); }
    }

    /// <summary>Un disque qui se remplit après quelques secondes de son.</summary>
    sealed class DisquePlein(int place) : MemoryStream
    {
        void Verifier(int n) { if (Position + n > place) throw new IOException("Espace insuffisant sur le disque."); }
        public override void Write(byte[] t, int o, int n) { Verifier(n); base.Write(t, o, n); }
        public override void Write(ReadOnlySpan<byte> t) { Verifier(t.Length); base.Write(t); }
        public override void WriteByte(byte b) { Verifier(1); base.WriteByte(b); }
    }

    [Theory]
    [InlineData(60_000)]
    [InlineData(100)]
    public void Un_disque_plein_ne_coute_que_le_son(int place)
    {
        var m = new Modeles(EssaisDeBoutEnBout.Dossier);
        Assert.SkipUnless(m.Prets, "Modèles absents.");
        var pertes = 0; Exception? arret = null;
        using var s = new Session(m, new Reunion(), [Voie.Fichier], new Reglage(null), new DisquePlein(place), apercus: false);
        s.SonPerdu += _ => pertes++; s.Erreur += e => arret = e;
        foreach (var bloc in Audio.Fichier.Lire(Path.Combine(AppContext.BaseDirectory, "extraits", "phrase1.flac"))) s.Recevoir(Voie.Fichier, bloc);
        s.Terminer();
        Assert.Null(arret);
        Assert.Equal(1, pertes);
        Assert.Contains("afrique du sud", string.Join(" ", s.Reunion.Repliques.Select(r => r.Texte)).ToLowerInvariant());
    }
}
