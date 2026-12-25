# Vie privée et sécurité

## Ce qui sort du PC

Ni le son, ni le texte, ni les noms. L'application ne se connecte qu'à GitHub, pour deux choses :

- au premier lancement, télécharger les modèles (700 Mo), dont l'empreinte est vérifiée ;
- au démarrage, regarder s'il existe une nouvelle version. Cela se coupe dans les réglages.

Il n'y a ni compte, ni statistiques d'usage, ni rapport d'erreur automatique.

## Ce qui reste sur le PC

- Les transcriptions, et l'enregistrement si tu as choisi de le garder : `Documents\Mnémé Scribe`, en clair. Si ton dossier Documents est synchronisé (OneDrive par exemple), elles le seront aussi : le dossier se change dans les réglages.
- Les réglages, les modèles et le journal des erreurs : `%LocalAppData%\Mneme`.

Pour distinguer les voix, l'application calcule une empreinte de chaque voix. Elle ne sert que pendant la transcription et n'est jamais écrite sur le disque.

La désinstallation retire l'application et les modèles. Tes transcriptions restent.

## Prévenir les autres

En France, enregistrer sans son accord une conversation privée est un délit ([article 226-1 du Code pénal](https://www.legifrance.gouv.fr/codes/article_lc/LEGIARTI000049312755)). Préviens avant de commencer.

## Installateur non signé

L'application n'a pas de certificat de signature : Windows affichera un avertissement. L'installateur est construit publiquement par GitHub à partir de ce code, et chaque fichier porte son empreinte SHA-256 sur la page de la version.

## Signaler une faille

Par un [signalement privé](https://github.com/Oceryon/Mneme-Scribe/security/advisories/new), pas par un ticket public.
