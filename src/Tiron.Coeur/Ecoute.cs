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
    readonly bool _provisoire;
    readonly List<float[]> _avant = [];
    readonly Lock _verrou = new(), _ecriture = new();
    readonly CancellationTokenSource _arret = new();
    readonly Timer _sauvegarde;
    Session? _session;
    int _modifie;
    float _niveau;
    volatile bool _sourd;

    public Reunion Reunion { get; }
    /// <summary>Vrai pour le micro, faux pour un fichier.</summary>
    public bool EnDirect => _fichier is null;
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

    Ecoute(Modeles modeles, Reglage reglage, Reunion reunion, string? fichier, Voie voie, bool provisoire)
    {
        (_modeles, _reglage, Reunion, _fichier, _voie, _provisoire) = (modeles, reglage, reunion, fichier, voie, provisoire);
        if (fichier is not null) DureeDuFichier = Fichier.Duree(fichier).TotalSeconds;
        if (!provisoire) reunion.Enregistrer();
        _sauvegarde = new(_ => { if (Interlocked.Exchange(ref _modifie, 0) == 1) Sauver(); }, null, 3000, 3000);
    }

    public static Ecoute DuMicro(Modeles modeles, Reglage reglage, string racine, bool garder, DateTime date) =>
        new(modeles, reglage, new()
        {
            Date = date, Titre = $"Discussion du {date.ToString("d MMMM à HH'h'mm", System.Globalization.CultureInfo.GetCultureInfo("fr-FR"))}",
            EnCours = true, Dossier = Reunion.NouveauDossier(racine, date), Audio = garder ? Bande : null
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
    public static Ecoute DeNouveau(Modeles modeles, Reglage reglage, Reunion ancienne)
    {
        var r = ancienne.Copie();
        r.Dossier = ancienne.Dossier;
        var voie = ancienne.Repliques.FirstOrDefault()?.Voie ?? (ancienne.SonDeTiron ? Voie.Micro : Voie.Fichier);
        r.Repliques.Clear(); r.Locuteurs.Clear();
        return new(modeles, reglage, r, ancienne.CheminAudio ?? throw new FileNotFoundException("L'enregistrement n'est plus là."), voie, true);
    }

    Task? _chargement;

    /// <summary>Charge les modèles. Ce qui s'entend pendant ce temps est rattrapé.</summary>
    public Task DemarrerAsync() => _chargement ??= ChargerAsync();

    async Task ChargerAsync()
    {
        var bande = EnDirect && Reunion.Audio is not null ? new FileStream(Path.Combine(Reunion.Dossier, Bande), FileMode.Create, FileAccess.Write, FileShare.Read) : null;
        Session s;
        try { s = await Task.Run(() => new Session(_modeles, Reunion, [_voie], _reglage, bande, apercus: EnDirect)); }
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
            if (_session is null) _avant.Add(son); else _session.Recevoir(_voie, son);
        }
    }

    public bool Pret { get { lock (_verrou) return _session is not null; } }
    public double Niveau { get { lock (_verrou) return Son.Echelle(_niveau); } }
    public double Position { get { lock (_verrou) return _session?.Position ?? _avant.Sum(a => a.Length) / (double)Son.Frequence; } }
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
            Session? s; lock (_verrou) s = _session;
            if (s is not null) { s.Terminer(); s.Dispose(); }
            Apercu = "";
            lock (_ecriture) Clore(Reunion);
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
        Session? s; lock (_verrou) { s = _session; _session = null; }
        if (s is not null) await Task.Run(s.Dispose);
    }

    /// <summary>Dernière étape, aussi rejouée à l'ouverture pour une transcription interrompue par une panne.</summary>
    public static void Clore(Reunion r)
    {
        if (r.Audio is Bande)
        {
            var wav = Path.Combine(r.Dossier, r.Audio);
            r.Audio = File.Exists(wav) ? Path.GetFileName(Fichier.Compresser(wav)) : File.Exists(Path.ChangeExtension(wav, ".m4a")) ? "enregistrement.m4a" : null;
        }
        r.EnCours = false;
        lock (r) r.Enregistrer();
    }

    public void Dispose() { _sauvegarde.Dispose(); _arret.Cancel(); }
}
