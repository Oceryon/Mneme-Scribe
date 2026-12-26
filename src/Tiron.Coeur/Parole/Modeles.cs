using System.Net;
using System.Security.Cryptography;

namespace Tiron.Parole;

/// <summary>Un fichier des modèles : où le prendre, et à quoi le reconnaître.</summary>
public sealed record FichierModele(string Nom, long Taille, string Sha256);

/// <summary>Avancement d'un téléchargement, en octets.</summary>
public sealed record Avancement(long Recus, long Total);

/// <summary>
/// Les modèles de parole, trop lourds pour l'installateur : téléchargés une fois, vérifiés à l'empreinte,
/// puis utilisés sans aucune connexion.
/// </summary>
public sealed class Modeles(string dossier, IReadOnlyList<FichierModele>? fichiers = null, string source = Modeles.Source)
{
    public const string Source = "https://github.com/Oceryon/Tiron/releases/download/modeles-1/";

    public static readonly FichierModele Encodeur = new("encoder.int8.onnx", 42_455_741, "4a82f9c0025578504b7fc65f9bcc1946a7107a53606d80229bb9fd010c704e8a");
    public static readonly FichierModele Poids = new("encoder.int8.weights", 610_897_920, "1538e6cb15012adfff8f2f3cebfd810cc4c7d78800d1112cbfb01be6d27c76ea");
    public static readonly FichierModele Decodeur = new("decoder.int8.onnx", 11_845_274, "1fab98fe6c12aded87d2da66272cc9e148d0a0044ce3850a12fe56302ec4a922");
    public static readonly FichierModele Jonction = new("joiner.int8.onnx", 6_355_277, "8a71aaccfdba3d451775507a889afd2257d2e754463fd81095a8c8f290f924c2");
    public static readonly FichierModele Jetons = new("tokens.txt", 93_939, "d58544679ea4bc6ac563d1f545eb7d474bd6cfa467f0a6e2c1dc1c7d37e3c35d");
    public static readonly FichierModele Silence = new("silero_vad.onnx", 643_854, "9e2449e1087496d8d4caba907f23e0bd3f78d91fa552479bb9c23ac09cbb1fd6");
    public static readonly FichierModele Empreinte = new("voix.onnx", 26_530_589, "ce2c5db3fb2c438f1d58de35577c951bc27ea0d41ef74968de4a480a1a59e39b");
    public static readonly IReadOnlyList<FichierModele> Tous = [Encodeur, Poids, Decodeur, Jonction, Jetons, Silence, Empreinte];

    readonly IReadOnlyList<FichierModele> _fichiers = fichiers ?? Tous;
    public string Dossier { get; } = dossier;
    public string Chemin(FichierModele f) => Path.Combine(Dossier, f.Nom);

    /// <summary>Un fichier n'a son nom définitif qu'une fois vérifié : sa présence et sa taille suffisent donc ensuite.</summary>
    public bool Prets => _fichiers.All(Present);
    public long Manque => _fichiers.Where(f => !Present(f)).Sum(f => f.Taille - Deja(f));
    bool Present(FichierModele f) => new FileInfo(Chemin(f)) is { Exists: true } i && i.Length == f.Taille;
    string Partiel(FichierModele f) => Chemin(f) + ".partiel";
    long Deja(FichierModele f) => new FileInfo(Partiel(f)) is { Exists: true } i ? Math.Min(i.Length, f.Taille) : 0;

    /// <summary>Télécharge ce qui manque, en reprenant où l'on s'était arrêté.</summary>
    /// <exception cref="InvalidDataException">Le fichier reçu n'est pas celui attendu.</exception>
    public async Task TelechargerAsync(IProgress<Avancement>? suivi, CancellationToken arret, HttpMessageHandler? reseau = null)
    {
        Directory.CreateDirectory(Dossier);
        var libre = new DriveInfo(OperatingSystem.IsWindows() ? Path.GetPathRoot(Path.GetFullPath(Dossier))! : Dossier).AvailableFreeSpace;
        if (libre < Manque + 200_000_000) throw new IOException($"Il manque de la place sur le disque : {(Manque + 200_000_000) / 1e9:0.0} Go sont nécessaires, {libre / 1e9:0.0} Go sont libres.");
        using var client = reseau is null ? new HttpClient() : new HttpClient(reseau, false);
        client.Timeout = Timeout.InfiniteTimeSpan;
        client.DefaultRequestHeaders.UserAgent.ParseAdd("Tiron");
        var total = _fichiers.Sum(f => f.Taille);
        var recus = _fichiers.Where(Present).Sum(f => f.Taille);
        foreach (var f in _fichiers.Where(f => !Present(f)))
        {
            for (var essai = 1; ; essai++)
                try
                {
                    await PrendreAsync(client, f, n => suivi?.Report(new(recus + n, total)), arret);
                    break;
                }
                // Une coupure passagère n'oblige pas à recommencer : le fichier partiel est repris.
                catch (Exception e) when (essai < 5 && !arret.IsCancellationRequested && e is HttpRequestException or IOException or OperationCanceledException)
                { await Task.Delay(TimeSpan.FromSeconds(2 * essai), arret); }
            recus += f.Taille;
        }
        suivi?.Report(new(total, total));
    }

    async Task PrendreAsync(HttpClient client, FichierModele f, Action<long> avance, CancellationToken arret)
    {
        var partiel = Partiel(f);
        await using (var sortie = new FileStream(partiel, FileMode.OpenOrCreate, FileAccess.Write, FileShare.None))
        {
            if (sortie.Length > f.Taille) sortie.SetLength(0);
            sortie.Seek(0, SeekOrigin.End);
            if (sortie.Position < f.Taille)
            {
                using var demande = new HttpRequestMessage(HttpMethod.Get, source + f.Nom);
                if (sortie.Position > 0) demande.Headers.Range = new(sortie.Position, null);
                using var reponse = await client.SendAsync(demande, HttpCompletionOption.ResponseHeadersRead, arret);
                reponse.EnsureSuccessStatusCode();
                if (reponse.StatusCode != HttpStatusCode.PartialContent) sortie.SetLength(0);
                await using var entree = await reponse.Content.ReadAsStreamAsync(arret);
                var t = new byte[1 << 17];
                while (true)
                {
                    // Une connexion muette pendant trente secondes est une connexion perdue.
                    using var delai = CancellationTokenSource.CreateLinkedTokenSource(arret);
                    delai.CancelAfter(TimeSpan.FromSeconds(30));
                    var n = await entree.ReadAsync(t, delai.Token);
                    if (n == 0) break;
                    if (sortie.Position + n > f.Taille) throw new InvalidDataException($"« {f.Nom} » est plus gros que prévu.");
                    await sortie.WriteAsync(t.AsMemory(0, n), arret);
                    avance(sortie.Position);
                }
            }
            if (sortie.Length < f.Taille) throw new IOException($"« {f.Nom} » est arrivé incomplet.");
        }
        string lue;
        await using (var relu = File.OpenRead(partiel)) lue = Convert.ToHexStringLower(await SHA256.HashDataAsync(relu, arret));
        if (lue != f.Sha256)
        {
            File.Delete(partiel);
            throw new InvalidDataException($"« {f.Nom} » n'est pas le fichier attendu : il a été effacé.");
        }
        File.Move(partiel, Chemin(f), true);
    }
}
