using System.Diagnostics;
using System.IO;
using Microsoft.Win32;

namespace Tiron.Appli;

/// <summary>Un logiciel de réunion qui se sert du micro en ce moment.</summary>
/// <param name="Sur">Il tient le micro du début à la fin de l'appel, même coupé : quand il le lâche, l'appel est fini.</param>
sealed record Appel(string Application, bool Sur);

/// <summary>
/// Les appels en cours, d'après la liste où Windows note qui se sert du micro (celle de Paramètres, Confidentialité, Microphone).
/// Aucun son n'est écouté pour cela, et rien n'est lu dans ces logiciels.
/// </summary>
static class Appels
{
    /// <summary>Les essais ont leur propre liste.</summary>
    static readonly string Cle = Environment.GetEnvironmentVariable("TIRON_APPELS") ?? @"Software\Microsoft\Windows\CurrentVersion\CapabilityAccessManager\ConsentStore\microphone";

    static readonly (string Nom, bool Sur, string[] Programmes)[] Connus =
    [
        ("Teams", true, ["msteams_", "ms-teams.exe", "teams.exe"]), ("Zoom", true, ["zoom.exe"]), ("Webex", true, ["ciscocollabhost.exe", "atmgr.exe", "webexmta.exe"]),
        ("Discord", false, ["discord.exe"]), ("Slack", false, ["slack.exe"]), ("Signal", false, ["signal.exe"]), ("WhatsApp", false, ["5319275a.whatsappdesktop_"]),
        // Meet, Jitsi et les autres : on ne sait pas quel site se sert du micro, ni s'il le lâche quand on se coupe.
        ("le navigateur", false, ["msedge.exe", "chrome.exe", "firefox.exe", "brave.exe", "opera.exe", "vivaldi.exe", "comet.exe"])
    ];

    /// <param name="cle">Le nom donné par Windows : celui du paquet, ou le chemin du programme avec des « # ».</param>
    internal static Appel? Reconnaitre(string cle)
    {
        var nom = cle[(cle.LastIndexOf('#') + 1)..].ToLowerInvariant();
        foreach (var (application, sur, programmes) in Connus)
            if (programmes.Any(p => p.EndsWith('_') ? nom.StartsWith(p, StringComparison.Ordinal) : nom == p)) return new(application, sur);
        return null;
    }

    public static IReadOnlyList<Appel> EnCours()
    {
        try
        {
            using var racine = Registry.CurrentUser.OpenSubKey(Cle);
            return racine is null ? [] : Lire(racine, DateTime.UtcNow - TimeSpan.FromMilliseconds(Environment.TickCount64), Tourne);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or System.Security.SecurityException) { return []; }
    }

    internal static IReadOnlyList<Appel> Lire(RegistryKey racine, DateTime demarrage, Func<string, bool> tourne)
    {
        var trouves = new List<Appel>();
        Parcourir(racine, false);
        using (var classiques = racine.OpenSubKey("NonPackaged")) if (classiques is not null) Parcourir(classiques, true);
        return trouves;

        void Parcourir(RegistryKey ou, bool classique)
        {
            foreach (var nom in ou.GetSubKeyNames())
            {
                if (Reconnaitre(nom) is not { } appel || trouves.Contains(appel)) continue;
                using var c = ou.OpenSubKey(nom);
                // Fin à zéro : le micro sert encore.
                if (c?.GetValue("LastUsedTimeStop") is not 0L || c.GetValue("LastUsedTimeStart") is not (long and > 0 and var debut)) continue;
                // Après une panne, la fin peut n'avoir jamais été notée.
                if (DateTime.FromFileTimeUtc(debut) < demarrage || classique && !tourne(nom[(nom.LastIndexOf('#') + 1)..])) continue;
                trouves.Add(appel);
            }
        }
    }

    static bool Tourne(string programme)
    {
        var tous = Process.GetProcessesByName(Path.GetFileNameWithoutExtension(programme));
        foreach (var p in tous) p.Dispose();
        return tous.Length > 0;
    }
}

/// <summary>Repère un appel qui commence, une seule fois par appel.</summary>
sealed class DebutDAppel
{
    /// <summary>Un micro ouvert quelques secondes est un réglage ou un message vocal, pas une réunion.</summary>
    static readonly TimeSpan Assez = TimeSpan.FromSeconds(10), Coupure = TimeSpan.FromSeconds(20);
    readonly Dictionary<string, (DateTime Depuis, DateTime Vu, bool Dit)> _connus = [];

    /// <param name="occupe">Une transcription est en cours : les appels d'à présent ne seront plus annoncés.</param>
    public Appel? Regarder(IReadOnlyList<Appel> enCours, DateTime maintenant, bool occupe)
    {
        // Une connexion perdue puis retrouvée n'est pas un nouvel appel.
        foreach (var (nom, x) in _connus.ToList()) if (maintenant - x.Vu > Coupure) _connus.Remove(nom);
        Appel? nouveau = null;
        foreach (var a in enCours)
        {
            var x = _connus.TryGetValue(a.Application, out var connu) ? connu : (Depuis: maintenant, Vu: maintenant, Dit: false);
            var annonce = !x.Dit && !occupe && nouveau is null && maintenant - x.Depuis >= Assez;
            if (annonce) nouveau = a;
            _connus[a.Application] = (x.Depuis, maintenant, x.Dit || occupe || annonce);
        }
        return nouveau;
    }
}

/// <summary>Repère la fin de l'appel qu'une transcription accompagne.</summary>
sealed class FinDAppel
{
    static readonly TimeSpan Coupure = TimeSpan.FromSeconds(20);
    const double Silence = 30;
    Appel? _suivi;
    DateTime _vu;
    bool _ecarte;

    /// <summary>La personne veut continuer : plus rien n'est dit jusqu'à un autre appel.</summary>
    public void Ecarter() => _ecarte = true;

    /// <param name="silence">Secondes écoulées depuis que les autres se sont tus : s'ils parlent encore, l'appel n'est pas fini.</param>
    /// <returns>L'appel, s'il est fini.</returns>
    public Appel? Regarder(IReadOnlyList<Appel> enCours, DateTime maintenant, double silence)
    {
        // Discord resté ouvert à côté ne doit pas cacher la fin de l'appel Teams.
        var tenu = enCours.FirstOrDefault(a => a.Sur) ?? (_suivi is { Sur: true } ? null : enCours.FirstOrDefault());
        if (tenu is not null) { (_suivi, _vu, _ecarte) = (tenu, maintenant, false); return null; }
        return _suivi is not null && !_ecarte && maintenant - _vu >= Coupure && silence >= Silence ? _suivi : null;
    }
}
