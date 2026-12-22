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

- **Préférence locale.** `FileSystem.Data` enregistre l'activation du TAA et la confirmation de l'écran d'accueil dans `shura-graphics-settings.json`. Le TAA est désactivé sur une nouvelle installation. En autonome, `Application.RenderSettings` permet de suspendre le TAA de Shura quand DLSS ou FSR 3 est sélectionné. Dans le client s&box, la propriété renvoie `null` et le choix du joueur dans Shura pilote le composant.
- **Test de l'accueil.** La commande locale `shura_reset_aa_setup` remet la confirmation à zéro et rouvre l'écran sans changer la préférence TAA. En jeu, Échap ouvre les paramètres via le menu de Shura. Les paramètres et l'accueil donnent accès aux réglages graphiques s&box via `Game.Overlay.ShowSettingsModal( "graphics" )`.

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
