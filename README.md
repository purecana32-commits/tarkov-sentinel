<p align="center">
  <img src="images/barakouda.svg" alt="Tarkov Sentinel, compagnon gratuit pour Escape from Tarkov (EFT) — logo BARAKOUDA, un barracuda" width="420">
</p>

<p align="center">
  <strong>⭐ Le projet te plaît ? Mets-lui une étoile !</strong><br>
  Clique sur le bouton « Star » en haut à droite de cette page (il faut un compte GitHub, gratuit).<br>
  Ça ne coûte rien, et ça aide d'autres joueurs à le trouver.
</p>

<h1 align="center">Tarkov Sentinel — compagnon Escape from Tarkov (EFT)</h1>

<p align="center">
  <em>Your Tactical Companion — Anticipe. Oriente-toi. Survis.</em><br>
  <strong>Développé par BARAKOUDA</strong>
</p>

<p align="center">
  <a href="https://github.com/purecana32-commits/tarkov-sentinel/releases/latest"><img src="https://img.shields.io/github/downloads/purecana32-commits/tarkov-sentinel/total?label=t%C3%A9l%C3%A9chargements&amp;color=d98e04" alt="Nombre de téléchargements"></a>
  <a href="https://github.com/purecana32-commits/tarkov-sentinel"><img src="https://img.shields.io/github/stars/purecana32-commits/tarkov-sentinel?label=%C3%A9toiles&amp;color=d98e04" alt="Nombre d'étoiles"></a>
</p>

**Le compagnon gratuit qui te guide dans Escape from Tarkov (EFT), en français, à la voix** : ta position sur la carte, tes quêtes numérotées, tes sorties, tes balles. Pour le jeu officiel, en PvE comme en PvP ; il sait aussi lire une installation SPT. Outil non officiel, pour Windows.

*In English: Tarkov Sentinel is a free, unofficial Escape from Tarkov (EFT) companion app for Windows: a map with your position, a quest tracker with a numbered plan, your extracts, ammo advice and a voice guide. For the official game (PvE and PvP); it can also read an SPT install. It is not an overlay and it does not read the game's memory: it only reads the game's log files and your own screenshots. The whole app (screens, voice, text reading) is in French only.*

<p align="center">
  <img src="images/apercu-pc.jpg" alt="Tarkov Sentinel pendant un raid Escape from Tarkov : carte satellite de l'Échangeur, position du joueur, trajet conseillé, quêtes et sorties" width="784"><br>
  <em>Pendant un raid : ta position, le trajet conseillé, tes quêtes et tes sorties. (Image d'essai ; carte de tarkov.dev.)</em>
</p>

## 1. À quoi ça sert

Tarkov, c'est dur : on se perd, on ne sait pas où est la quête, ni par où sortir. Tarkov Sentinel te le dit, pendant le raid.

- **Où tu es** : ta position sur une carte en vue satellite, avec les étages.
- **Où aller** : il te guide vers tes objectifs de quête, dans le bon ordre.
- **Par où sortir** : il lit tes sorties du raid et te garde une sortie de secours.
- **Il te parle** : une voix en français t'annonce la direction, les dangers, la sortie.
- **Par quelle quête commencer** : tes quêtes sont numérotées. Le 1 est à faire en premier. Un plan te dit quel raid lancer, puis le suivant.
- **Tes quêtes** : ce qu'il reste à faire, les clés à avoir, les photos des lieux. PvE ou PvP, il change tout seul.
- **Tes balles** : quoi acheter selon le niveau de tes marchands.
- **Sur ton deuxième écran ou ton téléphone** : rien ne se pose par-dessus le jeu.

**Ce qui le rend différent.** D'autres outils montrent une carte. Tarkov Sentinel, lui, te guide du début du raid jusqu'à la sortie, à la voix, en français. À notre connaissance, aucun autre compagnon ne fait tout ça en français.

**Et il ne triche pas.** Il lit seulement des fichiers : il n'appuie sur aucune touche, ne lit pas la mémoire du jeu et ne modifie pas le jeu. Le détail est au chapitre 6.

## 2. L'installer

1. Ouvre la page de téléchargement : **[dernière version](https://github.com/purecana32-commits/tarkov-sentinel/releases/latest)**.
2. Prends le fichier `TarkovSentinel-Setup-<version>.exe` (moins de 1 Mo).
3. Double-clique dessus.
4. Windows affiche « Windows a protégé votre ordinateur ». C'est normal : le fichier n'a pas de signature payante. C'est toi qui décides : « Informations complémentaires », puis « Exécuter quand même ». **Ne coupe jamais ton antivirus pour l'installer.**
5. Clique « Installer ». C'est tout.

Il n'y a rien à régler, tout se fait tout seul :

- il s'installe dans ton dossier personnel, sans droits d'administrateur ;
- s'il manque « .NET 10 » de Microsoft, il le télécharge chez Microsoft (environ 90 Mo) ;
- il trouve le jeu tout seul (Steam ou lanceur BSG) ;
- il règle la touche de capture du jeu sur F10 si elle n'a pas de touche qui marche (seulement jeu fermé) ;
- au premier démarrage, il télécharge ses cartes et ses quêtes (il faut Internet).

Pour vérifier que le fichier est bien celui d'origine, compare son empreinte SHA-256 avec celle écrite sur la page de téléchargement :

```powershell
Get-FileHash .\TarkovSentinel-Setup-1.7.1.exe
```

Il te faut : Windows 10 ou 11 (64 bits), et le jeu **en français**.

## 3. S'en servir

1. Lance **Tarkov Sentinel** avec l'icône du Bureau. La carte s'ouvre.
2. Mets le jeu en « Sans bordure » ou « Fenêtré » (dans le jeu : Paramètres, Graphismes).
3. Lance le jeu et pars en raid.
4. Dans le raid, appuie sur **F10** (la touche de capture) : ta position apparaît sur la carte, et le guide te dit où aller.
5. Pour tes sorties : appuie **2 fois sur O**, puis sur **F10**. Il lit la liste de tes sorties.
6. **F9** fait passer la carte devant le jeu.

Dans le logiciel, le bouton « Tout est prêt ? » te dit si quelque chose manque.

## 4. Le mettre à jour

- Chaque nouvelle version arrive sur la page [Releases](https://github.com/purecana32-commits/tarkov-sentinel/releases). Ce qui change est écrit dans [NOUVEAUTES.md](NOUVEAUTES.md).
- Lance le nouveau Setup par-dessus l'ancien. Tes réglages et ta progression sont gardés. Si la nouvelle version ne démarre pas, l'ancienne revient.
- Pour être prévenu d'une nouvelle version : bouton « Watch » en haut de cette page, « Custom », puis coche « Releases ».

## 5. Le désinstaller

Paramètres de Windows, Applications, Applications installées (sous Windows 10 : « Applications et fonctionnalités »), « Tarkov Sentinel », Désinstaller.

Tout est enlevé : le programme, tes réglages, ta progression, les sauvegardes, les raccourcis, le lancement avec Windows, et le .NET rangé avec le programme.

Ce qui reste, parce que ce n'est pas au programme : tes captures d'écran, le jeu, la touche F10 dans le jeu, et quelques préférences d'affichage dans ton navigateur.

## 6. Ce qu'il fait, et ce qu'il ne fait jamais

Il **lit des fichiers** :

- les journaux que le jeu écrit (début et fin de raid, quêtes prises et finies) ;
- les captures d'écran que **tu** fais avec la touche du jeu (ta position est dans le nom du fichier) ;
- les réglages des commandes du jeu (pour connaître ta touche de capture).

Il **écrit une seule chose côté jeu** : la touche de capture d'écran. Si elle n'a pas de touche qui marche (seulement « Impr. écran », ou rien), il met F10 (F11 si F10 sert déjà) dans le fichier des commandes du jeu. Seulement quand le jeu est fermé, en gardant une copie du fichier d'avant, et sans rien changer d'autre. Une touche que tu as choisie toi-même n'est jamais remplacée. Ça se coupe : réglages, « Régler la touche de capture tout seul ».

Il **ne fait jamais** ceci :

- appuyer sur une touche ou cliquer à ta place dans le jeu (les captures, c'est toujours toi) ;
- lire la mémoire du jeu, ou ouvrir le programme du jeu ;
- modifier le jeu ;
- se poser en transparence par-dessus le jeu.

Le code est public ici : tout le monde peut vérifier.

## 7. À lire avant de l'utiliser

- **Gratuit.** Fait par un joueur, pour lui, et partagé tel quel. Aucune garantie.
- **Version d'essai** : il reste des défauts. Il n'a tourné que sur un seul PC.
- **Le logiciel peut devenir inutilisable du jour au lendemain** : une mise à jour du jeu, un changement dans les fichiers du jeu, ou l'arrêt d'un site dont il dépend (tarkov.dev) peut le casser. Le projet peut aussi être fermé à tout moment.
- **Aucun lien avec Battlestate Games.** Ce logiciel n'est pas approuvé par eux, comme tous les outils de ce genre. Le risque zéro n'existe pas : tu l'utilises à tes risques.
- « Tarkov » est une marque de Battlestate Games : le nom « Tarkov Sentinel » va pour un outil gratuit entre joueurs, ce n'est pas un nom qui nous appartient.
- Usage personnel et gratuit. Pas de vente : les cartes et les textes dont il se sert interdisent l'usage commercial.

## 8. Limites connues

- Tout est en français. La lecture des listes (quêtes, sorties) a été réglée sur un écran 2560×1440 avec le jeu en français. Sur un autre écran ou dans une autre langue, ce n'est pas vérifié.
- Le programme ne voit pas ton inventaire, ton argent, ni le niveau de tes marchands : c'est toi qui lui dis.
- Les trajets sont en ligne droite : il ne connaît pas les murs.
- L'ordre des quêtes est un conseil, calculé avec ce que les données publiques disent : il ne connaît ni ton niveau de jeu, ni ton équipement, ni les joueurs en face. La version 1.7 a tourné pendant 7 vrais raids le 28 décembre 2026, sur un seul PC, sans erreur au journal ; personne d'autre n'a encore dit si le plan numéroté aide vraiment.
- Phare et Rues de Tarkov n'ont pas d'image satellite : le plan dessiné reste pour ces deux cartes.
- Le labo, Le labyrinthe et Brise-glace n'ont pas de plan dessiné : sans Internet la première fois, on ne voit que les marques.
- End of the Line n'est pas dans le programme : les données publiques ne donnent ni son image ni ses sorties.
- Le Setup n'est pas signé : Windows prévient à l'ouverture.
- Le téléchargement de .NET chez Microsoft par le Setup a été essayé pour de vrai le 28 décembre 2026, mais sur un seul PC. Windows sur processeur ARM : pas prévu.
- Il sait aussi lire une installation SPT. Essayé avec SPT 4.1 ; pas encore vérifié avec SPT 5.0.

## 9. Un bug, une idée, une question

- **Un bug** : onglet [Issues](https://github.com/purecana32-commits/tarkov-sentinel/issues), bouton « New issue », puis « Signaler un bug ». Le formulaire te guide.
- **Une idée** : même endroit, « Proposer une idée ».
- **Une question ou un avis** : onglet [Discussions](https://github.com/purecana32-commits/tarkov-sentinel/discussions).

Tout ce que tu écris ici est public : ne mets jamais de mot de passe ni d'information personnelle.

## 10. Pour ceux qui veulent aider ou regarder le code

- Comment participer : [CONTRIBUER.md](CONTRIBUER.md).
- Il faut Windows 10 ou 11 (64 bits) et le SDK .NET 10.
- Le programme seul : `dotnet build source\BarakTracker.csproj -c Release -o app`
- Le Setup : lance `installateur\fabriquer.ps1` dans PowerShell (il faut que les scripts locaux y soient autorisés). Le résultat arrive dans `outils\distribution\`.
- Les essais sont dans `essais\` : ils rejouent de faux raids sur une copie à part, sans toucher au jeu. Aucun essai ne se lance pendant que le jeu est ouvert.
- Où va le programme une fois installé : `%LOCALAPPDATA%\Programs\TarkovSentinel` (`app\`, `donnees\`, `Desinstaller.exe`).

(Ancien nom du projet : BarakTracker. Quelques noms dans le code le portent encore.)

## 11. D'où viennent les données, et la licence

- Données du jeu, cartes dessinées et images satellite : [tarkov.dev](https://tarkov.dev) (cartes de Shebuka, licence CC BY-NC-SA 4.0). Elles ne sont pas dans ce projet : le programme les télécharge lui-même.
- Photos et textes d'aide : wiki Escape from Tarkov sur Fandom (licence CC BY-NC-SA).
- Escape from Tarkov est une marque de Battlestate Games.
- Licence du projet : gratuit, sans usage commercial (CC BY-NC-SA 4.0). Le détail est dans [LICENCE.md](LICENCE.md).
