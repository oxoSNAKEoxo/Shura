# Porter un effet Niagara dans Shura

Pour tout nouvel effet ou matériau, suivre le [guide de portage Unreal vers s&box](PORTAGE_NIAGARA.md). Ce fichier consigne les valeurs source, mesures et décisions propres aux effets déjà portés.

## Boule de feu Cascade

`P_ky_shot_fire.COPY` vient du pack [Advanced Magic FX 12](advanced-magic-fx12). Le [prefab de référence et ses ressources exclusives](advanced-magic-fx12/sbox-reference) sont archivés hors de `Assets`. Le port de référence couvrait le **LOD 0** avec six instances indépendantes, dont la couche de lumière Cascade. Les deux meshes conservent leurs UV d’origine et partagent `MI_ky_aura14_fire`. Les sprites reprennent leurs textures d’origine. Les meshes et leurs masques communs restent dans `Assets`. Pour réutiliser l’archive, conserver les chemins depuis `vfx/` et remplacer son ancienne couche de lumière par le [prefab VFX Light](PORTAGE_NIAGARA.md#lumières-des-sorts) si l’éclairage est souhaité.

- Lire `RequiredModule`, `TypeDataModule`, `SpawnModule` et la pile `Modules` du LOD actif. Les deux meshes ont une durée de vie nulle dans l’export et un alpha réglable par l’appelant, avec une valeur par défaut constante de 1. Dans Shura, `StopEmission()` retire les meshes dès l’arrêt et laisse vivre les sprites déjà émis. Le prefab se détruit après le dernier survivant. Pour retrouver un éventuel fondu des meshes en jeu, relever la courbe du paramètre `alpha` sur l’appelant Unreal.
- Reprendre `Distribution.Table` pour les courbes et les bornes, puis respecter l’ordre des modules, l’espace de simulation et le moment où Cascade tire les paramètres dynamiques. `dust_line` émet tous les 12 cm parcourus, tandis que `dust_fire` combine une cadence de 15/s avec l’émission à la distance. Le champ `UnitScalar` de `dust_fire` est omis dans l’export. Le port reprend 50 cm comme valeur par défaut héritée. [Modules d’émission Cascade](https://dev.epicgames.com/documentation/unreal-engine/spawn-modules?application_version=4.27)
- Pour `PSA_Velocity`, orienter la longueur du sprite selon sa vitesse en 3D. Échantillonner la pose de l’attache à l’instant réel de chaque pas de simulation. Vérifier le départ dans deux directions opposées et le changement de direction en vol. La poussière déjà émise conserve sa vitesse de naissance, tandis que la fumée locale suit l’attache.
- Vérifier séparément le repère du système et celui du mesh. Cascade interprète les trois axes d’`Init Mesh Rotation` comme roulis, tangage et lacet en tours. Ici, le +Z des deux FBX devient le −X du système. La traînée s’effile donc vers l’arrière et le nez fermé pointe vers le +X, la direction de vol du prefab. La fumée naît à +20 cm avec une dispersion de 10 cm, puis recule à 80–170 cm/s en espace local. Contrôler ses centres par rapport à la surface du mesh à plusieurs âges, car le sens de la pointe seul ne détecte pas une inversion du repère des particules.
- Pour la transparence, suivre le tableau `Emitters(n)` du système Cascade. L’ordre de déclaration des objets dans le `.COPY` diffère de cet ordre. Ici, `smoke` se compose après `auratrail` et avant `auraOut`. Le prefab regroupe les soumissions de rendu afin que le tri par objet de s&box conserve cet ordre interne.
- Suivre aussi les textures par défaut des appels de fonctions. `noiseTex` est débranchée sur l’appel de `MF_ky_AddHilight`, donc `T_ky_maskRGB3` fournit les canaux rouge et bleu qui produisent le reflet.
- Lire `TimeBias` et `TimeScale` avec les échantillons des distributions. La fumée atteint sa taille finale à 30 % de sa vie et les braises conservent leur taille initiale pendant les premiers 20 %. La lumière suit l’alpha de la particule, avec les facteurs `Brightness` et `ColorScale` du module `Light`.
- Distinguer l’âge des particules de l’horloge des matériaux. Les nœuds `Time` utilisent l’horloge de jeu. La revue conserve la phase de cette horloge pendant le déplacement image par image. Vérifier les deux faces des auras translucides, car le Fresnel du matériau double face utilise la normale signée selon la face.
- VFX Review utilise une trajectoire droite de démonstration. La trajectoire et les paramètres de l’appelant Unreal restent à relever si la référence en jeu diverge. Le gradient radial et l’atténuation des lumières sont approximés avec les primitives de s&box. La comparaison de la silhouette, de la fumée et du HDR à temps égal reste à faire dans Unreal pour confirmer la fidélité du prefab de référence.

### Variante Shura

`vfx/fire/cascade-fireball-shura.prefab` reprend l’ordre des cinq couches visuelles. Sa fumée utilise `fireball-smoke.prefab` et le matériau `fireball-smoke.vmat`. La planche [T_SmokeRise1b.HDR](fire/textures/T_SmokeRise1b.HDR) contient 64 images RGB linéaires, sans alpha. Le shader avance de la première à la dernière case avec l’âge normalisé de la particule et déduit sa densité de la luminance. Le réglage `Smoke Density` contrôle ce rendu indépendamment des courbes et de la simulation héritées.

Les maîtres `fireball-aura` et `fireball-trail` partagent `fireball-surface.vmat`. Le matériau reprend la texture répétable et le bruit UV de l’épée Feu et transforme leur signal d’émission avec `fire_palette.hlsl`. La géométrie, le Fresnel, la transparence et les masques de découpe des meshes suivent le portage Cascade. L’intensité se règle dans `Shura Emission`.

Les maîtres `fireball-embers` et `fireball-sparks` reprennent respectivement `flame.vmat` et `spark.vmat`. Le renderer transmet le temps individuel du sprite, un décalage stable et le poids des courbes au shader Feu. Le réglage `Fire Emission Intensity` de chaque maître adapte l’intensité à la boule de feu. La simulation, les dimensions et le pivot des étincelles suivent les émetteurs Cascade.

Le maître Shura active `SmokeInWorldSpace`. Chaque bouffée prend la pose du projectile à sa naissance, puis recule selon cet axe en espace monde à 80–170 cm/s à l’échelle 1. Dans un virage, les nouvelles bouffées suivent la nouvelle direction d’émission et les anciennes gardent leur trajectoire. Les bornes de rendu incluent la fumée encore active quand le projectile s’en éloigne.

`Spawn Rear Offset (cm)` règle la position de naissance de `smoke`, `dust_fire` et `dust_line`. Le maître des étincelles est à 40 cm. La variante assemblée `cascade-fireball-shura.prefab` surcharge `dust_line` à 170 cm. Le matériau des deux meshes règle la taille du motif via `Fire Pattern Zoom`, à 1,25 dans l’asset.

Pour régénérer la texture depuis la racine du projet, spécifier le rapport de pixel à l’encodeur EXR. Le compilateur de textures s&box lit cet attribut dans l’en-tête.

```powershell
ffmpeg -i SourceAssets/Unreal/vfx/fire/textures/T_SmokeRise1b.HDR -frames:v 1 -vf setsar=1 -pix_fmt gbrpf32le -c:v exr -compression zip16 -format half Assets/vfx/fire/textures/smoke-rise-1b.exr
```

## Impact Niagara Advanced Magic FX 12

Source [NS_ky_hit_fire.COPY](advanced-magic-fx12/niagara/systems/NS_ky_hit_fire.COPY). Le [prefab de référence et ses ressources exclusives](advanced-magic-fx12/sbox-reference/vfx/fire/ky-hit-fire-reference.prefab) sont archivés hors de `Assets`. Le prefab suit `EmitterHandles(n)` et conserve les matériaux du pack. Pour le réactiver, recopier le prefab et les fichiers archivés dans `impact-hit/` sous `Assets/vfx/fire/`. Les maillages et l’atlas de découpe restent disponibles dans le projet pour la variante Shura. Les émetteurs de référence appliquent leurs matériaux aux maillages, dont les matériaux par défaut sont désormais ceux de Shura.

| Émetteur | Émission portée | Rendu |
| --- | --- | --- |
| `smoke` | Salve de 20 à 0,1 s, puis 20 naissances intégrées sur la courbe de débit | Sprite translucide turbulent en espace monde |
| `dust_fire` | Salve de 35, puis 30 naissances intégrées sur la courbe de débit | Sprite de poussière incandescente en espace monde |
| `shockwave` | Salve de 4 | Mesh `SM_ky_circle_midpoly` en espace local |
| `core` | Salve de 1 | Sprite et lumière au même point |
| `flare` | Salve de 15 | Mesh `SM_ky_quad_centerRot` en espace local |
| `dust_sq` | Salve de 35 | Sprite en losange, avec gravité et rotation |

- Lire `RapidIterationParameters` pour les constantes et les liaisons du graphe pour leur destination. Les courbes de débit de `dust_fire` et `smoke` se trouvent aussi dans `SystemUpdateScript` et utilisent `Emitter.LoopedAge`. Les plafonds de départ sont de 100 et 80 particules/s, avec une décroissance après 0,2 s. Les totaux ci-dessus proviennent de l’intégration des courbes dans s&box. Un relevé des comptes dans Unreal reste utile si le pas de simulation change.
- `core` et `flare` utilisent la même planche `T_ky_dust02uni_4x4`. La fonction `MF_ky_UVcontrol_4x4` sélectionne la case et le canal selon le paramètre dynamique. Préserver les canaux RGB linéaires. L’instance `MI_ky_starDust_sq` utilise le losange procédural. `MF_ky_AddHilight` fournit son masque par défaut au matériau de l’onde de choc.
- Le port conserve la détermination des tirages avec une graine fixe par couche. Les tirages et l’intégration des vitesses reproduisent les distributions et les forces des exports avec le générateur et le pas du port. Les gradients du matériau restent à comparer à Unreal à temps égal.
- Contrôles dans s&box. Vérifier la salve initiale, le retard de la fumée, les couches isolées, un aller-retour sur la timeline et la disparition de l’assemblage hors de VFX Review. Le cycle de revue atteint une image vide à l’image 84.

### Variante Shura

Le prefab `vfx/fire/ky-hit-fire-shura.prefab` utilise cinq maîtres `ky-hit-shura-*` qui partagent les naissances, mouvements, maillages et durées de vie de la référence. Le sixième est le maître Spark de Fire Impact, lié directement avec ses réglages d’origine. Le cœur fournit le flash visuel. Le sort qui l’utilise peut ajouter un prefab VFX Light pour éclairer le décor.

| Émetteur | Ressource Shura et adaptation |
| --- | --- |
| `smoke` | `fireball-smoke.vmat`, avec interpolation de l’atlas sur l’âge normalisé de chaque particule |
| `dust_fire` | `flame.vmat`, avec une phase initiale par particule et une animation pilotée par son âge en secondes |
| `impact-spark` | Prefab maître de Fire Impact, avec sa salve de 55 étincelles, à la place de `dust_sq` dans la variante Shura |
| `shockwave` | Motif du matériau Fireball Surface, animé sur les UV du maillage Niagara |
| `flare` | Atlas Niagara pour l’opacité et le contour animé des quinze maillages. Le masque Fire Flare module l’émission dans ce contour |
| `core` | Bruit Shura sur l’atlas d’origine, qui conserve la silhouette animée du flash central |

Les couches émissives utilisent `fire_palette.hlsl`. Le code commun choisit le format de données adapté au matériau. Les gains sont réglés sur les maîtres des sprites et sur les matériaux de l’onde, du flash et du flare.

## Eau tropicale

L’export [water.T3D](water/materials/water.T3D) utilise `T_Water_N.TGA` sur deux couches animées. Le matériau `vfx/water/materials/water.vmat` reprend les échelles UV de 1 et 0,7, les vitesses U de +0,05 et −0,05 et la rugosité de 0,1. Les fondus de profondeur sont réglés à 50 cm, avec un indice de réfraction maximal de 1,33. La réfraction est calculée à partir de la copie de scène dans s&box. Le port a été vérifié sur un plan au-dessus d’un fond quadrillé et dans l’élément **Water** de VFX Review.

### Systèmes Niagara Water

L’élément Water réutilise le matériau de surface `vfx/water/materials/water.vmat` déjà présenté dans VFX Review. Les [exports Niagara](water/niagara/systems) et les [matériaux de particules](water/materials) de SlashTrail SoftTofu sont archivés séparément.

| Système | Prefab s&box | Émission portée |
| --- | --- | --- |
| `NS_Hit_water_Once` | `water-impact` | Une salve de 88 Spark, 1 Flare et 18 Splash. |
| `NS_Hit_water` | `water-hit` | Salves de 25 Spark, 1 Flare et 12 Splash sur un cycle d’une seconde. |
| `NS_AuraFX_Water` | `water-aura` | 1 Floor, 203 Drop et 48 Splash au déclenchement. |
| `NS_SlashTrail_Water` | `water-slash-trail` | Ruban à 46,5546 points/s et gouttes et splash émis tous les 20 cm pendant au plus 0,6 s. |
| `NS_SlashTrail_Water_Loop` | `water-slash-trail-loop` | Mêmes cadences et espacement que le Slash court, avec des durées de vie plus courtes et émission jusqu’à l’arrêt. |
| `NS_Sword_Water` | `water-sword` | 91,198 Drop/s et 12,7102 Splash/s dans un cylindre de rayon 3 cm et de longueur 161,891 cm. |

- Les deux impacts ont `Drop` désactivé. Ils réutilisent les ports de `MI_spark` et de `MI_Electric_Inst1` déjà présents dans Lightning, avec leurs paramètres Water sur les instances. Dans l’aura et les impacts, `MakeIntFromFloat` transforme certains réglages appelés `SpawnRate` en nombres de particules par salve. Pour les deux Slash, `SpawnRate` est désactivé sur Drop et Splash. `SpawnPerUnit` interprète leurs réglages en centimètres d’espacement. Le ruban utilise bien un débit par seconde.
- Les six émetteurs maîtres sont des prefabs imbriqués. Drop et Splash reprennent les masques et les normales de `MI_Water_1` et `MI_Water_2`. `Floor` utilise le modèle `sm-groundattackrock-02.vmdl` importé de `SM_GroundAttackRock_02.FBX` et son propre matériau de particule. Le port conserve la surface Water existante pour la vue d’ensemble.
- Les tables `ShaderLUT` de `WaterCurves.cs` gardent les échantillons exportés et reconstituent à zéro les entrées omises. Pour le ruban, la table d’alpha couvre les âges normalisés 0,5 à 1. Le champ `TilingCurl32` réutilise `Assets/Resources/vfx/fire/tiling-curl32.bin`.
- En s&box, la réfraction passe par un décalage d’échantillonnage de la scène et la couverture s’estompe en continu. Pour Drop et Splash, les dérivées UV projettent la normale dans les axes de chaque sprite. Un échantillon décalé hors écran ou sur une surface située devant la particule revient à la position du pixel. Le rendu des gouttes impose une largeur minimale de 3 pixels pour les sprites les plus fins. VFX Review réutilise les trajectoires d’arme disponibles dans Shura pour les Slash et Sword. En jeu, ces effets reçoivent la pose réelle via leur parent.
- Le matériau `splash.vmat` ajoute une fragmentation propre à Shura. L’âge normalisé et une graine stable par particule pilotent le découpage du masque et de sa normale, l’écartement et les fondus des fragments dans les UV. `g_flFragmentTravel` règle leur déplacement. Le quad étendu réserve de l’espace aux fragments autour de la silhouette d’origine.
- Le prefab maître Splash désactive l’alignement sur la vitesse pour que chaque sprite conserve le roulis aléatoire tiré à sa naissance dans les six assemblages Water.
- Inspection visuelle dans VFX Review sur l’impact et l’aura. Contrôles hors revue sur les comptes de salve, la visibilité, le retour arrière, l’émission liée au mouvement, l’extinction et le nettoyage des six assemblages. Le rendu final reste à comparer en parallèle dans Unreal, en particulier la réfraction et les attaches d’arme.
- L’aperçu de publication inclut `tiling-curl32.bin`. La configuration « Only Publish Referenced Assets » exclut actuellement VFX Review et les nouveaux effets, qui deviennent des dépendances publiées une fois référencés par un asset de jeu inclus.

## Foudre

Les exports se trouvent sous [lightning](lightning). Dans s&box, la famille **Lightning** contient six assemblages, sept prefabs maîtres et la surface `MI_Weapon_Basic_Lightning`.

| Système Niagara | Prefab s&box | Couches |
| --- | --- | --- |
| `NS_Hit_Lightning_once` | `lightning-impact` | Une salve de 8 Lightning, 1 Flare et 61 Spark |
| `NS_Hit_Lightning` | `lightning-hit` | Salves de 6 Lightning, 1 Flare et 25 Spark sur un cycle d’une seconde |
| `NS_AuraFX_Lightning` | `lightning-aura` | 323 sprites Spark avec vortex et 14 sprites électriques dans deux cylindres |
| `NS_SlashTrail_Lightning` | `lightning-slash-trail` | Ruban, 221 Lightning/s et 800 Spark/s durant une émission de 0,6 s |
| `NS_SlashTrail_Lightning_Loop` | `lightning-slash-trail-loop` | Ruban, 69 Lightning/s et 800 Spark/s en continu |
| `NS_Sword_Lightning` | `lightning-sword` | Mesh `SM_GroundAttack_01` et 52 Lightning/s répartis autour de la lame |

- Lire `ExposedParameters.ParameterData` pour les réglages réellement exportés. Les valeurs `VarData` peuvent être nulles dans les déclarations. Pour les deux Slash, les 800 Spark/s se lisent dans les paramètres compilés de `SpawnRate`, malgré la présence de `User.Spawn Count_Spark` parmi les paramètres exposés.
- Respecter les dimensions **2 × 2** de `SubImageSize` pour `M_Electric`. Reconstituer les indices omis de `ShaderLUT` avec des zéros et conserver le domaine de chaque courbe. Pour le ruban, la table de réfraction commence à 0,7 de l’âge normalisé et celle d’émission à 0,1. Les instances Slash sélectionnent leur courbe d’émission indépendamment de la trajectoire de revue.
- Les trois instances de sprites partagent le shader électrique, avec les masques de l’export et un fondu continu en fin de vie. Le ruban utilise l’approximation s&box de réfraction par lecture décalée de la scène. Les gains d’émission des sprites et du ruban sont des réglages s&box. Les couleurs RGB source sont chaudes dans les exports Foudre.
- Dans Shura, les sprites Lightning et le maillage Sword additionnent leur lumière au décor. Le masque et le fondu modulent la contribution lumineuse des sprites. À émission nulle, le fond reste visible, y compris pendant les creux du scintillement. Le maillage teste la profondeur et laisse le tampon de profondeur disponible pour les objets suivants.
- Sur Sword, les pics HDR du scintillement peuvent produire un halo très large avec le bloom. Le réglage `g_flEmissionCeiling` dans `mi-elec-orb-01.vmat` compresse progressivement les pics sur le maillage. Le contrôle utilise le même tirage et les mêmes images avec et sans bloom, puis vérifie aussi la transparence en jeu.
- Les Slash utilisent les poses d’arme transmises par leur parent en jeu. La revue reprend les trajectoires d’arme déjà disponibles dans Shura. Le changement de moteur laisse à comparer le scintillement, la réfraction, l’exposition et les éventuelles surcharges appliquées par l’appelant Unreal.
- Contrôles effectués hors scène de revue après le portage. Vérifier le départ des six assemblages, leurs seize variantes, les sept maîtres et la surface, puis l’extinction des effets ponctuels et l’arrêt explicite des effets continus. VFX Review charge aussi les six assemblages et sept maîtres dans la vue d’ensemble.

## Premier exemple · Impact feu

Source Unreal `fire/niagara/systems/NS_Hit_Fire_Once.T3D`. Prefab s&box `vfx/fire/fire-impact.prefab`. Une instance du prefab avec ses réglages par défaut se joue une fois et se détruit après la fin des particules.

Pour la revue, ouvrir `scenes/vfx-review.scene` et lancer **Play**. La caméra est centrée sur l’impact et la scène démarre en pause à la deuxième image (33 ms). **Lecture / Pause**, **Rejouer**, la barre de temps et **−1 image / +1 image** permettent de parcourir l’effet à 60 images par seconde. Les vitesses disponibles sont ×0,25, ×0,5 et ×1. Le mode `ManualPreview` fige la simulation et l’horloge du shader ensemble. La scène reprend les objets actifs d’`Environment` et les paramètres de Visual Study, avec son terrain et les données de lumière indirecte.

Chaque impact tire une graine de départ puis trois graines indépendantes pour Fire, Flare et Spark. **Lecture** joue le tirage courant en boucle jusqu’à la pause. **Rejouer** lance la boucle avec un nouveau tirage. Revenir en arrière sur la barre de temps reconstitue le tirage courant. Dans cet export, les particules naissent au point d’impact et leurs positions divergent selon leur direction et leur vitesse initiales. Le flash tire son angle et les flammes échantillonnent séparément largeur et hauteur.

Les valeurs relevées sur l’instance priment sur les valeurs par défaut de l’export.

| Entrée de l’instance | Valeur Unreal | Application dans s&box |
| --- | --- | --- |
| `User.Color` | RGB HDR `136.888626, 0.166357, 0` | Émission des trois couches. |
| `User.Brightness` | `1114.6604` | Facteur supplémentaire sur le flash et les étincelles, comme dans `NMS_Color_Core`. |
| `Fire` | 15 particules, durée `0.435898` s, tailles `66 × 66` et `45 × 55`, vitesses `155` et `255` cm/s | Durée tirée entre 60 % et 100 % de la valeur. Sprites orientés selon leur vitesse, dispersion sur une sphère et courbes d’échelle et d’opacité de Niagara. Les deux libellés de vitesse étaient tronqués dans la capture et sont utilisés comme les bornes croissantes. |
| `Flare` | `0.16` s, `11 × 666` cm | Flash translucide, rotation aléatoire, décalage caméra de `80` cm et courbes distinctes pour l’échelle et l’opacité. |
| `Spark` | 55 particules, durée `1.0` s, taille `1.583845` cm, vitesse `1068.52063` cm/s | Durée tirée entre 50 % et 100 %, vitesse entre 100 % et 150 %, puis gravité, drag, champ de turbulence et courbe d’étirement issus de Niagara. |

`InitializeParticle` lit `User.Size_Flare`. `ScaleSpriteSize` multiplie les deux axes par la même courbe et le renderer les applique au sprite face caméra. Le portage reprend les 92 échantillons de la courbe de taille du script GPU et les 60 échantillons de la courbe d’alpha commune à Flare et Spark, multipliée par 5. À 16,7 ms, la largeur de Flare calculée depuis cette table vaut 4,36 cm. La courbe s&box reconstruite à partir des clés donnait auparavant 5,00 cm. À 33,3 ms, les deux calculs donnent environ 6,90 cm. Pour attribuer un écart d’épaisseur apparent au matériau, comparer le trait à temps égal, avec un cadrage similaire et le bloom coupé.

### Audit de fidélité à Niagara

L’audit compare `NS_Hit_Fire_Once.T3D`, les valeurs de l’instance Unreal et le prefab s&box. Les entrées utilisateur relevées concordent. La salve Flare compte bien une particule à 0 s, d’après les paramètres compilés de `SpawnBurst_Instantaneous`. Les six PNG du pack utilisés par le shader sont identiques aux sources archivées.

| Courbe | Résultat dans l’éditeur s&box |
| --- | --- |
| Taille et alpha de Flare, alpha de Spark | Les tables ont exactement les mêmes valeurs que le `ShaderLUT` de chaque émetteur. |
| Largeur de Spark | Le facteur linéaire de 1 à 0,5 reproduit la table à moins de 0,000001 près. |
| Longueur de Spark | Les 119 échantillons de l’axe Y reproduisent le `ShaderLUT`. À 20 % de vie, le facteur passe de 10,51 à 12,26. |
| Taille de Fire | Les 53 échantillons reproduisent le `ShaderLUT`. À 14,1 % de vie, le facteur passe de 1,032 à 0,964. |
| Alpha de Fire | Les 70 échantillons reproduisent le `ShaderLUT`. Le multiplicateur 15 est appliqué après interpolation. |

- **Mouvement de Spark.** Comme dans `SolveForcesAndVelocity`, intégrer la gravité et la turbulence à la vitesse, diviser par `1 + drag × Δt`, puis déplacer la particule avec la vitesse obtenue. La prévisualisation et le jeu partagent l’initialisation des durées de vie, des tailles et du drag, puis le même `OnStep` de s&box. Une nouvelle salve tire une graine et un retour arrière rejoue la salve courante. La revue utilise un pas de 1/60 s et inclut le calcul des forces dès le premier pas. Niagara active `InterpolatedSpawnMode` pour Flare et Spark. Pour cette salve à 0 s et ses paramètres constants, la mise à jour avance d’un pas dès la première image de revue. Les deux moteurs gardent leurs propres horloges et générateurs aléatoires.
- **Champ de turbulence.** `CurlNoiseForce` lit le champ Niagara `TilingCurl32` avec échantillonnage trilinéaire et répétition sur les trois axes. Le port reprend ces 32³ vecteurs, les bornes, le décalage selon la graine, le défilement selon le temps, la force 2555 et la conversion des repères. Pour régénérer le fichier binaire utilisé en jeu, lancer `python SourceAssets/Unreal/vfx/fire/extract-tiling-curl32.py <chemin-vers-TilingCurl32.uasset>`. Dans l’installation UE 5.0 utilisée, le fichier d’origine est dans `Engine/Plugins/FX/Niagara/Content/VectorFields/Assets`.
- **Espace de simulation.** Les trois émetteurs Niagara ont `bLocalSpace=True`. Le réglage `ParticleEffect.LocalSpace = 1` fait suivre aux particules le point d’attache. Le test en jeu vérifie ce suivi et la stabilité des trajectoires lorsqu’on revient à une image précédente.
- **Bruit de Fire.** Le script GPU de `DynamicMaterialParameters` calcule l’échelle UV du bruit à partir de l’identifiant de la particule et de la graine de l’émetteur. Le port tire cette échelle une seule fois par particule. Le défilement vertical du bruit utilise le temps séparément.

## Matériau maître feu

`Assets/shaders/fire_particle.shader` partage le rendu des trois couches. Côté flamme, il échantillonne le bruit défilant à `0.920214`, utilise ses canaux GR pour déplacer les UV de la texture feu et combine les deux masques, comme dans `M_Fire_01`. Le facteur d’échelle des UV de bruit varie par particule entre `0.5` et `1.2`, avec une force de distorsion de `0.1`. Les couches Flash et Spark adaptent le graphe de `M_Electric`, dont le gain d’opacité `155` du flash.

Les trois matériaux dans `Assets/vfx/fire/materials` appellent ce shader avec leurs textures et leurs réglages. Le prefab référence les matériaux directement. `FireParticleBatch` génère les quads tournés vers la caméra avec les valeurs individuelles de taille, d’opacité et de bruit. La simulation reste dans les `ParticleEffect` natifs. Pour une aura ou une arme, reprendre le matériau flamme et régler le nouvel émetteur selon son export.

Pour adapter l’émission HDR à l’exposition de Visual Study, les matériaux utilisent `g_flEmissionScale`. Les prefabs d’impact conservent le canal dominant du `User.Color` source sous forme d’intensité et appliquent `User.Brightness` à Flare et Spark. L’émission de ces deux couches reste modulée par le canal rouge du masque, comme dans la branche émissive de `M_Electric`.

Le flash s&box utilise le dégradé de `T_Flare_M` pour moduler son émission HDR et le facteur `Dark_Mul = 155` pour son opacité. Fire et Spark utilisent un fondu translucide continu. Le motif `DitherTemporalAA` et sa texture source restent documentés par les exports Unreal.

L’isolement des émetteurs dans Unreal confirme que Flare produit la lueur principale et que Spark produit une lueur plus petite. Le trait est visible seul dans `Separate Translucency RGB`, et le halo disparaît lorsque `r.BloomQuality` passe de `4` à `0`. La valeur `4` correspond à la qualité du bloom Unreal. Dans VFX Review, Flare seul à 33 ms avec le bloom à zéro donne le trait et un liseré fin. Entre `User.Brightness = 278.6651` et `1114.6604`, le trait gagne en intensité avec le même alpha d’environ `6.52`.

Le bloom de Visual Study diffuse l’émission HDR de l’impact. Le shader multiplie l’intensité de la particule par `pow(masque, 0.55)` puis par le gain du matériau, avec `0.36` pour Fire, `0.001` pour Spark et `0.003465` pour Flare. La palette Feu commune teinte ensuite la radiance effective, du rouge orangé au jaune chaud. Dans Unreal, `M_Electric` utilise le masque directement. Les deux moteurs emploient des courbes filmiques différentes malgré l’appellation ACES.

La calibration compare trois zones du trait hors du centre de l’impact dans les deux captures Unreal et dans une prise de Flare seul à 33 ms. Dans la zone la plus éloignée mesurée, le RGB médian passe de `(255, 121, 61)` à `(255, 228, 185)` dans s&box. La référence est autour de `(255, 241, 182)`. Dans le test s&box avec et sans bloom, la contribution moyenne au canal rouge dans la couronne échantillonnée passe de 132 à 130 sur 255. Le cœur du trait s&box demeure plus blanc. Les images Unreal fournies et la scène de revue utilisent des environnements différents.

La capture Unreal sans Flare sert de référence pour la contribution de Fire et Spark. Lors des essais, un gain vert propre à chaque couche rendait Fire orange même dans les parties moins lumineuses et donnait une teinte intermédiaire à Spark. Les trois couches utilisent désormais la réponse chromatique de la palette Feu. Pour la revue, isoler les émetteurs à 33 ms, puis rejouer les trois couches ensemble. À 117 ms, vérifier la transition vers le rouge sur les étincelles qui se séparent. Les masques d’opacité conservent leurs calculs indépendants.

Pour comparer la largeur lumineuse du Flare, isoler la couche au même âge et au même cadrage, puis comparer avec et sans bloom. La projection, le filtrage des textures, l’exposition et le post-traitement peuvent modifier la largeur perçue. Les PNG seuls ne permettent pas de vérifier les réglages d’import Unreal.

Les sprites pré-calculés du premier essai restent disponibles comme référence. Pour les régénérer, installer Pillow et NumPy puis lancer `python SourceAssets/Unreal/vfx/fire/bake-impact-sprites.py` depuis la racine du projet.

Validation en jeu dans Visual Study à environ 0,05 s, 0,13 s, 0,23 s et 0,53 s. On retrouve les 15 flammes, le flash et les 55 étincelles au départ, puis les étincelles seules après l’extinction du flash et des flammes.

## NS_Hit_Fire

Source `fire/niagara/systems/NS_Hit_Fire.T3D`. Prefab `vfx/fire/fire-hit.prefab`. Les scripts GPU de Fire, Flare et Spark sont identiques à ceux de `NS_Hit_Fire_Once`. Le prefab réutilise donc le même composant, les mêmes tables et les mêmes matériaux.

| Entrée | Valeur de l’export |
| --- | --- |
| Salve à 0 s | 9 Fire, 1 Flare, 25 Spark |
| `User.Color` et `User.Brightness` | `(136.888626, 0.166357, 0)` et `600` |
| Vitesse Fire | 36,2754 à 84,6049 cm/s |
| Taille et durée Flare | 4 × 255 cm et 0,16 s |
| Taille, vitesse et durée Spark | 1,358757 cm, 890,29047 cm/s et 0,5 s pour la borne haute de durée |

Testé dans VFX Review à 33 ms avec les trois couches, et comme prefab autonome jusqu’à sa destruction. Les valeurs sont celles de l’export du système. Les éventuelles surcharges Unreal au déclenchement restent à relever si elles sont utilisées en jeu.

## NS_AuraFX_Fire

Source `fire/niagara/systems/NS_AuraFX_Fire.T3D`. Prefab `vfx/fire/fire-aura.prefab`. Le système émet une fois pendant 0,5 s à 407,589 particules/s pour Fire et à 1 026,875 particules/s pour chacune des deux couches de braises. Les trois couches échantillonnent un tore dont le rayon croît jusqu’à `User.Radius = 155` cm, sur une table de 29 points. Le rayon de la section du tore est de 5 cm. La même table de rayon sert aux trois couches côté s&box. Les exports des couches diffèrent de l’ordre du millionième.

Fire reste attaché à l’émetteur. Il réutilise la table de taille de l’impact feu et une table d’alpha spécifique de 83 points avec un facteur 9. Les braises évoluent en espace monde sous l’effet de `TilingCurl32` et du vortex. La couche sombre conserve le RGB noir et un facteur d’alpha de 25. La couche lumineuse utilise `User.Color = (218, 14.087469, 0)` avec un facteur d’alpha de 15. Toutes les couches partagent le shader maître feu. Le matériau des braises passe une distorsion de 1, qui correspond à l’entrée dynamique par défaut de leur renderer.

La simulation s&box avance à 120 Hz, avec deux pas par image de revue. Les instants théoriques d’émission pilotent le rayon à la naissance. Les particules sont mises à jour au pas suivant. Cette quantification, les tirages et l’horloge du champ peuvent décaler légèrement les trajectoires par rapport au GPU Unreal. Les valeurs d’instance et le rendu n’ont pas été comparés sur une exécution Unreal de l’aura. Le port suit les valeurs du système archivées.

Vérifié en jeu à 250 ms, à la fin de l’émission et après l’extinction. Dans VFX Review, les boutons `NS_Hit_Fire_Once`, `fire-hit` et `fire-aura` sélectionnent les trois effets au même point de présentation. Le changement d’effet lance sa lecture en boucle. Pause, la barre de temps et le retour arrière restent disponibles.

Pour l’aura, chaque tour automatique et chaque clic sur **Rejouer** génèrent un nouveau tirage. `ShapeLocation` choisit séparément la position de naissance des particules autour du tore. Revenir en arrière sur la barre de temps reproduit le tirage du tour en cours pour permettre la comparaison image par image.

L’aperçu de publication confirme l’inclusion des deux prefabs et de leurs dépendances quand VFX Review fait partie du paquet. Dans la configuration actuelle de publication, VFX Review est une scène de travail. Pour livrer les effets dans le jeu, les référencer depuis une scène ou un prefab publié, ou les inclure explicitement.

## NS_SlashTrail_Fire_Loop

Source `fire/niagara/systems/NS_SlashTrail_Fire_Loop.T3D`. Prefab `vfx/fire/fire-slash-trail-loop.prefab`. Les valeurs proviennent du système exporté. Le prefab émet en continu quand il est actif. En jeu, attacher l’objet à la transformée animée qui doit tracer le ruban. Le ruban garde les positions échantillonnées dans le monde. Appeler `StopEmission()` pour cesser l’émission et laisser disparaître les particules restantes.

| Émetteur | Émission | Comportement |
| --- | --- | --- |
| Trail | 46,55456 points/s | Largeur de 80 cm, durée de 151,282 ms. UV0 du point le plus jeune au plus âgé, réparti selon la longueur des segments, avec les deux bords verrouillés. Centre interpolé sur une courbe cubique de tension 0. L’axe Z du porteur fixe le côté du ruban. |
| Fire | 182,15688 particules/s | Courbes GPU de taille et d’alpha communes à l’aura, avec un gain d’alpha de 15. Sprite orienté dans le sens de sa vitesse, avec un pivot UV de (0,5, 0,75). Les paramètres de bruit et de distorsion UV varient pendant Particle Update. |
| Ember1 et Ember2 | 614,8954 particules/s chacune | Durée de 0,6 à 1 s, taille simulée de 0,55 à 1 cm. Dans Unreal, la première couche est colorée et la seconde est noire. Dans Shura, les deux utilisent le matériau Ember. |

Fire et les deux couches de braises naissent au décalage local de 50 cm de l’export et évoluent dans le champ `TilingCurl32`. L’échantillonnage des poses est interpolé aux instants d’émission, avec des mises à jour de simulation à 120 Hz. Les trois couches de sprites utilisent le masque d’émission linéaire de `M_Fire_01`. Le facteur de conversion HDR est de 0,02 pour Fire et le ruban, et de 0,08 pour les braises d’arme.

Les textures source ont été vérifiées dans Unreal 5.6. Elles sont en sRGB et leurs samplers hérités répètent les UV, sauf le masque de corps `T_slash_Ribbon` dont le graphe impose `Shared: Clamp`. Le ruban utilise quatre subdivisions par segment dans s&box pour reproduire la courbe du mode `Automatic`. La réfraction Unreal est approchée par une déformation écran.

Dans VFX Review, sélectionner `fire-slash-trail-loop`. La revue isole une instance, pilotée par la trajectoire à 60 Hz du socket `FX_Trail` d’`Emote_StaffSpin`. Le notify appelle ce système de 0,042 s à 7,019 s, avec des offsets d’attache nuls. Unreal joue aussi une deuxième instance sur `FX_Trail2` dans cette animation et utilise ce système dans `BP_Slash_Projectile_Rotate`. La revue recentre la trajectoire du premier socket sur son point d’aperçu en conservant ses distances et orientations. À la fin du notify, elle laisse la traîne s’éteindre avant de relancer. Pour régénérer les données, exécuter `fire/export-staff-spin-fx-trail.py` via le commandlet `-run=pythonscript` sur le projet Unreal contenant l’animation. La comparaison visuelle à cadrage et exposition identiques reste ouverte.

## NS_SlashTrail_Fire

Source `fire/niagara/systems/NS_SlashTrail_Fire.T3D`. Prefab `vfx/fire/fire-slash-trail.prefab`. Attacher le prefab au porteur avant de le déclencher. Le système émet pendant 0,6 s et laisse les particules restantes expirer. La revue utilise l’appel plus court de `PrimaryAttack_D_Slow_Fire`, soit 0,487 s d’émission.

Le ruban reprend la géométrie et le matériau du Loop. Il mesure 100 cm de large et ses points vivent 0,25 s. Fire émet 822,4009 sprites/s, avec une durée comprise entre 0,424 et 0,606 s. Chaque couche de braises conserve 614,8954 sprites/s. Le graphe remplace le curl de Fire du Loop par un module actif lié à `User.Noise Frequency` et `User.Noise Strength`. Ces deux paramètres valent 16 et 439,0578 pour les trois émetteurs de sprites. Les deux courbes de Fire ont les mêmes échantillons que le Loop. Le T3D de cet effet contient le graphe et les tables de paramètres, sans la traduction HLSL des émetteurs GPU. Les réglages du renderer de ruban ont été vérifiés dans Unreal 5.6.

## NS_Sword_Fire

Source `fire/niagara/systems/NS_Sword_Fire.T3D`. Prefab `vfx/fire/fire-sword.prefab`. Aligner l’axe Z local du prefab sur la lame et placer son origine au centre du volume d’émission. Le prefab émet tant qu’il est actif. Appeler `StopEmission()` pour laisser les particules expirer.

Le système n’a que trois renderers de sprites. Le HLSL place les naissances dans un cylindre plein de 160 cm de longueur et 6 cm de rayon, centré sur l’attache. Fire émet à 24 sprites/s dans le repère local. Les deux couches de braises émettent chacune à 122 sprites/s en espace monde. Ember1 vit de 1,2 à 2 s et Ember2 de 0,7 à 2 s. Les braises reprennent leur curl, leurs directions de défilement et le drag aléatoire de 2 à 3. Les trois renderers utilisent un décalage caméra de 30 cm. Fire utilise le matériau de flammes du Slash et les deux couches de braises utilisent le matériau Ember. Les courbes de Fire reprennent la table de taille commune et la table d’alpha du Slash, dont les échantillons diffèrent de 0,000001 au maximum.

### Aperçu des deux variantes dans VFX Review

Les deux aperçus suivent l’animation `PrimaryAttack_D_Slow_Fire` à 60 Hz, avec les durées des notifies et leurs décalages de 110 cm pour Slash et 0 cm pour Sword. Le notify nomme `FX_Slash`. Cette attache ne figure ni parmi les sockets ni parmi les os exposés par le mesh `Kwang_GDC` du projet Unreal disponible. La revue reconstruit donc la pose à partir de `FX_weapon_base` et `FX_weapon_tip`, puis recentre la trajectoire dans la scène. L’échantillonnage s’arrête au terme du notify et la revue garde la pose finale jusqu’à extinction. En jeu, la transformée du porteur continue de piloter le prefab. Pour régénérer les trajectoires, exécuter `fire/export-kwang-fire-trajectories.py` avec le commandlet Unreal `-run=pythonscript`.

Vérifié dans s&box. Les deux effets bouclent dans la revue et reviennent au même état après retour arrière. Le Slash s’arrête seul après 0,6 s en jeu. Le Sword s’arrête sur demande et ses braises restent en espace monde quand le porteur bouge. La comparaison visuelle avec le rendu Unreal reste à faire.

## Émetteurs réutilisables

Les prefabs `fire-impact.prefab` et `fire-hit.prefab` contiennent les mêmes trois instances liées de `impact-flame.prefab`, `impact-flare.prefab` et `impact-spark.prefab`, rangés dans `Assets/vfx/fire/emitters/masters/`. Le premier impact hérite de leurs réglages. Le second surcharge les valeurs propres à Hit sur ses enfants, par exemple la taille et la luminosité du Flare. Modifier le prefab enfant pour corriger ses autres utilisateurs, ou modifier l’instance dans le prefab assemblé pour ajuster un seul effet.

Les dix prefabs maîtres Feu ont chacun un type de composant dédié. Les composants partagent la simulation de leur famille et exposent les réglages de la couche jouée. Les six systèmes Feu imbriquent ces maîtres. Les deux Slash partagent les mêmes trois maîtres de ruban, de flammes et de braises. Les profils de durée, de mouvement et d’émission propres au Loop sont des surcharges sur leurs instances. L’aura et l’épée ont chacune leurs maîtres de flammes et de braises. La racine `VfxCompositeEffect` regroupe le déclenchement, la timeline et l’arrêt d’émission de ses enfants.

VFX Review découvre les émetteurs dans les enfants du prefab assemblé. La vue d’ensemble ouvre une seule fois chaque prefab maître lié. En vue individuelle, isoler un enfant joue son instance avec ses surcharges, par exemple la taille du Flare dans Fire Hit. Les rubans et les braises de Slash gardent la trajectoire de leur système en revue et suivent leur parent en jeu.

La vue d’ensemble joue chaque maître une fois. La vue individuelle continue d’utiliser les paramètres et les couches du système sélectionné. Les braises lumineuses et sombres d’un même type partagent un maître. Les familles qui diffèrent par leur comportement, comme les braises en tore de l’aura et celles qui suivent une arme, ont chacune leur maître.

Les braises de Slash et d’épée partagent `weapon-ember.vmat` en jeu comme dans VFX Review. Le matériau utilise la palette Feu et demande une largeur cible minimale de trois pixels au renderer, calculée depuis le frustum et la résolution du rendu. Le calcul intervient au dessin et préserve donc la simulation, les trajectoires et les durées des variantes. Les braises d’aura ont leur propre matériau. La sphère Feu présente `MI_Weapon_Basic_Fire`. Le matériau maître générique `M_Weapon_Basic` reste disponible comme base pour ses instances.

Pour déclencher une brique ou un effet assemblé depuis le code, instancier son `PrefabFile` avec `GameObject.Clone`. Placer l’instance au point de déclenchement et l’attacher au porteur si l’effet doit suivre sa transformée.

## Matériaux Unreal disponibles dans s&box

| Description Unreal | Matériau sous `Assets/vfx/fire/materials` | Rendu |
| --- | --- | --- |
| `M_Fire_01` | `m-fire-01.vmat` | Sprites translucides. Le bruit anime les UV et module l’émission et l’opacité continue. Paramètres de particule transmis par `FireParticleBatch`. |
| `M_SlashTrail_Master` | `m-slashtrail-master.vmat` | Ruban translucide. Les réglages du maître et les branches d’émission, de texture et de courbe sont accessibles dans le matériau. |
| `MI_SlashTrail_Fire` | `mi-slashtrail-fire.vmat` | Même shader, avec la couleur HDR, les gains, le bruit fractal et le mouvement UV de l’instance feu. |
| `M_Weapon_Basic` | `m-weapon-basic.vmat` | Surface de modèle non éclairée. Le maître expose le Fresnel, le clignotement et les deux couches de texture. |
| `MI_Weapon_Basic_Fire` | `mi-weapon-basic-fire.vmat` | Surface de lame. L’instance active les deux couches animées de `T_Fire_tile` et leurs réglages de Fresnel et de distorsion UV. |

Les maîtres et leurs instances de rendu partagent leurs shaders. Les valeurs d’instance sont définies dans les `.vmat`. Les matériaux de particules et de ruban existants dans les prefabs gardent leurs réglages validés. Le matériau de lame s’applique directement au mesh. Le prefab `NS_Sword_Fire` ajoute les particules autour de cette lame quand il est attaché au porteur.

L’atlas de couleur du ruban reprend l’EXR Unreal en virgule flottante 16 bits. Le pic HDR de 1534 a été vérifié sur la texture chargée par le matériau. La réfraction du ruban utilise une déformation écran lorsque le renderer capture la couleur de la scène. Les cinq matériaux ont été compilés, chargés et rendus dans s&box.
