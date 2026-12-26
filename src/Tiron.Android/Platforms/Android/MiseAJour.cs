using Android.App;
using Android.App.Job;
using Android.Content;
using Android.Content.PM;
using Tiron.Ecrans;

namespace Tiron.Mobile;

/// <summary>Android réveille Tiron pour qu'il se mette à jour : une fois par jour en Wi-Fi, et quelques minutes après qu'on l'a quitté.</summary>
[Service(Name = "io.github.oceryon.tiron.MiseAJour", Permission = "android.permission.BIND_JOB_SERVICE", Exported = false)]
public class MiseAJour : JobService
{
    public const int ChaqueJour = 1, Bientot = 2;
    CancellationTokenSource? _arret;

    public static void Prevoir(Context c, int numero)
    {
        // Redemandé à chaque ouverture, le délai d'un jour repartirait de zéro.
        if (c.GetSystemService(JobSchedulerService) is not JobScheduler horaires || horaires.GetPendingJob(numero) is not null) return;
        var b = new JobInfo.Builder(numero, new ComponentName(c, Java.Lang.Class.FromType(typeof(MiseAJour))));
        if (numero == ChaqueJour) b.SetPeriodic(24 * 3600_000L)!.SetRequiredNetworkType(NetworkType.Unmetered)!.SetRequiresBatteryNotLow(true);
        else b.SetMinimumLatency(120_000)!.SetOverrideDeadline(900_000);
        horaires.Schedule(b.Build()!);
    }

    public override bool OnStartJob(JobParameters? p)
    {
        var (atelier, arret) = (Demarrage.Service<Atelier>(), _arret = new());
        // Réveillé sans être ouvert : personne ne regarde.
        if (!MainActivity.Vue) atelier.Visible = false;
        _ = Task.Run(async () =>
        {
            var fait = true;
            try { fait = await atelier.SeMettreAJourAsync(arret.Token); }
            catch (Exception e) { global::Android.Util.Log.Warn("Tiron", $"Mise à jour : {e}"); }
            global::Android.Util.Log.Info("Tiron", $"Mise à jour : {atelier.NouvelleVersion ?? "rien de neuf"}, {(fait ? "fini" : "plus tard")}");
            JobFinished(p, !fait);
        });
        return true;
    }

    public override bool OnStopJob(JobParameters? p) { _arret?.Cancel(); return true; }

    public static void Installer(Context c, string apk)
    {
        var installateur = c.PackageManager!.PackageInstaller;
        // Une demande restée sans réponse garderait 50 Mo pour rien.
        foreach (var s in installateur.MySessions) try { installateur.AbandonSession(s.SessionId); } catch (Java.Lang.SecurityException) { }
        var p = new PackageInstaller.SessionParams(PackageInstallMode.FullInstall);
        p.SetAppPackageName(c.PackageName);
        p.SetSize(new FileInfo(apk).Length);
        // Depuis Android 12, une appli peut se remplacer elle-même sans rien demander. C'est une demande, pas une garantie.
        if (OperatingSystem.IsAndroidVersionAtLeast(31)) p.SetRequireUserAction((int)PackageInstallUserAction.NotRequired);
        var numero = installateur.CreateSession(p);
        try
        {
            using var session = installateur.OpenSession(numero);
            using (var sortie = session.OpenWrite("Tiron.apk", 0, new FileInfo(apk).Length))
            {
                using (var entree = File.OpenRead(apk)) entree.CopyTo(sortie);
                sortie.Flush();
                session.Fsync(sortie);
            }
            // Android complète ce message avec sa réponse : il doit rester modifiable, et ne viser que Tiron.
            var suite = PendingIntent.GetBroadcast(c, numero, new Intent(c, typeof(Installation)).SetPackage(c.PackageName),
                PendingIntentFlags.UpdateCurrent | (OperatingSystem.IsAndroidVersionAtLeast(31) ? PendingIntentFlags.Mutable : 0))!;
            session.Commit(suite.IntentSender);
        }
        catch (Exception e)
        {
            try { installateur.AbandonSession(numero); } catch (Java.Lang.SecurityException) { }
            throw new IOException(e.Message, e);
        }
    }
}

/// <summary>Reçoit la réponse d'Android. Fermé aux autres applis. En cas de succès, Tiron est déjà remplacé.</summary>
[BroadcastReceiver(Name = "io.github.oceryon.tiron.Installation", Exported = false)]
public class Installation : BroadcastReceiver
{
    public override void OnReceive(Context? c, Intent? reponse)
    {
        if (c is null || reponse is null) return;
        var etat = (PackageInstallStatus)reponse.GetIntExtra(PackageInstaller.ExtraStatus, (int)PackageInstallStatus.Failure);
        global::Android.Util.Log.Info("Tiron", $"Installation : {etat} {reponse.GetStringExtra(PackageInstaller.ExtraStatusMessage)}");
        if (etat == PackageInstallStatus.Success) return;
        var atelier = Demarrage.Service<Atelier>();
        if (etat != PackageInstallStatus.PendingUserAction)
        {
            atelier.InstallationRatee(!MainActivity.Vue ? null : etat == PackageInstallStatus.FailureAborted ? "Installation annulée. Rien n'a changé." : $"Android a refusé la nouvelle version ({etat}). Rien n'a changé.");
            return;
        }
#pragma warning disable CA1422 // La façon d'avant Android 13, la seule qui marche partout.
        if (MainActivity.Vue && reponse.GetParcelableExtra(Intent.ExtraIntent) is Intent demande) { c.StartActivity(demande.AddFlags(ActivityFlags.NewTask)); return; }
#pragma warning restore CA1422
        // Android n'ouvre pas de fenêtre pour une appli qu'on ne regarde pas.
        try { c.PackageManager!.PackageInstaller.AbandonSession(reponse.GetIntExtra(PackageInstaller.ExtraSessionId, 0)); } catch (Java.Lang.SecurityException) { }
        atelier.InstallationAConfirmer();
    }
}
