using Android.App;
using Android.Content;
using Android.Content.PM;
using Android.OS;
using Tiron.Ecrans;

namespace Tiron.Mobile;

/// <summary>
/// Dit à Android que Tiron travaille : sans cette notification, il couperait le micro écran éteint, et l'écriture au bout de quelques minutes.
/// </summary>
[Service(Name = "io.github.oceryon.tiron.Veille", Exported = false, ForegroundServiceType = ForegroundService.TypeMicrophone | ForegroundService.TypeDataSync)]
public class Veille : Service
{
    const string Canal = "travail", Moment = "moment", Pause = "pause", Terminer = "terminer";
    const int Numero = 1;
    static readonly Lock Verrou = new();
    static Travail? _travail;
    static Veille? _service;
    static bool _demande;

    PowerManager.WakeLock? _eveil;
    bool _micro;

    /// <summary>Peut venir de n'importe quel fil. Null quand il n'y a plus rien à faire.</summary>
    public static void Dire(Context c, Travail? travail)
    {
        lock (Verrou)
        {
            _travail = travail;
            if (_service is { } s) { if (travail is null) s.Finir(); else if (travail.Micro != s._micro) s.Montrer(); else s.Avertir(); return; }
            // Demandé mais pas encore ouvert : il lira « travail » en s'ouvrant, même s'il n'y a déjà plus rien à faire.
            if (travail is null || _demande) return;
            try { c.StartForegroundService(new Intent(c, typeof(Veille))); _demande = true; }
            // Android le refuse à une appli qu'on ne regarde plus. Le travail se fait quand même, tant qu'il le permet.
            catch (Exception e) when (e is Java.Lang.IllegalStateException or Java.Lang.SecurityException) { global::Android.Util.Log.Warn("Tiron", $"Veille : {e}"); }
        }
    }

    public override IBinder? OnBind(Intent? intent) => null;

    public override void OnCreate()
    {
        base.OnCreate();
        Notifications.CreateNotificationChannel(new(Canal, "Écoute et écriture", NotificationImportance.Low) { Description = "Affichée pendant que Tiron écoute ou écrit." });
        _eveil = ((PowerManager)GetSystemService(PowerService)!).NewWakeLock(WakeLockFlags.Partial, "Tiron:travail");
        _eveil!.SetReferenceCounted(false);
    }

    NotificationManager Notifications => (NotificationManager)GetSystemService(NotificationService)!;

    public override StartCommandResult OnStartCommand(Intent? intent, StartCommandFlags flags, int startId)
    {
        if (intent?.Action is { } geste)
        {
            var atelier = Demarrage.Service<Atelier>();
            if (geste == Moment) atelier.Marquer(); else if (geste == Pause) atelier.Pause(); else if (geste == Terminer) _ = Task.Run(atelier.TerminerAsync);
            return StartCommandResult.NotSticky;
        }
        lock (Verrou)
        {
            (_service, _demande) = (this, false);
            Montrer();
            if (_travail is null) Finir();
        }
        return StartCommandResult.NotSticky;
    }

    void Montrer()
    {
        _micro = _travail?.Micro == true;
        var n = Rediger(_travail ?? new("Tiron", "", false, false));
        try
        {
            if (OperatingSystem.IsAndroidVersionAtLeast(29)) StartForeground(Numero, n, _micro && OperatingSystem.IsAndroidVersionAtLeast(30) ? ForegroundService.TypeMicrophone : _micro ? ForegroundService.TypeManifest : ForegroundService.TypeDataSync);
            else StartForeground(Numero, n);
            _eveil?.Acquire();
        }
        catch (Exception e) when (e is Java.Lang.IllegalStateException or Java.Lang.SecurityException) { global::Android.Util.Log.Warn("Tiron", $"Veille : {e}"); }
    }

    void Avertir() => Notifications.Notify(Numero, Rediger(_travail!));

    void Finir()
    {
        if (_eveil?.IsHeld == true) _eveil.Release();
        _service = null;
        StopForeground(StopForegroundFlags.Remove);
        StopSelf();
    }

    /// <summary>Android 15 limite à six heures par jour l'écriture de fichiers sans regarder l'appli.</summary>
    public override void OnTimeout(int startId, ForegroundService fgsType) { lock (Verrou) Finir(); }

    public override void OnDestroy()
    {
        lock (Verrou) { if (_eveil?.IsHeld == true) _eveil.Release(); if (_service == this) _service = null; }
        base.OnDestroy();
    }

    Notification Rediger(Travail t)
    {
        const PendingIntentFlags Fixe = PendingIntentFlags.Immutable | PendingIntentFlags.UpdateCurrent;
        var ouvrir = PendingIntent.GetActivity(this, 0, new Intent(this, typeof(MainActivity)).SetAction(MainActivity.VoirLEcoute), Fixe);
        var n = new Notification.Builder(this, Canal)
            .SetSmallIcon(Resource.Drawable.onde)!.SetContentTitle(t.Titre)!.SetContentText(t.Texte)!
            .SetContentIntent(ouvrir)!.SetOngoing(true)!.SetOnlyAlertOnce(true)!.SetShowWhen(false)!
            // Écran verrouillé : on voit que Tiron écoute, pas le titre de la réunion.
            .SetVisibility(NotificationVisibility.Private)!;
        if (OperatingSystem.IsAndroidVersionAtLeast(31)) n.SetForegroundServiceBehavior((int)NotificationForegroundService.Immediate);
        void Geste(int numero, string geste, string nom) =>
            n.AddAction(new Notification.Action.Builder(null as global::Android.Graphics.Drawables.Icon, nom, PendingIntent.GetService(this, numero, new Intent(this, typeof(Veille)).SetAction(geste), Fixe)).Build());
        if (t.Micro) { Geste(1, Moment, "Marquer"); Geste(2, Pause, t.EnPause ? "Reprendre" : "Pause"); Geste(3, Terminer, "Terminer"); }
        return n.Build()!;
    }
}
