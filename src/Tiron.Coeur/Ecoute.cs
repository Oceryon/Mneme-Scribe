using NAudio.Wave;
using Tiron.Audio;
using Tiron.Parole;
using Tiron.Reunions;

namespace Tiron;

/// <summary>
/// Mène une transcription d'une seule voie, de bout en bout : écoute ou fichier, écriture, sauvegarde au fil de l'eau, clôture.
/// C'est celle du téléphone, qui n'entend que son micro ; sur le PC, <c>Enregistreur</c> suit deux voies et leurs appareils.
/// </summary>
public sealed class Ecoute : IDisposable
{
    const string Bande = "enregistrement.wav";
    readonly Modeles _modeles;
    readonly Reglage _reglage;
    readonly string? _fichier;
    readonly Voie _voie;
    readonly bool _provisoire, _plusTard, _effacer;
    readonly List<float[]> _avant = [];
    readonly Lock _verrou = new(), _ecriture = new();
    readonly CancellationTokenSource _arret = new();
    readonly Timer _sauvegarde;
    Session? _session;
    WaveFileWriter? _bande;
    FileStream? _flux;
    long _recus, _soigne;
    int _modifie;
    float _niveau;
    volatile bool _sourd, _apercus = true;

    public Reunion Reunion { get; }
    /// <summary>Vrai pour le micro, faux pour un fichier.</summary>
    public bool EnDirect => _fichier is null;
    /// <summary>N'enregistre que le son : le texte s'écrira une autre fois.</summary>
    public bool PlusTard => _plusTard;
    /// <summary>Montrer ce qui est en train de se dire. C'est le plus gros travail d'une écoute, et il ne sert qu'à qui regarde.</summary>
    public bool Apercus { get => _apercus; set { lock (_verrou) { _apercus = value; if (_session is { } s && s.Apercus != value) s.Apercus = value; } } }
    public double DureeDuFichier { get; }
    public bool EnPause { get => _sourd; set { _sourd = value; if (value) _niveau = 0; Change?.Invoke(); } }
    public bool Clos { get; private set; }
    public bool SonPerdu { get; private set; }
    public string Apercu { get; private set; } = "";
    public Exception? Panne { get; private set; }

    /// <summary>Quelque chose a changé. Levé hors du fil de l'interface, comme le suivant.</summary>
    public event Action? Change;
    /// <summary>Tout le fichier a été lu.</summary>
    public event Action? FichierLu;

    Ecoute(Modeles modeles, Reglage reglage, Reunion reunion, string? fichier, Voie voie, bool provisoire, bool effacer = false)
    {
        (_modeles, _reglage, Reunion, _fichier, _voie, _provisoire, _plusTard, _effacer) = (modeles, reglage, reunion, fichier, voie, provisoire, fichier is null && reunion.AEcrire, effacer);
        if (fichier is not null) DureeDuFichier = Fichier.Duree(fichier).TotalSeconds;
        if (!provisoire) reunion.Enregistrer();
        _sauvegarde = new(_ => { if (Interlocked.Exchange(ref _modifie, 0) == 1) Sauver(); }, null, 3000, 3000);
    }

    /// <param name="plusTard">N'enregistrer que le son, sans charger le modèle.</param>
    public static Ecoute DuMicro(Modeles modeles, Reglage reglage, string racine, bool garder, DateTime date, bool plusTard = false) =>
        new(modeles, reglage, new()
        {
            Date = date, Titre = $"Discussion du {date.ToString("d MMMM à HH'h'mm", System.Globalization.CultureInfo.GetCultureInfo("fr-FR"))}",
            EnCours = true, Dossier = Reunion.NouveauDossier(racine, date), Audio = garder || plusTard ? Bande : null, AEcrire = plusTard
        }, null, Voie.Micro, false);

    /// <param name="garder">Garder une copie du fichier : celui qu'une autre application a prêté disparaît ensuite.</param>
    public static Ecoute DUnFichier(Modeles modeles, Reglage reglage, string racine, bool garder, string fichier, string titre, DateTime date)
    {
        // Lu avant de créer quoi que ce soit : un fichier illisible ne doit pas laisser une transcription vide derrière lui.
        Fichier.Duree(fichier);
        var dossier = Reunion.NouveauDossier(racine, date);
        string? son = null;
        if (garder) { son = "original" + Path.GetExtension(fichier).ToLowerInvariant(); File.Copy(fichier, Path.Combine(dossier, son)); }
        return new(modeles, reglage, new() { Date = date, Titre = titre, EnCours = true, Dossier = dossier, Audio = son }, fichier, Voie.Fichier, false);
    }

    /// <summary>Écrit à nouveau d'après l'enregistrement. L'ancien texte n'est remplacé qu'à la fin.</summary>
    /// <param name="effacer">Effacer le son une fois le texte écrit.</param>
    public static Ecoute DeNouveau(Modeles modeles, Reglage reglage, Reunion ancienne, bool effacer = false)
    {
        var r = ancienne.Copie();
        r.Dossier = ancienne.Dossier;
        var voie = ancienne.Repliques.FirstOrDefault()?.Voie ?? (ancienne.SonDeTiron ? Voie.Micro : Voie.Fichier);
        r.Repliques.Clear(); r.Locuteurs.Clear();
        r.AEcrire = false;
        return new(modeles, reglage, r, ancienne.CheminAudio ?? throw new FileNotFoundException("L'enregistrement n'est plus là."), voie, true, effacer);
    }

    Task? _chargement;

    /// <summary>Charge les modèles. Ce qui s'entend pendant ce temps est rattrapé.</summary>
    public Task DemarrerAsync() => _chargement ??= ChargerAsync();

    async Task ChargerAsync()
    {
        var bande = EnDirect && Reunion.Audio is not null ? new FileStream(Path.Combine(Reunion.Dossier, Bande), FileMode.Create, FileAccess.Write, FileShare.Read) : null;
        if (_plusTard)
        {
            lock (_verrou)
            {
                _flux = bande;
                _bande = new(bande!, new WaveFormat(Son.Frequence, 16, 1));
                foreach (var son in _avant) Garder(son);
                _avant.Clear();
            }
            Change?.Invoke();
            return;
        }
        Session s;
        try { s = await Task.Run(() => new Session(_modeles, Reunion, [_voie], _reglage, bande, apercus: EnDirect && _apercus)); }
        catch { bande?.Dispose(); throw; }
        s.Ajoutee += _ => Modifier();
        s.Apercu += (_, t) => { Apercu = t; Change?.Invoke(); };
        s.SonPerdu += _ => { SonPerdu = true; Change?.Invoke(); };
        s.Erreur += e => { Panne = e; Change?.Invoke(); };
        lock (_verrou)
        {
            foreach (var son in _avant) s.Recevoir(_voie, son);
            _avant.Clear();
            _session = s;
            s.Apercus = EnDirect && _apercus;
        }
        Change?.Invoke();
        if (_fichier is not null) _ = Task.Run(() => Lire(s));
    }

    void Lire(Session s)
    {
        try { foreach (var bloc in Fichier.Lire(_fichier!)) { s.AttendreLaPlace(_arret.Token); s.Recevoir(_voie, bloc); } }
        catch (OperationCanceledException) { return; }
        // Abîmé en cours de route : ce qui a été lu est gardé.
        catch (Exception e) { Panne = e; }
        FichierLu?.Invoke();
    }

    /// <summary>Du son du micro. En pause, il est ignoré : la pause ne compte pas dans la durée.</summary>
    public void Recevoir(float[] son)
    {
        if (_sourd || Clos) return;
        lock (_verrou)
        {
            _niveau = Math.Max(Son.Fort(son), _niveau * 0.8f);
            if (_bande is not null || SonPerdu && _plusTard) Garder(son); else if (_session is null) _avant.Add(son); else _session.Recevoir(_voie, son);
        }
    }

    /// <summary>« Écrire plus tard » : le son va droit au fichier. S'appelle sous le verrou.</summary>
    void Garder(float[] son)
    {
        if (_bande is not { } b) return;
        try
        {
            // Au bit près ce que le micro a donné : l'écriture ordinaire de NAudio arrondit chaque valeur d'un cran, et un mot peut en changer.
            var seize = new short[son.Length];
            for (var i = 0; i < son.Length; i++) seize[i] = (short)Math.Clamp(MathF.Round(son[i] * 32768), short.MinValue, short.MaxValue);
            b.Write(System.Runtime.InteropServices.MemoryMarshal.AsBytes(seize.AsSpan()));
            _recus += son.Length;
            // L'en-tête du WAV est remis à jour de temps en temps : si Android arrête tout, le fichier reste lisible.
            if (_recus - _soigne > 5 * Son.Frequence) { b.Flush(); _soigne = _recus; }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            FermerLaBande();
            SonPerdu = true;
            Change?.Invoke();
        }
    }

    void FermerLaBande()
    {
        // L'écriture en WAV ne ferme pas d'elle-même le fichier qu'on lui a confié.
        foreach (var f in (IDisposable?[])[_bande, _flux]) try { f?.Dispose(); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        (_bande, _flux) = (null, null);
    }

    public bool Pret { get { lock (_verrou) return _session is not null || _bande is not null; } }
    public double Niveau { get { lock (_verrou) return Son.Echelle(_niveau); } }
    public double Position { get { lock (_verrou) return _plusTard && _recus > 0 ? _recus / (double)Son.Frequence : _session?.Position ?? _avant.Sum(a => a.Length) / (double)Son.Frequence; } }
    /// <summary>Secondes de parole entendues, mais pas encore écrites.</summary>
    public double Attente { get { lock (_verrou) return _session?.Attente ?? 0; } }

    public Action? Fusionner(int de, int vers) { lock (_verrou) return _session?.Fusionner(de, vers); }

    public void Modifier() { Interlocked.Exchange(ref _modifie, 1); Change?.Invoke(); }

    void Sauver()
    {
        // Une réécriture ne remplace l'ancien texte qu'une fois finie.
        if (_provisoire && !Clos) return;
        lock (_ecriture)
            try { lock (Reunion) Reunion.Enregistrer(); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { Interlocked.Exchange(ref _modifie, 1); }
    }

    /// <summary>Écrit ce qui restait, range les voix, compresse le son.</summary>
    public async Task TerminerAsync()
    {
        if (Clos) return;
        Clos = true;
        _arret.Cancel();
        Change?.Invoke();
        // Terminé avant que le modèle soit chargé : ce qui a été dit doit s'écrire quand même.
        if (_chargement is not null) try { await _chargement; } catch (Exception e) { Panne = e; }
        await Task.Run(() =>
        {
            Session? s; lock (_verrou) { s = _session; FermerLaBande(); if (_plusTard) Reunion.Duree = Math.Max(Reunion.Duree, _recus / (double)Son.Frequence); }
            if (s is not null) { s.Terminer(); s.Dispose(); }
            Apercu = "";
            // Le son ne s'efface que si tout ce qu'il contenait est écrit.
            if (_effacer && Panne is null && Reunion.SonDeTiron && Reunion.CheminAudio is { } son)
            {
                Reunion.Audio = null;
                lock (_ecriture) Clore(Reunion);
                try { File.Delete(son); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
            }
            else lock (_ecriture) Clore(Reunion);
        });
        _sauvegarde.Dispose();
        Change?.Invoke();
    }

    /// <summary>Arrête tout sans rien écrire de plus. Une réécriture laisse alors l'ancien texte en place.</summary>
    public async Task AbandonnerAsync()
    {
        Clos = true;
        _arret.Cancel(); _sauvegarde.Dispose();
        if (_chargement is not null) try { await _chargement; } catch (Exception e) { Panne = e; }
        Session? s; lock (_verrou) { s = _session; _session = null; FermerLaBande(); }
        if (s is not null) await Task.Run(s.Dispose);
    }

    /// <summary>Dernière étape, aussi rejouée à l'ouverture pour une transcription interrompue par une panne.</summary>
    public static void Clore(Reunion r)
    {
        if (r.ResteAEcrire)
        {
            // Laissé tel quel : le modèle lira le son d'origine, pas une copie compressée.
            if (r.EnCours && r.Duree == 0) try { r.Duree = Fichier.Duree(r.CheminAudio!).TotalSeconds; } catch (Exception e) when (e is IOException or InvalidOperationException or InvalidDataException) { }
        }
        else if (r.Audio is Bande)
        {
            var wav = Path.Combine(r.Dossier, r.Audio);
            r.Audio = File.Exists(wav) ? Path.GetFileName(Fichier.Compresser(wav)) : File.Exists(Path.ChangeExtension(wav, ".m4a")) ? "enregistrement.m4a" : null;
        }
        r.EnCours = false;
        lock (r) r.Enregistrer();
    }

    public void Dispose() { _sauvegarde.Dispose(); _arret.Cancel(); }
}
