using System.IO;
using System.Runtime.InteropServices;
using Tiron.Audio;
using Tiron.Reunions;

namespace Tiron.Appli;

enum Genre { EnLigne, SurPlace, Ordinateur, Fichier }

/// <summary>Mène une transcription de bout en bout : écoute, écriture, sauvegarde au fil de l'eau, clôture.</summary>
sealed partial class Enregistreur : IDisposable
{
    readonly Dictionary<Voie, Captation> _prises = [];
    readonly Dictionary<Voie, float> _niveaux = [];
    readonly Dictionary<Voie, string?> _noms = [];
    readonly List<(Voie, float[])> _avant = [];
    readonly CancellationTokenSource _arret = new();
    readonly string? _fichier, _bande;
    readonly Lock _verrou = new(), _ecriture = new();
    readonly Timer _sauvegarde;
    Session? _session;
    int _modifie;

    public Reunion Reunion { get; }
    public Genre Genre { get; }
    public bool EnPause { get; private set; }
    public bool Clos { get; private set; }
    /// <summary>Le micro n'est pas transcrit, mais le son du PC l'est toujours. Couper le micro dans Teams ne le coupe pas ici.</summary>
    public bool MicroCoupe { get; set; }
    /// <summary>Le disque n'accepte plus le son ; le texte continue.</summary>
    public bool SonPerdu { get; private set; }
    /// <summary>Durée du fichier à transcrire, en secondes ; 0 pour un direct.</summary>
    public double DureeDuFichier { get; }

    /// <summary>La liste des répliques a changé. Levé hors du fil de l'interface, comme les suivants.</summary>
    public event Action? Change;
    public event Action<Voie, string>? Apercu;
    public event Action<Exception>? Erreur;
    /// <summary>Tout le fichier a été lu.</summary>
    public event Action? FichierLu;

    public Enregistreur(Genre genre, string? fichier = null)
    {
        var r = Reglages.Actuels;
        var date = DateTime.Now;
        (Genre, _fichier) = (genre, fichier);
        // Ouvert avant de créer quoi que ce soit : un fichier illisible ne doit pas laisser une réunion vide derrière lui.
        if (fichier is not null) DureeDuFichier = Fichier.Duree(fichier).TotalSeconds;
        var dossier = Reunion.NouveauDossier(r.Dossier, date);
        Reunion = new()
        {
            Date = fichier is null ? date : File.GetLastWriteTime(fichier),
            Titre = fichier is null ? $"{(genre == Genre.Ordinateur ? "Écoute" : "Réunion")} du {date.ToString("d MMMM à HH'h'mm", System.Globalization.CultureInfo.GetCultureInfo("fr-FR"))}" : Path.GetFileNameWithoutExtension(fichier),
            EnCours = true, Dossier = dossier, Audio = fichier
        };
        if (fichier is null && r.GarderLeSon) { Reunion.Audio = "enregistrement.wav"; _bande = Path.Combine(dossier, Reunion.Audio); }
        Reunion.Enregistrer();
        _sauvegarde = new(_ => { if (Interlocked.Exchange(ref _modifie, 0) == 1) Sauver(); }, null, 3000, 3000);
    }

    IReadOnlyList<Voie> Voies => Genre switch
    {
        Genre.EnLigne => [Voie.Micro, Voie.Ordinateur],
        Genre.SurPlace => [Voie.Micro],
        Genre.Ordinateur => [Voie.Ordinateur],
        _ => [Voie.Fichier]
    };

    /// <summary>Commence à écouter tout de suite ; le modèle se charge pendant ce temps, et rattrape.</summary>
    public async Task DemarrerAsync()
    {
        var r = Reglages.Actuels;
        SetThreadExecutionState(ResterEveille);
        foreach (var v in Voies.Where(v => v != Voie.Fichier))
        {
            var prise = new Captation(v == Voie.Ordinateur, v == Voie.Micro ? r.Micro : r.Sortie, r.AnnulerLEcho && Genre == Genre.EnLigne);
            prise.Echantillons += son => Recevoir(v, son);
            prise.PeripheriqueChange += nom => { lock (_verrou) _noms[v] = nom; };
            _prises[v] = prise;
            await Task.Run(prise.Demarrer);
        }
        var seul = Genre == Genre.EnLigne && r.SeulAuMicro;
        var reglage = new Reglage(seul ? r.MonNom : null, r.ListeDesCorrections());
        var session = await Task.Run(() => new Session(Emplacements.Modeles, Reunion, Voies, reglage, _bande is null ? null : new FileStream(_bande, FileMode.Create, FileAccess.Write, FileShare.Read), apercus: Genre != Genre.Fichier));
        session.Ajoutee += _ => Modifier();
        session.Retiree += _ => Modifier();
        session.Apercu += (v, t) => Apercu?.Invoke(v, t);
        session.Erreur += e => Erreur?.Invoke(e);
        session.SonPerdu += e => { Emplacements.Noter(e); SonPerdu = true; };
        lock (_verrou)
        {
            foreach (var (v, son) in _avant) session.Recevoir(v, son);
            _avant.Clear();
            _session = session;
        }
        Connaitre();
        if (_fichier is not null) _ = Task.Run(() => LireLeFichier(session));
    }

    /// <summary>À appeler quand les invités changent : la suite en tient compte.</summary>
    public void Connaitre()
    {
        var r = Reglages.Actuels;
        List<string> autres;
        lock (Reunion) autres = [.. Reunion.Invites.Where(i => !i.Equals(r.MonNom, StringComparison.CurrentCultureIgnoreCase))];
        Session? s; lock (_verrou) s = _session;
        s?.Connaitre(autres, Genre == Genre.EnLigne && r.SeulAuMicro);
    }

    /// <summary>Les mots à corriger ont changé dans les réglages : la suite en tient compte.</summary>
    public void Apprendre() { Session? s; lock (_verrou) s = _session; s?.Apprendre(Reglages.Actuels.ListeDesCorrections()); }

    void LireLeFichier(Session session)
    {
        try
        {
            foreach (var bloc in Fichier.Lire(_fichier!)) { session.AttendreLaPlace(_arret.Token); session.Recevoir(Voie.Fichier, bloc); }
        }
        catch (OperationCanceledException) { return; }
        // Un fichier abîmé en cours de route : ce qui a été lu est gardé.
        catch (Exception e) { Erreur?.Invoke(e); }
        FichierLu?.Invoke();
    }

    /// <summary>Ce qui a été entendu pendant que le modèle se charge.</summary>
    internal IReadOnlyList<(Voie Voie, float[] Son)> EnAttente => _avant;

    internal void Recevoir(Voie v, float[] son)
    {
        // Du silence, et non rien : les deux voies doivent rester à la même heure.
        if (v == Voie.Micro && MicroCoupe) son = new float[son.Length];
        var fort = 0f;
        foreach (var x in son) fort = Math.Max(fort, Math.Abs(x));
        lock (_verrou)
        {
            _niveaux[v] = Math.Max(fort, _niveaux.GetValueOrDefault(v) * 0.8f);
            if (_session is null) _avant.Add((v, son)); else _session.Recevoir(v, son);
        }
    }

    /// <summary>Niveau sonore de 0 à 1, sur une échelle proche de l'oreille ; null si cette voie n'est pas écoutée.</summary>
    public double? Niveau(Voie v)
    {
        lock (_verrou)
        {
            if (!_prises.ContainsKey(v)) return null;
            var n = _niveaux.GetValueOrDefault(v);
            return n <= 0.001 ? 0 : Math.Clamp(1 + Math.Log10(n) / 3, 0, 1);
        }
    }

    /// <summary>Le périphérique écouté ; null quand il manque.</summary>
    public string? Peripherique(Voie v) { lock (_verrou) return _noms.GetValueOrDefault(v); }

    public bool Pret { get { lock (_verrou) return _session is not null; } }
    public double Position { get { lock (_verrou) return _session?.Position ?? _avant.Where(a => a.Item1 == Voies[0]).Sum(a => a.Item2.Length) / (double)Captation.Frequence; } }
    public double Attente { get { lock (_verrou) return _session?.Attente ?? 0; } }

    public void Pause()
    {
        EnPause = !EnPause;
        foreach (var p in _prises.Values) if (EnPause) p.Suspendre(); else p.Demarrer();
        if (EnPause) lock (_verrou) _niveaux.Clear();
        SetThreadExecutionState(EnPause ? Rien : ResterEveille);
    }

    /// <summary>Range deux voix sous la même personne, y compris pour la suite de la réunion.</summary>
    public Action? Fusionner(int de, int vers) => _session?.Fusionner(de, vers);

    public void Modifier() { Interlocked.Exchange(ref _modifie, 1); Change?.Invoke(); }

    void Sauver()
    {
        lock (_ecriture)
            try { lock (Reunion) Reunion.Enregistrer(); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { Emplacements.Noter(e); Interlocked.Exchange(ref _modifie, 1); }
    }

    /// <summary>Arrête l'écoute, écrit ce qui restait, range les voix et compresse le son.</summary>
    public async Task TerminerAsync()
    {
        if (Clos) return;
        Clos = true;
        foreach (var p in _prises.Values) p.Dispose();
        _arret.Cancel();
        await Task.Run(() =>
        {
            Session? s; lock (_verrou) s = _session;
            if (s is not null) { s.Terminer(); s.Dispose(); }
            Clore(Reunion);
        });
        SetThreadExecutionState(Rien);
        Change?.Invoke();
    }

    /// <summary>Dernière étape, aussi rejouée au lancement pour une réunion interrompue par une panne.</summary>
    public static void Clore(Reunion r)
    {
        if (r.Audio is "enregistrement.wav")
        {
            var wav = Path.Combine(r.Dossier, r.Audio);
            r.Audio = File.Exists(wav) ? Path.GetFileName(Fichier.Compresser(wav)) : File.Exists(Path.ChangeExtension(wav, ".m4a")) ? "enregistrement.m4a" : null;
        }
        r.EnCours = false;
        lock (r) r.Enregistrer();
    }

    public void Dispose()
    {
        _sauvegarde.Dispose();
        foreach (var p in _prises.Values) p.Dispose();
        _arret.Cancel();
    }

    // Une réunion dure plus longtemps que le délai de mise en veille.
    const uint Rien = 0x80000000, ResterEveille = 0x80000001;
    [LibraryImport("kernel32.dll")] private static partial uint SetThreadExecutionState(uint etat);
}
