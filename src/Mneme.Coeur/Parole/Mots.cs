using System.Text.RegularExpressions;

namespace Mneme.Parole;

/// <summary>Reconnaît ce que le micro a repris des haut-parleurs.</summary>
public static partial class Echos
{
    internal static string[] EnMots(string t) => [.. Mot().Matches(t.ToLowerInvariant()).Select(m => m.Value)];

    /// <summary>Vrai si l'essentiel des mots du micro se retrouve, dans le même ordre, dans ce qu'a joué l'ordinateur.</summary>
    public static bool Ressemble(string micro, string ordinateur)
    {
        var (a, b) = (EnMots(micro), EnMots(ordinateur));
        // Un « oui, d'accord » peut être dit des deux côtés à la fois : trop court pour être sûr, on garde.
        if (a.Length < 4 || b.Length == 0) return false;
        var communs = new int[b.Length + 1];
        foreach (var mot in a)
        {
            var diagonale = 0;
            for (var j = 1; j <= b.Length; j++) (diagonale, communs[j]) = (communs[j], mot == b[j - 1] ? diagonale + 1 : Math.Max(communs[j], communs[j - 1]));
        }
        return communs[^1] >= 0.65 * a.Length;
    }

    [GeneratedRegex(@"[\p{L}\p{N}]+")] private static partial Regex Mot();
}

/// <summary>Les termes que le modèle entend de travers (noms propres, sigles), remplacés au fil de l'écriture.</summary>
public sealed class Corrections
{
    readonly List<(Regex Cherche, string Ecrit)> _regles = [];

    public Corrections(IEnumerable<(string Entendu, string Ecrit)> liste)
    {
        // Les plus longs d'abord : « ponts suspendus » ne doit pas être défait par une règle sur « ponts ».
        foreach (var (entendu, ecrit) in liste.Where(c => c.Entendu.Trim().Length > 0).OrderByDescending(c => c.Entendu.Length))
        {
            var motif = string.Join(@"[\s\-]+", entendu.Trim().Split((char[])[' ', '-'], StringSplitOptions.RemoveEmptyEntries).Select(Regex.Escape));
            _regles.Add((new($@"(?<![\p{{L}}\p{{N}}]){motif}(?![\p{{L}}\p{{N}}])", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant), ecrit.Trim()));
        }
    }

    public string Appliquer(string texte)
    {
        foreach (var (cherche, ecrit) in _regles) texte = cherche.Replace(texte, _ => ecrit);
        return texte;
    }
}
