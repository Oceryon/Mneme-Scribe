using Tiron.Parole;

namespace Tiron.Ecrans;

/// <summary>
/// Tiron installe seul ses nouvelles versions : il les cherche à l'ouverture et une fois par jour, les télécharge en Wi-Fi,
/// et ne les installe que quand personne ne s'en sert, car Android le ferme pour le remplacer.
/// </summary>
public sealed partial class Atelier
{
    const string Apk = "Tiron.apk", Publications = Depot + "/releases/";
    readonly SemaphoreSlim _versions = new(1);
    // En mémoire seulement : retenue d'un lancement à l'autre, elle cacherait une version sortie depuis.
    DateTime _derniereRecherche, _installation;
    /// <summary>Le fichier de la nouvelle version, présent ou à télécharger.</summary>
    Modeles? _paquet;

    public string? NouvelleVersion { get; private set; }
    public long TailleDeLaVersion { get; private set; }
    /// <summary>Où en est son téléchargement, en pour cent.</summary>
    public int? AvanceDeLaVersion { get; private set; }
    public bool VersionPrete => _paquet?.Prets == true;
    /// <summary>Ce téléphone veut une confirmation à chaque fois : Tiron ne peut pas s'installer sans être regardé.</summary>
    public bool AConfirmer => NouvelleVersion is not null && Reglages.AConfirmer == NouvelleVersion;
    /// <summary>Android est en train de remplacer Tiron. Sans réponse après une minute, c'est qu'il ne l'a pas fait.</summary>
    public bool SeRemplace => DateTime.UtcNow - _installation < TimeSpan.FromMinutes(1);
    bool Libre => Direct is null && EnFile == 0 && Avance is null && !_appareil.Lecteur.Joue;

    /// <summary>Regarde s'il existe une version plus récente : à l'ouverture, au retour dans Tiron (dix minutes de répit), ou quand on le demande.</summary>
    /// <returns>Ce qu'il faut en dire.</returns>
    public async Task<string> ChercherUneVersionAsync(bool demandee)
    {
        if (!demandee && (!Reglages.ChercherLesVersions || DateTime.UtcNow - _derniereRecherche < TimeSpan.FromMinutes(10))) { Preparer(); return ""; }
        _derniereRecherche = DateTime.UtcNow;
        try
        {
            var (neuve, fichier) = await Task.Run(DerniereAsync);
            await _versions.WaitAsync();
            try
            {
                Ranger(neuve);
                _paquet = neuve is null ? null
                    : new(Path.Combine(Versions, neuve), [fichier!], $"{Publications}download/v{neuve}/");
                TailleDeLaVersion = fichier?.Taille ?? 0;
                NouvelleVersion = neuve;
            }
            finally { _versions.Release(); }
            Change?.Invoke();
            Preparer();
            return neuve is null ? "Tu as la dernière version." : $"Tiron {neuve} est disponible.";
        }
        catch (Exception e) when (e is HttpRequestException or OperationCanceledException or IOException)
        {
            // Un échec n'est pas une recherche.
            _derniereRecherche = default;
            // Lu par l'essai Android ; l'écran, lui, n'en dit rien.
            Console.WriteLine($"Recherche d'une version : {e.Message}");
            return "GitHub ne répond pas. Réessaie plus tard.";
        }
    }

    /// <summary>
    /// La version publiée, si elle est plus récente. Par les pages de GitHub, sans son guichet pour programmes : celui-ci ne répond que
    /// soixante fois par heure à une même adresse, que des milliers de téléphones partagent en données mobiles.
    /// </summary>
    async Task<(string?, FichierModele?)> DerniereAsync()
    {
        using var client = new HttpClient(new HttpClientHandler { AllowAutoRedirect = false }) { Timeout = TimeSpan.FromSeconds(15) };
        client.DefaultRequestHeaders.UserAgent.ParseAdd("Tiron");
        // « latest » renvoie vers la page de la dernière version, qui porte son numéro.
        using var page = await client.SendAsync(new(HttpMethod.Head, Publications + "latest"));
        if (page.Headers.Location?.ToString() is not { } vers || !Version.TryParse(vers[(vers.LastIndexOf('/') + 1)..].TrimStart('v'), out var v)) throw new HttpRequestException($"Réponse inattendue de GitHub : {(int)page.StatusCode}");
        if (!Version.TryParse(_appareil.Version, out var la) || v <= la) return default;
        using var suivi = new HttpClient { Timeout = TimeSpan.FromSeconds(15) };
        suivi.DefaultRequestHeaders.UserAgent.ParseAdd("Tiron");
        using var apk = await suivi.SendAsync(new(HttpMethod.Head, $"{Publications}download/v{v}/{Apk}"));
        using var empreinte = await suivi.GetAsync($"{Publications}download/v{v}/{Apk}.sha256");
        // Entre la sortie d'une version et l'arrivée de son APK, il se passe quelques secondes : elle attendra la prochaine fois.
        if (apk.StatusCode == System.Net.HttpStatusCode.NotFound || empreinte.StatusCode == System.Net.HttpStatusCode.NotFound) return default;
        apk.EnsureSuccessStatusCode();
        var lue = (await empreinte.EnsureSuccessStatusCode().Content.ReadAsStringAsync()).Trim();
        var taille = apk.Content.Headers.ContentLength ?? 0;
        if (taille == 0 || lue.Length < 64) throw new HttpRequestException("Réponse incomplète de GitHub");
        return (v.ToString(), new(Apk, taille, lue[..64].ToLowerInvariant()));
    }

    string Versions => Path.Combine(_appareil.Cache, "versions");

    /// <summary>Efface les fichiers des versions déjà installées ou dépassées.</summary>
    void Ranger(string? garder)
    {
        if (!Directory.Exists(Versions)) return;
        foreach (var d in Directory.EnumerateDirectories(Versions).Where(d => Path.GetFileName(d) != garder).ToList())
            try { Directory.Delete(d, true); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
    }

    /// <summary>Télécharge d'avance, sans le demander : en Wi-Fi seulement, et si Android laisse Tiron s'installer.</summary>
    void Preparer()
    {
        if (Reglages.ChercherLesVersions && NouvelleVersion is not null && !VersionPrete && !_appareil.DonneesMobiles && _appareil.PeutSInstaller) _ = TelechargerLaVersionAsync(default);
    }

    /// <returns>Ce qui l'a empêché, ou null.</returns>
    async Task<string?> TelechargerLaVersionAsync(CancellationToken arret)
    {
        await _versions.WaitAsync(arret);
        try
        {
            if (_paquet is not { Prets: false } paquet) return null;
            AvanceDeLaVersion = 0;
            Change?.Invoke();
            await Task.Run(() => paquet.TelechargerAsync(new Suivi(a =>
            {
                var part = (int)(a.Recus * 100 / a.Total);
                if (part == AvanceDeLaVersion) return;
                AvanceDeLaVersion = part;
                Change?.Invoke();
            }), arret), arret);
            return null;
        }
        catch (Exception e) when (e is IOException or HttpRequestException or InvalidDataException or UnauthorizedAccessException or OperationCanceledException) { return e.Message; }
        finally
        {
            AvanceDeLaVersion = null;
            _versions.Release();
            Change?.Invoke();
            // Tiron a pu être quitté pendant le téléchargement.
            if (!Visible) InstallerBientot();
        }
    }

    /// <summary>Tiron n'est plus devant : dans quelques minutes, si rien n'est en cours, Android pourra le remplacer.</summary>
    void InstallerBientot() { if (Reglages.ChercherLesVersions && VersionPrete && !AConfirmer && _appareil.PeutSInstaller) _appareil.InstallerPlusTard(); }

    /// <summary>
    /// Android réveille Tiron pour ça, écran éteint le plus souvent : chercher, télécharger, installer.
    /// </summary>
    /// <returns>Faux s'il faut revenir plus tard.</returns>
    public async Task<bool> SeMettreAJourAsync(CancellationToken arret)
    {
        if (!Reglages.ChercherLesVersions || !_appareil.PeutSInstaller || Visible) return true;
        if (!Libre) return false;
        await ChercherUneVersionAsync(false);
        if (NouvelleVersion is null || AConfirmer) return true;
        if (!VersionPrete)
        {
            if (_appareil.DonneesMobiles) return true;
            if (await TelechargerLaVersionAsync(arret) is not null) return false;
        }
        return await InstallerAsync(false);
    }

    async Task<bool> InstallerAsync(bool demandee)
    {
        await _tour.WaitAsync();
        try
        {
            if (!Libre || !demandee && Visible || _paquet is not { Prets: true } paquet) return false;
            _installation = DateTime.UtcNow;
            Change?.Invoke();
            await Task.Run(() => _appareil.Installer(paquet.Chemin(new(Apk, 0, ""))));
            return true;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidOperationException) { InstallationRatee(demandee ? $"L'installation n'a pas pu commencer : {e.Message}" : null); return false; }
        finally { _tour.Release(); }
    }

    /// <summary>La personne ne veut pas attendre.</summary>
    public async Task MettreAJourAsync()
    {
        if (!_appareil.PeutSInstaller) { _appareil.DemanderAInstaller(); return; }
        if (!Libre) { Dire("Tiron se fermera pour s'installer. Termine d'abord ce qui est en cours."); return; }
        if (!VersionPrete && await TelechargerLaVersionAsync(default) is { } panne) { Dire($"La nouvelle version n'a pas pu être prise : {panne}"); return; }
        await InstallerAsync(true);
    }

    /// <summary>Android n'a pas remplacé Tiron.</summary>
    public void InstallationRatee(string? pourquoi)
    {
        _installation = default;
        if (pourquoi is not null) Dire(pourquoi);
        Change?.Invoke();
    }

    /// <summary>Android veut qu'on lui confirme l'installation, et personne ne regarde. Ce sera un bouton, à la prochaine ouverture.</summary>
    public void InstallationAConfirmer()
    {
        Reglages.AConfirmer = NouvelleVersion;
        Reglages.Enregistrer();
        InstallationRatee(null);
    }

    /// <summary>Dit une fois que Tiron a changé de version, puisqu'il l'a fait sans qu'on le voie.</summary>
    public void DireLaVersion()
    {
        var avant = Reglages.DerniereVersion;
        if (avant == _appareil.Version) return;
        Reglages.DerniereVersion = _appareil.Version;
        Reglages.Enregistrer();
        if (avant is not null) Dire($"Tiron s'est mis à jour : version {_appareil.Version}.");
    }
}
