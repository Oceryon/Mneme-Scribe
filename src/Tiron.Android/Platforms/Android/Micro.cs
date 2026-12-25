using Android.Media;
using Tiron.Audio;

namespace Tiron.Mobile;

/// <summary>Le micro du téléphone, à 16 kHz en mono.</summary>
internal sealed class Micro
{
    const int Bloc = Son.Frequence / 10, GrosBloc = Son.Frequence / 2;
    CancellationTokenSource? _arret;
    Thread? _fil;
    volatile bool _espace;

    /// <summary>Lire deux fois par seconde au lieu de dix. Android garde deux secondes d'avance : aucun son ne se perd.</summary>
    public bool Espace { set => _espace = value; }

    public void Ouvrir(Action<float[]> son, Action<bool> muet)
    {
        Fermer();
        var micro = Creer();
        var arret = _arret = new();
        _fil = new Thread(() => Lire(micro, son, muet, arret.Token)) { IsBackground = true, Name = "Micro" };
        _fil.Start();
    }

    public void Fermer()
    {
        _arret?.Cancel();
        _fil?.Join(2000);
        (_arret, _fil) = (null, null);
    }

    static AudioRecord Creer()
    {
        var min = AudioRecord.GetMinBufferSize(Son.Frequence, ChannelIn.Mono, Encoding.Pcm16bit);
        // Deux secondes d'avance : le modèle peut occuper tout le téléphone un instant.
        // « Reconnaissance vocale » : Android ne retouche pas le son, là où « micro » coupe parfois les voix éloignées.
        var m = new AudioRecord(AudioSource.VoiceRecognition, Son.Frequence, ChannelIn.Mono, Encoding.Pcm16bit, Math.Max(min, Son.Frequence * 4));
        try
        {
            if (m.State != State.Initialized) throw new InvalidOperationException("le micro ne s'ouvre pas.");
            m.StartRecording();
            if (m.RecordingState != RecordState.Recording) throw new InvalidOperationException("le micro est pris par une autre application.");
            return m;
        }
        catch { m.Release(); throw; }
    }

    void Lire(AudioRecord? micro, Action<float[]> son, Action<bool> muet, CancellationToken arret)
    {
        global::Android.OS.Process.SetThreadPriority(global::Android.OS.ThreadPriority.UrgentAudio);
        var t = new short[GrosBloc];
        var (pris, tours) = (false, 0);
        void Pris(bool la) { if (pris != la) muet(pris = la); }
        while (!arret.IsCancellationRequested)
        {
            var n = micro?.Read(t, 0, _espace ? GrosBloc : Bloc) ?? -1;
            if (n > 0)
            {
                var bloc = new float[n];
                for (var i = 0; i < n; i++) bloc[i] = t[i] / 32768f;
                son(bloc);
                // Pendant un appel, Android laisse le micro ouvert mais n'y met que du silence.
                if ((_espace || ++tours % 5 == 0) && OperatingSystem.IsAndroidVersionAtLeast(29)) Pris(micro!.ActiveRecordingConfiguration?.IsClientSilenced == true);
                continue;
            }
            // Le micro a été retiré, par exemple avec un casque : on le reprend dès qu'il revient.
            micro?.Release(); micro = null;
            Pris(true);
            if (arret.WaitHandle.WaitOne(500)) break;
            try { micro = Creer(); Pris(false); } catch (Exception e) when (e is InvalidOperationException or Java.Lang.Exception) { }
        }
        try { micro?.Stop(); } catch (Java.Lang.IllegalStateException) { }
        micro?.Release();
    }
}
