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

/// <summary>
/// Rend aux invités l'orthographe de leur nom : le modèle entend « Stéfane » ou « Mathieu », l'agenda sait que c'est
/// « Stéphane » et « Matthieu ». Ne touche qu'à un mot déjà pris pour un nom (une majuscule en pleine phrase) et qui se
/// prononce exactement pareil : mieux vaut laisser une faute que d'en ajouter une.
/// </summary>
public sealed partial class Homophones
{
    readonly Dictionary<string, string> _parSon = [];

    public Homophones(IEnumerable<string> noms)
    {
        var doubles = new HashSet<string>();
        foreach (var mot in noms.SelectMany(n => n.Split((char[])[' ', '-'], StringSplitOptions.RemoveEmptyEntries)).Where(m => m.Length >= 4 && char.IsUpper(m[0])).Distinct())
        {
            var son = Son(mot);
            // Un Mathieu et un Matthieu autour de la table : impossible de savoir duquel on parle.
            if (son.Length >= 3 && !_parSon.TryAdd(son, mot)) doubles.Add(son);
        }
        foreach (var d in doubles) _parSon.Remove(d);
    }

    public string Appliquer(string texte) => _parSon.Count == 0 ? texte : NomEnPleinePhrase().Replace(texte, m => _parSon.GetValueOrDefault(Son(m.Value), m.Value));

    /// <summary>Une écriture commune à ce qui s'entend pareil en français.</summary>
    internal static string Son(string mot)
    {
        var s = SansAccents(mot.ToLowerInvariant());
        foreach (var (de, vers) in Regles) s = de.Replace(s, vers);
        return s;
    }

    static string SansAccents(string s)
    {
        var t = new System.Text.StringBuilder();
        // L'accent aigu ou grave s'entend : « é » et « è » se rejoignent, le « e » nu reste à part.
        foreach (var c in s.Normalize(System.Text.NormalizationForm.FormC))
            t.Append(c switch { 'é' or 'è' or 'ê' or 'ë' => 'E', 'ç' => 's', 'œ' => 'e', _ => c.ToString().Normalize(System.Text.NormalizationForm.FormD)[0] });
        return t.ToString();
    }

    static readonly (Regex De, string Vers)[] Regles =
    [
        (new("ph"), "f"), (new("sch|sh|ch"), "C"), (new("th"), "t"), (new("h"), ""), (new("y"), "i"),
        (new("(?:ault|aud|aut)$|eaux?|aux?"), "o"), (new("ai|ei"), "E"),
        (new("qu|q|ck"), "k"), (new("c(?=[eiE])"), "s"), (new("c"), "k"), (new("g(?=[eiE])"), "j"), (new("gu(?=[eiE])"), "g"),
        (new(@"(.)\1"), "$1"), (new("(?<=[aeiouE])s(?=[aeiouE])"), "z"),
        // Les voyelles nasales : sans elles, Martine et Martin, Yvonne et Yvon seraient le même nom.
        (new("(?:en|em|an|am)(?![aeiouE])"), "A"), (new("(?:[Eiu][nm])(?![aeiouE])"), "I"), (new("o[nm](?![aeiouE])"), "O"),
        (new("e?[tdxszp]?$"), "")
    ];

    // Ni en tête de phrase, où la majuscule ne dit rien (« Clair et net » n'est pas « Claire »).
    [GeneratedRegex(@"(?<=[\p{Ll}\p{N},;:] )\p{Lu}[\p{L}]{2,}")] private static partial Regex NomEnPleinePhrase();
}
