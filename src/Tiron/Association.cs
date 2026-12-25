using System.IO;
using Microsoft.Win32;

namespace Tiron.Appli;

/// <summary>Les fichiers « .tiron », venus du téléphone ou d'un autre PC, s'ouvrent dans Tiron d'un double-clic.</summary>
static class Association
{
    const string Classes = @"Software\Classes", Genre = "Tiron.Transcription";
    static string Depot => Path.Combine(Emplacements.Donnees, "a-ouvrir.txt");

    public static void Poser()
    {
        try
        {
            using (var c = Registry.CurrentUser.CreateSubKey($@"{Classes}\{Genre}"))
            {
                c.SetValue(null, "Transcription de Tiron");
                using var icone = c.CreateSubKey("DefaultIcon"); icone.SetValue(null, $"\"{Environment.ProcessPath}\",0");
                using var ouvrir = c.CreateSubKey(@"shell\open\command"); ouvrir.SetValue(null, $"\"{Environment.ProcessPath}\" \"%1\"");
            }
            using var e = Registry.CurrentUser.CreateSubKey($@"{Classes}\{Reunions.Paquet.Extension}"); e.SetValue(null, Genre);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or System.Security.SecurityException) { Emplacements.Noter(e); }
    }

    public static void Retirer()
    {
        try
        {
            Registry.CurrentUser.DeleteSubKeyTree($@"{Classes}\{Genre}", false);
            Registry.CurrentUser.DeleteSubKeyTree($@"{Classes}\{Reunions.Paquet.Extension}", false);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or System.Security.SecurityException) { Emplacements.Noter(e); }
    }

    /// <summary>Tiron est déjà ouvert : ce fichier est pour lui.</summary>
    public static void Confier(string chemin)
    {
        try { Directory.CreateDirectory(Emplacements.Donnees); File.WriteAllText(Depot, chemin); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { Emplacements.Noter(e); }
    }

    public static string? Reprendre()
    {
        try
        {
            if (!File.Exists(Depot)) return null;
            var chemin = File.ReadAllText(Depot);
            File.Delete(Depot);
            return File.Exists(chemin) ? chemin : null;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return null; }
    }
}
