# Mesures

Faites le 25/12/2026 sur un PC de bureau, processeur seul (la carte graphique n'est pas utilisée), avec `outils/Banc`. Le taux d'erreur compte les mots faux, oubliés ou ajoutés, sans tenir compte de la ponctuation ni des majuscules : plus il est bas, mieux c'est.

## Choix du modèle

Sur [FLEURS](https://huggingface.co/datasets/google/fleurs) français, des phrases lues par des volontaires, bien enregistrées.

| Modèle | Phrases | Mots faux |
|---|---|---|
| **Parakeet Ultra** (retenu) | 420 | **5,3 %** |
| Parakeet TDT 0.6B v3 | 420 | 5,6 % |
| Parakeet redux | 120 | 10,4 % |
| Nemotron 3.5, fait pour le direct | 40 | 13,3 % |

Les deux premiers se valent sur des phrases lues. L'écart se fait sur une vraie conversation : v3 y glisse par moments vers l'anglais et perd des passages, Ultra reste en français. Le nombre de phrases n'étant pas le même partout, les deux dernières lignes donnent un ordre de grandeur, pas un classement fin.

Ces chiffres valent pour une voix claire. Dans une pièce qui résonne, à plusieurs qui se coupent la parole ou loin du micro, il y a davantage d'erreurs, et nous ne les avons pas chiffrées.

## Découpage de la parole

Le son est découpé aux silences avant d'être transcrit. Aux réglages habituels de Silero VAD, les voix douces perdaient leurs débuts et fins de phrases : 11,3 % de mots faux, le double du modèle seul. Avec un seuil de 0,2, un silence de 0,6 s et des marges autour de chaque passage, la chaîne entière revient à **5,5 %** sur 70 phrases enchaînées.

Cent secondes de bruit blanc, de bruit rose et de son pur ne produisent aucun texte.

## Orthographe des noms d'invités

Seul un mot déjà écrit avec une majuscule, en pleine phrase et de même prononciation qu'un nom d'invité, est remplacé. Avec 247 noms et prénoms courants déclarés d'un coup, les 332 phrases différentes de FLEURS (8 399 mots, 287 noms propres en pleine phrase) ne subissent aucun remplacement à tort.

## Vitesse

- Fichier : 16 à 25 fois plus vite que l'écoute, avec 4 fils. Un dialogue répété pendant 45 minutes a été transcrit en 2 min 47, le PC faisant autre chose en même temps.
- Direct : le texte provisoire suit la parole, le texte définitif arrive 1 à 2 secondes après la fin d'un passage, pour 17 % du processeur.
- Mémoire : 1 à 1,4 Go.

## Batterie du téléphone

La batterie d'un téléphone n'a pas été mesurée. Ce qui l'a été, le 25/12/2026, c'est le temps de processeur d'une écoute de 49 secondes avec les réglages du téléphone, mais sur le PC (`Banc economie`). Il dit combien de travail est épargné, pas combien d'heures sont gagnées : l'écran, le micro et la radio consomment aussi.

| Écoute | Cœurs | Processeur, par seconde de son |
|---|---|---|
| Jusqu'à la 2.0.1, écran allumé ou éteint | 4 | 1,68 s |
| Écran allumé | 2 | 0,70 s |
| **Écran éteint, ou batterie basse** | 2 | **0,20 s** |
| « Écrire plus tard », pendant l'écoute | - | moins de 0,01 s |

Le texte définitif est le même, au caractère près, dans les trois premiers cas. Seul le texte provisoire disparaît, et il ne sert qu'à qui regarde. Sur deux cœurs au lieu de quatre, un fichier demande 38 % de travail en moins et un tiers de temps en plus.

## Distinguer les voix

Sur 18 lecteurs de [Multilingual LibriSpeech](https://www.openslr.org/94/), mêlés en conversations de 2 à 5 personnes. Au seuil de ressemblance retenu (0,40), **97,4 %** du temps de parole est attribué à la bonne personne en direct, et **99,7 %** après la reprise faite à la fin.

Chaque lecteur a ici son micro et sa pièce, ce qui aide à le reconnaître : autour d'une même table, attends-toi à moins bien. Deux voix très proches peuvent être confondues ; un clic sur le nom permet de corriger.
