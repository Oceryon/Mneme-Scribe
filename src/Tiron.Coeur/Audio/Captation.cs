using System.Diagnostics;
using System.Runtime.InteropServices;
using NAudio.CoreAudioApi;
using NAudio.Wave;

namespace Tiron.Audio;

/// <summary>Un périphérique tel que Windows le nomme.</summary>
public sealed record Peripherique(string Id, string Nom);

/// <summary>
/// Écoute un micro, ou ce que joue l'ordinateur, et rend un flux continu à 16 kHz en mono.
/// Windows n'envoie rien quand l'ordinateur se tait : les trous sont comblés par du silence, pour que
/// la position dans le flux reste l'heure de la réunion.
/// </summary>
public sealed class Captation : IDisposable
{
    public const int Frequence = Son.Frequence;
    const double RetardTolere = 0.45, RetardLaisse = 0.2;

    readonly bool _ordinateur, _annulerEcho;
    volatile string? _id;
    readonly Lock _verrou = new();
    readonly Stopwatch _horloge = new();
    readonly MMDeviceEnumerator _enumerateur = new();
    readonly MMDeviceNotificationClient _avis;
    readonly Timer _veille;
    WasapiRecorder? _prise;
    long _rendus;
    int _reprise;
    bool _marche, _ferme;

    /// <summary>Des échantillons de plus, dans l'ordre et sans trou. Appelé hors du fil de l'interface.</summary>
    public event Action<float[]>? Echantillons;

    /// <summary>Le nom du périphérique écouté, ou null quand il n'y en a plus.</summary>
    public event Action<string?>? PeripheriqueChange;

    /// <summary>L'appareil écouté en ce moment, ou null.</summary>
    public string? Id { get; private set; }

    /// <summary>Écoute un autre appareil sans perdre le fil : le flux continue à la même heure.</summary>
    /// <param name="id">Null pour suivre celui de Windows.</param>
    public void Changer(string? id) { _id = id; Changer(); }

    /// <param name="ordinateur">Vrai pour ce que joue l'ordinateur, faux pour un micro.</param>
    /// <param name="id">Périphérique précis, ou null pour suivre celui que Windows utilise par défaut.</param>
    /// <param name="annulerEcho">Demander à Windows de retirer du micro ce que jouent les haut-parleurs.</param>
    public Captation(bool ordinateur, string? id = null, bool annulerEcho = false)
    {
        (_ordinateur, _id, _annulerEcho) = (ordinateur, id, annulerEcho);
        // Windows appelle ces abonnés en tenant ses propres verrous : ils ne font que lever un drapeau, lu par la veille.
        _avis = _enumerateur.CreateNotificationClient(false);
        _avis.DefaultDeviceChanged += (_, a) => { if (a.Role == Role.Multimedia && a.Flow == (_ordinateur ? DataFlow.Render : DataFlow.Capture)) Changer(); };
        _avis.DeviceStateChanged += (_, a) => { if (a.DeviceId == _id) Changer(); };
        _avis.DeviceRemoved += (_, a) => { if (a.DeviceId == _id) Changer(); };
        _veille = new Timer(_ => Veiller(), null, Timeout.Infinite, Timeout.Infinite);
    }

    public static IReadOnlyList<Peripherique> Micros() => Lister(DataFlow.Capture);
    public static IReadOnlyList<Peripherique> Sorties() => Lister(DataFlow.Render);

    static List<Peripherique> Lister(DataFlow sens)
    {
        using var e = new MMDeviceEnumerator();
        var liste = new List<Peripherique>();
        foreach (var p in e.EnumerateAudioEndPoints(sens, DeviceState.Active))
            using (p) liste.Add(new(p.ID, p.FriendlyName));
        return liste;
    }

    public void Demarrer()
    {
        lock (_verrou)
        {
            if (_marche || _ferme) return;
            _marche = true;
            _horloge.Start();
            Ouvrir();
            _veille.Change(100, 100);
        }
    }

    /// <summary>Suspend l'écoute : le temps de pause ne compte pas dans le flux.</summary>
    public void Suspendre()
    {
        lock (_verrou)
        {
            if (!_marche) return;
            _marche = false;
            _horloge.Stop();
            _veille.Change(Timeout.Infinite, Timeout.Infinite);
            Fermer();
        }
    }

    void Ouvrir()
    {
        Fermer();
        try
        {
            using var p = Choisir();
            if (p is null) { Id = null; PeripheriqueChange?.Invoke(null); return; }
            var communications = _annulerEcho && !_ordinateur && !AuCasque();
            try { _prise = Lancer(p, communications); }
            // Certains micros refusent le mode « communications » : mieux vaut un micro sans annulation d'écho que pas de micro.
            catch (Exception e) when (communications && e is COMException or NotSupportedException or InvalidOperationException) { _prise = Lancer(p, false); }
            Id = p.ID;
            PeripheriqueChange?.Invoke(p.FriendlyName);
        }
        catch (Exception e) when (e is COMException or InvalidOperationException or NotSupportedException or UnauthorizedAccessException or ArgumentException)
        {
            Fermer();
            Id = null;
            PeripheriqueChange?.Invoke(null);
        }
    }

    MMDevice? Choisir()
    {
        var sens = _ordinateur ? DataFlow.Render : DataFlow.Capture;
        if (_id is { } id)
            try
            {
                var p = _enumerateur.GetDevice(id);
                if (p.State == DeviceState.Active) return p;
                p.Dispose();
            }
            catch (COMException) { }
        // Même rôle des deux côtés : « Multimédia » est celui que règle la barre des tâches.
        return _enumerateur.TryGetDefaultAudioEndpoint(sens, Role.Multimedia, out var d) ? d : null;
    }

    /// <summary>
    /// Vrai si le son sort dans un casque : rien ne revient alors dans le micro, et le mode « communications »
    /// ferait baisser pour rien le son des autres applications.
    /// </summary>
    bool AuCasque()
    {
        const uint Ecouteurs = 3, MicroCasque = 5;
        if (!_enumerateur.TryGetDefaultAudioEndpoint(DataFlow.Render, Role.Multimedia, out var sortie)) return true;
        using (sortie)
            try { return sortie.Properties[PropertyKeys.PKEY_AudioEndpoint_FormFactor].Value is uint and (Ecouteurs or MicroCasque); }
            catch (Exception e) when (e is COMException or InvalidOperationException or NullReferenceException) { return false; }
    }

    WasapiRecorder Lancer(MMDevice p, bool communications)
    {
        var b = new WasapiRecorderBuilder().WithDevice(p).WithSharedMode().WithBufferLength(100)
            .WithFormat(WaveFormat.CreateIeeeFloatWaveFormat(Frequence, 1));
        if (_ordinateur) b = b.WithLoopbackCapture();
        if (communications) b = b.WithCommunicationsMode();
        var prise = b.Build();
        try
        {
            prise.DataAvailable += (octets, drapeaux, _, _) =>
            {
                var recus = MemoryMarshal.Cast<byte, float>(octets);
                Recevoir((drapeaux & AudioClientBufferFlags.Silent) != 0 ? new float[recus.Length] : recus.ToArray());
            };
            prise.RecordingStopped += (_, a) => { if (a.Exception is not null) Interlocked.Exchange(ref _reprise, 1); };
            prise.StartRecording();
            return prise;
        }
        catch { prise.Dispose(); throw; }
    }

    void Recevoir(float[] son)
    {
        lock (_verrou)
        {
            if (!_marche || son.Length == 0) return;
            Combler(son.Length);
            _rendus += son.Length;
            Echantillons?.Invoke(son);
        }
    }

    void Combler(int arrivent)
    {
        var manque = (long)(_horloge.Elapsed.TotalSeconds * Frequence) - _rendus - arrivent;
        if (manque < RetardTolere * Frequence) return;
        manque -= (long)(RetardLaisse * Frequence);
        // Après une mise en veille du PC, des heures peuvent manquer : par tranches, pour ne pas demander des gigaoctets.
        while (manque > 0)
        {
            var part = (int)Math.Min(manque, Frequence);
            _rendus += part; manque -= part;
            Echantillons?.Invoke(new float[part]);
        }
    }

    void Veiller()
    {
        if (!_verrou.TryEnter()) return;
        try
        {
            if (!_marche) return;
            if (Interlocked.Exchange(ref _reprise, 0) == 1) Ouvrir();
            Combler(0);
        }
        finally { _verrou.Exit(); }
    }

    void Fermer()
    {
        var p = _prise; _prise = null;
        if (p is null) return;
        // Dispose attend le fil de capture, qui peut lui-même attendre notre verrou : ailleurs, donc.
        Task.Run(() => { try { p.Dispose(); } catch (COMException) { } });
    }

    public void Dispose()
    {
        lock (_verrou)
        {
            if (_ferme) return;
            _ferme = true; _marche = false;
            _veille.Dispose();
            Fermer();
        }
        _avis.Dispose();
        _enumerateur.Dispose();
    }

    void Changer() => Interlocked.Exchange(ref _reprise, 1);
}
