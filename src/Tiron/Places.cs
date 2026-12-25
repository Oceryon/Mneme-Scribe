using System.Windows;

namespace Tiron.Appli;

/// <summary>Retient la place et la taille d'une fenêtre d'une fois sur l'autre.</summary>
static class Places
{
    public static double[] Lire(Window f)
    {
        var r = f.RestoreBounds is { IsEmpty: false } b ? b : new(f.Left, f.Top, f.ActualWidth, f.ActualHeight);
        return [Math.Round(r.X), Math.Round(r.Y), Math.Round(r.Width), Math.Round(r.Height), f.WindowState == WindowState.Maximized ? 1 : 0];
    }

    /// <summary>Remet la fenêtre à sa place ; faux si elle n'en avait pas, ou si l'écran où elle était n'est plus là.</summary>
    public static bool Poser(Window f, double[]? place)
    {
        var ecrans = new Rect(SystemParameters.VirtualScreenLeft, SystemParameters.VirtualScreenTop, SystemParameters.VirtualScreenWidth, SystemParameters.VirtualScreenHeight);
        if (place is null || !Tient(place, ecrans)) return false;
        f.WindowStartupLocation = WindowStartupLocation.Manual;
        (f.Left, f.Top, f.Width, f.Height) = (place[0], place[1], Math.Max(place[2], f.MinWidth), Math.Max(place[3], f.MinHeight));
        if (place[4] == 1) f.WindowState = WindowState.Maximized;
        return true;
    }

    /// <summary>Le milieu de la barre de titre est sur un écran : on pourra toujours attraper la fenêtre.</summary>
    internal static bool Tient(double[] place, Rect ecrans) =>
        place.Length == 5 && place.All(double.IsFinite) && place[2] > 0 && place[3] > 0 && ecrans.Contains(new Point(place[0] + place[2] / 2, place[1] + 12));
}
