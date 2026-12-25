<#
Installe l'application, l'ouvre, vérifie qu'elle demande ses modèles et reprend les affaires de Mnémé Scribe, son ancien nom, puis la désinstalle.
À lancer sur une machine jetable : il installe et désinstalle pour de vrai.
#>
param([string]$Installateur = "$PSScriptRoot\..\publication\paquets\Tiron-win-Setup.exe")
$ErrorActionPreference = 'Stop'
. $PSScriptRoot\fenetre.ps1
$dossier = "$env:LOCALAPPDATA\Tiron"
if (Test-Path $dossier) { throw 'Déjà installée ici : cet essai la désinstallerait.' }

$p = Start-Process $Installateur '--silent' -PassThru
if (-not $p.WaitForExit(180000) -or $p.ExitCode) { throw "Installation échouée (code $($p.ExitCode))." }
$exe = "$dossier\current\Tiron.exe"
foreach ($f in $exe, "$dossier\current\LICENSE", "$dossier\current\TIERS.md", "$env:APPDATA\Microsoft\Windows\Start Menu\Programs\Tiron.lnk") {
    if (-not (Test-Path $f)) { throw "Absent après l'installation : $f" }
}
# L'installateur peut avoir ouvert l'application de lui-même.
Get-Process Tiron -ErrorAction SilentlyContinue | Where-Object Path -eq $exe | Stop-Process -Force

# Ce qu'une version d'avant le changement de nom aurait laissé.
$donnees = "$env:LOCALAPPDATA\Oceryon\Tiron"; $documents = [Environment]::GetFolderPath('MyDocuments')
if (Test-Path $donnees) { throw 'Des réglages existent déjà ici.' }
New-Item -ItemType Directory "$env:LOCALAPPDATA\Mneme", "$documents\Mnémé Scribe\ancienne" | Out-Null
'{ "MonNom": "Essai du nom", "ChercherLesVersions": false, "LireOutlook": false }' | Set-Content "$env:LOCALAPPDATA\Mneme\reglages.json" -Encoding utf8
'{ "Version": 1, "Titre": "Ancienne réunion", "Date": "2026-01-05T10:00:00", "Repliques": [], "Locuteurs": [] }' | Set-Content "$documents\Mnémé Scribe\ancienne\transcription.json" -Encoding utf8
$a = Start-Process $exe -PassThru
try {
    $f = Get-Fenetre $a 'Tiron*'
    foreach ($i in 1..40) { if ((Find-Element $f 'Télécharger') -and (Find-Element $f 'Ancienne réunion')) { break }; if ($i -eq 40) { throw "L'accueil ne propose pas les modèles, ou la réunion de l'ancien nom n'est pas dans la liste." }; Start-Sleep -Milliseconds 250 }
    'Installée, ouverte, prête à télécharger ses modèles ; ancienne réunion reprise.'
}
finally { $a.CloseMainWindow() | Out-Null; if (-not $a.WaitForExit(8000)) { Stop-Process $a } }
if (Test-Path "$donnees\erreurs.log") { throw (Get-Content "$donnees\erreurs.log" -Raw -Encoding utf8) }

$d = Start-Process "$dossier\Update.exe" '--uninstall', '--silent' -PassThru
if (-not $d.WaitForExit(120000)) { throw 'La désinstallation ne finit pas.' }
foreach ($i in 1..40) { if (-not (Test-Path $exe)) { break }; Start-Sleep -Milliseconds 500 }
if (Test-Path $exe) { throw "L'application est encore là après la désinstallation." }
Start-Sleep 2
if ((Get-Content "$donnees\reglages.json" -Raw -Encoding utf8) -notmatch 'Essai du nom') { throw 'Les réglages ont disparu avec la désinstallation.' }
if (-not (Test-Path "$documents\Tiron\ancienne\transcription.json")) { throw 'Les transcriptions ont disparu avec la désinstallation.' }
'Désinstallée ; réglages et transcriptions gardés.'
