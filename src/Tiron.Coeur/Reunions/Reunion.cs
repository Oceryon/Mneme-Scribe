using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Tiron.Reunions;

/// <summary>D'où vient le son d'une réplique.</summary>
[JsonConverter(typeof(JsonStringEnumConverter<Voie>))]
public enum Voie { Micro, Ordinateur, Fichier }

public sealed class Locuteur
{
    public int Id { get; set; }
    public string Nom { get; set; } = "";
}

public sealed class Replique
{
    /// <summary>Début et fin, en secondes depuis le début de l'enregistrement.</summary>
    public double Debut { get; set; }
    public double Fin { get; set; }
    public Voie Voie { get; set; }
    public int Locuteur { get; set; }
    public string Texte { get; set; } = "";
    /// <summary>Le locuteur a été choisi à la main : le rangement final des voix n'y touche plus.</summary>
    public bool Fige { get; set; }

    internal Replique Copie() => (Replique)MemberwiseClone();
    internal bool Pareille(Replique r) => (Debut, Fin, Locuteur, Texte, Fige) == (r.Debut, r.Fin, r.Locuteur, r.Texte, r.Fige);
    internal void Reprendre(Replique r) => (Debut, Fin, Locuteur, Texte, Fige) = (r.Debut, r.Fin, r.Locuteur, r.Texte, r.Fige);
}

/// <summary>Une réunion transcrite. Chacune a son dossier : transcription.json, et l'enregistrement s'il est gardé.</summary>
public sealed class Reunion
{
    public const string NomFichier = "transcription.json";
    static readonly JsonSerializerOptions Options = new() { WriteIndented = true, Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping, PropertyNameCaseInsensitive = true };

    public int Version { get; set; } = 1;
    public string Titre { get; set; } = "";
    public DateTime Date { get; set; }
    public double Duree { get; set; }
    /// <summary>Vrai tant que l'enregistrement n'a pas été clos : s'il l'est encore à l'ouverture, l'application s'est arrêtée brutalement.</summary>
    public bool EnCours { get; set; }
    /// <summary>Le son a été enregistré sans être écrit, pour ménager la batterie.</summary>
    public bool AEcrire { get; set; }
    /// <summary>Nom du fichier audio dans le dossier, ou chemin complet du fichier d'origine pour une transcription de fichier.</summary>
    public string? Audio { get; set; }
    /// <summary>Ceux que l'agenda dit invités, venus ou non.</summary>
    public List<string> Invites { get; set; } = [];
    public string Lieu { get; set; } = "";
    /// <summary>La description de la réunion dans l'agenda, ou ce que la personne en a écrit.</summary>
    public string OrdreDuJour { get; set; } = "";
    /// <summary>Ce que la personne a noté elle-même, pendant ou après.</summary>
    public string Notes { get; set; } = "";
    /// <summary>Moments marqués comme importants, en secondes depuis le début.</summary>
    public List<double> Moments { get; set; } = [];
    public List<Locuteur> Locuteurs { get; set; } = [];
    public List<Replique> Repliques { get; set; } = [];

    [JsonIgnore] public string Dossier { get; set; } = "";
    [JsonIgnore] public string? CheminAudio => Audio is null ? null : Path.Combine(Dossier, Audio) is var c && File.Exists(c) ? c : null;

    /// <summary>Il n'y a encore que le son.</summary>
    [JsonIgnore] public bool ResteAEcrire => AEcrire && Repliques.Count == 0 && CheminAudio is not null;

    /// <summary>Une copie que l'on peut changer sans toucher à celle-ci.</summary>
    public Reunion Copie() => JsonSerializer.Deserialize<Reunion>(JsonSerializer.Serialize(this, Options), Options)!;

    /// <summary>Son enregistré par Tiron, micro à gauche et son du PC à droite s'il y a deux voies.</summary>
    [JsonIgnore] public bool SonDeTiron => Audio?.StartsWith("enregistrement.", StringComparison.Ordinal) == true;

    /// <summary>Reprend ce que l'agenda sait de cette réunion.</summary>
    public void Reprendre(Agenda.RendezVous r)
    {
        if (r.Titre.Length > 0) Titre = r.Titre;
        (Invites, Lieu, OrdreDuJour) = ([.. r.Invites], r.Lieu, r.Description);
    }

    public string NomDe(int locuteur) => Locuteurs.Find(l => l.Id == locuteur)?.Nom ?? $"Personne {locuteur}";

    /// <summary>Parmi des passages donnés par leur début, ceux qui portent un moment marqué : on marque ce qui se dit, ou vient de se dire.</summary>
    public HashSet<int> Marques(IReadOnlyList<double> debuts)
    {
        var trouves = new HashSet<int>();
        foreach (var m in Moments)
        {
            var i = debuts.Count - 1;
            while (i > 0 && debuts[i] > m + 0.05) i--;
            if (i >= 0) trouves.Add(i);
        }
        return trouves;
    }

    /// <summary>Applique des corrections à tout le texte. Rend les passages changés avec leur ancien texte, pour pouvoir revenir en arrière.</summary>
    public List<(Replique Passage, string Avant)> Corriger(Parole.Corrections corrections)
    {
        var changes = new List<(Replique, string)>();
        foreach (var r in Repliques)
        {
            var neuf = corrections.Appliquer(r.Texte);
            if (neuf == r.Texte) continue;
            changes.Add((r, r.Texte));
            r.Texte = neuf;
        }
        return changes;
    }

    /// <summary>
    /// Coupe une réplique avant le mot qui se trouve à cette position, et rend la suite ; la réplique elle-même si c'est son premier mot.
    /// Le temps est partagé au prorata des lettres.
    /// </summary>
    public Replique Couper(Replique r, int position)
    {
        var i = DebutDuMot(r.Texte, position);
        if (i == 0) return r;
        var suite = r.Copie();
        suite.Texte = r.Texte[i..];
        r.Texte = r.Texte[..i].TrimEnd();
        suite.Debut = Math.Round(r.Debut + (r.Fin - r.Debut) * i / (i + suite.Texte.Length), 2);
        r.Fin = suite.Debut;
        Repliques.Insert(Repliques.IndexOf(r) + 1, suite);
        return suite;
    }

    /// <summary>À partir de ce mot, et pour les répliques qui suivent, c'est quelqu'un d'autre qui parle.</summary>
    public void AttribuerDepuis(Replique r, int position, IEnumerable<Replique> suivantes, int locuteur)
    {
        List<Replique> toutes = [.. suivantes.Where(Repliques.Contains)];
        foreach (var x in toutes.Prepend(Couper(r, position))) (x.Locuteur, x.Fige) = (locuteur, true);
    }

    /// <summary>La phrase qui contient cette position, et elle seule, est de quelqu'un d'autre.</summary>
    public void AttribuerLaPhrase(Replique r, int position, int locuteur)
    {
        var (debut, fin) = Phrase(r.Texte, position);
        var longueur = r.Texte.Length;
        var phrase = Couper(r, debut);
        // Les deux bouts qui restent doivent garder la même voix quand l'écoute les rangera.
        if (fin < longueur) r.Fige = Couper(phrase, fin - debut).Fige = true;
        (phrase.Locuteur, phrase.Fige) = (locuteur, true);
    }

    /// <summary>Le début du mot qui se trouve à cette position. Un signe isolé (« ? », « : ») reste avec le mot qui le précède.</summary>
    public static int DebutDuMot(string texte, int position)
    {
        var i = Math.Clamp(position, 0, texte.Length);
        while (true)
        {
            while (i > 0 && (i == texte.Length || char.IsWhiteSpace(texte[i]))) i--;
            while (i > 0 && !char.IsWhiteSpace(texte[i - 1])) i--;
            // Un guillemet ouvrant commence un mot, même seul.
            if (i < texte.Length && texte[i] == '«') return i;
            var fin = texte.IndexOfAny([' ', '\u00A0', '\u202F'], i) is >= 0 and var f ? f : texte.Length;
            if (i == 0 || texte.AsSpan(i, fin - i).ContainsAnyInRange('0', '9') || texte[i..fin].Any(char.IsLetter)) break;
            i--;
        }
        // Un guillemet ouvrant va avec le mot qu'il ouvre.
        if (i >= 2 && texte[i - 2] == '«') i -= 2;
        return i;
    }

    /// <summary>La phrase qui contient cette position : son début, et celui de la suivante.</summary>
    public static (int Debut, int Fin) Phrase(string texte, int position)
    {
        var ici = DebutDuMot(texte, position);
        var (debut, fin) = (0, texte.Length);
        for (var i = 0; i < texte.Length - 2; i++)
        {
            if (texte[i] is not ('.' or '?' or '!' or '…') || !char.IsWhiteSpace(texte[i + 1])) continue;
            var suite = i + 2;
            if (char.IsLower(texte[suite]) || Parole.Reconnaissance.EstAbrege(texte[DebutDuMot(texte, i)..(i + 1)])) continue;
            if (suite <= ici) debut = suite; else { fin = suite; break; }
        }
        return (debut, fin);
    }

    /// <summary>Combien de temps chacun a parlé, le plus bavard d'abord.</summary>
    public List<(string Nom, double Secondes, double Part)> TempsDeParole()
    {
        var total = Repliques.Sum(r => Math.Max(0, r.Fin - r.Debut));
        return total <= 0 ? [] : [.. Repliques.GroupBy(r => NomDe(r.Locuteur)).Select(g => (g.Key, S: g.Sum(r => Math.Max(0, r.Fin - r.Debut)))).OrderByDescending(x => x.S).Select(x => (x.Key, x.S, x.S / total))];
    }

    /// <summary>Secondes écoulées depuis la dernière parole.</summary>
    /// <param name="voie">Ne compter que ce qui est venu par là ; null pour tout.</param>
    public double SilenceA(double position, Voie? voie = null) => position - Repliques.Where(r => voie is null || r.Voie == voie).Select(r => r.Fin).DefaultIfEmpty().Max();

    /// <summary>Le texte, réplique après réplique, en réunissant ce qu'une même personne dit à la suite.</summary>
    public IEnumerable<(string Nom, double Debut, string Texte)> Tours()
    {
        Replique? tete = null; var texte = ""; var fin = 0.0;
        foreach (var r in Repliques)
        {
            if (tete is not null && tete.Locuteur == r.Locuteur && r.Debut - fin < 20 && texte.Length < 700) texte += " " + r.Texte;
            else
            {
                if (tete is not null) yield return (NomDe(tete.Locuteur), tete.Debut, texte);
                (tete, texte) = (r, r.Texte);
            }
            fin = r.Fin;
        }
        if (tete is not null) yield return (NomDe(tete.Locuteur), tete.Debut, texte);
    }

    public void Enregistrer()
    {
        Directory.CreateDirectory(Dossier);
        var chemin = Path.Combine(Dossier, NomFichier);
        var provisoire = chemin + ".provisoire";
        File.WriteAllText(provisoire, JsonSerializer.Serialize(this, Options));
        File.Move(provisoire, chemin, true);
    }

    internal void Ecrire(Stream s) => JsonSerializer.Serialize(s, this, Options);

    /// <summary>La réunion lue, ou null si le contenu n'en est pas une, listes manquantes comprises.</summary>
    internal static Reunion? Lire(Stream s)
    {
        try
        {
            var r = JsonSerializer.Deserialize<Reunion>(s, Options);
            return r is { Titre: not null, Invites: not null, Lieu: not null, OrdreDuJour: not null, Notes: not null, Moments: not null, Locuteurs: not null, Repliques: not null }
                && r.Repliques.TrueForAll(x => x is { Texte: not null } && double.IsFinite(x.Debut + x.Fin)) && r.Locuteurs.TrueForAll(l => l is { Nom: not null }) && r.Invites.TrueForAll(i => i is not null) ? r : null;
        }
        catch (JsonException) { return null; }
    }

    /// <summary>La réunion de ce dossier, ou null s'il n'en contient pas de lisible.</summary>
    public static Reunion? Ouvrir(string dossier)
    {
        try
        {
            var r = JsonSerializer.Deserialize<Reunion>(File.ReadAllText(Path.Combine(dossier, NomFichier)), Options);
            if (r is null) return null;
            r.Dossier = dossier;
            return r;
        }
        catch (Exception e) when (e is IOException or JsonException or UnauthorizedAccessException) { return null; }
    }

    /// <summary>Un dossier neuf pour une réunion, nommé par sa date.</summary>
    public static string NouveauDossier(string racine, DateTime date)
    {
        var nom = $"{date:yyyy-MM-dd HH}h{date:mm}";
        var dossier = Path.Combine(racine, nom);
        for (var n = 2; Directory.Exists(dossier); n++) dossier = Path.Combine(racine, $"{nom} ({n})");
        Directory.CreateDirectory(dossier);
        return dossier;
    }

    public static string Heure(double secondes)
    {
        var t = TimeSpan.FromSeconds(Math.Max(0, secondes));
        return t.TotalHours >= 1 ? $"{(int)t.TotalHours}:{t:mm\\:ss}" : $"{t:mm\\:ss}";
    }
}
