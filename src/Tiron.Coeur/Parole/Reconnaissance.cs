using System.Text.RegularExpressions;
using SherpaOnnx;

namespace Tiron.Parole;

/// <summary>Une phrase et sa place dans le son décodé, en secondes.</summary>
public sealed record Phrase(string Texte, double Debut, double Fin);

/// <summary>Le modèle qui écrit ce qu'il entend. À n'utiliser que depuis un fil à la fois.</summary>
public sealed partial class Reconnaissance : IDisposable
{
    readonly OfflineRecognizer _moteur;

    public Reconnaissance(Modeles modeles, int fils = 0)
    {
        var c = new OfflineRecognizerConfig();
        c.ModelConfig.Transducer.Encoder = modeles.Chemin(Modeles.Encodeur);
        c.ModelConfig.Transducer.Decoder = modeles.Chemin(Modeles.Decodeur);
        c.ModelConfig.Transducer.Joiner = modeles.Chemin(Modeles.Jonction);
        c.ModelConfig.Tokens = modeles.Chemin(Modeles.Jetons);
        c.ModelConfig.ModelType = "nemo_transducer";
        // Mesuré sur huit cœurs : quatre fils vont plus vite que huit, et laissent de la place à la visioconférence.
        c.ModelConfig.NumThreads = fils > 0 ? fils : Math.Clamp(Environment.ProcessorCount / 2, 1, 4);
        _moteur = new OfflineRecognizer(c);
    }

    /// <summary>Les phrases entendues dans ce son (16 kHz, mono).</summary>
    public IReadOnlyList<Phrase> Lire(float[] son)
    {
        var duree = son.Length / 16000.0;
        if (duree < 0.1) return [];
        using var flux = _moteur.CreateStream();
        flux.AcceptWaveform(16000, son);
        _moteur.Decode(flux);
        var r = flux.Result;
        return EnPhrases(r.Tokens ?? [], r.Timestamps ?? [], r.Text ?? "", duree);
    }

    internal static IReadOnlyList<Phrase> EnPhrases(string[] jetons, float[] temps, string texte, double duree)
    {
        if (jetons.Length == 0 || jetons.Length != temps.Length)
            return Soigner(texte) is { Length: > 0 } t ? [new(t, 0, duree)] : [];
        var phrases = new List<Phrase>();
        var debut = 0;
        for (var i = 0; i < jetons.Length; i++)
        {
            var dernier = i == jetons.Length - 1;
            // « 3.5 » ou « M. Martin » : un point ne finit une phrase que si le mot suivant prend une majuscule après une espace.
            if (!dernier && !(FinitPhrase(jetons[i]) && jetons[i + 1] is [' ' or '▁', var c, ..] && !char.IsLower(c) && !Abrege(jetons, debut, i))) continue;
            var t = Soigner(string.Concat(jetons[debut..(i + 1)]).Replace('▁', ' '));
            if (t.Length > 0) phrases.Add(new(t, debut == 0 ? 0 : temps[debut], dernier ? duree : temps[i + 1]));
            debut = i + 1;
        }
        return phrases;
    }

    static bool FinitPhrase(string jeton) => jeton.Length > 0 && jeton[^1] is '.' or '?' or '!' or '…';

    static bool Abrege(string[] jetons, int debut, int i) => EstAbrege(string.Concat(jetons[debut..(i + 1)]).Replace('▁', ' ').Split(' ')[^1]);

    /// <summary>Un mot dont le point ne finit pas la phrase.</summary>
    internal static bool EstAbrege(string mot) => mot is "M." or "MM." or "Mme." or "Dr." or "St." || mot is [var c, '.'] && char.IsUpper(c);

    /// <summary>Espaces en trop, espace insécable devant ? ! ; et rejet de ce qui n'est pas en alphabet latin.</summary>
    internal static string Soigner(string texte)
    {
        var t = Espaces().Replace(texte, " ").Trim();
        // Sur un bruit bref, le modèle croit parfois entendre du russe ou du grec.
        var lettres = t.Count(char.IsLetter);
        if (lettres == 0 && !t.Any(char.IsDigit)) return "";
        if (t.Count(c => char.IsLetter(c) && c >= 'Ͱ' && c is not (>= 'Ḁ' and <= 'ỿ')) * 2 > lettres) return "";
        return Doubles().Replace(t, "\u00A0$1");
    }

    [GeneratedRegex(@"\s+")] private static partial Regex Espaces();
    [GeneratedRegex(@"(?<=[\p{L}\p{N}»"")])\s*([?!;])")] private static partial Regex Doubles();

    public void Dispose() => _moteur.Dispose();
}
