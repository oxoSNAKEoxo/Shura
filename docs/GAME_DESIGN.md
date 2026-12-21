# Shura — Inventaire du prototype jouable

Les valeurs ci-dessous sont les réglages actuels de la scène d'essai et de son prefab joueur.

## Session et caméra

- **Scène d'essai** — [multiplayer-practice.scene](../Assets/scenes/multiplayer-practice.scene). Session privée à deux joueurs, avec deux points de départ, des repères de distance au sol et un bloc servant de couvert ou de plateforme.
- **Caméra** — troisième personne centrée par défaut. **C** bascule entre la troisième et la première personne.
- **Vie** — chaque joueur commence à **100 PV**. La barre de vie personnelle est en bas à gauche. À 0 PV, le joueur perd ses commandes de déplacement et réapparaît après **2 s** avec 100 PV. L'autre joueur conserve ses PV. L'hôte confirme les impacts et applique les dégâts.

## Déplacements

| Action | Commande | Comportement actuel |
|---|---|---|
| Course | Touches directionnelles, configurées sur **W A S D** | Allure par défaut de **225 unités/s**, soit environ 5,7 m/s. |
| Sprint | Maintenir **Maj** en se déplaçant au sol | **350 unités/s**, soit environ 8,9 m/s. Les attaques, l'accroupissement et les interactions sont bloqués. Un saut coupe le sprint. Relâcher puis réappuyer sur Maj permet de le reprendre au sol. |
| Accroupissement | Maintenir **Ctrl** | Le personnage s'accroupit. Cette commande sert aussi à préparer le saut chargé. |
| Saut normal | **Espace** | Saut disponible au sol, y compris depuis le sprint. |
| Saut chargé | Maintenir **Ctrl + Espace**, puis relâcher **Espace** | Saut surtout vertical, commun à tous les personnages. Jauge au-dessus de la vie et charge maximale en **0,9 s**. Relâcher Ctrl seul pendant la charge l'annule. Le personnage tente de se redresser avant le décollage et garde sa posture pendant le vol. |
| Ruée | **X** au sol | Suit la direction du déplacement ou part droit devant à l'arrêt. Jusqu'à **8,6 m en 0,14 s**, avec **1,6 s** entre deux déclenchements. Le décor et les autres joueurs peuvent l'arrêter. Une amorce de pas et une traînée rendent le départ visible. Le joueur reste touchable et ses attaques sont bloquées pendant la ruée. |

## Attaques

Les raccourcis de ces deux attaques sont disponibles lorsqu'elles sont équipées dans le build.

| Technique | Commande | Réglages et comportement |
|---|---|---|
| Projectile direct | **Clic gauche** | **20 PV**, **0,40 s** de charge et **1,3 s** entre deux tirs. Vitesse de **850 unités/s** et portée maximale de **1 500 unités** (38,1 m). Le rayon au centre de l'écran fixe le point visé au clic. Le projectile part du personnage vers ce point et heurte les obstacles sur son trajet. Sphère jaune en charge, projectile bleu à traînée cyan, impact rose sur un joueur et jaune pâle sur le décor. |
| Attaque de mêlée | **Clic droit** | **35 PV**, **0,25 s** de préparation et **0,8 s** entre deux coups. Secteur frontal de **96 unités** de portée (2,44 m) et de **96°** d'ouverture. Le balayage peut toucher le bord du volume de collision adverse. Le décor peut bloquer le coup. L'arc violet devient rose lorsque le coup touche. |

Passer en sprint ou en ruée annule une attaque encore en préparation.

## Catalogue d'essai

**B** ouvre l'éditeur de build. Choisis l'un des **cinq emplacements**, puis un mode d'application et une technique. Les chiffres indiqués et la souris permettent de naviguer. Les boutons **Précédente** et **Suivante** changent de page, comme les boutons latéraux de la souris. **0** vide l'emplacement choisi. Équiper une technique déjà présente permute les deux emplacements.

En combat, les touches **1 à 5** lancent directement les techniques équipées. Chaque emplacement affiche le nom de la technique, son état prêt ou le temps de recharge restant. Les techniques rechargent indépendamment. Chaque joueur conserve son build après une réapparition et ses techniques redeviennent disponibles.

Le build de départ contient **Projectile direct**, **Coup frontal**, **Ruée**, **Parade** et **Explosion de repoussement**. Le clic gauche, le clic droit et **X** restent des raccourcis pour les trois premières techniques lorsqu'elles sont équipées. Le **saut chargé** est une action commune accessible avec **Ctrl + Espace**.

À l'ouverture du menu **B**, **6** équipe le build d'essai **Courte portée** et **7** équipe **Longue portée**. Tu peux aussi cliquer sur le build voulu. Ce choix remplace les cinq emplacements. Les techniques déjà en recharge conservent leur délai.

Les variantes sont aussi décrites par application, déclenchement et effet dans le [document de composition des techniques](TECHNIQUES.md).

| Mode d'application | Techniques dans l'ordre du menu |
|---|---|
| **1 · Zone d'effet** | Explosion, zone posée, onde, explosion de repoussement, explosion de repoussement et dégâts. |
| **2 · Projectile** | Projectile direct, projectile en cloche. |
| **3 · Mêlée** | Coup frontal, balayage, enchaînement. |
| **4 · Sur soi** | Saut chargé, ruée, boost de vitesse, garde, parade, protection absorbante, soin, renforcement, dissipation. |
| **5 · Rayon ciblé** | Tir instantané, déplacement forcé, entrave, interruption. |
| **6 · Placement dans le décor** | Obstacle temporaire, piège, objet actif. |

Les techniques de référence s'ajoutent aux variantes ci-dessus. Les trois explosions historiques ont un rayon de **125 unités**. La zone posée est un cylindre de **130 unités** de rayon et **98 unités** de haut, avec un délai de **0,65 s**.

La technique sélectionnée, les états en cours et les messages de recharge s'affichent en bas à droite.

Les zones de dégâts touchent tous les joueurs dont le volume de collision recoupe la zone au déclenchement, y compris leur lanceur. Cette règle s'applique aussi aux explosions, aux ondes, aux pièges et aux impulsions de l'objet actif.

Les deux explosions de repoussement utilisent la même sphère et écartent du centre tous les personnages touchés, lanceur compris. La variante **4** applique la poussée seule. La variante **5** y ajoute **28 dégâts** avant les défenses. Les deux affichent **« Repoussé »** sur les personnages déplacés.

## Techniques de référence jouables

Les numéros ci-dessous sont ceux du catalogue, après avoir choisi l'emplacement à modifier. En jeu, le fil, la balise, la marionnette et la nuée affichent **Réactiver** quand leur deuxième action est disponible.

| Technique | Mode · page · numéro | Prise en main |
|---|---|---|
| Leurre illusoire | Décor · 1 · 4 | Envoie un double droit devant. Un tir direct, un rayon ou un coup de mêlée peut le dissiper. |
| Substitution | Sur soi · 2 · 1 | Ouvre une fenêtre de **0,65 s**. Si un coup inflige des dégâts et qu'un espace est libre, décale le personnage et laisse un double. |
| Boule de feu | Projectile · 1 · 3 | Charge, avance dans la direction visée et explose au premier contact. |
| Camouflage | Sur soi · 2 · 2 | Prend l'apparence d'une caisse. Bouger, attaquer ou subir des dégâts dissipe le camouflage. |
| Course sur paroi | Sur soi · 2 · 3 | Vise une paroi proche. Le personnage s'en rapproche, monte, puis bondit vers l'extérieur. |
| Lancer rapide | Projectile · 1 · 4 | Lance un petit projectile sans préparation. |
| Fil d'entrave | Décor · 1 · 5 | Vise le sol deux fois pour poser les extrémités. Le premier personnage qui traverse le fil au sol est ralenti. |
| Sceau explosif | Projectile · 1 · 5 | Tire vers le décor. Le sceau se fixe au premier contact et indique sa zone avant la détonation. |
| Écran de brume | Zone d'effet · 1 · 6 | Vise le sol pour poser un nuage temporaire qui masque la vue et les indications au-dessus des personnages. |
| Rafale de vent | Zone d'effet · 1 · 7 | Envoie un front droit devant qui disperse les petits tirs venant en sens inverse. |
| Balayage bas | Mêlée · 1 · 4 | Frappe près du sol. Une cible touchée perd brièvement sa mobilité. Un saut peut éviter le coup. |
| Bulle d'eau | Mêlée · 1 · 5 | Vise une cible proche. Le lanceur maintient la bulle en restant sur place. Un déplacement, une interruption ou une dissipation libère la cible. |
| Onde sonore | Zone d'effet · 1 · 8 | Interrompt la préparation des techniques au passage de l'anneau. |
| Soin canalisé | Sur soi · 2 · 4 | Récupère des PV par impulsions. Bouger, attaquer ou subir des dégâts interrompt le soin. |
| Marionnette de combat | Décor · 1 · 6 | Pose-la au sol. Réactive la technique en visant une cible proche de la marionnette pour frapper depuis sa position. |
| Percée chargée | Mêlée · 1 · 6 | Prépare un coup, fonce droit devant et frappe le premier personnage rencontré. Un obstacle arrête la percée. |
| Retour à une balise | Décor · 1 · 7 | Pose un repère au sol, puis réactive la technique pour y revenir si la destination est libre. |
| Entrave au sol | Zone d'effet · 1 · 9 | Envoie un trait au sol qui immobilise le premier adversaire touché. Un saut ou un pas de côté permet de l'éviter. |
| Défense réactive | Sur soi · 2 · 5 | Arme une protection. Le premier coup reçu pendant **1,2 s** fait apparaître une plaque du côté de l'impact et subit une réduction de moitié. |
| Nuée dirigée | Zone d'effet · 2 · 1 | Vise le sol pour diriger la nuée, qui blesse par impulsions. Réactive la technique pour lui donner une seconde destination. |
| Permutation | Rayon ciblé · 1 · 5 | Vise un leurre ou une balise visible. Les positions s'échangent si la destination peut accueillir le joueur. |
| Déviation de projectile | Sur soi · 2 · 6 | Ouvre une fenêtre de **0,65 s**. Au contact, le projectile repart dans la direction du regard du défenseur. |

## Personnages d'entraînement

Les trois personnages sont présents dès le lancement de l'arène, même en solo. Leur nom apparaît au-dessus de leur tête. Ils peuvent tous subir des dégâts et des contrôles. Après un KO, ils reviennent à leur point de départ avec 100 PV au bout de 2 s.

| Personnage | Emplacement et comportement | Techniques à essayer |
|---|---|---|
| Mannequin | À l'ouest du bloc central. Il reste sur place et peut être repoussé ou attiré. | Déplacement forcé, visée et dégâts. |
| Patrouilleur | Il fait des allers-retours le long du bord sud. | Équiper l'entrave avec **B → emplacement → 5 → 3**. Maintenir **Alt** en lançant l'entrave pour immobiliser. |
| Attaquant | À l'est du bloc. Il attaque à portée et en ligne de vue, avec un coup de mêlée de près. À quelques mètres, il alterne un tir de dégâts et un projectile violet qui ralentit pendant 4 s. | Garde, parade, protection et interruption. Équiper la dissipation avec **B → emplacement → 4 → 9** et la lancer après un impact violet. |

Pour essayer la parade, approche-toi de l'attaquant et appuie sur la touche de son emplacement (**4** dans le build de départ) quand tu vois l'arc violet. Un impact paré devient bleu et affiche **Paré**. Si aucun coup ne touche pendant la fenêtre, le personnage affiche **Parade expirée**.

## Retours de combat

Les deux joueurs voient au-dessus du personnage concerné les PV réellement perdus ou récupérés ainsi que les confirmations de parade, de protection et de contrôle. Une perte de PV provoque aussi un bref flash rouge sur le personnage. Les effets actifs, comme le ralentissement ou la protection absorbante, restent affichés pendant leur durée. Les dernières confirmations personnelles apparaissent au-dessus de la barre de vie, y compris en première personne.

Le [prefab du joueur](../Assets/prefabs/practice-player.prefab) contient les réglages du contrôleur et des techniques. La [feuille de route](ROADMAP.md) donne l'ordre des prochains prototypes.
