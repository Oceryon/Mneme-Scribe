using System.IO;
using Microsoft.VisualBasic.FileIO;
using Tiron.Reunions;

namespace Tiron.Appli;

/// <summary>Envoie à la Corbeille les enregistrements audio trop vieux, si la personne a fixé un délai. Le texte reste.</summary>
static class Menage
{
    /// <summary>Vrai si cet enregistrement a dépassé le délai. Le fichier d'origine d'une transcription de fichier n'est pas à nous.</summary>
    public static bool Concerne(Reunion r, int jours, DateTime maintenant) =>
        jours > 0 && !r.EnCours && r.Audio?.StartsWith("enregistrement.", StringComparison.Ordinal) == true && r.CheminAudio is not null && r.Date.AddDays(jours) < maintenant;

    public static int Compter(string racine, int jours) => jours <= 0 || !Directory.Exists(racine) ? 0
        : Directory.EnumerateDirectories(racine).Select(Reunion.Ouvrir).Count(r => r is not null && Concerne(r, jours, DateTime.Now));

    public static void Faire(Reunion r)
    {
        try
        {
            FileSystem.DeleteFile(r.CheminAudio!, UIOption.OnlyErrorDialogs, RecycleOption.SendToRecycleBin);
            r.Audio = null;
            r.Enregistrer();
        }
        // Un enregistrement en cours d'écoute ou un disque débranché : ce sera pour la prochaine fois.
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or OperationCanceledException) { Emplacements.Noter(e); }
    }
}
