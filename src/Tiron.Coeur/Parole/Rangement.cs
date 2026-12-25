using System.Collections.Concurrent;
using Tiron.Reunions;

namespace Tiron.Parole;

/// <summary>Refait le rangement des voix d'une transcription finie, d'après son enregistrement, quand on sait combien de personnes parlaient.</summary>
public static class Rangement
{
    /// <summary>Huit secondes suffisent à reconnaître une voix, et le reste ne ferait qu'attendre.</summary>
    const double Assez = 8;

    /// <summary>La personne seule devant son micro est connue d'avance : elle n'est pas à chercher.</summary>
    public static bool ConnaitMoi(Reunion r) => r.Repliques.Exists(EstMoi);
    static bool EstMoi(Replique r) => r.Voie == Voie.Micro && r.Locuteur == 0;

    /// <summary>À qui serait chaque réplique, sans rien changer encore.</summary>
    /// <param name="nombre">Combien de personnes ont parlé, « moi » compris.</param>
    public static List<(Replique Replique, int Groupe)> Chercher(Modeles modeles, IReadOnlyList<Replique> repliques, string audio, bool deuxVoies, int nombre, IProgress<double>? avance, CancellationToken arret)
    {
        var aRanger = repliques.Where(r => !EstMoi(r)).ToList();
        if (repliques.Count > aRanger.Count) nombre--;
        if (aRanger.Count == 0 || nombre < 1) return [];
        var passages = new (float[] Empreinte, double Duree)[aRanger.Count];
        var voies = deuxVoies ? aRanger.GroupBy(r => r.Voie == Voie.Micro ? 0 : 1).Select(g => ((int?)g.Key, g.ToList())).ToList() : [(null, aRanger)];
        var rang = aRanger.Select((r, i) => (r, i)).ToDictionary(x => x.r, x => x.i);
        var fait = 0;
        try
        {
            foreach (var (canal, les) in voies)
                // Un moteur par fil, et rien de lu d'avance : une longue réunion ne tient jamais entière en mémoire.
                Parallel.ForEach(Partitioner.Create(Extraits(les, Audio.Fichier.Lire(audio, canal)), EnumerablePartitionerOptions.NoBuffering),
                    new ParallelOptions { MaxDegreeOfParallelism = Math.Clamp(Environment.ProcessorCount / 3, 1, 4), CancellationToken = arret },
                    () => new Empreintes(modeles),
                    (x, _, moteur) =>
                    {
                        var (r, son) = x;
                        // Une demi-seconde au moins, quitte à la compléter de silence : le modèle n'accepte pas moins.
                        passages[rang[r]] = (moteur.Calculer(son.Length >= 8000 ? son : [.. son, .. new float[8000 - son.Length]]), son.Length / 16000.0);
                        avance?.Report(Interlocked.Increment(ref fait) / (double)aRanger.Count);
                        return moteur;
                    },
                    moteur => moteur.Dispose());
        }
        // La première erreur suffit, telle qu'elle est : fichier illisible, ou travail annulé.
        catch (AggregateException e) { System.Runtime.ExceptionServices.ExceptionDispatchInfo.Throw(e.Flatten().InnerExceptions[0]); }
        var places = Regroupement.EnGroupes(passages, nombre);
        return [.. aRanger.Select((r, i) => (r, places[i]))];
    }

    /// <summary>Découpe le son de chaque réplique en ne lisant le fichier qu'une fois, sans jamais le garder entier.</summary>
    internal static IEnumerable<(Replique, float[])> Extraits(IEnumerable<Replique> repliques, IEnumerable<float[]> son)
    {
        var attendues = new Queue<Replique>(repliques.OrderBy(r => r.Debut));
        var ouvertes = new List<(Replique R, List<float> Son)>();
        var t = 0L;
        foreach (var bloc in son)
        {
            var fin = t + bloc.Length;
            while (attendues.TryPeek(out var r) && r.Debut * 16000 < fin) ouvertes.Add((attendues.Dequeue(), []));
            for (var i = ouvertes.Count - 1; i >= 0; i--)
            {
                var (r, s) = ouvertes[i];
                var limite = (long)(Math.Min(r.Fin, r.Debut + Assez) * 16000);
                var de = (int)Math.Clamp((long)(r.Debut * 16000) - t, 0, bloc.Length);
                var a = (int)Math.Clamp(limite - t, de, bloc.Length);
                s.AddRange(bloc.AsSpan(de, a - de));
                if (limite <= fin) { ouvertes.RemoveAt(i); yield return (r, [.. s]); }
            }
            t = fin;
            if (attendues.Count + ouvertes.Count == 0) yield break;
        }
        // Le texte dépasse parfois un peu la fin du son.
        foreach (var (r, s) in ouvertes) yield return (r, [.. s]);
        foreach (var r in attendues) yield return (r, []);
    }

    /// <summary>
    /// Donne à chaque groupe la personne qu'on y entendait le plus, pour que les noms déjà saisis restent, ou une nouvelle.
    /// Ce qui a été attribué à la main ne bouge pas.
    /// </summary>
    public static void Appliquer(Reunion reunion, IReadOnlyList<(Replique Replique, int Groupe)> places)
    {
        var pris = new HashSet<int>();
        foreach (var g in places.GroupBy(p => p.Groupe).OrderByDescending(g => g.Sum(p => Duree(p.Replique))).ToList())
        {
            var ancien = g.GroupBy(p => p.Replique.Locuteur).Where(a => !pris.Contains(a.Key)).OrderByDescending(a => a.Sum(p => Duree(p.Replique))).FirstOrDefault()?.Key;
            var id = ancien ?? Assemblage.Nouveau(reunion);
            pris.Add(id);
            foreach (var (r, _) in g.ToList()) if (!r.Fige) r.Locuteur = id;
        }
        // Un nom que la personne a écrit reste disponible, même s'il n'a plus de phrase.
        reunion.Locuteurs.RemoveAll(l => l.Nom.StartsWith("Personne ", StringComparison.Ordinal) && !reunion.Repliques.Exists(r => r.Locuteur == l.Id));

        static double Duree(Replique r) => Math.Max(0.1, r.Fin - r.Debut);
    }
}
