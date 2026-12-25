// Banc de mesure des modèles, sur le corpus FLEURS français (CC BY 4.0) : taux d'erreur par mot et vitesse.
//         Banc fichier <dossier des modèles> <fichier audio> : la transcription complète, comme dans l'application
//         Banc direct <dossier des modèles> <fichier audio> <sortie audio> : captation en direct de cette sortie
//         Banc economie <dossier des modèles> <fichier audio> <regarde|cache|plus-tard|fichier> [cœurs] : le travail du processeur pendant une écoute de téléphone
//         Banc voix <dossier contenant voix.onnx> <dossier d'extraits « personne_numéro.wav »>
//         Banc modeles <dossier> : télécharge les modèles avec le code de l'application, et les vérifie
//         Banc agenda [adresse .ics, ou nombre de jours en arrière] : ce que l'application lit dans Outlook ouvert, ou à cette adresse, sans montrer les contenus
// Usage : Banc wer <genre> <dossier du modèle> <test.tsv> <dossier des wav> [nombre] [fils] [sauter]
using System.Diagnostics;
using System.Text;
using Tiron.Banc;
using NAudio.Wave;
using SherpaOnnx;

Console.OutputEncoding = Encoding.UTF8;
if (args[0] == "modeles") return await Suite.Modeles(args[1]);
if (args[0] == "agenda") return await Suite.Agenda(args.ElementAtOrDefault(1));
if (args[0] == "fichier") return Suite.Fichier(args[1], args[2]);
if (args[0] == "direct") return Suite.Direct(args[1], args[2], args[3]);
if (args[0] == "economie") return Suite.Economie(args[1], args[2], args[3], args.Length > 4 ? int.Parse(args[4]) : 0);
if (args[0] == "voix") return Suite.Voix(args[1], args[2]);
var (genre, modele, tsv, wavs) = (args[1], args[2], args[3], args[4]);
var nombre = args.Length > 5 ? int.Parse(args[5]) : 150;
var fils = args.Length > 6 ? int.Parse(args[6]) : 4;
var sauter = args.Length > 7 ? int.Parse(args[7]) : 0;
var decoder = Charger(genre, modele, fils);

double audio = 0; long erreurs = 0, mots = 0; var chrono = new Stopwatch(); var exemples = 0;
foreach (var ligne in File.ReadLines(tsv).Select(l => l.Split('\t')).DistinctBy(l => l[0]).Skip(sauter).Take(nombre))
{
    using var lecteur = new WaveFileReader(Path.Combine(wavs, ligne[1]));
    var ech = new List<float>(); var f = lecteur.ToSampleProvider(); var t = new float[16000]; int n;
    while ((n = f.Read(t.AsSpan())) > 0) ech.AddRange(t.AsSpan(0, n));
    var son = ech.ToArray();
    audio += son.Length / 16000.0;
    chrono.Start(); var texte = decoder(son); chrono.Stop();
    var (r, h) = (Mots(ligne[2]), Mots(texte));
    var e = Distance(r, h); erreurs += e; mots += r.Length;
    if (e > 0 && exemples++ < 6) Console.WriteLine($"  réf : {ligne[2]}\n  lu  : {texte}");
}
Console.WriteLine($"{Path.GetFileName(modele)} | fils {fils} | WER {100.0 * erreurs / mots:0.00} % sur {mots} mots | {audio / chrono.Elapsed.TotalSeconds:0.0} x temps réel | mémoire privée {Process.GetCurrentProcess().PrivateMemorySize64 / 1e6:0} Mo");

return 0;

static Func<float[], string> Charger(string genre, string d, int fils)
{
    string F(string motif) => Directory.GetFiles(d, motif)[0];
    if (genre == "direct")
    {
        var c = new OnlineRecognizerConfig();
        c.ModelConfig.Transducer.Encoder = F("encoder*.onnx"); c.ModelConfig.Transducer.Decoder = F("decoder*.onnx"); c.ModelConfig.Transducer.Joiner = F("joiner*.onnx");
        c.ModelConfig.Tokens = F("tokens.txt"); c.ModelConfig.NumThreads = fils;
        var r = new OnlineRecognizer(c);
        return s =>
        {
            using var flux = r.CreateStream();
            flux.SetOption("language", "fr");
            flux.AcceptWaveform(16000, s); flux.AcceptWaveform(16000, new float[16000]); flux.InputFinished();
            while (r.IsReady(flux)) r.Decode(flux);
            return r.GetResult(flux).Text;
        };
    }
    var o = new OfflineRecognizerConfig();
    o.ModelConfig.Tokens = F("*tokens.txt"); o.ModelConfig.NumThreads = fils;
    if (genre == "cohere")
    {
        o.ModelConfig.CohereTranscribe.Encoder = F("encoder*.onnx"); o.ModelConfig.CohereTranscribe.Decoder = F("decoder*.onnx");
        o.ModelConfig.CohereTranscribe.Language = "fr";
    }
    else
    {
        o.ModelConfig.Transducer.Encoder = F("encoder*.onnx"); o.ModelConfig.Transducer.Decoder = F("decoder*.onnx"); o.ModelConfig.Transducer.Joiner = F("joiner*.onnx");
        o.ModelConfig.ModelType = "nemo_transducer";
    }
    var x = new OfflineRecognizer(o);
    return s => { using var flux = x.CreateStream(); flux.AcceptWaveform(16000, s); x.Decode(flux); return flux.Result.Text; };
}

static string[] Mots(string s) => new string(s.ToLowerInvariant().Replace('’', '\'').Select(c => char.IsLetterOrDigit(c) ? c : ' ').ToArray()).Split(' ', StringSplitOptions.RemoveEmptyEntries);

static int Distance(string[] a, string[] b)
{
    var p = Enumerable.Range(0, b.Length + 1).ToArray();
    for (var i = 1; i <= a.Length; i++)
    {
        var q = new int[b.Length + 1]; q[0] = i;
        for (var j = 1; j <= b.Length; j++) q[j] = Math.Min(Math.Min(q[j - 1], p[j]) + 1, p[j - 1] + (a[i - 1] == b[j - 1] ? 0 : 1));
        p = q;
    }
    return p[^1];
}
