namespace Tiron.Reunions;

/// <summary>
/// Un geste de la personne sur la transcription, et de quoi le défaire.
/// Seul ce que le geste a changé est remis : ce que l'écoute a écrit depuis reste.
/// </summary>
public sealed class Retouche
{
    readonly Reunion _reunion;
    readonly List<(Replique R, Replique Avant)> _changees = [];
    readonly List<Replique> _retirees, _ajoutees;
    readonly List<(int Rang, int Id, string Nom)> _noms;
    readonly HashSet<int> _nouveaux;

    /// <summary>Ce qui a été fait, en quelques mots, pour le menu.</summary>
    public string Nom { get; }

    /// <summary>Fait le geste. À appeler, comme <see cref="Defaire"/>, en tenant le verrou de la réunion.</summary>
    Retouche(Reunion r, string nom, Action geste)
    {
        (_reunion, Nom) = (r, nom);
        var avant = r.Repliques.Select(x => (R: x, Avant: x.Copie())).ToList();
        var gens = r.Locuteurs.Select((l, i) => (Rang: i, l.Id, l.Nom)).ToList();
        geste();
        var (restent, connues) = (r.Repliques.ToHashSet(), avant.Select(a => a.R).ToHashSet());
        _changees = [.. avant.Where(a => !a.R.Pareille(a.Avant))];
        _retirees = [.. avant.Where(a => !restent.Contains(a.R)).Select(a => a.R)];
        _ajoutees = [.. r.Repliques.Where(x => !connues.Contains(x))];
        _noms = [.. gens.Where(g => r.Locuteurs.Find(l => l.Id == g.Id)?.Nom != g.Nom)];
        _nouveaux = [.. r.Locuteurs.Select(l => l.Id).Except(gens.Select(g => g.Id))];
    }

    /// <summary>Fait un geste ; rend null s'il n'a rien changé.</summary>
    public static Retouche? Faire(Reunion r, string nom, Action geste)
    {
        var x = new Retouche(r, nom, geste);
        return x._changees.Count + x._retirees.Count + x._ajoutees.Count + x._noms.Count + x._nouveaux.Count == 0 ? null : x;
    }

    public void Defaire()
    {
        foreach (var x in _ajoutees) _reunion.Repliques.Remove(x);
        foreach (var (r, avant) in _changees) r.Reprendre(avant);
        foreach (var x in _retirees) _reunion.Repliques.Insert(_reunion.Repliques.FindLastIndex(y => y.Debut <= x.Debut) + 1, x);
        foreach (var (rang, id, nom) in _noms)
            if (_reunion.Locuteurs.Find(l => l.Id == id) is { } l) l.Nom = nom;
            else _reunion.Locuteurs.Insert(Math.Min(rang, _reunion.Locuteurs.Count), new() { Id = id, Nom = nom });
        // Quelqu'un ajouté par le geste a pu recevoir d'autres passages depuis.
        _reunion.Locuteurs.RemoveAll(l => _nouveaux.Contains(l.Id) && !_reunion.Repliques.Exists(r => r.Locuteur == l.Id));
    }
}
