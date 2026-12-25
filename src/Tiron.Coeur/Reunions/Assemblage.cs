namespace Tiron.Reunions;

/// <summary>Réunit deux transcriptions, ou en sépare une. Les originales ne sont pas touchées ; le son est l'affaire de <see cref="Audio.Fichier.Assembler"/>.</summary>
public static class Assemblage
{
    /// <summary>La seconde à la suite de la première. Les deux « Personne 1 » restent deux personnes : rien ne dit que ce soit la même.</summary>
    public static Reunion Reunir(Reunion premiere, Reunion seconde)
    {
        var r = premiere.Copie();
        r.Audio = null;
        r.Duree = premiere.Duree + seconde.Duree;
        var ids = new Dictionary<int, int>();
        foreach (var x in seconde.Repliques)
        {
            if (!ids.TryGetValue(x.Locuteur, out var id))
            {
                var nom = seconde.NomDe(x.Locuteur);
                var connu = nom.StartsWith("Personne ", StringComparison.Ordinal) ? null : r.Locuteurs.Find(l => l.Nom.Equals(nom, StringComparison.CurrentCultureIgnoreCase));
                id = connu?.Id ?? Nouveau(r, nom.StartsWith("Personne ", StringComparison.Ordinal) ? null : nom, x.Locuteur == 0 && !r.Locuteurs.Exists(l => l.Id == 0) ? 0 : null);
                ids[x.Locuteur] = id;
            }
            var c = x.Copie();
            (c.Debut, c.Fin, c.Locuteur) = (Math.Round(x.Debut + premiere.Duree, 2), Math.Round(x.Fin + premiere.Duree, 2), id);
            r.Repliques.Add(c);
        }
        r.Moments.AddRange(seconde.Moments.Select(m => m + premiere.Duree));
        r.Invites = [.. premiere.Invites.Union(seconde.Invites, StringComparer.CurrentCultureIgnoreCase)];
        r.Lieu = premiere.Lieu.Length > 0 ? premiere.Lieu : seconde.Lieu;
        r.OrdreDuJour = Ensemble(premiere.OrdreDuJour, seconde.OrdreDuJour);
        r.Notes = Ensemble(premiere.Notes, seconde.Notes);
        return r;

        static string Ensemble(string a, string b) => a == b || b.Trim().Length == 0 ? a : a.Trim().Length == 0 ? b : a.TrimEnd() + "\n\n" + b;
    }

    /// <summary>Sépare avant le mot qui se trouve à cette position. L'agenda et les notes restent avec la première.</summary>
    /// <returns>Les deux transcriptions, et l'instant de la coupure ; null si l'une des deux serait vide.</returns>
    public static (Reunion Avant, Reunion Apres, double Instant)? Separer(Reunion reunion, int rang, int position)
    {
        var avant = reunion.Copie();
        var suite = avant.Couper(avant.Repliques[rang], position);
        var i = avant.Repliques.IndexOf(suite);
        if (i == 0) return null;
        var t = suite.Debut;
        var apres = new Reunion { Titre = reunion.Titre + " (suite)", Date = reunion.Date.AddSeconds(t), Duree = Math.Max(0, reunion.Duree - t) };
        // Deux voix qui se chevauchent : une phrase commencée juste avant peut finir juste après.
        apres.Repliques = avant.Repliques[i..];
        avant.Repliques.RemoveRange(i, avant.Repliques.Count - i);
        foreach (var r in apres.Repliques) (r.Debut, r.Fin) = (Math.Round(Math.Max(0, r.Debut - t), 2), Math.Round(Math.Max(0, r.Fin - t), 2));
        apres.Moments = [.. avant.Moments.Where(m => m >= t).Select(m => m - t)];
        avant.Moments.RemoveAll(m => m >= t);
        apres.Locuteurs = [.. avant.Locuteurs.Where(l => apres.Repliques.Exists(r => r.Locuteur == l.Id)).Select(l => new Locuteur { Id = l.Id, Nom = l.Nom })];
        avant.Locuteurs.RemoveAll(l => !avant.Repliques.Exists(r => r.Locuteur == l.Id));
        (avant.Duree, avant.Audio) = (t, null);
        return (avant, apres, t);
    }

    /// <summary>Ajoute quelqu'un, sous un numéro que personne n'a.</summary>
    /// <param name="nom">Null pour « Personne », avec le premier numéro libre.</param>
    internal static int Nouveau(Reunion r, string? nom = null, int? id = null)
    {
        var i = id ?? Math.Max(0, r.Locuteurs.Select(l => l.Id).DefaultIfEmpty().Max()) + 1;
        var n = 1;
        while (nom is null && r.Locuteurs.Exists(l => l.Nom == $"Personne {n}")) n++;
        r.Locuteurs.Add(new() { Id = i, Nom = nom ?? $"Personne {n}" });
        return i;
    }
}
