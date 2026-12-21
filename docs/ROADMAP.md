# Shura — Feuille de route des techniques

Le prototype doit permettre à deux joueurs d'aborder le même affrontement différemment. Selon les techniques choisies et la situation, chacun peut chercher le contact, tenir une distance ou changer de plan pendant l'échange. Les essais se déroulent dans la scène multijoueur avec réapparitions libres.

## Base jouable

Les commandes, les valeurs et les règles actuelles figurent dans l'[inventaire du prototype jouable](GAME_DESIGN.md).

La [proposition pour les premières natures élémentaires](TECHNIQUES.md#premières-natures-élémentaires) reprend les prototypes actuels et identifie un premier lot Feu, Foudre et Eau à habiller.

| Élément | Rôle dans les essais |
|---|---|
| Projectile direct | Tester la visée, la réaction au signal de charge et la pression à distance. Le tir s'aligne sur le point visé au centre de l'écran. |
| Attaque de mêlée | Récompenser une approche réussie par un coup frontal à courte portée. Le balayage tient compte du volume de collision et des obstacles. |
| Ruée | Gagner ou reprendre rapidement de la distance. Le personnage parcourt le trajet, peut être arrêté par un obstacle et reste touchable. |
| Saut normal et saut chargé | Donner à tous les personnages un moyen de gagner de la hauteur et de franchir des obstacles. |

## Composition des techniques

Le [document de composition des techniques](TECHNIQUES.md) décrit les variantes jouables par application, déclenchement et effet. Une application peut porter plusieurs effets. Inversement, un même effet peut être utilisé sur une cible visée, dans un volume ou sur le lanceur.

### Essai de l'explosion de repoussement

Dans l'arène, équiper les variantes **4** (poussée seule) et **5** (dégâts et poussée) du mode **Zone d'effet**. Les deux reprennent le volume sphérique de l'explosion et l'effet de poussée déjà utilisé sur une cible visée. L'hôte valide les cibles dans le volume, y compris le lanceur, et applique les effets.

### Géométrie de la zone au sol

Pour les dégâts retardés au sol, on part sur un **cylindre vertical** dont la base est posée sur le point visé. Le cercle au sol montre son rayon. La hauteur se règle séparément pour que la zone puisse toucher un joueur légèrement surélevé. À l'impact, on vérifie si le volume de collision du joueur intersecte le cylindre. Il pourra donc franchir la zone si son saut le fait passer entièrement au-dessus.

Une **sphère** a une portée dans toutes les directions autour de son centre. Une boule de feu pourrait se propager comme un projectile, puis appliquer un effet dans une sphère centrée sur le point d'impact.

## Interactions à explorer en priorité

| Ordre proposé | Combinaison à explorer | Ce qu'on veut vérifier |
|---|---|---|
| 1 | AoE cylindrique posée au sol + dégâts + déclenchement retardé | Peut-on couper une trajectoire tout en laissant plusieurs réponses ? Tester le bord du cylindre, un joueur légèrement surélevé et le passage au-dessus avec un saut chargé. |
| 2 | Effet de poussée + application à courte portée | Peut-on recréer de l'espace au contact ? Un changement d'angle ou de timing permet-il d'éviter la poussée ? |
| 3 | Déplacement du lanceur + dégâts au contact | Peut-on exploiter une ouverture à la limite de la portée ? L'adversaire peut-il faire rater l'approche et profiter du temps de récupération ? |
| 4 | Réduction temporaire des dégâts + condition de direction | La défense crée-t-elle un choix entre tenir sa position et se décaler ? La direction protégée se lit-elle pendant l'échange ? |

## Pistes à reprendre ensuite

- **Propagation en cloche.** Tester une trajectoire qui passe au-dessus d'un couvert et laisse un signal lisible à son point d'arrivée.
- **Augmentation temporaire de la vitesse.** Reprendre cette idée quand on aura une situation où tenir une allure plus élevée pendant plusieurs secondes offre un choix de déplacement distinct.

## Techniques de référence

Naruto donne le point de départ pour les techniques de Shura. Chaque référence définit une action à reproduire en jeu. Le prototype ajoute les mécaniques nécessaires à cette action pour pouvoir vérifier son déroulement entier dans l'arène.

### Techniques de base

- **Leurre illusoire.** Créer un seul double qui avance en ligne droite et se dissipe au premier impact. Il sert à attirer un tir ou à détourner le regard pendant une approche. [Épreuve de clonage, Naruto chapitre 1](https://www.viz.com/shonenjump/naruto-chapter-1/chapter/3529)
- **Substitution.** Armer une défense brève. Si un coup arrive pendant la fenêtre, un leurre reste au point d'impact et le joueur se décale vers un espace libre à proximité. [Test des clochettes, Naruto chapitre 5](https://www.viz.com/shonenjump/naruto-chapter-5/chapter/3533)
- **Boule de feu.** Préparer un gros projectile visible qui avance droit devant et explose au premier contact. Elle donne à l'adversaire un choix immédiat entre quitter sa trajectoire et passer derrière un couvert. [Premier jutsu enseigné à Sasuke par son père, Naruto épisode 130](https://naruto-official.com/en/anime/naruto1/list/01_354)
- **Camouflage.** Prendre brièvement l'apparence d'un objet courant de l'arène. Le camouflage se dissipe quand le joueur se déplace ou attaque. [Transformation lors du combat contre Zabuza](https://naruto-official.com/en/news/01_1282)
- **Course sur paroi.** Faire quelques pas sur une surface verticale pour prendre de la hauteur, puis en sauter. [Exercice de marche sur les arbres avec Kakashi](https://naruto-official.com/en/news/01_1903)

Les 22 prototypes de cette section sont accessibles dans le catalogue de l'arène. Les [commandes et emplacements](GAME_DESIGN.md#techniques-de-référence-jouables) détaillent comment les essayer.

#### Dix autres techniques de base

- **Lancer rapide.** Lancer un petit projectile dès l’appui. Dans un duel, il sert à faire réagir l’adversaire pendant la préparation d’un sort plus visible. [Les outils ninja dans Naruto](https://naruto-official.com/en/news/01_1429)
- **Fil d’entrave.** Poser un fil visible entre deux points du décor. Le premier joueur qui le traverse est brièvement ralenti, et un saut permet de le franchir. [Sasuke contre Orochimaru](https://www.youtube.com/watch?v=MwJUK2JtSgw)
- **Sceau explosif.** Lancer un sceau qui se fixe à la première surface touchée. Un signal précède la détonation et indique où s’écarter. [Piège de Shikamaru, chapitre 338](https://www.viz.com/shonenjump/naruto-chapter-338/chapter/4503)
- **Écran de brume.** Former un nuage entre les deux joueurs. Chacun peut s’en servir pour rompre le contact visuel ou changer de côté. [Zabuza, épisode 7](https://naruto-official.com/en/anime/naruto1/list/01_231)
- **Rafale de vent.** Projeter un front large et court qui disperse les petits projectiles venant de face. Le joueur choisit la direction à couvrir. [Le style de vent de Temari](https://www.youtube.com/watch?v=qigwMrLnBAQ)
- **Balayage bas.** Faucher les adversaires au sol dans un arc court. Une cible qui saute au bon moment passe au-dessus. [Rock Lee et le balayage de la Feuille](https://naruto-official.com/en/news/01_1489)
- **Bulle d’eau.** Retenir la cible touchée au contact tant que le lanceur maintient la technique. Un déplacement ou une interruption du lanceur libère la cible. [Prison d’eau de Zabuza](https://naruto-official.com/en/news/01_1903)
- **Onde sonore.** Émettre une courte impulsion autour de soi qui coupe les techniques en préparation. On voit le front arriver et on peut rester hors de sa portée. [Dosu, épisode 32](https://naruto-official.com/anime/naruto1/list/01_256)
- **Soin canalisé.** Récupérer des PV progressivement en restant sur place. Le joueur peut reprendre sa course à tout moment, et un coup met fin au soin. [L’apprentissage médical de Sakura](https://naruto-official.com/en/news/01_1743)
- **Marionnette de combat.** Poser une marionnette, puis réactiver la technique pour frapper une fois depuis sa position. L’adversaire doit surveiller deux angles. [Kankurō, épisode 41](https://naruto-official.com/en/anime/naruto1/list/01_265)

### Techniques avancées

1. **Percée chargée.** Le joueur prépare un coup, fonce droit devant et frappe la première cible rencontrée. La ruée et la mêlée existent déjà. Le travail porte sur le déclenchement du coup au contact, l'arrêt contre le décor et le signal de préparation. [Chidori, encyclopédie officielle Naruto](https://naruto-official.com/en/news/01_1715)
2. **Retour à une balise.** Le joueur pose un repère visible, se déplace, puis réactive la technique pour revenir au repère tant qu'il existe. L'hôte doit vérifier que la destination peut accueillir le joueur au moment du retour. [Flying Raijin, encyclopédie officielle Naruto](https://naruto-official.com/en/news/01_1709)
3. **Entrave au sol.** Un trait visible progresse sur le sol et immobilise brièvement le premier adversaire qu'il atteint. Le déplacement du front et l'immobilisation existent déjà. L'essai doit vérifier qu'un pas de côté ou un saut permet d'éviter le trait. [Possession des ombres, site officiel Naruto](https://naruto-official.com/en/news/01_1910)
4. **Défense réactive.** Le joueur arme une protection brève. Un impact déclenche une plaque visible dans la direction d'où vient le coup et absorbe une partie de ses dégâts. L'essai porte sur la réaction au contact et sa lecture par les deux joueurs. [Défense de Gaara, site officiel Naruto](https://naruto-official.com/en/news/01_1555)
5. **Nuée dirigée.** Le lanceur fait glisser une nuée persistante dans l'arène. Elle blesse par impulsions sur son passage. L'essai porte sur le déplacement d'un volume actif et sur la lisibilité de son contour. [Senbonzakura, glossaire officiel de Bleach](https://bleach-anime.com/keyword/)
6. **Permutation.** Le lanceur échange sa position avec une balise ou un leurre qu'il vise. L'échange doit réussir intégralement ou laisser les deux positions intactes si une destination est bloquée. [Boogie Woogie, récapitulatif officiel Crunchyroll](https://www.crunchyroll.com/id/news/features/2023/12/11/jujutsu-kaisen-shibuya-incident-arc-episode-20-recap)
7. **Déviation de projectile.** Une défense brève change la trajectoire d'un projectile au contact et le renvoie dans la direction du regard. L'essai doit vérifier qu'un tir dévié reste visible et peut atteindre une nouvelle cible. [Sortilège du Bouclier, encyclopédie officielle Harry Potter](https://www.harrypotter.com/fact-file/spells/the-shield-charm)

## Premiers essais de builds

Ouvrir **B**, puis équiper **Courte portée** avec **6** ou **Longue portée** avec **7**. Les deux builds ont en commun le projectile direct (**1**) et le coup frontal (**2**).

| Build | Emplacements 3 à 5 | Question pendant l'échange |
|---|---|---|
| Courte portée | Ruée, parade, balayage | La ruée permet-elle de trouver assez de temps au contact pour placer une frappe ? |
| Longue portée | Entrave, renforcement, explosion de repoussement | Peut-on retarder l'approche, puis recréer de l'espace si elle réussit ? |

1. Commencer à environ dix mètres avec une ligne de vue dégagée. Observer ce que l'entrave change à l'approche et comment la ruée permet de répondre.
2. Repartir au contact. Observer si la parade ou le renforcement changent la décision de rester, et si le repoussement permet de reprendre une distance utile.
3. Échanger les builds et répéter les deux départs. Relever la technique qui change la distance et les réponses que l'autre joueur peut encore tenter.
