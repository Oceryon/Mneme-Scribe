// Fait semblant d'être un téléphone : le « micro » joue un fichier, à la vitesse de la parole.
//   dotnet run --project outils/Telephone -- <dossier de données> <son pour le micro> [port]
// Le dossier de données contient « modeles ». Les fichiers à « choisir » sont ceux de son dossier « a-choisir ».
using System.Diagnostics;
using System.Globalization;
using Tiron.Audio;
using Tiron.Ecrans;

CultureInfo.DefaultThreadCurrentCulture = CultureInfo.DefaultThreadCurrentUICulture = CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("fr-FR");
var (donnees, micro, port) = (Path.GetFullPath(args[0]), Path.GetFullPath(args[1]), args.Length > 2 ? args[2] : "5187");
Fichier.Decodeur = new Ffmpeg();
var b = WebApplication.CreateBuilder(new WebApplicationOptions { ApplicationName = typeof(FauxTelephone).Assembly.GetName().Name });
b.WebHost.UseStaticWebAssets().UseUrls($"http://localhost:{port}");
b.Services.AddRazorComponents().AddInteractiveServerComponents();
b.Services.AddSingleton<IAppareil>(new FauxTelephone(donnees, micro)).AjouterTiron();
var app = b.Build();
app.UseAntiforgery();
app.MapStaticAssets();
app.MapRazorComponents<Tiron.Telephone.App>().AddInteractiveServerRenderMode().AddAdditionalAssemblies(typeof(Racine).Assembly);
app.MapGet("/essai/{geste}", (string geste, Atelier a, IAppareil t) => { ((FauxTelephone)t).Faire(geste, a); return Results.Ok(((FauxTelephone)t).Vu); });
app.Run();

sealed class Ffmpeg : IDecodeur
{
    static Process Lancer(string outil, params string[] a) => Process.Start(new ProcessStartInfo(outil, a) { RedirectStandardOutput = true, UseShellExecute = false })!;

    public TimeSpan Duree(string chemin)
    {
        using var p = Lancer("ffprobe", "-v", "error", "-show_entries", "format=duration", "-of", "csv=p=0", chemin);
        return double.TryParse(p.StandardOutput.ReadToEnd().Trim(), CultureInfo.InvariantCulture, out var s) ? TimeSpan.FromSeconds(s) : throw new InvalidDataException("illisible");
    }

    public IEnumerable<float[]> Lire(string chemin, int? canal)
    {
        using var p = Lancer("ffmpeg", "-v", "error", "-i", chemin, "-ac", "1", "-ar", "16000", "-f", "f32le", "-");
        var t = new byte[32000];
        for (int n; (n = p.StandardOutput.BaseStream.ReadAtLeast(t, t.Length, false)) > 0;)
        {
            var son = new float[n / 4];
            Buffer.BlockCopy(t, 0, son, 0, son.Length * 4);
            yield return son;
        }
    }

    public string Compresser(string wav)
    {
        var m4a = Path.ChangeExtension(wav, ".m4a");
        using var p = Lancer("ffmpeg", "-v", "error", "-y", "-i", wav, "-c:a", "aac", "-b:a", "48k", m4a);
        p.WaitForExit();
        if (p.ExitCode != 0) return wav;
        File.Delete(wav);
        return m4a;
    }
}

sealed class FauxTelephone(string donnees, string micro) : IAppareil, ILecteur
{
    CancellationTokenSource? _ecoute;
    Action<bool>? _muet;
    readonly Stopwatch _horloge = new();
    double _depuis;
    string _presse = "";

    public string Donnees => donnees;
    public string Cache => Path.Combine(donnees, "cache");
    public string Version => Environment.GetEnvironmentVariable("TIRON_VERSION") ?? "2.2.0";
    public double Memoire { get; private set; } = 8;
    public bool DonneesMobiles { get; private set; }
    public bool Branche { get; private set; }
    public bool BatterieFaible { get; private set; }
    public bool Espace { get; private set; }
    public void Espacer(bool oui) => Espace = oui;
    public ILecteur Lecteur => this;
    public Travail? Notification { get; private set; }
    public string? Partage { get; private set; }
    public object Vu => new { Notification, Partage, Presse = _presse.Length, Ecoute = _ecoute is not null, Espace, Joue, Position, Installe };

    public Task<bool> DemanderLeMicro() => Task.FromResult(true);

    public void Ecouter(Action<float[]> son, Action<bool> muet)
    {
        var arret = _ecoute = new(); _muet = muet;
        Task.Run(async () =>
        {
            var h = Stopwatch.StartNew(); var rendus = 0;
            foreach (var bloc in Fichier.Lire(micro).Concat(Enumerable.Repeat(new float[8000], 100_000)))
                foreach (var part in bloc.Chunk(1600))
                {
                    son(part); rendus += part.Length;
                    var avance = rendus / 16.0 - h.ElapsedMilliseconds;
                    if (avance > 0) await Task.Delay((int)avance);
                    if (arret.IsCancellationRequested) return;
                }
        });
    }

    public void Taire() { _ecoute?.Cancel(); _ecoute = null; }
    public void Veiller(Travail? travail) => Notification = travail;

    public Task<IReadOnlyList<Recu>> Choisir()
    {
        var recus = Path.Combine(Cache, "recus"); Directory.CreateDirectory(recus);
        return Task.FromResult<IReadOnlyList<Recu>>([.. Directory.GetFiles(Path.Combine(donnees, "a-choisir")).Select(f =>
        {
            var copie = Path.Combine(recus, Guid.NewGuid().ToString("N") + Path.GetExtension(f)); File.Copy(f, copie);
            return new Recu(copie, Path.GetFileName(f), File.GetLastWriteTime(f));
        })]);
    }

    public Task Partager(string chemin, string titre) { Partage = chemin; return Task.CompletedTask; }
    public Task Copier(string texte) { _presse = texte; return Task.CompletedTask; }
    public void Ouvrir(string adresse) { }
    public bool PeutSInstaller { get; private set; }
    public void DemanderAInstaller() => PeutSInstaller = true;
    public string? Installe { get; private set; }
    public void Installer(string apk) => Installe = apk;
    public void InstallerPlusTard() => Installe = "plus tard";
    public void SuivreLeTheme(string theme) { }

    /// <summary>Un fichier donné par une autre application.</summary>
    async Task Partager(Atelier a)
    {
        var copie = Path.Combine(Directory.CreateDirectory(Path.Combine(donnees, "recus")).FullName, "vocal" + Path.GetExtension(micro));
        File.Copy(micro, copie, true);
        if (await a.PrendreAsync([new Recu(copie, Path.GetFileName(copie), DateTime.Now)]) is { } adresse) a.Aller(adresse);
    }

    public void Faire(string geste, Atelier a)
    {
        switch (geste)
        {
            case "micro-pris": _muet?.Invoke(true); break;
            case "micro-rendu": _muet?.Invoke(false); break;
            case "petit": Memoire = 3.7; DonneesMobiles = true; break;
            case "moment": a.Marquer(); break;
            case "partage": _ = Partager(a); break;
            case "eteint": a.Visible = false; break;
            case "allume": a.Visible = true; break;
            case "branche": Branche = true; _ = a.EcrireCeQuiAttendAsync(); break;
            case "debranche": Branche = false; break;
            case "reveil": _ = a.SeMettreAJourAsync(default); break;
            case "a-confirmer": a.InstallationAConfirmer(); break;
            case "faible": BatterieFaible = true; break;
        }
    }

    // Le lecteur est muet : il ne fait qu'avancer.
    void ILecteur.Ouvrir(string chemin) { Duree = Fichier.Duree(chemin).TotalSeconds; _depuis = 0; _horloge.Reset(); }
    void ILecteur.Jouer(double depuis) { _depuis = depuis; _horloge.Restart(); }
    void ILecteur.Pause() { _depuis = Position; _horloge.Reset(); }
    void ILecteur.Fermer() => _horloge.Reset();
    public bool Joue => _horloge.IsRunning && Position < Duree;
    public double Position => Math.Min(Duree, _depuis + _horloge.Elapsed.TotalSeconds * Vitesse);
    public double Duree { get; private set; }
    public double Vitesse { get; set; } = 1;
}
