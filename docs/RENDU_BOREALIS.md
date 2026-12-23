# Registre des faits Borealis — Shura

Ce document consigne ce qui est **vérifié** sur le rendu et les shaders dans Shura sous s&box / Borealis.

Règle des statuts :
- **Confirmé (source)** : comportement vérifié directement dans les sources du moteur (`Exports/Borealis-*/core/shaders/` ou `Facepunch/sbox-public`) ou du dépôt.
- **Confirmé (mesure)** : comportement observé et mesuré dans une scène ou un outil du projet (préciser le protocole).
- **Hypothèse** : supposition non encore vérifiée. **Interdit de bâtir un correctif dessus** avant de l'avoir vérifiée.

---

## 1. Architecture des shaders de Shura

*Statut : Confirmé (source) — inventaire des fichiers sous `Assets/shaders/`.*

Shura utilise **20 shaders** sous `Assets/shaders/`, répartis en deux familles :
- **3 surfaces Slang (`import sbox.surface.v1;`)** : `tree_impostor.shader`, `wet_bark.shader`, `wet_foliage.shader`.
- **17 shaders pass-module (`#include "sbox/pass.slangh"`)** :
  - Environnement / eau / feuillage : `foliage_resolve.shader`, `terrain_surface_detail.shader`, `tropical_water.shader`, `wet_foliage_static.shader`, `world_projected_surface.shader`.
  - VFX Feu : `advanced_fire_hit.shader`, `cascade_fireball_aura.shader`, `cascade_fireball_sprite.shader`, `fire_particle.shader`, `fire_slash_ribbon.shader`, `fire_weapon.shader`.
  - VFX Foudre : `lightning_electric.shader`, `lightning_elec_orb.shader`, `lightning_ribbon.shader`.
  - VFX Eau : `water_floor.shader`, `water_ribbon.shader`, `water_sprite.shader`.

---

## 2. Includes partagés à fort impact

*Statut : Confirmé (source) — `Assets/shaders/*.shader` et `Editor/VfxPaletteCompiler.cs`.*

Toute modification d'un `.hlsl` partagé affecte l'ensemble des shaders qui l'incluent :

| Fichier `.hlsl` | Shaders consommateurs |
|---|---|
| `fire_palette.hlsl` | `advanced_fire_hit`, `cascade_fireball_aura`, `fire_particle`, `fire_slash_ribbon`, `fire_weapon` |
| `lightning_palette.hlsl` | `fire_weapon`, `lightning_electric`, `lightning_elec_orb`, `lightning_ribbon` |
| `water_palette.hlsl` | `lightning_electric`, `tropical_water`, `water_floor`, `water_ribbon`, `water_sprite` |
| `vfx_palette.hlsl` | `lightning_electric` |
| `terrain_surface_detail.hlsl` | `terrain_surface_detail` |
| `surface_detail.hlsl` | `world_projected_surface` |
| `ground_wetness.hlsl` | `world_projected_surface` |

- `VfxPaletteCompiler` (`Editor/VfxPaletteCompiler.cs`) met à jour les blocs générés dans `Assets/shaders/<élément>_palette.hlsl` lors de l'enregistrement d'une palette `.vfxpal`, puis recompile les shaders qui l'utilisent.

---

## 3. Couplages globaux C# → Shaders

*Statut : Confirmé (source) — `Code/Environment/SurfaceWetness.cs`, `Code/Environment/FoliageResolveSystem.cs`.*

- **`SurfaceWetness.cs`** pousse une vingtaine d'attributs globaux dans `Scene.RenderAttributes` (humidité globale, overrides feuillage, échelle/irrégularité/contraste/flaques au sol). Tout shader qui lit ces attributs réagit sur l'ensemble de la scène.
- **Passes plein écran (`CommandList` / `GrabFrameTexture`)** : enregistrer un `CommandList` via `camera.AddCommandList(..., Stage.AfterSkybox)` sur toutes les caméras actives affecte l'ensemble du rendu de chaque vue (jeu, revue, éditeur).

---

## 4. LOD automatiques Borealis

*Statut : Confirmé (mesure) — essai comparatif sur `sm_tree_tropic_01` sous s&box 26.12.08a, déc. 2026.*

- **76 modèles** du projet ont été migrés vers un seul LOD0 explicite ; Borealis génère automatiquement 5 à 6 niveaux de géométrie simplifiée par matériau.
- Les billboards qui servaient de dernier LOD ont été retirés des chaînes de rendu.
- **Convention pour les futurs imports** : conserver uniquement le maillage de base (LOD0) et laisser Borealis générer les LOD.

---

## 5. Renderers de particules

*Statut : Confirmé (mesure) — pilotes comparatifs déc. 2026.*

- **`FireParticleBatch`** et **`FireSlashRibbon`** sont conservés face aux renderers natifs (`ParticleSpriteRenderer`, `ParticleTrailRenderer`) :
  - Orientation par la vitesse ou la pose de lame et interpolation cubique de trajectoire pour le ruban Feu.
  - Capture et liaison de `SlashFrame` nécessaires à la réfraction du ruban Eau (`water_ribbon.shader`).

---

## 6. Invariants shaders connus

- **`wet_foliage_static.shader` (`DithersLodFade`)** — *Statut : Confirmé (mesure / historique dépôt)* : `DithersLodFade` a précédemment causé des artefacts de pixels noirs MSAA lors des transitions de LOD (cross-fade). Ne pas le réactiver sans vérification explicite des transitions de LOD avec MSAA actif.
- **Journal de compilation** — *Statut : Confirmé (source)* : avant d'interpréter tout rendu ou de diagnostiquer un défaut visuel, vérifier l'absence d'erreurs de compilation shader ou `describe failed` sur les matériaux dans les journaux s&box (`sbox-dev.log`).

## 7. Masque de découpe des herbes du Tropical Jungle Pack

*Statut : Confirmé (source et mesure).* Dans Unreal, `M_Grass_WIND_PHYSICS` lit le canal A de `Albedo_map` pour `OpacityMask`. L'instance `MI_Grass_01` utilise `T_GroundCover_01_D` (4096 × 4096). Avant le réimport, les cinq variantes `mi_grass_01` à `mi_grass_05` et `mi_grasstall_01` partageaient un masque 1024 × 1024 avec les trèfles et la branche sèche.

Pour le pilote `SM_Grass_01`, le canal A de l'export TGA Unreal a été extrait sans redimensionnement vers un PNG 8 bits vérifié pixel par pixel. Le matériau de revue compile avec ce masque et les autres entrées du matériau existant. Le motif pointillé reste visible avec le masque 4096 × 4096 dans la scène de revue.

*Statut : Confirmé (mesure dans le viewport de revue).* Deux captures Shura du pilote 4096 × 4096 ont été prises au même cadrage. Régler `g_flHashedAlphaEnabled` à `0` sur une copie temporaire du matériau réduit le pointillé sur les brins dans cette vue. Le comportement en mouvement et dans la scène de jeu reste à vérifier avant de généraliser ce réglage.

L'export Unreal et le FBX Shura ont les mêmes triangles UV0 au LOD0 (83 sur 83, à cinq décimales). Le matériau Unreal échantillonne l'albédo via UV0 avec une échelle 1 × 1. La couleur Shura est une image dérivée en 1024 × 1024. Rebrancher le RGB Unreal en 4096 × 4096, en gardant le masque source et le seuil fixe, redonne des brins distincts dans la capture de revue. Les deux variantes compilées exposent un `g_tColor` en 4096 × 4096. Le mécanisme précis qui fait varier la silhouette entre ces deux assemblages reste à établir. La variante de revue utilise le RGB brut, sans reproduire les réglages de teinte et de désaturation de l'instance Unreal.

Les six instances d'herbe Unreal partagent les mêmes textures D/N/S et héritent du seuil de découpe `0,3333` du matériau maître. Le nouveau pilote applique ce seuil dans `g_flAlphaTestReference` et désactive la découpe stochastique via `g_flHashedAlphaEnabled`. Ces deux valeurs sont réglables dans le `.vmat`. Le pilote intègre la teinte, la désaturation et la luminosité de `MI_Grass_01` dans un albédo 4096 × 4096 calculé en espace linéaire. La variation SpeedTree par position et par instance reste à évaluer. La compilation et les valeurs du matériau chargé ont été vérifiées dans s&box.

`g_flAlphaDistanceFadeStrength` permet à chaque matériau de doser l'abaissement du seuil d'alpha avec la distance. La valeur par défaut `1` conserve la courbe existante. Le pilote utilise `0` et conserve le seuil de base `0,3333` de près comme de loin. Ce paramètre concerne le seuil de découpe et reste indépendant de la disparition du clutter à longue distance.

Le matériau Unreal échantillonne `Surface_map` en R pour l'occlusion, en G pour la rugosité (modulée par la couleur des sommets) et en B pour la transmission (modulée par la couleur de transmission). Le pilote conserve les entrées de surface Shura pour isoler la découpe et l'albédo. La normale actuelle Shura correspond à la même carte source, à une résolution réduite.

Le lot des six herbes utilise maintenant un masque commun dédié en 1024 × 1024 et six couleurs de la même taille, dérivés du même atlas Unreal. La réduction du RGB est pondérée par l'alpha et calculée en espace linéaire avant application de la teinte, de la désaturation et de la luminosité de chaque instance. Au seuil `0,3333`, la partie découpée comme opaque représente 21,75 % de l'atlas d'origine et 22,80 % du masque réduit. Les six `.vmat` compilés chargent leurs quatre textures de surface en 1024 × 1024 et désactivent la découpe stochastique ainsi que l'abaissement du seuil par la distance. La scène de revue porte sur `SM_Grass_01`.

Les maîtres Unreal des herbes, des plantes et des feuilles d'arbres ont un seuil `0,3333` avec une découpe issue de l'alpha de l'albédo. Les maîtres des troncs et des rochers sont opaques. Le maître des imposteurs a son propre seuil (`0,5`) et sa propre texture de découpe. Vérifier les overrides des instances avant de reprendre une valeur de maître dans un nouveau lot.

## 8. Réimport du décor Tropical Jungle Pack en 1024

- **Herbes, plantes, fougères, buissons et lianes.** Le RGB et le masque viennent du même atlas source. Le filtrage de la couleur pondère l'alpha en espace linéaire et reprend les valeurs de couleur de chaque instance. Les données de surface existantes sont réduites si nécessaire. Les normales sont moyennées en espace vectoriel et renormalisées. Les matériaux découpés conservent leur seuil à distance et désactivent la découpe stochastique.
- **Feuillage d'arbres.** Les overrides Unreal restent spécifiques au matériau. `MI_Tree_Tropic_FO` et `MI_Tree_Fern01_FO` utilisent `0,4`. `MI_Tree_Palm01_FO` utilise `0,7`. La variante humide tropicale de Shura partage le RGB et le masque du feuillage tropical.
- **Surfaces opaques.** Les rochers, troncs et Rafflesia reprennent l'albédo et la teinte Unreal sans découpe. Les trois instances qui activent la couche de mousse Unreal (`MI_DeadTrunk`, `MI_FallenTree` et `MI_Rock_Sharp_02`) conservent leur apparence de base Shura et leurs textures sont plafonnées à 1024. La couche de mousse dynamique n'est pas portée.
- **Billboards du pack.** Les 19 matériaux vérifiés héritent de `0,3333` dans Unreal. Ils conservent leurs atlas Shura de 128 ou 256, avec un seuil fixe et la découpe stochastique désactivée.
- **Imposteurs Shura.** Les cinq atlas tropicaux 1024 × 1024 sont recalculés à partir des matériaux mis à jour. Les 64 vues de chaque atlas ont une couverture non nulle. Au seuil de l'imposteur Shura (`0,45`), la fraction opaque des atlas diminue de 2,05 à 3,46 points de pourcentage. La transition des arbres vers leurs imposteurs reste à vérifier dans une scène de jeu.

Vérification statique des 70 matériaux de décor traités, dont le lot des herbes, et de leurs 416 entrées de texture, avec une dimension maximale de 1024. Les matériaux ont été compilés avec l'éditeur s&box. Les cinq modèles et matériaux d'imposteur ont été vérifiés après génération. Aucun contrôle image par image n'a été effectué sur le catalogue.



## 9. TAA natif de la scène Visual Study

Le composant `NativeTaaComponent` est installé et désactivé sur les caméras de **Capture Match**, du **menu principal**, de l'**entraînement** et de **Visual Study**. En jeu, les paramètres de Shura activent le composant sur la caméra locale de la scène. Les trois scènes joueur utilisent `BlendAlpha = 0,08`, `MovingBlendAlpha = 0,22`, `HdrVarianceGamma = 1,25` et Halton 16 phases. Le resolve et la copie restent à `BeforePostProcess`. Visual Study conserve son interrupteur de calibration dans l'inspecteur.

- **Préférence locale.** `FileSystem.Data` enregistre l'activation du TAA, l'offset d'exposition (`ExposureOffset`, défaut `0`, plage `[-0,5 ; +2,0]` EV) et la version d'accueil (`OnboardingVersion`) dans `shura-graphics-settings.json`. Le TAA est désactivé sur une nouvelle installation. En autonome, `Application.RenderSettings` permet de suspendre le TAA de Shura quand DLSS ou FSR 3 est sélectionné. Dans le client s&box, la propriété renvoie `null` et le choix du joueur dans Shura pilote le composant.
- **Luminosité et calibration ACES.** *Confirmé (source).* `GraphicsSettingsHud` applique `ExposureOffset` de manière additive sur le `Tonemapping.ExposureCompensation` de la scène active (sans modifier la scène sérialisée, en mémorisant sa valeur de base et en la restaurant à la désactivation). La ConVar `shura_brightness_override` (défaut `true`) sert d'interrupteur A/B. La mire de calibration UI (`BrightnessCalibration`) reproduit les coefficients `ToneMapping_Aces` et l'encodage sRGB de `pp_uber.shader` (Borealis) pour refléter l'offset avant tonemapping.
- **Test de l'accueil.** Les commandes locales `shura_reset_aa_setup` et `shura_reset_onboarding` remettent l'accueil à zéro et rouvrent le flux en 3 étapes sans changer les préférences TAA/exposition. En jeu, Échap ouvre les paramètres via le menu de Shura. Les paramètres et l'accueil donnent accès aux réglages graphiques s&box via `Game.Overlay.ShowSettingsModal( "graphics" )` et au rebinding via `Game.Overlay.ShowBinds()`.

- **Confirmé (source).** `Motion::Get` renvoie une position précédente en pixels. Le resolve applique le déplacement du voisin le plus proche au centre du pixel, puis convertit la position obtenue en UV. Le ciel 2D natif laisse la profondeur à la valeur de fond en Reverse-Z. Le resolve reprojette le rayon du ciel avec `w = 0` dans la matrice inter-images de Borealis. Le compute de copie conserve la classe fond dans l'alpha de l'historique. Le filtre du ciel exclut les échantillons de géométrie et rejette l'historique sous 50 % de couverture de fond. Sources moteur dans l'export Borealis, `sbox/classes/motion.slangh`, `sbox/classes/depth.slangh`, `sbox/view.slangh` et `sky.shader`.
- **Filtres du resolve.** La couleur courante utilise un seul échantillon raster jitteré par pixel de sortie. L'ancien préfiltre bilinéaire introduisait du flou spatial même à caméra fixe. Le resolve lit l'historique à `pixelCenter - sceneVelocityPx` sur la grille fixe. Un résidu inférieur ou égal à 1/32 px par axe est ramené à zéro. L'historique utilise Catmull-Rom à cinq taps, qui se ramène au texel central quand la position reprojetée est exactement alignée. Près d'une silhouette, le ciel vérifie l'alpha de chaque tap actif avant la pondération cubique. Une empreinte mixte utilise le filtre bilinéaire masqué qui exclut le premier plan.
- **Jitter et signe, mesurés dans s&box 26.12.18.** La projection perspective utilise un jitter à 1× via `UseProjectionJitter` en mode final. `RawJitterAmplified` reste à 8× sans réutiliser l'historique. Avec le delta courant moins précédent, la vitesse résiduelle maximale au point de géométrie testé à caméra fixe était de 0,022 px sur 33 frames, contre 1,97 px avec le signe inverse. En jeu autonome local, le résidu maximal à l'arrêt était de 0,011 px. Le déplacement sert à ramener les coordonnées de l'ancienne image raster sur la grille fixe et à séparer le mouvement de scène du jitter.
- **Vérification après retrait du préfiltre.** Une sonde enregistrée dans la même liste que le resolve a comparé `CurrentJitterPx` à la projection GPU et calculé l'adresse d'historique après application du delta. En jeu autonome sur 38 frames à caméra fixe, le jitter courant concordait avec la projection. Le résidu brut maximal était de 0,00014 px, ramené à une adresse décalée de exactement 0 px après le seuil de précision.
- **Lecture du mouvement au centre raster.** Le resolve passe directement le centre du pixel à `Motion::Get` et à la reprojection angulaire du ciel. Le delta courant moins précédent suffit à annuler le jitter. En jeu autonome, la sonde a relevé un résidu brut maximal par axe de 0,0113 px sur 24 frames fixes. Après le seuil de précision, les 3 432 échantillons de géométrie du mode `Velocity` avaient un RGB exactement nul, même avec une amplification de 16×.
- **Historique.** Un changement de résolution, de projection, de mode de diagnostic ou une coupe caméra réamorce l'accumulation. `HistoryRejection` signale cyan pour un historique de ciel valide, bleu pour le ciel sans accumulation, orange pour un historique réinitialisé, rouge pour une reprojection rejetée, et vert pour un historique de géométrie valide. `HistoryDelta` mesure le clipping couleur. En diagnostic, l'historique reçoit la couleur de scène avant l'affichage du diagnostic.
- **Vélocité locale et dilatation.** La lecture locale de `Motion::Get` détermine la validité et le poids de l'historique. Le donneur du 3×3 reste le pixel de profondeur maximale en Reverse-Z. Sa contribution à la reprojection augmente progressivement près d'une silhouette et retombe à zéro dès que sa profondeur s'écarte suffisamment de celle du centre. Le resolve revient à l'adresse locale si la candidate dilatée sort du cadre ou pointe vers un pixel de ciel.
- **Poids et rejet.** Le poids adapté à la vitesse locale monte avec une rampe de 0,5 à 6 px par image, vise 25 % de couleur courante par défaut et reste plafonné à 30 % après pondération HDR. Un historique invalide suit le chemin de rejet et reprend la couleur courante. `ForegroundDilation = 0` utilise seulement la reprojection locale et `MovingBlendAlpha = 0` supprime l'adaptation à la vitesse. Pour la géométrie, le masque `HistoryRejection` dépend de l'adresse locale, quel que soit le réglage de dilatation. Changer ces réglages réamorce l'historique. `AccumulateSky` pilote le resolve angulaire du fond et les transitions ciel/géométrie.
- **Clipping HDR.** Le resolve comprime les couleurs du 3×3 et l'historique déjà rééchantillonné avant le calcul des moments et le clipping YCoCg. Il décompresse l'historique corrigé avant le mélange. `HdrVarianceGamma` vaut 1,25 par défaut pour ce chemin. Désactiver `CompressHdrClipping` rétablit le clipping linéaire et son `VarianceGamma` de 1,15 par défaut. Ce réglage s'applique à tout le resolve.
- **Netteté.** Les objets Sharpen sont désactivés dans `capture-arena.scene` et `visual-study-environment.scene`. Le biais `g_flMipBias` de `wet_foliage_static.shader` est à 0 par défaut, sans surcharge dans les matériaux examinés. La scène de test distincte `minimal.scene` possède un Sharpen actif. En mode final, `taa_cas` lit la même capture non accentuée que la copie d'historique et dessine ensuite sur le framebuffer. `CasStrength` vaut 0,35, est plafonné à 0,5 et désactive la passe à zéro. Le filtre limite sa sortie aux extrema locaux HDR.
- **À vérifier dans Borealis.** La disponibilité de `BorealisObjectMotionOn` à cette passe et la reprojection d'une skybox 3D contenant de la géométrie restent à établir. La classe stockée dans l'historique détecte les transitions fond/géométrie. Le rejet des désocclusions entre deux surfaces géométriques demande une profondeur précédente.

## 10. Coût d’Opaque Forward dans l’éditeur

*Confirmé (mesure, 22 décembre 2026).* Les mesures `perf_gpu` portent sur le segment principal d’**Opaque Forward** dans `capture-arena`, hors mode jeu, sous s&box 26.12.18. La RTX 5070 Ti rend le viewport à 2576 × 1409, en DLAA et sans MSAA. La caméra est à `(-7828,54 ; -4421,10 ; 110,87)`, orientée à `(3,10° ; -34,20° ; 0°)`, avec un champ de vision de 80°. Chaque valeur est une moyenne du profiler sur une fenêtre d’environ deux secondes.

| Essai à caméra fixe | Segment principal |
| --- | ---: |
| `29c7b3b`, première mesure | 7,42 ms |
| `29c7b3b`, fenêtres successives pendant les essais | 6,3 à 8,8 ms |
| Shader et binaire de `wet_foliage_static` au `cb77068`, décor actuel | 8,0 à 8,5 ms |
| Shader et ressources de décor modifiées remis temporairement au `cb77068` | 6,9 à 7,6 ms |
| Matériaux et textures historiques des arbres seuls, shader actuel | 8,0 ms |
| Arbres instanciés et imposteurs masqués temporairement | 3,5 à 4,2 ms |
| `ImpostorStartDistance` à 3 500, 5 000 ou 8 000 unités | 6,9 à 7,7 ms |
| Filtrage anisotrope du feuillage à 4× après compilation | 7,7 ms |

Après réactivation des arbres, le segment principal est remonté à 6,3–6,6 ms. Le second segment **Opaque Forward** est passé de 0,45–0,50 ms pendant le masquage à 0,06–0,11 ms après réactivation. Le masquage isole le coût de la forêt dans cette vue. Les essais de distance ont conservé la forêt visible, sans gain stable par rapport aux 7,0–7,2 ms mesurés après restauration du seuil initial de 13 420 unités.

Le shader `wet_foliage_static` à 8× a donné 6,8–7,0 ms avant l’essai du filtrage à 4× et 6,9–7,1 ms après restauration. Le filtrage à 8× a été rétabli.

*Confirmé (source).* La scène `capture-arena` et le code de visibilité de la végétation ont le même contenu au `cb77068` et au `29c7b3b`. `InstancedTreeForest.UpdatePartition` sélectionne le modèle détaillé ou l’imposteur selon `ImpostorStartDistance`. La propriété `ImpostorEndDistance` est restée à 14 920 pendant l’essai et ne participe pas à cette décision. Le commit `4f1437f` modifie le shader partagé, les matériaux et les textures de végétation. `82fc678` retouche les atlas et les limites des imposteurs. Le TAA de Shura est attaché aux caméras de jeu et aucune passe TAA de Shura n’apparaît dans cette capture du viewport.

La valeur historique de 3–4 ms vient d’une observation sans relevé de cadrage ni de configuration associé. Les essais historiques ont remplacé sur disque les ressources modifiées dans Git. Les ajouts ultérieurs sont restés présents et le rechargement individuel de chaque ressource n’a pas été vérifié. Dans ces conditions, les mesures avec la forêt affichée sont restées au-dessus de 3–4 ms. L’écart observé recoupe la plage de variation de la révision actuelle et ne suffit pas à attribuer la régression à un commit précis.

### Mesure par famille sur la version actuelle

*Confirmé (mesure).* Même résolution, caméra éditeur à `(988,16 ; -8349,32 ; 86,77)`, orientation `(5,40° ; 48,00° ; 0°)`, champ de 80°. Chaque famille a été exclue temporairement par un tag de caméra. La colonne contient la somme des segments Opaque Forward visibles dans `perf_gpu`, arrondie au dixième de milliseconde.

| Famille exclue | Opaque Forward |
| --- | ---: |
| Aucune, références intercalées | 6,7 à 7,5 ms |
| Arbres détaillés | 3,8 à 4,0 ms |
| Imposteurs | 6,7 à 6,9 ms |
| Herbes, plantes et buissons bas | 5,8 à 5,9 ms |
| Objet de rendu du terrain | 6,5 à 6,6 ms |

À 7,08 ms sur le segment principal de la première mesure, le profiler détaillait 0,29 ms de compactage et culling GPU. Le reste du segment est groupé. Les écarts de masquage dépendent de la géométrie révélée derrière les objets exclus et des changements d’occlusion. Ils permettent de classer les familles dans ce cadrage. Les essais ont retiré leurs tags après chaque mesure et la scène est restée en état enregistré.

### Capture RenderDoc du même viewport

*Confirmé (mesure en replay Vulkan, RenderDoc 1.47).* Capture `Shura_Editor_OpaqueForward_frame3281.rdc`, caméra et résolution de la mesure par famille. Une seule instance s&box tournait lors de la capture. L’éditeur était fermé pendant le replay.

- Les 20 draws Opaque Forward les plus longs dans le relevé analysé utilisent le pipeline `wet_foliage_static.shader_c Forward`. Les 24 draws qui lancent le plus d’invocations du shader de pixels utilisent également ce pipeline.
- Le draw le plus lourd du relevé dure 0,84 ms en replay et lance environ 1,42 million d’invocations du shader de pixels pour 2 132 invocations de sommets. Le second dure 0,52 ms pour 794 000 invocations du shader de pixels. Ces compteurs identifient le travail par fragment du feuillage comme cible de mesure.
- Les durées par draw du replay d’une commande indirecte ne constituent pas une ventilation additive des millisecondes du viewport. Le profiler de l’éditeur reste la mesure de référence pour valider un gain sur la passe entière. Le relevé par pipeline ne donne pas les matériaux exacts de chaque draw bindless ni le coût individuel de la découpe alpha, des lectures de texture ou de l’éclairage.

#### Ventilation du travail par pipeline

Les compteurs des sous-draws ont été regroupés par commande Vulkan. L’état du pipeline a été contrôlé au premier draw, au dernier et au draw qui lance le plus d’invocations du shader de pixels. Les deux commandes indirectes de feuillage représentent respectivement 4,54 et 4,63 millions d’invocations du shader de pixels. Les compteurs ci-dessous proviennent du même replay et couvrent les deux segments Opaque Forward.

| Pipeline | Invocations pixel | Invocations sommet | Échantillons passés |
| --- | ---: | ---: | ---: |
| `wet_foliage_static` | 9 164 130 | 126 695 | 1 541 823 |
| `WetBark` | 63 521 | 6 337 | 63 521 |
| `terrain_surface_detail` | 24 471 | 122 500 | 24 471 |
| `TreeImpostor` | 3 | 8 | 3 |

Le feuillage représente 99,0 % des invocations pixel relevées. Son rapport d’environ 5,9 invocations par échantillon passé caractérise la quantité de travail réalisée dans cette vue. Les compteurs agrègent les rejets et l’activité de rasterisation. Ils ne mesurent pas la part imputable au seul `clip` alpha.

Le chemin source lit d’abord l’albédo et le masque de découpe ensemble, avec leurs gradients. Après le test de découpe, il lit la normale et les données de surface, calcule la normale et la rugosité filtrée, puis évalue l’éclairage. La transmission du soleil peut ajouter une quatrième lecture de texture de matériau. Le chemin MSAA n’était pas actif dans le viewport capturé. Les matériaux de feuillage et de lianes du dossier des arbres définissent explicitement `g_flHashedAlphaEnabled` à zéro.

#### Essais d’effets en direct dans le viewport

Deux désactivations temporaires ont été répétées avec une référence avant et après chacune, au même cadrage. Les valeurs sont les écarts du total Opaque Forward par rapport à la moyenne des deux références adjacentes. Un écart négatif indique un gain. Les références couvrent 6,08 à 6,42 ms pour cette session.

| Effet désactivé | Écart au premier essai | Écart au second essai |
| --- | ---: | ---: |
| Spéculaire d’appoint de `wet_foliage_static` | +0,22 ms | −0,14 ms |
| Réponse à l’humidité de la végétation, troncs compris | +0,35 ms | −0,07 ms |

Les deux mesures changent de signe entre répétitions. Aucun gain stable ne se détache pour ces effets. Les attributs ont été relus pendant les essais, puis les valeurs initiales ont été restaurées. Aucun shader ni réglage de scène n’a été enregistré pendant cette série.

#### Découpe, préparation de surface et éclairage du feuillage détaillé

*Confirmé (mesure, caméra éditeur).* Une variante temporaire de `wet_foliage_static` a conservé la géométrie, le test alpha et le chemin Depth d’origine. Un réglage de diagnostic a sélectionné une sortie juste après la découpe, une sortie après la préparation de surface ou le rendu normal privé de la seule transmission solaire ajoutée par le shader. Le premier rechargement à chaud n’a pas activé la variante dans le viewport. Après redémarrage, la sortie après découpe a changé de plus de 10 niveaux au moins un canal RGB sur 41 % d’une capture de contrôle à 512 × 280. Deux captures en mode normal autour de cet essai ne différaient de cette façon que sur 0,01 % de l’image. Seules les mesures après cette vérification figurent ci-dessous.

| Variante temporaire | Opaque Forward, forêt affichée | Opaque Forward, arbres détaillés masqués |
| --- | ---: | ---: |
| Shader complet dans le binaire de diagnostic | 7,19 à 11,51 ms | 6,01 à 6,76 ms |
| Transmission solaire propre au feuillage désactivée | 9,24 à 9,57 ms | 6,43 ms |
| Préparation de surface conservée, éclairage et traitement final du shader contournés | 1,92 à 2,29 ms | 2,57 ms |
| Sortie juste après le test alpha | 1,49 à 1,81 ms | 2,30 ms |

La série avec forêt conserve 1 928 629 triangles à chaque mesure. Le contournement de l’éclairage réduit beaucoup plus le coût observé que le contournement supplémentaire de la préparation de surface. Les fenêtres avec le shader complet varient fortement, ce qui empêche de donner un budget précis par bloc ou de conclure à un gain propre à la transmission solaire. La mesure concerne toute la famille `wet_foliage_static`. Masquer les arbres change aussi la profondeur et le travail des surfaces exposées derrière eux, donc les colonnes ne se soustraient pas pour calculer un coût indépendant des feuilles d’arbres.

*Confirmé (audit des sources et mesure sur FBX).* Sur les cinq modèles tropicaux instanciés, les feuilles conservent environ 38–40 % de la surface des triangles portant leur masque, pondérée par l’aire 3D et échantillonnée en UV0 au seuil du matériau. Les lianes conservent environ 38–52 % selon le modèle et le LOD. Le masque source du feuillage tropical entier couvre 24,9 % de l’atlas à son seuil de 0,40. Ces chiffres décrivent la géométrie et les textures sources, avec échantillonnage au mip 0. Ils ne mesurent pas la couverture à l’écran, ni la proportion de fragments rejetée par le GPU.

Le shader et son binaire d’origine ont été restaurés après l’essai. Le levier prioritaire à vérifier est un éclairage Forward plus léger pour la canopée qui conserve la découpe. L’export moteur montre que `PS_FinalCombinerDoLighting` regroupe le calcul d’éclairage direct, indirect et l’occlusion. La sonde coupe ce bloc avec le traitement final qui suit. Elle ne répartit pas les millisecondes entre ces sous-calculs.

## 11. Animation de vent dans `wet_foliage_static.shader`

*Statut : Confirmé (source) pour le contrat vertex Borealis ; compilation en jeu à vérifier dans l’éditeur s&box.*

- **Pipeline VS partagé.** Dans un shader `pass.slangh` (`Mode( Forward )` et `Mode( Depth, S_MODE_DEPTH )`), `MainVs` appelle `ProcessVertex( input )`, déplace `output.vPositionWs`, recalcule `output.vPositionPs = Position3WsToPs( output.vPositionWs );` puis appelle `FinalizeVertex( output )` (confirmé dans `Exports/Borealis-20261209-001912/core/shaders/sbox/vertex_processing.slangh` et `Assets/shaders/water_floor.shader`). Les passes Forward et Depth (ombres) reçoivent ainsi le même déplacement. `g_flTime`, `g_vWindDirection` et `GetTransformMatrix( input.nInstanceTransformID, input.nBoneIndex.x )` sont disponibles en VS.
- **Modes (`F_WIND_MODE`) :**
  - `0` (*None*, défaut) : VS statique sans surcoût (billboards, `mi_branchdry_01`, `mi_tree_palm_fruit`).
  - `1` (*Grass / Plant Sway*, 24 matériaux : herbes, trèfles, fougères, plantes hors Rafflesia, buissons) : balancement ancré à la racine via la hauteur locale `input.vPositionOs.z / g_flWindHeightScale`, onde directionnelle lente, léger roulis transverse et frémissement des pointes.
  - `2` (*Tree Canopy Flutter*, 10 matériaux : feuillages d’arbres et lianes) : respiration lente et cohérente de la canopée + frémissement localisé des feuilles le long de la normale monde, avec faible amplitude pour rester arrimé aux troncs et branches statiques (`wet_bark.shader`).
- **Exclusions.** `mi_rafflesia_01.vmat` et tous les troncs/écorces (`*_tr*.vmat`, `mi_deadtrunk.vmat`, `mi_fallentree.vmat`) utilisent `wet_bark.shader` et restent immobiles.
- **Interrupteur A/B et invariants.** L’attribut global `ShuraWindStrength` (défaut `1.0`) permet de couper ou doser le vent sans modifier les matériaux. `MainPs` est inchangé (AA, découpe alpha, humidité, rugosité >= 0.51), `DithersLodFade` reste désactivé et `AnimatesVertices` n’est pas activé afin de préserver les réglages actuels de rendu ; les amplitudes restent faibles pour demeurer dans les marges de culling.



## 12. Ombrage de la transmission solaire et recalibrage des herbes

- **Confirmé (source).** Dans Borealis (`Exports/Borealis-20261209-001912/core/shaders/sbox/lighting.slangh`), `PrepareSunShadow` met en cache la visibilité d'ombre solaire dans `s_flSunShadow` pendant `PS_FinalCombinerDoLighting` (y compris sur les faces arrière lorsque `S_TRANSMISSIVE == 1`).
- **Transmission ombrée (`wet_foliage_static.shader`).** `transDirect` (wrap + backlit solaire) reste évalué avant `PS_FinalCombinerDoLighting` pour contenir la pression VGPR, puis est multiplié par `s_flSunShadow` après l'appel afin de respecter les ombres portées sans échantillonnage d'ombre supplémentaire. L'attribut global `ShuraShadowedTransmission` (défaut `1.0`) sert d'interrupteur A/B (`0.0` rétablit l'ancien comportement non ombré).
- **Confirmé (mesure).** Sur les pixels opaques (`alpha >= 0,3333`) de `mi_grass_01/color.png`, la luminance linéaire moyenne est passée de `0,0265` (`cb77068`) à `0,0575` (`4f1437f`), rendant excessifs les anciens boosts des 6 matériaux d'herbe (`mi_grass_01` à `05` et `mi_grasstall_01`). Les paramètres ont été recalibrés : `g_flAmbientBoost` `0.080 -> 0.000`, `g_flTransmissionScale` `2.000 -> 0.900`, `g_flWrapStrength` `0.500 -> 0.300`, `g_flGrassNormalUp` `0.850 -> 0.400`.
- **À vérifier dans l'éditeur s&box.** La recompilation de `wet_foliage_static.shader`, l'absence d'erreur dans `sbox-dev.log` et le rendu visuel de l'herbe en scène restent à confirmer après ouverture de l'éditeur.

## 13. Optimisation Clutter (distance culling) et désactivation DDGI (`capture-arena.scene`)

*Statut : Confirmé (mesure, 23 décembre 2026) — s&box 26.12.18, Borealis, 2576 × 1409, DLSS, RTX 5070 Ti.*

Trois changements appliqués et enregistrés dans `Assets/scenes/maps/capture-arena.scene` :
- **`Clutter · grass`** (`ClutterRenderSettings`) : `EnableDistanceFade = true` (`FadeStartDistance = 1500`, `FadeEndDistance = 2500`).
- **`Clutter · small-plants`** (`ClutterRenderSettings`) : `EnableDistanceFade = true` (`FadeStartDistance = 2000`, `FadeEndDistance = 3500`).
- **`DDGI · Tuiles`** (9 tuiles `IndirectLightVolume`, `ProbeDensity = 3`) : GameObject désactivé (`Enabled = false`).

*Note technique* : `ClutterRenderSettings.UpdateDistanceCulling()` effectue un culling binaire par tuile `SceneModelInstances` (512 × 512) au seuil `FadeEndDistance` (pas de fondu progressif alpha).

### Mesures avant / après (éditeur)

| Vue | Avant (GPU / Opaque Fwd) | Après (GPU / Opaque Fwd) | Gain FPS (GPU) | Instances (avant → après) | Triangles (avant → après) |
| --- | ---: | ---: | ---: | ---: | ---: |
| **View A** (`1005.6, 5073.7, 711.8`) | 18,52 ms / 11,64 ms *(9,49 ms sans DDGI)* | **7,59 ms / 2,48 ms** | **~54 → ~132 FPS** | 83 354 → **11 509** (−86 %) | 4,98 M → **1,42 M** (−71 %) |
| **View B** (`0, 0, 140`) | 11,10 ms / 5,89 ms *(7,31 ms sans DDGI)* | **5,21 ms / 1,20 ms** | **~90 → ~192 FPS** | 81 489 → **12 363** (−85 %) | 4,85 M → **1,29 M** (−73 %) |
| **View C** (`988.2, -8349.3, 86.8`) | 18,37 ms / 11,21 ms | **6,42 ms / 2,17 ms** | **~54 → ~156 FPS** | 119 975 → **13 132** (−89 %) | 7,15 M → **1,20 M** (−83 %) |

*Prochaine étape visuelle* : vérifier en jeu la distance de pop-in des tuiles d'herbe (2 500) et de plantes (3 500) ainsi que la luminosité des zones d'ombre sans DDGI (compensation éventuelle par la skybox / lumière directionnelle).
