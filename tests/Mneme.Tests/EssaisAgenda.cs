using System.IO;
using System.Net;
using System.Net.Http;
using Mneme.Agenda;
using Mneme.Parole;
using Mneme.Reunions;
using Xunit;

namespace Mneme.Tests;

public class EssaisAgenda
{
    static readonly DateTime Jour = new(2026, 12, 14);
    static RendezVous R(string titre, double debut, double fin, params string[] invites) => new(titre, Jour.AddHours(debut), Jour.AddHours(fin), invites, "", "");

    [Theory]
    [InlineData("DUPONT Jean (EXT)", "Jean Dupont")]
    [InlineData("Dupont, Jean", "Jean Dupont")]
    [InlineData("DE LA TOUR Marie-Claire", "Marie-Claire De La Tour")]
    [InlineData("jean.dupont2@exemple.fr", "Jean Dupont")]
    [InlineData("mailto:lea.fontaine@exemple.fr", "Lea Fontaine")]
    [InlineData("'Léa Fontaine'", "Léa Fontaine")]
    [InlineData("Équipe ERP", "Équipe ERP")]
    [InlineData("", "")]
    public void Met_les_noms_au_propre(string brut, string voulu) => Assert.Equal(voulu, Propre.Nom(brut));

    [Fact]
    public void Retire_la_personne_et_les_doublons_des_invites() =>
        Assert.Equal(["Karim Belkacem", "Léa Fontaine"], Propre.Noms(["BELKACEM Karim", "karim belkacem", "Léa Fontaine", "MARCHAND Hugo", " "], "Hugo Marchand", null));

    [Fact]
    public void Retire_l_invitation_Teams_mais_garde_l_ordre_du_jour()
    {
        var brut = "Ordre du jour :\r\n- budget\r\n- planning\r\n\r\n\r\n\r\n________________________________________________________________________________\r\nRéunion Microsoft Teams\r\nRejoindre : https://teams.microsoft.com/l/meetup-join/abc\r\n________________________________________________________________________________\r\n";
        Assert.Equal("Ordre du jour :\n- budget\n- planning", Propre.Description(brut));
        Assert.Equal("", Propre.Description(null));
        Assert.Equal("Budget & suite\nPoint 2 < 3", Propre.Description("<p>Budget &amp; suite</p><div>Point 2 &lt; 3</div>"));
        // Sans balise, un signe « inférieur » n'est pas du HTML.
        Assert.Equal("si a < b et c > d", Propre.Description("si a < b et c > d"));
    }

    [Fact]
    public void Choisit_la_reunion_en_cours()
    {
        RendezVous? A(double h, params RendezVous[] tous) => RendezVous.EnCours(tous, Jour.AddHours(h));
        var (un, deux) = (R("Un", 14, 15, "Léa"), R("Deux", 15, 16, "Léa"));
        Assert.Equal("Un", A(14.5, un, deux)?.Titre);
        Assert.Equal("Un", A(13.9, un, deux)?.Titre);
        Assert.Null(A(13.5, un, deux));
        // Cinq minutes avant la fin de l'une, c'est déjà la suivante qu'on rejoint.
        Assert.Equal("Deux", A(14.95, un, deux)?.Titre);
        // Un créneau de travail bloqué pour soi ne cache pas la réunion, ni une journée entière, ni une réunion refusée.
        Assert.Equal("Un", A(14.1, R("Concentration", 14, 18), un)?.Titre);
        Assert.Null(A(14.5, R("Congés", 0, 24) with { JourneeEntiere = true }, un with { Ecarte = true }));
        Assert.Equal("Concentration", A(14.1, R("Concentration", 14, 18))?.Titre);
    }

    [Fact]
    public void Ne_montre_qu_une_fois_une_reunion_presente_dans_deux_agendas()
    {
        var tous = RendezVous.Reunir([R("Point", 14, 15), R("point ", 14, 15, "Léa"), R("Avant", 9, 10)]);
        Assert.Equal(["Avant", "point "], tous.Select(r => r.Titre));
    }

    const string Exemple = """
        BEGIN:VCALENDAR
        VERSION:2.0
        PRODID:-//essai//FR
        BEGIN:VTIMEZONE
        TZID:Romance Standard Time
        BEGIN:STANDARD
        DTSTART:16010101T030000
        TZOFFSETFROM:+0200
        TZOFFSETTO:+0100
        RRULE:FREQ=YEARLY;BYDAY=-1SU;BYMONTH=10
        END:STANDARD
        BEGIN:DAYLIGHT
        DTSTART:16010101T020000
        TZOFFSETFROM:+0100
        TZOFFSETTO:+0200
        RRULE:FREQ=YEARLY;BYDAY=-1SU;BYMONTH=3
        END:DAYLIGHT
        END:VTIMEZONE
        BEGIN:VEVENT
        UID:1
        DTSTART;TZID=Romance Standard Time:20260907T100000
        DTEND;TZID=Romance Standard Time:20260907T103000
        RRULE:FREQ=WEEKLY;BYDAY=MO
        EXDATE;TZID=Romance Standard Time:20261207T100000
        SUMMARY:Point d'équipe
        ORGANIZER;CN=FONTAINE Léa:mailto:lea.fontaine@exemple.fr
        ATTENDEE;CN=BELKACEM Karim;PARTSTAT=ACCEPTED:mailto:karim@exemple.fr
        ATTENDEE;CN=MARCHAND Hugo;PARTSTAT=ACCEPTED:mailto:hugo@exemple.fr
        ATTENDEE;CN=Salle Loire;CUTYPE=ROOM:mailto:loire@exemple.fr
        LOCATION:Salle Loire
        DESCRIPTION:Budget\nPlanning
        END:VEVENT
        BEGIN:VEVENT
        UID:2
        DTSTART;VALUE=DATE:20261214
        DTEND;VALUE=DATE:20261215
        SUMMARY:Anniversaire
        END:VEVENT
        BEGIN:VEVENT
        UID:3
        DTSTART:20261214T230000Z
        DTEND:20261214T233000Z
        SUMMARY:Le lendemain à Paris
        END:VEVENT
        BEGIN:VEVENT
        UID:4
        DTSTART:20261214T130000Z
        DTEND:20261214T140000Z
        STATUS:CANCELLED
        SUMMARY:Annulée
        END:VEVENT
        END:VCALENDAR
        """;

    [Fact]
    public void Lit_un_agenda_en_ligne()
    {
        // Les attentes sont écrites à l'heure de Paris ; ailleurs (chez GitHub), elles sont converties.
        var paris = TimeZoneInfo.FindSystemTimeZoneById("Romance Standard Time");
        DateTime Ici(DateTime t) => TimeZoneInfo.ConvertTime(t, paris, TimeZoneInfo.Local);
        var lus = Ics.Lire(Exemple, Ici(Jour), Ici(Jour.AddDays(1)), "Hugo Marchand");
        var point = Assert.Single(lus, r => r.Titre == "Point d'équipe");
        // En décembre, la réunion fixée en septembre reste à dix heures : l'heure d'hiver est comprise.
        Assert.Equal((Ici(Jour.AddHours(10)), Ici(Jour.AddHours(10.5))), (point.Debut, point.Fin));
        Assert.Equal(["Léa Fontaine", "Karim Belkacem"], point.Invites);
        Assert.Equal(("Salle Loire", "Budget\nPlanning"), (point.Lieu, point.Description));
        Assert.True(Assert.Single(lus, r => r.Titre == "Anniversaire").JourneeEntiere);
        Assert.True(Assert.Single(lus, r => r.Titre == "Annulée").Ecarte);
        Assert.DoesNotContain(lus, r => r.Titre.StartsWith("Le lendemain"));
        // L'occurrence retirée de la série n'y est pas.
        Assert.DoesNotContain(Ics.Lire(Exemple, Ici(Jour.AddDays(-7)), Ici(Jour.AddDays(-6))), r => r.Titre == "Point d'équipe");
    }

    [Fact]
    public async Task Demande_l_agenda_et_reconnait_une_page_qui_n_en_est_pas_un()
    {
        var a = Ics.Adresse(" webcal://exemple.fr/a.ics ")!;
        Assert.Equal("https://exemple.fr/a.ics", a.AbsoluteUri);
        Assert.Null(Ics.Adresse("http://exemple.fr/a.ics"));
        Assert.Null(Ics.Adresse("agenda"));
        var f = Path.GetTempFileName();
        try { File.WriteAllText(f, Exemple); Assert.NotEmpty(await Ics.LireAsync(Ics.Adresse(f)!, Jour, Jour.AddDays(1))); } finally { File.Delete(f); }
        Assert.NotEmpty(await Ics.LireAsync(a, Jour, Jour.AddDays(1), null, new Faux(Exemple)));
        await Assert.ThrowsAsync<InvalidDataException>(() => Ics.LireAsync(a, Jour, Jour.AddDays(1), null, new Faux("<html>Connexion</html>")));
    }

    sealed class Faux(string contenu) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage r, CancellationToken c) => Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(contenu) });
    }

    [Theory]
    [InlineData("Je vois ça avec Stéfane et Catherine.", "Je vois ça avec Stéphane et Katherine.")]
    [InlineData("On demande à Mathieu Reno demain.", "On demande à Matthieu Renault demain.")]
    // En tête de phrase, la majuscule ne prouve rien.
    [InlineData("Claires et nettes. Clair aussi.", "Claires et nettes. Clair aussi.")]
    [InlineData("On a vu le reno et la claire fontaine.", "On a vu le reno et la claire fontaine.")]
    [InlineData("Nous partons avec Martine.", "Nous partons avec Martine.")]
    public void Rend_aux_invites_l_orthographe_de_leur_nom(string entendu, string voulu) =>
        Assert.Equal(voulu, new Homophones(["Stéphane Martin", "Katherine Fontaine", "Matthieu Renault", "Claire Petit"]).Appliquer(entendu));

    [Theory]
    [InlineData("Martin", "Martine")]
    [InlineData("Yvon", "Yvonne")]
    [InlineData("Denis", "Denise")]
    [InlineData("Laurent", "Laurence")]
    [InlineData("Jean", "Jeanne")]
    [InlineData("Julien", "Julienne")]
    [InlineData("Simon", "Simone")]
    [InlineData("François", "Françoise")]
    [InlineData("Christian", "Christiane")]
    [InlineData("Claude", "Claudine")]
    [InlineData("Gilbert", "Gilberte")]
    public void Ne_confond_pas_deux_prenoms_differents(string un, string autre) => Assert.NotEqual(Homophones.Son(un), Homophones.Son(autre));

    [Fact]
    public void Ne_choisit_pas_entre_deux_invites_qui_se_prononcent_pareil() =>
        Assert.Equal("Et Mathieu arrive.", new Homophones(["Mathieu Petit", "Matthieu Grand"]).Appliquer("Et Mathieu arrive."));

    [Theory]
    [InlineData(true, "Karim Belkacem", "Karim Belkacem")]
    [InlineData(false, "Karim Belkacem", "Personne 1")]
    [InlineData(true, "Équipe ERP (groupe)", "Personne 1")]
    [InlineData(true, "Karim Belkacem|Léa Fontaine", "Personne 1")]
    public void En_tete_a_tete_la_voix_du_PC_porte_le_nom_de_l_invite(bool enTeteATete, string invites, string voulu)
    {
        var r = new Reunion();
        using (var s = new Session(new Modeles(EssaisDeBoutEnBout.Dossier), r, [Voie.Ordinateur], new Reglage("Hugo"), apercus: false))
        {
            s.Connaitre(invites.Split('|'), enTeteATete);
            foreach (var bloc in Mneme.Audio.Fichier.Lire(Path.Combine(AppContext.BaseDirectory, "extraits", "phrase1.flac"))) s.Recevoir(Voie.Ordinateur, bloc);
            s.Terminer();
        }
        Assert.All(r.Repliques, x => Assert.Equal(voulu, r.NomDe(x.Locuteur)));
        Assert.NotEmpty(r.Repliques);
    }

    [Fact]
    public void Les_exports_reprennent_l_agenda()
    {
        var r = new Reunion { Date = Jour, Duree = 60, Titre = "Provisoire" };
        Assert.DoesNotContain("Invités", Exports.Texte(r));
        r.Reprendre(R("Point", 14, 15, "Léa", "Karim") with { Lieu = "Salle Loire", Description = "Budget\nPlanning" });
        Assert.Contains("Point\r\n", Exports.Texte(r));
        Assert.Contains("Lieu : Salle Loire\r\nInvités : Léa, Karim\r\nOrdre du jour : \r\nBudget\r\nPlanning\r\n\r\n", Exports.Texte(r));
        Assert.Contains("**Invités** : Léa, Karim", Exports.Markdown(r));
        r.Reprendre(R("", 14, 15));
        Assert.Equal("Point", r.Titre);
    }
}
