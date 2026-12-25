using System.Globalization;
using System.Text.RegularExpressions;

namespace Tiron.Agenda;

/// <summary>Une réunion de l'agenda, à l'heure de ce PC. Les invités sont ceux de l'invitation, pas ceux qui sont venus.</summary>
public sealed record RendezVous(string Titre, DateTime Debut, DateTime Fin, IReadOnlyList<string> Invites, string Lieu, string Description)
{
    public bool JourneeEntiere { get; init; }
    /// <summary>Marque un invité qui est une liste de diffusion : personne ne porte ce nom.</summary>
    public const string Groupe = " (groupe)";
    public static IEnumerable<string> Personnes(IEnumerable<string> invites) => invites.Where(i => !i.EndsWith(Groupe, StringComparison.Ordinal));

    /// <summary>Annulé, ou refusé par la personne.</summary>
    public bool Ecarte { get; init; }

    /// <summary>Celui qui a lieu maintenant, ou qui commence dans moins de dix minutes ; null s'il n'y en a pas.</summary>
    public static RendezVous? EnCours(IEnumerable<RendezVous> tous, DateTime maintenant) => tous
        .Where(r => !r.JourneeEntiere && !r.Ecarte && r.Debut.AddMinutes(-10) <= maintenant && r.Fin > maintenant)
        // Un créneau bloqué pour soi passe après une vraie réunion ; et à la fin de l'une, c'est la suivante qu'on rejoint.
        .OrderByDescending(r => r.Invites.Count > 0).ThenBy(r => (r.Debut - maintenant).Duration()).FirstOrDefault();

    /// <summary>La réunion qui commence, à proposer : pas un créneau que la personne se réserve, ni une réunion déjà bien entamée.</summary>
    public static RendezVous? AProposer(IEnumerable<RendezVous> tous, DateTime maintenant) =>
        EnCours(tous.Where(r => (r.Invites.Count > 0 || r.Lieu.Length > 0) && r.Debut.AddMinutes(-1) <= maintenant && r.Debut.AddMinutes(10) > maintenant), maintenant);

    /// <summary>Réunit plusieurs agendas : la même réunion, présente dans deux d'entre eux, n'y est plus qu'une fois, la mieux renseignée.</summary>
    public static List<RendezVous> Reunir(IEnumerable<RendezVous> tous) =>
        [.. tous.GroupBy(r => (r.Titre.Trim().ToUpperInvariant(), r.Debut)).Select(g => g.OrderBy(r => r.Ecarte).ThenByDescending(r => r.Invites.Count).ThenByDescending(r => r.Description.Length).First()).OrderBy(r => r.Debut).ThenBy(r => r.Titre)];
}

/// <summary>Remet au propre ce que les agendas contiennent : noms d'annuaire, invitations Teams.</summary>
public static partial class Propre
{
    static readonly TextInfo Francais = CultureInfo.GetCultureInfo("fr-FR").TextInfo;

    /// <summary>« DUPONT Jean (EXT) », « Dupont, Jean » et « jean.dupont@exemple.fr » deviennent « Jean Dupont ».</summary>
    public static string Nom(string brut)
    {
        var n = Parenthese().Replace(brut.Trim().Trim('\'', '"'), " ").Trim();
        if (n.StartsWith("mailto:", StringComparison.OrdinalIgnoreCase)) n = n[7..];
        if (n.IndexOf('@') is > 0 and var a && !n.Contains(' '))
            n = string.Join(' ', n[..a].Split(['.', '_', '-'], StringSplitOptions.RemoveEmptyEntries).Select(m => m.TrimEnd("0123456789".ToCharArray())).Where(m => m.Length > 0).Select(m => Francais.ToTitleCase(m.ToLowerInvariant())));
        if (n.Split(',') is [var nom, var prenom] && prenom.Trim().Length > 0) n = $"{prenom.Trim()} {nom.Trim()}";
        var mots = n.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        // Le nom de famille en capitales d'abord, comme dans beaucoup d'annuaires.
        var capitales = mots.TakeWhile(EnCapitales).Count();
        if (capitales > 0 && capitales < mots.Length) mots = [.. mots[capitales..], .. mots[..capitales]];
        // « Équipe ERP » n'est pas « Jean DUPONT » : un mot de trois capitales en fin de nom est plutôt un sigle.
        var sigle = capitales == 0 && mots.Length > 1 && mots[^1].Length <= 3;
        return string.Join(' ', mots.Select((m, i) => EnCapitales(m) && !(sigle && i == mots.Length - 1) ? Francais.ToTitleCase(m.ToLowerInvariant()) : m));
    }

    static bool EnCapitales(string m) => m.Length > 1 && m.Any(char.IsLetter) && m == m.ToUpperInvariant();

    /// <summary>Les invités au propre, sans doublon ni la personne elle-même.</summary>
    public static List<string> Noms(IEnumerable<string> bruts, params string?[] moi)
    {
        var sauf = moi.Where(m => !string.IsNullOrWhiteSpace(m)).Select(m => Nom(m!)).ToHashSet(StringComparer.CurrentCultureIgnoreCase);
        return [.. bruts.Where(b => !string.IsNullOrWhiteSpace(b)).Select(b => b.EndsWith(RendezVous.Groupe, StringComparison.Ordinal) ? b.Trim() : Nom(b)).Where(n => n.Length > 0 && !sauf.Contains(n)).Distinct(StringComparer.CurrentCultureIgnoreCase)];
    }

    /// <summary>La description sans les consignes de connexion que Teams et Meet y ajoutent.</summary>
    public static string Description(string? brut)
    {
        if (string.IsNullOrWhiteSpace(brut)) return "";
        var t = brut.ReplaceLineEndings("\n");
        if (Balise().IsMatch(t))
            t = System.Net.WebUtility.HtmlDecode(Balise().Replace(FinDeLigne().Replace(t.Replace("\n", " "), "\n"), ""));
        var morceaux = Filet().Split(t).Where(m => !Connexion().IsMatch(m));
        var lignes = string.Join("\n", morceaux).Split('\n').Select(l => l.Replace('\u00A0', ' ').Trim());
        t = Vides().Replace(string.Join("\n", lignes), "\n\n").Trim();
        return t.Length > 5000 ? t[..5000] + "…" : t;
    }

    [GeneratedRegex(@"[\(\[][^\)\]]*[\)\]]")] private static partial Regex Parenthese();
    [GeneratedRegex(@"</?(?:a|b|i|u|p|br|div|span|ul|ol|li|strong|em|html|body|head|meta|font|table|tr|td|tbody|h\d)(?:\s[^<>]*)?/?>", RegexOptions.IgnoreCase)] private static partial Regex Balise();
    [GeneratedRegex(@"<br\s*/?>|</(?:p|div|li|tr|h\d)>", RegexOptions.IgnoreCase)] private static partial Regex FinDeLigne();
    // Teams encadre son invitation de traits de soulignement, Meet d'une frise de tildes.
    [GeneratedRegex(@"^[ \t]*(?:_{10,}|-::~[:~\-]*)[ \t]*$", RegexOptions.Multiline)] private static partial Regex Filet();
    [GeneratedRegex(@"teams\.(?:microsoft|live)\.com|aka\.ms/JoinTeamsMeeting|meet\.google\.com|zoom\.us/j/", RegexOptions.IgnoreCase)] private static partial Regex Connexion();
    [GeneratedRegex(@"\n{3,}")] private static partial Regex Vides();
}
