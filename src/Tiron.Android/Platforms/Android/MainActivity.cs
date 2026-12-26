using Android.App;
using Android.Content;
using Android.Content.PM;
using Android.Graphics.Drawables;
using Android.OS;
using Android.Views;
using AndroidX.Core.View;
using Tiron.Ecrans;
using Uri = Android.Net.Uri;

namespace Tiron.Mobile;

// SingleTask : un message vocal partagé arrive dans Tiron déjà ouvert, pas dans une deuxième copie.
[Activity(Name = "io.github.oceryon.tiron.MainActivity", Theme = "@style/Maui.SplashTheme", MainLauncher = true, LaunchMode = LaunchMode.SingleTask,
    WindowSoftInputMode = SoftInput.AdjustResize,
    ConfigurationChanges = ConfigChanges.ScreenSize | ConfigChanges.Orientation | ConfigChanges.UiMode | ConfigChanges.ScreenLayout
        | ConfigChanges.SmallestScreenSize | ConfigChanges.Density | ConfigChanges.Keyboard | ConfigChanges.KeyboardHidden)]
[IntentFilter([Intent.ActionSend, Intent.ActionSendMultiple], Categories = [Intent.CategoryDefault], DataMimeTypes = ["audio/*", "video/*", "application/ogg", "application/octet-stream"])]
[IntentFilter([Intent.ActionView], Categories = [Intent.CategoryDefault], DataScheme = "content", DataMimeType = "application/octet-stream")]
public class MainActivity : MauiAppCompatActivity
{
    public const string VoirLEcoute = "io.github.oceryon.tiron.VOIR";
    /// <summary>Posé par le raccourci « Écouter », que seuls l'écran d'accueil et Tiron peuvent appeler : une autre appli ne doit pas ouvrir le micro.</summary>
    internal static bool EcouterEnArrivant;

    protected override void OnCreate(Bundle? etat)
    {
        base.OnCreate(etat);
        PoserLeRaccourci();
        MiseAJour.Prevoir(this, MiseAJour.ChaqueJour);
        SuivreLeClavier();
        // Rouverte depuis les applis récentes, l'activité reçoit encore son ancien message : il a déjà servi.
        if (etat is null && Intent is { } message && !message.Flags.HasFlag(ActivityFlags.LaunchedFromHistory)) Recevoir(message);
    }

    Branchement? _branchement;
    /// <summary>Quelqu'un voit Tiron. Faux quand Android l'a réveillé sans l'ouvrir.</summary>
    internal static bool Vue { get; private set; }

    protected override void OnStart()
    {
        base.OnStart();
        RegisterReceiver(_branchement = new(), new IntentFilter(Intent.ActionPowerConnected));
        Vue = true;
        Demarrage.Service<Atelier>().Visible = true;
    }

    protected override void OnStop()
    {
        Vue = false;
        Demarrage.Service<Atelier>().Visible = false;
        if (_branchement is not null) UnregisterReceiver(_branchement);
        _branchement = null;
        base.OnStop();
    }

    /// <summary>Le téléphone vient d'être branché, Tiron ouvert : c'est le moment d'écrire ce qui attend.</summary>
    sealed class Branchement : BroadcastReceiver
    {
        public override void OnReceive(Context? c, Intent? message) => _ = Demarrage.Service<Atelier>().EcrireCeQuiAttendAsync();
    }

    protected override void OnNewIntent(Intent? intent)
    {
        base.OnNewIntent(intent);
        if (intent is not null) Recevoir(intent);
    }

    protected override void OnResume()
    {
        base.OnResume();
        _ = Demarrage.Service<Atelier>().ChercherUneVersionAsync(false);
        if (!EcouterEnArrivant) return;
        EcouterEnArrivant = false;
        var atelier = Demarrage.Service<Atelier>();
        MainThread.BeginInvokeOnMainThread(async () => { if (await atelier.EcouterAsync()) atelier.Aller("direct"); });
    }

    void Recevoir(Intent message)
    {
        var atelier = Demarrage.Service<Atelier>();
        if (message.Action == VoirLEcoute) { if (atelier.Direct is not null) atelier.Aller("direct"); return; }
        var fichiers = new List<Uri>();
        if (message.Action == Intent.ActionView && message.Data is { } vu) fichiers.Add(vu);
        else if (message.Action is Intent.ActionSend or Intent.ActionSendMultiple && message.ClipData is { } lot)
            for (var i = 0; i < Math.Min(lot.ItemCount, 50); i++) { if (lot.GetItemAt(i)?.Uri is { } u) fichiers.Add(u); }
#pragma warning disable CA1422 // La façon d'avant Android 13, la seule qui marche partout.
        if (fichiers.Count == 0 && message.Action == Intent.ActionSend && message.GetParcelableExtra(Intent.ExtraStream) is Uri seul) fichiers.Add(seul);
#pragma warning restore CA1422
        if (fichiers.Count == 0) return;
        var telephone = (Telephone)Demarrage.Service<IAppareil>();
        _ = Task.Run(async () =>
        {
            // La première ouverture vide le dossier des fichiers reçus : pas après y avoir mis ceux-ci.
            await atelier.OuvrirAsync();
            var recus = new List<Recu>();
            foreach (var u in fichiers)
                try { if (telephone.Recevoir(u) is { } r) recus.Add(r); }
                catch (Exception e) when (e is IOException or Java.Lang.Exception) { atelier.Dire($"Ce fichier n'a pas pu être pris : {e.Message}"); }
            if (recus.Count > 0 && await atelier.PrendreAsync(recus) is { } adresse) atelier.Aller(adresse);
        });
    }

    /// <summary>
    /// L'appli occupe tout l'écran, et Android n'y fait pas de place au clavier : il recouvrirait le champ où l'on écrit.
    /// Un témoin invisible, à part des vues que gère MAUI, apprend quand il s'ouvre et de combien.
    /// </summary>
    void SuivreLeClavier()
    {
        if (Window?.DecorView is not ViewGroup fenetre) return;
        var temoin = new global::Android.Views.View(this);
        fenetre.AddView(temoin, 0, new ViewGroup.LayoutParams(0, 0));
        ViewCompat.SetOnApplyWindowInsetsListener(temoin, new Clavier());
    }

    sealed class Clavier : Java.Lang.Object, IOnApplyWindowInsetsListener
    {
        public WindowInsetsCompat? OnApplyWindowInsets(global::Android.Views.View? temoin, WindowInsetsCompat? place)
        {
            if (temoin is not null && (ViewCompat.GetRootWindowInsets(temoin) ?? place) is { } tout)
            {
                int Bas(int genre) => tout.GetInsets(genre)?.Bottom ?? 0;
                // La page s'arrête déjà au-dessus de la barre de navigation, que le clavier recouvre.
                var hauteur = Math.Max(0, Bas(WindowInsetsCompat.Type.Ime()) - Bas(WindowInsetsCompat.Type.SystemBars()));
                PagePrincipale.Degager(hauteur / (temoin.Resources?.DisplayMetrics?.Density ?? 1));
            }
            return place;
        }
    }

    /// <summary>Le menu de l'icône, quand on appuie longuement dessus. On peut aussi en faire une icône à part.</summary>
    void PoserLeRaccourci()
    {
        if (GetSystemService(ShortcutService) is not ShortcutManager raccourcis) return;
        raccourcis.SetDynamicShortcuts([new ShortcutInfo.Builder(this, "ecouter").SetShortLabel("Écouter").SetIcon(Icon.CreateWithResource(this, ApplicationInfo!.Icon))
            .SetIntent(new Intent(this, typeof(RaccourciActivity)).SetAction(Intent.ActionMain)).Build()]);
    }
}

/// <summary>Le raccourci « Écouter ». Fermée aux autres applis.</summary>
[Activity(Name = "io.github.oceryon.tiron.Raccourci", Exported = false, NoHistory = true, ExcludeFromRecents = true, Theme = "@android:style/Theme.NoDisplay")]
public class RaccourciActivity : Activity
{
    protected override void OnCreate(Bundle? etat)
    {
        base.OnCreate(etat);
        MainActivity.EcouterEnArrivant = true;
        StartActivity(new Intent(this, typeof(MainActivity)).AddFlags(ActivityFlags.NewTask));
        Finish();
    }
}
