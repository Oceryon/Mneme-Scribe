using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;

namespace Tiron.Appli;

/// <summary>« Moment marqué », deux secondes en haut de l'écran. Sans un son : il serait enregistré avec la réunion.</summary>
sealed class FenetreMarque : Window
{
    public FenetreMarque(string heure)
    {
        (Title, WindowStyle, AllowsTransparency, Background) = ("Moment marqué", WindowStyle.None, true, Brushes.Transparent);
        (Topmost, ShowInTaskbar, ShowActivated, IsHitTestVisible) = (true, false, false, false);
        (SizeToContent, ResizeMode) = (SizeToContent.WidthAndHeight, ResizeMode.NoResize);
        var texte = new TextBlock { Foreground = Brushes.White, FontSize = 15, Text = $"★  Moment marqué à {heure}" };
        Content = new Border { Background = new SolidColorBrush(Color.FromArgb(0xE6, 0x10, 0x14, 0x18)), CornerRadius = new(8), Padding = new(18, 10, 18, 11), Child = texte };
        SizeChanged += (_, _) => { var z = SystemParameters.WorkArea; (Left, Top) = (z.Left + (z.Width - ActualWidth) / 2, z.Top + 24); };
        var fin = new DispatcherTimer { Interval = TimeSpan.FromSeconds(2) };
        fin.Tick += (_, _) => { fin.Stop(); Close(); };
        Loaded += (_, _) => fin.Start();
    }
}
