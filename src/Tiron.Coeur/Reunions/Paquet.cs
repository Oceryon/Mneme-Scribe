using System.IO.Compression;
using System.Text.RegularExpressions;

namespace Tiron.Reunions;

/// <summary>
/// Une transcription en un seul fichier, pour passer du téléphone au PC ou l'inverse : une archive ZIP qui contient le texte
/// et, si on le veut, le son. Un fichier reçu peut venir de n'importe qui : rien n'en est cru sur parole.
/// </summary>
public static partial class Paquet
{
    public const string Extension = ".tiron";
    const long TexteMaximal = 60_000_000, SonMaximal = 4_000_000_000;

    [GeneratedRegex(@"^(enregistrement|original)\.[a-z0-9]{2,5}$")] private static partial Regex NomDeSon();

    public static bool EnEstUn(string chemin) => Path.GetExtension(chemin).Equals(Extension, StringComparison.OrdinalIgnoreCase);

    public static void Ecrire(Reunion r, string chemin, bool avecSon = true)
    {
        var copie = r.Copie();
        var son = avecSon ? r.CheminAudio : null;
        // Le chemin d'un fichier d'origine dirait le nom du compte et des dossiers de la personne.
        copie.Audio = son is null ? null : (r.SonDeTiron ? "enregistrement" : "original") + Path.GetExtension(son).ToLowerInvariant();
        copie.EnCours = false;
        var provisoire = chemin + ".provisoire";
        try
        {
            using (var zip = ZipFile.Open(provisoire, File.Exists(provisoire) ? ZipArchiveMode.Update : ZipArchiveMode.Create))
            {
                foreach (var e in zip.Mode == ZipArchiveMode.Update ? zip.Entries.ToList() : []) e.Delete();
                using (var s = zip.CreateEntry(Reunion.NomFichier).Open()) copie.Ecrire(s);
                // Déjà compressé : recommencer ne ferait que prendre du temps.
                if (son is not null) zip.CreateEntryFromFile(son, copie.Audio!, CompressionLevel.NoCompression);
            }
            File.Move(provisoire, chemin, true);
        }
        catch { try { File.Delete(provisoire); } catch (IOException) { } throw; }
    }

    /// <summary>Range la transcription reçue dans un dossier neuf.</summary>
    /// <exception cref="InvalidDataException">Ce n'est pas une transcription de Tiron, ou elle est abîmée.</exception>
    public static Reunion Ouvrir(string chemin, string racine)
    {
        using var zip = ZipFile.OpenRead(chemin);
        var texte = zip.GetEntry(Reunion.NomFichier) ?? throw new InvalidDataException("Ce fichier ne contient pas de transcription.");
        using var memoire = new MemoryStream();
        Copier(texte, memoire, TexteMaximal);
        memoire.Position = 0;
        var r = Reunion.Lire(memoire) ?? throw new InvalidDataException("La transcription est illisible.");
        var son = r.Audio is { } a && NomDeSon().IsMatch(a) ? zip.GetEntry(a) : null;
        (r.Audio, r.EnCours) = (son?.Name, false);
        if (r.Date.Year is < 1980 or > 2200) r.Date = DateTime.Now;
        r.Dossier = Reunion.NouveauDossier(racine, r.Date);
        try
        {
            if (son is not null) using (var f = File.Create(Path.Combine(r.Dossier, r.Audio!))) Copier(son, f, SonMaximal);
            r.Enregistrer();
            return r;
        }
        catch { try { Directory.Delete(r.Dossier, true); } catch (IOException) { } throw; }
    }

    /// <summary>La taille annoncée par l'archive peut mentir : c'est ce qui en sort que l'on compte.</summary>
    static void Copier(ZipArchiveEntry e, Stream vers, long maximum)
    {
        using var s = e.Open();
        var t = new byte[1 << 16]; var total = 0L;
        for (int n; (n = s.Read(t)) > 0; vers.Write(t, 0, n))
            if ((total += n) > maximum) throw new InvalidDataException("Ce fichier est anormalement gros.");
    }
}
