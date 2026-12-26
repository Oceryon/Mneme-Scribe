# Nouveautés

## 2.2.0 - 26/12/2026

**Sur Android, Tiron se met à jour tout seul.** Il cherche ses nouvelles versions à l'ouverture et une fois par jour, les télécharge en Wi-Fi, puis les installe quelques minutes après que tu l'as quitté.

- **Un accord à donner une fois** : Android veut que tu autorises Tiron à installer ses versions. Il te le propose au premier lancement, et une page des paramètres s'ouvre.
- **Jamais au mauvais moment** : rien ne s'installe pendant une écoute, une écriture ou une réécoute.
- Avant Android 12, et sur certains téléphones, Android demande encore de confirmer chaque version. Tiron l'annonce alors sur son accueil, et un appui suffit.
- Pour ne plus rien télécharger d'avance : « Se mettre à jour tout seul », dans les réglages.
- Il faut encore installer celle-ci à la main : la 2.1.0 ne sait pas le faire.

## 2.1.0 - 26/12/2026

**Sur Android, l'écoute use bien moins la batterie**, avec le même son et le même texte.

- **Écran éteint**, Tiron ne réécrit plus sans cesse ce qui est en train de se dire : il n'écrit que les phrases finies. Avec les cœurs du processeur mieux employés, c'est environ huit fois moins de travail pour le processeur ([mesures](https://github.com/Oceryon/Tiron/blob/main/docs/mesures.md)).
- **Batterie à 20 % ou moins, ou économiseur d'Android allumé** : même chose, écran allumé.
- **« Écrire plus tard »**, dans les réglages : pendant l'écoute, Tiron ne fait qu'enregistrer. Il écrit ensuite, quand le téléphone est branché et l'appli ouverte, ou quand tu le demandes. Tu peux aussi envoyer l'enregistrement à Tiron sur le PC, qui l'écrit dès qu'il l'ouvre.
- **Corrigé** : après un changement de la taille du texte d'Android, un fichier partagé à Tiron s'écrivait sans que le résultat s'affiche ; un fichier partagé alors que Tiron était fermé pouvait faire planter la liste.

## 2.0.1 - 25/12/2026

- **Android** : une nouvelle version s'annonce à chaque ouverture et au retour dans Tiron. La 2.0.0 ne regardait qu'une fois par jour, et pouvait donc en taire une sortie entre-temps. Pour passer de la 2.0.0 à celle-ci, télécharge l'APK à nouveau.

## 2.0.0 - 25/12/2026

**Tiron arrive sur Android.** [Télécharger l'application](https://github.com/Oceryon/Tiron/releases/latest/download/Tiron.apk) (Android 8 ou plus, 6 Go de mémoire conseillés).

- **Écouter une discussion** : le téléphone écrit en direct, distingue les voix, et continue écran éteint. Comme sur le PC, rien ne quitte l'appareil.
- **Écrire un message vocal** : partage-le à Tiron depuis WhatsApp ou une autre application.
- Correction, noms, notes, moments marqués, réécoute, recherche, corbeille, export en texte et en Word.
- **Du téléphone au PC, et l'inverse** : un fichier `.tiron` emporte la transcription entière, avec le son. Sur le PC, il s'ouvre d'un double-clic, par glisser-déposer ou avec « Un fichier », et « Exporter » en crée.


## 1.8.0 - 25/12/2026

- **La réunion passe par un autre appareil** : si Tiron n'entend rien là où il écoute, alors qu'un autre casque, haut-parleur ou micro s'entend, il le dit au bout de quelques secondes et propose de l'écouter. Pendant un appel, il change de lui-même tant que rien n'a encore été entendu, et « Revenir » annule.
- **Essayer le son** : un bouton de l'accueil vérifie avant une réunion que ta voix et le son du PC arrivent, et montre ce que Tiron en comprend. Rien n'est gardé.
- **Copier un diagnostic**, dans les réglages : versions, appareils et erreurs, pour signaler un problème sans rien dire de tes réunions.

## 1.7.0 - 25/12/2026

- **Combien de personnes parlaient ?** Dans le menu « … » : dis-le, et Tiron réécoute l'enregistrement pour ranger les voix en conséquence. Les noms restent, ce que tu as attribué à la main ne bouge pas, et Ctrl + Z revient en arrière. Compte une demi-minute pour une heure de son.
- **Réunir deux transcriptions**, quand un appel a coupé ou qu'une écoute s'est terminée trop tôt : le texte, les notes et le son se suivent.
- **Séparer deux réunions** enchaînées dans la même transcription : clic droit à l'endroit voulu, « Une autre réunion commence ici… ». Chacune garde sa part du son.
- Dans les deux cas, les transcriptions d'origine vont à la Corbeille, une fois les nouvelles écrites en entier.

## 1.6.0 - 25/12/2026

- **Un appel commence** : si tu as activé les propositions, Tiron te propose de transcrire dès qu'un appel s'ouvre dans Teams, Zoom, Webex, Discord, Slack, Signal, WhatsApp ou le navigateur, même s'il n'est pas dans l'agenda. « Ne plus le demander » écarte un logiciel.
- **L'appel est fini** : Tiron le voit et propose de terminer. Sans réponse, il termine seul au bout d'une minute pour Teams, Zoom et Webex, au lieu d'écouter la pièce. Si l'appel reprend ou si quelqu'un parle encore, il continue.
- **Consigne du compte rendu** : celle que « Copier pour un compte rendu » place devant le texte se réécrit dans les réglages.
- **Sous-titres** : le texte s'agrandit ou se réduit, avec deux boutons au survol. La taille et la place de la fenêtre sont retenues.
- La fenêtre de Tiron se rouvre là où tu l'avais laissée, à la même taille.

## 1.5.0 - 25/12/2026

- **Annuler** : Ctrl + Z, ou le menu, défait une correction, une voix fusionnée, un passage supprimé ou coupé. Autant de fois qu'il le faut, tant que la transcription reste affichée. Ce qui est corrigé pendant l'écoute s'annule pendant l'écoute.
- **Couper un passage là où la voix change** : clic droit dans le texte, puis tu dis de qui est la suite, ou cette seule phrase. On peut aussi nommer une deuxième personne quand Tiron n'en a entendu qu'une.
- **Couper son micro** pendant une réunion en ligne, sans arrêter d'écrire ce que disent les autres. Le couper dans Teams ne suffit pas : Tiron l'entendrait encore.
- **La fois d'avant** : un lien vers la transcription précédente du même nom, pour les réunions régulières.
- **Liste rangée par période** : aujourd'hui, hier, cette semaine, puis mois par mois.
- **Réécoute** : reculer ou avancer de 5 secondes, avec les boutons ou Alt + flèches, même pendant une correction.
- **Écoute oubliée** : elle se termine seule après une heure sans un mot. Le délai se règle.
- **Disque plein** ou débranché : seul l'enregistrement du son s'arrête, le texte continue.
- Dans une fenêtre étroite, le titre et les boutons ont plus de place.

## 1.4.0 - 25/12/2026

**Mnémé Scribe s'appelle désormais Tiron**, du nom du secrétaire de Cicéron.

- Au premier lancement, Tiron reprend les réglages, les modèles et les transcriptions de Mnémé Scribe. Les transcriptions passent de `Documents\Mnémé Scribe` à `Documents\Tiron`.

## 1.3.0 - 25/12/2026

- **Marquer un moment sans quitter la réunion** : Ctrl + Alt + M fonctionne depuis Teams ou toute autre application, le temps de l'écoute. Un message bref le confirme, sans un son.
- **Mes notes** : un volet pour écrire pendant la réunion ou après. Les notes sont reprises dans la recherche, les exports et la copie pour un compte rendu.
- **Recherche** : la liste montre la phrase où le mot a été trouvé.
- **Corriger avec mes mots** : une ancienne transcription profite des corrections apprises depuis, et cela s'annule.

## 1.2.0 - 25/12/2026

- **Elle apprend de tes corrections.** Corrige un nom ou un sigle dans le texte : elle propose de toujours l'écrire ainsi, ici et dans les prochaines transcriptions.
- **Moments importants** : une étoile pendant l'écoute (Ctrl + M) ou sur un passage après coup. Ils se retrouvent dans le menu et dans les exports.
- **Temps de parole** de chacun, dans le menu et au survol du sous-titre.
- **Plusieurs fichiers d'un coup**, transcrits l'un après l'autre.
- **Copier pour un compte rendu** : le texte, précédé d'une consigne prête pour l'assistant d'IA de ton choix.
- **Proposer de transcrire** quand une réunion de l'agenda commence. À activer dans les réglages : Mnémé reste alors près de l'horloge, et n'écoute rien sans ton accord.
- **Fin oubliée** : après dix minutes sans un mot, elle te le signale.
- **Enregistrements audio** : ils peuvent aller à la Corbeille après une semaine, un mois, trois mois ou un an. Le texte reste.

## 1.1.0 - 25/12/2026

L'agenda donne son contexte à la transcription.

- La réunion en cours est reconnue dans l'agenda d'Outlook classique, s'il est ouvert, ou dans un agenda en ligne donné par son adresse de partage (Google, Outlook sur le web, iCloud, Infomaniak…).
- Son titre, son lieu, ses invités et son ordre du jour accompagnent la transcription, la recherche et les exports.
- Les invités sont proposés d'un clic pour nommer les voix. En tête-à-tête, la voix de l'autre porte son nom d'emblée.
- Un nom d'invité entendu avec une autre orthographe (Mathieu pour Matthieu) est rétabli.
- Le bouton « La réunion » permet de tout modifier, ou de rattacher une ancienne transcription à une réunion de l'agenda.

## 1.0.0 - 25/12/2026

Première version.

- Transcription française en direct, entièrement sur le PC : réunion en ligne (micro et son du PC séparés), discussion au micro, son joué par le PC.
- Transcription d'un fichier audio ou vidéo déjà enregistré.
- Les voix sont distinguées ; un clic sur un nom le change partout.
- Fenêtre de sous-titres, toujours au premier plan.
- Relecture : correction du texte, écoute à partir d'un passage, recherche dans toutes les transcriptions.
- Exports Word, texte, Markdown et sous-titres (SRT, VTT).
