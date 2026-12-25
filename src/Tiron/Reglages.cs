using System.IO;
using System.Security.Cryptography;
using System.Text.Json;
using Tiron.Parole;

namespace Tiron.Appli;

/// <summary>Où l'application range ses affaires.</summary>
static class Emplacements
{
    /// <summary>Posé par les essais, pour ne toucher ni aux réglages ni aux réunions de la personne.</summary>
    static readonly string? Essai = Environment.GetEnvironmentVariable("TIRON_DONNEES");
    public static string Suffixe => Essai is null ? "" : "." + Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(Essai)))[..8];
    public static string Donnees { get; } = Essai ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Oceryon", "Tiron"); // Pas « Tiron » seul : c'est le dossier de l'installateur, effacé à la désinstallation.
    public static string Reunions { get; } = Essai is null ? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "Tiron") : Path.Combine(Essai, "reunions");
    public static string Journal => Path.Combine(Donnees, "erreurs.log");
    public static Modeles Modeles { get; } = new(Path.Combine(Donnees, "modeles"));

    /// <summary>Tiron s'est appelé Mnémé Scribe : au premier lancement, ce que l'ancien nom avait rangé change de dossier.</summary>
    public static void ReprendreMneme()
    {
        if (Essai is not null || Directory.Exists(Donnees)) return;
        var restees = Reprendre(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Mneme"), Donnees,
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "Mnémé Scribe"), Reunions);
        if (restees is not null && Reglages.Actuels.DossierDesReunions is null) { Reglages.Actuels.DossierDesReunions = restees; Reglages.Actuels.Enregistrer(); }
        try { Veille.ReprendreMneme(); } catch (Exception e) when (e is IOException or UnauthorizedAccessException or System.Security.SecurityException) { Noter(e); }
    }

    /// <summary>Rend l'ancien dossier des réunions s'il n'a pas pu changer de place : il faut alors continuer à s'en servir.</summary>
    internal static string? Reprendre(string anciennesDonnees, string donnees, string anciennesReunions, string reunions)
    {
        Deplacer(anciennesDonnees, donnees);
        return Deplacer(anciennesReunions, reunions) ? null : anciennesReunions;

        static bool Deplacer(string de, string vers)
        {
            if (!Directory.Exists(de)) return true;
            if (Directory.Exists(vers)) return false;
            try { Directory.CreateDirectory(Path.GetDirectoryName(vers)!); Directory.Move(de, vers); return true; }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { Noter(e); return false; }
        }
    }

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
    /// <summary>Rester près de l'horloge et proposer de transcrire les réunions qui commencent.</summary>
    public bool Proposer { get; set; }
    public bool RetraitExplique { get; set; }
    /// <summary>Au-delà de ce nombre de jours, un enregistrement audio va à la Corbeille ; 0 pour les garder.</summary>
    public int JoursDuSon { get; set; }
    /// <summary>Une écoute oubliée se termine seule après ce nombre de minutes sans un mot ; 0 pour ne jamais le faire.</summary>
    public int MinutesAvantLaFin { get; set; } = 60;
    /// <summary>Proposer aussi quand un logiciel de réunion ouvre le micro, sauf pour ceux que la personne a écartés.</summary>
    public bool ProposerSurAppel { get; set; } = true;
    public List<string> AppelsEcartes { get; set; } = [];
    public bool TerminerAvecLAppel { get; set; } = true;
    /// <summary>La consigne mise devant le texte copié pour un compte rendu ; null pour celle d'origine.</summary>
    public string? Consigne { get; set; }
    /// <summary>Place des fenêtres : gauche, haut, largeur, hauteur, et 1 si elle remplit l'écran.</summary>
    public double[]? Fenetre { get; set; }
    public double[]? SousTitres { get; set; }
    public double TailleDesSousTitres { get; set; } = 25;
    public bool LireOutlook { get; set; } = true;
    /// <summary>Adresses des agendas en ligne, chiffrées pour ce compte Windows : qui en a une peut lire l'agenda.</summary>
    public string? AgendasProteges { get; set; }

    [System.Text.Json.Serialization.JsonIgnore] public IReadOnlyList<string> Agendas
    {
        get
        {
            if (AgendasProteges is null) return [];
            try { return System.Text.Encoding.UTF8.GetString(ProtectedData.Unprotect(Convert.FromBase64String(AgendasProteges), null, DataProtectionScope.CurrentUser)).Split('\n'); }
            // Réglages repris d'un autre PC ou d'un autre compte : les adresses sont à redonner.
            catch (Exception e) when (e is CryptographicException or FormatException) { return []; }
        }
        set => AgendasProteges = value.Count == 0 ? null : Convert.ToBase64String(ProtectedData.Protect(System.Text.Encoding.UTF8.GetBytes(string.Join('\n', value)), null, DataProtectionScope.CurrentUser));
    }

    [System.Text.Json.Serialization.JsonIgnore] public string Dossier => DossierDesReunions ?? Emplacements.Reunions;

    public IReadOnlyList<(string, string)> ListeDesCorrections() =>
        [.. Corrections.Split('\n').Select(l => l.Split('=', 2)).Where(p => p.Length == 2 && p[0].Trim().Length > 0).Select(p => (p[0].Trim(), p[1].Trim()))];

    /// <summary>Retient une correction ; une autre pour le même terme est remplacée.</summary>
    public void Apprendre(string entendu, string ecrit)
    {
        var autres = Corrections.Split('\n').Where(l => l.Trim().Length > 0 && !l.Split('=', 2)[0].Trim().Equals(entendu, StringComparison.CurrentCultureIgnoreCase));
        Corrections = string.Join('\n', autres.Append($"{entendu} = {ecrit}"));
        Enregistrer();
    }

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
