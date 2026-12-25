using System.Windows;
using System.Windows.Input;

namespace Tiron.Appli;

/// <summary>Les dernières phrases, par-dessus les autres fenêtres. Se déplace en la tirant ; sa place et la taille du texte sont retenues.</summary>
public partial class FenetreSousTitres : Window
{
    public FenetreSousTitres()
    {
        InitializeComponent();
        if (!Places.Poser(this, Reglages.Actuels.SousTitres))
        {
            var e = SystemParameters.WorkArea;
            (Left, Top) = (e.Left + (e.Width - Width) / 2, e.Bottom - Height - 40);
        }
        Changer(0);
        Texte.Text = "Les sous-titres s'écriront ici.";
    }

    public void Ecrire(string texte)
    {
        // Deux ou trois lignes suffisent : tout mettre en forme à chaque mot coûterait pour rien.
        const int Fin = 400;
        if (texte.Length > Fin) texte = texte[(texte.IndexOf(' ', texte.Length - Fin) + 1)..];
        if (texte.Length > 0) Texte.Text = texte;
    }

    void Deplacer(object s, MouseButtonEventArgs e) { if (e.ButtonState == MouseButtonState.Pressed) DragMove(); }
    void Survol(object s, MouseEventArgs e) => Tailles.Visibility = Visibility.Visible;
    void FinDuSurvol(object s, MouseEventArgs e) => Tailles.Visibility = Visibility.Hidden;
    void Agrandir(object s, RoutedEventArgs e) => Changer(3);
    void Reduire(object s, RoutedEventArgs e) => Changer(-3);

    void Changer(double de)
    {
        var t = Reglages.Actuels.TailleDesSousTitres = Math.Clamp(Reglages.Actuels.TailleDesSousTitres + de, 16, 52);
        (Texte.FontSize, Texte.LineHeight) = (t, Math.Round(t * 1.4));
    }

    protected override void OnClosing(System.ComponentModel.CancelEventArgs e)
    {
        base.OnClosing(e);
        Reglages.Actuels.SousTitres = Places.Lire(this);
        Reglages.Actuels.Enregistrer();
    }

    void Fermer(object s, RoutedEventArgs e) => Close();
}
