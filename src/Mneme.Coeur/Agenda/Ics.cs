using System.Net.Http.Headers;
using System.Text;
using Ical.Net;
using Ical.Net.CalendarComponents;
using Ical.Net.DataTypes;

namespace Mneme.Agenda;

/// <summary>Un agenda en ligne, par son adresse de partage au format iCalendar (.ics) : Google, Outlook sur le web, iCloud, Infomaniak…</summary>
public static class Ics
{
    const int TailleMaximale = 30_000_000;

    /// <summary>L'adresse à demander, ou null si ce n'en est pas une. « webcal: » est l'écriture habituelle d'un abonnement ; sans chiffrement, on refuse. Un fichier du PC convient aussi.</summary>
    public static Uri? Adresse(string a)
    {
        a = a.Trim().Trim('"');
        if (a.StartsWith("webcal://", StringComparison.OrdinalIgnoreCase)) a = "https" + a[6..];
        return Uri.TryCreate(a, UriKind.Absolute, out var u) && (u.Scheme == Uri.UriSchemeHttps || u.IsFile) ? u : null;
    }

    public static async Task<List<RendezVous>> LireAsync(Uri adresse, DateTime debut, DateTime fin, string? moi = null, HttpMessageHandler? reseau = null)
    {
        if (adresse.IsFile) return await Task.Run(() => Lire(File.ReadAllText(adresse.LocalPath), debut, fin, moi));
        using var client = reseau is null ? new HttpClient() : new HttpClient(reseau, false);
        client.Timeout = TimeSpan.FromSeconds(20);
        client.MaxResponseContentBufferSize = TailleMaximale;
        client.DefaultRequestHeaders.UserAgent.Add(new ProductInfoHeaderValue("Mneme-Scribe", null));
        var octets = await client.GetByteArrayAsync(adresse);
        return await Task.Run(() => Lire(Encoding.UTF8.GetString(octets), debut, fin, moi));
    }

    /// <exception cref="InvalidDataException">Ce n'est pas un agenda : souvent la page web du partage au lieu de l'adresse .ics.</exception>
    public static List<RendezVous> Lire(string contenu, DateTime debut, DateTime fin, string? moi = null)
    {
        if (!contenu.Contains("BEGIN:VCALENDAR", StringComparison.OrdinalIgnoreCase)) throw new InvalidDataException("Cette adresse ne rend pas un agenda .ics.");
        var agenda = Calendar.Load(contenu) ?? throw new InvalidDataException("Cet agenda est illisible.");
        var tous = new List<RendezVous>();
        // Une marge d'un jour de chaque côté : les réunions sont comparées à l'heure d'ici, une fois converties.
        var limite = new CalDateTime(fin.AddDays(1).ToUniversalTime());
        foreach (var o in agenda.GetOccurrences<CalendarEvent>(new CalDateTime(debut.AddDays(-1).ToUniversalTime())).TakeWhile(o => o.Period.StartTime < limite))
        {
            if (o.Source is not CalendarEvent e) continue;
            var entiere = !o.Period.StartTime.HasTime;
            var d = Ici(o.Period.StartTime); var f = o.Period.EffectiveEndTime is { } x ? Ici(x) : d;
            if (d >= fin || f <= debut) continue;
            var gens = e.Attendees.Where(a => a.Type is null || a.Type.ToUpperInvariant() is "INDIVIDUAL" or "GROUP" or "UNKNOWN").ToList();
            // Une réunion refusée reste souvent dans l'agenda : son invitation le dit, à condition de savoir laquelle est la nôtre.
            var refusee = moi is not null && gens.Any(a => a.ParticipationStatus == "DECLINED" && Propre.Nom(De(a.CommonName, a.Value)).Equals(moi, StringComparison.CurrentCultureIgnoreCase));
            var noms = gens.Select(a => De(a.CommonName, a.Value) + ("GROUP".Equals(a.Type, StringComparison.OrdinalIgnoreCase) ? RendezVous.Groupe : ""));
            if (e.Organizer is { } org && gens.Count > 0) noms = noms.Prepend(De(org.CommonName, org.Value));
            tous.Add(new((e.Summary ?? "").Trim(), d, f, Propre.Noms(noms, moi), (e.Location ?? "").Trim(), Propre.Description(e.Description)) { JourneeEntiere = entiere, Ecarte = refusee || e.Status == "CANCELLED" });
        }
        return tous;
    }

    static string De(string? nom, Uri? adresse) => string.IsNullOrWhiteSpace(nom) ? adresse is null ? "" : Uri.UnescapeDataString(adresse.OriginalString) : nom;

    // Une journée entière, et une heure sans fuseau, valent là où l'on est.
    static DateTime Ici(CalDateTime t) => t.HasTime && !t.IsFloating ? t.AsUtc.ToLocalTime() : DateTime.SpecifyKind(t.Value, DateTimeKind.Local);
}
