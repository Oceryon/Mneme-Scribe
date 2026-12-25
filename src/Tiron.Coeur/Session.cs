using System.Collections.Concurrent;
using System.Diagnostics;
using Tiron.Parole;
using Tiron.Reunions;
using NAudio.Wave;

namespace Tiron;

/// <summary>Ce qui règle une transcription.</summary>
public sealed record Reglage(
    /// <summary>Le micro n'a qu'une personne devant lui : tout ce qu'il entend porte ce nom. Null pour distinguer les voix.</summary>
    string? NomDuMicro,
    /// <summary>Chaque terme mal entendu, et ce qu'il faut écrire à la place.</summary>
    IReadOnlyList<(string Entendu, string Ecrit)>? Corrections = null,
    /// <summary>Repos après chaque aperçu, en multiple du temps qu'il a pris : 1 occupe la moitié du temps, 3 le quart et ménage une batterie.</summary>
    double Repos = 1,
    /// <summary>Cœurs du processeur à faire travailler ensemble ; 0 pour laisser Tiron choisir.</summary>
    int Fils = 0);

/// <summary>
/// Transcrit un ou deux flux en même temps. Deux fils : l'un écoute (découpage en passages, enregistrement), l'autre écrit.
/// Les passages finis passent toujours avant les aperçus : un PC lent montre moins d'aperçus, mais ne perd rien.
/// </summary>
public sealed class Session : IDisposable
{
    const int Hz = Audio.Son.Frequence;
    readonly Reglage _reglage;
    readonly Reconnaissance _lecture;
    readonly Empreintes _empreintes;
    readonly Regroupement _voix = new();
    readonly List<(Replique Replique, int Passage)> _rangs = [];
    readonly Dictionary<Voie, Piste> _pistes = [];
    readonly BlockingCollection<(Piste Piste, float[] Son)> _entrees = new(new ConcurrentQueue<(Piste, float[])>());
    readonly Queue<(Piste Piste, Passage Passage)> _finis = new();
    readonly object _signal = new();
    volatile Corrections _corrections;
    readonly Thread _ecoute, _ecriture;
    WaveFileWriter? _bande;
    readonly Stream? _flux;
    volatile Homophones _invites = new([]);
    volatile string? _seulAutre;
    bool _plusRien, _abandon;
    double _attente;

    sealed class Piste(Voie voie, Decoupeur decoupeur)
    {
        public readonly Voie Voie = voie;
        public readonly Decoupeur Decoupeur = decoupeur;
        public readonly Queue<float> ABande = new();
        public long Recus;
        public Passage? Apercu;
        public string Texte = "";
    }

    public Reunion Reunion { get; }

    /// <summary>Une réplique de plus. Levé sur le fil d'écriture, comme les suivants.</summary>
    public event Action<Replique>? Ajoutee;
    /// <summary>Une réplique à retirer : le micro avait entendu les haut-parleurs.</summary>
    public event Action<Replique>? Retiree;
    /// <summary>Ce qui est en train de se dire, réécrit au fur et à mesure ; vide quand le passage est fini.</summary>
    public event Action<Voie, string>? Apercu;
    /// <summary>Le son ne peut plus être enregistré (disque plein ou débranché) ; le texte, lui, continue.</summary>
    public event Action<Exception>? SonPerdu;
    /// <summary>La transcription ne peut pas continuer.</summary>
    public event Action<Exception>? Erreur;

    /// <summary>Remplace la liste des mots à corriger, pour la suite.</summary>
    public void Apprendre(IReadOnlyList<(string, string)> corrections) => _corrections = new(corrections);

    /// <summary>Les invités connus de l'agenda : leurs noms seront écrits comme il faut, à partir de maintenant.</summary>
    /// <param name="noms">Les noms, sans celui de la personne.</param>
    /// <param name="enTeteATete">Vrai si la seule voix attendue du PC est celle de l'unique invité : elle portera son nom d'emblée.</param>
    public void Connaitre(IReadOnlyList<string> noms, bool enTeteATete)
    {
        var personnes = Agenda.RendezVous.Personnes(noms).ToList();
        _invites = new(personnes);
        _seulAutre = enTeteATete && noms.Count == 1 && personnes.Count == 1 ? noms[0] : null;
    }

    string Corriger(IEnumerable<Phrase> phrases) => _corrections.Appliquer(_invites.Appliquer(string.Join(" ", phrases.Select(p => p.Texte))));

    /// <summary>Secondes de parole entendues mais pas encore écrites.</summary>
    public double Attente { get { lock (_signal) return _attente; } }
    /// <summary>Durée reçue sur la piste la plus avancée, en secondes.</summary>
    public double Position => _pistes.Values.Max(p => Interlocked.Read(ref p.Recus)) / (double)Hz;

    /// <param name="bande">Où garder le son, en WAV, ou null. La session le ferme.</param>
    public Session(Modeles modeles, Reunion reunion, IReadOnlyList<Voie> voies, Reglage reglage, Stream? bande = null, bool apercus = true)
    {
        (Reunion, _reglage, _apercus) = (reunion, reglage, apercus);
        _corrections = new(reglage.Corrections ?? []);
        _lecture = new(modeles, reglage.Fils);
        _empreintes = new(modeles);
        foreach (var v in voies) _pistes[v] = new(v, new(modeles));
        // Une voie par canal : micro à gauche, ordinateur à droite.
        _flux = bande;
        if (bande is not null) _bande = new(bande, new WaveFormat(Hz, 16, voies.Count));
        _ecoute = new(() => Garder(Ecouter)) { IsBackground = true, Name = "Écoute", Priority = ThreadPriority.AboveNormal };
        _ecriture = new(() => Garder(Ecrire)) { IsBackground = true, Name = "Écriture", Priority = ThreadPriority.BelowNormal };
        _ecoute.Start(); _ecriture.Start();
    }

    volatile bool _apercus;

    /// <summary>Montrer ce qui est en train de se dire. Inutile et coûteux quand personne ne regarde ; le texte définitif n'en dépend pas.</summary>
    public bool Apercus
    {
        get => _apercus;
        set { _apercus = value; if (!value) lock (_signal) foreach (var p in _pistes.Values) p.Apercu = null; }
    }

    void Garder(Action travail)
    {
        try { travail(); }
        catch (Exception e)
        {
            lock (_signal) { _abandon = true; Monitor.PulseAll(_signal); }
            Erreur?.Invoke(e);
        }
    }

    /// <summary>Ajoute du son à une voie. Ne bloque pas.</summary>
    public void Recevoir(Voie voie, float[] son)
    {
        if (_entrees.IsAddingCompleted) return;
        var p = _pistes[voie];
        Interlocked.Add(ref p.Recus, son.Length);
        try { _entrees.Add((p, son)); } catch (InvalidOperationException) { }
    }

    /// <summary>Attend que l'écriture ait rattrapé l'écoute à quelques secondes près : un fichier se lit bien plus vite qu'il ne s'écrit.</summary>
    public void AttendreLaPlace(CancellationToken arret)
    {
        lock (_signal) while ((_attente > 60 || _entrees.Count > 20) && !_abandon) { arret.ThrowIfCancellationRequested(); Monitor.Wait(_signal, 200); }
    }

    void Ecouter()
    {
        var dernierSoin = Stopwatch.StartNew();
        foreach (var (piste, son) in _entrees.GetConsumingEnumerable())
        {
            Enregistrer(piste, son);
            foreach (var p in piste.Decoupeur.Ajouter(son)) Finir(piste, p);
            if (_apercus) lock (_signal)
            {
                // L'aperçu précédent n'est recopié que s'il a été pris : sinon on copierait le même son dix fois par seconde.
                if (piste.Apercu is null && _finis.Count == 0 && piste.Decoupeur.EnCours is { Son.Length: > Hz * 12 / 10 } a) { piste.Apercu = a; Monitor.PulseAll(_signal); }
            }
            // L'en-tête du WAV est remis à jour de temps en temps : après une coupure de courant, le fichier reste lisible.
            if (dernierSoin.Elapsed > TimeSpan.FromSeconds(5)) { SurLaBande(b => b.Flush()); dernierSoin.Restart(); }
        }
        foreach (var piste in _pistes.Values) foreach (var p in piste.Decoupeur.Terminer()) Finir(piste, p);
        SurLaBande(_ => ViderBande(true));
        FermerLaBande();
        lock (_signal) { _plusRien = true; Monitor.PulseAll(_signal); }
    }

    void Finir(Piste piste, Passage p)
    {
        lock (_signal)
        {
            _finis.Enqueue((piste, p));
            piste.Apercu = null;
            _attente += p.Son.Length / (double)Hz;
            Monitor.PulseAll(_signal);
        }
    }

    void Enregistrer(Piste piste, float[] son)
    {
        if (_bande is null) return;
        foreach (var x in son) piste.ABande.Enqueue(x);
        SurLaBande(_ => ViderBande(false));
    }

    /// <summary>L'écriture en WAV ne ferme pas d'elle-même le fichier qu'on lui a confié.</summary>
    void FermerLaBande() => SurLaBande(b => { b.Dispose(); _flux!.Dispose(); _bande = null; });

    /// <summary>Un disque plein ou débranché ne doit coûter que le son, pas la transcription.</summary>
    void SurLaBande(Action<WaveFileWriter> geste)
    {
        if (_bande is not { } b) return;
        try { geste(b); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            _bande = null;
            foreach (var p in _pistes.Values) p.ABande.Clear();
            // Fermer écrit encore l'en-tête : cela peut échouer aussi.
            foreach (var f in (IDisposable[])[b, _flux!]) try { f.Dispose(); } catch (Exception x) when (x is IOException or UnauthorizedAccessException) { }
            SonPerdu?.Invoke(e);
        }
    }

    void ViderBande(bool tout)
    {
        var pistes = _pistes.Values.ToArray();
        var n = tout ? pistes.Max(p => p.ABande.Count) : pistes.Min(p => p.ABande.Count);
        // Une voie muette (micro débranché) ne doit pas retenir l'autre en mémoire.
        if (!tout) n = Math.Max(n, pistes.Max(p => p.ABande.Count) - 5 * Hz);
        for (var i = 0; i < n; i++) foreach (var p in pistes) _bande!.WriteSample(p.ABande.TryDequeue(out var x) ? Math.Clamp(x, -1, 1) : 0);
    }

    void Ecrire()
    {
        var prochain = 0L;
        while (true)
        {
            Piste piste; Passage passage; bool fini;
            lock (_signal)
            {
                while (true)
                {
                    if (_abandon) return;
                    if (_finis.TryDequeue(out var f)) { (piste, passage, fini) = (f.Piste, f.Passage, true); break; }
                    if (_plusRien) return;
                    var reste = prochain - Environment.TickCount64;
                    if (reste <= 0 && _pistes.Values.Where(p => p.Apercu is not null).MinBy(p => p.Apercu!.Debut) is { } a)
                    { (piste, passage, fini) = (a, a.Apercu!, false); a.Apercu = null; break; }
                    Monitor.Wait(_signal, (int)Math.Clamp(reste, 50, 500));
                }
            }
            var chrono = Stopwatch.StartNew();
            var phrases = _lecture.Lire(passage.Son);
            if (fini)
            {
                Ranger(piste, passage, phrases);
                lock (_signal) { _attente = Math.Max(0, _attente - passage.Son.Length / (double)Hz); if (_finis.Count == 0) _attente = 0; Monitor.PulseAll(_signal); }
            }
            else
            {
                var texte = Corriger(phrases);
                if (piste.Voie == Voie.Micro && EstUnEcho(texte, passage.Debut / (double)Hz, (passage.Debut + passage.Son.Length) / (double)Hz)) texte = "";
                Montrer(piste, texte);
                prochain = Environment.TickCount64 + Math.Max(200, (long)(chrono.ElapsedMilliseconds * _reglage.Repos));
            }
        }
    }

    void Montrer(Piste p, string texte)
    {
        if (p.Texte == texte) return;
        p.Texte = texte;
        Apercu?.Invoke(p.Voie, texte);
    }

    void Ranger(Piste piste, Passage passage, IReadOnlyList<Phrase> phrases)
    {
        var debut = passage.Debut / (double)Hz;
        var seul = piste.Voie == Voie.Micro && _reglage.NomDuMicro is not null;
        foreach (var bloc in seul ? [new(phrases, null, 0)] : ParVoix(passage.Son, phrases))
        {
            if (bloc.Phrases.Count == 0) continue;
            var texte = Corriger(bloc.Phrases);
            if (texte.Length == 0) continue;
            var r = new Replique { Debut = debut + bloc.Phrases[0].Debut, Fin = debut + bloc.Phrases[^1].Fin, Voie = piste.Voie, Texte = texte };
            if (r.Voie == Voie.Micro && EstUnEcho(texte, r.Debut, r.Fin)) continue;
            r.Locuteur = seul ? Moi() : Personne(_voix.Ajouter(bloc.Empreinte!, bloc.Duree));
            lock (Reunion)
            {
                // Le micro et l'ordinateur finissent leurs passages chacun à son heure : l'ordre est celui du début.
                var i = Reunion.Repliques.FindLastIndex(x => x.Debut <= r.Debut) + 1;
                Raccorder(i > 0 ? Reunion.Repliques[i - 1] : null, r);
                Reunion.Repliques.Insert(i, r);
                Reunion.Duree = Math.Max(Reunion.Duree, r.Fin);
                if (!seul) _rangs.Add((r, _rangs.Count));
            }
            Ajoutee?.Invoke(r);
            if (r.Voie == Voie.Ordinateur) RetirerLesEchos(r);
        }
        bool encours;
        lock (_signal) encours = piste.Apercu is not null;
        if (!encours) Montrer(piste, "");
    }

    /// <summary>
    /// Une phrase coupée par une respiration arrive en deux passages, et le modèle a mis un point au premier :
    /// si la suite commence par une minuscule, ce point n'a pas lieu d'être.
    /// </summary>
    internal static void Raccorder(Replique? avant, Replique r)
    {
        if (avant is null || avant.Locuteur != r.Locuteur || avant.Voie != r.Voie || r.Debut - avant.Fin > 3) return;
        if (char.IsLower(r.Texte[0]) && avant.Texte is [.., not '.', '.']) avant.Texte = avant.Texte[..^1];
    }

    sealed record Bloc(IReadOnlyList<Phrase> Phrases, float[]? Empreinte, double Duree);

    /// <summary>
    /// Coupe un passage quand la voix change entre deux phrases : dans une discussion animée, personne ne laisse
    /// la demi-seconde de silence qui les aurait séparées.
    /// </summary>
    List<Bloc> ParVoix(float[] son, IReadOnlyList<Phrase> phrases)
    {
        const double Mini = 1.6;
        var blocs = new List<Bloc>();
        var groupe = new List<Phrase>();
        foreach (var p in phrases)
        {
            groupe.Add(p);
            if (groupe[^1].Fin - groupe[0].Debut >= Mini || ReferenceEquals(p, phrases[^1])) { blocs.Add(Faire(groupe)); groupe = []; }
        }
        for (var i = 0; i + 1 < blocs.Count;)
        {
            var (a, b) = (blocs[i], blocs[i + 1]);
            // Trop court pour juger : le bloc suit son voisin.
            if (a.Duree >= Mini && b.Duree >= Mini && Regroupement.Ressemblance(a.Empreinte!, b.Empreinte!) < SeuilDeCoupe) { i++; continue; }
            blocs[i] = Faire([.. a.Phrases, .. b.Phrases]);
            blocs.RemoveAt(i + 1);
        }
        return blocs;

        Bloc Faire(IReadOnlyList<Phrase> ph)
        {
            var de = Math.Clamp((int)(ph[0].Debut * Hz), 0, son.Length); var a = Math.Clamp((int)(ph[^1].Fin * Hz), de, son.Length);
            if (a - de < Hz / 2) (de, a) = (Math.Max(0, a - Hz / 2), Math.Min(son.Length, Math.Max(a, Hz / 2)));
            return new(ph, _empreintes.Calculer(son[de..a]), (a - de) / (double)Hz);
        }
    }

    internal const float SeuilDeCoupe = 0.3f;

    int Moi()
    {
        lock (Reunion)
        {
            if (Reunion.Locuteurs.Find(l => l.Id == 0) is null) Reunion.Locuteurs.Insert(0, new() { Id = 0, Nom = _reglage.NomDuMicro! });
            return 0;
        }
    }

    readonly Dictionary<int, int> _memes = [];

    /// <summary>« Ces deux voix sont la même personne » : vaut pour ce qui est écrit et pour la suite.</summary>
    /// <returns>De quoi revenir en arrière.</returns>
    public Action Fusionner(int de, int vers)
    {
        if (de == vers) return () => { };
        KeyValuePair<int, int>[] avant;
        lock (Reunion) { avant = [.. _memes]; foreach (var k in _memes.Keys.ToList()) if (_memes[k] == de) _memes[k] = vers; _memes[de] = vers; _memes.Remove(vers); }
        return () => { lock (Reunion) { _memes.Clear(); foreach (var (k, v) in avant) _memes[k] = v; } };
    }

    int Personne(int voix)
    {
        var id = Math.Max(voix, 0) + 1;
        lock (Reunion) if (_memes.TryGetValue(id, out var autre)) id = autre;
        lock (Reunion) if (Reunion.Locuteurs.Find(l => l.Id == id) is null) Reunion.Locuteurs.Add(new() { Id = id, Nom = _seulAutre is { } seul && !Reunion.Locuteurs.Exists(l => l.Id != 0) ? seul : $"Personne {id}" });
        return id;
    }

    bool EstUnEcho(string texte, double debut, double fin)
    {
        if (!_pistes.ContainsKey(Voie.Ordinateur)) return false;
        List<string> autour;
        lock (Reunion) autour = [.. Reunion.Repliques.Where(r => r.Voie == Voie.Ordinateur && r.Fin > debut - 1.5 && r.Debut < fin + 1.5).Select(r => r.Texte)];
        return Echos.Ressemble(texte, string.Join(" ", autour));
    }

    void RetirerLesEchos(Replique ordinateur)
    {
        List<Replique> aRetirer;
        lock (Reunion)
        {
            aRetirer = [.. Reunion.Repliques.Where(r => r.Voie == Voie.Micro && r.Fin > ordinateur.Debut - 1.5 && r.Debut < ordinateur.Fin + 1.5 && EstUnEcho(r.Texte, r.Debut, r.Fin))];
            foreach (var r in aRetirer) Reunion.Repliques.Remove(r);
        }
        foreach (var r in aRetirer) Retiree?.Invoke(r);
    }

    /// <summary>
    /// Fin du son : écrit ce qui reste, puis refait le rangement des voix avec toute la réunion sous les yeux.
    /// Rend vrai si des répliques ont changé de locuteur.
    /// </summary>
    public bool Terminer()
    {
        _entrees.CompleteAdding();
        _ecoute.Join(); _ecriture.Join();
        lock (Reunion)
        {
            Reunion.Duree = Math.Max(Reunion.Duree, Position);
            if (_rangs.Count == 0) return false;
            var places = _voix.Reprendre();
            var change = false;
            foreach (var (r, i) in _rangs)
            {
                // Une attribution corrigée à la main pendant la réunion est gardée.
                if (r.Fige) continue;
                var id = Personne(places[i]);
                change |= r.Locuteur != id;
                r.Locuteur = id;
            }
            Reunion.Locuteurs.RemoveAll(l => (l.Nom == $"Personne {l.Id}" || l.Nom == _seulAutre) && !Reunion.Repliques.Exists(r => r.Locuteur == l.Id));
            return change;
        }
    }

    /// <summary>Arrête sans finir d'écrire.</summary>
    public void Abandonner()
    {
        lock (_signal) { _abandon = true; Monitor.PulseAll(_signal); }
    }

    public void Dispose()
    {
        Abandonner();
        if (!_entrees.IsAddingCompleted) _entrees.CompleteAdding();
        _ecoute.Join(); _ecriture.Join();
        FermerLaBande();
        foreach (var p in _pistes.Values) p.Decoupeur.Dispose();
        _lecture.Dispose(); _empreintes.Dispose(); _entrees.Dispose();
    }
}
