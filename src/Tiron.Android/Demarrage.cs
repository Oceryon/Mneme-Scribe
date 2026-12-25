using System.Globalization;
using AndroidX.Core.View;
using Microsoft.AspNetCore.Components.WebView.Maui;
using Microsoft.Maui.Platform;
using Tiron.Audio;
using Tiron.Ecrans;

namespace Tiron.Mobile;

public static class Demarrage
{
    public static MauiApp Creer()
    {
        CultureInfo.DefaultThreadCurrentCulture = CultureInfo.DefaultThreadCurrentUICulture =
            CultureInfo.CurrentCulture = CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo("fr-FR");
        Fichier.Decodeur = new Decodeur();
        var b = MauiApp.CreateBuilder();
        b.UseMauiApp<Appli>();
        b.Services.AddMauiBlazorWebView();
        b.Services.AjouterTiron().AddSingleton<IAppareil, Telephone>();
        return b.Build();
    }

    public static T Service<T>() where T : notnull => IPlatformApplication.Current!.Services.GetRequiredService<T>();
}

public sealed class Appli : Application
{
    PagePrincipale? _page;

    // Android a recréé l'écran : MAUI ne ferme pas l'ancienne page web, qui continuerait à se redessiner pour personne.
    protected override Window CreateWindow(IActivationState? activationState)
    {
        _page?.Fermer();
        return new(_page = new()) { Title = "Tiron" };
    }
}

/// <summary>Une seule page, qui montre les écrans de Tiron.Ecrans.</summary>
public sealed class PagePrincipale : ContentPage
{
    // Les --fond et --nuit de tiron.css. La page web s'arrête aux barres d'Android : le haut de cette page prolonge le fond, le bas prolonge le quai.
    static readonly Color Clair = Color.FromArgb("#f5f5fa"), Sombre = Color.FromArgb("#131127"), NuitClaire = Color.FromArgb("#241f5c"), NuitSombre = Color.FromArgb("#2b2668");
    readonly BlazorWebView _vue;

    public PagePrincipale()
    {
        SafeAreaEdges = SafeAreaEdges.All;
        _vue = new BlazorWebView { HostPage = "wwwroot/index.html" };
        _vue.SetAppThemeColor(BackgroundColorProperty, Clair, Sombre);
        _vue.RootComponents.Add(new RootComponent { Selector = "#app", ComponentType = typeof(Racine) });
        Content = _vue;
        Accorder();
        Application.Current!.RequestedThemeChanged += (_, _) => Accorder();
        Loaded += (_, _) => Accorder();
    }

    public void Fermer() => _vue.Handler?.DisconnectHandler();

    /// <summary>Laisse la place du clavier en bas de la page.</summary>
    public static void Degager(double hauteur)
    {
        if (Application.Current?.Windows.FirstOrDefault()?.Page is PagePrincipale page) page._vue.Margin = new Thickness(0, 0, 0, hauteur);
    }

    /// <summary>
    /// D'ordinaire, retour remonte l'historique de la page, ce qui ferme la feuille. Mais Android ne remonte pas vers une page
    /// que personne n'a touchée : une feuille ouverte sans geste laisserait retour quitter l'appli.
    /// </summary>
    protected override bool OnBackButtonPressed()
    {
        var feuilles = Demarrage.Service<Feuilles>();
        if (!feuilles.Ouverte || _vue.Handler?.PlatformView is global::Android.Webkit.WebView page && page.CanGoBack()) return base.OnBackButtonPressed();
        _ = feuilles.FermerLaDerniere();
        return true;
    }

    void Accorder()
    {
        var clair = Application.Current!.RequestedTheme != AppTheme.Dark;
        var (fond, nuit) = clair ? (Clair, NuitClaire) : (Sombre, NuitSombre);
        Background = new LinearGradientBrush([new(fond, 0), new(fond, 0.5f), new(nuit, 0.5f), new(nuit, 1)], new Point(0, 0), new Point(0, 1));
        if (Platform.CurrentActivity?.Window is not { } fenetre) return;
        // Depuis Android 15, les barres sont transparentes et laissent voir la page ; avant, elles ont leur propre couleur.
        if (!OperatingSystem.IsAndroidVersionAtLeast(35))
        {
            fenetre.SetStatusBarColor(fond.ToPlatform());
            fenetre.SetNavigationBarColor(nuit.ToPlatform());
        }
        if (WindowCompat.GetInsetsController(fenetre, fenetre.DecorView) is not { } barres) return;
        barres.AppearanceLightStatusBars = clair;
        barres.AppearanceLightNavigationBars = false;
    }
}
