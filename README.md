<p align="center"><img src="docs/images/icone.png" width="96" alt=""></p>

# Tiron

Transcrit en français, en direct, ce qui se dit dans ton micro et sur ton PC. Comme la transcription de Teams, mais avec n'importe quel logiciel de réunion, et sans que rien ne quitte ton ordinateur.

Tiron était le secrétaire de Cicéron. On lui attribue les notes tironiennes, une écriture assez rapide pour suivre la parole.

**[Télécharger pour Windows](https://github.com/Oceryon/Tiron/releases/latest/download/Tiron-win-Setup.exe)** · [Nouveautés](CHANGELOG.md) · [Vie privée](SECURITY.md)

<picture>
  <source media="(prefers-color-scheme: dark)" srcset="docs/images/relire-sombre.png">
  <img src="docs/images/relire-clair.png" alt="Une réunion transcrite : chaque personne a sa couleur, son nom et l'heure de ses phrases">
</picture>

## Ce que fait Tiron

- **Réunion en ligne** : Teams, Zoom, Discord, Jitsi… Ton micro et le son du PC sont écoutés séparément, donc tes phrases portent toujours ton nom.
- **Discussion dans la pièce** : le micro seul, avec les voix distinguées.
- **Ce que joue le PC** : une vidéo, un webinaire, la radio.
- **Fichiers audio ou vidéo** : un ou plusieurs à la suite ; une heure de son prend quelques minutes.

Si ton agenda est lisible, la réunion en cours est reconnue : la transcription en reprend le titre, les invités et l'ordre du jour, et tu nommes les voix d'un clic parmi les invités. Outlook classique est lu sur place quand il est ouvert. Le nouvel Outlook, Google, iCloud ou Infomaniak le sont par leur adresse de partage `.ics`, à donner dans les réglages. Si tu l'actives, Tiron reste près de l'horloge et te propose de transcrire les réunions qui commencent, qu'elles soient dans l'agenda ou qu'un appel s'ouvre dans Teams, Zoom ou Discord. Quand l'appel finit, il propose de terminer.

Pendant l'écoute, le texte s'affiche au fil de la parole, et une fenêtre de sous-titres peut rester devant les autres. Ctrl + Alt + M marque un moment important sans quitter ta réunion, et un volet reçoit tes notes. Un bouton coupe ton micro dans Tiron, sans arrêter d'écrire ce que disent les autres. Ensuite, tu corriges, tu nommes les personnes, tu coupes un passage là où la voix change (clic droit dans le texte), tu réécoutes un passage d'un clic, tu réunis deux transcriptions quand l'appel a coupé ou tu en sépares une en deux, tu cherches dans toutes tes transcriptions, et tu exportes vers Word, texte, Markdown ou sous-titres (SRT, VTT). « Copier pour un compte rendu » ajoute au texte une consigne, que tu peux réécrire, à coller dans l'assistant d'IA de ton choix. Chaque correction s'annule avec Ctrl + Z.

![Transcription en cours : le texte, un moment marqué, les notes et la phrase provisoire en bas](docs/images/direct-sombre.png)

## Installer

Il faut Windows 10 (version 2004) ou 11 en 64 bits, environ 1,5 Go de place et 8 Go de mémoire. Aucune carte graphique particulière.

1. Lance `Tiron-win-Setup.exe`. L'application n'est pas signée : si Windows affiche « Windows a protégé votre ordinateur », clique sur « Informations complémentaires » puis « Exécuter quand même ».
2. Au premier lancement, il télécharge ses modèles de parole (700 Mo). Ensuite, il marche sans connexion.

Les versions suivantes se proposent d'elles-mêmes dans l'application.

## Ce qu'il faut savoir

- **Il se trompe parfois.** Environ un mot sur vingt sur une voix claire, davantage dans le bruit ou quand on se coupe la parole. Corrige un nom propre ou un sigle une fois, et il propose de le retenir. [Le détail des mesures](docs/mesures.md).
- **Deux voix très proches peuvent être confondues.** Un clic sur le nom corrige. Si tu dis combien de personnes parlaient, Tiron range les voix à nouveau.
- **Les invités ne sont pas les présents.** L'agenda dit qui était convié, pas qui est venu ni qui parle : c'est toi qui nommes les voix.
- **Il ne traduit pas** et n'est réglé que pour le français.
- **Couper ton micro dans Teams ne le coupe pas ici.** Tiron écoute le micro du PC, pas la réunion : pour un aparté, coupe-le aussi dans Tiron.
- **Avant une réunion importante, essaie le son** depuis l'accueil : tu vois tout de suite si ta voix et celle des autres arrivent.
- **Préviens les autres** avant d'enregistrer : le faire à leur insu est un délit.

## Construire soi-même

Avec le [SDK .NET 10](https://dotnet.microsoft.com/download) et PowerShell 7 :

```powershell
dotnet build -c Release
dotnet run --project src/Tiron -c Release
```

Le moteur est dans `src/Tiron.Coeur`, l'interface dans `src/Tiron`, les essais dans `tests`, le reste dans [`outils`](outils/README.md).

## Licence

[GPL 3.0 ou ultérieure](LICENSE). La reconnaissance vocale repose sur Parakeet Ultra (Moondream, d'après NVIDIA) et sherpa-onnx : [tous les crédits](TIERS.md).
