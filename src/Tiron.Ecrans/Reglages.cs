using System.Text.Encodings.Web;
using System.Text.Json;

namespace Tiron.Ecrans;

public sealed class Reglages
{
    static readonly JsonSerializerOptions Options = new() { WriteIndented = true, Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };
    string _chemin = "";

    public bool GarderLeSon { get; set; } = true;
    /// <summary>Pendant l'écoute, n'enregistrer que le son ; écrire une fois le téléphone branché.</summary>
    public bool EcrirePlusTard { get; set; }
    /// <summary>Une ligne par terme : « ce qui est entendu = ce qu'il faut écrire ».</summary>
    public string Corrections { get; set; } = "";
    public string? Consigne { get; set; }
    /// <summary>auto, clair ou sombre.</summary>
    public string Theme { get; set; } = "auto";
    public bool ChercherLesVersions { get; set; } = true;
    /// <summary>La version que ce téléphone a refusé d'installer sans confirmation.</summary>
    public string? AConfirmer { get; set; }
    /// <summary>Celle de la dernière ouverture.</summary>
    public string? DerniereVersion { get; set; }
    /// <summary>On a déjà proposé à la personne que Tiron s'installe seul.</summary>
    public bool MiseAJourProposee { get; set; }
    public bool Prevenu { get; set; }

    public static Reglages Lire(string chemin)
    {
        Reglages? r = null;
        try { r = JsonSerializer.Deserialize<Reglages>(File.ReadAllText(chemin)); } catch (Exception e) when (e is IOException or JsonException or UnauthorizedAccessException) { }
        r ??= new();
        r._chemin = chemin;
        return r;
    }

    public void Enregistrer()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(_chemin)!);
        File.WriteAllText(_chemin + ".provisoire", JsonSerializer.Serialize(this, Options));
        File.Move(_chemin + ".provisoire", _chemin, true);
    }
}
