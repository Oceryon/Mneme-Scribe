using System.Globalization;
using System.Text;

namespace Mneme.Appli;

static class Recherches
{
    /// <summary>
    /// La ligne où l'un des mots a été trouvé, réduite à ce qui l'entoure ; vide si tout est dans le titre, déjà visible.
    /// Les deux textes ont la même longueur, l'un aplati, l'autre d'origine.
    /// </summary>
    public static string Extrait(string aplati, string original, string[] mots, int apresLeTitre)
    {
        const int Avant = 18, Apres = 60;
        foreach (var mot in mots)
        {
            var i = aplati.IndexOf(mot, StringComparison.Ordinal);
            if (i < apresLeTitre) continue;
            var debut = original.LastIndexOf('\n', i) + 1;
            var fin = original.IndexOf('\n', i) is >= 0 and var f ? f : original.Length;
            var (a, b) = (Math.Max(debut, i - Avant), Math.Min(fin, i + mot.Length + Apres));
            // Jamais un mot coupé en tête : c'est là que le regard se pose.
            if (a > debut) a = original.IndexOf(' ', a, i - a) is >= 0 and var e ? e + 1 : i;
            return (a > debut ? "…" : "") + original[a..b].Trim() + (b < fin ? "…" : "");
        }
        return "";
    }

    /// <summary>Sans accents ni majuscules, à longueur égale : une position dans le texte aplati est la même dans l'original.</summary>
    public static string Aplatir(string t)
    {
        var s = new StringBuilder(t.Length);
        foreach (var c in t)
        {
            var d = c < 0x80 || char.IsSurrogate(c) ? c : c.ToString().Normalize(NormalizationForm.FormD)[0];
            s.Append(CharUnicodeInfo.GetUnicodeCategory(d) == UnicodeCategory.NonSpacingMark ? c : char.ToLowerInvariant(d is '’' ? '\'' : d is '\u00A0' ? ' ' : d));
        }
        return s.ToString();
    }
}
