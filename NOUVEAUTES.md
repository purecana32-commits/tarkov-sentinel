# Nouveautés

Ce qui change à chaque version. La plus récente est en haut.

## 1.7.1 — 29 décembre 2026

Corrections, après un contrôle de chaque fichier. La 1.7 a tourné pendant 7 vrais raids le 28 décembre 2026, sur un seul PC, sans erreur au journal. Deux défauts vus ce jour-là sont corrigés ici. Les autres corrections viennent d'une relecture du code : elles ont passé les essais, pas encore de vrais raids.

Vu en vrai raid :

- Une capture dont le nom n'a pas la forme habituelle (sans position) est lue comme une capture de menu, au lieu d'être laissée de côté.
- Liste des sorties : « ZB-1013 » et « ZB-1011 » (Douanes) sont reconnues même quand le lecteur de Windows prend le zéro barré pour un « @ ».

Touche de capture et fichiers :

- Une capture réglée sur **la molette de la souris** n'est plus prise pour « aucune touche » : le réglage automatique n'écrit plus dessus.
- Réglages abîmés (config.json illisible) : par prudence, le réglage automatique de la touche et l'effacement définitif des captures sont coupés. Tu les rallumes dans les réglages.
- Dossier des captures sur un disque réseau ou amovible (pas de corbeille sûre) : rien n'est enlevé tant que tu n'as pas choisi d'effacer pour de bon.
- lieux_fr.json ou sorties_fr.json mal écrit (une virgule oubliée) : le programme démarre quand même et le dit au journal.
- Mise à jour des données : chaque fichier est mis en place d'un seul coup (une coupure de courant ne laisse plus un fichier à moitié écrit).

En raid :

- Un objectif « va à tel endroit » choisi à la main, puis validé par ta position, n'est plus redonné comme cible.
- « Quête prête à rendre » est dite dans la même annonce que la suite : la phrase suivante ne la coupe plus.
- SPT : plus d'annonce « il reste N minutes » (la durée d'un raid n'y est pas celle du jeu officiel).
- Après le raid : « Mort » touché par erreur, puis « Sorti vivant » : la sortie est comptée de nouveau.
- À chaque nouveau raid, la carte te suit de nouveau, même si tu avais déplacé la vue au raid d'avant.

Carte et page :

- Le numéro de version est écrit en haut de la page, à côté du nom (sous le logo sur un téléphone). Il est toujours dans les réglages.
- Plus de faux message « la vue satellite n'arrive pas » quand tu changes de carte dans les 8 secondes.
- Une image de carte qui n'est pas arrivée est redemandée une minute plus tard. Une image qui se bloque ne bloque plus les suivantes.
- Le bouton « +1 » d'un objectif à compteur compte juste, même avec plusieurs touchers rapides.
- Sécurité : le nettoyage des plans dessinés est plus strict, et une demande venue de la page d'un autre site est refusée même sans en-tête « Origin ».

Installation :

- Une mise à jour ne perd plus des données rangées par erreur dans le dossier du programme.
- Le fichier du programme a disparu (retiré par un antivirus, par exemple) : relancer le Setup le remet, comme une mise à jour.
- Plus de téléchargement de .NET quand la panne ne vient pas de .NET.
- L'icône du Bureau qui ne peut pas être créée n'arrête plus l'installation.
- Le compte rendu écrit « Windows 11 » sur Windows 11.

Pour ceux qui modifient le programme :

- Les scripts d'essai refusent de tourner pendant que le jeu est ouvert, et refusent le dossier d'un Tarkov Sentinel installé (ils remettent les données à zéro).
- `comparer.ps1` voit maintenant un changement d'ordre ou de majuscule.

Connu, pas corrigé :

- Deux Setup lancés en même temps : rien ne l'empêche.
- « Nouveau wipe » efface aussi les quêtes déjà prises par le nouveau personnage avant le clic : une capture de ta liste de quêtes les remet (c'est écrit dans la fenêtre).
- Si le jeu laissait reprendre une quête déjà finie sous le même identifiant, le programme croirait à un wipe. Pas vu en vrai, pas vérifié.
- Le dossier des captures (avec le nom du compte Windows) s'affiche aussi sur le téléphone, dans « Tout est prêt ? ».

Mise à jour depuis la 1.7 : lance le Setup par-dessus, tes quêtes et tes réglages sont gardés.

## 1.7 — 28 décembre 2026

Par quelle quête commencer. Version d'essai : elle n'a tourné que sur un seul PC, et le plan numéroté n'a pas encore servi dans un vrai raid.

- **Tes quêtes sont numérotées.** Le 1 est à faire en premier. C'est le même numéro partout : le plan, les cartes de quête, la fiche d'une quête, le briefing du raid.
- **« Ton plan »**, en haut de l'onglet Quêtes, se lit de haut en bas : rends les quêtes finies, remets les objets, prends tes nouvelles quêtes, les clés à avoir, puis raid 1, raid 2, raid 3.
- Chaque raid du plan montre sa carte et ses quêtes. Une coche dit quand la quête se finit dans ce raid.
- Ensuite viennent les quêtes à faire « en passant » sur n'importe quelle carte, et en dernier celles qu'une clé manquante bloque.
- Chaque quête dit pourquoi elle est là : elle ouvre un marchand, débloque d'autres quêtes, ouvre des achats, est presque finie, rapporte beaucoup d'expérience.
- La fiche d'une quête montre ce qu'elle rapporte : l'expérience, le marchand ou les achats qu'elle ouvre.
- Une quête où il faut remettre des objets **trouvés en raid** n'est plus rangée dans « se finit sans raid ».
- Téléphone : le panneau du guide est replié pendant le raid. Il garde l'essentiel sur une ligne et laisse la place à la carte ; un toucher le déplie.
- Mise à jour depuis la 1.6 : lance le Setup par-dessus, tes quêtes et tes réglages sont gardés.

## 1.6 — 28 décembre 2026

Les cartes qui manquaient. Version d'essai, comme la 1.5 : elle n'a tourné que sur un seul PC.

- Trois nouvelles cartes : **Le labo**, **Le labyrinthe** et **Brise-glace**.
- Ces cartes n'ont pas de plan dessiné : le programme montre l'image, avec les sorties, les portes à clé, les boss et les dangers par-dessus.
- Brise-glace : les 13 ponts du navire, du pont des machines (-3) au toit de la passerelle (9), rangés dans l'ordre.
- Le labo : les 3 niveaux, les noms des salles en français, et ce qu'il faut faire pour ouvrir chaque sortie.
- Le labyrinthe : les pièges sont marqués, avec leur propre texte (ce ne sont pas des mines).
- Le prix d'une sortie payante s'affiche aussi en euros ou en dollars.
- Les Raiders sont maintenant nommés (Le labo, Réserve).
- Mise à jour depuis la 1.5 : tes réglages et tes fichiers modifiables sont gardés ; les textes des nouvelles cartes viennent du programme.
- La liste des étages défile quand elle est trop longue pour l'écran.
- **End of the Line** n'est pas encore là : les données publiques ne donnent ni son image ni ses sorties.

## 1.5 — 27 décembre 2026

Première version publique. C'est une version d'essai : elle n'a tourné que sur un seul PC.

- Nouveau nom : Tarkov Sentinel (avant : BarakTracker).
- Un vrai installateur : un seul fichier, sans droits d'administrateur, avec une désinstallation qui enlève tout.
- .NET 10 téléchargé chez Microsoft s'il manque.
- Le jeu officiel et SPT sont trouvés tout seuls.
- La touche de capture (F10) est réglée toute seule si elle n'a pas de touche qui marche, jeu fermé.
- Nouvelle interface : couleurs sombres, icônes dessinées, vue téléphone.
- Carte en vue satellite, avec les étages.
- Tes sorties du raid lues sur ta capture (2 fois O, puis la touche de capture).
- Sortie de secours proposée par le guide.
- Quêtes du PvP et du PvE : le programme change tout seul.
- Conseiller de balles selon le niveau de tes marchands.
