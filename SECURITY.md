# Vie privée et sécurité

## Ce qui sort de l'appareil

Ni le son, ni le texte, ni les noms. L'application ne se connecte d'elle-même qu'à GitHub, pour deux choses :

- au premier lancement, ou quand tu le demandes sur le téléphone, télécharger les modèles (700 Mo), dont l'empreinte est vérifiée ;
- au démarrage, et sur Android en revenant dans l'application, regarder s'il existe une nouvelle version. Cela se coupe dans les réglages.

Si tu lui donnes l'adresse d'un agenda en ligne, elle le demande aussi à cette adresse, toutes les cinq minutes environ tant que l'accueil est affiché ou que Tiron reste près de l'horloge, et n'y envoie rien d'autre que la demande.

« Copier pour un compte rendu » n'envoie rien : le texte va dans le presse-papier. Si tu le colles dans un assistant en ligne, c'est toi qui le fais sortir de ton PC.

Il n'y a ni compte, ni statistiques d'usage, ni rapport d'erreur automatique. « Copier un diagnostic », dans les réglages, ne fait lui aussi que remplir le presse-papier : versions, appareils audio, réglages, nombre de passages et durée des trois dernières transcriptions, dernières erreurs. Les titres, les textes, les noms de fichiers, le nom de ton compte et celui du PC n'y sont pas. Le nom d'un appareil peut contenir le tien : relis avant d'envoyer.

## Ce qui reste sur le PC

- Les transcriptions, et l'enregistrement si tu as choisi de le garder : `Documents\Tiron`, en clair. Si ton dossier Documents est synchronisé (OneDrive par exemple), elles le seront aussi : le dossier se change dans les réglages.
- Les enregistrements audio peuvent aller d'eux-mêmes à la Corbeille après un délai, à choisir dans les réglages. Par défaut, ils sont gardés.
- Avec elles, ce que l'agenda dit de la réunion choisie : titre, lieu, invités, ordre du jour ; et tes notes. Les autres réunions ne sont jamais écrites sur le disque.
- Les réglages, les modèles et le journal des erreurs : `%LocalAppData%\Oceryon\Tiron`.

L'agenda d'Outlook classique est lu dans l'application ouverte, sans mot de passe ni connexion ; cela se coupe dans les réglages. L'adresse d'un agenda en ligne ouvre cet agenda à qui la connaît : elle est chiffrée pour ton compte Windows, et n'apparaît jamais dans le journal des erreurs.

Près de l'horloge, Tiron ne fait que regarder l'heure des réunions de l'agenda et si un logiciel de réunion se sert du micro. Pour cela, il lit la liste que Windows tient lui-même (Paramètres, Confidentialité et sécurité, Microphone), et rien dans ces logiciels : ni qui appelle, ni ce qui se dit. La même liste lui sert, pendant une transcription, à voir que l'appel est fini. Rien n'en est gardé, et les deux se désactivent dans les réglages. Le micro et le son du PC restent fermés jusqu'à ce que tu lances une transcription. L'ouverture avec Windows est une ligne du registre de ton compte, retirée avec l'option ou à la désinstallation.

Le bouton du micro, pendant une réunion en ligne, remplace par du silence ce que le micro entend : rien n'en est transcrit ni enregistré. Windows peut continuer d'afficher que le micro sert.

Pendant une transcription ou un essai du son, Tiron regarde le niveau des autres appareils audio, celui que Windows affiche dans ses propres réglages, pour voir si la réunion passe ailleurs. Il n'en lit pas le son, sauf s'il se met à les écouter, ce qu'il te dit toujours. L'essai du son n'écrit rien sur le disque.

Une écoute oubliée se termine seule après une heure sans un mot. Le délai se change dans les réglages.

Pour distinguer les voix, l'application calcule une empreinte de chaque voix. Elle ne sert que pendant la transcription, et n'est jamais écrite sur le disque. Si tu lui demandes ensuite de ranger les voix à nouveau, il la recalcule d'après l'enregistrement, puis l'oublie.

La désinstallation retire l'application et les modèles. Tes transcriptions restent.

## Sur le téléphone

- Les transcriptions, les enregistrements et les réglages sont dans le dossier privé de l'application, que les autres applications ne voient pas. **Désinstaller Tiron les efface** : partage d'abord ce que tu veux garder.
- Ils ne partent pas dans la sauvegarde du téléphone vers Google.
- Le micro n'est ouvert que pendant une écoute, et une notification le montre tout du long. Aucune autre application ne peut la lancer à ta place.
- Un fichier partagé avec Tiron est copié, écrit, puis la copie est effacée ; seul l'enregistrement est gardé, si tu l'as choisi. Un fichier que tu partages depuis Tiron passe par un dossier temporaire, vidé au partage suivant.
- Permissions : le micro ; les notifications ; Internet et l'état de la connexion, pour le modèle et les nouvelles versions ; rester en marche écran éteint.

## Les fichiers « .tiron »

Ce sont des archives ZIP : la transcription, et le son si elle en a un. Ils ne sont pas chiffrés. À la réception, Tiron n'en prend que ces deux éléments, et ne les écrit que dans un dossier neuf.

## Prévenir les autres

En France, enregistrer sans son accord une conversation privée est un délit ([article 226-1 du Code pénal](https://www.legifrance.gouv.fr/codes/article_lc/LEGIARTI000049312755)). Préviens avant de commencer.

## Signatures

L'application Android est signée avec une clé propre à Tiron : Android refuse une mise à jour qui ne porterait pas la même.

Celle du PC n'a pas de certificat de signature : Windows affichera un avertissement. L'installateur est construit publiquement par GitHub à partir de ce code, et chaque fichier porte son empreinte SHA-256 sur la page de la version.

## Signaler une faille

Par un [signalement privé](https://github.com/Oceryon/Tiron/security/advisories/new), pas par un ticket public.
