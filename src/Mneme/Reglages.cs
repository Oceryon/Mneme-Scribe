using System.IO;
using System.Text.Json;
using Mneme.Parole;

namespace Mneme.Appli;

/// <summary>Où l'application range ses affaires.</summary>
static class Emplacements
{
    /// <summary>Posé par les essais, pour ne toucher ni aux réglages ni aux réunions de la personne.</summary>
    static readonly string? Essai = Environment.GetEnvironmentVariable("MNEME_DONNEES");
    public static string Suffixe => Essai is null ? "" : "." + Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(Essai)))[..8];
    public static string Donnees { get; } = Essai ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Mneme");
    public static string Reunions { get; } = Essai is null ? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "Mnémé Scribe") : Path.Combine(Essai, "reunions");
    public static string Journal => Path.Combine(Donnees, "erreurs.log");
    public static Modeles Modeles { get; } = new(Path.Combine(Donnees, "modeles"));

    public static void Noter(Exception e)
    {
        try
        {
            Directory.CreateDirectory(Donnees);
            if (new FileInfo(Journal) is { Exists: true, Length: > 1_000_000 }) File.Delete(Journal);
            File.AppendAllText(Journal, $"{DateTime.Now:s}\n{e}\n\n");
        }
        catch (Exception x) when (x is IOException or UnauthorizedAccessException) { }
    }

    /// <summary>À la désinstallation : les modèles pèsent 700 Mo et se retéléchargent. Les réunions, elles, restent.</summary>
    public static void EffacerLesModeles()
    {
        foreach (var f in Modeles.Tous)
            foreach (var chemin in (string[])[Modeles.Chemin(f), Modeles.Chemin(f) + ".partiel"])
                try { File.Delete(chemin); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
    }
}

/// <summary>Les réglages, gardés dans reglages.json.</summary>
sealed class Reglages
{
    static readonly JsonSerializerOptions Options = new() { WriteIndented = true, Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping };
    static string Chemin => Path.Combine(Emplacements.Donnees, "reglages.json");
    public static Reglages Actuels { get; } = Lire();

    public string MonNom { get; set; } = "Moi";
    public string? Micro { get; set; }
    public string? Sortie { get; set; }
    public bool SeulAuMicro { get; set; } = true;
    public bool GarderLeSon { get; set; } = true;
    public bool AnnulerLEcho { get; set; } = true;
    public string Theme { get; set; } = "windows";
    public double TailleDuTexte { get; set; } = 15;
    public bool ChercherLesVersions { get; set; } = true;
    /// <summary>Une ligne par terme : « ce qui est entendu = ce qu'il faut écrire ».</summary>
    public string Corrections { get; set; } = "";
    public string? DossierDesReunions { get; set; }

    [System.Text.Json.Serialization.JsonIgnore] public string Dossier => DossierDesReunions ?? Emplacements.Reunions;

    public IReadOnlyList<(string, string)> ListeDesCorrections() =>
        [.. Corrections.Split('\n').Select(l => l.Split('=', 2)).Where(p => p.Length == 2 && p[0].Trim().Length > 0).Select(p => (p[0].Trim(), p[1].Trim()))];

    static Reglages Lire()
    {
        try { return JsonSerializer.Deserialize<Reglages>(File.ReadAllText(Chemin)) ?? new(); }
        catch (Exception e) when (e is IOException or JsonException or UnauthorizedAccessException) { return new(); }
    }

    public void Enregistrer()
    {
        try
        {
            Directory.CreateDirectory(Emplacements.Donnees);
            File.WriteAllText(Chemin + ".provisoire", JsonSerializer.Serialize(this, Options));
            File.Move(Chemin + ".provisoire", Chemin, true);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { Emplacements.Noter(e); }
    }
}
