using System.Text.RegularExpressions;

namespace Tiron.Parole;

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

    /// <summary>Les corrections écrites une par ligne : « ce qui est entendu = ce qu'il faut écrire ».</summary>
    public static IReadOnlyList<(string Entendu, string Ecrit)> Lire(string liste) =>
        [.. liste.Split('\n').Select(l => l.Split('=', 2)).Where(p => p.Length == 2 && p[0].Trim().Length > 0).Select(p => (p[0].Trim(), p[1].Trim()))];

    /// <summary>La liste avec une correction de plus ; une autre pour le même terme est remplacée.</summary>
    public static string Ajouter(string liste, string entendu, string ecrit) =>
        string.Join('\n', liste.Split('\n').Where(l => l.Trim().Length > 0 && !l.Split('=', 2)[0].Trim().Equals(entendu, StringComparison.CurrentCultureIgnoreCase)).Append($"{entendu} = {ecrit}"));

    /// <summary>
    /// Ce qu'une correction faite à la main apprend : « jit si » devenu « Jitsi ». Null si elle ne vaut que pour cette phrase,
    /// comme un accord ou un mot courant, qu'il serait faux de remplacer partout.
    /// </summary>
    public static (string Entendu, string Ecrit)? Deduire(string avant, string apres)
    {
        var (a, b) = (avant.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries), apres.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
        int tete = 0, queue = 0;
        while (tete < a.Length && tete < b.Length && a[tete] == b[tete]) tete++;
        while (queue < a.Length - tete && queue < b.Length - tete && a[^(queue + 1)] == b[^(queue + 1)]) queue++;
        var (va, vb) = (a[tete..^queue], b[tete..^queue]);
        if (va.Length is 0 or > 3 || vb.Length is 0 or > 3) return null;
        var (entendu, ecrit) = (Nu(string.Join(' ', va)), Nu(string.Join(' ', vb)));
        if (entendu == ecrit || entendu.Count(char.IsLetterOrDigit) < 3 || ecrit.Length == 0 || (entendu + ecrit).Contains('=')) return null;
        // Des mots ajoutés ou retirés autour, sans que rien n'ait été mal entendu.
        if ($" {ecrit} ".Contains($" {entendu} ") || $" {entendu} ".Contains($" {ecrit} ")) return null;
        // Un nom propre ou un sigle se reconnaît à ses capitales ou à ses chiffres ; en tête de phrase, la première ne prouve rien.
        var debut = tete == 0 || a[tete - 1][^1] is '.' or '!' or '?' or '…';
        var signe = ecrit.Skip(debut ? 1 : 0).Any(c => char.IsUpper(c) || char.IsDigit(c));
        // « Jit si arrive » : deux mots devenus un seul en disent autant.
        return signe || debut && va.Length != vb.Length && char.IsUpper(ecrit[0]) ? (entendu, ecrit) : null;

        static string Nu(string t) => t.Trim('.', ',', ';', ':', '!', '?', '…', '«', '»', '"', '(', ')', ' ', '\u00A0');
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
