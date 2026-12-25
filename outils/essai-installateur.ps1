<#
Installe l'application, l'ouvre, vérifie qu'elle demande ses modèles, puis la désinstalle.
À lancer sur une machine jetable : il installe et désinstalle pour de vrai.
#>
param([string]$Installateur = "$PSScriptRoot\..\publication\paquets\MnemeScribe-win-Setup.exe")
$ErrorActionPreference = 'Stop'
. $PSScriptRoot\fenetre.ps1
$dossier = "$env:LOCALAPPDATA\MnemeScribe"
if (Test-Path $dossier) { throw 'Déjà installée ici : cet essai la désinstallerait.' }

$p = Start-Process $Installateur '--silent' -PassThru
if (-not $p.WaitForExit(180000) -or $p.ExitCode) { throw "Installation échouée (code $($p.ExitCode))." }
$exe = "$dossier\current\MnemeScribe.exe"
foreach ($f in $exe, "$dossier\current\LICENSE", "$dossier\current\TIERS.md", "$env:APPDATA\Microsoft\Windows\Start Menu\Programs\Mnémé Scribe.lnk") {
    if (-not (Test-Path $f)) { throw "Absent après l'installation : $f" }
}
# L'installateur peut avoir ouvert l'application de lui-même.
Get-Process MnemeScribe -ErrorAction SilentlyContinue | Where-Object Path -eq $exe | Stop-Process -Force

$env:MNEME_DONNEES = Join-Path ([IO.Path]::GetTempPath()) "mneme-essai-$PID"
$a = Start-Process $exe -PassThru
try {
    $f = Get-Fenetre $a 'Mnémé*'
    foreach ($i in 1..40) { if (Find-Element $f 'Télécharger') { break }; if ($i -eq 40) { throw "L'accueil ne propose pas les modèles." }; Start-Sleep -Milliseconds 250 }
    'Installée, ouverte, prête à télécharger ses modèles.'
}
finally { $a.CloseMainWindow() | Out-Null; if (-not $a.WaitForExit(8000)) { Stop-Process $a } }
if (Test-Path "$env:MNEME_DONNEES\erreurs.log") { throw (Get-Content "$env:MNEME_DONNEES\erreurs.log" -Raw -Encoding utf8) }

$d = Start-Process "$dossier\Update.exe" '--uninstall', '--silent' -PassThru
if (-not $d.WaitForExit(120000)) { throw 'La désinstallation ne finit pas.' }
foreach ($i in 1..40) { if (-not (Test-Path $exe)) { 'Désinstallée.'; exit 0 }; Start-Sleep -Milliseconds 500 }
throw "L'application est encore là après la désinstallation."
