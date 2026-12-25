using System.Windows;
using System.Windows.Controls;
using Microsoft.Win32;
using Tiron.Reunions;

namespace Tiron.Appli;

public partial class FenetreReglages : Window
{
    public FenetreReglages()
    {
        InitializeComponent();
        var r = Reglages.Actuels;
        (MonNom.Text, Corrections.Text, Dossier.Text) = (r.MonNom, r.Corrections, r.Dossier);
        (Echo.IsChecked, Versions.IsChecked, Taille.Value) = (r.AnnulerLEcho, r.ChercherLesVersions, r.TailleDuTexte);
        (LireOutlook.IsChecked, Adresses.Text) = (r.LireOutlook, string.Join("\r\n", r.Agendas));
        LireOutlook.IsEnabled = Tiron.Agenda.Outlook.Installe;
        OutlookTexte.Text = LireOutlook.IsEnabled ? "Sur ce PC, sans connexion. Le nouvel Outlook ne le permet pas : donne plutôt son adresse ci-dessous."
            : "Outlook classique n'est pas installé ici. Pour le nouvel Outlook, donne son adresse ci-dessous.";
        (Proposer.IsChecked, AvecWindows.IsChecked) = (r.Proposer, Veille.AvecWindows);
        (SurAppel.IsChecked, AvecLAppel.IsChecked, Consigne.Text) = (r.ProposerSurAppel, r.TerminerAvecLAppel, (r.Consigne ?? Exports.Consigne).Trim().ReplaceLineEndings("\r\n"));
        if (r.AppelsEcartes.Count > 0) (Redemander.Content, Redemander.Visibility) = ($"Me redemander pour {string.Join(", ", r.AppelsEcartes)}", Visibility.Visible);
        Jours.SelectedItem = Jours.Items.Cast<ComboBoxItem>().FirstOrDefault(i => (string)i.Tag == $"{r.JoursDuSon}") ?? Jours.Items[0];
        Fin.SelectedItem = Fin.Items.Cast<ComboBoxItem>().FirstOrDefault(i => (string)i.Tag == $"{r.MinutesAvantLaFin}") ?? Fin.Items[0];
        Theme.SelectedItem = Theme.Items.Cast<ComboBoxItem>().FirstOrDefault(i => (string)i.Tag == r.Theme) ?? Theme.Items[0];
        Version.Text = $"Tiron {typeof(App).Assembly.GetName().Version!.ToString(3)}";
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

    async void CopierLeDiagnostic(object s, RoutedEventArgs e)
    {
        var t = await Task.Run(Diagnostic.Faire);
        try { Clipboard.SetDataObject(t, true); BoutonDiagnostic.Content = "Copié. Relis-le avant de l'envoyer."; }
        catch (System.Runtime.InteropServices.COMException x) { Emplacements.Noter(x); BoutonDiagnostic.Content = "Presse-papier occupé, réessaie"; }
    }

    void ConsigneDOrigine(object s, RoutedEventArgs e) => Consigne.Text = Exports.Consigne.Trim().ReplaceLineEndings("\r\n");

    void ChangerLeDossier(object s, RoutedEventArgs e)
    {
        var d = new OpenFolderDialog { Title = "Où ranger les transcriptions ?", InitialDirectory = Dossier.Text };
        if (d.ShowDialog(this) == true) Dossier.Text = d.FolderName;
    }

    void Valider(object s, RoutedEventArgs e)
    {
        var r = Reglages.Actuels;
        var jours = int.Parse((string)((ComboBoxItem)Jours.SelectedItem).Tag);
        if (jours != r.JoursDuSon && Menage.Compter(Dossier.Text, jours) is > 0 and var vieux
            && MessageBox.Show(this, $"{(vieux == 1 ? "Un enregistrement a" : $"{vieux} enregistrements ont")} déjà dépassé ce délai. Le son ira tout de suite à la Corbeille, le texte restera. Continuer ?", Title, MessageBoxButton.OKCancel, MessageBoxImage.Question) != MessageBoxResult.OK) return;
        (r.JoursDuSon, r.Proposer) = (jours, Proposer.IsChecked == true);
        r.MinutesAvantLaFin = int.Parse((string)((ComboBoxItem)Fin.SelectedItem).Tag);
        (r.ProposerSurAppel, r.TerminerAvecLAppel) = (SurAppel.IsChecked == true, AvecLAppel.IsChecked == true);
        if (Redemander.IsChecked == true) r.AppelsEcartes.Clear();
        // Celle d'origine n'est pas recopiée : elle suivra les versions de Tiron.
        var consigne = Consigne.Text.ReplaceLineEndings("\n").Trim();
        r.Consigne = consigne.Length == 0 || consigne == Exports.Consigne.ReplaceLineEndings("\n").Trim() ? null : consigne;
        var avecWindows = r.Proposer && AvecWindows.IsChecked == true;
        if (avecWindows != Veille.AvecWindows)
            try { Veille.AvecWindows = avecWindows; }
            catch (Exception x) when (x is UnauthorizedAccessException or System.IO.IOException or System.Security.SecurityException) { Emplacements.Noter(x); MessageBox.Show(this, "Windows refuse que Tiron s'ouvre avec lui.", Title); }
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
