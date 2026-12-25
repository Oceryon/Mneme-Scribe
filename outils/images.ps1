<#
Refait les images de la page GitHub, sur des réunions inventées (docs/demonstration).
La vue en direct est faite à part : elle demande une sortie audio et une voix (outils/README.md).
#>
param([Parameter(Mandatory)][string]$Modeles, [string]$Sortie = "$PSScriptRoot\..\docs\images")
. $PSScriptRoot\fenetre.ps1
$donnees = Join-Path ([IO.Path]::GetTempPath()) "mneme-images"
if (Test-Path $donnees) { [IO.Directory]::Delete("$donnees\modeles"); Remove-Item $donnees -Recurse -Force }
New-Item -ItemType Directory $donnees | Out-Null
Copy-Item "$PSScriptRoot\..\docs\demonstration" "$donnees\reunions" -Recurse
New-Item -ItemType Junction "$donnees\modeles" -Target $Modeles | Out-Null
$env:MNEME_DONNEES = $donnees
$exe = (Get-ChildItem "$PSScriptRoot\..\src\Mneme\bin" -Recurse -Filter MnemeScribe.exe | Sort-Object LastWriteTime)[-1].FullName
foreach ($theme in 'clair', 'sombre') {
    @{ Theme = $theme; ChercherLesVersions = $false; LireOutlook = $false } | ConvertTo-Json | Set-Content "$donnees\reglages.json" -Encoding utf8
    $p = Start-Process $exe -PassThru
    try {
        $f = Get-Fenetre $p 'Mnémé*'; Start-Sleep 2
        Save-Photo $f "$Sortie\accueil-$theme.png"
        $liste = Find-Element $f 'Transcriptions'
        Select-Element $liste.FindFirst('Children', [Windows.Automation.Condition]::TrueCondition); Start-Sleep 1
        Save-Photo $f "$Sortie\relire-$theme.png"
    }
    finally { $p.CloseMainWindow() | Out-Null; if (-not $p.WaitForExit(8000)) { Stop-Process $p } }
}
