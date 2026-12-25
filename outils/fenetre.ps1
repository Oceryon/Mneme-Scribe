# Essais de l'interface sans prendre la souris ni le clavier : cherche, clique et photographie par UI Automation.
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName UIAutomationClient, UIAutomationTypes, System.Drawing
Add-Type @'
using System; using System.Runtime.InteropServices;
public static class Photo {
  [DllImport("user32.dll")] public static extern bool PrintWindow(IntPtr f, IntPtr dc, uint o);
  [DllImport("user32.dll")] public static extern bool GetWindowRect(IntPtr f, out R r);
  [DllImport("dwmapi.dll")] public static extern int DwmGetWindowAttribute(IntPtr f, int a, out R r, int t);
  [DllImport("user32.dll")] public static extern bool SetProcessDpiAwarenessContext(IntPtr c);
  public struct R { public int G, H, D, B; }
}
'@
[Photo]::SetProcessDpiAwarenessContext([IntPtr]-4) | Out-Null

function Get-Fenetre($Processus, [string]$Titre) {
    $c = [Windows.Automation.PropertyCondition]::new([Windows.Automation.AutomationElement]::ProcessIdProperty, $Processus.Id)
    foreach ($i in 1..60) {
        foreach ($f in [Windows.Automation.AutomationElement]::RootElement.FindAll('Children', $c)) { if (-not $Titre -or $f.Current.Name -like $Titre) { return $f } }
        Start-Sleep -Milliseconds 250
    }
    throw "Fenêtre introuvable : $Titre"
}
function Find-Element($Dans, [string]$Nom) { $Dans.FindFirst('Descendants', [Windows.Automation.PropertyCondition]::new([Windows.Automation.AutomationElement]::NameProperty, $Nom)) }
function Invoke-Element($Dans, [string]$Nom) {
    $e = Find-Element $Dans $Nom; if (-not $e) { throw "Introuvable : $Nom" }
    $e.GetCurrentPattern([Windows.Automation.InvokePattern]::Pattern).Invoke()
}
function Select-Element($Element) { $Element.GetCurrentPattern([Windows.Automation.SelectionItemPattern]::Pattern).Select() }
function Set-Texte($Dans, [string]$Nom, [string]$Texte) { (Find-Element $Dans $Nom).GetCurrentPattern([Windows.Automation.ValuePattern]::Pattern).SetValue($Texte) }
function Save-Photo($Fenetre, [string]$Chemin) {
    $h = [IntPtr]$Fenetre.Current.NativeWindowHandle
    $r = [Photo+R]::new(); $v = [Photo+R]::new()
    [Photo]::GetWindowRect($h, [ref]$r) | Out-Null
    [Photo]::DwmGetWindowAttribute($h, 9, [ref]$v, 16) | Out-Null
    $im = [Drawing.Bitmap]::new($r.D - $r.G, $r.B - $r.H); $g = [Drawing.Graphics]::FromImage($im); $dc = $g.GetHdc()
    [Photo]::PrintWindow($h, $dc, 2) | Out-Null
    $g.ReleaseHdc($dc); $g.Dispose()
    # Sans l'ombre invisible que Windows compte dans la fenêtre.
    $net = $im.Clone([Drawing.Rectangle]::new($v.G - $r.G, $v.H - $r.H, $v.D - $v.G, $v.B - $v.H), $im.PixelFormat); $im.Dispose()
    $net.Save($Chemin, [Drawing.Imaging.ImageFormat]::Png); $net.Dispose()
}
