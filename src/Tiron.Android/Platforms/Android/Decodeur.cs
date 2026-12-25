using Android.Media;
using NAudio.Wave;
using NAudio.Wave.SampleProviders;
using Tiron.Audio;

namespace Tiron.Mobile;

/// <summary>Lit et compresse le son avec ce qu'Android a déjà : messages vocaux, vidéos, musique.</summary>
internal sealed class Decodeur : IDecodeur
{
    const int Attente = 10_000;   // en microsecondes
    const int Patience = 3000;    // attentes de suite, soit une demi-minute

    static (MediaExtractor Extracteur, MediaFormat Format) Ouvrir(string chemin)
    {
        var x = new MediaExtractor();
        try
        {
            x.SetDataSource(chemin);
            for (var i = 0; i < x.TrackCount; i++)
                if (x.GetTrackFormat(i) is { } f && f.GetString(MediaFormat.KeyMime)?.StartsWith("audio/", StringComparison.Ordinal) == true) { x.SelectTrack(i); return (x, f); }
        }
        catch (Exception e) { x.Release(); throw new InvalidDataException("Android ne sait pas l'ouvrir", e); }
        x.Release();
        throw new InvalidDataException("aucun son dedans");
    }

    public TimeSpan Duree(string chemin)
    {
        var (x, f) = Ouvrir(chemin);
        try { if (f.ContainsKey(MediaFormat.KeyDuration)) return TimeSpan.FromMicroseconds(f.GetLong(MediaFormat.KeyDuration)); }
        finally { x.Release(); }
        using var m = new MediaMetadataRetriever();
        m.SetDataSource(chemin);
        return long.TryParse(m.ExtractMetadata(MetadataKey.Duration), out var ms) ? TimeSpan.FromMilliseconds(ms) : TimeSpan.Zero;
    }

    public IEnumerable<float[]> Lire(string chemin, int? canal)
    {
        using var source = new Source(chemin, canal);
        ISampleProvider s = source.WaveFormat.SampleRate == Son.Frequence ? source : new WdlResamplingSampleProvider(source, Son.Frequence);
        while (true)
        {
            var t = new float[Son.Frequence / 2];
            var n = s.Read(t.AsSpan());
            if (n == 0) yield break;
            yield return n == t.Length ? t : t[..n];
        }
    }

    /// <summary>Le son décodé, en mono, à la fréquence du fichier.</summary>
    sealed class Source : ISampleProvider, IDisposable
    {
        readonly MediaExtractor _extracteur;
        readonly MediaCodec _codec;
        readonly MediaCodec.BufferInfo _info = new();
        readonly int? _canal;
        int _voies, _hz, _lu;
        bool _flottant, _toutDonne, _fini;
        float[] _bloc = [];
        public WaveFormat WaveFormat { get; }

        public Source(string chemin, int? canal)
        {
            _canal = canal;
            (_extracteur, var f) = Ouvrir(chemin);
            try
            {
                _codec = MediaCodec.CreateDecoderByType(f.GetString(MediaFormat.KeyMime)!);
                _codec.Configure(f, null, null, 0);
                _codec.Start();
                Prendre(f);
                // Un premier bloc : certains sons annoncent une fréquence et en rendent une autre.
                Suivant();
            }
            catch (Exception e) { Dispose(); throw new InvalidDataException("Android ne sait pas le décoder", e); }
            WaveFormat = WaveFormat.CreateIeeeFloatWaveFormat(_hz, 1);
        }

        void Prendre(MediaFormat f)
        {
            _hz = f.GetInteger(MediaFormat.KeySampleRate);
            _voies = Math.Max(1, f.GetInteger(MediaFormat.KeyChannelCount));
            _flottant = f.ContainsKey("pcm-encoding") && f.GetInteger("pcm-encoding") == (int)Encoding.PcmFloat;
        }

        bool Suivant()
        {
            for (var vide = 0; !_fini; vide++)
            {
                if (vide > Patience) throw new IOException("le décodeur d'Android ne répond plus");
                if (!_toutDonne && _codec.DequeueInputBuffer(Attente) is >= 0 and var entree)
                {
                    using var place = _codec.GetInputBuffer(entree)!;
                    var n = _extracteur.ReadSampleData(place, 0);
                    _toutDonne = n < 0;
                    _codec.QueueInputBuffer(entree, 0, Math.Max(0, n), _toutDonne ? 0 : _extracteur.SampleTime, _toutDonne ? MediaCodecBufferFlags.EndOfStream : 0);
                    if (!_toutDonne) _extracteur.Advance();
                }
                var sortie = _codec.DequeueOutputBuffer(_info, Attente);
                if (sortie == (int)MediaCodecInfoState.OutputFormatChanged) { Prendre(_codec.OutputFormat); continue; }
                if (sortie < 0) continue;
                _fini = (_info.Flags & MediaCodecBufferFlags.EndOfStream) != 0;
                var octets = new byte[_info.Size];
                if (octets.Length > 0)
                {
                    using var son = _codec.GetOutputBuffer(sortie)!;
                    son.Position(_info.Offset);
                    son.Get(octets);
                }
                _codec.ReleaseOutputBuffer(sortie, false);
                if (octets.Length == 0) continue;
                (_bloc, _lu) = (EnMono(octets), 0);
                return true;
            }
            return false;
        }

        float[] EnMono(byte[] octets)
        {
            var taille = _flottant ? 4 : 2;
            var mono = new float[octets.Length / taille / _voies];
            float Un(int i) => _flottant ? BitConverter.ToSingle(octets, i * 4) : BitConverter.ToInt16(octets, i * 2) / 32768f;
            for (var i = 0; i < mono.Length; i++)
                if (_canal is { } c && c < _voies) mono[i] = Un(i * _voies + c);
                else { var s = 0f; for (var v = 0; v < _voies; v++) s += Un(i * _voies + v); mono[i] = s / _voies; }
            return mono;
        }

        public int Read(Span<float> sortie)
        {
            var fait = 0;
            while (fait < sortie.Length)
            {
                if (_lu >= _bloc.Length && !Suivant()) break;
                var n = Math.Min(sortie.Length - fait, _bloc.Length - _lu);
                _bloc.AsSpan(_lu, n).CopyTo(sortie[fait..]);
                (_lu, fait) = (_lu + n, fait + n);
            }
            return fait;
        }

        public void Dispose() { try { _codec?.Release(); } finally { _extracteur.Release(); } }
    }

    public string Compresser(string wav)
    {
        var (m4a, provisoire) = (Path.ChangeExtension(wav, ".m4a"), Path.ChangeExtension(wav, ".provisoire.m4a"));
        try
        {
            TimeSpan avant;
            using (var l = new WaveFileReader(wav))
            {
                avant = l.TotalTime;
                if (avant < TimeSpan.FromSeconds(1)) return wav;
                EnAac(l, provisoire);
            }
            // L'original ne s'efface qu'une fois sa copie relue, et aussi longue que lui.
            if (Math.Abs((Duree(provisoire) - avant).TotalSeconds) > 1) { File.Delete(provisoire); return wav; }
            File.Move(provisoire, m4a, true);
            File.Delete(wav);
            return m4a;
        }
        catch (Exception e)
        {
            // Le WAV reste : plus lourd, mais entier.
            global::Android.Util.Log.Warn("Tiron", $"Compression : {e}");
            try { File.Delete(provisoire); } catch (IOException) { }
            return wav;
        }
    }

    static void EnAac(WaveFileReader l, string chemin)
    {
        const string Aac = "audio/mp4a-latm";
        var (hz, voies) = (l.WaveFormat.SampleRate, l.WaveFormat.Channels);
        using var f = MediaFormat.CreateAudioFormat(Aac, hz, voies);
        f.SetInteger(MediaFormat.KeyAacProfile, (int)MediaCodecProfileType.Aacobjectlc);
        f.SetInteger(MediaFormat.KeyBitRate, 48_000 * voies);
        var codec = MediaCodec.CreateEncoderByType(Aac);
        var fichier = new MediaMuxer(chemin, MuxerOutputType.Mpeg4);
        var ouvert = false;
        try
        {
            codec.Configure(f, null, null, MediaCodecConfigFlags.Encode);
            codec.Start();
            var info = new MediaCodec.BufferInfo();
            var tampon = new byte[4096];
            var (piste, donne, vide, toutDonne) = (0, 0L, 0, false);
            while (true)
            {
                if (++vide > Patience) throw new IOException("l'encodeur d'Android ne répond plus");
                if (!toutDonne && codec.DequeueInputBuffer(Attente) is >= 0 and var entree)
                {
                    using var place = codec.GetInputBuffer(entree)!;
                    place.Clear();
                    var n = l.Read(tampon, 0, Math.Min(tampon.Length, place.Remaining()) / l.WaveFormat.BlockAlign * l.WaveFormat.BlockAlign);
                    var quand = donne * 1_000_000 / l.WaveFormat.AverageBytesPerSecond;
                    if (n > 0) place.Put(tampon, 0, n);
                    toutDonne = n == 0;
                    codec.QueueInputBuffer(entree, 0, n, quand, toutDonne ? MediaCodecBufferFlags.EndOfStream : 0);
                    donne += n;
                }
                var sortie = codec.DequeueOutputBuffer(info, toutDonne ? Attente : 0);
                if (sortie == (int)MediaCodecInfoState.OutputFormatChanged) { piste = fichier.AddTrack(codec.OutputFormat); fichier.Start(); ouvert = true; continue; }
                if (sortie < 0) { if (!toutDonne) vide = 0; continue; }
                vide = 0;
                using (var son = codec.GetOutputBuffer(sortie)!)
                    if (info.Size > 0 && (info.Flags & MediaCodecBufferFlags.CodecConfig) == 0 && ouvert) fichier.WriteSampleData(piste, son, info);
                codec.ReleaseOutputBuffer(sortie, false);
                if ((info.Flags & MediaCodecBufferFlags.EndOfStream) != 0) break;
            }
            fichier.Stop();
        }
        finally { codec.Release(); fichier.Release(); }
    }
}
