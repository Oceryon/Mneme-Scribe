using Android.Content;
using Android.Media;
using Tiron.Ecrans;

namespace Tiron.Mobile;

/// <summary>Réécoute un enregistrement.</summary>
internal sealed class Lecteur : Java.Lang.Object, ILecteur, AudioManager.IOnAudioFocusChangeListener
{
    readonly AudioManager _son = (AudioManager)global::Android.App.Application.Context.GetSystemService(Context.AudioService)!;
    readonly AudioFocusRequestClass _demande;
    MediaPlayer? _lecteur;
    double _vitesse = 1;

    public Lecteur()
    {
        _demande = new AudioFocusRequestClass.Builder(AudioFocus.Gain).SetAudioAttributes(Parole()).SetOnAudioFocusChangeListener(this).Build()!;
    }

    static AudioAttributes Parole() => new AudioAttributes.Builder().SetUsage(AudioUsageKind.Media)!.SetContentType(AudioContentType.Speech)!.Build()!;

    public void Ouvrir(string chemin)
    {
        Fermer();
        var l = new MediaPlayer();
        try { l.SetAudioAttributes(Parole()); l.SetDataSource(chemin); l.Prepare(); }
        catch (Exception e) { l.Release(); throw new InvalidOperationException("Android ne sait pas lire cet enregistrement", e); }
        (_lecteur, Duree) = (l, l.Duration / 1000.0);
    }

    public void Jouer(double depuis)
    {
        if (_lecteur is not { } l) return;
        _son.RequestAudioFocus(_demande);
        l.SeekTo((long)(depuis * 1000), MediaPlayerSeekMode.Closest);
        l.Start();
        Accelerer();
    }

    public void Pause() { if (_lecteur?.IsPlaying == true) _lecteur.Pause(); _son.AbandonAudioFocusRequest(_demande); }

    public void Fermer()
    {
        if (_lecteur is null) return;
        _lecteur.Release();
        (_lecteur, Duree) = (null, 0);
        _son.AbandonAudioFocusRequest(_demande);
    }

    public bool Joue => _lecteur?.IsPlaying == true;
    public double Position => (_lecteur?.CurrentPosition ?? 0) / 1000.0;
    public double Duree { get; private set; }
    public double Vitesse { get => _vitesse; set { _vitesse = value; if (Joue) Accelerer(); } }

    void Accelerer() { if (_lecteur is { } l) l.PlaybackParams = l.PlaybackParams.SetSpeed((float)_vitesse)!; }

    /// <summary>Un appel ou une autre lecture commence : la nôtre s'arrête.</summary>
    public void OnAudioFocusChange(AudioFocus focusChange) { if (focusChange is AudioFocus.Loss or AudioFocus.LossTransient) Pause(); }
}
