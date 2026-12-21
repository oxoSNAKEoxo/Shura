# Shura — Composition des techniques

Chaque technique associe une **application**, un **déclenchement** et un ou plusieurs **effets**. Un même effet peut être appliqué par des techniques très différentes. Une explosion peut repousser, infliger des dégâts ou faire les deux.

| Élément | Question | Exemples |
|---|---|---|
| **Application** | Comment et où trouve-t-on les destinataires de l'effet ? | Sur soi, sur le premier personnage atteint par un rayon, au contact d'un projectile, dans un cylindre posé au sol. |
| **Déclenchement** | À quel moment applique-t-on l'effet ? | À la commande, après une préparation, à l'impact, après un délai, à l'entrée dans une zone ou à chaque impulsion. |
| **Effet** | Qu'est-ce qui change chez le destinataire ou dans le décor ? | Perte ou récupération de PV, poussée, ralentissement, fenêtre de parade, apparition d'un obstacle. |

## Modifier une technique

Pour régler un effet en cours d’édition, ouvre son prefab et clique sur **Aperçu VFX** dans sa vue 3D. L’animation occupe cette vue et tu continues à sélectionner les couches et à modifier leurs réglages dans la hiérarchie et l’inspecteur. Choisis une séquence, mets-la en pause et avance ou recule d’une image. Utilise **Isoler / tout** pour comparer la couche sélectionnée à l’assemblage. Les changements apportés dans l’inspecteur rejouent la séquence au même instant. **Revenir à la vue 3D** rétablit la vue d’édition.

Le Jet d’eau expose sa courbe de charge et son diamètre sur le composant **Présentation de projectile**. Ajoute les traînées sous **Vol et traînée**. Elles suivent le projectile et leurs particules se dissipent après le contact. Pour supprimer une couche dès la fin du vol, ajoute **Fin de la couche VFX** à cette instance et active son option de retrait. Le prefab `water-jet-double.prefab` montre deux traînées liées au même maître, avec des décalages et des durées différents. Pour l’essayer en combat, assigne-le à **Variante visuelle du Jet d’eau** sur le composant `TechniqueCaster` du lanceur. VFX Review le découvre sous Eau après actualisation du catalogue.

Pour régler les visuels des 15 sorts élémentaires, ouvre leur prefab dans l’Asset Browser de s&box. Chaque prefab est rangé dans `Assets/vfx/<élément>/spells/`. Déplie une étape dans la hiérarchie pour voir ses instances liées. Par exemple, **Mur de feu → Rideau de flammes** contient des colonnes hautes et basses issues du même maître, puis un liseré au sol. **Franchissement** contient le prefab d’impact séparé.

| Feu | Foudre | Eau |
| --- | --- | --- |
| [Boule de feu](../Assets/vfx/fire/spells/fireball.prefab) | [Trait de foudre](../Assets/vfx/lightning/spells/lightning-bolt.prefab) | [Jet d’eau](../Assets/vfx/water/spells/water-jet.prefab) |
| [Frappe de braise](../Assets/vfx/fire/spells/ember-strike.prefab) | [Garde d’étincelles](../Assets/vfx/lightning/spells/lightning-guard.prefab) | [Voile d’eau](../Assets/vfx/water/spells/water-veil.prefab) |
| [Sceau explosif](../Assets/vfx/fire/spells/explosive-seal.prefab) | [Percée foudroyante](../Assets/vfx/lightning/spells/lightning-thrust.prefab) | [Bulle d’eau](../Assets/vfx/water/spells/water-prison.prefab) |
| [Souffle du dragon](../Assets/vfx/fire/spells/dragon-breath.prefab) | [Balayage foudroyant](../Assets/vfx/lightning/spells/lightning-sweep.prefab) | [Vague de ressac](../Assets/vfx/water/spells/water-surge.prefab) |
| [Mur de feu](../Assets/vfx/fire/spells/fire-wall.prefab) | [Mur de foudre](../Assets/vfx/lightning/spells/lightning-wall.prefab) | [Mur d’eau](../Assets/vfx/water/spells/water-wall.prefab) |

Pour ajuster uniquement un sort, sélectionne l’instance dans son assemblage et modifie ses propriétés dans l’inspecteur. Pour corriger une brique partout où elle est utilisée, ouvre son prefab maître et modifie la propriété à la source. Une surcharge locale garde sa valeur jusqu’à ce que tu la réinitialises. Les étapes gèrent le passage d’un événement à l’autre, et le composant de présentation positionne les briques mobiles ou trace leur trajectoire.

Pour revoir les ressources enregistrées dans le catalogue, ouvre **VFX Review → Sorts**, puis sélectionne l’étape. **Assemblage** montre toutes les briques de l’étape. Les autres boutons isolent chaque instance et les émetteurs des assemblages imbriqués. Le jeu et la revue chargent les mêmes instances.

## Modifier les règles de jeu

Pour un sort élémentaire, commence dans le fichier qui porte son nom sous `Code/Techniques/Definitions`. La définition contient son temps de recharge, son point d’entrée et le champ `VisualPrefab`. Le jeu et les outils d’aperçu lisent ce même champ. Par exemple, `WaterJet.cs` donne les paramètres de lancement et le chemin de son prefab. Dans ce prefab, les étapes organisent les couches, et **Présentation de projectile** règle le diamètre et la croissance pendant la charge.

Pour changer le comportement d’une couche, suis son composant depuis le prefab jusqu’à `Code/Vfx`. Pour changer la réaction d’un effet aux événements du combat, suis le lecteur sous `Code/Vfx` ou dans le fichier partiel `.Vfx.cs` du composant de gameplay. Les séquences d’aperçu se trouvent dans `VfxReviewCatalog.cs`. La phase affichée pour chaque séquence se lit à côté de sa déclaration.

Les autres techniques partent aussi de leur fichier sous `Code/Techniques/Definitions`. Lis `Execute` pour savoir ce qui se passe au lancement, puis le profil transmis dans cette méthode.

| Si tu veux modifier… | Cherche dans la définition |
|---|---|
| Un tir ou un lancer | Le profil de lancement pour la vitesse et les dégâts, puis les couleurs, la taille et la traînée dans son profil visuel. Le Projectile en cloche contient aussi le profil de son impact. |
| Un trait instantané | Le profil de marqueur passé à `DrawLink`. Il définit la durée, la teinte et l’épaisseur du trait. |
| Une explosion, une zone ou un piège | `FieldProfile` pour le rayon, le délai et les dégâts. `Appearance` donne le style du marqueur et peut attacher un visuel au lancement. |
| Un leurre, une nuée ou un objet posé | `ObjectProfile` pour la durée et les paramètres de l’objet. Suis `Model`, `Line` ou `AttachVisuals` pour trouver le modèle, le contour ou le code qui produit son apparence. |

Les lignes, volumes et modèles génériques sont dessinés dans `TechniqueField.Vfx.cs` et `TechniqueObject.Vfx.cs`. Pour les murs et défenses élémentaires, `ElementalZone.Vfx.cs` et `ElementalDefense.Vfx.cs` contiennent les lecteurs. Le profil de chaque sort désigne explicitement la technique dont ils doivent lire le prefab.

Les attaques de mêlée déclarent leur apparence dans `MeleeProfile`. Le Balayage foudroyant indique aussi le visuel employé pour la charge, le croissant et le contact. Les deux Percées ont chacune leur `ThrustProfile` dans leur définition. Le profil y réunit la préparation, la distance, la vitesse, les dégâts et le marqueur. Pour le Souffle du dragon, modifie la portée, le cône et les impulsions dans `DragonBreath.cs`, puis les couches de flammes dans son prefab. `ExplosiveSeal.cs` contient à la fois les paramètres du piège et les réglages du glyphe, de la lueur et de l’impact.

Pour les techniques qui affichent un état ou un message, le profil ou la méthode d’exécution indique le libellé et le type de retour. `CombatFeedback.cs` gère leur rendu partagé. Les raccourcis de Ruée et de Saut chargé portent leurs réglages dans la partie `PlayerMovement` de leur propre fichier.

Chaque technique a son fichier dans [Code/Techniques/Definitions](../Code/Techniques/Definitions). Ouvre [Heal.cs](../Code/Techniques/Definitions/Heal.cs) pour un effet immédiat, [Fireball.cs](../Code/Techniques/Definitions/Fireball.cs) pour un projectile avec effets de vol et d’impact, ou [RecallMark.cs](../Code/Techniques/Definitions/RecallMark.cs) pour une technique à deux activations. Ces fichiers associent les règles de jeu aux retours visuels et sonores. Les ressources d’effets référencées restent dans `Assets/vfx`.

Pour ajouter une technique, attribue-lui une nouvelle valeur dans [TechniqueId.cs](../Code/Techniques/TechniqueId.cs), écris sa définition puis enregistre-la par identifiant dans [TechniqueCatalog.cs](../Code/Techniques/TechniqueCatalog.cs). C’est aussi dans le catalogue que tu choisis sa catégorie dans le menu. Garde les valeurs déjà attribuées, car les emplacements équipés les utilisent sur le réseau.

## Dériver une variante

Une technique qui reprend un projectile existant peut créer son profil avec une expression `with`. Dans cet exemple, le rayon de collision du projectile et le rayon de l’explosion varient indépendamment. Le contour visible à l’impact suit le rayon d’explosion.

```csharp
internal static readonly ProjectileProfile LargeFireball = FireballProjectile with
{
	CollisionRadius = 24f,
	ImpactLifetime = 0.6f,
	Explosion = FireballProjectile.Explosion with { Radius = 180f }
};
```

Dans la définition de la variante, indique `Projectile: LargeFireball`. Le catalogue et le lanceur utilisent son identifiant pour retrouver ce profil. Les réglages de zone, de frappe et d’objet sont réutilisables de la même façon dans les fichiers qui déclarent un `FieldProfile`, un `MeleeProfile` ou un `ObjectProfile`.

## Application

Le **ciblage** fixe le point de départ de la technique. Le joueur peut viser une direction, un personnage ou un point dans le décor. L'application détermine ensuite qui reçoit l'effet, à partir du trajet, du point de contact ou de la zone. Une technique sur soi désigne directement le lanceur. Les règles de cible précisent ensuite qui est éligible. Dans le prototype, une zone de dégâts peut aussi toucher son lanceur.

- **Application directe** — sur soi ou sur une cible visée. Un rayon peut vérifier qui est atteint et si le décor bloque le trajet.
- **Projectile** — direct ou en cloche. Son impact peut appliquer un effet à la cible touchée ou placer une autre application au point de contact.
- **Mêlée** — secteur frontal étroit ou balayage plus large. Un enchaînement peut répéter l'application avec un timing différent pour chaque frappe.
- **Zone d'effet** — une explosion touche autour d'un point d'un seul coup. Une zone posée reste ancrée dans le décor, tandis qu'une aura suit un personnage. Une onde atteint les cibles au passage de son front. Le volume peut être une sphère, un cylindre de hauteur réglable, un secteur ou une bande.
- **Objet placé** — un piège ou un émetteur sert de point de départ à une application. Son volume et ses conditions de déclenchement se règlent séparément.

## Déclenchement

La **préparation** précède le lancement. Un **délai** peut commencer ensuite, par exemple quand la zone est posée. Un impact, une entrée dans un volume ou une impulsion périodique peuvent également déclencher une application.

La durée d'un effet se règle à part. Une explosion peut appliquer une seule fois un ralentissement de deux secondes. Une parade s'active sur soi à la commande, puis attend un coup admissible pendant sa fenêtre. Ce second événement consomme l'état de parade et annule les dégâts.

## Effets

| Famille d'effets | Exemples |
|---|---|
| **Vie** | Infliger des dégâts, rendre des PV en une fois ou progressivement. |
| **Contrôle** | Repousser, attirer, ralentir, immobiliser, interrompre une action en préparation. |
| **Défense et renforcement** | Réduire les dégâts venant de face avec la garde, ouvrir une fenêtre de parade, donner une réserve absorbante, augmenter temporairement la résistance. |
| **Dissipation** | Retirer un effet actif, comme une entrave. |
| **Déplacement** | Donner une impulsion verticale, lancer une ruée ou augmenter temporairement la vitesse. |
| **Terrain** | Créer temporairement un couvert ou fermer un passage avec un obstacle. |

La parade, la garde, le soin et le renforcement du prototype s'appliquent au lanceur. Le soin pourrait aussi être appliqué par une zone, selon ses règles de cible. Une poussée et des dégâts peuvent être appliqués ensemble à chaque cible d'une même explosion.

## Variantes du prototype

Les raccourcis et les réglages jouables figurent dans l'[inventaire du prototype](GAME_DESIGN.md).

| Variante actuelle | Application | Déclenchement | Effet |
|---|---|---|---|
| Explosion | Sphère centrée sur le point visé | À la commande | Dégâts |
| Zone posée | Cylindre posé au sol | Après un délai | Dégâts |
| Onde | Front annulaire centré sur le point de départ | Au passage de l'onde | Dégâts |
| Tir instantané | Rayon vers le point visé | Immédiat | Dégâts |
| Projectile direct | Projectile sur une trajectoire directe | À l'impact après charge | Dégâts |
| Projectile en cloche | Projectile en cloche, puis explosion | À l'impact | Dégâts de zone |
| Coup frontal | Secteur frontal court | Après préparation | Dégâts |
| Balayage | Secteur frontal large | Après préparation | Dégâts |
| Enchaînement | Trois frappes au contact | À chaque frappe | Dégâts |
| Saut chargé | Sur soi | Au relâchement après charge | Impulsion verticale |
| Ruée | Sur soi | À la commande | Déplacement rapide |
| Boost de vitesse | Sur soi | À la commande | Vitesse accrue temporairement |
| Garde | Sur soi | À la commande, puis sur les coups de face pendant la fenêtre | Réduction des dégâts |
| Parade | Sur soi | À la commande, puis au premier coup infligeant des dégâts dans la fenêtre | Annulation du coup |
| Protection absorbante | Sur soi | À la commande, puis lorsque des dégâts arrivent | Réserve qui absorbe les dégâts |
| Déplacement forcé | Cible visée par rayon | À la commande | Poussée ou attraction |
| Entrave | Cible visée par rayon | À la commande | Ralentissement ou immobilisation |
| Interruption | Cible visée par rayon | Si la cible prépare une action interruptible | Annulation de la préparation |
| Soin | Sur soi | À la commande | Récupération de PV |
| Renforcement | Sur soi | À la commande | Réduction temporaire des dégâts reçus |
| Dissipation | Sur soi | À la commande | Retrait du ralentissement et de l'immobilisation |
| Obstacle temporaire | Sur un point valide du décor | Au placement | Création d'un couvert temporaire |
| Piège | Zone autour d'un piège posé | Lorsqu'un joueur occupe la zone après armement | Dégâts |
| Objet actif | Zone autour d'un émetteur posé | À chaque impulsion | Dégâts |
| Explosion de repoussement | Sphère centrée sur le point visé | À la commande | Poussée depuis le centre |
| Explosion de repoussement et dégâts | Même sphère | À la commande | Dégâts et poussée depuis le centre |

## Combinaisons à essayer

Les [techniques de référence jouables](GAME_DESIGN.md#techniques-de-référence-jouables) complètent cet inventaire. Elles comprennent notamment des sorts qui se réactivent pour exploiter un objet déjà posé et des défenses qui se déclenchent à l'impact.

- **Projectile en cloche + explosion à l'impact + dégâts et ralentissement** — atteindre une zone derrière un couvert et gêner la sortie des cibles touchées.
- **Cylindre au sol + soin à chaque impulsion** — créer un endroit où récupérer pendant quelques secondes.

La [feuille de route](ROADMAP.md) décrit l'essai des explosions de repoussement dans l'arène.

## Premières natures élémentaires

Proposition de travail pour le premier lot. Chaque personnage choisit une nature parmi **Feu**, **Foudre** et **Eau**. Son build de cinq emplacements combine les techniques de sa nature et les techniques communes disponibles. Le saut normal et le saut chargé restent des actions communes. La nature détermine les sorts accessibles. Le mode d'application sert toujours à les organiser dans le catalogue.

### Premier lot proposé

| Rôle | Feu · Pression à distance | Foudre · Engagement au corps à corps | Eau · Contrôle de l'espace |
|---|---|---|---|
| **Projectile** | **Boule de feu**. Projectile chargé qui explose au contact. Prototype existant. | **Trait de foudre**. Tir rapide et étroit. Variante du Projectile direct. | **Jet d'eau**. Projectile large et plus lent. Variante du Projectile direct. |
| **Protection ou renfort** | **Frappe de braise**. Arme la prochaine frappe de mêlée pendant 4 s. | **Garde d'étincelles**. Une décharge marque le premier coup frontal bloqué. Variante de la Défense réactive. | **Voile d'eau**. Enveloppe le lanceur et absorbe une réserve de dégâts. Variante de la Protection absorbante. |
| **Signature** | **Sceau explosif**. S'attache au décor et annonce sa détonation pour déloger un joueur à couvert. Prototype existant. | **Percée foudroyante**. Charge puis frappe le premier personnage rencontré pendant la ruée. Variante de la Percée chargée. | **Bulle d'eau**. Retient une cible proche tant que le lanceur maintient le sort. Prototype existant. |
| **Autre option** | **Tir en cloche**. Passe au-dessus d'un couvert et explose à l'impact. Prototype existant à habiller. | **Balayage foudroyant**. Frappe dans un secteur devant soi. Variante du Balayage. | **Vague de ressac**. Repousse au passage du front. Combine la propagation de l'Onde et l'effet de poussée de l'Explosion de repoussement. |
| **Mur élémentaire** | **Mur de feu**. Inflige des dégâts. | **Mur de foudre**. Inflige des dégâts. | **Mur d'eau**. Ralentit les personnages. |

Une protection ou un renfort, un projectile et une technique de spécialité suffisent pour composer un premier build d'essai avec deux outils communs. Chaque nature offre aussi un mur pour tenir un passage.

### Description visuelle des quinze sorts

Les dimensions sont des gabarits de travail. Pour les techniques reprises du prototype, elles partent du volume ou de la trajectoire existante. Le noyau, le front ou le contour indique la zone active. Les traînées, les braises et les éclaboussures accompagnent le mouvement et s'estompent après le passage.

#### Feu

| Sort | Apparence et déroulement | Gabarit de départ |
|---|---|---|
| Boule de feu | Un noyau incandescent se forme devant la main. En vol, les flammes s'étirent vers l'arrière et laissent des braises et de la fumée. À l'impact, un anneau s'élargit jusqu'au bord de l'explosion. | Noyau d'environ **0,9 m de diamètre**. Explosion d'environ **3,1 m de rayon**. |
| Frappe de braise | Un état signale que le prochain coup de mêlée est chargé. Au premier contact qui inflige des dégâts, une gerbe de flammes et de braises éclate sur la cible. Un coup raté ou paré consomme la charge. | **12 dégâts supplémentaires**. Fenêtre de **4 s** et recharge de **6 s**. |
| Sceau explosif | Un petit sceau incandescent fuse jusqu'à une surface. Il s'y plaque, pulse de plus en plus vite et dessine le bord de l'explosion à venir. À la détonation, le flash cède la place à des braises courtes. | Sceau d'environ **20 cm**. Explosion d'environ **2,7 m de rayon**. |
| Tir en cloche | Une braise compacte à queue de comète monte au-dessus du couvert, puis plonge. Une lueur se resserre autour du point de chute avant le choc. L'explosion s'étale à partir de ce point. | Projectile d'environ **30 cm de diamètre**. Sommet de trajectoire environ **4,8 m au-dessus du plus haut des deux points**, départ ou arrivée. Explosion d'environ **2,9 m de rayon**. |
| Mur de feu | Un ruban chaud annonce le placement. De hautes flammes irrégulières se lèvent, avec une base dense et des braises au-dessus. Une gerbe locale marque chaque touche. | **4,5 m de long × 2,2 m de haut × 0,6 m d'épaisseur.** |

#### Foudre

| Sort | Apparence et déroulement | Gabarit de départ |
|---|---|---|
| Trait de foudre | Un éclair ramifié relie le lanceur au premier point touché. Un flash bref, des arcs et des étincelles se déploient au contact. | Trajet du rayon de combat. |
| Garde d'étincelles | De petits arcs suivent les deux poignets. Au premier coup frontal bloqué, la décharge et les étincelles s'ouvrent en éventail depuis le point de contact. | Éventail d'environ **1,2 m de large sur 1,3 m de haut**. |
| Percée foudroyante | La charge s'accumule dans la main de frappe. Le ruban suit la ruée tandis que les arcs et les étincelles restent brièvement dans son sillage. Un flash concentré marque l'arrêt au contact. | Déplacement maximal d'environ **9,3 m**. |
| Balayage foudroyant | Un arc se resserre autour du bras pendant la préparation. Le ruban électrique parcourt la portée de frappe. Une courte salve marque chaque touche. | Secteur d'environ **2,4 m de portée et 150° d'ouverture**. |
| Mur de foudre | Des arcs intermittents délimitent le rideau. Des décharges apparaissent dans le volume et des étincelles jaillissent à sa base. Une salve marque le franchissement. | **4,5 m de long × 2,2 m de haut × 0,6 m d'épaisseur.** |

#### Eau

| Sort | Apparence et déroulement | Gabarit de départ |
|---|---|---|
| Jet d'eau | Un volume d'eau se rassemble devant la main. Une masse arrondie avance avec une courte queue de gouttes. À l'impact, elle s'écrase en éventail contre la surface. | Front d'environ **0,6 m de diamètre**. |
| Voile d'eau | De l'eau remonte autour du lanceur et forme une pellicule translucide près du corps. Un coup absorbé y creuse un creux puis déclenche des rides. Le voile se déchire en lambeaux quand la réserve s'épuise. | Enveloppe d'environ **1,1 m de large sur 2 m de haut**. |
| Bulle d'eau | Un anneau monte autour de la cible et se referme au-dessus de sa tête. Des courants circulent sur la surface pendant le maintien. À la libération, la membrane cède et l'eau retombe autour des pieds. | Sphère d'environ **2,2 m de diamètre**. |
| Vague de ressac | Une lame basse et large se forme devant le lanceur. Sa crête d'écume avance avec le front qui repousse. La nappe s'aplatit après son passage. | Front d'environ **3 m de large et 0,8 m de haut**, pour une course d'essai d'environ **7 m**. |
| Mur d'eau | Une nappe translucide se lève puis retombe en continu. L'écume marque la base. Au passage, une gerbe basse s'ouvre autour des jambes et la nappe se referme derrière le personnage. | **4,5 m de long × 2,2 m de haut × 0,6 m d'épaisseur.** |

### Murs élémentaires

Les trois murs partagent une zone temporaire en bande verticale, posée au sol et orientée au placement. Pour le premier essai, la bande est traversable. Le volume matérialisé indique quand le personnage est exposé, y compris le lanceur.

#### Gabarit et apparence

Point de départ commun pour comparer les trois effets dans l'arène. Le volume mesure **176 unités de long, 88 de haut et 24 d'épaisseur**, soit environ **4,5 m × 2,2 m × 0,6 m**. La hauteur du volume de collision du joueur debout est de **72 unités**. Ce gabarit donne un mur un peu plus haut qu'un personnage, qu'on peut contourner ou tenter de franchir avec un saut chargé. Vérifier la lisibilité à hauteur de joueur, de face et de biais, ainsi que le passage au-dessus du volume.

Au placement, une bande au sol annonce les bords. Le mur apparaît ensuite en montant depuis cette bande. Les deux extrémités restent visibles tant que l'effet est actif. Les flammes, arcs et éclaboussures peuvent dépasser par petites touches, avec une limite du volume toujours identifiable.

| Mur | Silhouette et mouvement | Déclenchement proposé |
|---|---|---|
| **Feu** | Rideau dense à la base, langues de feu irrégulières qui montent et braises qui s'échappent. La base reste visible entre les touches. | Une touche de dégâts à l'entrée, puis des dégâts périodiques tant que le personnage reste dans le mur. |
| **Foudre** | Réseau ajouré d'arcs qui se reforment entre la base et la crête. Un éclair bref se concentre au point de passage. | Une décharge à l'entrée, sans dégâts périodiques pendant la même traversée. |
| **Eau** | Nappe translucide continue qui retombe, liseré d'écume au pied et éclaboussures autour des jambes au passage. La silhouette du joueur reste visible à travers la nappe. | Un ralentissement pendant la traversée. |

### Sort des prototypes actuels

| Destination proposée | Prototypes concernés |
|---|---|
| **Commun au départ** | Saut chargé, ruée, coup frontal, lancer rapide et parade. |
| **Commun à confirmer** | Course sur paroi, balayage bas et substitution. |
| **Bases du premier lot Feu** | Boule de feu, garde, sceau explosif, projectile en cloche. |
| **Bases du premier lot Foudre** | Projectile direct pour le trait, défense réactive, percée chargée et balayage. |
| **Bases du premier lot Eau** | Projectile direct pour le jet, protection absorbante, bulle d'eau, onde et explosion de repoussement. |
| **Feu plus tard** | Explosion et zone posée. Elles peuvent servir à des sorts construits autour du point d'impact ou d'une zone durable. |
| **Foudre plus tard** | Tir instantané, enchaînement, boost de vitesse, interruption et déviation de projectile. À reprendre lorsqu'un sort précis en a besoin. |
| **Eau plus tard** | Déplacement forcé, entrave et écran de brume. La brume peut donner une option de rupture de ligne de vue. |
| **En réserve** | Leurre illusoire, camouflage, fil d'entrave, rafale de vent, onde sonore, soin, soin canalisé, renforcement, dissipation, obstacle temporaire, piège, objet actif, explosion de repoussement et dégâts, marionnette de combat, retour à une balise, entrave au sol, nuée dirigée et permutation. |

### Premiers branchements visuels

- **Feu.** La Boule de feu peut reprendre le projectile Cascade et les impacts Feu présents dans le projet. Vérifier la préparation, le vol et le contact dans l'arène. [Ressources Feu](../SourceAssets/Unreal/vfx/README.md#boule-de-feu-cascade)
- **Foudre.** La Percée et le Balayage donnent deux usages distincts aux auras, impacts et traînées déjà présents. Commencer par la Percée pour montrer le départ et le contact. [Ressources Foudre](../SourceAssets/Unreal/vfx/README.md#foudre)
- **Eau.** La Bulle donne une cible concrète au premier effet de contrôle. Le projet contient un matériau d'eau et des références Niagara. Vérifier la disponibilité de la composition de la bulle au moment du branchement. [Ressources Eau](../SourceAssets/Unreal/vfx/README.md#eau-tropicale)
