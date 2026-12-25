using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using NAudio.CoreAudioApi;
using Tiron.Reunions;

namespace Tiron.Appli;

/// <summary>De quoi comprendre une panne sans rien savoir des réunions : ni titre, ni nom, ni texte, ni adresse d'agenda.</summary>
static class Diagnostic
{
    public static string Faire()
    {
        var r = Reglages.Actuels;
        var t = new StringBuilder();
        void Dire(string quoi, object? valeur) => t.Append(quoi).Append(" : ").Append(valeur).Append("\r\n");
        Dire("Tiron", typeof(App).Assembly.GetName().Version!.ToString(3));
        Dire("Windows", $"{Environment.OSVersion.Version}, {RuntimeInformation.OSArchitecture}, {Environment.ProcessorCount} processeurs logiques, {GC.GetGCMemoryInfo().TotalAvailableMemoryBytes / 1e9:0} Go de mémoire");
        Dire("Modèles", Emplacements.Modeles.Prets ? "prêts" : $"incomplets, {Emplacements.Modeles.Manque / 1e6:0} Mo manquent");
        Dire("Réglages", $"micro {(r.Micro is null ? "de Windows" : "choisi")}, son du PC {(r.Sortie is null ? "de Windows" : "choisi")}, seul au micro {Oui(r.SeulAuMicro)}, écho retiré {Oui(r.AnnulerLEcho)}, son gardé {Oui(r.GarderLeSon)}, propositions {Oui(r.Proposer)}, sur appel {Oui(r.ProposerSurAppel)}, fin avec l'appel {Oui(r.TerminerAvecLAppel)}");
        Dire("Agenda", $"Outlook classique {(Agenda.Outlook.Installe ? "installé" : "absent")}, lu {Oui(r.LireOutlook)}, {r.Agendas.Count} adresse(s)");
        Dire("Appels vus à l'instant", Appels.EnCours() is { Count: > 0 } a ? string.Join(", ", a.Select(x => x.Application)) : "aucun");
        t.Append("\r\nAppareils audio (« > » : celui de Windows ; « tel. » : celui des appels)\r\n");
        t.Append(Appareils(r));
        t.Append("\r\nDernières transcriptions\r\n").Append(Dernieres(r.Dossier));
        t.Append("\r\nDernières erreurs\r\n").Append(Erreurs());
        return Masquer(t.ToString());
    }

    static string Oui(bool x) => x ? "oui" : "non";

    static string Appareils(Reglages r)
    {
        var t = new StringBuilder();
        try
        {
            using var e = new MMDeviceEnumerator();
            foreach (var sens in (DataFlow[])[DataFlow.Capture, DataFlow.Render])
            {
                string? Defaut(Role role) { if (!e.TryGetDefaultAudioEndpoint(sens, role, out var d)) return null; using (d) return d.ID; }
                var (habituel, appels) = (Defaut(Role.Multimedia), Defaut(Role.Communications));
                foreach (var p in e.EnumerateAudioEndPoints(sens, DeviceState.Active))
                    using (p) t.Append($"  {(p.ID == habituel ? ">" : " ")} {(sens == DataFlow.Capture ? "micro " : "sortie")} {p.FriendlyName}{(p.ID == appels ? " (tel.)" : "")}{(p.ID == r.Micro || p.ID == r.Sortie ? " (choisi dans Tiron)" : "")}\r\n");
            }
        }
        catch (Exception x) when (x is COMException or InvalidOperationException) { t.Append($"  illisibles : {x.Message}\r\n"); }
        return t.Length > 0 ? t.ToString() : "  aucun\r\n";
    }

    /// <summary>Des durées et des comptes seulement.</summary>
    internal static string Dernieres(string racine)
    {
        if (!Directory.Exists(racine)) return "  aucune\r\n";
        var trois = new DirectoryInfo(racine).EnumerateDirectories().OrderByDescending(d => d.CreationTimeUtc).Take(3).Select(d => Reunion.Ouvrir(d.FullName)).OfType<Reunion>()
            .Select(r => $"  {r.Date:dd/MM HH'h'mm}, {Reunion.Heure(r.Duree)}, {string.Join(", ", r.Repliques.GroupBy(x => x.Voie).Select(g => $"{g.Count()} passage(s) par la voie {g.Key}").DefaultIfEmpty("rien d'entendu"))}, {r.Repliques.Select(x => x.Locuteur).Distinct().Count()} voix, son {(r.CheminAudio is null ? "absent" : "présent")}{(r.EnCours ? ", en cours" : "")}\r\n").ToList();
        return trois.Count > 0 ? string.Concat(trois) : "  aucune\r\n";
    }

    static string Erreurs()
    {
        try
        {
            if (!File.Exists(Emplacements.Journal)) return "  aucune\r\n";
            var j = SansNoms(File.ReadAllText(Emplacements.Journal));
            return j.Length > 6000 ? "…" + j[^6000..] : j;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return $"  journal illisible : {e.Message}\r\n"; }
    }

    /// <summary>
    /// Une erreur cite le fichier en cause, dont le nom peut être le titre d'une réunion, ou l'adresse d'un agenda. Tout ce qui est
    /// entre guillemets et tout chemin est donc retiré, quitte à en retirer trop ; les lignes « at … » ne citent que notre code.
    /// </summary>
    internal static string SansNoms(string journal) => string.Join('\n', journal.Split('\n').Select(l => l.StartsWith("   at ", StringComparison.Ordinal) ? l
        : System.Text.RegularExpressions.Regex.Replace(l, """(?<!\w)'.*'|".*"|«.*»|\b[A-Za-z]:\\.*|\\\\.*|https?://\S+|\(\S+:\d+\)""", "(masqué)")));

    /// <summary>Les chemins contiennent le nom du compte Windows, et ceux des transcriptions leur date.</summary>
    internal static string Masquer(string t) => Masquer(t, Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), Environment.UserName, Environment.MachineName, Reglages.Actuels.MonNom);

    internal static string Masquer(string t, string profil, params string[] noms)
    {
        t = t.Replace(profil, "%USERPROFILE%", StringComparison.OrdinalIgnoreCase);
        foreach (var n in noms.Where(n => n.Length > 2 && n != "Moi").OrderByDescending(n => n.Length))
            t = System.Text.RegularExpressions.Regex.Replace(t, $@"(?<!\w){System.Text.RegularExpressions.Regex.Escape(n)}(?!\w)", "(masqué)", System.Text.RegularExpressions.RegexOptions.IgnoreCase);
        return t;
    }
}
