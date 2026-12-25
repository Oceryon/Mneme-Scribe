using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using Tiron.Parole;
using Tiron.Reunions;

namespace Tiron.Ecrans;

/// <summary>Tout ce qui dure plus longtemps qu'un écran : les transcriptions, celle qui s'écrit, les modèles, les réglages.</summary>
public sealed class Atelier
{
    const string Depot = "https://github.com/Oceryon/Tiron";
    public const string Telechargement = Depot + "/releases/latest/download/Tiron.apk", Site = Depot;
    static readonly TimeSpan DureeDeLaCorbeille = TimeSpan.FromDays(30);

    readonly IAppareil _appareil;
    readonly Queue<Recu> _file = new();
    readonly SemaphoreSlim _tour = new(1, 1);
    readonly List<Reunion> _reunions = [];
    Task? _ouverture;
    CancellationTokenSource? _arretDuTelechargement;
    readonly HashSet<string> _rates = [];
    string? _adresse;
    double _entendu;
    Ecoute? _seul;
    bool _surBatterie, _visible = true;

    public Reglages Reglages { get; }
    public Modeles Modeles { get; }
    public string Racine { get; }
    string Corbeille { get; }

    /// <summary>Ce qui s'écrit en ce moment.</summary>
    public Ecoute? Direct { get; private set; }
    /// <summary>Android a donné le micro à une autre application : un appel, le plus souvent.</summary>
    public bool MicroPris { get; private set; }
    public int EnFile => _file.Count;
    public Avancement? Avance { get; private set; }
    public string? PanneDuTelechargement { get; private set; }
    public string? NouvelleVersion { get; private set; }
    /// <summary>Faux quand l'écran est éteint ou qu'une autre application est devant.</summary>
    public bool Visible
    {
        get => _visible;
        set
        {
            if (_visible == value) return;
            _visible = value;
            Menager();
            if (!value) return;
            Change?.Invoke();
            _ = EcrireCeQuiAttendAsync();
        }
    }

    /// <summary>Accorde l'effort à ce qui se voit et à ce qui reste de batterie. Ni le son ni le texte définitif n'en dépendent.</summary>
    void Menager()
    {
        if (Direct is not { EnDirect: true } d) return;
        var apercus = Visible && !_appareil.BatterieFaible;
        _appareil.Espacer(!Visible);
        if (d.Apercus == apercus) return;
        d.Apercus = apercus;
        Change?.Invoke();
    }

    /// <summary>Les derniers niveaux du micro, pour dessiner l'onde.</summary>
    public double[] Onde { get; } = new double[48];

    /// <summary>Levé de n'importe quel fil.</summary>
    public event Action? Change;
    /// <summary>Une phrase à dire à la personne, où qu'elle soit dans l'application.</summary>
    public event Action<string>? Dit;
    /// <summary>Une adresse à montrer, demandée de l'extérieur.</summary>
    public event Action? Appel;

    public Atelier(IAppareil appareil)
    {
        _appareil = appareil;
        Reglages = Reglages.Lire(Path.Combine(appareil.Donnees, "reglages.json"));
        Modeles = new(Path.Combine(appareil.Donnees, "modeles"));
        Racine = Path.Combine(appareil.Donnees, "transcriptions");
        Corbeille = Path.Combine(appareil.Donnees, "corbeille");
    }

    // Mesuré : sur deux cœurs au lieu de quatre, le même texte coûte 38 % de travail en moins (docs/mesures.md). En charge, autant aller vite.
    Reglage Reglage => new(null, Corrections.Lire(Reglages.Corrections), Repos: 3, Fils: _appareil.Branche ? 0 : 2);

    // ---- Les transcriptions ----

    public IReadOnlyList<Reunion> Reunions { get { lock (_reunions) return [.. _reunions]; } }
    public Reunion? Trouver(string dossier) => Direct is { } d && Path.GetFileName(d.Reunion.Dossier) == dossier && d.EnDirect ? d.Reunion : Reunions.FirstOrDefault(r => Path.GetFileName(r.Dossier) == dossier);

    public Task OuvrirAsync()
    {
        // Un partage qui lance Tiron l'appelle en même temps que la page : sans verrou, la liste se chargerait deux fois.
        lock (_reunions) return _ouverture ??= Task.Run(Ouvrir);
    }

    void Ouvrir()
    {
        Directory.CreateDirectory(Racine);
        foreach (var d in Directory.EnumerateDirectories(Racine))
        {
            if (Reunion.Ouvrir(d) is not { } r) continue;
            // Encore « en cours » à l'ouverture : Android ou la batterie a tout arrêté.
            if (r.EnCours) try { Ecoute.Clore(r); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
            lock (_reunions) _reunions.Add(r);
        }
        Trier();
        if (Directory.Exists(Corbeille))
            foreach (var d in new DirectoryInfo(Corbeille).EnumerateDirectories().Where(d => d.LastWriteTimeUtc < DateTime.UtcNow - DureeDeLaCorbeille).ToList())
                try { d.Delete(true); } catch (IOException) { }
        foreach (var f in Directory.Exists(Recus) ? Directory.EnumerateFiles(Recus) : []) try { File.Delete(f); } catch (IOException) { }
        Change?.Invoke();
    }

    /// <summary>Où l'appareil copie les fichiers qu'on lui confie. Vidé à chaque ouverture.</summary>
    public string Recus => Path.Combine(_appareil.Cache, "recus");

    void Trier() { lock (_reunions) _reunions.Sort((a, b) => b.Date.CompareTo(a.Date)); }

    public void Enregistrer(Reunion r)
    {
        if (Direct?.Reunion == r) Direct.Modifier();
        else lock (r) r.Enregistrer();
        Change?.Invoke();
    }

    /// <summary>Met une transcription de côté pour trente jours. Rend de quoi revenir.</summary>
    public Action Jeter(Reunion r)
    {
        Directory.CreateDirectory(Corbeille);
        var (avant, apres) = (r.Dossier, Path.Combine(Corbeille, $"{Path.GetFileName(r.Dossier)} {Guid.NewGuid().ToString("N")[..6]}"));
        Directory.Move(avant, apres);
        Directory.SetLastWriteTimeUtc(apres, DateTime.UtcNow);
        lock (_reunions) _reunions.Remove(r);
        Change?.Invoke();
        return () => Reprendre(apres);
    }

    public IReadOnlyList<Reunion> Jetees => Directory.Exists(Corbeille) ? [.. Directory.EnumerateDirectories(Corbeille).Select(Reunion.Ouvrir).OfType<Reunion>().OrderByDescending(r => r.Date)] : [];

    public void Reprendre(string jete)
    {
        if (Reunion.Ouvrir(jete) is not { } r) return;
        var place = Reunion.NouveauDossier(Racine, r.Date);
        Directory.Delete(place);
        Directory.Move(jete, place);
        r.Dossier = place;
        lock (_reunions) _reunions.Add(r);
        Trier();
        Change?.Invoke();
    }

    public void ViderLaCorbeille() { if (Directory.Exists(Corbeille)) Directory.Delete(Corbeille, true); Change?.Invoke(); }

    // ---- L'écoute ----

    /// <summary>Commence à écouter. Rend faux si c'est impossible, après l'avoir dit.</summary>
    public async Task<bool> EcouterAsync()
    {
        await OuvrirAsync();
        await _tour.WaitAsync();
        try
        {
            // Une écriture que personne n'a demandée laisse la place : elle reprendra plus tard.
            if (Direct is { Clos: false } seul && seul == _seul) { (Direct, _seul) = (null, null); _rates.Remove(seul.Reunion.Dossier); await seul.AbandonnerAsync(); }
            if (Direct is not null) { if (!Direct.EnDirect) Dire("Un fichier est en train de s'écrire. Attends qu'il finisse, ou arrête-le."); return Direct.EnDirect; }
            if (!Modeles.Prets) { Dire("Il faut d'abord télécharger le modèle de parole."); return false; }
            if (!await _appareil.DemanderLeMicro()) { Dire("Sans le micro, Tiron n'entend rien. Autorise-le dans les paramètres d'Android, à la page de Tiron."); return false; }
            var e = Direct = Ecoute.DuMicro(Modeles, Reglage, Racine, Reglages.GarderLeSon, DateTime.Now, Reglages.EcrirePlusTard);
            Array.Clear(Onde);
            (MicroPris, _entendu) = (false, 0);
            Suivre(e);
            Menager();
            // Avant le micro : Android ne le laisse ouvert, écran éteint, qu'à une application qui l'a dit.
            Prevenir();
            _appareil.Ecouter(son => { e.Recevoir(son); Dessiner(e, son.Length / 16000.0); }, pris => { MicroPris = pris; Prevenir(); Change?.Invoke(); });
            _ = Charger(e);
            return true;
        }
        catch (Exception x) when (x is IOException or UnauthorizedAccessException or InvalidOperationException)
        {
            await Lacher($"L'écoute n'a pas pu commencer : {x.Message}");
            return false;
        }
        finally { _tour.Release(); }
    }

    void Dessiner(Ecoute e, double duree)
    {
        lock (Onde) { Array.Copy(Onde, 1, Onde, 0, Onde.Length - 1); Onde[^1] = e.EnPause ? 0 : e.Niveau; }
        // Vingt minutes sans un mot : la batterie ne doit pas se vider pour une écoute oubliée. On prévient, sans rien arrêter.
        var avant = _entendu;
        _entendu += duree;
        if ((int)(avant / 60) != (int)(_entendu / 60)) Prevenir();
        if ((int)(avant / 30) != (int)(_entendu / 30)) Menager();
    }

    public double[] LireLOnde() { lock (Onde) return [.. Onde]; }

    async Task Charger(Ecoute e)
    {
        try { await e.DemarrerAsync(); }
        catch (Exception x) { await Lacher($"Le modèle de parole ne se charge pas : {x.Message}"); }
    }

    async Task Lacher(string pourquoi)
    {
        _appareil.Taire();
        var e = Direct; Direct = null;
        if (e is not null)
        {
            await e.AbandonnerAsync();
            var r = e.Reunion;
            if (r.EnCours)
                try
                {
                    // Rien d'écrit et moins de trois secondes de son : il n'y a rien à garder.
                    if (r.Repliques.Count == 0 && (r.CheminAudio is null || !e.EnDirect || new FileInfo(r.CheminAudio).Length < 100_000)) Directory.Delete(r.Dossier, true);
                    else { await Task.Run(() => Ecoute.Clore(r)); lock (_reunions) _reunions.Add(r); Trier(); }
                }
                catch (Exception x) when (x is IOException or UnauthorizedAccessException) { }
        }
        _appareil.Veiller(null);
        Dire(pourquoi);
        Change?.Invoke();
    }

    void Suivre(Ecoute e) => e.Change += () => Change?.Invoke();

    public void Pause()
    {
        if (Direct is not { EnDirect: true, Clos: false } d) return;
        d.EnPause = !d.EnPause;
        Prevenir();
    }

    /// <summary>Marque ce qui vient de se dire.</summary>
    public void Marquer()
    {
        if (Direct is not { EnDirect: true, Clos: false } d) return;
        lock (d.Reunion) d.Reunion.Moments.Add(Math.Round(d.Position, 1));
        d.Modifier();
        Dire("Moment marqué.");
    }

    /// <summary>Accorde la notification à ce qui se passe.</summary>
    void Prevenir()
    {
        if (Direct is not { } d) { _appareil.Veiller(Avance is null ? null : new("Téléchargement du modèle", $"{Avance.Recus * 100 / Avance.Total} %", false, false)); return; }
        double silence; lock (d.Reunion) silence = d.PlusTard ? 0 : d.Reunion.SilenceA(d.Position);
        _appareil.Veiller(d.EnDirect
            ? new(d.Clos ? "Tiron finit d'écrire" : d.EnPause ? "Tiron est en pause" : MicroPris ? "Tiron n'entend plus rien" : d.PlusTard ? "Tiron enregistre" : "Tiron écoute",
                MicroPris ? "Une autre application se sert du micro." : !d.EnPause && !d.Clos && silence > 1200 ? $"Rien ne s'est dit depuis {silence / 60:0} minutes." : d.Reunion.Titre, true, d.EnPause)
            : new("Tiron écrit un fichier", d.Reunion.Titre, false, false));
    }

    /// <summary>Finit d'écrire et range la transcription, qui rejoint la liste.</summary>
    public async Task<Reunion?> TerminerAsync()
    {
        if (Direct is not { Clos: false } d) return null;
        if (d.EnDirect) _appareil.Taire();
        var fin = d.TerminerAsync();
        Prevenir();
        try { await fin; }
        catch (Exception x) when (x is IOException or UnauthorizedAccessException) { Dire($"La fin n'a pas pu s'enregistrer : {x.Message}"); }
        lock (_reunions) { _reunions.RemoveAll(r => r.Dossier == d.Reunion.Dossier); _reunions.Add(d.Reunion); }
        Trier();
        d.Dispose();
        Direct = null;
        // S'il reste des fichiers, la notification passe de l'un à l'autre : Android ne la laisserait pas revenir, écran éteint.
        if (_file.TryDequeue(out var suivant)) _ = LancerAsync(suivant);
        else if (AEcrire() is not null) _ = EcrireCeQuiAttendAsync();
        else { _surBatterie = false; Prevenir(); }
        Change?.Invoke();
        return d.Reunion;
    }

    /// <summary>Arrête un fichier en cours et oublie ceux qui attendent. Ce qui est écrit reste.</summary>
    public async Task ArreterLeFichierAsync()
    {
        _file.Clear();
        _surBatterie = false;
        if (Direct is not { EnDirect: false } d) return;
        // Arrêtée exprès : elle ne repart pas toute seule.
        _rates.Add(d.Reunion.Dossier);
        // Une réécriture inachevée ne vaut pas l'ancien texte.
        if (Reunions.Any(r => r.Dossier == d.Reunion.Dossier)) { await d.AbandonnerAsync(); Direct = null; Prevenir(); Change?.Invoke(); }
        else await TerminerAsync();
    }

    // ---- Les fichiers ----

    /// <summary>Prend ce qu'on lui confie : une transcription de Tiron s'ouvre, le reste s'écrit. Rend l'adresse à montrer, s'il y en a une.</summary>
    public async Task<string?> PrendreAsync(IReadOnlyList<Recu> recus)
    {
        await OuvrirAsync();
        string? adresse = null;
        foreach (var f in recus)
        {
            if (Paquet.EnEstUn(f.Nom))
            {
                try
                {
                    var r = await Task.Run(() => Paquet.Ouvrir(f.Chemin, Racine));
                    lock (_reunions) _reunions.Add(r);
                    Trier();
                    adresse = $"lire/{Uri.EscapeDataString(Path.GetFileName(r.Dossier))}";
                    Change?.Invoke();
                }
                catch (Exception e) when (e is IOException or InvalidDataException or UnauthorizedAccessException) { Dire($"« {f.Nom} » ne s'ouvre pas : {e.Message}"); }
                Effacer(f);
                continue;
            }
            if (!Modeles.Prets) { Dire("Il faut d'abord télécharger le modèle de parole."); Effacer(f); continue; }
            if (Direct is not null || _file.Count > 0) { _file.Enqueue(f); Change?.Invoke(); }
            else if (await LancerAsync(f)) adresse = "direct";
        }
        return adresse;
    }

    static void Effacer(Recu f) { try { File.Delete(f.Chemin); } catch (IOException) { } }

    /// <summary>« PTT-20261225-WA0007.opus » ne dit rien à personne : c'est un message vocal de WhatsApp.</summary>
    internal static string Titre(Recu f)
    {
        var nom = Path.GetFileNameWithoutExtension(f.Nom).Trim();
        return nom.StartsWith("PTT-", StringComparison.Ordinal) && DateTime.TryParseExact(nom.Split('-').ElementAtOrDefault(1), "yyyyMMdd", null, System.Globalization.DateTimeStyles.None, out var j)
            ? $"Message vocal du {j.ToString("d MMMM", System.Globalization.CultureInfo.GetCultureInfo("fr-FR"))}" : nom.Length > 0 ? nom : "Fichier reçu";
    }

    async Task<bool> LancerAsync(Recu f)
    {
        try
        {
            var e = await Task.Run(() => Ecoute.DUnFichier(Modeles, Reglage, Racine, Reglages.GarderLeSon, f.Chemin, Titre(f), f.Date));
            Direct = e;
            SuivreLeFichier(e, () => Effacer(f));
            return true;
        }
        catch (Exception x)
        {
            Dire($"« {f.Nom} » n'a pas de son que ce téléphone sache lire. ({x.Message})");
            Effacer(f);
            // Un fichier illisible n'arrête pas les suivants.
            if (_file.TryDequeue(out var suivant)) return await LancerAsync(suivant);
            Prevenir();
            return false;
        }
    }

    void SuivreLeFichier(Ecoute e, Action? apres)
    {
        Suivre(e);
        e.FichierLu += () => _ = Task.Run(async () => { if (Direct == e) await TerminerAsync(); apres?.Invoke(); Dire($"« {e.Reunion.Titre} » est écrit."); });
        Prevenir();
        Change?.Invoke();
        _ = Charger(e);
    }

    /// <summary>Écrit à nouveau une transcription d'après son enregistrement.</summary>
    public async Task ReecrireAsync(Reunion r)
    {
        if (Direct is not null) { Dire("Une autre transcription est en cours."); return; }
        if (!Modeles.Prets) { Dire("Il faut d'abord télécharger le modèle de parole."); return; }
        await EcrireAsync(r);
    }

    async Task EcrireAsync(Reunion r)
    {
        try { Direct = await Task.Run(() => Ecoute.DeNouveau(Modeles, Reglage, r, r.ResteAEcrire && !Reglages.GarderLeSon)); SuivreLeFichier(Direct, null); }
        catch (Exception x) { await Lacher($"L'enregistrement ne se lit pas : {x.Message}"); }
    }

    // ---- Écrire plus tard ----

    /// <summary>Le plus ancien enregistrement qui attend son texte, si c'est le moment de l'écrire.</summary>
    Reunion? AEcrire() => Modeles.Prets && Avance is null && (_surBatterie || _appareil.Branche) ? Reunions.LastOrDefault(r => r.ResteAEcrire && !_rates.Contains(r.Dossier)) : null;

    /// <summary>Écrit les enregistrements qui attendent, l'un après l'autre, si le téléphone est branché.</summary>
    public async Task EcrireCeQuiAttendAsync()
    {
        await OuvrirAsync();
        await _tour.WaitAsync();
        try
        {
            if (Direct is not null) return;
            if (AEcrire() is not { } r) { Prevenir(); return; }
            // Un essai par ouverture : un son illisible ne doit pas tourner en rond.
            _rates.Add(r.Dossier);
            await EcrireAsync(r);
            _seul = Direct;
        }
        finally { _tour.Release(); }
    }

    public Task EcrireMaintenantAsync() { _surBatterie = true; _rates.Clear(); return EcrireCeQuiAttendAsync(); }

    // ---- Les modèles ----

    public async Task TelechargerAsync()
    {
        if (Avance is not null) return;
        PanneDuTelechargement = null;
        var arret = _arretDuTelechargement = new();
        var total = Modeles.Tous.Sum(f => f.Taille);
        Avance = new(total - Modeles.Manque, total);
        var dernier = 0L;
        Prevenir(); Change?.Invoke();
        try
        {
            await Task.Run(() => Modeles.TelechargerAsync(new Suivi(a =>
            {
                Avance = a;
                if (Environment.TickCount64 - dernier < 500) return;
                dernier = Environment.TickCount64;
                Prevenir(); Change?.Invoke();
            }), arret.Token));
        }
        catch (OperationCanceledException) when (arret.IsCancellationRequested) { }
        catch (Exception e) when (e is IOException or HttpRequestException or InvalidDataException or UnauthorizedAccessException or OperationCanceledException) { PanneDuTelechargement = e.Message; }
        Avance = null;
        Prevenir(); Change?.Invoke();
    }

    public void ArreterLeTelechargement() => _arretDuTelechargement?.Cancel();

    sealed class Suivi(Action<Avancement> faire) : IProgress<Avancement> { public void Report(Avancement a) => faire(a); }

    // ---- Les versions ----

    sealed record Publication([property: JsonPropertyName("tag_name")] string Etiquette);

    // En mémoire seulement : retenue d'un lancement à l'autre, elle cacherait une version sortie depuis.
    DateTime _derniereRecherche;

    /// <summary>Regarde s'il existe une version plus récente : à l'ouverture, au retour dans Tiron (dix minutes de répit), ou quand on le demande.</summary>
    /// <returns>Ce qu'il faut en dire.</returns>
    public async Task<string> ChercherUneVersionAsync(bool demandee)
    {
        if (!demandee && (!Reglages.ChercherLesVersions || DateTime.UtcNow - _derniereRecherche < TimeSpan.FromMinutes(10))) return "";
        _derniereRecherche = DateTime.UtcNow;
        try
        {
            using var client = new HttpClient { Timeout = TimeSpan.FromSeconds(15) };
            client.DefaultRequestHeaders.UserAgent.ParseAdd("Tiron");
            var p = await client.GetFromJsonAsync<Publication>("https://api.github.com/repos/Oceryon/Tiron/releases/latest");
            NouvelleVersion = p is not null && Version.TryParse(p.Etiquette.TrimStart('v'), out var v) && Version.TryParse(_appareil.Version, out var la) && v > la ? v.ToString() : null;
            Change?.Invoke();
            return NouvelleVersion is null ? "Tu as la dernière version." : $"Tiron {NouvelleVersion} est disponible.";
        }
        catch (Exception e) when (e is HttpRequestException or OperationCanceledException or JsonException or IOException)
        {
            // Un échec n'est pas une recherche.
            _derniereRecherche = default;
            return "GitHub ne répond pas. Réessaie plus tard.";
        }
    }

    // ---- Ce qui vient de l'extérieur ----

    string? _mot;
    /// <summary>Dit une phrase, ou la garde pour le premier écran qui s'ouvrira.</summary>
    public void Dire(string texte) { if (Dit is { } dit) dit(texte); else _mot = texte; }
    public string? PrendreLeMot() => Interlocked.Exchange(ref _mot, null);

    /// <summary>Une adresse à montrer dès qu'un écran est là pour le faire.</summary>
    public void Aller(string adresse) { _adresse = adresse; Appel?.Invoke(); }
    public string? PrendreLAdresse(object cadre) => cadre == _cadre ? Interlocked.Exchange(ref _adresse, null) : null;

    object? _cadre;
    /// <summary>
    /// La page qui vient de s'ouvrir est désormais la seule à recevoir les adresses et les messages. Android recrée l'écran quand on
    /// change la taille du texte, par exemple : l'ancienne page, que personne ne voit plus, les prendrait à sa place.
    /// </summary>
    public void Afficher(object cadre) => _cadre = cadre;
    public bool Affiche(object cadre) => cadre == _cadre;
}
