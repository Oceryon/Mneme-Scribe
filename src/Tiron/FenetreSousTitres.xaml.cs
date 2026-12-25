using System.Windows;
using System.Windows.Input;

namespace Tiron.Appli;

/// <summary>Les dernières phrases, par-dessus les autres fenêtres. Se déplace en la tirant.</summary>
public partial class FenetreSousTitres : Window
{
    public FenetreSousTitres()
    {
        InitializeComponent();
        var e = SystemParameters.WorkArea;
        (Left, Top) = (e.Left + (e.Width - Width) / 2, e.Bottom - Height - 40);
        Texte.Text = "Les sous-titres s'écriront ici.";
    }

    public void Ecrire(string texte)
    {
        // Deux ou trois lignes suffisent : tout mettre en forme à chaque mot coûterait pour rien.
        const int Fin = 260;
        if (texte.Length > Fin) texte = texte[(texte.IndexOf(' ', texte.Length - Fin) + 1)..];
        if (texte.Length > 0) Texte.Text = texte;
    }

    void Deplacer(object s, MouseButtonEventArgs e) { if (e.ButtonState == MouseButtonState.Pressed) DragMove(); }
    void Fermer(object s, RoutedEventArgs e) => Close();
}
