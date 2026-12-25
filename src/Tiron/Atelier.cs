using System.IO;
using Microsoft.VisualBasic.FileIO;
using Tiron.Audio;
using Tiron.Reunions;

namespace Tiron.Appli;

/// <summary>Réunit ou sépare des transcriptions sur le disque. Les originales vont à la Corbeille, une fois les nouvelles écrites en entier.</summary>
static class Atelier
{
    public static Reunion Reunir(string racine, Reunion a, Reunion b, IProgress<double> avance, CancellationToken arret)
    {
        var (premiere, seconde) = a.Date <= b.Date ? (a, b) : (b, a);
        return Remplacer(racine, [a, b], [(Assemblage.Reunir(premiere, seconde), [new(premiere.CheminAudio, 0, premiere.Duree), new(seconde.CheminAudio, 0, seconde.Duree)])], avance, arret)[0];
    }

    public static List<Reunion> Separer(string racine, Reunion r, (Reunion Avant, Reunion Apres, double Instant) x, IProgress<double> avance, CancellationToken arret) =>
        Remplacer(racine, [r], [(x.Avant, [new(r.CheminAudio, 0, x.Instant)]), (x.Apres, [new(r.CheminAudio, x.Instant, x.Apres.Duree)])], avance, arret);

    static List<Reunion> Remplacer(string racine, Reunion[] anciennes, (Reunion Reunion, Morceau[] Son)[] neuves, IProgress<double> avance, CancellationToken arret)
    {
        var faits = new List<string>();
        try
        {
            for (var i = 0; i < neuves.Length; i++)
            {
                var (r, son) = neuves[i];
                r.Dossier = Reunion.NouveauDossier(racine, r.Date);
                faits.Add(r.Dossier);
                var rang = i;
                if (son.Any(m => m.Chemin is not null))
                    r.Audio = Path.GetFileName(Fichier.Assembler(son, Path.Combine(r.Dossier, "enregistrement.wav"), new Suite(p => avance.Report((rang + p) / neuves.Length)), arret));
                arret.ThrowIfCancellationRequested();
                r.Enregistrer();
            }
        }
        catch
        {
            // Rien n'a changé pour la personne : seuls s'effacent les dossiers que l'on vient de créer.
            foreach (var d in faits) try { Directory.Delete(d, true); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { Emplacements.Noter(e); }
            throw;
        }
        foreach (var r in anciennes)
            // Mieux vaut une transcription en double qu'une de perdue.
            try { FileSystem.DeleteDirectory(r.Dossier, UIOption.OnlyErrorDialogs, RecycleOption.SendToRecycleBin); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException or OperationCanceledException) { Emplacements.Noter(e); }
        return [.. neuves.Select(n => n.Reunion)];
    }

    sealed class Suite(Action<double> dire) : IProgress<double> { public void Report(double x) => dire(x); }
}
