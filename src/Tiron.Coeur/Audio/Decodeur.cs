namespace Tiron.Audio;

/// <summary>Ce que chaque système sait faire du son ; sous Windows, <c>Fichier</c> le fait lui-même.</summary>
public interface IDecodeur
{
    TimeSpan Duree(string chemin);
    /// <summary>Le son par blocs, à 16 kHz en mono.</summary>
    /// <param name="canal">N'écouter que ce canal ; null pour les mêler.</param>
    IEnumerable<float[]> Lire(string chemin, int? canal);
    /// <summary>Compresse un WAV, puis l'efface. Rend le fichier qui reste.</summary>
    string Compresser(string wav);
}

public static class Fichier
{
    public static IDecodeur Decodeur { get; set; } = null!;
    public static TimeSpan Duree(string chemin) => Decodeur.Duree(chemin);
    public static IEnumerable<float[]> Lire(string chemin, int? canal = null) => Decodeur.Lire(chemin, canal);
    public static string Compresser(string wav) => Decodeur.Compresser(wav);
}
