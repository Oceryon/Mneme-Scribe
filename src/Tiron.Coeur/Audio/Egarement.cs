using System.Runtime.InteropServices;
using NAudio.CoreAudioApi;

namespace Tiron.Audio;

/// <summary>Le niveau de tous les appareils actifs, tel que Windows l'affiche dans ses réglages de son. Aucun son n'est lu.</summary>
/// <param name="ordinateur">Vrai pour les sorties, faux pour les micros. Un micro n'a de niveau que si un logiciel s'en sert.</param>
public sealed class Niveaux(bool ordinateur) : IDisposable
{
    readonly MMDeviceEnumerator _enumerateur = new();
    List<(Peripherique Qui, MMDevice Appareil)> _tous = [];
    long _aRelire;

    public IReadOnlyList<(Peripherique Appareil, float Niveau)> Lire()
    {
        try
        {
            // Un casque se branche en cours de réunion, mais pas quatre fois par seconde.
            if (Environment.TickCount64 >= _aRelire)
            {
                Oublier();
                foreach (var p in _enumerateur.EnumerateAudioEndPoints(ordinateur ? DataFlow.Render : DataFlow.Capture, DeviceState.Active)) _tous.Add((new(p.ID, p.FriendlyName), p));
                _aRelire = Environment.TickCount64 + 5000;
            }
            return [.. _tous.Select(t => (t.Qui, t.Appareil.AudioMeterInformation.MasterPeakValue))];
        }
        // Débranché à l'instant : ce sera pour la prochaine fois.
        catch (Exception e) when (e is COMException or InvalidOperationException or InvalidCastException) { _aRelire = 0; return []; }
    }

    void Oublier() { foreach (var (_, p) in _tous) p.Dispose(); _tous = []; }
    public void Dispose() { Oublier(); _enumerateur.Dispose(); }
}

/// <summary>
/// Repère que l'on n'écoute pas le bon appareil : le nôtre se tait, et un autre s'entend. Teams, par exemple, peut parler
/// dans un casque qui n'est pas la sortie habituelle de Windows ; sans cela, la réunion entière serait perdue sans un signe.
/// </summary>
public sealed class Egarement
{
    /// <summary>Regards par seconde attendus.</summary>
    public const int Cadence = 4;
    const float Muet = 0.003f, Audible = 0.01f;
    const int Patience = 8 * Cadence, Preuves = 3 * Cadence, Memoire = 30 * Cadence;
    readonly Dictionary<string, int> _entendus = [];
    readonly HashSet<string> _ecartes = [];
    int _silence;

    /// <summary>Notre appareil a déjà donné du son : c'était le bon, au moins au début.</summary>
    public bool DejaEntendu { get; private set; }

    /// <param name="notre">Le plus fort de ce que nous avons reçu depuis le dernier regard.</param>
    /// <returns>L'appareil qu'il faudrait sans doute écouter, ou null.</returns>
    public Peripherique? Regarder(float notre, string? id, IReadOnlyList<(Peripherique Appareil, float Niveau)> tous)
    {
        if (notre > Muet) { DejaEntendu = true; Reprendre(); return null; }
        // Trois sons isolés en une heure ne prouvent rien.
        if (++_silence % Memoire == 0) _entendus.Clear();
        foreach (var (a, niveau) in tous) if (niveau > Audible && a.Id != id) _entendus[a.Id] = _entendus.GetValueOrDefault(a.Id) + 1;
        if (_silence < Patience) return null;
        return tous.Where(t => t.Appareil.Id != id && !_ecartes.Contains(t.Appareil.Id) && _entendus.GetValueOrDefault(t.Appareil.Id) >= Preuves)
            .OrderByDescending(t => _entendus[t.Appareil.Id]).Select(t => t.Appareil).FirstOrDefault();
    }

    /// <summary>La personne a répondu non : cet appareil n'est plus proposé.</summary>
    public void Ecarter(string id) => _ecartes.Add(id);

    /// <summary>On écoute maintenant autre chose, ou on revient de pause.</summary>
    public void Reprendre() { _silence = 0; _entendus.Clear(); }
}
