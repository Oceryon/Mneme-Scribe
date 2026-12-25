using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using Tiron.Reunions;

namespace Tiron.Appli;

/// <summary>Ce qu'une personne dit d'une traite : un paragraphe à l'écran, fait d'une ou plusieurs répliques.</summary>
public sealed class Tour : INotifyPropertyChanged
{
    // Des teintes assez soutenues pour porter des initiales blanches, en clair comme en sombre.
    static readonly Brush[] Teintes = [.. new[] { "#2F6FDE", "#B4511E", "#1F8A5B", "#8B45C1", "#B8327A", "#0E8296", "#8A6D0B", "#5B63D6", "#C03A3A", "#4E7A26" }.Select(c => { var b = (Brush)new BrushConverter().ConvertFromInvariantString(c)!; b.Freeze(); return b; })];

    public IReadOnlyList<Replique> Repliques { get; private set; } = [];
    public string Nom { get; private set; } = "";
    public string Initiales { get; private set; } = "";
    public Brush Teinte { get; private set; } = Teintes[0];
    public string Heure { get; private set; } = "";
    public Replique? Lue { get; private set; }
    public bool Edite { get; private set; }
    /// <summary>Un moment important y a été marqué.</summary>
    public bool Marque { get; private set; }
    public string Texte { get; set; } = "";
    public int Locuteur => Repliques[0].Locuteur;

    public event PropertyChangedEventHandler? PropertyChanged;
    /// <summary>Le paragraphe est à redessiner.</summary>
    public event Action? Dessin;

    string _signature = "";

    public void Remplir(IReadOnlyList<Replique> repliques, Reunion r, bool marque)
    {
        var nom = r.NomDe(repliques[0].Locuteur);
        // Les répliques sont modifiables : c'est leur contenu qui dit s'il faut redessiner, pas la liste.
        var signature = $"{marque}\n{nom}\n{repliques[0].Locuteur}\n{string.Join("\n", repliques.Select(x => x.Texte))}";
        var meme = signature == _signature;
        Repliques = repliques;
        if (meme) return;
        _signature = signature;
        (Nom, Marque) = (nom, marque);
        Initiales = string.Concat(nom.Split(' ', StringSplitOptions.RemoveEmptyEntries).Take(2).Select(m => char.ToUpper(m[0])));
        Teinte = Teintes[repliques[0].Locuteur % Teintes.Length];
        Heure = Reunion.Heure(repliques[0].Debut);
        PropertyChanged?.Invoke(this, new(null));
        Dessin?.Invoke();
    }

    public void Lire(Replique? r)
    {
        if (r is not null && !Repliques.Contains(r)) r = null;
        if (ReferenceEquals(r, Lue)) return;
        Lue = r;
        Dessin?.Invoke();
    }

    public void Editer(bool oui)
    {
        if (oui) Texte = string.Join(" ", Repliques.Select(r => r.Texte));
        Edite = oui;
        PropertyChanged?.Invoke(this, new(null));
    }

    /// <summary>Réunit les répliques qui se suivent, de la même personne, sans long silence entre elles.</summary>
    public static List<List<Replique>> Decouper(IEnumerable<Replique> repliques)
    {
        var tours = new List<List<Replique>>(); var lettres = 0;
        foreach (var r in repliques)
        {
            if (tours.Count > 0 && tours[^1] is var t && t[^1].Locuteur == r.Locuteur && r.Debut - t[^1].Fin < 20 && lettres < 600) t.Add(r);
            else { tours.Add([r]); lettres = 0; }
            lettres += r.Texte.Length;
        }
        return tours;
    }
}

/// <summary>Le texte d'un tour. Un clic sur une phrase la fait entendre.</summary>
public sealed class Paragraphe : TextBlock
{
    public static readonly DependencyProperty TourProperty = DependencyProperty.Register(nameof(Tour), typeof(Tour), typeof(Paragraphe), new(null, (d, e) => ((Paragraphe)d).Brancher(e.OldValue as Tour, e.NewValue as Tour)));
    public static readonly DependencyProperty ChercheProperty = DependencyProperty.Register(nameof(Cherche), typeof(string), typeof(Paragraphe), new("", (d, _) => ((Paragraphe)d).Dessiner()));
    public static readonly RoutedEvent ClicEvent = EventManager.RegisterRoutedEvent("Clic", RoutingStrategy.Bubble, typeof(RoutedEventHandler), typeof(Paragraphe));

    public Tour? Tour { get => (Tour?)GetValue(TourProperty); set => SetValue(TourProperty, value); }
    public string Cherche { get => (string)GetValue(ChercheProperty); set => SetValue(ChercheProperty, value); }
    public static readonly RoutedEvent ClicDroitEvent = EventManager.RegisterRoutedEvent("ClicDroit", RoutingStrategy.Bubble, typeof(RoutedEventHandler), typeof(Paragraphe));
    public Replique? Cliquee { get; private set; }
    /// <summary>Où, dans le texte de la réplique cliquée.</summary>
    public int Position { get; private set; }

    public Paragraphe()
    {
        TextWrapping = TextWrapping.Wrap;
        // Un paragraphe sorti de l'écran ne doit pas rester abonné au tour, sinon il ne serait jamais libéré.
        Unloaded += (_, _) => { if (Tour is { } t) t.Dessin -= Dessiner; };
        Loaded += (_, _) => { if (Tour is { } t) { t.Dessin -= Dessiner; t.Dessin += Dessiner; Dessiner(); } };
    }

    void Brancher(Tour? avant, Tour? apres)
    {
        if (avant is not null) avant.Dessin -= Dessiner;
        if (apres is not null) apres.Dessin += Dessiner;
        Dessiner();
    }

    void Dessiner()
    {
        Inlines.Clear();
        if (Tour is not { } tour) return;
        var cherche = Recherches.Aplatir(Cherche ?? "");
        foreach (var r in tour.Repliques)
        {
            if (Inlines.Count > 0) Inlines.Add(new Run(" "));
            var phrase = new Span { Tag = r };
            if (ReferenceEquals(r, tour.Lue)) phrase.SetResourceReference(TextElement.ForegroundProperty, "AccentTextFillColorPrimaryBrush");
            var aplati = cherche.Length > 0 ? Recherches.Aplatir(r.Texte) : "";
            var i = 0;
            for (int j; cherche.Length > 0 && (j = aplati.IndexOf(cherche, i, StringComparison.Ordinal)) >= 0; i = j + cherche.Length)
            {
                phrase.Inlines.Add(new Run(r.Texte[i..j]));
                phrase.Inlines.Add(new Run(r.Texte.Substring(j, cherche.Length)) { Background = Brushes.Gold, Foreground = Brushes.Black });
            }
            phrase.Inlines.Add(new Run(r.Texte[i..]));
            Inlines.Add(phrase);
        }
    }

    protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e)
    {
        base.OnMouseLeftButtonUp(e);
        for (var x = e.OriginalSource as TextElement; x is not null; x = x.Parent as TextElement)
            if (x.Tag is Replique r) { Cliquee = r; RaiseEvent(new(ClicEvent, this)); return; }
    }

    protected override void OnMouseRightButtonUp(MouseButtonEventArgs e)
    {
        base.OnMouseRightButtonUp(e);
        if (Situer(e.GetPosition(this))) { RaiseEvent(new(ClicDroitEvent, this)); e.Handled = true; }
    }

    /// <summary>Retient la réplique et la lettre qui se trouvent à ce point ; faux si le paragraphe est vide.</summary>
    internal bool Situer(Point point)
    {
        if (GetPositionFromPoint(point, true) is not { } ou) return false;
        if (Inlines.OfType<Span>().Where(s => s.Tag is Replique && s.ContentStart.CompareTo(ou) <= 0).LastOrDefault() is not { } phrase) return false;
        Cliquee = (Replique)phrase.Tag;
        Position = new TextRange(phrase.ContentStart, ou.CompareTo(phrase.ContentEnd) > 0 ? phrase.ContentEnd : ou).Text.Length;
        return true;
    }
}
