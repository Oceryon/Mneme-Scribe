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
        (LireOutlook.IsChecked, Adresses.Text) = (r.LireOutlook, string.Join("\r\n", r.Agendas));
        LireOutlook.IsEnabled = Mneme.Agenda.Outlook.Installe;
        OutlookTexte.Text = LireOutlook.IsEnabled ? "Sur ce PC, sans connexion. Le nouvel Outlook ne le permet pas : donne plutôt son adresse ci-dessous."
            : "Outlook classique n'est pas installé ici. Pour le nouvel Outlook, donne son adresse ci-dessous.";
        Theme.SelectedItem = Theme.Items.Cast<ComboBoxItem>().FirstOrDefault(i => (string)i.Tag == r.Theme) ?? Theme.Items[0];
        Version.Text = $"Mnémé Scribe {typeof(App).Assembly.GetName().Version!.ToString(3)}";
    }

    List<string> LesAdresses() => [.. Adresses.Text.Split('\n').Select(a => a.Trim()).Where(a => a.Length > 0).Distinct()];

    async void Verifier(object s, RoutedEventArgs e)
    {
        BoutonVerifier.IsEnabled = false; Verdict.Text = "Lecture…";
        var l = await Agendas.LireAsync(DateTime.Today, LireOutlook.IsChecked == true, LesAdresses(), MonNom.Text.Trim());
        var trouve = l.Reunions.Count switch { 0 => "Aucune réunion aujourd'hui.", 1 => "1 réunion aujourd'hui.", var n => $"{n} réunions aujourd'hui." };
        Verdict.Text = string.Join(" ", l.Soucis.Append(trouve));
        BoutonVerifier.IsEnabled = true;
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
        (r.LireOutlook, r.Agendas) = (LireOutlook.IsChecked == true, LesAdresses());
        Agendas.Oublier();
        r.Enregistrer();
        Application.Current.ThemeMode = r.Theme switch { "clair" => ThemeMode.Light, "sombre" => ThemeMode.Dark, _ => ThemeMode.System };
        DialogResult = true;
    }
}
