using System.Globalization;
using Tiron.Reunions;

namespace Tiron.Ecrans.Composants;

public static class Gens
{
    /// <summary>Le numéro de la couleur de cette personne, dans tiron.css. Les mêmes que sur le PC.</summary>
    public static int Teinte(int locuteur) => Math.Abs(locuteur) % 10;

    public static string Initiales(string nom)
    {
        var mots = nom.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        return mots.Length == 0 ? "?" : string.Concat(mots.Take(2).Select(m => char.ToUpper(m[0], CultureInfo.CurrentCulture)));
    }

    public static string Quand(DateTime d)
    {
        var fr = CultureInfo.GetCultureInfo("fr-FR");
        return (DateTime.Today - d.Date).Days switch { 0 => d.ToString("HH'h'mm", fr), 1 => "Hier, " + d.ToString("HH'h'mm", fr), _ => d.ToString(d.Year == DateTime.Today.Year ? "ddd d MMM, HH'h'mm" : "d MMM yyyy", fr) };
    }

    public static string Longueur(double secondes) => secondes < 60 ? $"{Math.Max(1, secondes):0} s" : secondes < 3600 ? $"{secondes / 60:0} min" : $"{(int)(secondes / 3600)} h {secondes % 3600 / 60:00}";

    /// <summary>Ce qui se suit et vient de la même personne va sous un seul nom.</summary>
    public static List<List<Replique>> Tours(IEnumerable<Replique> repliques)
    {
        var tours = new List<List<Replique>>();
        foreach (var r in repliques)
            if (tours.Count > 0 && tours[^1][^1] is var avant && avant.Locuteur == r.Locuteur && r.Debut - avant.Fin < 20) tours[^1].Add(r);
            else tours.Add([r]);
        return tours;
    }
}
