using System.IO;
using System.Net.Http;
using System.Runtime.InteropServices;
using Mneme.Agenda;

namespace Mneme.Appli;

/// <summary>Les réunions trouvées, et pour chaque agenda qui n'a pas pu être lu, pourquoi.</summary>
sealed record Lecture(IReadOnlyList<RendezVous> Reunions, IReadOnlyList<string> Soucis);

/// <summary>Réunit l'agenda d'Outlook et ceux donnés par leur adresse. Rien n'est gardé sur le disque.</summary>
static class Agendas
{
    static (DateTime Jour, DateTime Quand, Task<Lecture> Lecture)? _derniere;

    /// <summary>Vrai si un agenda est à lire : sinon, l'accueil n'en parle pas.</summary>
    public static bool Voulus => Reglages.Actuels.LireOutlook && Outlook.Installe || Reglages.Actuels.Agendas.Count > 0;

    /// <summary>Les réunions de ce jour, relues au plus toutes les cinq minutes, ou trente secondes si un agenda manquait : Outlook a pu être ouvert entre-temps. Ne lève pas d'exception.</summary>
    public static Task<Lecture> LireAsync(DateTime jour)
    {
        jour = jour.Date;
        if (_derniere is { } d && d.Jour == jour && DateTime.Now - d.Quand < TimeSpan.FromSeconds(d.Lecture is { IsCompletedSuccessfully: true, Result.Soucis.Count: > 0 } ? 30 : 300)) return d.Lecture;
        var r = Reglages.Actuels;
        var t = LireAsync(jour, r.LireOutlook, r.Agendas, r.MonNom);
        _derniere = (jour, DateTime.Now, t);
        return t;
    }

    public static void Oublier() => _derniere = null;

    public static async Task<Lecture> LireAsync(DateTime jour, bool outlook, IReadOnlyList<string> adresses, string moi)
    {
        var soucis = new List<string>();
        var lectures = adresses.Select((a, i) => Tenter(adresses.Count > 1 ? $"Agenda n° {i + 1}" : "Agenda en ligne", async () =>
            await Ics.LireAsync(Ics.Adresse(a) ?? throw new InvalidDataException("l'adresse doit commencer par « https:// » ou « webcal:// », ou être celle d'un fichier .ics."), jour, jour.AddDays(1), moi))).ToList();
        if (outlook && Outlook.Installe) lectures.Insert(0, Tenter("Outlook", async () =>
        {
            if (await Task.Run(() => Outlook.LireAsync(jour, jour.AddDays(1))) is { } lus) return lus;
            lock (soucis) soucis.Add("Outlook est fermé.");
            return [];
        }));
        var tous = await Task.WhenAll(lectures);
        return new(RendezVous.Reunir(tous.SelectMany(x => x)), soucis);

        async Task<List<RendezVous>> Tenter(string qui, Func<Task<List<RendezVous>>> lire)
        {
            try { return await lire(); }
            // Un agenda illisible n'empêche jamais de transcrire. L'exception n'est pas notée au journal : elle peut citer l'adresse, qui est secrète.
            catch (Exception e)
            {
                var pourquoi = e switch
                {
                    HttpRequestException { StatusCode: { } code } => $"le serveur a répondu {(int)code}.",
                    HttpRequestException => "pas de connexion.",
                    OperationCanceledException or TimeoutException => "pas de réponse.",
                    InvalidDataException => e.Message,
                    IOException or UnauthorizedAccessException => "fichier introuvable ou illisible.",
                    COMException => $"lecture refusée (0x{e.HResult:X8}).",
                    _ => $"lecture impossible ({e.GetType().Name})."
                };
                lock (soucis) soucis.Add($"{qui} : {pourquoi}");
                return [];
            }
        }
    }

    public static string Decrire(RendezVous r) =>
        $"{(r.JourneeEntiere ? "Journée" : $"{r.Debut:HH'h'mm}")} · {(r.Titre.Length > 0 ? r.Titre : "Sans titre")}{r.Invites.Count switch { 0 => "", 1 => " · 1 invité", var n => $" · {n} invités" }}{(r.Ecarte ? " (annulée ou refusée)" : "")}";
}
