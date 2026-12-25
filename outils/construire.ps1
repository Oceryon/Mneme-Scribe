<#
Construit l'installateur dans publication/ : application autonome (.NET compris), paquet de mise à jour et version portable.
Les fichiers de la version précédente, s'ils sont déjà dans publication/, servent à calculer une mise à jour légère.
#>
$ErrorActionPreference = 'Stop'
$racine = Split-Path $PSScriptRoot
Push-Location $racine
try {
    $version = ([xml](Get-Content Directory.Build.props -Raw -Encoding utf8)).Project.PropertyGroup.Version
    $appli = 'publication\application'
    if (Test-Path $appli) { Remove-Item $appli -Recurse -Force }
    dotnet publish src\Mneme\Mneme.csproj -c Release --self-contained -p:PublishReadyToRun=true -p:DebugType=none -o $appli --nologo -v q
    if ($LASTEXITCODE) { throw 'La compilation a échoué.' }
    Copy-Item LICENSE, TIERS.md $appli

    # Les nouveautés de cette version, prises dans CHANGELOG.md : elles deviennent le texte de la version sur GitHub.
    $journal = (Get-Content CHANGELOG.md -Raw -Encoding utf8) -replace "`r", ''
    if ($journal -notmatch "(?ms)^## $([regex]::Escape($version))\b[^\n]*\n(.*?)(?=^## |\z)") { throw "CHANGELOG.md ne parle pas de la version $version." }
    Set-Content publication\nouveautes.md $Matches[1].Trim() -Encoding utf8NoBOM

    dotnet tool restore | Out-Null
    dotnet vpk pack --packId MnemeScribe --runtime win-x64 --packVersion $version --packDir $appli --mainExe MnemeScribe.exe `
        --packTitle 'Mnémé Scribe' --packAuthors Oceryon --icon src\Mneme\Ressources\mneme.ico `
        --releaseNotes publication\nouveautes.md --outputDir publication\paquets
    if ($LASTEXITCODE) { throw "L'empaquetage a échoué." }
    Get-ChildItem publication\paquets | Format-Table Name, @{ n = 'Mo'; e = { [math]::Round($_.Length / 1MB, 1) } }
}
finally { Pop-Location }
