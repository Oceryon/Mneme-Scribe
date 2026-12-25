using System.Windows;
using System.Windows.Controls;
using Microsoft.Win32;

namespace Mneme.Appli;

public partial class FenetreReglages : Window
{
    public FenetreReglages()
    {
        InitializeComponent();
        var r = Reglages.Actuels;
        (MonNom.Text, Corrections.Text, Dossier.Text) = (r.MonNom, r.Corrections, r.Dossier);
        (Echo.IsChecked, Versions.IsChecked, Taille.Value) = (r.AnnulerLEcho, r.ChercherLesVersions, r.TailleDuTexte);
        Theme.SelectedItem = Theme.Items.Cast<ComboBoxItem>().FirstOrDefault(i => (string)i.Tag == r.Theme) ?? Theme.Items[0];
        Version.Text = $"Mnémé Scribe {typeof(App).Assembly.GetName().Version!.ToString(3)}";
    }

    void ChangerLeDossier(object s, RoutedEventArgs e)
    {
        var d = new OpenFolderDialog { Title = "Où ranger les transcriptions ?", InitialDirectory = Dossier.Text };
        if (d.ShowDialog(this) == true) Dossier.Text = d.FolderName;
    }

    void Valider(object s, RoutedEventArgs e)
    {
        var r = Reglages.Actuels;
        r.MonNom = MonNom.Text.Trim() is { Length: > 0 } n ? n : "Moi";
        r.Corrections = Corrections.Text.ReplaceLineEndings("\n").Trim();
        (r.AnnulerLEcho, r.ChercherLesVersions, r.TailleDuTexte) = (Echo.IsChecked == true, Versions.IsChecked == true, Taille.Value);
        r.Theme = (string)((ComboBoxItem)Theme.SelectedItem).Tag;
        r.DossierDesReunions = Dossier.Text == Emplacements.Reunions ? null : Dossier.Text;
        r.Enregistrer();
        Application.Current.ThemeMode = r.Theme switch { "clair" => ThemeMode.Light, "sombre" => ThemeMode.Dark, _ => ThemeMode.System };
        DialogResult = true;
    }
}
