using System.Diagnostics;
using System.Runtime.InteropServices;

namespace Mneme.Agenda;

/// <summary>
/// L'agenda d'Outlook classique, lu sur place dans l'application ouverte : ni compte, ni connexion, ni mot de passe.
/// Le nouvel Outlook ne se laisse pas lire ainsi ; pour lui, voir <see cref="Ics"/>.
/// </summary>
public static partial class Outlook
{
    const int Agenda = 9, Ressource = 3, Personne = 0, PersonneDistante = 6, Annulee = 5, AnnuleeRecue = 7, Refusee = 4;
    static Task<List<RendezVous>>? _enCours;
    static readonly Lock _verrou = new();

    public static bool Installe => CLSIDFromProgID("Outlook.Application", out _) == 0;

    public static bool Ouvert
    {
        get
        {
            using var nous = Process.GetCurrentProcess();
            var trouves = Process.GetProcessesByName("OUTLOOK");
            try { return trouves.Any(p => p.SessionId == nous.SessionId); } finally { foreach (var p in trouves) p.Dispose(); }
        }
    }

    /// <summary>Les réunions qui touchent cette période ; null si Outlook est fermé : l'application ne l'ouvre pas d'elle-même.</summary>
    /// <exception cref="TimeoutException">Outlook ne répond pas, par exemple parce qu'il attend une réponse à l'écran.</exception>
    public static async Task<List<RendezVous>?> LireAsync(DateTime debut, DateTime fin)
    {
        if (!Installe || !Ouvert) return null;
        Task<List<RendezVous>> t;
        // Une lecture bloquée n'en déclenche pas une seconde.
        lock (_verrou) t = _enCours is { IsCompleted: false } ? _enCours : _enCours = Lancer(() => Lire(debut, fin));
        return await t.WaitAsync(TimeSpan.FromSeconds(20));
    }

    static Task<List<RendezVous>> Lancer(Func<List<RendezVous>> travail)
    {
        var fini = new TaskCompletionSource<List<RendezVous>>(TaskCreationOptions.RunContinuationsAsynchronously);
        var fil = new Thread(() =>
        {
            try { fini.SetResult(travail()); }
            catch (Exception e) { fini.SetException(e); }
            // Rend tout de suite à Outlook ce qu'on lui a emprunté.
            GC.Collect(); GC.WaitForPendingFinalizers();
        }) { IsBackground = true, Name = "Outlook" };
        fil.SetApartmentState(ApartmentState.STA);
        fil.Start();
        return fini.Task;
    }

    static List<RendezVous> Lire(DateTime debut, DateTime fin)
    {
        if (Trouver() is not { } objet) return [];
        dynamic outlook = objet;
        dynamic espace = outlook.GetNamespace("MAPI");
        // Son nom d'annuaire, et chacune de ses adresses : selon la réunion, c'est l'un ou l'autre qui figure dans les invités.
        var moi = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { Texte(() => espace.CurrentUser.Name), Texte(() => espace.CurrentUser.Address) };
        foreach (dynamic compte in espace.Accounts) { moi.Add(Texte(() => compte.SmtpAddress)); moi.Add(Texte(() => compte.UserName)); moi.Add(Texte(() => compte.DisplayName)); }
        var tous = new List<RendezVous>();
        foreach (dynamic magasin in espace.Stores)
        {
            dynamic elements;
            // Archives et dossiers publics n'ont pas d'agenda.
            try { elements = magasin.GetDefaultFolder(Agenda).Items; } catch (Exception e) when (e is COMException or UnauthorizedAccessException) { continue; }
            // Dans cet ordre, sans quoi Outlook ne déplie pas les réunions périodiques.
            elements.Sort("[Start]");
            elements.IncludeRecurrences = true;
            dynamic choisis = elements.Restrict($"[Start] < '{fin:g}' AND [End] > '{debut:g}'");
            dynamic? r = choisis.GetFirst();
            for (var n = 0; r is not null && n < 2000; n++, r = choisis.GetNext())
                try { tous.Add(Traduire(r, moi)); }
                catch (Exception e) when (e is COMException or Microsoft.CSharp.RuntimeBinder.RuntimeBinderException) { }
        }
        return tous;
    }

    static RendezVous Traduire(dynamic r, HashSet<string> moi)
    {
        var invites = new List<string>();
        foreach (dynamic x in r.Recipients)
            if ((int)x.Type != Ressource && Texte(() => x.Name) is var nom && !moi.Contains(nom) && !moi.Contains(Texte(() => x.Address)))
                invites.Add((int)x.DisplayType is Personne or PersonneDistante ? nom : nom + RendezVous.Groupe);
        return new(Texte(() => r.Subject).Trim(), (DateTime)r.Start, (DateTime)r.End, Propre.Noms(invites, [.. moi]), Texte(() => r.Location).Trim(), Propre.Description(Texte(() => r.Body)))
        {
            JourneeEntiere = (bool)r.AllDayEvent,
            Ecarte = (int)r.MeetingStatus is Annulee or AnnuleeRecue || (int)r.ResponseStatus == Refusee
        };
    }

    static string Texte(Func<dynamic?> lire) { try { return (string?)lire() ?? ""; } catch (Exception e) when (e is COMException or Microsoft.CSharp.RuntimeBinder.RuntimeBinderException) { return ""; } }

    // Outlook ne s'inscrit parmi les applications ouvertes qu'après avoir perdu le premier plan une fois. Comme il n'en
    // tourne jamais qu'un, en demander un neuf rend celui qui est ouvert ; d'où la vérification, pour ne pas le lancer.
    static object? Trouver()
    {
        if (!Ouvert || CLSIDFromProgID("Outlook.Application", out var c) != 0) return null;
        if (GetActiveObject(c, 0, out var p) != 0) return Activator.CreateInstance(Type.GetTypeFromCLSID(c)!);
        try { return Marshal.GetObjectForIUnknown(p); } finally { Marshal.Release(p); }
    }

    [LibraryImport("ole32.dll", StringMarshalling = StringMarshalling.Utf16)] private static partial int CLSIDFromProgID(string nom, out Guid c);
    [LibraryImport("oleaut32.dll")] private static partial int GetActiveObject(in Guid c, nint reserve, out nint objet);
}
