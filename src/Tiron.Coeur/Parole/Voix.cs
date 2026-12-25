using SherpaOnnx;

namespace Tiron.Parole;

/// <summary>Calcule l'empreinte d'une voix : un vecteur de longueur 1, proche pour deux passages de la même personne.</summary>
public sealed class Empreintes(Modeles modeles) : IDisposable
{
    readonly SpeakerEmbeddingExtractor _moteur = new(new SpeakerEmbeddingExtractorConfig { Model = modeles.Chemin(Modeles.Empreinte), NumThreads = 2 });

    public float[] Calculer(float[] son)
    {
        using var flux = _moteur.CreateStream();
        flux.AcceptWaveform(16000, son);
        flux.InputFinished();
        return Regroupement.Normer(_moteur.Compute(flux));
    }

    public void Dispose() => _moteur.Dispose();
}

/// <summary>
/// Range les passages par voix. En direct, chaque passage rejoint la voix connue la plus proche ou en ouvre une nouvelle ;
/// à la fin, <see cref="Reprendre"/> refait le rangement en connaissant toute la réunion.
/// </summary>
public sealed class Regroupement(float seuil = Regroupement.Seuil)
{
    /// <summary>Ressemblance à partir de laquelle deux passages sont dits de la même voix (mesurée, voir docs/mesures.md).</summary>
    public const float Seuil = 0.40f;

    /// <summary>En dessous, une empreinte est trop bruitée pour ouvrir une nouvelle voix.</summary>
    public const double DureeSure = 2.0;

    readonly List<(float[] Empreinte, double Duree, int Voix)> _passages = [];
    readonly List<(float[] Somme, int Voix)> _voix = [];
    int _prochaine, _derniere = -1;

    public int Nombre => _voix.Count;

    /// <summary>La voix du passage, numérotée à partir de 0 ; -1 tant qu'aucune voix sûre n'est connue.</summary>
    public int Ajouter(float[] empreinte, double duree)
    {
        var (voix, proche) = Proche(empreinte, _voix);
        if (duree >= DureeSure && proche < seuil)
        {
            voix = _prochaine++;
            _voix.Add((new float[empreinte.Length], voix));
        }
        // Un « oui » isolé qui ne ressemble à personne est attribué à celui qui parlait.
        else if (proche < seuil / 2 && _derniere >= 0) voix = _derniere;
        if (voix >= 0 && duree >= DureeSure)
        {
            var somme = _voix.First(v => v.Voix == voix).Somme;
            for (var i = 0; i < somme.Length; i++) somme[i] += empreinte[i] * (float)Math.Min(duree, 10);
        }
        _passages.Add((empreinte, duree, voix));
        return _derniere = voix;
    }

    /// <summary>
    /// Refait le rangement de tous les passages, dans l'ordre où ils ont été ajoutés. Les numéros déjà donnés sont gardés
    /// pour les voix qui se retrouvent, afin qu'un nom saisi pendant la réunion reste à la bonne personne.
    /// </summary>
    public int[] Reprendre()
    {
        var surs = Enumerable.Range(0, _passages.Count).Where(i => _passages[i].Duree >= DureeSure).ToList();
        if (surs.Count == 0) return [.. _passages.Select(p => Math.Max(p.Voix, 0))];
        var groupes = Fusionner(surs);

        // Une voix entendue une seule fois et brièvement est plus souvent une erreur qu'une personne.
        var gardes = groupes.Where(g => g.Sum(i => _passages[i].Duree) >= 4).ToList();
        if (gardes.Count == 0) gardes = [groupes.MaxBy(g => g.Sum(i => _passages[i].Duree))!];

        var numeros = new int[gardes.Count];
        var pris = new HashSet<int>();
        foreach (var g in gardes.Select((g, n) => (g, n)).OrderByDescending(x => x.g.Sum(i => _passages[i].Duree)))
        {
            var ancien = g.g.GroupBy(i => _passages[i].Voix).Where(a => a.Key >= 0 && !pris.Contains(a.Key))
                .OrderByDescending(a => a.Sum(i => _passages[i].Duree)).FirstOrDefault()?.Key ?? _prochaine++;
            pris.Add(numeros[g.n] = ancien);
        }
        var centres = gardes.Select((g, n) => (Centre(g), numeros[n])).ToList();
        var place = new int[_passages.Count];
        var deja = gardes.SelectMany((g, n) => g.Select(i => (i, n))).ToDictionary(x => x.i, x => numeros[x.n]);
        for (var i = 0; i < place.Length; i++)
        {
            if (deja.TryGetValue(i, out var v)) { place[i] = v; continue; }
            var (voix, proche) = Proche(_passages[i].Empreinte, centres);
            place[i] = proche < seuil / 2 && i > 0 ? place[i - 1] : voix;
        }
        return place;
    }

    /// <summary>Regroupement ascendant : on réunit les deux groupes les plus proches tant qu'ils se ressemblent assez.</summary>
    List<List<int>> Fusionner(List<int> indices)
    {
        // Au-delà, le calcul (au carré du nombre de passages) se sentirait : une longue réunion est d'abord rangée au fil de l'eau.
        const int Limite = 1500;
        var groupes = indices.Count <= Limite
            ? indices.Select(i => new List<int> { i }).ToList()
            : [.. indices.GroupBy(i => _passages[i].Voix).Select(g => g.ToList())];
        foreach (var (a, b) in Rapprochements([.. groupes.Select(g => Somme(g))], [.. groupes.Select(g => g.Count)], seuil)) { groupes[a].AddRange(groupes[b]); groupes[b] = []; }
        return [.. groupes.Where(g => g.Count > 0)];
    }

    /// <summary>
    /// Range des passages en ce nombre de voix, ou moins s'il ne s'en trouve pas tant. Rend le groupe de chacun.
    /// On va au bout des rapprochements, puis on s'arrête au dernier moment où il restait autant de voix qui comptent :
    /// les bribes et les bruits, qui ne ressemblent à rien, ne prennent ainsi la place de personne.
    /// </summary>
    public static int[] EnGroupes(IReadOnlyList<(float[] Empreinte, double Duree)> passages, int nombre)
    {
        var place = new int[passages.Count];
        var surs = Enumerable.Range(0, passages.Count).Where(i => passages[i].Duree >= DureeSure).ToList();
        if (nombre <= 1 || surs.Count == 0) return place;
        const int Limite = 1500;
        var groupes = surs.Select(i => new List<int> { i }).ToList();
        if (surs.Count > Limite)
        {
            // Trop long pour tout comparer : une première passe au fil de l'eau, exigeante, ne réunit que ce qui se ressemble beaucoup.
            var debut = new Regroupement(0.6f);
            groupes = [.. surs.GroupBy(i => debut.Ajouter(passages[i].Empreinte, passages[i].Duree)).Select(g => g.ToList())];
        }
        double Temps(IEnumerable<int> g) => g.Sum(i => passages[i].Duree);
        var compte = Math.Max(4, Temps(surs) / 200);
        var ordre = Rapprochements([.. groupes.Select(g => Total(g.Select(i => passages[i].Empreinte)))], [.. groupes.Select(g => g.Count)], float.MinValue);
        var temps = groupes.Select(Temps).ToArray();
        int voix = temps.Count(t => t >= compte), arret = 0, mieux = voix <= nombre ? voix : 0;
        for (var i = 0; i < ordre.Count; i++)
        {
            var (a, b) = ordre[i];
            voix -= (temps[a] >= compte ? 1 : 0) + (temps[b] >= compte ? 1 : 0);
            temps[a] += temps[b]; temps[b] = 0;
            if (temps[a] >= compte) voix++;
            if (voix <= nombre && voix >= mieux) (mieux, arret) = (voix, i + 1);
        }
        foreach (var (a, b) in ordre.Take(arret)) { groupes[a].AddRange(groupes[b]); groupes[b] = []; }
        groupes = [.. groupes.Where(g => g.Count > 0).OrderByDescending(Temps).Take(Math.Max(1, mieux))];
        var centres = groupes.Select((g, n) => (Normer(Total(g.Select(i => passages[i].Empreinte))), n)).ToList();
        var deja = groupes.SelectMany((g, n) => g.Select(i => (i, n))).ToDictionary(x => x.i, x => x.n);
        for (var i = 0; i < place.Length; i++)
        {
            if (deja.TryGetValue(i, out var n)) { place[i] = n; continue; }
            var (qui, proche) = Proche(passages[i].Empreinte, centres);
            place[i] = proche < Seuil / 2 && i > 0 ? place[i - 1] : Math.Max(qui, 0);
        }
        return place;
    }

    /// <summary>Les rapprochements à faire, dans l'ordre : à chaque fois, les deux groupes les plus proches, le second rejoignant le premier.</summary>
    static List<(int, int)> Rapprochements(float[][] sommes, int[] effectifs, float seuil)
    {
        var faits = new List<(int, int)>();
        var n = sommes.Length;
        var vivant = Enumerable.Repeat(true, n).ToArray();
        // Ressemblance moyenne entre deux groupes : produit des sommes, divisé par les effectifs.
        float Entre(int a, int b) => Produit(sommes[a], sommes[b]) / (effectifs[a] * (float)effectifs[b]);
        var meilleur = new (int Autre, float Score)[n];
        void Chercher(int a)
        {
            meilleur[a] = (-1, float.MinValue);
            for (var b = 0; b < n; b++) if (b != a && vivant[b] && Entre(a, b) is var s && s > meilleur[a].Score) meilleur[a] = (b, s);
        }
        for (var a = 0; a < n; a++) Chercher(a);
        while (true)
        {
            var a = -1;
            for (var i = 0; i < n; i++) if (vivant[i] && meilleur[i].Autre >= 0 && (a < 0 || meilleur[i].Score > meilleur[a].Score)) a = i;
            if (a < 0 || meilleur[a].Score < seuil) break;
            var b = meilleur[a].Autre;
            faits.Add((a, b));
            effectifs[a] += effectifs[b];
            for (var i = 0; i < sommes[a].Length; i++) sommes[a][i] += sommes[b][i];
            vivant[b] = false;
            for (var i = 0; i < n; i++) if (vivant[i] && (i == a || meilleur[i].Autre == a || meilleur[i].Autre == b)) Chercher(i);
                else if (vivant[i] && Entre(i, a) is var s && s > meilleur[i].Score) meilleur[i] = (a, s);
        }
        return faits;
    }

    float[] Somme(IEnumerable<int> indices)
    {
        return Total(indices.Select(i => _passages[i].Empreinte));
    }

    static float[] Total(IEnumerable<float[]> empreintes)
    {
        float[]? s = null;
        foreach (var e in empreintes) { s ??= new float[e.Length]; for (var k = 0; k < s.Length; k++) s[k] += e[k]; }
        return s!;
    }

    float[] Centre(IEnumerable<int> indices) => Normer(Somme(indices));

    static (int Voix, float Proche) Proche(float[] e, List<(float[] Somme, int Voix)> voix)
    {
        var (qui, score) = (-1, float.MinValue);
        foreach (var v in voix) if (Ressemblance(e, v.Somme) is var s && s > score) (qui, score) = (v.Voix, s);
        return (qui, score);
    }

    static float Produit(float[] a, float[] b)
    {
        var s = System.Numerics.Vector<float>.Zero; var i = 0; var pas = System.Numerics.Vector<float>.Count;
        for (; i <= a.Length - pas; i += pas) s += new System.Numerics.Vector<float>(a, i) * new System.Numerics.Vector<float>(b, i);
        var r = System.Numerics.Vector.Sum(s);
        for (; i < a.Length; i++) r += a[i] * b[i];
        return r;
    }

    public static float Ressemblance(float[] a, float[] b)
    {
        var n = Math.Sqrt((double)Produit(a, a) * Produit(b, b));
        return n > 0 ? (float)(Produit(a, b) / n) : 0;
    }

    internal static float[] Normer(float[] v)
    {
        var n = MathF.Sqrt(Produit(v, v));
        return n > 0 ? [.. v.Select(x => x / n)] : v;
    }
}
