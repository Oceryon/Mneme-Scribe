using NAudio.Wave;
using NAudio.Wave.SampleProviders;

namespace Tiron.Audio;

/// <summary>Un bout d'enregistrement : le fichier, ou null pour du silence, d'où il part et ce qu'il dure, en secondes.</summary>
public sealed record Morceau(string? Chemin, double Debut, double Duree);

/// <summary>Lit un fichier audio ou vidéo que Windows sait décoder, et range l'enregistrement d'une réunion.</summary>
public static class Fichier
{
    /// <summary>Extensions que Windows décode sans rien installer.</summary>
    public static readonly string[] Extensions = [".mp3", ".m4a", ".aac", ".wav", ".wma", ".flac", ".mp4", ".m4v", ".mov", ".wmv", ".avi", ".mkv", ".3gp"];

    public static TimeSpan Duree(string chemin)
    {
        using var l = new MediaFoundationReader(chemin);
        return l.TotalTime;
    }

    public static int Voies(string chemin) { using var l = new MediaFoundationReader(chemin); return l.WaveFormat.Channels; }

    /// <summary>Le son du fichier par blocs d'une demi-seconde, à 16 kHz en mono.</summary>
    /// <param name="canal">N'écouter que ce canal ; null pour les mêler.</param>
    public static IEnumerable<float[]> Lire(string chemin, int? canal = null)
    {
        using var l = new MediaFoundationReader(chemin, new() { RequestFloatOutput = true });
        ISampleProvider s = l.ToSampleProvider();
        if (s.WaveFormat.Channels > 1) s = new EnMono(s, canal < s.WaveFormat.Channels ? canal : null);
        if (s.WaveFormat.SampleRate != Captation.Frequence) s = new WdlResamplingSampleProvider(s, Captation.Frequence);
        var t = new float[Captation.Frequence / 2];
        for (int n; (n = s.Read(t.AsSpan())) > 0;) yield return t[..n];
    }

    /// <summary>Met des bouts d'enregistrement à la suite, chacun exactement de sa durée pour que le texte tombe juste. Rend le fichier obtenu.</summary>
    /// <param name="wav">Où l'écrire ; il est ensuite compressé.</param>
    public static string Assembler(IReadOnlyList<Morceau> morceaux, string wav, IProgress<double>? avance, CancellationToken arret)
    {
        const int Hz = Captation.Frequence;
        // Micro et son du PC restent chacun de leur côté ; un morceau qui n'a qu'une voie l'a des deux.
        var voies = morceaux.Max(m => m.Chemin is null ? 1 : Math.Min(2, Voies(m.Chemin)));
        var total = Math.Max(1, morceaux.Sum(m => m.Duree));
        var avant = 0.0;
        using (var w = new WaveFileWriter(wav, new WaveFormat(Hz, 16, voies)))
            foreach (var m in morceaux)
            {
                var (debut, reste) = ((long)(m.Debut * Hz), (long)(m.Duree * Hz));
                if (m.Chemin is not null)
                {
                    using var gauche = Lire(m.Chemin, voies > 1 ? 0 : null).GetEnumerator();
                    using var droite = voies > 1 ? Lire(m.Chemin, 1).GetEnumerator() : null;
                    while (reste > 0 && gauche.MoveNext() && droite?.MoveNext() != false)
                    {
                        arret.ThrowIfCancellationRequested();
                        var (g, d) = (gauche.Current, droite?.Current);
                        var de = (int)Math.Min(debut, g.Length); debut -= de;
                        for (; de < g.Length && reste > 0; de++, reste--)
                        {
                            w.WriteSample(Math.Clamp(g[de], -1, 1));
                            if (d is not null) w.WriteSample(de < d.Length ? Math.Clamp(d[de], -1, 1) : 0);
                        }
                        avance?.Report(0.7 * (avant + m.Duree - reste / (double)Hz) / total);
                    }
                }
                for (; reste > 0; reste--) for (var v = 0; v < voies; v++) w.WriteSample(0);
                avant += m.Duree;
            }
        arret.ThrowIfCancellationRequested();
        var fichier = Compresser(wav);
        avance?.Report(1);
        return fichier;
    }

    /// <summary>Compresse l'enregistrement (WAV vers M4A), puis efface le WAV. Rend le fichier qui reste.</summary>
    public static string Compresser(string wav)
    {
        var m4a = Path.ChangeExtension(wav, ".m4a");
        var provisoire = Path.ChangeExtension(wav, ".provisoire.m4a");
        try
        {
            TimeSpan avant;
            using (var l = new WaveFileReader(wav))
            {
                avant = l.TotalTime;
                if (avant < TimeSpan.FromSeconds(1)) return wav;
                // L'encodeur AAC de Windows n'accepte que 44,1 et 48 kHz.
                MediaFoundationEncoder.EncodeToAac(new WdlResamplingSampleProvider(l.ToSampleProvider(), 48000).ToWaveProvider16(), provisoire, 96000);
            }
            // L'original ne s'efface qu'une fois sa copie relue, et aussi longue que lui.
            if (Math.Abs((Duree(provisoire) - avant).TotalSeconds) > 1) { File.Delete(provisoire); return wav; }
            File.Move(provisoire, m4a, true);
            File.Delete(wav);
            return m4a;
        }
        catch (Exception e) when (e is System.Runtime.InteropServices.COMException or IOException or InvalidOperationException)
        {
            try { File.Delete(provisoire); } catch (IOException) { }
            return wav;
        }
    }

    sealed class EnMono(ISampleProvider source, int? canal) : ISampleProvider
    {
        readonly int _voies = source.WaveFormat.Channels;
        float[] _t = [];
        public WaveFormat WaveFormat { get; } = WaveFormat.CreateIeeeFloatWaveFormat(source.WaveFormat.SampleRate, 1);
        public int Read(Span<float> sortie)
        {
            if (_t.Length < sortie.Length * _voies) _t = new float[sortie.Length * _voies];
            var n = source.Read(_t.AsSpan(0, sortie.Length * _voies)) / _voies;
            for (var i = 0; i < n; i++)
            {
                if (canal is { } c) { sortie[i] = _t[i * _voies + c]; continue; }
                var somme = 0f;
                for (var v = 0; v < _voies; v++) somme += _t[i * _voies + v];
                sortie[i] = somme / _voies;
            }
            return n;
        }
    }
}
