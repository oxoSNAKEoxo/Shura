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

## 14. Socle isolé Spell VFX 80/20 (`Assets/spell_vfx/`)

- **Corruption liquide.** Le matériau `m_spell_corruption_shell.vmat` reprend le relief Water dérivé de la normale Shura et le mouvement à deux flux de Water Veil et Water Prison. Le masque linéaire BC7 `t_spell_corruption_flow.vtex` combine cette hauteur, une seconde nappe et un masque de marbrures violettes. Le matériau rouge brun garde une faible rugosité et réserve le vert aux bords humides. Son entrée `NoiseMask` est liée au chargement et sur la sphère taguée VFX Review. Le film habille le personnage et le katana, forme le projectile et la flaque au sol, et s’ouvre en éclaboussure au contact et à l’explosion. Le mode 3 de `master_spell_vfx_slash.shader` réutilise la hauteur Eau pour les filets du dash, de la traînée, du lien et des rides de la zone. Il partage la géométrie des rubans de Magie brute et les protections de profondeur du shader. Les gouttes utilisent le pool élémentaire et l’atlas Eau.
- **Éclaboussures de corruption.** L’impact, l’explosion, le dash et la traînée réutilisent les images animées et la courbe de croissance Water Splash de Shura. L’impact et l’explosion émettent en salve. Le dash et la traînée émettent selon la distance parcourue. Les couches sont réglables dans leurs presets `.svfx` et utilisent la palette rouge brun des gouttes. Le rendu réutilise le tampon Eau après sa soumission, avec un lot par caméra pour les éclaboussures de corruption.
- **Altération.** Le pilote `spell-vfx-alteration-pilot.scene` présente des effets attachés à une cible avec `BeginAlteration` et `EndAlteration`. Le soin canalisé peut animer le lanceur et le receveur ou se jouer sur soi. Le buff et le debuff utilisent des poignées indépendantes et peuvent coexister sur la même lame. Une réserve fixe de 32 instances réutilise le tampon de sommets des VFX de sorts. Les cinq palettes partagent l’atlas Core et le shader sprite existants, avec réduction des particules à mi-distance et extinction au-delà.

- **Magie brute — voile nacré.** Le shader `spell_vfx_arcane_pearl.shader` est une surface translucide fixe partagée par l’aura et l’impact. Les ondulations d’origine pilotent la forme et l’opacité du voile. Une courbe de contraste, appliquée uniquement aux motifs d’émission, accentue leurs transitions en conservant les valeurs noire, médiane et blanche du masque. Le Fresnel fait varier la teinte autour du blanc argenté. Le shader ne lit ni la couleur de scène ni sa copie. La profondeur reste testée, les extrémités des nappes sont fondues et les gradients UV atténuent les détails sous-pixel. Le fondu caméra est indépendant du fondu d’instance. Les éclats réutilisent le pool élémentaire pour la simulation et le shader de sprites existant pour le rendu. Le pilote `spell-vfx-arcane-pilot.scene` anime un personnage et un katana et présente séparément l’impact. VFX Review expose le matériau sur la sphère via `vfx/arcane/materials/pearl-preview.vmat`.
- **Mélange de la surface nacrée (confirmé en éditeur 26.12.26).** L’attribut `Translucent` seul produisait une silhouette opaque. Le mélange `Blend( BlendMode.Alpha )` explicite permet de lire le porteur à travers le voile. Après ce changement, recompiler les deux matériaux pour régénérer leur `ConvertedMaterial` avec la nouvelle disposition du shader.
- **Reflets nacrés.** La surface reçoit le spéculaire de l’éclairage Borealis avec une rugosité plus basse sur les crêtes. La normale de shading suit la pente des plis. Un reflet analytique allongé reste lisible dans les scènes peu éclairées. Le calcul du reflet laisse la géométrie et l’opacité du voile indépendantes.
- **Rubans de magie brute.** Le mode uniforme 2 de `master_spell_vfx_slash.shader` dessine une membrane nacrée procédurale sur les historiques de trajectoire, le lien et les arcs de zone. Il emploie la passe, les fondus de profondeur et de caméra, ainsi que le tampon par vue existants. Les modes Slash et Flame conservent leurs formules. Les préréglages et le contrôle en scène sont détaillés dans `NewProject/BILAN_VFX_MAGIE_BRUTE.md`.

*Statut : Confirmé (source) pour les contrats `sbox.surface.v1` / `surface_passes.slangh` (export Borealis `Borealis-20261209-001912`) ; compilation en éditeur s&box à vérifier à l'ouverture de l'éditeur.*

- **Isolation :** Toutes les ressources du nouveau socle sont regroupées dans `NewProject/` (charte, plan, outils de génération) et `Assets/spell_vfx/` (`shaders/`, `textures/`, `materials/`), sans modifier les 20 shaders ni les VFX Shura existants.
- **Shader maître unique (`Assets/spell_vfx/shaders/master_spell_vfx_cutout.shader`) :**
  - `[Features( FeatureSet.None ), AlphaTest, TwoSided]` sur `public struct MasterSpellVfxCutout : ISurface` (zéro `[Feature]`, zéro `[Specialize]`, zéro `[Attribute]`, zéro `Scene.RenderAttributes.Set`).
  - `Displace( VertexSurfaceInput v )` retourne la **nouvelle position en espace objet** (`v.Position + offset`), conformément à `surface_passes.slangh` (`i.vPositionOs = surface.Displace( v );`).
  - `AntiAliasedEdgeStrength = 0.0` afin de laisser le `clip()` analytique stabilisé (`fw = min( fwidth( mask ), 0.25 )`) piloter la découpe sous CMAA2 sans que `SurfaceAlphaTest` ne le contourne.
  - Toutes les lectures de `NoiseMask` passent par `i.SampleGrad()` avec les gradients scalés.
  - **Option triplanaire sans permutation (`TriplanarScale`, défaut `0.0`, `m_spell_fire.vmat = 0.022`)** : élimine toute couture UV sur les formes arbitraires (sphères, cônes, rochers) via `i.Position` / `i.Normal` (confirmés dans `Exports/Borealis-20261209-001912/core/shaders/sbox/surface.slang:169`) et `SampleGrad` explicite.
- **Texture maître (`Assets/spell_vfx/textures/t_spell_vfx_master_noise_rgba.png`) :** 512 × 512 RGBA niveaux de gris sans couture (`R` fBm organique, `G` Voronoi F2-F1 fractures, `B` stries directionnelles, `A` masque géométrique), générée de façon déterministe par `NewProject/Tools/generate_master_noise_rgba.py` avec RGB flooding.
- **5 matériaux d'éléments (`Assets/spell_vfx/materials/m_spell_*.vmat`) :** `arcane` (Mana brut / Arcane), `fire`, `water`, `lightning`, `corruption` — zéro nouveau shader.
- **Alignement documentaire :** `charte_vfx_s_box_borealis.md` aligné sur l'Eau (remplace Glace) et `plan_vfx_borealis_1080p_natif_80_20.md` aligné sur le warmup PSO via la **caméra principale de gameplay** (jamais un `RenderTarget` isolé).
- **Compilation & runtime vérifiés (s&box 26.12.18, MCP `compile_status`) :**
  - `master_spell_vfx_cutout.shader` compilé et les 5 `.vmat_c` générés sans `describe failed`.
  - Étape 2 (`Code/SpellVfx/ClientVfxSystem.cs`, `SpellVfxTypes.cs`, `SpellVfxManifest.cs`) : pools fixes (64 `ModelRenderer`, 3 `ParticleEffect` verrouillés, 16 `PointLight`, 32 `Decal` ring-buffer, 1 `BeamEffect`), `ApparentSizeFade` (`RangedFloat`) vérifié.
  - Étape 3 (`SpellVfxStressTestHarness.cs`, `SpellVfxStressHud.razor`, `Assets/spell_vfx/scenes/spell-vfx-stress-test.scene`) : 64 avatars, 50 sorts en boucle, 1% low p99 zéro allocation.
  - Étape 4 (`SpellVfxMeshLibrary.cs`, `SpellProjectilePresets.cs`) : primitive `Projectile` sur les 5 éléments (`112 tris` LOD0, `30 tris` LOD1 basculé à 20 m, `48 tris` coquille d'impact lourd), lumière/décal réservés à l'impact lourd ≤ 15 m.
  - **Clarification règle 80/20 :** plafond pour limiter le transparent (≤ 20 %), jamais une obligation d'ajouter de l'opaque s'il n'est pas nécessaire (`charte_vfx_s_box_borealis.md`, `plan_vfx_borealis_1080p_natif_80_20.md`).
  - **Confirmé (source, `sprite_cs.shader:112`) :** `FaceVelocity = true` projette `sprite.Velocity` en espace vue et calcule `atan2( ss.x, ss.y )`, ce qui aligne l'axe vertical (`+Y`) de la texture sur le sens de déplacement.
  - **Reproduction `Aura Ember` sous contraintes + Studio interactif :**
    - Flipbook 16 frames 256 × 256 (budget 4×4 = 1024 × 1024 max Charte §6) généré par `NewProject/Tools/pack_shura_master_noise_rgba.py` : 16 filaments organiques `aura-ember` orientés selon `+Y`, découpés par la formule exacte `aura-ember.vmat` / `fire_particle.shader` (`fire_mask.png` distordu par `fractal_noise.png` défilant, ratio ~`1:3` à `1:5`), curl 2D, RGB pur `(255,255,255)` + signal HDR en Alpha, `border_max == 0` sur les 16 frames (`ember_00`..`ember_15`, `max=255` de `00` à `08`, fondu à `0` en `15`).
  - **3 profils physiques de particules (sur les pools existants, 0 allocation, 0 PSO supplémentaire) :**
    - **Étincelles (`EmitImpactSparks`, Option 2 — shader fixe sans permutation `master_spell_vfx_spark.shader` + exception Charte §2) :**
      - **Texture unique `512×512` RGBA BC7 (`t_spell_spark_packed_rgba.png`, `SrgbRead = false`, générée par `NewProject/Tools/pack_spell_spark_rgba.py`)** : `R/G = cloud_blur` (`WRAP`, `max|R-G|=0`), `B = cloud_dissolve` (`WRAP`), `A = spark_mask` (`CLAMP`, plan Alpha séparé BC7, `>10 = 89,3 %` / `10,7 %` de vide).
      - **Deux samplers distincts** sur la même texture (`g_sSparkClamp` sur `.a`, `g_sSparkWrap` sur `.g`/`.b`).
      - **Garde-fous** : `pow( max( mask, 1e-4 ), g_flEmissionMaskPower )` (anti-NaN Bloom HDR), `CameraFadeNear` + `ApparentSizeFade` réimplémentés dans le shader, graine UV par particule (`TEXCOORD0.w`), `g_flTime` global (0 `Scene.RenderAttributes.Set`).
      - **Rendu poolé zéro-allocation** : `VfxPool_Sparks` simule les particules (`4 verrous` forcés) et un **unique `SceneCustomObject` fixe** + tampon `Vertex[]` préalloué (`MaxAdditiveParticles * 6`) soumet le tout en 1 draw call via `m_spell_fire_spark.vmat` (inscrit dans `SpellVfxManifest` et échauffé dans `BeginPsoWarmup`).
      - *À valider* : compilation shader dans l'éditeur s&box + stress-test en foule (50 copies / 50–80 avatars, `overlay_gpu 1`, `Overdraw`/`QuadOverdraw`, maintien conditionné à VFX ≤ 0,8 ms GPU sans pic PSO).
    - **Test hybride boule de feu Shura (vol + explosion multi-phases, 5 couches uniquement) :**
      - **Meshes projectile Shura** (`sm_ky_sphereharf03.vmdl` scale `(8,8,11)` + `sm_ky_cylinderbend04.vmdl` scale `(7,7,11)`, rotation `Angles(0, -90, 90)`) rendus avec **notre matériau `m_spell_fire.vmat`** (`master_spell_vfx_cutout.shader`).
      - **Traînée en vol** : flammes `FireDust` (~15/s, offset radial `30–50 cm`, axial `-50..0 cm`, vitesse arrière `150–450 cm/s`) + fumée proche (max `80`).
      - **Explosion multi-phases (`ExplosionSlot[16]`, zéro alloc)** : `t=0` (`55` étincelles drag `[2,3]`, `35` flammes `dust_fire`, `30` braises `core` dans rayon `59 u`, lumière + décal) → rampe `dust_fire` `0..0.80 s` (`~75/s` au plateau, `MaxFlameParticles = 256`) → fumée retardée `+0.10..0.40 s` (burst `8` + rampe `~28/s`, plafonnée par `MaxSmokeParticles = 80`). Sans `shockwave`, `flare`, `debris` ni matériaux Shura.
    - **Flammes (`EmitImpactFlames`, `VfxPool_Flames`, inspiré de `impact-flame.prefab` / `ky-hit-shura-fire-dust.prefab`) :** atlas 4×4 `512×512` (`t_spell_flame_atlas.png` issu de `grdbasefire2.png`, `R == G == B`), rendu par le **shader partagé sans permutation `master_spell_vfx_fire_sprite.shader`** (`m_spell_fire_flame.vmat`) pour obtenir le dégradé par pixel cœur blanc-jaune `(1.0, 0.905, 0.506)` → bord rouge-orangé `(1.0, 0.0445, 0.0)`, `pow` protégé, `CameraFadeNear` + `ApparentSizeFade`, 1 draw call préalloué zéro allocation.
    - **Braises (`EmitRisingEmbers`, `VfxPool_Additive`, inspiré de `ExplosionCore` / `T_ky_dust02uni_4x4.png` + `cloud_blur.png`) :** atlas 4×4 `512×512` (`t_spell_braise_atlas.png`, `R == G == B`), partage le **même shader `master_spell_vfx_fire_sprite.shader`** (`m_spell_fire_braise.vmat`, **0 PSO en plus**) pour le même dégradé par pixel cœur clair → bord rouge-orangé.
    - **Fumée (`EmitCappedSmoke`, `VfxPool_Smoke` existant, inspiré de `fireball-smoke.prefab` / `ky-hit-shura-smoke.prefab`) :** flipbook 16 frames `128×128` (`512×512` total, extrait de `smoke-rise-1b.exr`), **strictement niveaux de gris (`R == G == B`) + RGB flooding**, plafond dur Charte §8 maintenu (**6 sprites max** sur impact lourd, **0** sur sort courant, **80 max** scène entière).
    - *Correction moteur confirmée (`FireImpactEffect.cs:383`) :* `Particle.DeathTime` est un temps absolu (`p.BornTime + life`), et non une durée relative. `MaxAdditiveParticles` temporairement relevé à `1024` en phase look-dev (cible Charte : `300`).
    - *Découverte texture :* `Assets/vfx/fire/textures/spark_mask.png` et `fire_mask.png` ont un canal **Alpha = 255 partout** (carré opaque) ; la silhouette organique doit être portée dans le canal **Alpha** avec RGB pur `(255,255,255)` pour `ParticleSpriteRenderer`.
    - **Cendres / charbons noirs (`EmitCinders`, Pool Opaque `DebrisFlake`) :** cône `60°–90°`, `2–5 m/s`, drag fort `3.5`, gravité douce `3 m/s²` + turbulence horizontale X/Y, rotation 3D aléatoire continue, `0.8–1.5 s`, sombre mat avec bord chaud décroissant (`t = 0 → 0.28`).
    - Studio `spell-vfx-fire-pilot.scene` : `1: Étincelles`, `2: Braises`, `3: Cendres`, `4: Complet`.
    - `VfxPool_Opaque` (`DebrisFlake`) : cluster 3D de 4 éclats de braises sombres dispersés (`48 tris` total, Visibility Buffer, 0 overdraw).
    - `spell-vfx-fire-pilot.scene` + `SpellVfxFirePilotShowcase.cs` + `SpellVfxStudioHud.razor` : studio interactif (`1: Aura Ember` par défaut, boucle `1.35 s` + `Espace`, `2: Projectile`, `3: Tir+Impact`, `4: Matériau`, caméra orbitale clic droit + molette + `R`, pause `P`, ralenti `0.1x–1x`, éclairage `Sombre / Crépuscule / Jour`, compteurs Charte temps réel).
    - *À vérifier dans l'éditeur s&box* : recompilation C# et import des 16 textures `t_spell_ember_*.png` (l'outil MCP s&box et `dotnet` hors sandbox n'étaient pas disponibles sur cette session).
- **Reconstruction autonome du pilote Fireball (vol + explosion simplifiée, sans dépendance `Assets/vfx/` ni `Assets/shaders/`):**
  - *Pipeline textures (`NewProject/Tools/build_spell_vfx_fire_assets.py`)* : toutes ≤ 512×512, niveaux de gris stricts (`R == G == B` sur les atlases/fumée/décal, `max|R-G| == 0` sur `t_spell_spark_packed_rgba.png`), `border_max == 0`, RGB flooding complet (`zeroRGB@A0 == 0`). Tight-crop sur `t_spell_flame_atlas.png` (fill moyen 51,6 %), `t_spell_core_atlas.png` (fill moyen 63,3 %), et bbox commune sur `smoke/t_spell_smoke_00..15.png` (fill moyen 35,3 %, extrait de `smoke-rise-1b.exr`). Décal organique `t_spell_decal_soot.png` (512×512).
  - *3 shaders fixes sans permutation (`Assets/spell_vfx/shaders/`)* : `master_spell_vfx_cutout.shader` (`sbox.surface.v1`, `public struct SpellVfxCutoutSurface : ISurface` pour éviter toute collision avec l'archive `ancien/`, érosion de queue `pow(uv.y, 1.6)`, `fwidth` plafonné `0.25`, `pow` protégés), `master_spell_vfx_spark.shader` (exception Charte §2, 2 samplers `CLAMP`/`WRAP`), `master_spell_vfx_fire_sprite.shader` (partagé `DustFire` + `ExplosionCore`, fondu de profondeur doux via `sbox/classes/depth.slangh` sans GrabPass).
  - *Piège Borealis confirmé (`sbox-dev.log`)* : tout fichier `.shader` `ISurface` présent sous `Assets/` (même dans un dossier d'archive `ancien/`) génère un wrapper C# `Sandbox.Surfaces.<StructName>` dont le nom doit être unique dans tout le projet.
  - *Matériaux (`Assets/spell_vfx/materials/`)* : `m_spell_fire.vmat`, `m_spell_fire_trail.vmat` (`g_flTriplanarScale = 0`, flux directionnel nez→queue), `m_spell_fire_spark.vmat`, `m_spell_fire_flame.vmat`, `m_spell_fire_core.vmat`, plus les 4 éléments `arcane`/`water`/`lightning`/`corruption`.
  - *Géométrie & turbulence autonomes (`Code/SpellVfx/`)* : `FireballHeadLod0/1` (`180 / 56 tris`, LOD1 à 20 m), `FireballTrailLod0/1` (`156 / 40 tris`, LOD1 à 20 m), `SpellVfxCurlField.cs` analytique à divergence nulle (zéro fichier binaire Shura).
  - *Runtime & studio (`ClientVfxSystem.cs`, `SpellVfxFirePilotShowcase.cs`, `SpellVfxStudioHud.razor`)* : octogones 8 sommets préalloués (`18 verts/particule`) pour `DustFire` et `ExplosionCore`, `DistanceFade` par particule `200..260 cm`, croissance fumée indépendante du framerate, plafonds de quantité relâchés temporairement en look-dev (`MaxAdditiveParticles = 2048`, `MaxFlameParticles = 1024`, `MaxSmokeParticles = 512`), `dotnet build Code/shura.csproj` vérifié à **0 erreur**.
  - *À vérifier dans l'éditeur s&box* : compilation shader/matériau des 3 `.shader` et 9 `.vmat`, rendu visuel des modes du studio (`spell-vfx-fire-pilot.scene`), puis resserrage des plafonds de particules et stress-test en foule (`spell-vfx-stress-test.scene`, `overlay_gpu 1`, Cold Cache PSO).
- **Correctifs de fidélité cinématique, palette et décal de suie (25 déc. 2026) :**
  - *Confirmé (source, `Exports/Borealis-20261209-001912/core/shaders/sbox/classes/decals.slangh:209-213`)* : l'axe de projection d'un `Decal` Borealis est `+X` local (`decalXLocal = float3(1,0,0)`). `ClientVfxSystem` projette désormais les décals d'impact vers le bas (`Rotation.LookAt(Vector3.Down, Vector3.Forward)`), avec une `DecalDefinition` préallouée unique (`DecalBlendMode.Alpha`, `t_spell_decal_soot.png`) partagée par les 32 slots du ring-buffer et `Decal.Depth` couvrant la hauteur d'explosion (`160 u`).
  - *État par particule zéro-allocation* : les 4 verrous `Collision = false` étant imposés (Charte §4), les champs natifs inutilisés `Particle.StartPosition`, `HitPos`, `HitNormal` et `HitTime` stockent l'état propre à chaque explosion/particule (origine/graine/échelle du curl des étincelles sans écrasement multi-explosions, distance max euclidienne de `DistanceFade`, phase flipbook aléatoire, paramètres fumée sans détourner `p.Angles`).
  - *Recalibrage Shura conforme Charte* : `ShuraFireballFlightScale = 0.6084f`, échelle monde `×2` complète sur `ImpactSpark` (vitesse, taille, gravité, curl), `EmitExplosionSmoke` recalé avec `×2` et vitesse radiale complète, séparation des courbes Vol vs Explosion (zéro flottabilité en vol, `FireAlpha` en vol), tête `FireballHeadLod0/1` étirée au ratio `11/8` (`45,3 u`, `180 / 56 tris`), et interpolation de palette perceptuelle sRGB→linéaire (`pow` protégé) dans `master_spell_vfx_spark.shader` et `master_spell_vfx_fire_sprite.shader`. Zéro permutation PSO, zéro allocation, zéro dépendance Shura.
- **Refonte de l'effet `Core` en nuée volumétrique 3D & correction des directions/vitesses (26 déc. 2026) :**
  - *`t_spell_core_atlas.png` (512×512 RGBA, 4×4)* : abandon de `T_ky_dust02uni_4x4.png` (nuée pré-rendue par cellule) au profit de **16 formes individuelles** de petites particules incandescentes générées à partir de `fractal_noise.png` et `cloud_blur.png` (cellules 0..5 braises rondes, 6..11 flammèches/escarbilles irrégulières, 12..15 éclats compacts en étoile style `flare`). `R==G==B`, RGB flooding (`zeroRGB@A0=0`), `border_max=0`, remplissage moyen `54,3 %` du carré (~`65,6 %` de l'octogone).
  - *Simulation `Core` zéro-allocation (`ClientVfxSystem.cs`)* : remplacement du flash géant + 16 gros sprites par une nuée 3D de **140 petites particules** dans le même draw call octogones (45 % burst radiant serré style `flare` avec drag `3,2..4,5 s⁻¹`, 55 % braises flottantes avec `SpellVfxCurlField` et poussée `+42 u/s²`), cellule fixe entière par particule (`MathF.Floor(p.HitPos.z)`) et scintillement individuel.
  - *Directions, vitesses et échelles corrigées* : verrouillage explicite `ApplyRotation = false`, `Damping = 0`, `Force = false` dans `CreateCustomSimPool` ; échelle d'impact unifiée `ShuraFireImpactScale = 1.0f` ; suppression du biais latéral `Vector3.Left` sur `DustFire` ; plancher de vitesse radiale à `0` sur `DustFire` (`0..4 × 2.5`) et `Smoke` (`0..1.5 × 3`) pour garder un cœur dense ; freinage aérodynamique `exp(-1.35 * dt)` avant poussée thermique `+150 cm/s²` sur la fumée d'explosion.
  - *Ajustement look-dev `DustFire` explosion (26 déc. 2026)* : durée d'émission réduite d'un tiers (`EmissionDuration` : `0.80 s → 0.53 s`), `RampFalloffStart01` conservé à `0.50` (plateau `0..0.265 s`, décroissance linéaire `0.265..0.53 s`).
  - *Ajustement look-dev `Smoke` vol & explosion (26 déc. 2026)* : quantité explosion (`35 + 110/s → 55 + 180/s`), débit vol (`24/s → 30/s`), tailles relevées (`×0.68 → ×0.85` en vol, `×0.72 → ×0.95` en explosion), `baseAlpha` relevé (`0.78–0.98` vol, `0.75–1.00` explosion, fade-in `0.15 s`, clamp `0.98`), teinte ajustée pour la lisibilité sur fond sombre (`0.42→0.20` explosion, `0.22` vol), et drag explosion abaissé (`1.35 → 0.45 s⁻¹`).
  - *Désynchronisation `Smoke` (26 déc. 2026)* : départ flipbook décalé uniquement (`SequenceTime = 0..1`, `SnapToFrame = false`, `Sprite.LoopMode.Loop`, vitesse normale, graine `Emit` aléatoire) ; zéro rotation continue.
  - *Ordre de rendu et mouvement `Smoke` alignés sur Shura (26 déc. 2026)* : remplacement du `ParticleSpriteRenderer` séparé par un unique `SceneCustomObject` (`_translucentRenderer`, calqué sur `AdvancedFireHitRenderGroup`) dessinant dans l'ordre strict **`Smoke → DustFire → Core → ImpactSpark`** (fumée toujours derrière le feu). Atlas `t_spell_smoke_atlas.png` (`512×512` 4×4 niveaux de gris + RGB flooding) et matériau `m_spell_fire_smoke.vmat` réutilisant `master_spell_vfx_fire_sprite.shader` en premultiplied alpha (`g_flAlphaBlendAmount = 1.0`, densité optique exponentielle, interpolation inter-frames fluide, départ aléatoire par `Particle.HitNormal.x`, fondu sol `50 cm`, **0 nouveau PSO**).
  - *Ralentissement & persistance `Smoke` explosion (26 déc. 2026)* : vitesse radiale `0..74 u/s` (`×1.4` au lieu de `×3.0`), drag doux `0.25 s⁻¹`, poussée thermique calme `60 cm/s²` (`24 u/s²`), durée de vie `2.40..4.20 s` (fade-in `0.12`, plateau `0.12..0.65`, dissipation `0.65..1.00`), et durée de boucle studio auto-calibrée sur `.svfx` (`ComputeExplosionDurationSeconds`, plafond `330` frames). Quantité réduite d'un tiers (`explosion : 37 burst + 120/s` ≈ `67` au total, `vol : 20/s`).
  - *Uniformisation colorimétrique & masquage du mesh en vol (26 déc. 2026)* : ajout de `LerpPerceptual` (sRGB→linéaire), `SoftKneeHdr(..., 1.0, 5.0)` et `UnlitMix` (défaut `0`, `0` permutation) dans `master_spell_vfx_cutout.shader` ; `m_spell_fire.vmat` et `m_spell_fire_trail.vmat` alignés sur la palette exacte de `m_spell_fire_flame.vmat` (`g_flUnlitMix = 1.0`). En vol, décalage vers la caméra dans `DrawOctagonAtlasPool` (`+24 u` fumée, `+26 u` flammes) garantissant l'ordre **`Mesh → FlightSmoke → FlightFlames`** sans modifier les explosions.
  - *Piège Borealis confirmé (26 déc. 2026)* : dans `sbox.surface.v1`, `[Color]` convertit automatiquement les valeurs `.vmat` de **sRGB vers linéaire** (contrairement aux shaders `pass.slangh` en linéaire). Écrire `[1.0 0.0445 0.0]` dans `m_spell_fire*.vmat` créait une **double conversion sRGB→linéaire** (vert écrasé ~`41×` → orange fluo). Corrigé avec les valeurs sRGB (`[1.0 0.16 0.0]` → `[1.0 0.244 0.0]` sans bleu → `[1.0 0.956 0.734]`, `BlendStart = 0.34 / 0.36`, `BlendEnd = 0.90`), `LayerMultiplyBlend`/`LayerGain` et `EdgeEmissionStrength` adoucis, et enveloppement de la tête en vol (`axialCm = -35..+35 cm` flammes, `sizeMul 0.65→1.0` / `fadeIn 0.06` fumée de vol).
  - *Avance de naissance en vol (26 déc. 2026)* : flammes `axialCm = +20..+95 cm`, fumée `fwd = +75 cm`, fade-in flammes vol accéléré (`0..0.08→0.55`, `0.08..0.20→1.0`) et pré-émission au spawn (`3` flammes, `2` fumées en `NearFull`) pour éviter que le projectile à `850 u/s` ne dépasse ses particules.
  - *Sort 2 — Zone de Feu au sol (`Assets/spell_vfx/spells/fire-zone.svfx`, 26 déc. 2026)* : 6 couches réutilisant **100 % des shaders/pools fixes Fireball** (**0 nouveau shader, 0 nouveau PSO, 0 allocation en boucle chaude** via `ZoneSlot[16]` et `DecalDefinition` préallouée par slot dans `DecalSlot[32]`). Décal sol `512×512` généré par `build_spell_vfx_fire_assets.py` : `t_spell_fire_zone_ash.png` (cendres sombres, `R==G==B`, RGB flooding, `border_max=0`, rayon visible `DECAL_VISIBLE_RADIUS_RATIO = 0.85`) + `t_spell_fire_zone_embers.png` (carte d'émission RGB **opaque** `alpha=255` avec fond noir `(0,0,0)` hors fissures Voronoi et braises incandescentes).
  - *Pièges Borealis `Decal` confirmés (source `decals.slangh:294-299` et `addons/sandbox/Code/GameLoop/GameManager.Npcs.cs:195-217`, 26 déc. 2026)* :
    1. `material.Emission = lerp(material.Emission, decal_emission.rgb * strength, decal_albedo.a);` — Borealis **ignore `decal_emission.a`** et masque l'émission avec `decal_albedo.a`. Ne jamais appliquer de RGB flooding sur une `EmissiveTexture` de décal (sinon l'émission déborde sur tout le disque de cendres) ; utiliser une carte opaque noire hors zones actives.
    2. Borealis calcule la taille monde d'un décal selon **`DecalDefinition.Width * Decal.Size.x * Decal.Scale`** (`Size` vaut `(1, 1)` par défaut). Fixer `247` dans deux de ces champs donne `247 × 247 = 61 009 u` (zoom géant dans une fissure). Il faut donc garder `DecalDefinition.Width = 1f, Height = 1f`, `Decal.Scale = 1f` et mettre le diamètre monde uniquement dans `Decal.Size = (size.x, size.y)`.
    3. `DecalDefinition.EmissionEnergy` est mis à jour avec `fadeIn * fadeOut` pour que les braises s'estompent en même temps que les cendres (la propriété `ChangeVersion` n'est pas publique en C#).
    4. `ZoneRadiusUnits` (`105 u`) dans `fire-zone.svfx` est la source unique liant diamètre visible du décal (`247 u` texture) et rayon uniforme (`power = 0.50`) de tous les émetteurs (`ZoneFlames`, `ZoneEmbers`, `ZoneSparks`, `ZoneSmoke`). Flammes alignées sur `fire-wall.prefab` (`Colonne basse` : **12 foyers × `29/s` = `348/s`**, burst `36`, durée **`5.0 s`**, falloff `0.75`, vie **`0.25..0.39 s`**, rayon de colonne `24 cm`, vitesse verticale `165..265 cm/s`, `z = 5..15 u`, taille `18..34 × 26..42 u`, `SizeOverLife 1.0→0.3` et `OpacityOverLife 0→0.10 (0.19)→1.0 (0.30)→0`). Fumée (`zone_smoke`) émise directement **au-dessus des mêmes 12 foyers** (`z = 32..46 u`, `jitter 12 u`, `18/s`, délai `0.20 s`, vie `1.8..3.0 s`). Décal sol refait sans Voronoi (cendres/charbon organique par *domain warp* à deux niveaux + poches rougeoyantes, micro-fissures et braises fines, `EmissionEnergy = 2.2`).
  - *Refonte globale des braises (`VfxPool_Core` + `m_spell_fire_core.vmat`, 26 déc. 2026)* : remplacement global (Fireball explosion, Zone de Feu, **Aura de Feu** `fire-aura.svfx` et futurs sorts) inspiré du rendu rouge, fin et dense de `Ember1/2` dans `fire-slash-trail-loop.prefab` (`weapon-ember.vmat`). `m_spell_fire_core.vmat` calibré orange-rouge vif sans composante bleue ni écrêtage blanc HDR (`g_flEmissionIntensity = 5.5`, `g_flHdrKnee = 0.8`, `g_flHdrShoulder = 1.8`, `g_flMaskPower = 0.65`, `g_vLowColor = [1.0 0.035 0.0]`, `g_vCoreColor = [1.0 0.14 0.0]`, `g_flCoreStart = 0.35`, `g_flCoreEnd = 0.90`, `g_flRadialBias = 0.40`). `ApplyCoreStep` et `ApplyAuraParticleStep` (braises uniquement, `aura_sparks` intact) ajoutent la turbulence **Curl 3D** (`freq = 48.16`, zéro alloc via `SpellVfxCurlField.Sample`, force `65 u/s²` sur Aura / `120–140` sur Fireball & Zone) et une courbe `EndOfLife` nette (`0→0.05` fade-in, `0.05→0.65` plein éclat, `0.65→1.0` fade-out, scintillement `0.78±0.22`). Cellules compactes `0..5` uniquement, taille affinée (`0.32..0.72 u` Fireball ×`96` burst, `0.28..0.65 u` Zone `36 / 140/s`, `0.28..0.62 u` Aura `150/s`), décroissance unique `1.0 → 0.40` et `heatBias` plus rouge (`0.85 → 0.10`) dans `DrawOctagonAtlasPool`. **0 nouveau shader, 0 nouveau PSO, 0 allocation**.
  - *Palette `m_spell_fire_aura_halo.vmat` (26 déc. 2026)* : dégradé large et progressif dominé par l'orange saturé (sans cerclage) avec présence rouge renforcée — `g_vLowColor = [0.90 0.015 0.0]` (rouge profond sans bleu) → `g_vCoreColor = [1.0 0.68 0.14]` (blanc-jaune chaud avec bleu retenu), plage `g_flCoreStart = 0.28`, `g_flCoreEnd = 0.96`.


### Pilote Feu — Impulsion de l’impact et foyers de la zone

- **Impact, confirmé dans les sources et dans la scène pilote.** Les éclats du cœur s’éteignent en 0,14–0,24 s. Le départ des flammes se concentre dans un rayon de 4–19 u. Les langues les plus rapides dessinent le front et le freinage puis la poussée verticale laissent les flammes plus larges se dissiper derrière lui. La rampe de 0,32 s est intégrée sur le pas de simulation, y compris au franchissement de sa fin. La fumée part à +0,07 s, se dilate sous l’impulsion radiale, puis ralentit et monte. Sa vie est bornée à 2,45 s.
- **Zone, confirmé dans les sources et dans la scène pilote.** Les 12 foyers fixes associent huit sources basses et quatre sources hautes, à partir des plages de vitesse et des proportions du mur de Shura. Les flammes ont une phase d’atlas indépendante et avancent à cadence fixe. Le mur de référence ne comporte pas de fumée. Les volutes de la zone naissent à la hauteur des mêmes foyers, puis se dilatent pendant leur montée. La durée d’émission de la fumée est calée pour finir avec celle des flammes.
- **Simulation et réglages.** Le runtime d’impact et le studio chargent le même preset Fireball. Les plages de vie, vitesse et taille du cœur, des flammes et de la fumée affectent l’émission concernée. Les essais par déplacement du curseur ont montré que l’âge simulé dépassait parfois la durée de vie alors que la particule occupait encore un slot. L’expiration se fait maintenant explicitement sur l’âge, avec `Particle.Kill()` prévu à cet effet dans le callback moteur. Les matériaux et pools existants restent la base de rendu.
- **Vérification.** Relecture dans le pilote aux principaux temps, avec fumées isolées, et déclenchement direct des deux effets dans la scène de stress puis extinction de toutes les couches. `vfx_quick_check` sur les références Shura donne 60/60 pour le feu et 121/121 pour le catalogue. Le banc de foule avec 64 avatars et 50 copies configurées affiche environ 11,2 ms au 99e percentile sur un essai éditeur. La fumée globale a atteint 109 sprites dans un relevé de ce banc qui inclut les traînées de vol. La validation de production en 1080p natif, avec mesure du coût VFX isolé et cache PSO froid, reste ouverte.

### Zone de Feu — Cadence du mur Shura

- **Émission.** La zone répartit les neuf foyers hauts et les quatre foyers bas de `fire-wall.prefab` sur son disque. Les premiers émettent à 34/s avec une vie de 0,25–0,51 s et une vitesse verticale de 205–545 cm/s. Les seconds émettent à 29/s avec une vie de 0,25–0,39 s et une vitesse de 205–320 cm/s. Les naissances périodiques sont déphasées par foyer. La zone garde sa décroissance en fin d’émission.
- **Animation.** Le matériau dédié de la zone utilise le shader fixe existant et un atlas de 64 images à 30 i/s. La conversion de `grdbasefire2.png` conserve un cadre commun à toutes les images. Elle évite les changements artificiels de taille et de position introduits par l’ancien recadrage image par image. L’atlas 8 × 8, 1024², est en niveaux de gris avec RGB flooding et bords d’alpha nuls. Il est échauffé dans la passe principale via le même pool de flammes.
- **Durée de vie, confirmée par mesure dans s&box.** Le moteur peut retirer les flammes selon la plage native du pool même après modification de `DeathTime`. Pour la zone, `HitTime` cumule l’âge et pilote l’opacité, l’atlas et le retrait. Le suivi de 1 266 naissances sur trois secondes n’a détecté aucun retrait anticipé après la correction. Le nombre de naissances est identique à 30, 60 et 120 pas/s. Le pilote et le déclenchement direct en simulation temps réel atteignent environ 150 flammes simultanées en régime établi, puis les retirent toutes.

### Pilote Feu — Expansion de la fumée et zone à demi-échelle

- **Impact.** La fumée conserve son délai de 0,07 s, avec un départ radial de 55–230 u/s, un gonflement sur 0,48 s et un freinage progressif après le départ. À 0,5 s dans le pilote, le centre des volutes les plus éloignées atteint environ 109 u du point d’impact, contre 63 u avant le réglage. La montée prend le relais quand le mouvement radial ralentit.
- **Zone.** Largeur, hauteur, enveloppe de naissance et vitesse verticale des flammes sont à demi-échelle. Les treize foyers conservent leur rythme et leurs durées de vie. La fumée naît près des pointes des mêmes foyers, accélère vers le haut et s’élargit en montant. À 1,5 s dans le pilote, le sommet de fumée atteint environ 117 u pour des flammes autour de 60 u au plus haut.
- **Simulation, vérifiée dans le pilote et en déclenchement direct.** Les fumées de la zone et de l’impact cumulent leur âge simulé dans `LastHitTime`. Cet âge pilote la durée, l’animation et le pas utilisé pour le freinage et la poussée verticale. Le déclenchement simultané confirme que la fumée d’impact se dissipe, que celle de la zone continue de monter pendant la combustion et que les pools se vident à la fin.

### Pilote Feu — Aura attachée au personnage et à l’arme

- **Composition.** `fire-aura.svfx` expose les braises montantes, les étincelles fines et de petites langues de feu à isoler séparément. Les particules restent proches d’une capsule placée dans le repère du corps ou le long du katana. La scène pilote présente un personnage animé et un katana en mouvement. Le cycle de démonstration conserve les particules lors du retour au début de la trajectoire.
- **Runtime.** Les trois couches réutilisent les pools Core, Sparks et Flames et leurs matériaux existants. L’émission est client uniquement, limitée aux cibles proches et dans le frustum, et priorise les cibles les plus proches si le cap persistant est atteint. Le système peut recevoir le Tier 0 et une pose d’os via `BoneWorldTransforms`. Le pilote utilise les transformations des deux objets de scène. Les particules gardent leur position locale jusqu’au rendu, ce qui transmet la translation et la rotation aux particules déjà émises.
- **Vérification.** Les trois couches ont été observées ensemble et les étincelles en solo dans le pilote. Le déclenchement direct a donné 56 particules sur les deux cibles dans un relevé. Sortir l’arme du frustum, ramener le cap à une cible ou couper le Tier 0 du personnage réduit le nombre de cibles rendues à une. Après retrait des deux auras, les pools concernés reviennent à zéro. Le coût en foule reste à mesurer.

### Aura de Feu — Voile autour des cibles

- **Composition.** `AuraHalo` remplace les petites langues de feu dans `fire-aura.svfx`. La largeur et l’intensité du voile varient de bas en haut. Le profil du personnage affine les extrémités et élargit la bande vers les épaules. Le profil de l’arme suit l’axe du katana. Les braises et les étincelles gardent leurs réglages.
- **Rendu.** Un ruban de 72 triangles par cible est reconstruit autour de l’ancrage, avec un léger retrait en profondeur pour que le modèle masque les recouvrements. Le masque gris 128² a un profil doux et une jonction verticale périodique. Il réutilise le shader de sprites Feu et ses fondus caméra dans le rendu translucide existant. Les halos visibles sont regroupés en un appel de dessin. Le warmup utilise le même matériau sur la caméra principale. Le halo suit l’enveloppe de la cible et ne dépend pas du contour exact du maillage.
- **Vérification.** Deux halos observés sur les cibles mobiles, de face et de trois quarts. En solo halo, les trois pools de particules sont vides. En composition, les braises et étincelles reviennent et le pool de flammes reste vide. Le profilage en foule reste ouvert.

Le halo du personnage utilise des rubans courts sur des liaisons du squelette. Les ancres sont résolues à l’attache et les poses sont lues en `OnPreRender` via `BoneWorldTransforms`. Le pilote peut ainsi se déplacer sur sa chronologie sans que le contour garde les positions d’une image précédente. La lame conserve un ruban unique avec une courbure légère et une variation de largeur près de la garde. Le matériau, les pools et le lot de rendu du halo restent partagés. Le profil de corps est une approximation de la silhouette du modèle Citizen.

La pose suivie a une constante de réponse de 0,15 s. Le bord extérieur du halo s’étire légèrement vers cette pose, et le décalage des braises augmente avec leur âge. Un repositionnement important resynchronise le suivi. En déplacement direct à 36 pouces/s, le retard mesuré est de 4,9 pouces après 0,5 s et s’annule à l’arrêt. Le Dash de Feu amplifie l’étirement du même halo.

### Pilote Feu — Fire Hit de contact

La référence est `Assets/vfx/fire/fire-hit.prefab`, l’impact compact utilisé sur la garde Shura. Le preset autonome `Assets/spell_vfx/spells/fire-hit.svfx` conserve ses trois couches et son échelle de garde de 55 %. Le runtime réutilise les matériaux, atlas et pools Core, Flames et Sparks. La simulation Fire Hit porte les valeurs de contact dans le preset et ses courbes dans `ClientVfxSystem.FireHit.cs`.

| Couche | Portage |
| --- | --- |
| Flash | Un trait fin de 0,16 s, rotation variable et croissance suivie d’une disparition rapide |
| Flammes | Neuf sprites découpés, départ groupé et dérive radiale lente, 0,264–0,44 s |
| Étincelles | Vingt-cinq traits courts, départ radial, freinage 8–9 s⁻¹, gravité et curl, 0,25–0,50 s |

Le déclenchement direct a donné un flash, neuf flammes et vingt-cinq étincelles de près, puis un flash, quatre flammes et dix étincelles au palier intermédiaire. Seul le flash apparaît au loin. Les cinq pools sont vides hors champ et après l’extinction. Les trois couches sont observables séparément dans le pilote. `vfx_quick_check` passe à 60/60 pour le feu. Le rapport global est à 119/121, avec les deux contrôles `Floor` de la famille Eau déjà en échec avant le portage. La validation en foule du coût de ce preset reste ouverte.

### Pilote Feu — Dash et sillage

`fire-dash.svfx` règle un essai de 220 unités (5,59 m) en 0,24 s sur le personnage du pilote. Le contrôleur du pilote pose le personnage à chaque pas de la chronologie. `BeginFireDash` lit un point d'attache sur la cible et l'échantillonne en espace monde. `EndFireDash` termine l'émission à la dernière position enregistrée lorsque le déplacement s'arrête plus tôt. Le preset ne pilote aucun déplacement de gameplay.

Le dash réutilise le suivi à 0,15 s et le contour articulé de l’aura sur le personnage. La ruée renforce le halo existant ou l’affiche temporairement. L’étirement du halo redescend en 0,22 s après le déplacement. Le sillage est une surface continue autour du trajet. Un profil stylisé reprend la silhouette vue de dos avec la tête, les épaules, les bras et les jambes. Les sections successives du profil sont perpendiculaires au trajet et reliées tous les 12 pouces. Seule l’ouverture arrière dessine le contour transversal quand la caméra regarde dans l’axe. Toute la surface réutilise le masque et le lot de rendu du halo et s’efface en 0,46 s. Le pilote cadre le dash de trois quarts arrière.

Les braises (0,48–0,83 s) et les étincelles (0,18–0,31 s) sont semées par distance dans les pools Core et Sparks. Leur impulsion part vers l’arrière et vers les côtés et augmente avec la vitesse de déplacement jusqu’à un plafond. Le freinage réduit leur déplacement et leur allongement au cours de leur vie. Au palier intermédiaire, le sillage utilise un profil moins détaillé, les braises sont réduites et les étincelles coupées. Au loin, le halo se réduit à une silhouette atténuée. Les émissions sont coupées hors champ.

L’ouverture arrière du sillage utilise le même masque sur une bande plus large et à opacité irrégulière. La largeur et la couverture diminuent dans les virages serrés du contour pour limiter les recouvrements entre la tête, les bras et les jambes. La jonction UV ferme le masque au sommet de la silhouette. La comparaison de dos à l’image 21 montre une trace diffuse qui s’efface par zones.

Après 0,10 s de simulation supplémentaire, un test à 950 pouces/s a donné un recul moyen de 14 à 17 pouces pour les braises et de 21 à 22 pouces pour les étincelles présentes. Les braises et les étincelles s’éteignent après leur durée de vie. Les trois couches sont isolables dans le pilote. Le coût en foule reste à mesurer.

### Traînée de Feu (`fire-trail.svfx`)

La traînée adaptative s’attache à un segment `[LocalBase → LocalTip]` (ou un os via `BoneWorldTransforms`, zéro allocation) avec un repli automatique orienté face caméra (`fallbackRadius`) lorsque `Base ≈ Tip`. Pour rester fidèle à `fire-slash-trail` de Shura tout en respectant la charte Borealis, le ruban et les flammes partagent un unique shader fixe à **0 permutation et 0 `GrabPass`** : `Assets/spell_vfx/shaders/master_spell_vfx_slash.shader` (1 PSO Vulkan, `g_flMode = 0` pour le ruban, `1` pour les flammes). Deux textures `512×512` RGBA packées sont générées par `NewProject/Tools/build_spell_vfx_fire_assets.py` :
- `t_spell_fire_slash_ribbon_rgba.png` (`R = slash_ribbon_body`, `G = slash_ribbon_core`, `B = cloud_dissolve`, `A = fractal_noise`) pour `m_spell_fire_slash_ribbon.vmat` (`u = 1 → 0` de la queue vers la lame, `v = 0` à la pointe, `v = 1` à la base, fondu `EndOfLife`).
- `t_spell_fire_slash_flame_rgba.png` (`R = fire_mask`, `G = fractal_noise.g`, `B = fractal_noise.r`, `A = 255`) pour `m_spell_fire_slash_flame.vmat` (sprites allongés alignés sur la vitesse, pivot Niagara `0.5/0.75`, LUTs `FlameScaleLut`/`FlameBellOpacityLut` de Shura et Curl 3D à `31.76`).

Les braises (`trail_embers`) réutilisent le pool `_coreParticlePool` (`m_spell_fire_core.vmat`, cellules `0..5`, look global `Ember1/2`). Les trois couches ont leur propre warmup PSO sur la caméra principale (`_warmupFramesRemaining > 0`) et sont coupées sur discontinuité (`> 256 u`). Le studio pilote `AuraWeapon` seul sur 3 mouvements distincts séparés par des pauses.

L’Aura et le Dash reprennent la turbulence de la Traînée de Feu. Deux champs Curl 3D de fréquence 16 font dériver ensemble les particules de chaque groupe. L’Aura répartit son émission existante entre le contour attaché et les braises qui se détachent en espace monde. Leur naissance est interpolée entre deux poses et favorise le bord arrière. Le Dash émet depuis les bords du sillage et augmente la turbulence après l’impulsion d’éjection. Le bord étiré du halo se déforme et s’amincit par zones avec le masque existant. Les trois effets réutilisent leurs pools et leurs matériaux actuels.

Dans le pilote, une translation de l’Aura sur 0,5 s a laissé 15 braises détachées en vie à l’arrivée. L’arrêt et le repositionnement direct n’en ont créé aucune. La Traînée de Feu a été contrôlée sur la lame, l’Aura sur le personnage et le katana, et le Dash en composition.

### Pilote Feu — Lien entre deux personnages

`fire-tether.svfx` contient un fil de chaleur, des flammes qui glissent de la source vers la cible et des braises qui quittent le lien sur les côtés. `AttachFireTether` reçoit les deux objets et leurs ancrages locaux. Le fil reste tendu entre les poses courantes, avec une légère flèche et une courbure amortie. Les flammes sont dessinées localement le long de la courbe. L’émission des braises reste active lorsque les cibles sont immobiles et interpole les naissances pendant les déplacements. Dès leur départ, les braises vivent en espace monde.

Le fil rejoint le lot du halo, les flammes rejoignent les octogones de la Traînée de Feu et les braises réutilisent le pool Core et le Curl 3D partagé. Le lien préalloue 16 emplacements client. Au palier intermédiaire, le fil comporte moins de segments et les flammes et les braises sont réduites. Au loin, le fil seul reste visible. Une rupture ou la désactivation d’une cible arrête l’émission et fond le lien en 0,24 s. Le test fixe a donné 22 flammes visibles et 37 braises près de la caméra après 0,5 s. Le fil seul subsiste au loin. Les trois couches s’isolent dans le pilote, avec un personnage fixe et un autre qui se déplace sur une boucle de 7 s. Le coût en foule reste à mesurer.

### Pilote Foudre

Les huit primitives Foudre utilisent des tampons préalloués et deux matériaux locaux sur le shader de sprites existant. Le trait et les motifs animés viennent des deux rendus du Bolt de Shura. Dans la zone, les décharges sont composées entre les volutes arrière et avant. Le mélange prémultiplié du matériau de nuage atténue ainsi l’énergie déjà dessinée et les volutes proches d’une frappe s’éclairent. Le nuage reste au palier proche et réutilise les fondus de proximité, de taille et de profondeur. [Bilan du pilote Foudre](../NewProject/BILAN_VFX_FOUDRE.md)

Le Slash de Foudre réutilise le shader fixe du Slash Feu avec les masques de Shura et un tampon préalloué. Sword utilise le maillage original sur le shader maître Cutout, avec une instance du pool de maillages et un échauffement sur la caméra principale. Le Flare du contact et de l’arrivée est isolable dans le pilote.

### Pilote Eau

Le jet, la flaque et l’aura utilisent le shader maître découpé et un masque de hauteur en niveaux de gris dérivé de `T_Water_N.png` de Water Veil et Water Prison. Le relief reprend les deux échelles et les deux vitesses UV opposées du matériau Shura. Le matériau Cutout approxime les normales par la dérivée de la hauteur. La flaque et les nappes de l’aura utilisent des maillages préchargés et des instances prises dans le pool. Le film, l’écume, les gouttes et la fragmentation du Splash réutilisent le shader de sprites fixe. Le Slash Eau utilise ses propres masques de ruban et une approximation du Curl de Shura par âge. Les deux Slash jouent la trajectoire Kwang dans leurs pilotes et utilisent les poses d’arme de l’appelant en jeu. [Bilan Eau](../NewProject/BILAN_VFX_EAU.md)

La flaque utilise un bord à 72 segments, avec deux échelles de relief rapprochant les rides et une rugosité locale de 0,17. Le dash Eau réutilise le masque fragmenté du Splash et le tampon existant. Ses éclaboussures sont échantillonnées par distance à la hauteur du sillage et vivent brièvement en espace monde.

### Mesures avant / après (éditeur)

| Vue | Avant (GPU / Opaque Fwd) | Après (GPU / Opaque Fwd) | Gain FPS (GPU) | Instances (avant → après) | Triangles (avant → après) |
| --- | ---: | ---: | ---: | ---: | ---: |
| **View A** (`1005.6, 5073.7, 711.8`) | 18,52 ms / 11,64 ms *(9,49 ms sans DDGI)* | **7,59 ms / 2,48 ms** | **~54 → ~132 FPS** | 83 354 → **11 509** (−86 %) | 4,98 M → **1,42 M** (−71 %) |
| **View B** (`0, 0, 140`) | 11,10 ms / 5,89 ms *(7,31 ms sans DDGI)* | **5,21 ms / 1,20 ms** | **~90 → ~192 FPS** | 81 489 → **12 363** (−85 %) | 4,85 M → **1,29 M** (−73 %) |
| **View C** (`988.2, -8349.3, 86.8`) | 18,37 ms / 11,21 ms | **6,42 ms / 2,17 ms** | **~54 → ~156 FPS** | 119 975 → **13 132** (−89 %) | 7,15 M → **1,20 M** (−83 %) |

*Prochaine étape visuelle* : vérifier en jeu la distance de pop-in des tuiles d'herbe (2 500) et de plantes (3 500) ainsi que la luminosité des zones d'ombre sans DDGI (compensation éventuelle par la skybox / lumière directionnelle).

---

## 14. Pipeline GPU SpellVfx (`CommandList` unifié + Compute + `DrawInstancedIndirect`)

*Statut : Confirmé (mesure) — `spell-vfx-stress-test.scene`, 64 avatars animés, 21 sorts persistants, 50 casts/s, 2560×1288 DLSS, s&box 26.12.26 / Borealis Vulkan (aucun autre jeu lancé).*

### Faits moteur vérifiés

- **`DrawInstancedIndirect` sans `VertexBuffer` (`SV_VertexID` / `SV_InstanceID`)** : fonctionne en `Stage.AfterTransparent` et `Stage.AfterOpaque` avec Reverse-Z (`DepthEnable = true`, `DepthFunc = GREATER_EQUAL`, `DepthWriteEnable = false`). `bufferOffset` est exprimé en **éléments**, pas en octets (`Sandbox.Engine.xml`).
- **Piège `GpuBuffer.GetDataAsync`** : `BorealisVulkanRenderBackend.ReadBufferAsync` bloque le main thread (`4,26 à 5,18 ms` mesurés lors d'un poll périodique). Ne jamais l'appeler dans la boucle de frame ; utiliser un miroir CPU léger pour le HUD et réserver `GetData`/`GetDataAsync` au diagnostic ponctuel.
- **Piège `Vector3.Forward` vs HLSL** : sous s&box (Z-up, +X avant), `Vector3.Forward` vaut `(1, 0, 0)`, pas `(0, 0, 1)`. L'alignement de `SampleCurl` sur `float3(1, 0, 0)` a fait chuter l'erreur de parité `Spark` à `t = 0,50 s` de `75,11 u` à **`0,000098 u`** (`0,000000 ms` sur l'âge, `0` écart vivant/mort).
- **Transparence (`AfterTransparent` vs `AfterOpaque`)** : exécuter seulement `Spark` en `CommandList` hors du `SceneCustomObject` modifie la composition avec la fumée et les flammes. L'ordre exact (`Smoke → Halos/Ribbons → FireTrailFlames → Flame → ZoneFlame → Core → Sparks → Lightning → Water`) est préservé en regroupant tout le lot dans un `CommandList` unifié (`SpellVfxTranslucent`) et en désactivant `_translucentRenderer.RenderingEnabled`.

### Mesures comparatives par étape (`spellvfx_gpu_particles` `0` vs `1`)

| Étape | `Borealis custom object extract` | `Render` CPU | `Update` CPU | `Particles` CPU | `GPU Translucent / AfterTransparent` | `GPU total` | Compiles runtime |
| --- | ---: | ---: | ---: | ---: | ---: | ---: | ---: |
| **Référence CPU (`0`)** | 3,55 ms | 4,93 ms | 0,55 ms | 0,33 ms | 0,91 ms | 3,52 ms | 0 in 0 ms |
| **Spark GPU seul (`stage 0`)** | 2,91 ms | 3,53 ms | 0,53 ms | 0,19 ms | 0,80 ms (+0,02 ms) | 3,33 ms | 0 in 0 ms |
| **Spark GPU seul (`stage 1`)** | — | — | — | — | 0,73 ms (+0,02 ms) | 3,18 ms | 0 in 0 ms |
| **CommandList unifié (Étape B)** | **0,00 ms** | **0,73 ms** | 3,55 ms | 0,24 ms | **0,11 ms** | **2,56 ms** | 0 in 0 ms |
| **Octogones GPU + active-list (Étapes C–D)** | **0,00 ms** | **0,67 ms** | **3,13 ms** | **0,18 ms** | **0,13 ms** | **2,61 ms** | 0 in 0 ms |
| **Freelist + Multi-cam + SetData batché** | **0,00 ms** | **0,63 ms** | **3,32 ms** | **0,18 ms** | **0,09 ms** | **2,44 ms** | 0 in 0 ms |

*Verdict final stress-test* : `Rating: Good`, `Hitches: 0`, `Issues: []`, `CpuWork P50 = 6,68 ms / P99 = 16,42 ms`, `Gpu P50 = 2,40 ms / Max = 3,02 ms`.

*Interrupteur A/B* : ConVar `spellvfx_gpu_particles` (`true` par défaut, `0` pour repli CPU) et `spellvfx_gpu_stage` (`0 = AfterTransparent`, `1 = AfterOpaque`). Commande de parité : `spellvfx_spark_parity_test`.

