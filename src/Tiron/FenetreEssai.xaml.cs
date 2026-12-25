using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using Tiron.Audio;
using Tiron.Reunions;

namespace Tiron.Appli;

/// <summary>Avant une réunion : est-ce que ça marche ? Écoute le micro et le PC comme pour de vrai, montre ce qui arrive et ce qui est compris, et n'écrit rien sur le disque.</summary>
public partial class FenetreEssai : Window
{
    readonly Dictionary<Voie, Captation> _prises = [];
    readonly Dictionary<Voie, (float Fort, float Depuis, int Audible, string? Nom)> _etats = [];
    readonly Dictionary<Voie, (Egarement Avis, Niveaux Tous)> _regards = [];
    readonly Dictionary<Voie, string> _apercus = [];
    readonly DispatcherTimer _horloge = new() { Interval = TimeSpan.FromMilliseconds(1000 / Egarement.Cadence) };
    readonly Reunion _reunion = new();
    readonly Lock _verrou = new();
    Session? _session;
    bool _ferme;
    (Voie Voie, Peripherique Appareil)? _autre;

    public FenetreEssai()
    {
        InitializeComponent();
        _horloge.Tick += (_, _) => Battre();
        Loaded += async (_, _) => await DemarrerAsync();
        Closed += (_, _) => Finir();
        Compris.Text = "Chargement du modèle…";
        Compris.Opacity = 0.6;
    }

    async Task DemarrerAsync()
    {
        var r = Reglages.Actuels;
        foreach (var v in (Voie[])[Voie.Micro, Voie.Ordinateur])
        {
            _etats[v] = default; _apercus[v] = "";
            _regards[v] = (new(), new(v == Voie.Ordinateur));
            var prise = _prises[v] = new(v == Voie.Ordinateur, v == Voie.Micro ? r.Micro : r.Sortie, r.AnnulerLEcho);
            prise.PeripheriqueChange += nom => { lock (_verrou) _etats[v] = _etats[v] with { Nom = nom }; };
            prise.Echantillons += son => Recevoir(v, son);
            _ = Task.Run(prise.Demarrer);
        }
        _horloge.Start();
        try
        {
            var s = await Task.Run(() => new Session(Emplacements.Modeles, _reunion, [Voie.Micro, Voie.Ordinateur], new(r.MonNom, r.ListeDesCorrections())));
            s.Apercu += (v, t) => Dispatcher.BeginInvoke(() => { _apercus[v] = t; Ecrire(); });
            s.Ajoutee += _ => Dispatcher.BeginInvoke(Ecrire);
            lock (_verrou) if (!_ferme) _session = s;
            if (_ferme) { await Task.Run(s.Dispose); return; }
            Ecrire();
        }
        catch (Exception x) { Emplacements.Noter(x); Compris.Text = $"Le modèle de parole ne se charge pas : {x.Message}"; }
    }

    void Recevoir(Voie v, float[] son)
    {
        var fort = 0f; foreach (var x in son) fort = Math.Max(fort, Math.Abs(x));
        lock (_verrou)
        {
            var e = _etats[v];
            _etats[v] = e with { Fort = Math.Max(fort, e.Fort * 0.8f), Depuis = Math.Max(fort, e.Depuis) };
            if (!_ferme) _session?.Recevoir(v, son);
        }
    }

    void Battre()
    {
        _autre = null;
        foreach (var (v, nom, barre, verdict) in ((Voie, TextBlock, ProgressBar, TextBlock)[])[(Voie.Micro, MicroNom, MicroNiveau, MicroVerdict), (Voie.Ordinateur, SortieNom, SortieNiveau, SortieVerdict)])
        {
            float depuis;
            lock (_verrou)
            {
                var x = _etats[v];
                depuis = x.Depuis;
                _etats[v] = x with { Depuis = 0, Audible = x.Audible + (depuis > 0.02f ? 1 : 0) };
            }
            var e = _etats[v];
            nom.Text = e.Nom ?? "Aucun appareil";
            barre.Value = Enregistreur.Echelle(e.Fort);
            var (avis, tous) = _regards[v];
            var ailleurs = avis.Regarder(depuis, _prises[v].Id, tous.Lire());
            if (ailleurs is not null) _autre ??= (v, ailleurs);
            // Une seconde de son en tout, pour ne pas se réjouir d'un claquement.
            verdict.Text = (e.Audible >= Egarement.Cadence, v) switch
            {
                (true, Voie.Micro) => "✓ Il t'entend.",
                (true, _) => "✓ Il arrive.",
                _ when ailleurs is not null => v == Voie.Micro ? $"Il se tait, mais « {ailleurs.Nom} » entend quelque chose." : $"Rien n'arrive, mais « {ailleurs.Nom} » joue du son.",
                (_, Voie.Micro) => e.Nom is null ? "Aucun micro n'est accessible. Branche-en un, ou vérifie dans les Paramètres de Windows (Confidentialité et sécurité, Microphone)." : "Rien pour l'instant. Parle à voix normale.",
                _ => "Rien pour l'instant. Lance une vidéo ou un appel d'essai."
            };
        }
        Changer.Visibility = _autre is null ? Visibility.Collapsed : Visibility.Visible;
        if (_autre is { } a) Changer.Content = $"Écouter plutôt « {a.Appareil.Nom} »";
    }

    void ChangerDAppareil(object s, RoutedEventArgs e)
    {
        if (_autre is not { } a) return;
        // Un choix fait ici vaut pour les réunions à venir : c'est tout l'intérêt de l'essai.
        if (a.Voie == Voie.Micro) Reglages.Actuels.Micro = a.Appareil.Id; else Reglages.Actuels.Sortie = a.Appareil.Id;
        Reglages.Actuels.Enregistrer();
        _prises[a.Voie].Changer(a.Appareil.Id);
        _regards[a.Voie].Avis.Reprendre();
        Changer.Visibility = Visibility.Collapsed;
    }

    void Ecrire()
    {
        string texte; lock (_reunion) texte = string.Join(" ", _reunion.Repliques.TakeLast(4).Select(r => r.Texte));
        texte = string.Join(" ", ((string[])[texte, _apercus[Voie.Ordinateur], _apercus[Voie.Micro]]).Where(t => t.Length > 0));
        Compris.Opacity = texte.Length > 0 ? 1 : 0.6;
        Compris.Text = texte.Length > 0 ? texte : "Ce qui se dit s'écrira ici.";
    }

    void Finir()
    {
        _horloge.Stop();
        Session? s; lock (_verrou) { _ferme = true; s = _session; _session = null; }
        foreach (var p in _prises.Values) p.Dispose();
        foreach (var (_, tous) in _regards.Values) tous.Dispose();
        // Attend la phrase en cours de lecture : pas sur le fil de l'interface.
        if (s is not null) Task.Run(s.Dispose);
    }
}
