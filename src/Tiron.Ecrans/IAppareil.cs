namespace Tiron.Ecrans;

/// <summary>Un fichier confié à Tiron, copié là où il peut le lire.</summary>
public sealed record Recu(string Chemin, string Nom, DateTime Date);

/// <summary>Ce que dit la notification qui garde Tiron éveillé.</summary>
public sealed record Travail(string Titre, string Texte, bool Micro, bool EnPause);

public interface ILecteur
{
    void Ouvrir(string chemin);
    void Jouer(double depuis);
    void Pause();
    void Fermer();
    bool Joue { get; }
    double Position { get; }
    double Duree { get; }
    double Vitesse { get; set; }
}

/// <summary>Ce que seul l'appareil sait faire.</summary>
public interface IAppareil
{
    /// <summary>Le dossier de l'application, que les autres applications ne voient pas.</summary>
    string Donnees { get; }
    /// <summary>Un dossier que le système peut vider.</summary>
    string Cache { get; }
    string Version { get; }
    /// <summary>En gigaoctets.</summary>
    double Memoire { get; }
    /// <summary>La connexion se paie au volume.</summary>
    bool DonneesMobiles { get; }
    /// <summary>Le téléphone est en charge.</summary>
    bool Branche { get; }
    /// <summary>La batterie est basse, ou la personne a demandé au système de l'économiser.</summary>
    bool BatterieFaible { get; }
    ILecteur Lecteur { get; }
    Task<bool> DemanderLeMicro();
    /// <param name="son">Reçoit le son, à 16 kHz en mono, hors du fil de l'interface.</param>
    /// <param name="muet">Vrai quand le système donne le micro à une autre application, faux quand il le rend.</param>
    void Ecouter(Action<float[]> son, Action<bool> muet);
    void Taire();
    /// <summary>Personne ne regarde : le son peut arriver par plus gros morceaux, et le processeur dormir entre deux. Le son lui-même ne change pas.</summary>
    void Espacer(bool oui);
    /// <summary>Garde l'application en marche, écran éteint ou non ; null quand il n'y a plus rien à faire.</summary>
    void Veiller(Travail? travail);
    Task<IReadOnlyList<Recu>> Choisir();
    Task Partager(string chemin, string titre);
    Task Copier(string texte);
    void Ouvrir(string adresse);
    /// <summary>Le système laisse Tiron installer ses nouvelles versions. Il le demande une seule fois.</summary>
    bool PeutSInstaller { get; }
    /// <summary>Ouvre la page du système où l'accepter.</summary>
    void DemanderAInstaller();
    /// <summary>Confie une nouvelle version au système, qui ferme Tiron pour le remplacer.</summary>
    void Installer(string apk);
    /// <summary>Demande au système de rappeler Tiron dans quelques minutes, pour s'installer.</summary>
    void InstallerPlusTard();
    void SuivreLeTheme(string theme);
}
