using Android.App;
using Android.Runtime;

namespace Tiron.Mobile;

[Application]
public class MainApplication(IntPtr handle, JniHandleOwnership ownership) : MauiApplication(handle, ownership)
{
    protected override MauiApp CreateMauiApp() => Demarrage.Creer();
}
