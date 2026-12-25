# Outils

- `construire.ps1` : construit l'installateur dans `publication/`.
- `essai-installateur.ps1` : installe, ouvre et désinstalle pour de vrai ; à réserver à une machine jetable, GitHub le fait avant chaque publication.
- `images.ps1 -Modeles <dossier>` : refait les images de la page d'accueil, sur les réunions inventées de `docs/demonstration`.
- `fenetre.ps1` : fonctions pour piloter et photographier l'application sans prendre la souris ni le clavier.
- `icone.py` : dessine l'icône (Python et Pillow).
- `Telephone/` : les écrans du téléphone dans un navigateur, avec le vrai modèle et un fichier à la place du micro (demande ffmpeg).
- `parler-au-simulateur.py` : fait entendre une phrase au micro de ce téléphone simulé.
- `essai-android.py` : se sert de l'appli Android comme quelqu'un, sur un téléphone simulé ; GitHub le fait avant chaque publication.
- `Banc/` : mesures et essais en ligne de commande.

```powershell
dotnet run --project outils/Banc -c Release -- modeles C:\Modeles
dotnet run --project outils/Banc -c Release -- fichier C:\Modeles entretien.m4a
dotnet run --project outils/Banc -c Release -- direct C:\Modeles dialogue.wav "nom de la sortie"
dotnet run --project outils/Telephone -c Release -- C:\Essai dialogue.wav
```

`direct` joue le fichier sur une sortie audio qui n'est pas celle de Windows, muette pendant l'essai, et chronomètre la transcription. L'image de la vue en direct a été faite de la même façon, avec un dialogue lu par les voix de synthèse de Windows.

## Publier une version

1. Changer `Version` dans `Directory.Build.props` et décrire la version en tête de `CHANGELOG.md`.
2. Pousser sur `main`, attendre que les essais passent.
3. Poser l'étiquette `v` suivie du numéro et la pousser : GitHub construit l'installateur et l'appli Android, les essaie, puis publie la version. Les applications déjà installées la proposent d'elles-mêmes.
