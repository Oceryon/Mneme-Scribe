using SherpaOnnx;

namespace Mneme.Parole;

/// <summary>Un passage parlé, et sa position dans le flux en échantillons.</summary>
public sealed record Passage(long Debut, float[] Son);

/// <summary>Découpe un flux continu en passages parlés, sur les silences.</summary>
public sealed class Decoupeur : IDisposable
{
    const int Fenetre = 512;
    readonly VoiceActivityDetector _detecteur;
    readonly float[] _reste = new float[Fenetre];
    readonly List<float> _recent = [];
    long _base, _recus, _finDuDernier, _debut = -1;
    int _garde;

    /// <summary>Durée au-delà de laquelle le passage est coupé au premier souffle : au-delà de vingt secondes, le modèle lit moins bien.</summary>
    public const float PassageMaximal = 16;

    const float MargeAvant = 0.5f, MargeApres = 0.3f;

    public Decoupeur(Modeles modeles)
    {
        var c = new VadModelConfig { SampleRate = 16000, NumThreads = 1 };
        c.SileroVad.Model = modeles.Chemin(Modeles.Silence);
        // Mesuré sur FLEURS : au seuil habituel de 0,4, les voix douces perdent des mots, et le taux d'erreur double (docs/mesures.md).
        c.SileroVad.Threshold = 0.2f;
        c.SileroVad.MinSilenceDuration = 0.6f;
        c.SileroVad.MinSpeechDuration = 0.2f;
        c.SileroVad.MaxSpeechDuration = PassageMaximal;
        c.SileroVad.WindowSize = Fenetre;
        _detecteur = new VoiceActivityDetector(c, 90);
    }

    public bool Parle => _detecteur.IsSpeechDetected();

    /// <summary>Le passage en cours, pour un aperçu.</summary>
    public Passage? EnCours => _debut < 0 ? null : new(_debut, [.. _recent[(int)(_debut - _base)..]]);

    public IEnumerable<Passage> Ajouter(float[] son)
    {
        var i = 0;
        while (i < son.Length)
        {
            var n = Math.Min(Fenetre - _garde, son.Length - i);
            son.AsSpan(i, n).CopyTo(_reste.AsSpan(_garde));
            i += n; _garde += n;
            if (_garde < Fenetre) break;
            _detecteur.AcceptWaveform([.. _reste]);
            _garde = 0;
            Suivre();
            foreach (var p in Sortir()) yield return p;
        }
    }

    /// <summary>Garde le son récent : de quoi montrer le passage en cours, et rendre à chaque passage ce qui l'entoure.</summary>
    void Suivre()
    {
        const int Elan = 8000;
        _recent.AddRange(_reste);
        _recus += Fenetre;
        if (!Parle) _debut = -1;
        else if (_debut < 0) _debut = Math.Max(_finDuDernier, _recus - Elan);
        var garder = (int)((PassageMaximal + 14) * 16000);
        if (_recent.Count < 2 * garder) return;
        _base += _recent.Count - garder;
        _recent.RemoveRange(0, _recent.Count - garder);
        if (_debut >= 0) _debut = Math.Max(_debut, _base);
    }

    /// <summary>Rend ce qui restait en attente d'un silence.</summary>
    public IEnumerable<Passage> Terminer()
    {
        _detecteur.Flush();
        return Sortir();
    }

    IEnumerable<Passage> Sortir()
    {
        while (!_detecteur.IsEmpty())
        {
            var p = _detecteur.Front();
            _detecteur.Pop();
            var fin = p.Start + p.Samples.Length;
            // Le détecteur coupe au ras des mots, et le modèle lit mal un mot sans attaque ni chute : on rend un peu de ce qui l'entoure.
            var de = Math.Max(Math.Max(p.Start - (long)(MargeAvant * 16000), _finDuDernier), _base);
            var a = Math.Min(fin + (long)(MargeApres * 16000), _base + _recent.Count);
            // Passage coupé au milieu d'une longue tirade : la suite appartient au passage suivant.
            if (Parle) { a = Math.Min(a, fin); _debut = Math.Clamp(fin, _base, _recus); }
            _finDuDernier = a;
            yield return de < a ? new(de, [.. _recent[(int)(de - _base)..(int)(a - _base)]]) : new(p.Start, p.Samples);
        }
    }

    public void Dispose() => _detecteur.Dispose();
}
