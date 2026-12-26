using Android.App;
using Android.Content;
using Android.Net;
using Tiron.Ecrans;
using Uri = Android.Net.Uri;

namespace Tiron.Mobile;

internal sealed class Telephone : IAppareil
{
    static Context C => global::Android.App.Application.Context;
    readonly Micro _micro = new();
    ILecteur? _lecteur;

    public string Donnees => FileSystem.AppDataDirectory;
    public string Cache => FileSystem.CacheDirectory;
    public string Version => AppInfo.VersionString;
    public ILecteur Lecteur => _lecteur ??= new Lecteur();
    public double Memoire { get; } = LireLaMemoire();
    public bool DonneesMobiles => (C.GetSystemService(Context.ConnectivityService) as ConnectivityManager)?.IsActiveNetworkMetered == true;

    // Android redit à qui la demande sa dernière mesure de la batterie, sans la réveiller.
    static Intent? Batterie => C.RegisterReceiver(null, new IntentFilter(Intent.ActionBatteryChanged));
    public bool Branche => Batterie?.GetIntExtra(global::Android.OS.BatteryManager.ExtraPlugged, 0) > 0;
    public bool BatterieFaible
    {
        get
        {
            if ((C.GetSystemService(Context.PowerService) as global::Android.OS.PowerManager)?.IsPowerSaveMode == true) return true;
            if (Batterie is not { } b || b.GetIntExtra(global::Android.OS.BatteryManager.ExtraPlugged, 0) > 0) return false;
            var (niveau, plein) = (b.GetIntExtra(global::Android.OS.BatteryManager.ExtraLevel, -1), b.GetIntExtra(global::Android.OS.BatteryManager.ExtraScale, 0));
            return niveau >= 0 && plein > 0 && niveau * 100 / plein <= 20;
        }
    }

    static double LireLaMemoire()
    {
        var m = new ActivityManager.MemoryInfo();
        (C.GetSystemService(Context.ActivityService) as ActivityManager)?.GetMemoryInfo(m);
        return m.TotalMem / 1e9;
    }

    public Task<bool> DemanderLeMicro() => MainThread.InvokeOnMainThreadAsync(async () =>
    {
        if (await Permissions.RequestAsync<Permissions.Microphone>() != PermissionStatus.Granted) return false;
        // Refusée, la notification ne se voit pas, mais l'écoute marche.
        if (OperatingSystem.IsAndroidVersionAtLeast(33)) await Permissions.RequestAsync<Permissions.PostNotifications>();
        return true;
    });

    public void Ecouter(Action<float[]> son, Action<bool> muet) => _micro.Ouvrir(son, muet);
    public void Taire() => _micro.Fermer();
    public void Espacer(bool oui)
    {
        _micro.Espace = oui;
        // Lu par l'essai Android : rien à l'écran ne dit que Tiron se ménage, puisqu'on ne le regarde pas.
        global::Android.Util.Log.Info("Tiron", oui ? "Personne ne regarde" : "On regarde");
    }
    public void Veiller(Travail? travail) => Veille.Dire(C, travail);

    public async Task<IReadOnlyList<Recu>> Choisir()
    {
        var types = new FilePickerFileType(new Dictionary<DevicePlatform, IEnumerable<string>> { [DevicePlatform.Android] = ["audio/*", "video/*", "application/ogg", "application/octet-stream"] });
        var choisis = await MainThread.InvokeOnMainThreadAsync(() => FilePicker.Default.PickMultipleAsync(new() { PickerTitle = "Que faut-il écrire ?", FileTypes = types }));
        return await Task.Run(() =>
        {
            var recus = new List<Recu>();
            foreach (var f in choisis ?? [])
            {
                if (f is null) continue;
                // MAUI en a déjà fait une copie dans notre cache.
                var copie = Place(f.FileName, null);
                if (f.FullPath.StartsWith(Cache, StringComparison.Ordinal)) File.Move(f.FullPath, copie); else File.Copy(f.FullPath, copie);
                recus.Add(new(copie, f.FileName, DateTime.Now));
            }
            return recus;
        });
    }

    string Place(string nom, string? type)
    {
        var dossier = Path.Combine(Cache, "recus");
        Directory.CreateDirectory(dossier);
        // Le nom vient d'une autre appli : il n'en reste que l'extension, et seulement si elle en a l'air.
        var fin = Path.GetExtension(nom).ToLowerInvariant();
        if (fin.Length is < 2 or > 6 || !fin.Skip(1).All(char.IsAsciiLetterOrDigit)) fin = global::Android.Webkit.MimeTypeMap.Singleton?.GetExtensionFromMimeType(type) is { } e ? "." + e : "";
        return Path.Combine(dossier, Guid.NewGuid().ToString("N") + fin);
    }

    /// <summary>Copie ce qu'une autre appli partage : elle ne le prête qu'un instant.</summary>
    public Recu? Recevoir(Uri u)
    {
        // Seulement ce qu'une autre appli prête en son nom : un chemin direct pourrait désigner nos propres fichiers.
        if (u.Scheme != ContentResolver.SchemeContent || u.Authority?.StartsWith(C.PackageName!, StringComparison.Ordinal) != false) return null;
        var (nom, date) = ("", DateTime.Now);
        using (var c = C.ContentResolver!.Query(u, null, null, null, null))
            if (c?.MoveToFirst() == true)
            {
                if (c.GetColumnIndex("_display_name") is >= 0 and var n) nom = c.GetString(n) ?? "";
                if (c.GetColumnIndex("last_modified") is >= 0 and var d && c.GetLong(d) is > 0 and var ms) date = DateTimeOffset.FromUnixTimeMilliseconds(ms).LocalDateTime;
            }
        nom = nom.Trim();
        if (nom.Length == 0) nom = "Fichier reçu";
        var copie = Place(nom, C.ContentResolver.GetType(u));
        using (var de = C.ContentResolver.OpenInputStream(u) ?? throw new IOException("l'autre application ne le donne pas"))
        using (var vers = File.Create(copie)) de.CopyTo(vers);
        return new(copie, nom.Length > 120 ? nom[..120] : nom, date);
    }

    public Task Partager(string chemin, string titre)
    {
        var type = Path.GetExtension(chemin) switch { ".txt" => "text/plain", ".docx" => "application/vnd.openxmlformats-officedocument.wordprocessingml.document", _ => "application/octet-stream" };
        return MainThread.InvokeOnMainThreadAsync(() =>
        {
            // Le menu de MAUI ne sait pas écarter Tiron : seule appli à lire ce fichier, il se le renverrait à lui-même sans rien montrer.
            var adresse = AndroidX.Core.Content.FileProvider.GetUriForFile(C, C.PackageName + ".fileProvider", new Java.IO.File(chemin))!;
            var envoi = new Intent(Intent.ActionSend).SetType(type).PutExtra(Intent.ExtraStream, adresse).PutExtra(Intent.ExtraTitle, Path.GetFileName(chemin)).PutExtra(Intent.ExtraSubject, titre).AddFlags(ActivityFlags.GrantReadUriPermission);
            envoi.ClipData = ClipData.NewRawUri("", adresse);
            var menu = Intent.CreateChooser(envoi, titre)!.AddFlags(ActivityFlags.NewTask | ActivityFlags.GrantReadUriPermission);
            menu.PutExtra(Intent.ExtraExcludeComponents, new global::Android.OS.IParcelable[] { new ComponentName(C, "io.github.oceryon.tiron.MainActivity") });
            C.StartActivity(menu);
        });
    }

    public Task Copier(string texte) => MainThread.InvokeOnMainThreadAsync(() => Clipboard.Default.SetTextAsync(texte));
    public void Ouvrir(string adresse) => MainThread.BeginInvokeOnMainThread(async () => { try { await Launcher.Default.OpenAsync(adresse); } catch (ActivityNotFoundException) { } });

    public bool PeutSInstaller => C.PackageManager?.CanRequestPackageInstalls() == true;
    public void DemanderAInstaller()
    {
        try { C.StartActivity(new Intent(global::Android.Provider.Settings.ActionManageUnknownAppSources, Uri.Parse("package:" + C.PackageName)).AddFlags(ActivityFlags.NewTask)); }
        catch (ActivityNotFoundException) { Ouvrir(Atelier.Telechargement); }
    }
    public void Installer(string apk) => MiseAJour.Installer(C, apk);
    public void InstallerPlusTard() => MiseAJour.Prevoir(C, MiseAJour.Bientot);

    public void SuivreLeTheme(string theme) => MainThread.BeginInvokeOnMainThread(() =>
        Microsoft.Maui.Controls.Application.Current!.UserAppTheme = theme switch { "clair" => AppTheme.Light, "sombre" => AppTheme.Dark, _ => AppTheme.Unspecified });
}
