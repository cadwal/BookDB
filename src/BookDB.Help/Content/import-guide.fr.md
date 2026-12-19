# Guide d'importation

BookDB peut importer votre collection de livres existante depuis une sauvegarde Readerware — soit le fichier Zip de sauvegarde lui-même, soit le dossier de sauvegarde extrait. Vos livres arrivent avec leurs couvertures, contributeurs, catégories, prêts et emprunteurs, ainsi que leurs volumes et chapitres.

## Déroulement de l'assistant d'importation

1. **Sélectionner le fichier de sauvegarde** — Choisissez un Zip de sauvegarde ou un dossier extrait, et la collection dans laquelle importer
2. **Aperçu de l'importation** — Voyez ce que contient la sauvegarde avant que rien ne soit écrit
3. **Livres déjà dans votre bibliothèque** — Choisissez ce qu'il advient des livres que vous avez déjà (affiché seulement s'il y en a)
4. **Confirmer l'importation** — Vérifiez le récapitulatif et répondez aux questions sur les devises
5. **Importation en cours** — Suivez la progression de l'importation des enregistrements
6. **Importation terminée** — Consultez le résultat

## Instructions étape par étape

## Étape 1 — Sélectionner un fichier

Ouvrez l'assistant d'importation via **Fichier > Importer une sauvegarde Readerware…**.

Cliquez sur **Rechercher le fichier Zip de sauvegarde…** ou **Sélectionner le dossier de sauvegarde…** et choisissez l'un des éléments suivants :
- Un **Zip de sauvegarde** Readerware (.zip) — une archive de sauvegarde créée avec la fonction *Backup* de Readerware
- Un **dossier de sauvegarde** Readerware — le contenu extrait d'un tel Zip

Choisissez la **collection** où vont les nouveaux livres, ou saisissez un nom et cliquez sur **Créer** pour en créer une.

Cliquez sur **Suivant** pour voir l'aperçu.

## Étape 2 — Aperçu

Avant que rien ne soit écrit, BookDB lit la sauvegarde et affiche :
- **Total des enregistrements** — le nombre de livres trouvés
- **Avec ISBN** et **Sans ISBN**
- **Déjà dans votre bibliothèque** — les livres que vous avez déjà (voir l'étape 3)
- **Avec couvertures**
- **Prêts** et **Emprunteurs** — combien seront repris
- **Lignes d'exemple** — des livres de la sauvegarde, avec leur titre, auteur, ISBN et couverture

Tout ce qui, dans la sauvegarde, ne peut pas être repris tel qu'il a été écrit est signalé dans l'aperçu : cliquez sur la ligne pour voir les détails. Voir *Ce que l'importation vous signale* plus bas.

Aucune donnée n'est importée tant que vous n'avez pas cliqué sur **Importer** à l'étape de confirmation.

## Étape 3 — Livres déjà dans votre bibliothèque

Un livre de la sauvegarde est déjà dans votre bibliothèque lorsqu'il a le même ISBN que l'un des vôtres. Un livre sans ISBN, ou dont vous avez corrigé ou ajouté l'ISBN après l'avoir importé, est reconnu à son titre et au jour de sa saisie. Importer deux fois la même sauvegarde n'ajoute donc rien deux fois.

Cette étape n'apparaît que si certains livres sont déjà présents. Choisissez ce qu'il leur advient :

- **Compléter ce qui manque** (le choix par défaut) — chaque champ vide est rempli depuis la sauvegarde, de même que chaque liste dont le livre n'a aucun élément : contributeurs, catégories, images d'un type qui lui manque, volumes et chapitres, et prêts. Rien de ce que vous avez rempli ou modifié n'est remplacé. L'étape énumère, livre par livre, chaque champ qui sera rempli et sa valeur, avant que rien ne soit écrit.
- **Ajouter uniquement les nouveaux livres** — ces livres restent tels quels. Leurs prêts sont tout de même repris.
- **Remplacer par les valeurs de la sauvegarde** — chaque valeur que contient la sauvegarde remplace celle de la bibliothèque.

Votre choix est mémorisé pour la prochaine importation. Vous pouvez aussi le définir dans **Paramètres > Importation**, sous *Livres déjà dans votre bibliothèque*.

C'est ainsi qu'une bibliothèque importée avec une version antérieure de BookDB reçoit ce que cette version reprend : importez de nouveau la même sauvegarde et complétez ce qui manque.

## Étape 4 — Confirmer

L'étape de confirmation affiche le récapitulatif et les livres qui seront ajoutés. Cliquez sur **Importer** pour commencer.

## Devises

Readerware enregistre un symbole de devise avec chaque livre, comme `$` ou `kr`, et non la devise elle-même, et un symbole désigne de nombreuses devises. Avant le début de l'importation, BookDB liste chaque symbole que portent vos livres avec un prix, avec le nombre de livres qui le portent, et demande quelle devise il désigne. Un symbole qui est un code de devise, ou qui est le symbole propre de la devise par défaut de votre bibliothèque, reçoit sa réponse automatiquement. **Importer** reste indisponible tant que chaque symbole n'a pas de réponse.

Un prix que Readerware a écrit 0.00 est repris comme absence de prix : Readerware écrit 0.00 dans les prix que personne n'a saisis. Il en va de même pour une valeur de l'exemplaire, un prix Amazon ou un classement des ventes à zéro. Un prix de vente à zéro à côté d'une date de vente, ou une valeur de l'exemplaire à zéro à côté d'une date d'évaluation, est conservé, car quelqu'un l'a saisi.

Une bibliothèque importée avant BookDB 4.2 peut afficher USD à côté de chaque prix, et 0.00 là où aucun prix n'a été saisi. **Outils › Maintenance › Devises** corrige les deux : l'onglet liste chaque devise que portent vos prix, remplace une devise par une autre dans toute la bibliothèque (les montants ne sont pas convertis) et efface les prix à zéro. Chaque modification fait d'abord une sauvegarde de sécurité.

## Étape 5 — Progression de l'importation

BookDB importe les enregistrements par lots. La barre de progression indique combien d'enregistrements ont été traités.

Vous pouvez cliquer sur **Annuler l'importation** à tout moment. Les livres déjà importés sont conservés.

## Étape 6 — Rapport d'importation

Le rapport final indique :
- **Importés** — les nouveaux livres ajoutés
- **Mis à jour** et **Complété depuis la sauvegarde** — les livres que vous aviez déjà, et ce qu'ils ont reçu
- **Ignorés**
- **Signalé (sans ISBN)**
- **Emprunteurs ajoutés** et **Prêts ajoutés**, ainsi que ceux déjà dans la bibliothèque
- **Erreurs** et **Remarques** — voir *Ce que l'importation vous signale*

Votre liste de livres est actualisée à la fermeture de l'assistant.

## Prêts et emprunteurs

Chaque prêt est repris lié à son livre et à son emprunteur, avec la date du prêt, la date d'échéance et la date de retour. Un prêt avec une date de retour est repris comme rendu ; un prêt sans date de retour est toujours en cours.

Chaque emprunteur est repris avec ce que Readerware vous permet de remplir : prénom et nom, identifiant, statut, e-mail, les deux téléphones, fax, organisation, les deux lignes d'adresse, ville, état ou région et code postal. Un emprunteur déjà présent dans la bibliothèque n'est pas ajouté deux fois.

## Volumes et chapitres

Les volumes et chapitres d'un livre sont repris avec tout ce que Readerware conserve à leur sujet : le titre de chaque volume, et le titre, l'auteur, l'illustrateur, le traducteur, l'éditeur, la note, le favori, le nombre de lectures, les notes et le lien de chaque chapitre. Vous les voyez dans l'onglet **Contenu** de la fenêtre **Détails complets** du livre.

Readerware donne à chaque livre un volume par défaut aux chapitres vides. Ceux-ci sont laissés de côté : un chapitre n'est repris que s'il a un titre, une personne, une note, le favori, un nombre de lectures, des notes ou un lien, et un volume que s'il a un titre ou un tel chapitre.

Un livre déjà dans votre bibliothèque qui a des volumes garde les siens, et le rapport l'indique.

## Champs

En plus des champs habituels du livre, l'importation reprend le code-barres, le numéro personnel, l'état de la couverture, le prix et la date de vente, *acheteur en attente*, le poids avec son unité (par exemple 7,8 onces) et le niveau Lexile tel que Readerware l'a écrit (« 710L », « AD590L »). La date **Mis à jour** d'un livre est la date de sa dernière mise à jour dans Readerware, et non l'heure de l'importation.

## Ce que l'importation vous signale

L'importation n'écarte jamais rien en silence. Dans l'aperçu et le rapport, elle mentionne :
- Une valeur qu'elle ne peut pas lire, comme une date, un prix ou un nombre incohérent, avec le livre et le champ.
- Une valeur dans une colonne Readerware pour laquelle BookDB n'a pas de place, et une colonne qu'elle ne connaît pas.
- Un élément de liste, comme un éditeur ou un emplacement, auquel un livre fait référence mais que la sauvegarde ne contient pas.
- Un prêt dont le livre ou l'emprunteur n'a pas été repris.

La comptabilité interne de Readerware (la structure de ses enregistrements, les dates de dernière exécution, les rôles par défaut d'une personne et le marqueur de format de la sauvegarde) est laissée de côté exprès et n'est pas mentionnée.

## Formats de fichier pris en charge

| Format | Créé par | Remarques |
|--------|----------|-----------|
| Zip | Readerware > Backup | Archive de sauvegarde contenant les données des livres et les images de couverture |
| Dossier | Extraire le Zip | Le contenu extrait d'un Zip de sauvegarde Readerware |
| Base de données active | Readerware (le dossier `.rw4`) | Convertie à la volée — voir *Importer depuis une base de données Readerware active* plus bas |

## Images de couverture

Les images de couverture intégrées à l'archive de sauvegarde sont importées automatiquement et associées à chaque livre. Les couvertures **JPEG, PNG, GIF et BMP** sont prises en charge.

## Plusieurs images du même type

Un livre peut se retrouver avec plus d'une image du même type — Readerware stocke souvent plusieurs images de couverture ou miniatures par livre, et elles peuvent toutes être importées comme le même type (par exemple, deux images de *Première de couverture*). BookDB conserve toutes les images, mais chaque type n'en affiche qu'une dans l'aperçu : celle dont l'ordre est le plus bas.

Ces livres sont signalés dans la liste par un badge **!** sur la miniature ("Types d'images en double — vérifiez l'onglet Images").

Pour y remédier, ouvrez le livre en modification et accédez à l'onglet **Images**. Dès qu'un type contient deux images ou plus, une section **Gérer toutes les images** apparaît, répertoriant chaque image. Pour chacune, vous pouvez :

- **La réassigner à un autre type d'image** — par exemple, redéfinir une deuxième *Première de couverture* en *Quatrième de couverture* ou *Dos*.
- **La déplacer vers le haut ou le bas au sein du type** — l'image du haut (à l'ordre le plus bas) devient l'aperçu de ce type.
- **Supprimer l'image**.

Enregistrez le livre pour conserver vos modifications. Lorsque chaque type ne contient au plus qu'une image, le badge **!** disparaît.

## Importer depuis une base de données Readerware active

Si vous n'avez pas de sauvegarde mais que vous disposez encore de votre base de données Readerware active (le dossier `.rw4`, par ex. `MyBooks.rw4`), BookDB peut la lire directement :

1. Ouvrez **Fichier > Importer une base de données Readerware…**.
2. Cliquez sur **Parcourir** et sélectionnez votre dossier de base de données `.rw4`.
3. Cliquez sur **Convertir**. BookDB copie d'abord la base de données — votre original n'est jamais ouvert ni modifié — et la convertit en un dossier de sauvegarde.
4. Une fois la conversion terminée, cliquez sur **Ouvrir l'assistant d'importation** pour poursuivre avec les mêmes étapes décrites ci-dessus. Les prêts et les emprunteurs sont repris comme depuis une sauvegarde.

Cela nécessite une configuration unique : définissez le dossier d'outils HSQLDB + Java dans **Paramètres > Importation**. Ce dossier doit contenir `jre\bin\java.exe` et `lib\hsqldb.jar`.

### Version de Readerware prise en charge

Cette fonctionnalité prend en charge les bases de données **Readerware 4** — le format `DBCATALOG40`, stocké sous forme de base de données HSQLDB 1.8.x. Les images de couverture et de miniature au format **JPEG, PNG, GIF ou BMP** sont importées.

## Dépannage

**« Ceci n'est pas une sauvegarde Readerware »** — Le fichier ou le dossier ne contient pas le fichier des livres de Readerware. Choisissez le fichier Zip de la sauvegarde, ou le dossier dans lequel elle a été extraite, créée avec la fonction de sauvegarde de Readerware et non par une exportation.

**Caractères illisibles dans l'aperçu** — BookDB gère lui-même l'encodage des caractères de Readerware. Si les titres restent mal affichés, la sauvegarde est peut-être endommagée — essayez de créer une nouvelle sauvegarde depuis Readerware.

**Beaucoup de livres déjà dans votre bibliothèque** — Si vous avez déjà importé cette sauvegarde, ou ajouté certains de ses livres par recherche ISBN, ils sont retrouvés et ne sont pas ajoutés de nouveau. Choisissez **Compléter ce qui manque** pour garder tout ce que vous avez modifié, ou **Ajouter uniquement les nouveaux livres** pour laisser ces livres intacts.
