using NAudio.Wave;
using NAudio.Wave.SampleProviders;

namespace Mneme.Audio;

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

    /// <summary>Le son du fichier par blocs d'une demi-seconde, à 16 kHz en mono.</summary>
    public static IEnumerable<float[]> Lire(string chemin)
    {
        using var l = new MediaFoundationReader(chemin, new() { RequestFloatOutput = true });
        ISampleProvider s = l.ToSampleProvider();
        if (s.WaveFormat.Channels > 1) s = new EnMono(s);
        if (s.WaveFormat.SampleRate != Captation.Frequence) s = new WdlResamplingSampleProvider(s, Captation.Frequence);
        var t = new float[Captation.Frequence / 2];
        for (int n; (n = s.Read(t.AsSpan())) > 0;) yield return t[..n];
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

    sealed class EnMono(ISampleProvider source) : ISampleProvider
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
                var somme = 0f;
                for (var v = 0; v < _voies; v++) somme += _t[i * _voies + v];
                sortie[i] = somme / _voies;
            }
            return n;
        }
    }
}
