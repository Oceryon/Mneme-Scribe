using System.Globalization;

namespace Tiron.Appli;

/// <summary>Les intertitres de la liste des transcriptions.</summary>
static class Periodes
{
    static readonly CultureInfo Francais = CultureInfo.GetCultureInfo("fr-FR");

    public static string De(DateTime date, DateTime maintenant)
    {
        var (d, a) = (date.Date, maintenant.Date);
        if (d == a) return "Aujourd'hui";
        if (d == a.AddDays(-1)) return "Hier";
        // La semaine commence le lundi.
        if (d < a && d >= a.AddDays(-(((int)a.DayOfWeek + 6) % 7))) return "Cette semaine";
        if (d < a && (d.Year, d.Month) == (a.Year, a.Month)) return "Plus tôt ce mois-ci";
        var mois = date.ToString("MMMM yyyy", Francais);
        return char.ToUpper(mois[0], Francais) + mois[1..];
    }
}
