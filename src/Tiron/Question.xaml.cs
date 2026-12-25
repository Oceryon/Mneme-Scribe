using System.Windows;

namespace Tiron.Appli;

/// <summary>Une question, une ligne de réponse.</summary>
public partial class Question : Window
{
    Question(string enonce, string valeur)
    {
        InitializeComponent();
        Enonce.Text = enonce; Reponse.Text = valeur;
        Loaded += (_, _) => { Reponse.Focus(); Reponse.SelectAll(); };
    }

    void Valider(object s, RoutedEventArgs e) => DialogResult = true;

    public static string? Poser(Window parent, string enonce, string valeur)
    {
        var q = new Question(enonce, valeur) { Owner = parent };
        return q.ShowDialog() == true ? q.Reponse.Text.Trim() : null;
    }
}
