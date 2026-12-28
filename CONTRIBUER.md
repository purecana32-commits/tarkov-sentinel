# Participer à Tarkov Sentinel

Merci de vouloir aider. Voici comment ça marche.

## La règle qu'on ne touche jamais

Tarkov Sentinel **lit des fichiers**, c'est tout. Aucun changement n'est accepté s'il fait une de ces choses :

- appuyer sur une touche ou cliquer dans le jeu à la place du joueur ;
- lire la mémoire du jeu, ou ouvrir le programme du jeu ;
- modifier le jeu ou ses fichiers (seule exception, déjà en place : la touche de capture, jeu fermé, avec une copie de l'ancien réglage) ;
- s'afficher en transparence par-dessus le jeu ;
- demander de couper l'antivirus ou une protection de Windows.

## Les autres règles

- Le logiciel reste gratuit. Pas de pub, pas de vente.
- Tout est en français, avec des mots simples.
- Aucune donnée personnelle dans le code, les essais ou les captures : pas de nom, pas de dossier de ton PC, pas de mail.
- On dit ce qui a été essayé et ce qui ne l'a pas été. On ne dit pas « ça marche » sans l'avoir vu.

## Par où commencer

1. Regarde les [Issues](https://github.com/purecana32-commits/tarkov-sentinel/issues) : les bugs et les idées y sont rangés.
2. Dis sur l'Issue que tu t'en occupes, pour ne pas faire le travail en double.
3. Fais ton changement sur une copie du projet (« Fork »), puis propose-le (« Pull request »).

## Fabriquer et essayer

- Il faut Windows 10 ou 11 (64 bits) et le SDK .NET 10.
- Compiler : `dotnet build source\BarakTracker.csproj -c Release -o app`
- Les essais sont dans `essais\`. Ils rejouent de faux raids sur une copie à part et ne touchent pas au jeu. Chaque script dit comment le lancer dans ses premières lignes.
- **Ne lance jamais un essai pendant que le jeu est ouvert.**
- Avant de proposer un changement : le projet compile sans avertissement, et les essais qui concernent ce que tu as touché finissent par « TOUT EST BON ».

## Où sont les choses

- `source\Jeu\` : lecture des journaux du jeu, des captures et des réglages.
- `source\Raid\` : le guide, les annonces de la voix, les dangers.
- `source\Donnees\` : le chargement des cartes, des quêtes et des balles.
- `source\Serveur\` : la petite page web que le programme sert.
- `source\web\` : la page (carte, quêtes, réglages).
- `installateur\` : le Setup.
- `essais\` : les essais automatiques.

## Sortir une nouvelle version

1. Changer le numéro aux deux endroits : `source\Programme\Program.cs` (`Version`) et `source\BarakTracker.csproj` (`<Version>`).
2. Écrire ce qui change en haut de `NOUVEAUTES.md`.
3. Fabriquer le Setup avec `installateur\fabriquer.ps1`.
4. Créer une « Release » avec le Setup et son empreinte SHA-256.
