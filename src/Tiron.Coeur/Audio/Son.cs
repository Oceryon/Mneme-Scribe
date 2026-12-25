namespace Tiron.Audio;

public static class Son
{
    /// <summary>Échantillons par seconde, en mono : ce qu'attendent les modèles.</summary>
    public const int Frequence = 16000;

    public static float Fort(ReadOnlySpan<float> son) { var f = 0f; foreach (var x in son) f = Math.Max(f, Math.Abs(x)); return f; }

    /// <summary>De 0 à 1, sur une échelle proche de l'oreille.</summary>
    public static double Echelle(float n) => n <= 0.001 ? 0 : Math.Clamp(1 + Math.Log10(n) / 3, 0, 1);
}
