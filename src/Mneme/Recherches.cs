using System.Globalization;
using System.Text;

namespace Mneme.Appli;

static class Recherches
{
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
