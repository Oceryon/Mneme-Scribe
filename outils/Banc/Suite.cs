using System.Diagnostics;
using Tiron.Audio;
using Tiron.Parole;
using Tiron.Reunions;
using NAudio.CoreAudioApi;
using NAudio.Wave;

namespace Tiron.Banc;

static class Suite
{
    /// <summary>Le téléchargement du premier lancement, reprise et empreintes comprises.</summary>
    public static async Task<int> Modeles(string dossier)
    {
        var m = new Modeles(dossier); var chrono = Stopwatch.StartNew(); var manque = m.Manque;
        await m.TelechargerAsync(null, default);
        Console.WriteLine($"{manque / 1e6:0} Mo reçus et vérifiés en {chrono.Elapsed.TotalSeconds:0} s dans {m.Dossier}");
        return m.Prets ? 0 : 1;
    }

    /// <summary>Compte ce qui est lu dans un agenda, trente jours en arrière (ou le nombre donné) et trente en avant : rien de son contenu ne s'affiche.</summary>
    public static async Task<int> Agenda(string? adresse)
    {
        var jours = int.TryParse(adresse, out var j) ? j : 30;
        if (j > 0) adresse = null;
        var (debut, fin, chrono) = (DateTime.Today.AddDays(-jours), DateTime.Today.AddDays(30), Stopwatch.StartNew());
        var lus = adresse is null ? await Tiron.Agenda.Outlook.LireAsync(debut, fin) : await Tiron.Agenda.Ics.LireAsync(Tiron.Agenda.Ics.Adresse(adresse)!, debut, fin);
        if (lus is null) { Console.WriteLine("Outlook classique est fermé ou absent."); return 1; }
        Console.WriteLine($"{lus.Count} rendez-vous en {chrono.ElapsedMilliseconds} ms : {lus.Count(r => r.JourneeEntiere)} sur la journée, {lus.Count(r => r.Invites.Count > 0)} avec invités ({lus.Sum(r => r.Invites.Count)} en tout), {lus.Count(r => r.Lieu.Length > 0)} avec lieu, {lus.Count(r => r.Description.Length > 0)} avec description, {lus.Count(r => r.Ecarte)} écartés, {lus.Count(r => r.Debut < debut || r.Debut >= fin)} commencés hors période, {lus.Count(r => r.Titre.Length == 0)} sans titre");
        foreach (var h in lus.Where(r => !r.JourneeEntiere).GroupBy(r => r.Debut.Hour).OrderBy(g => g.Key)) Console.Write($"{h.Key}h:{h.Count()} ");
        Console.WriteLine();
        return 0;
    }

    /// <summary>La chaîne complète de l'application, sur un fichier.</summary>
    public static int Fichier(string modeles, string fichier)
    {
        var chrono = Stopwatch.StartNew();
        using var s = new Session(new Modeles(modeles), new Reunion { Titre = "Banc" }, [Voie.Fichier], new Reglage(null), apercus: false);
        var pret = chrono.Elapsed;
        foreach (var bloc in Audio.Fichier.Lire(fichier)) { s.Recevoir(Voie.Fichier, bloc); s.AttendreLaPlace(default); }
        s.Terminer();
        foreach (var r in s.Reunion.Repliques) Console.WriteLine($"{Reunion.Heure(r.Debut)}-{Reunion.Heure(r.Fin)} [{r.Locuteur}] {r.Texte}");
        Console.WriteLine($"-- {s.Reunion.Duree:0} s de son en {(chrono.Elapsed - pret).TotalSeconds:0.0} s (chargement {pret.TotalSeconds:0.0} s), {s.Reunion.Locuteurs.Count} voix, mémoire {Process.GetCurrentProcess().PeakWorkingSet64 / 1e6:0} Mo");
        return 0;
    }

    /// <summary>
    /// Le direct, pour de vrai : joue le fichier sur une sortie audio (nom ou début de nom), capte ce que cette sortie joue, et chronomètre.
    /// </summary>
    public static int Direct(string modeles, string fichier, string sortie)
    {
        using var enumerateur = new MMDeviceEnumerator();
        var p = enumerateur.EnumerateAudioEndPoints(DataFlow.Render, DeviceState.Active).ToList();
        foreach (var x in p) Console.WriteLine($"sortie : {x.FriendlyName}");
        if (p.Find(x => x.FriendlyName.Contains(sortie, StringComparison.OrdinalIgnoreCase)) is not { } cible) return 1;
        using (var defaut = enumerateur.GetDefaultAudioEndpoint(DataFlow.Render, Role.Multimedia))
            if (defaut.ID == cible.ID) { Console.WriteLine("C'est la sortie par défaut, donc celle qu'on écoute : essai refusé."); return 1; }
        // Muette pour les oreilles seulement : Windows capte le son avant le volume de la sortie.
        var muette = cible.AudioEndpointVolume.Mute;
        cible.AudioEndpointVolume.Mute = true;
        try { return Capter(modeles, fichier, cible); }
        finally { cible.AudioEndpointVolume.Mute = muette; }
    }

    /// <summary>
    /// Une écoute comme sur le téléphone, à la vitesse de la parole, et le temps de processeur qu'elle prend.
    /// La batterie d'un téléphone ne se mesure pas d'ici ; ce temps dit seulement quel travail on lui épargne.
    /// </summary>
    public static int Economie(string modeles, string fichier, string mode, int fils)
    {
        var racine = Directory.CreateTempSubdirectory("tiron-economie-").FullName;
        try
        {
            var blocs = Audio.Fichier.Lire(fichier).SelectMany(b => b.Chunk(1600)).ToList();
            using var e = Ecoute.DuMicro(new Modeles(modeles), new(null, Repos: 3, Fils: fils), racine, true, DateTime.Now, plusTard: mode == "plus-tard");
            e.Apercus = mode == "regarde";
            e.DemarrerAsync().Wait();
            var apercus = 0; e.Change += () => { if (e.Apercu.Length > 0) apercus++; };
            var (chrono, debut, rendus) = (Stopwatch.StartNew(), Process.GetCurrentProcess().TotalProcessorTime, 0L);
            foreach (var b in blocs)
            {
                e.Recevoir(b); rendus += b.Length;
                var avance = rendus / 16.0 - chrono.ElapsedMilliseconds;
                if (avance > 1 && mode != "fichier") Thread.Sleep((int)avance);
            }
            while (e.Attente > 0 || e.Reunion.Repliques.Count == 0 && mode == "fichier") Thread.Sleep(20);
            var temps = chrono.Elapsed.TotalSeconds;
            var travail = (Process.GetCurrentProcess().TotalProcessorTime - debut).TotalSeconds;
            e.TerminerAsync().Wait();
            var texte = string.Join(" ", e.Reunion.Repliques.Select(r => r.Texte));
            Console.WriteLine($"{mode}{(fils > 0 ? $", {fils} cœurs" : "")}, {temps:0.0} s d'horloge : {travail:0.0} s de processeur pour {rendus / 16000.0:0} s de son, soit {travail / (rendus / 16000.0):0.000} par seconde ; {apercus} aperçus, {texte.Split(' ', StringSplitOptions.RemoveEmptyEntries).Length} mots, empreinte {Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(texte)))[..12]}");
            return 0;
        }
        finally { Directory.Delete(racine, true); }
    }

    static int Capter(string modeles, string fichier, MMDevice cible)
    {
        var bande = Path.Combine(Path.GetTempPath(), "tiron-banc.wav");
        using var s = new Session(new Modeles(modeles), new Reunion { Titre = "Banc" }, [Voie.Ordinateur], new Reglage(null), File.Create(bande));
        using var prise = new Captation(true, cible.ID);
        var chrono = Stopwatch.StartNew(); var retards = new List<double>(); var apercus = 0;
        s.Apercu += (_, t) => { if (t.Length > 0 && ++apercus % 4 == 1) Console.WriteLine($"   {chrono.Elapsed.TotalSeconds:0.0} … {t}"); };
        s.Ajoutee += r => { retards.Add(chrono.Elapsed.TotalSeconds - r.Fin); Console.WriteLine($"{chrono.Elapsed.TotalSeconds:0.0} [{r.Debut:0.0}-{r.Fin:0.0}] {r.Texte}"); };
        prise.Echantillons += e => s.Recevoir(Voie.Ordinateur, e);
        prise.PeripheriqueChange += n => Console.WriteLine($"écoute : {n}");
        prise.Demarrer();
        var debut = Process.GetCurrentProcess().TotalProcessorTime;
        using (var sonore = new WasapiPlayerBuilder().WithDevice(cible).WithSharedMode().Build())
        using (var lecteur = new MediaFoundationReader(fichier))
        {
            sonore.Init(lecteur); sonore.Play();
            while (sonore.PlaybackState == PlaybackState.Playing) Thread.Sleep(100);
        }
        // Plus rien n'est joué : Windows n'envoie plus rien, et la dernière phrase doit pourtant finir.
        Thread.Sleep(2500);
        var processeur = (Process.GetCurrentProcess().TotalProcessorTime - debut).TotalSeconds / chrono.Elapsed.TotalSeconds;
        var position = s.Position; var temps = chrono.Elapsed.TotalSeconds;
        prise.Dispose(); s.Terminer();
        Console.WriteLine($"-- flux {position:0.0} s pour {temps:0.0} s d'horloge, texte définitif {retards.DefaultIfEmpty().Average():0.0} s après la fin du passage (au pire {retards.DefaultIfEmpty().Max():0.0}), {apercus} aperçus, processeur {100 * processeur / Environment.ProcessorCount:0} %");
        return 0;
    }

    /// <summary>
    /// Mesure du rangement des voix. Le dossier contient des extraits nommés « personne_numero.wav », lus ici dans un ordre
    /// mêlé comme une conversation à cinq. Rend la part du temps attribuée à la bonne personne, en direct puis à la fin.
    /// </summary>
    public static int Voix(string modele, string dossier)
    {
        using var e = new Empreintes(new Modeles(modele));
        var tout = Directory.GetFiles(dossier, "*.wav").AsParallel().AsOrdered().Select(f => (Qui: Path.GetFileName(f).Split('_')[0], Son: Audio.Fichier.Lire(f).SelectMany(x => x).ToArray())).ToList();
        // Des passages de durées variées, courtes surtout : c'est là que l'on se trompe.
        double[] durees = [1.0, 1.5, 2.2, 3, 4, 6, 9];
        var hasard = new Random(7);
        var pieces = tout.Select(x => { var d = durees[hasard.Next(durees.Length)]; var n = Math.Min(x.Son.Length, (int)(d * 16000)); return (x.Qui, Duree: n / 16000.0, E: e.Calculer(x.Son[..n])); }).ToList();
        var (memes, autres) = (new List<float>(), new List<float>());
        for (var i = 0; i < pieces.Count; i++) for (var j = 0; j < i; j++) if (pieces[i].Duree >= 2 && pieces[j].Duree >= 2)
            (pieces[i].Qui == pieces[j].Qui ? memes : autres).Add(Regroupement.Ressemblance(pieces[i].E, pieces[j].E));
        memes.Sort(); autres.Sort();
        Console.WriteLine($"même voix : 5 % sous {memes[memes.Count / 20]:0.00}, médiane {memes[memes.Count / 2]:0.00} | voix différentes : médiane {autres[autres.Count / 2]:0.00}, 5 % au-dessus de {autres[autres.Count * 19 / 20]:0.00}, 1 % au-dessus de {autres[autres.Count * 99 / 100]:0.00}");
        var gens = pieces.Select(p => p.Qui).Distinct().ToArray();
        foreach (var seuil in new[] { 0.25f, 0.3f, 0.35f, 0.4f, 0.45f, 0.5f, 0.55f, 0.6f })
        {
            var (direct, fin, voixTrouvees, tours) = (0.0, 0.0, 0.0, 40);
            for (var t = 0; t < tours; t++)
            {
                var h = new Random(t); h.Shuffle(gens);
                var salle = gens.Take(2 + t % 4).ToHashSet();
                var fil = pieces.Where(p => salle.Contains(p.Qui)).ToArray(); h.Shuffle(fil); fil = [.. fil.Take(60)];
                var r = new Regroupement(seuil);
                var enDirect = fil.Select(p => r.Ajouter(p.E, p.Duree)).ToArray();
                direct += Juste(fil.Select(p => (p.Qui, p.Duree)).ToArray(), enDirect);
                var ala = r.Reprendre(); fin += Juste(fil.Select(p => (p.Qui, p.Duree)).ToArray(), ala);
                voixTrouvees += Math.Abs(ala.Distinct().Count() - salle.Count);
            }
            Console.WriteLine($"seuil {seuil:0.00} : direct {100 * direct / tours:0.0} %, fin {100 * fin / tours:0.0} %, écart moyen sur le nombre de voix {voixTrouvees / tours:0.0}");
        }
        return 0;
    }

    // Chaque voix trouvée est associée à une personne au plus, la mieux servie d'abord.
    static double Juste((string Qui, double Duree)[] vrai, int[] trouve)
    {
        var paires = vrai.Zip(trouve).GroupBy(x => (x.First.Qui, x.Second)).Select(g => (g.Key, S: g.Sum(x => x.First.Duree))).OrderByDescending(x => x.S);
        var (gens, voix, bon) = (new HashSet<string>(), new HashSet<int>(), 0.0);
        foreach (var (k, s) in paires) if (!gens.Contains(k.Qui) && !voix.Contains(k.Second)) { gens.Add(k.Qui); voix.Add(k.Second); bon += s; }
        return bon / vrai.Sum(v => v.Duree);
    }
}
