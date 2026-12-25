using System.Collections.ObjectModel;
using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using Microsoft.VisualBasic.FileIO;
using Microsoft.Win32;
using Tiron.Reunions;

namespace Tiron.Appli;

/// <summary>Une transcription : en direct si un enregistreur l'accompagne, sinon relue, corrigée et réécoutée.</summary>
public partial class PageTranscription : UserControl
{
    public static readonly DependencyProperty ChercheProperty = DependencyProperty.Register(nameof(Cherche), typeof(string), typeof(PageTranscription), new(""));
    public static readonly DependencyProperty TailleDuTexteProperty = DependencyProperty.Register(nameof(TailleDuTexte), typeof(double), typeof(PageTranscription), new(15.0));
    public static readonly DependencyProperty InterligneProperty = DependencyProperty.Register(nameof(Interligne), typeof(double), typeof(PageTranscription), new(23.0));
    public string Cherche { get => (string)GetValue(ChercheProperty); set => SetValue(ChercheProperty, value); }
    public double TailleDuTexte { get => (double)GetValue(TailleDuTexteProperty); set => SetValue(TailleDuTexteProperty, value); }
    public double Interligne { get => (double)GetValue(InterligneProperty); set => SetValue(InterligneProperty, value); }

    readonly FenetrePrincipale _fenetre;
    readonly ObservableCollection<Tour> _tours = [];
    readonly DispatcherTimer _horloge = new() { Interval = TimeSpan.FromMilliseconds(100) };
    readonly MediaPlayer _lecteur = new();
    Enregistreur? _direct;
    FenetreSousTitres? _sousTitres;
    bool _suivre = true, _parCode, _lit, _lecteurOuvert;
    int _redessin, _trouve = -1;
    readonly DispatcherTimer _frappe = new() { Interval = TimeSpan.FromSeconds(1) };
    bool _silenceSignale;
    readonly FinDAppel _finDAppel = new();
    FenetreFinDAppel? _demandeDeFin;
    long _prochainRegard;
    /// <summary>Dix minutes sans un mot : la réunion est sans doute finie, et l'écoute oubliée.</summary>
    const double SilenceSuspect = 600;

    public Reunion Reunion { get; }
    public bool EnClôture { get; private set; }
    /// <summary>C'est un fichier qui est en cours de transcription, pas une écoute.</summary>
    internal bool DeFichier => _direct?.Genre == Genre.Fichier;
    /// <summary>Mot cherché dans la liste de gauche, à retrouver à l'ouverture.</summary>
    public string AChercher { set { if (value.Length > 0) Chercher.Text = value; } }

    internal PageTranscription(FenetrePrincipale fenetre, Reunion reunion, Enregistreur? direct)
    {
        InitializeComponent();
        (_fenetre, Reunion, _direct) = (fenetre, reunion, direct);
        Titre.Text = reunion.Titre;
        Liste.ItemsSource = _tours;
        _parCode = true; Notes.Text = reunion.Notes; _parCode = false;
        VoletNotes.Visibility = reunion.Notes.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
        _frappe.Tick += (_, _) => EnregistrerLesNotes();
        Liste.AddHandler(Paragraphe.ClicEvent, new RoutedEventHandler(Ecouter));
        Liste.AddHandler(Paragraphe.ClicDroitEvent, new RoutedEventHandler(MenuDuTexte));
        _horloge.Tick += (_, _) => Battre();
        _lecteur.MediaEnded += (_, _) => { Arreter(); _lecteur.Position = TimeSpan.Zero; };
        _lecteur.MediaFailed += (_, e) => { Arreter(); BarreLecture.Visibility = Visibility.Collapsed; Emplacements.Noter(e.ErrorException); };
        if (direct is not null)
        {
            direct.Change += Demander;
            direct.Apercu += (v, t) => Dispatcher.BeginInvoke(() => MontrerLApercu(v, t));
            direct.Erreur += e => Dispatcher.BeginInvoke(() => Echec(e));
            direct.EntenduAilleurs += (v, p) => Dispatcher.BeginInvoke(() => ChangerDAppareil(v, p));
            direct.FichierLu += () => Dispatcher.BeginInvoke(async () => await TerminerAsync());
            _horloge.Start();
        }
        // Dans une fenêtre étroite, le titre passe avant la recherche, et les boutons se passent de leur nom.
        SizeChanged += (_, e) => (CaseDeRecherche.Width, SousTitresTexte.Visibility) = e.NewSize.Width < 700 ? (100, Visibility.Collapsed) : (170, Visibility.Visible);
        Redessiner();
    }

    /// <summary>La page n'est plus affichée. Le direct, lui, continue.</summary>
    internal void Quitter()
    {
        FinirLaSaisie();
        EnregistrerLesNotes();
        Arreter();
        if (_direct is null) { _lecteur.Close(); _lecteurOuvert = false; }
    }

    // ---- Dessin ----

    /// <summary>Regroupe les demandes : le fil d'écriture peut en envoyer plusieurs avant que l'écran ne suive.</summary>
    void Demander()
    {
        if (Interlocked.Exchange(ref _redessin, 1) == 1) return;
        Dispatcher.BeginInvoke(DispatcherPriority.Background, () => { _redessin = 0; Dessiner(); });
    }

    internal void Redessiner()
    {
        TailleDuTexte = Reglages.Actuels.TailleDuTexte;
        Interligne = Math.Round(TailleDuTexte * 1.5);
        Dessiner();
        MontrerLaPrecedente();
        var direct = _direct is not null;
        BarreDirect.Visibility = direct ? Visibility.Visible : Visibility.Collapsed;
        var son = direct ? null : Reunion.CheminAudio;
        BarreLecture.Visibility = son is null ? Visibility.Collapsed : Visibility.Visible;
        if (son is not null)
        {
            _parCode = true; Curseur.Maximum = Math.Max(Reunion.Duree, 1); _parCode = false;
            TempsLecture.Text = $"{Reunion.Heure(Curseur.Value)} / {Reunion.Heure(Reunion.Duree)}";
        }
        var fichier = _direct?.Genre == Genre.Fichier;
        Progression.Visibility = fichier ? Visibility.Visible : Visibility.Collapsed;
        BoutonPause.Visibility = BoutonMarquer.Visibility = BoutonSousTitres.Visibility = Voyant.Visibility = Chrono.Visibility = direct && !fichier ? Visibility.Visible : Visibility.Collapsed;
        TerminerTexte.Text = fichier ? "Arrêter là" : "Terminer";
        BoutonMarquer.ToolTip = "Marquer ce moment comme important (Ctrl + M" + (_fenetre.RaccourciActif ? ", ou Ctrl + Alt + M depuis n'importe quelle application)" : ")");
        BoutonMicro.Visibility = _direct?.Genre == Genre.EnLigne ? Visibility.Visible : Visibility.Collapsed;
        NiveauMicro.Visibility = _direct?.Genre is Genre.EnLigne or Genre.SurPlace ? Visibility.Visible : Visibility.Collapsed;
        NiveauOrdinateur.Visibility = _direct?.Genre is Genre.EnLigne or Genre.Ordinateur ? Visibility.Visible : Visibility.Collapsed;
    }

    void Dessiner()
    {
        lock (Reunion)
        {
            var voulus = Tour.Decouper(Reunion.Repliques);
            var marques = Reunion.Marques([.. voulus.Select(t => t[0].Debut)]);
            // Un tour se reconnaît à sa première réplique : seuls ceux qui ont changé sont redessinés.
            var i = 0;
            for (; i < voulus.Count; i++)
            {
                if (i < _tours.Count && !ReferenceEquals(_tours[i].Repliques[0], voulus[i][0]))
                {
                    var plusLoin = -1;
                    for (var j = i + 1; j < Math.Min(_tours.Count, i + 4); j++) if (ReferenceEquals(_tours[j].Repliques[0], voulus[i][0])) { plusLoin = j; break; }
                    if (plusLoin > 0) while (plusLoin-- > i) _tours.RemoveAt(i);
                    else _tours.Insert(i, new());
                }
                else if (i >= _tours.Count) _tours.Add(new());
                _tours[i].Remplir(voulus[i], Reunion, marques.Contains(i));
            }
            while (_tours.Count > voulus.Count) _tours.RemoveAt(_tours.Count - 1);

            var gens = Reunion.Repliques.Select(r => r.Locuteur).Distinct().Count();
            var personnes = gens > 1 ? $" · {gens} personnes" : "";
            var invites = Reunion.Invites.Count switch { 0 => "", 1 => " · 1 invité", var n => $" · {n} invités" };
            SousTitre.Text = $"{Reunion.Date.ToString("dddd d MMMM yyyy 'à' HH'h'mm", System.Globalization.CultureInfo.GetCultureInfo("fr-FR"))}{(_direct is null ? $" · {Reunion.Heure(Reunion.Duree)}" : "")}{personnes}{invites}";
            SousTitre.ToolTip = gens > 1 ? string.Join("\n", LesTempsDeParole()) : null;
        }
        Vide.Visibility = _tours.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        Vide.Text = _direct is null ? "Aucune parole n'a été entendue dans cet enregistrement." : _direct.Genre == Genre.Fichier ? "Lecture du fichier…" : _direct.EnPause ? "" : "J'écoute. Le texte s'écrit ici dès que quelqu'un parle.";
        if (_suivre && _direct is not null) Dispatcher.BeginInvoke(DispatcherPriority.Loaded, () => Defilement?.ScrollToEnd());
        if (Cherche.Length > 0) Compter();
    }

    IEnumerable<string> LesTempsDeParole() => Reunion.TempsDeParole().Select(t => $"{t.Nom} : {Reunion.Heure(t.Secondes)} ({t.Part:P0})");

    ScrollViewer? Defilement => Liste.Template.FindName("Defilement", Liste) as ScrollViewer;

    void Defile(object s, ScrollChangedEventArgs e)
    {
        if (_direct is null) return;
        // Le texte qui s'allonge change aussi la hauteur : seul un geste de la personne arrête le suivi.
        if (e.ExtentHeightChange == 0 && e.ViewportHeightChange == 0) _suivre = e.VerticalOffset >= e.ExtentHeight - e.ViewportHeight - 40;
        Suivre.Visibility = _suivre ? Visibility.Collapsed : Visibility.Visible;
    }

    void RevenirAuDirect(object s, RoutedEventArgs e) { _suivre = true; Suivre.Visibility = Visibility.Collapsed; Defilement?.ScrollToEnd(); }

    // ---- Direct ----

    void MontrerLApercu(Voie v, string texte)
    {
        if (_direct is null) return;
        var ou = v == Voie.Micro ? ApercuMicro : ApercuOrdinateur;
        ou.Text = texte;
        ou.Visibility = texte.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
        EnTrain.Visibility = ApercuMicro.Text.Length + ApercuOrdinateur.Text.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
        EcrireLesSousTitres();
        if (_suivre) Dispatcher.BeginInvoke(DispatcherPriority.Loaded, () => Defilement?.ScrollToEnd());
    }

    void EcrireLesSousTitres()
    {
        if (_sousTitres is null) return;
        string dernier;
        lock (Reunion) dernier = Reunion.Repliques is [.., var r] && _direct is not null && _direct.Position - r.Fin < 8 ? r.Texte : "";
        var enTrain = string.Join("  ", ((string[])[ApercuOrdinateur.Text, ApercuMicro.Text]).Where(t => t.Length > 0));
        _sousTitres.Ecrire((dernier + " " + enTrain).Trim());
    }

    void Battre()
    {
        if (_direct is { } d)
        {
            if (EnClôture) return;
            Chrono.Text = Reunion.Heure(d.Position);
            Voyant.Opacity = d.EnPause ? 0.25 : 0.55 + 0.45 * Math.Sin(Environment.TickCount64 / 320.0);
            Mesurer(Voie.Micro, BarreMicro, NomMicro, "Micro");
            Mesurer(Voie.Ordinateur, BarreOrdinateur, NomOrdinateur, "Son du PC");
            if (d.Genre == Genre.Fichier && d.DureeDuFichier > 0)
            {
                var fait = Math.Max(0, d.Position - d.Attente);
                BarreFichier.Value = fait / d.DureeDuFichier;
                ProgressionTexte.Text = d.Pret ? $"{Reunion.Heure(fait)} sur {Reunion.Heure(d.DureeDuFichier)}{_fenetre.EnAttente switch { 0 => "", 1 => ", puis 1 autre fichier", var n => $", puis {n} autres fichiers" }}" : "Chargement du modèle…";
            }
            double silence; lock (Reunion) silence = d.Genre == Genre.Fichier || d.EnPause ? 0 : Reunion.SilenceA(d.Position - d.Attente);
            if (silence < SilenceSuspect) _silenceSignale = false;
            else if (!_silenceSignale) { _silenceSignale = true; _fenetre.Clignoter(); }
            var limite = Reglages.Actuels.MinutesAvantLaFin * 60;
            if (limite > 0 && silence >= limite) { TerminerSeul(limite / 60); return; }
            RegarderLAppel(d);
            var avis = d.EnPause ? "En pause : rien n'est écouté."
                : d.Genre != Genre.Fichier && d.Pret && !d.MicroCoupe && d.Niveau(Voie.Micro) is not null && d.Peripherique(Voie.Micro) is null ? "Aucun micro n'est accessible. Branche-en un, ou vérifie dans les Paramètres de Windows (Confidentialité et sécurité, Microphone) que les applications de bureau y ont droit."
                : d.SonPerdu ? "Le son n'est plus enregistré : le disque est plein ou débranché. Le texte, lui, continue de s'écrire."
                : d.Genre != Genre.Fichier && d.Attente > 25 ? $"Ce PC n'écrit pas aussi vite que ça parle : {d.Attente:0} secondes de retard. Rien n'est perdu, le texte rattrapera."
                : silence >= SilenceSuspect ? $"Personne ne parle depuis {silence / 60:0} minutes. Si la réunion est finie, pense à terminer.{(limite > 0 ? $" Tiron le fera seul au bout {DureeEnMots(limite / 60, "de ", "d'")}." : "")}"
                : d.MicroCoupe ? "Ton micro est coupé dans Tiron : les autres sont transcrits, pas toi."
                : "";
            AvisTexte.Text = avis;
            Avis.Visibility = avis.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
        }
        else if (_lit)
        {
            var t = _lecteur.Position.TotalSeconds;
            _parCode = true; Curseur.Value = t; _parCode = false;
            Situer(t);
        }

        void Mesurer(Voie v, ProgressBar barre, TextBlock nom, string defaut)
        {
            if (_direct!.Niveau(v) is not { } n) return;
            barre.Value = _direct.EnPause ? 0 : n;
            nom.Text = defaut; nom.ToolTip = _direct.Peripherique(v) ?? "Aucun périphérique";
        }
    }

    void Pause(object s, RoutedEventArgs e)
    {
        if (_direct is null || !_direct.Pret) return;
        _direct.Pause();
        (PauseIcone.Text, PauseTexte.Text) = _direct.EnPause ? ("\uE768", "Reprendre") : ("\uE769", "Pause");
        Dessiner();
    }

    void CouperLeMicro(object s, RoutedEventArgs e)
    {
        if (_direct is not { } d) return;
        d.MicroCoupe = !d.MicroCoupe;
        MicroIcone.Text = d.MicroCoupe ? "\uF781" : "\uE720";
        if (d.MicroCoupe) MicroIcone.SetResourceReference(TextBlock.ForegroundProperty, "SystemFillColorCriticalBrush"); else MicroIcone.ClearValue(TextBlock.ForegroundProperty);
        var nom = d.MicroCoupe ? "Rouvrir mon micro" : "Couper mon micro";
        System.Windows.Automation.AutomationProperties.SetName(BoutonMicro, nom);
        BoutonMicro.ToolTip = d.MicroCoupe ? nom : nom + " dans Tiron. Le couper dans Teams ne suffit pas : Tiron l'entendrait encore.";
    }

    static string DureeEnMots(int minutes, string de = "", string d = "") => minutes switch { 60 => d + "une heure", 120 => de + "deux heures", 1 => d + "une minute", _ => $"{de}{minutes} minutes" };

    void TerminerSeul(int minutes) => TerminerSeul($"Tiron a terminé seul, après {DureeEnMots(minutes)} sans un mot.");

    async void TerminerSeul(string pourquoi)
    {
        await TerminerAsync();
        Offrir(pourquoi, "D'accord");
        _fenetre.Clignoter();
    }

    /// <summary>Toutes les trois secondes : l'appel que l'on transcrit est-il fini ?</summary>
    void RegarderLAppel(Enregistreur d)
    {
        if (d.Genre is not (Genre.EnLigne or Genre.Ordinateur) || !Reglages.Actuels.TerminerAvecLAppel || Environment.TickCount64 < _prochainRegard) return;
        _prochainRegard = Environment.TickCount64 + 3000;
        double silence; lock (Reunion) silence = d.EnPause ? double.MaxValue : ApercuOrdinateur.Text.Length > 0 ? 0 : Reunion.SilenceA(d.Position - d.Attente, Voie.Ordinateur);
        var fini = _finDAppel.Regarder(Appels.EnCours(), DateTime.Now, silence);
        // L'appel a repris, ou quelqu'un parle encore : la question tombe.
        if (fini is null) { _demandeDeFin?.Ranger(); return; }
        if (_demandeDeFin is not null) return;
        var f = _demandeDeFin = new(fini.Application, fini.Sur ? 60 : 0);
        f.Closed += (_, _) => _demandeDeFin = null;
        f.Continuer += _finDAppel.Ecarter;
        f.Terminer += () => TerminerSeul(fini.Application == "le navigateur" ? "Terminé : le navigateur n'utilise plus le micro." : $"Terminé avec l'appel {fini.Application}.");
        f.Show();
    }

    void MontrerLaPrecedente()
    {
        var avant = _fenetre.Precedente(Reunion);
        Precedente.Visibility = avant is null ? Visibility.Collapsed : Visibility.Visible;
        if (avant is { } a) (PrecedenteTexte.Text, _precedente) = ($"La fois d'avant : {a.Date:dd/MM/yyyy}", a.Ouvrir);
    }

    Action? _precedente;
    void OuvrirLaPrecedente(object s, RoutedEventArgs e) => _precedente?.Invoke();

    async void Terminer(object s, RoutedEventArgs e)
    {
        // « Arrêter là » vaut pour toute la série de fichiers.
        _fenetre.OublierLaFile();
        await TerminerAsync();
    }

    /// <summary>
    /// La réunion passe par un autre appareil que celui qu'on écoute. Si un appel est en cours et que le nôtre n'a jamais rien donné,
    /// on change tout de suite et on le dit : la personne est dans son appel, pas devant Tiron. Sinon, on demande.
    /// </summary>
    void ChangerDAppareil(Voie v, Audio.Peripherique p)
    {
        // Une question à la fois ; celle-ci reviendra.
        if (_direct is not { Clos: false } d || EnClôture || Offre.IsVisible) return;
        var micro = v == Voie.Micro;
        var avant = d.Peripherique(v) ?? "l'appareil habituel";
        if ((micro ? Reglages.Actuels.Micro : Reglages.Actuels.Sortie) is null && !d.DejaEntendu(v) && Appels.EnCours().Count > 0)
        {
            d.Ecouter(v, p.Id);
            Offrir($"« {avant} » ne donnait rien : Tiron écoute maintenant « {p.Nom} », où {(micro ? "passe ta voix" : "passe le son")}.", "Revenir", "D'accord", null, () => { d.Ecarter(v, p.Id); d.Ecouter(v, null); });
            return;
        }
        Offrir($"Rien n'arrive de « {avant} », mais « {p.Nom} » {(micro ? "entend quelque chose" : "joue du son")}. La réunion passe peut-être par là.", "Non", "L'écouter", () => d.Ecouter(v, p.Id), () => d.Ecarter(v, p.Id));
        _fenetre.Clignoter();
    }

    // ---- Notes ----

    void MontrerLesNotes(object s, RoutedEventArgs e)
    {
        VoletNotes.Visibility = VoletNotes.IsVisible ? Visibility.Collapsed : Visibility.Visible;
        if (VoletNotes.Visibility == Visibility.Visible) Dispatcher.BeginInvoke(DispatcherPriority.Input, () => { Notes.Focus(); Notes.CaretIndex = Notes.Text.Length; });
    }

    void NotesChangees(object s, TextChangedEventArgs e)
    {
        if (_parCode) return;
        lock (Reunion) Reunion.Notes = Notes.Text.ReplaceLineEndings("\n");
        _frappe.Stop(); _frappe.Start();
    }

    /// <summary>Une seconde après la dernière lettre, ou en quittant la page.</summary>
    void EnregistrerLesNotes()
    {
        if (!_frappe.IsEnabled) return;
        _frappe.Stop();
        Enregistrer();
    }

    // ---- Moments importants ----

    FenetreMarque? _marque;

    /// <summary>Marque sans revenir à Tiron, et le confirme par-dessus la réunion.</summary>
    internal void MarquerDeLoin()
    {
        if (_direct is not { } d || DeFichier || EnClôture) return;
        MarquerMaintenant(this, new());
        _marque?.Close();
        (_marque = new(Reunion.Heure(d.Position))).Show();
    }

    async void MarquerMaintenant(object s, RoutedEventArgs e)
    {
        if (_direct is not { } d || DeFichier) return;
        lock (Reunion) Reunion.Moments.Add(Math.Round(d.Position, 1));
        d.Modifier();
        MarquerIcone.Text = "\uE735"; await Task.Delay(1200); MarquerIcone.Text = "\uE734";
    }

    void MarquerLePassage(object s, RoutedEventArgs e)
    {
        if (TourDe(s) is not { } t || _tours.IndexOf(t) is not (>= 0 and var i)) return;
        lock (Reunion)
        {
            var debuts = _tours.Select(t => t.Repliques[0].Debut).ToList();
            if (!_tours[i].Marque) Reunion.Moments.Add(debuts[i]);
            else Reunion.Moments.RemoveAll(m => { var q = debuts.Count - 1; while (q > 0 && debuts[q] > m + 0.05) q--; return q == i; });
        }
        Enregistrer();
    }

    void AllerAu(Tour t)
    {
        _suivre = false;
        if (_tours.IndexOf(t) is >= 0 and var i) Panneau(Liste)?.BringIndexIntoViewPublic(i);
    }

    // ---- Propositions ----

    Action? _offre;

    internal void Offrir(string texte, string non, string? oui = null, Action? geste = null, Action? refus = null)
    {
        (OffreTexte.Text, OffreNon.Content, OffreOui.Content, _offre, _refus) = (texte, non, oui, geste, refus);
        OffreOui.Visibility = oui is null ? Visibility.Collapsed : Visibility.Visible;
        Offre.Visibility = Visibility.Visible;
    }

    Action? _refus;
    void RefuserLOffre(object s, RoutedEventArgs e) { Offre.Visibility = Visibility.Collapsed; _refus?.Invoke(); }
    void AccepterLOffre(object s, RoutedEventArgs e) { Offre.Visibility = Visibility.Collapsed; _offre?.Invoke(); }

    internal void Apprendre() => _direct?.Apprendre();

    /// <summary>Après une correction : si elle porte sur un nom, propose de la faire partout, ici et à l'avenir.</summary>
    void ProposerDApprendre(string avant, string apres)
    {
        Offre.Visibility = Visibility.Collapsed;
        if (Tiron.Parole.Corrections.Deduire(avant, apres) is not var (entendu, ecrit) || Reglages.Actuels.ListeDesCorrections().Contains((entendu, ecrit))) return;
        Offrir($"Toujours écrire « {ecrit} » quand Tiron entend « {entendu} » ?", "Non", "Oui, partout", () =>
        {
            Reglages.Actuels.Apprendre(entendu, ecrit);
            _direct?.Apprendre();
            Retoucher($"« {ecrit} » partout", () => Reunion.Corriger(new([(entendu, ecrit)])));
        });
    }

    /// <summary>Une transcription d'avant profite des mots appris depuis.</summary>
    void CorrigerAvecMesMots()
    {
        FinirLaSaisie();
        var combien = 0;
        var mots = new Tiron.Parole.Corrections(Reglages.Actuels.ListeDesCorrections());
        if (!Retoucher("correction avec tes mots", () => combien = Reunion.Corriger(mots).Count)) Offrir("Rien à corriger ici : tes mots y sont déjà bien écrits, ou n'y sont pas.", "Compris");
        else Offrir($"{(combien == 1 ? "Une phrase corrigée" : $"{combien} phrases corrigées")} avec tes mots.", "Garder", "Annuler", Annuler);
    }

    // ---- Annuler ----

    readonly Stack<(Retouche Geste, Action? Moteur)> _gestes = new();

    /// <summary>Fait un geste sur la transcription, en gardant de quoi l'annuler. Faux s'il n'a rien changé.</summary>
    /// <param name="moteur">Ce que l'écoute en cours doit défaire de son côté.</param>
    bool Retoucher(string nom, Action geste, Action? moteur = null)
    {
        // Une proposition d'annuler ne vaut que pour le dernier geste.
        Offre.Visibility = Visibility.Collapsed;
        Retouche? x; lock (Reunion) x = Retouche.Faire(Reunion, nom, geste);
        if (x is null) return false;
        _gestes.Push((x, moteur));
        Enregistrer();
        return true;
    }

    void Annuler()
    {
        FinirLaSaisie();
        if (!_gestes.TryPop(out var g)) return;
        Offre.Visibility = Visibility.Collapsed;
        lock (Reunion) { g.Moteur?.Invoke(); g.Geste.Defaire(); }
        Enregistrer();
    }

    internal async Task TerminerAsync()
    {
        if (_direct is not { } d || EnClôture) return;
        EnClôture = true;
        BoutonTerminer.IsEnabled = BoutonPause.IsEnabled = false;
        TerminerTexte.Text = "Dernières phrases…";
        Avis.Visibility = Visibility.Collapsed;
        _sousTitres?.Close();
        _demandeDeFin?.Ranger();
        try { await d.TerminerAsync(); }
        catch (Exception x) { Emplacements.Noter(x); MessageBox.Show(_fenetre, $"La fin de la transcription a échoué :\n\n{x.Message}", "Tiron", MessageBoxButton.OK, MessageBoxImage.Warning); }
        finally
        {
            d.Dispose();
            _direct = null; EnClôture = false;
            // Les voix viennent d'être rangées à nouveau : revenir à un état d'avant les mélangerait.
            _gestes.Clear();
            if (_offre == Annuler) Offre.Visibility = Visibility.Collapsed;
            _horloge.Stop();
            if (d.SonPerdu) Offrir("Le disque s'est rempli, ou a été débranché : la fin du son manque. Le texte est entier.", "D'accord");
            EnTrain.Visibility = Suivre.Visibility = Visibility.Collapsed;
            Redessiner();
            _fenetre.DirectTermine(this);
        }
    }

    async void Echec(Exception x)
    {
        Emplacements.Noter(x);
        MessageBox.Show(_fenetre, $"La transcription s'est arrêtée :\n\n{x.Message}\n\nCe qui était écrit est gardé.", "Tiron", MessageBoxButton.OK, MessageBoxImage.Warning);
        await TerminerAsync();
    }

    void MontrerLesSousTitres(object s, RoutedEventArgs e)
    {
        if (_sousTitres is not null) { _sousTitres.Close(); return; }
        _sousTitres = new FenetreSousTitres();
        _sousTitres.Closed += (_, _) => _sousTitres = null;
        _sousTitres.Show();
        EcrireLesSousTitres();
    }

    // ---- Corrections ----

    void Enregistrer()
    {
        if (_direct is not null) { _direct.Modifier(); return; }
        try { lock (Reunion) Reunion.Enregistrer(); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { Emplacements.Noter(e); MessageBox.Show(_fenetre, $"La correction n'a pas pu être enregistrée :\n\n{e.Message}", "Tiron"); }
        Dessiner();
        _fenetre.Rafraichir(Reunion);
    }

    /// <summary>Le tour d'un bouton ; null si finir la saisie en cours vient de retirer ce passage de la liste.</summary>
    static Tour? TourDe(object s) => ((FrameworkElement)s).DataContext as Tour;

    void Corriger(object s, RoutedEventArgs e) { FinirLaSaisie(); TourDe(s)?.Editer(true); }

    void SaisieVisible(object s, DependencyPropertyChangedEventArgs e)
    {
        if (e.NewValue is true && s is TextBox t) Dispatcher.BeginInvoke(DispatcherPriority.Input, () => { t.Focus(); t.CaretIndex = t.Text.Length; });
    }

    void ToucheDeSaisie(object s, KeyEventArgs e)
    {
        if (TourDe(s) is not { } t) return;
        if (e.Key == Key.Escape) { t.Editer(false); e.Handled = true; }
        else if (e.Key == Key.Enter) { Valider(t); e.Handled = true; }
    }

    // Le menu contextuel (copier, orthographe) prend le clavier sans que la saisie soit finie.
    void FinDeSaisie(object s, KeyboardFocusChangedEventArgs e) { if (e.NewFocus is not (System.Windows.Controls.ContextMenu or MenuItem) && ((FrameworkElement)s).DataContext is Tour t) Valider(t); }

    void FinirLaSaisie() { foreach (var t in _tours.Where(t => t.Edite).ToList()) Valider(t); }

    void Valider(Tour t)
    {
        if (!t.Edite) return;
        var (texte, ancien) = (t.Texte.Trim(), string.Join(" ", t.Repliques.Select(r => r.Texte)));
        t.Editer(false);
        var fait = Retoucher(texte.Length > 0 ? "correction du texte" : "suppression du passage", () =>
        {
            var avant = t.Repliques.Where(Reunion.Repliques.Contains).ToList();
            if (avant.Count == 0 || texte == string.Join(" ", avant.Select(r => r.Texte))) return;
            // Un passage vidé est un passage supprimé. Sinon ses répliques n'en font plus qu'une : on ne sait plus quel mot vient d'où.
            if (texte.Length > 0) (avant[0].Texte, avant[0].Fin) = (texte, avant[^1].Fin);
            foreach (var r in texte.Length > 0 ? avant.Skip(1) : avant) Reunion.Repliques.Remove(r);
        });
        if (!fait) return;
        if (texte.Length > 0) ProposerDApprendre(ancien, texte); else Offrir("Passage supprimé.", "D'accord", "Annuler", Annuler);
    }

    void MenuDuLocuteur(object s, RoutedEventArgs e)
    {
        if (TourDe(s) is not { } tour) return;
        var (id, nom) = (tour.Locuteur, tour.Nom);
        List<Locuteur> autres;
        lock (Reunion) autres = [.. Reunion.Locuteurs.Where(l => l.Id != id)];
        var menu = new ContextMenu { PlacementTarget = (UIElement)s };
        var libres = InvitesLibres();
        if (libres.Count > 0)
        {
            var invite = new MenuItem { Header = $"« {nom} » est l'invité" }; menu.Items.Add(invite);
            foreach (var i in libres) Ajouter(invite, i, () => Renommer(i));
        }
        Ajouter(menu, $"Renommer « {nom} »…", () => { if (Question.Poser(_fenetre, $"Qui est « {nom} » ?", nom) is { Length: > 0 } neuf && neuf != nom) Renommer(neuf); });
        void Renommer(string neuf)
        {
            Locuteur? homonyme;
            lock (Reunion)
            {
                homonyme = Reunion.Locuteurs.Find(l => l.Id != id && l.Nom.Equals(neuf, StringComparison.CurrentCultureIgnoreCase));
            }
            // Deux voix du même nom sont la même personne, entendue de deux façons.
            if (homonyme is not null) Fusionner(id, homonyme.Id);
            else Retoucher($"« {nom} » renommé", () => { if (Reunion.Locuteurs.Find(l => l.Id == id) is { } l) l.Nom = neuf; });
        }
        var qui = new MenuItem { Header = "Ce passage est de" }; menu.Items.Add(qui);
        Choisir(qui, id, "passage attribué", n => { foreach (var r in tour.Repliques) (r.Locuteur, r.Fige) = (n, true); });
        if (autres.Count > 0)
        {
            var fusion = new MenuItem { Header = $"« {nom.Replace("_", "__")} » est en fait" }; menu.Items.Add(fusion);
            foreach (var l in autres) Ajouter(fusion, l.Nom, () => Fusionner(id, l.Id));
        }
        menu.IsOpen = true;
    }

    /// <summary>Les invités que personne n'a encore pris pour nom.</summary>
    List<string> InvitesLibres()
    {
        lock (Reunion) return [.. Agenda.RendezVous.Personnes(Reunion.Invites).Where(i => !Reunion.Locuteurs.Exists(l => l.Nom.Equals(i, StringComparison.CurrentCultureIgnoreCase))).Order(StringComparer.CurrentCultureIgnoreCase)];
    }

    /// <summary>Ajoute au menu tous ceux qui peuvent parler : les voix connues, les invités, ou quelqu'un à nommer.</summary>
    void Choisir(ItemsControl menu, int sauf, string quoi, Action<int> geste)
    {
        List<Locuteur> autres; lock (Reunion) autres = [.. Reunion.Locuteurs.Where(l => l.Id != sauf)];
        foreach (var l in autres) Ajouter(menu, l.Nom, () => Retoucher(quoi, () => geste(l.Id)));
        if (autres.Count > 0) menu.Items.Add(new Separator());
        foreach (var i in InvitesLibres()) Ajouter(menu, i, () => Nouveau(i));
        Ajouter(menu, "Quelqu'un d'autre…", () => { if (Question.Poser(_fenetre, "Qui parle dans ce passage ?", "") is { Length: > 0 } nom) Nouveau(nom); });

        void Nouveau(string nom) => Retoucher(quoi, () =>
        {
            if (Reunion.Locuteurs.Find(l => l.Nom.Equals(nom, StringComparison.CurrentCultureIgnoreCase)) is { } connu) { geste(connu.Id); return; }
            // Loin des numéros donnés aux voix pendant l'écoute, qui pourraient sinon tomber sur le même.
            var n = Math.Max(1000, Reunion.Locuteurs.Select(x => x.Id).DefaultIfEmpty().Max() + 1);
            Reunion.Locuteurs.Add(new() { Id = n, Nom = nom });
            geste(n);
        });
    }

    /// <summary>Clic droit dans le texte : là où la voix change, le passage se coupe.</summary>
    void MenuDuTexte(object s, RoutedEventArgs e)
    {
        var p = (Paragraphe)e.OriginalSource;
        if (p.Tour is not { } tour || p.Cliquee is not { } r) return;
        var (texte, position) = (r.Texte, p.Position);
        var suivantes = tour.Repliques.SkipWhile(x => !ReferenceEquals(x, r)).Skip(1).ToList();
        var (debut, fin) = Reunion.Phrase(texte, position);
        Action? apres = null;
        var menu = new ContextMenu { PlacementTarget = p, Placement = System.Windows.Controls.Primitives.PlacementMode.MousePoint };
        Sorte($"À partir de « {Court(texte[Reunion.DebutDuMot(texte, position)..], 28)} », c'est", n => Reunion.AttribuerDepuis(r, position, suivantes, n));
        if (_direct is null && !_fenetre.Occupe) apres = () => Separer(r, position);
        Sorte($"Seulement « {Court(texte[debut..fin].Trim(), 34)} », c'est", n => Reunion.AttribuerLaPhrase(r, position, n));
        if (apres is not null) { menu.Items.Add(new Separator()); Ajouter(menu, "Une autre réunion commence ici…", apres); }
        menu.IsOpen = true;

        void Sorte(string titre, Action<int> geste)
        {
            var i = new MenuItem { Header = titre.Replace("_", "__") }; menu.Items.Add(i);
            // Pendant l'écoute, la réplique a pu être retirée ou réécrite tandis que le menu était ouvert.
            Choisir(i, tour.Locuteur, "passage coupé", n => { if (Reunion.Repliques.Contains(r) && r.Texte == texte) geste(n); });
        }
    }

    static string Court(string t, int lettres = 60) => t.Length > lettres ? t[..lettres].TrimEnd() + "…" : t;

    static void Ajouter(ItemsControl menu, string texte, Action geste)
    {
        // Un nom peut contenir un trait de soulignement, que WPF prendrait pour un raccourci.
        var i = new MenuItem { Header = texte.Replace("_", "__") };
        i.Click += (_, _) => geste();
        menu.Items.Add(i);
    }

    void Fusionner(int de, int vers)
    {
        Action? moteur = null;
        string avant, apres; lock (Reunion) (avant, apres) = (Reunion.NomDe(de), Reunion.NomDe(vers));
        if (Retoucher($"« {avant} » devenu « {apres} »", () =>
        {
            moteur = _direct?.Fusionner(de, vers);
            foreach (var r in Reunion.Repliques.Where(r => r.Locuteur == de)) r.Locuteur = vers;
            Reunion.Locuteurs.RemoveAll(l => l.Id == de);
        }, () => moteur?.Invoke())) Offrir($"« {avant} » est maintenant « {apres} ».", "D'accord", "Annuler", Annuler);
    }

    void Details(object s, RoutedEventArgs e)
    {
        FinirLaSaisie();
        if (new FenetreDetails(Reunion) { Owner = _fenetre }.ShowDialog() == true) DetailsChanges();
    }

    /// <summary>Le titre, les invités ou l'ordre du jour ont changé.</summary>
    internal void DetailsChanges()
    {
        Titre.Text = Reunion.Titre;
        _direct?.Connaitre();
        Enregistrer();
        Dessiner();
        MontrerLaPrecedente();
        _fenetre.Rafraichir(Reunion);
    }

    void TitreChange(object s, KeyboardFocusChangedEventArgs e)
    {
        var t = Titre.Text.Trim();
        if (t.Length == 0) { Titre.Text = Reunion.Titre; return; }
        if (t == Reunion.Titre) return;
        lock (Reunion) Reunion.Titre = t;
        Enregistrer();
        MontrerLaPrecedente();
        _fenetre.Rafraichir(Reunion);
    }

    void ToucheDuTitre(object s, KeyEventArgs e)
    {
        if (e.Key == Key.Escape) Titre.Text = Reunion.Titre;
        if (e.Key is Key.Enter or Key.Escape) { Keyboard.ClearFocus(); _fenetre.Focus(); }
    }

    // ---- Réécoute ----

    void Ecouter(object s, RoutedEventArgs e)
    {
        if (_direct is null && Reunion.CheminAudio is not null && ((Paragraphe)e.OriginalSource).Cliquee is { } r) Lire(Math.Max(0, r.Debut - 0.2));
    }

    void Lire(double? depuis = null)
    {
        if (!_lecteurOuvert) { _lecteur.Open(new Uri(Reunion.CheminAudio!)); _lecteurOuvert = true; }
        if (depuis is { } d) _lecteur.Position = TimeSpan.FromSeconds(d);
        _lecteur.Play();
        _lecteur.SpeedRatio = double.Parse((string)((ComboBoxItem)Vitesse.SelectedItem).Tag, System.Globalization.CultureInfo.InvariantCulture);
        _lit = true; LireIcone.Text = "\uE769";
        _horloge.Start();
    }

    void Arreter()
    {
        if (!_lit) return;
        _lecteur.Pause();
        _lit = false; LireIcone.Text = "\uE768";
        if (_direct is null) _horloge.Stop();
        foreach (var t in _tours) t.Lire(null);
    }

    void LireOuArreter(object s, RoutedEventArgs e) { if (_lit) Arreter(); else Lire(_lecteurOuvert ? null : Curseur.Value); }

    void Situer(double t)
    {
        TempsLecture.Text = $"{Reunion.Heure(t)} / {Reunion.Heure(Reunion.Duree)}";
        foreach (var tour in _tours) tour.Lire(tour.Repliques.LastOrDefault(r => r.Debut <= t + 0.3 && r.Fin > t));
    }

    void CurseurChange(object s, RoutedPropertyChangedEventArgs<double> e)
    {
        if (_parCode || !IsLoaded) return;
        if (_lecteurOuvert) _lecteur.Position = TimeSpan.FromSeconds(e.NewValue);
        Situer(e.NewValue);
    }

    void VitesseChangee(object s, SelectionChangedEventArgs e)
    {
        if (_lit) _lecteur.SpeedRatio = double.Parse((string)((ComboBoxItem)Vitesse.SelectedItem).Tag, System.Globalization.CultureInfo.InvariantCulture);
    }

    void Reculer(object s, RoutedEventArgs e) => Sauter(-5);
    void Avancer(object s, RoutedEventArgs e) => Sauter(5);
    void Sauter(double secondes) => Curseur.Value = Math.Clamp(Curseur.Value + secondes, 0, Curseur.Maximum);

    internal void Touche(KeyEventArgs e)
    {
        // Avec Alt, Windows range la touche ailleurs. Dans une case, les flèches seules et Ctrl + flèches déplacent le curseur.
        if (Keyboard.Modifiers == ModifierKeys.Alt && e.SystemKey is Key.Left or Key.Right && BarreLecture.IsVisible) { Sauter(e.SystemKey == Key.Left ? -5 : 5); e.Handled = true; return; }
        if (Keyboard.Modifiers != ModifierKeys.Control) return;
        if (e.Key == Key.M && _direct is not null) { MarquerMaintenant(this, new()); e.Handled = true; }
        else if (e.Key == Key.F) { Chercher.Focus(); Chercher.SelectAll(); e.Handled = true; }
        else if (e.Key == Key.Space && BarreLecture.IsVisible) { LireOuArreter(this, new()); e.Handled = true; }
        // Une case a sa propre annulation, lettre par lettre.
        else if (e.Key == Key.Z && Keyboard.FocusedElement is not TextBox && _gestes.Count > 0) { Annuler(); e.Handled = true; }
    }

    // ---- Recherche ----

    void ChercherChange(object s, TextChangedEventArgs e) { Cherche = Chercher.Text.Trim(); _trouve = -1; Compter(); if (Cherche.Length > 0) Suivant(); }

    List<int> Trouvailles()
    {
        var c = Recherches.Aplatir(Cherche);
        return c.Length == 0 ? [] : [.. _tours.Select((t, i) => (t, i)).Where(x => x.t.Repliques.Any(r => Recherches.Aplatir(r.Texte).Contains(c))).Select(x => x.i)];
    }

    void Compter()
    {
        var n = Cherche.Length == 0 ? 0 : Trouvailles().Count;
        Trouves.Text = Cherche.Length == 0 ? "" : n == 0 ? "introuvable" : n == 1 ? "1 passage" : $"{n} passages";
    }

    void Suivant()
    {
        var ou = Trouvailles();
        if (ou.Count == 0) return;
        _trouve = ou.FirstOrDefault(i => i > _trouve, ou[0]);
        var index = _trouve;
        // À l'ouverture de la page, le panneau n'existe pas encore.
        Dispatcher.BeginInvoke(DispatcherPriority.ContextIdle, () => { if (index < _tours.Count) Panneau(Liste)?.BringIndexIntoViewPublic(index); });
    }

    static VirtualizingStackPanel? Panneau(DependencyObject d)
    {
        for (var i = 0; i < VisualTreeHelper.GetChildrenCount(d); i++)
            if (VisualTreeHelper.GetChild(d, i) is var x && (x as VirtualizingStackPanel ?? Panneau(x)) is { } p) return p;
        return null;
    }

    void ToucheDeRecherche(object s, KeyEventArgs e)
    {
        if (e.Key == Key.Enter) { Suivant(); e.Handled = true; }
        else if (e.Key == Key.Escape) { Chercher.Clear(); e.Handled = true; }
    }

    // ---- Sorties ----

    bool Copier(Func<Reunion, string> quoi)
    {
        FinirLaSaisie();
        string t; lock (Reunion) t = quoi(Reunion);
        // Le presse-papier peut être tenu un instant par une autre application.
        try { Clipboard.SetDataObject(t, true); return true; }
        catch (System.Runtime.InteropServices.COMException x) { Emplacements.Noter(x); MessageBox.Show(_fenetre, "Le presse-papier est occupé par une autre application. Réessaie.", "Tiron"); return false; }
    }

    void CopierPourUnCompteRendu()
    {
        if (Copier(r => Exports.PourCompteRendu(r, Reglages.Actuels.Consigne))) Offrir("Copié, avec la consigne de rédiger un compte rendu. Colle-le dans l'assistant de ton choix ; s'il est en ligne, la réunion sort alors de ton PC.", "Compris");
    }

    async void Copier(object s, RoutedEventArgs e)
    {
        if (!Copier(Exports.Texte)) return;
        CopierIcone.Text = "\uE73E"; await Task.Delay(1500); CopierIcone.Text = "\uE8C8";
    }

    void Exporter(object s, RoutedEventArgs e)
    {
        FinirLaSaisie();
        var nom = string.Concat(Reunion.Titre.Select(c => Path.GetInvalidFileNameChars().Contains(c) ? '-' : c)).Trim(' ', '.');
        var d = new SaveFileDialog
        {
            Title = "Exporter la transcription", FileName = nom, AddExtension = true,
            Filter = "Document Word (*.docx)|*.docx|Texte (*.txt)|*.txt|Markdown (*.md)|*.md|Sous-titres (*.srt)|*.srt|Sous-titres pour le web (*.vtt)|*.vtt|Pour Tiron ailleurs, avec le son (*.tiron)|*.tiron"
        };
        if (d.ShowDialog(_fenetre) != true) return;
        try { lock (Reunion) Exports.Ecrire(Reunion, d.FileName); }
        catch (Exception x) when (x is IOException or UnauthorizedAccessException) { MessageBox.Show(_fenetre, $"Le fichier n'a pas pu être écrit. S'il est ouvert ailleurs, ferme-le.\n\n{x.Message}", "Tiron", MessageBoxButton.OK, MessageBoxImage.Warning); }
    }

    void Plus(object s, RoutedEventArgs e)
    {
        var menu = new ContextMenu { PlacementTarget = (UIElement)s };
        if (_gestes.TryPeek(out var g)) { Ajouter(menu, $"Annuler : {g.Geste.Nom} (Ctrl + Z)", Annuler); menu.Items.Add(new Separator()); }
        if (_tours.Count > 0) Ajouter(menu, "Copier pour un compte rendu par une IA", CopierPourUnCompteRendu);
        if (_direct is null && _tours.Count > 0 && Reglages.Actuels.ListeDesCorrections().Count > 0) Ajouter(menu, "Corriger avec mes mots", CorrigerAvecMesMots);
        if (_tours.Where(t => t.Marque).ToList() is { Count: > 0 } marques)
        {
            var moments = new MenuItem { Header = "Moments importants" }; menu.Items.Add(moments);
            foreach (var t in marques) Ajouter(moments, $"{t.Heure}  {t.Nom} : {Court(string.Join(" ", t.Repliques.Select(r => r.Texte)))}", () => AllerAu(t));
        }
        lock (Reunion)
            if (LesTempsDeParole().ToList() is { Count: > 1 } temps)
            {
                var parole = new MenuItem { Header = "Temps de parole" }; menu.Items.Add(parole);
                foreach (var t in temps) Ajouter(parole, t, () => { });
            }
        if (_direct is null && !_fenetre.Occupe)
        {
            if (Reunion.CheminAudio is not null && _tours.Count > 1 && Emplacements.Modeles.Prets)
            {
                // « Moi », seul devant mon micro, suis déjà connu.
                bool moi; int parlent; lock (Reunion) (moi, parlent) = (Parole.Rangement.ConnaitMoi(Reunion), Reunion.Repliques.Select(r => r.Locuteur).Distinct().Count());
                var combien = new MenuItem { Header = "Combien de personnes parlaient ?" }; menu.Items.Add(combien);
                for (var n = moi ? 2 : 1; n <= 10; n++)
                {
                    var nombre = n;
                    Ajouter(combien, $"{n} personne{(n > 1 ? "s" : "")}{(moi ? ", moi compris" : "")}{(n == parlent ? " (comme maintenant)" : "")}", () => RangerLesVoix(nombre));
                }
            }
            if (_fenetre.Voisines(Reunion) is { Count: > 0 } voisines)
            {
                var avec = new MenuItem { Header = "Réunir avec" }; menu.Items.Add(avec);
                foreach (var v in voisines) Ajouter(avec, $"{v.Date:HH'h'mm} · {Court(v.Titre, 50)}", () => ReunirAvec(v));
            }
        }
        Ajouter(menu, "Ouvrir le dossier", () => Process.Start(new ProcessStartInfo(Reunion.Dossier) { UseShellExecute = true })?.Dispose());
        if (_direct is null)
        {
            // Le fichier d'origine d'une transcription de fichier n'est pas à nous : seul notre enregistrement s'efface.
            if (Reunion.SonDeTiron && Reunion.CheminAudio is not null) Ajouter(menu, "Mettre l'enregistrement audio à la Corbeille", EffacerLeSon);
            Ajouter(menu, "Mettre la transcription à la Corbeille", Effacer);
        }
        menu.IsOpen = true;
    }

    // ---- Refaire ----

    /// <summary>Quand on sait combien ils étaient, les voix se rangent mieux. Se défait comme une correction.</summary>
    void RangerLesVoix(int nombre)
    {
        FinirLaSaisie();
        List<Replique> repliques; lock (Reunion) repliques = [.. Reunion.Repliques];
        var son = Reunion.CheminAudio!;
        try
        {
            var places = FenetreTravail.Faire(_fenetre, "Tiron réécoute les voix pour les ranger.", (avance, arret) =>
                Parole.Rangement.Chercher(Emplacements.Modeles, repliques, son, Reunion.SonDeTiron && Audio.Fichier.Voies(son) == 2, nombre, avance, arret));
            if (places is null) return;
            var fait = Retoucher("voix rangées à nouveau", () => Parole.Rangement.Appliquer(Reunion, places));
            int parlent; lock (Reunion) parlent = Reunion.Repliques.Select(r => r.Locuteur).Distinct().Count();
            if (!fait) Offrir("Les voix étaient déjà rangées ainsi.", "D'accord");
            else Offrir(parlent == nombre ? $"Voix rangées pour {nombre} personne{(nombre > 1 ? "s" : "")}. Ce que tu avais attribué à la main n'a pas bougé." : $"Voix rangées : {parlent} personne{(parlent > 1 ? "s" : "")} au lieu de {nombre}, d'après l'enregistrement et tes propres corrections.", "D'accord", "Annuler", Annuler);
        }
        catch (Exception x) when (x is IOException or UnauthorizedAccessException or InvalidOperationException or System.Runtime.InteropServices.COMException) { Rate(x); }
    }

    void ReunirAvec(Fiche f)
    {
        if (Reunion.Ouvrir(f.Dossier) is not { } autre) return;
        FinirLaSaisie(); EnregistrerLesNotes();
        var (a, b) = Reunion.Date <= autre.Date ? (Reunion, autre) : (autre, Reunion);
        if (!Confirmer($"Mettre « {b.Titre} » ({b.Date:HH'h'mm}) à la suite de « {a.Titre} » ({a.Date:HH'h'mm}) ?\n\nIl n'y aura plus qu'une transcription, son compris. Les deux d'origine iront à la Corbeille.")) return;
        Refaire("Tiron réunit les deux transcriptions.", (racine, avance, arret) => [Atelier.Reunir(racine, Reunion, autre, avance, arret)], [Reunion, autre], "Les deux n'en font plus qu'une. Celles d'origine sont à la Corbeille.");
    }

    void Separer(Replique r, int position)
    {
        FinirLaSaisie(); EnregistrerLesNotes();
        (Reunion Avant, Reunion Apres, double Instant)? x;
        lock (Reunion) x = Reunion.Repliques.IndexOf(r) is >= 0 and var i ? Assemblage.Separer(Reunion, i, position) : null;
        if (x is not { } deux) { Offrir("La transcription commence déjà ici.", "D'accord"); return; }
        if (!Confirmer($"Séparer à {Reunion.Heure(deux.Instant)} ?\n\nLa suite deviendra une autre transcription, avec sa part du son. Les notes, les invités et l'ordre du jour restent avec la première. L'originale ira à la Corbeille.")) return;
        Refaire("Tiron sépare les deux réunions.", (racine, avance, arret) => Atelier.Separer(racine, Reunion, deux, avance, arret), [Reunion], $"Séparée à {Reunion.Heure(deux.Instant)}. La suite est dans la liste, sous le nom « {deux.Apres.Titre} ».");
    }

    bool Confirmer(string quoi) => MessageBox.Show(_fenetre, quoi, "Tiron", MessageBoxButton.OKCancel, MessageBoxImage.Question) == MessageBoxResult.OK;

    void Refaire(string quoi, Func<string, IProgress<double>, CancellationToken, List<Reunion>> travail, Reunion[] anciennes, string apres)
    {
        Arreter(); _lecteur.Close(); _lecteurOuvert = false;
        var racine = Reglages.Actuels.Dossier;
        try { if (FenetreTravail.Faire(_fenetre, quoi, (avance, arret) => travail(racine, avance, arret)) is { } neuves) _fenetre.Remplacer(anciennes, neuves, apres); }
        catch (Exception x) when (x is IOException or UnauthorizedAccessException or InvalidOperationException or System.Runtime.InteropServices.COMException) { Rate(x); }
    }

    void Rate(Exception x) { Emplacements.Noter(x); MessageBox.Show(_fenetre, $"Impossible pour l'instant, et rien n'a changé :\n\n{x.Message}", "Tiron", MessageBoxButton.OK, MessageBoxImage.Warning); }

    void EffacerLeSon()
    {
        Arreter(); _lecteur.Close(); _lecteurOuvert = false;
        if (!Jeter(() => FileSystem.DeleteFile(Reunion.CheminAudio!, UIOption.OnlyErrorDialogs, RecycleOption.SendToRecycleBin))) return;
        Reunion.Audio = null;
        Enregistrer(); Redessiner();
    }

    void Effacer()
    {
        if (MessageBox.Show(_fenetre, $"Mettre « {Reunion.Titre} » à la Corbeille, texte et enregistrement compris ?", "Tiron", MessageBoxButton.OKCancel, MessageBoxImage.Question) != MessageBoxResult.OK) return;
        // Une note encore en attente recréerait le dossier derrière la Corbeille.
        _frappe.Stop();
        Arreter(); _lecteur.Close(); _lecteurOuvert = false;
        if (Jeter(() => FileSystem.DeleteDirectory(Reunion.Dossier, UIOption.OnlyErrorDialogs, RecycleOption.SendToRecycleBin))) _fenetre.Oublier(Reunion);
    }

    bool Jeter(Action geste)
    {
        try { geste(); return true; }
        catch (Exception x) when (x is IOException or UnauthorizedAccessException or OperationCanceledException) { Emplacements.Noter(x); MessageBox.Show(_fenetre, $"Impossible pour l'instant :\n\n{x.Message}", "Tiron"); return false; }
    }
}
