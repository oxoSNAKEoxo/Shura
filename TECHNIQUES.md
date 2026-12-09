# Shura — Composition des techniques

Chaque technique associe une **application**, un **déclenchement** et un ou plusieurs **effets**. Un même effet peut être appliqué par des techniques très différentes. Une explosion peut repousser, infliger des dégâts ou faire les deux.

| Élément | Question | Exemples |
|---|---|---|
| **Application** | Comment et où trouve-t-on les destinataires de l'effet ? | Sur soi, sur le premier personnage atteint par un rayon, au contact d'un projectile, dans un cylindre posé au sol. |
| **Déclenchement** | À quel moment applique-t-on l'effet ? | À la commande, après une préparation, à l'impact, après un délai, à l'entrée dans une zone ou à chaque impulsion. |
| **Effet** | Qu'est-ce qui change chez le destinataire ou dans le décor ? | Perte ou récupération de PV, poussée, ralentissement, fenêtre de parade, apparition d'un obstacle. |

## Modifier une technique

Chaque technique a son fichier dans [Code/Techniques/Definitions](Code/Techniques/Definitions). Ouvre [Soin.cs](Code/Techniques/Definitions/Soin.cs) pour un effet immédiat, [BouleDeFeu.cs](Code/Techniques/Definitions/BouleDeFeu.cs) pour un projectile avec effets de vol et d’impact, ou [RetourABalise.cs](Code/Techniques/Definitions/RetourABalise.cs) pour une technique à deux activations. Ces fichiers associent les règles de jeu aux retours visuels et sonores. Les ressources d’effets référencées restent dans `Assets/vfx`.

Pour ajouter une technique, attribue-lui une nouvelle valeur dans [TechniqueId.cs](Code/Techniques/TechniqueId.cs), écris sa définition puis enregistre-la par identifiant dans [TechniqueCatalog.cs](Code/Techniques/TechniqueCatalog.cs). C’est aussi dans le catalogue que tu choisis sa catégorie dans le menu. Garde les valeurs déjà attribuées, car les emplacements équipés les utilisent sur le réseau.

## Dériver une variante

Une technique qui reprend un projectile existant peut créer son profil avec une expression `with`. Dans cet exemple, le rayon de collision du projectile et le rayon de l’explosion varient indépendamment. Le contour visible à l’impact suit le rayon d’explosion.

```csharp
internal static readonly ProjectileProfile BouleDeFeuLarge = BouleDeFeuProjectile with
{
	CollisionRadius = 24f,
	ImpactLifetime = 0.6f,
	Explosion = BouleDeFeuProjectile.Explosion with { Radius = 180f }
};
```

Dans la définition de la variante, indique `Projectile: BouleDeFeuLarge`. Le catalogue et le lanceur utilisent son identifiant pour retrouver ce profil. Les réglages de zone, de frappe et d’objet sont réutilisables de la même façon dans les fichiers qui déclarent un `FieldProfile`, un `MeleeProfile` ou un `ObjectProfile`.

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
| **Protection** | **Écran de flammes**. Réduit les dégâts venant de face. Variante de la Garde. | **Garde d'étincelles**. Une plaque électrique apparaît au premier impact et réduit les dégâts. Variante de la Défense réactive. | **Voile d'eau**. Enveloppe le lanceur et absorbe une réserve de dégâts. Variante de la Protection absorbante. |
| **Signature** | **Sceau explosif**. S'attache au décor et annonce sa détonation pour déloger un joueur à couvert. Prototype existant. | **Percée foudroyante**. Charge puis frappe le premier personnage rencontré pendant la ruée. Variante de la Percée chargée. | **Bulle d'eau**. Retient une cible proche tant que le lanceur maintient le sort. Prototype existant. |
| **Autre option** | **Tir en cloche**. Passe au-dessus d'un couvert et explose à l'impact. Prototype existant à habiller. | **Balayage foudroyant**. Frappe dans un secteur devant soi. Variante du Balayage. | **Vague de ressac**. Repousse au passage du front. Combine la propagation de l'Onde et l'effet de poussée de l'Explosion de repoussement. |
| **Mur élémentaire** | **Mur de feu**. Inflige des dégâts. | **Mur de foudre**. Inflige des dégâts. | **Mur d'eau**. Ralentit les personnages. |

Une protection, un projectile et une technique de spécialité suffisent pour composer un premier build d'essai avec deux outils communs. Chaque nature offre aussi un mur pour tenir un passage.

### Description visuelle des quinze sorts

Les dimensions sont des gabarits de travail. Pour les techniques reprises du prototype, elles partent du volume ou de la trajectoire existante. Le noyau, le front ou le contour indique la zone active. Les traînées, les braises et les éclaboussures accompagnent le mouvement et s'estompent après le passage.

#### Feu

| Sort | Apparence et déroulement | Gabarit de départ |
|---|---|---|
| Boule de feu | Un noyau incandescent se forme devant la main. En vol, les flammes s'étirent vers l'arrière et laissent des braises et de la fumée. À l'impact, un anneau s'élargit jusqu'au bord de l'explosion. | Noyau d'environ **0,9 m de diamètre**. Explosion d'environ **3,1 m de rayon**. |
| Écran de flammes | Un éventail de flammes se lève devant le torse et suit l'orientation du lanceur. Chaque coup réduit ouvre une brève trouée lumineuse au point de contact. L'écran retombe en braises à la fin de la garde. | Écran incurvé d'environ **1,5 m de large sur 1,7 m de haut**. |
| Sceau explosif | Un petit sceau incandescent fuse jusqu'à une surface. Il s'y plaque, pulse de plus en plus vite et dessine le bord de l'explosion à venir. À la détonation, le flash cède la place à des braises courtes. | Sceau d'environ **20 cm**. Explosion d'environ **2,7 m de rayon**. |
| Tir en cloche | Une braise compacte à queue de comète monte au-dessus du couvert, puis plonge. Une lueur se resserre autour du point de chute avant le choc. L'explosion s'étale à partir de ce point. | Projectile d'environ **30 cm de diamètre**. Sommet de trajectoire environ **4,8 m au-dessus du plus haut des deux points**, départ ou arrivée. Explosion d'environ **2,9 m de rayon**. |
| Mur de feu | Un ruban chaud annonce le placement. De hautes flammes irrégulières se lèvent, avec une base dense et des braises au-dessus. Une gerbe locale marque chaque touche. | **4,5 m de long × 2,2 m de haut × 0,6 m d'épaisseur.** |

#### Foudre

| Sort | Apparence et déroulement | Gabarit de départ |
|---|---|---|
| Trait de foudre | Un arc se contracte à la main puis part comme une pointe étroite. Un filament brisé s'efface derrière le point de tête. À l'impact, une petite ramification se dessine sur la surface touchée. | Noyau d'environ **25 cm de diamètre**. |
| Garde d'étincelles | Quelques étincelles près des avant-bras indiquent que la garde est armée. Au premier coup, une plaque d'arcs jointifs apparaît du côté de l'impact et se fragmente vers l'extérieur. | Plaque d'environ **1,2 m de large sur 1,3 m de haut**. |
| Percée foudroyante | L'électricité s'accumule sur le bras d'attaque avant le départ. Pendant la ruée, une trace tendue suit le corps au ras du sol. Le contact avec une cible provoque une salve à hauteur du coup, tandis qu'un arrêt sur le décor laisse un flash plus court au point d'arrêt. | Déplacement maximal d'environ **9,3 m** dans le prototype. Noyau lumineux de la largeur du bras. |
| Balayage foudroyant | De petits arcs se resserrent autour du bras pendant la préparation. La frappe dessine un croissant horizontal bref dont le bord extérieur est le plus vif. Une étincelle séparée marque chaque touche. | Secteur d'environ **2,4 m de portée et 150° d'ouverture**. |
| Mur de foudre | Deux extrémités et une ligne de base annoncent le placement. Un réseau ajouré d'arcs se reforme jusqu'en haut. Au passage, une branche se concentre vers le personnage et marque la décharge. | **4,5 m de long × 2,2 m de haut × 0,6 m d'épaisseur.** |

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

- **Feu.** La Boule de feu peut reprendre le projectile Cascade et les impacts Feu présents dans le projet. Vérifier la préparation, le vol et le contact dans l'arène. [Ressources Feu](SourceAssets/Unreal/vfx/README.md#boule-de-feu-cascade)
- **Foudre.** La Percée et le Balayage donnent deux usages distincts aux auras, impacts et traînées déjà présents. Commencer par la Percée pour montrer le départ et le contact. [Ressources Foudre](SourceAssets/Unreal/vfx/README.md#foudre)
- **Eau.** La Bulle donne une cible concrète au premier effet de contrôle. Le projet contient un matériau d'eau et des références Niagara. Vérifier la disponibilité de la composition de la bulle au moment du branchement. [Ressources Eau](SourceAssets/Unreal/vfx/README.md#eau-tropicale)
