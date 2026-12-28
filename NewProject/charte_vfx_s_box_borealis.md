# Charte Technique VFX — s&box & Borealis

Ce document définit les règles strictes de production, de rendu et de validation pour les VFX de sorts afin de garantir un rendu semi-réaliste en **1080p natif** (sans FSR/DLSS), avec un plancher garanti à **60 FPS (1% lows ≤ 16,6 ms)** sur GPU 6–8 Go VRAM en combat d'Enclave (50–80 joueurs) et un repère machine de dev à **≤ 4–5 ms / frame**.

---

## 1. Transparence, Overdraw et Compatibilité 1080p natif (Tolérance quasi zéro)

* **Règle du 80/20 (plafond, non quota) :** lorsque l'effet combine de l'opaque/cutout et du transparent, la transparence doit rester minoritaire (**≤ 20 %** du volume visuel), la majorité étant en **Opaque** ou **Cutout (`clip`)** dans le Visibility Buffer. Ce n'est **pas une obligation d'ajouter de l'opaque** : si un effet (ex. une couche d'étincelles pure comme `Aura Ember`) n'a pas besoin d'opaque, on n'en met pas.
* **Alpha-Blend (fumées, brumes, nuages) quasi interdit :** **0 fumée** par défaut sur les sorts courants ou spammables. Réservé aux impacts majeurs, avec un plafond dur de **60 à 80 sprites alpha-blended actifs sur toute la scène** et jamais plus de **2 couches** superposées au même endroit.
* **Additif sur petite surface uniquement :** réservé aux étincelles, flashs brefs (durée ≤ 0,25 s) et fines traînées. Interdiction absolue des gros halos, auras gonflées ou sphères floues qui couvrent un quart de l'écran.
* **Fading caméra obligatoire sur 100 % des transparents :** `ApparentSizeFade` et `CameraFadeNear` activés partout pour étouffer un sort qui explose dans la caméra avant qu'il ne sature le fill-rate.
* **Zéro quad plein sur les gros effets transparents :** dès que plus de **30 %** d'une texture transparente est du vide autour du motif, le simple carré est banni. Recadrer au ras du motif ou passer sur un **mesh découpé serré (6 à 8 sommets)**.
* **Zéro dithering transparent :** interdiction de la fausse transparence en damier sur les bords de sorts (sans TAA, FSR ni DLSS pour la lisser, elle laisse un grain sale en 1080p natif).
* **Zéro réfraction et zéro distorsion d'écran (`GrabPass`) :** interdiction des ondes de choc réfractives, chaleurs ou boucliers qui copient le framebuffer en cours de rendu.

---

## 2. Shaders Slang, Post-Process et Anti-Stutter (Discipline PSO Vulkan)

* **Architecture à 2 shaders fixes max (0 permutation PSO) :**
  * `MasterSpellVfx_Cutout.shader` (Opaque/Cutout, **`CullMode = NONE` figé**, Visibility Buffer) gère les **80 %** du volume des sorts pour tous les éléments (Feu, Eau, Foudre, Mana brut / Arcane, Corruption) et tous les paliers de `CorruptionLevel` via uniformes (`material.Set(...)`) = **1 seul PSO Vulkan**.
  * Les **20 %** de finitions transparentes/additives passent par les shaders fixes des 3 pools `ParticleEffect`, `BeamEffect` et au maximum **1** mini-shader additif sans permutation (`MasterSpellVfx_Additive.shader`) si des meshes additifs sont nécessaires.
  * **Exception documentée (Option 2 — `master_spell_vfx_spark.shader`, 1 PSO fixe supplémentaire, 0 permutation) :** pour reproduire la découpe animée type `ImpactSpark` sans dépendre des shaders Shura, un shader d’étincelles additif fixe sans `[Feature]` ni `StaticCombo` est autorisé, adossé à une **unique texture `512×512` RGBA BC7** (`t_spell_spark_packed_rgba.png` : `R/G = cloud_blur` en `WRAP`, `B = cloud_dissolve` en `WRAP`, `A = spark_mask` en `CLAMP` sur le plan Alpha séparé BC7), avec protection `pow( max( x, 1e-4 ), ... )`, `CameraFadeNear`, `ApparentSizeFade`, graine UV par particule, pool fixe préalloué zéro-allocation (`SceneCustomObject` unique + tampon `Vertex[]`), et warmup dans la même passe scène principale. **Condition de maintien :** le total VFX reste **≤ 0,8 ms GPU** sans pic PSO au stress-test en foule (50 copies / 50–80 avatars).
  * **Exception documentée (`master_spell_vfx_fire_sprite.shader`, 1 PSO fixe, 0 permutation) :** shader flipbook premultiplied-alpha partagé (Forward uniquement, `CullMode = NONE`, `DepthWriteEnable = false`, `SrcBlend = ONE`, `DstBlend = INV_SRC_ALPHA`, zéro `[Feature]`, zéro `StaticCombo`, zéro `GrabPass`) utilisé par les sprites flammes/cœur/fumée/foudre/eau (`m_spell_fire_flame.vmat`, `m_spell_fire_core.vmat`, `m_spell_fire_smoke.vmat`, `m_spell_fire_zone_flame.vmat`, `m_spell_fire_aura_halo.vmat`, `m_spell_lightning_energy.vmat`, `m_spell_lightning_mist.vmat`, `m_spell_water_body.vmat`, `m_spell_water_detail.vmat`), avec `SoftDepth` Reverse-Z, `CameraFadeNear` et `ApparentSizeFade`.
  * **Exception documentée (`master_spell_vfx_slash.shader`, 1 PSO fixe, 0 permutation) :** shader premultiplied-alpha fixe pour les rubans et flammes de traînées d'armes Feu/Foudre/Eau (`m_spell_fire_slash_ribbon.vmat`, `m_spell_fire_slash_flame.vmat`, `m_spell_lightning_slash.vmat`, `m_spell_water_slash_ribbon.vmat`), zéro `[Feature]`, zéro `StaticCombo`, zéro `GrabPass`, avec `SoftDepth`, `CameraFadeNear` et `ApparentSizeFade`.
  * **Bilan PSO total :** **4 shaders fixes** (chemin CPU de référence) + **3 shaders GPU zéro-permutation** derrière l'interrupteur A/B `spellvfx_gpu_particles` (`spell_vfx_spark_cs.shader` pour la simulation compute des étincelles, `master_spell_vfx_spark_gpu.shader` et `master_spell_vfx_fire_sprite_gpu.shader` pour le Vertex-Pulling `DrawInstancedIndirect` partageant les `.slangh` pixel strictement identiques `spell_vfx_spark_ps.slangh` / `spell_vfx_fire_sprite_ps.slangh`), **0 permutation** ; tout nouvel élément ou profil = un nouveau `.vmat`, jamais un nouveau shader.
  * Ajouter un élément ou un palier de corruption signifie créer un nouveau `Material`, jamais un nouveau shader. `[Feature]`, `[Specialize]` et `Material.SetFeature(...)` sont strictement bannis.
* **Stabilisation analytique du Cutout sous CMAA2 :**
  * Calculer `float fw = min( fwidth( mask ), 0.25 );` avant `clip()` (le plafond à `0.25` évite les lignes parasites sur les coutures d'UV) pour comprimer le contraste des hautes fréquences du bruit et supprimer les micro-îlots isolés d'un pixel au loin ou en angle rasant.
  * Imposer une largeur plancher de `max( edgeWidth, fw * 1.5 )` sur le liseré émissif juste en amont de la coupe pour offrir à CMAA2 un contour continu et stable.
  * Atténuer légèrement l'intensité HDR de cette bordure à mesure que `fw` (ou la distance) augmente afin d'éviter la bave de `Bloom 3` sur les sorts lointains.
* **Jamais de `Scene.RenderAttributes.Set` :** contournement obligatoire sous Borealis (ignoré sur certains shaders custom). Tout se configure via le `Material`.
* **HDR chirurgical :** seul le cœur d'un impact ou d'un éclair dépasse le seuil de `Bloom 3` (au-dessus de 1,2). Le reste du sort reste sous le seuil pour préserver la lisibilité en 1080p natif.
* **Warmup PSO sur la passe de scène réelle :** inscrire 100 % des matériaux d'éléments, paliers de `CorruptionLevel`, `m_spell_fire_spark.vmat` (`master_spell_vfx_spark.shader`), décals et Texture Sheets au `PreloadManifest`, puis exécuter le warmup pendant **2 à 3 frames derrière le panneau Razor opaque de l'écran de chargement directement via la caméra principale de gameplay** (jamais sur un `RenderTarget` isolé ni sur une caméra secondaire au format différent), en rendant au moins une instance active de chaque combinaison fixe (`MasterSpellVfx_Cutout`, mini-shader Additif si utilisé, `master_spell_vfx_spark`, les 3 pools `ParticleEffect`, `BeamEffect`, `Decal`).
* **Re-warmup sur changement d'AA :** si le joueur modifie le mode d'anti-aliasing en cours de partie (CMAA2 ↔ MSAA 2×), rejouer 1 frame du rig de warmup à l'application des paramètres graphiques.

---

## 3. Géométrie des Meshes VFX, Instancing et LODs

* **Plafond géométrique dur :** **≤ 250–300 triangles max** par mesh primitif VFX (sphère, cône, anneau, cylindre, ruban) et zéro biseau inutile pour éviter le Quad Overdraw sur les petits triangles.
* **LODs obligatoires sur les meshes VFX :** bascule sur une silhouette simplifiée (ou coupure des petits débris) au-delà de **20 m**.
* **Partage de matériaux avec le décor :** les débris solides de sorts (pierre, terre, gouttes/éclats solides, cristaux) réutilisent les trim sheets et matériaux de l'Enclave et des tuiles plutôt que d'introduire des textures dédiées.
* **GPU Instancing obligatoire :** dès qu'un sort invoque plusieurs copies d'un même mesh (volée de pics, anneau de cristaux, éclats multiples), le rendu passe par instancing (`CommandList.DrawModelInstanced` ou instancing statique/poolé).

---

## 4. Pools, Discipline CPU Client et Interdits Borealis

* **Zéro émetteur dédié par sort :** **3 pools `ParticleEffect` fixes et préalloués** réutilisés partout (1 Opaque/Débris, 1 Additif, 1 Fumée plafonnée). Un nouveau sort n'ajoute jamais d'émetteur dans la scène — uniquement un preset de données qui appelle `Emit()` sur les pools existants.
* **Zéro `Spawn` / `Destroy` de `GameObject` en combat :** 100 % des particules, meshes de sorts, lumières et décals vivent dans des pools fixes gérés par `ClientVfxSystem`.
* **Zéro allocation C# dans `ClientVfxSystem.OnUpdate` :** pas de `LINQ`, pas de listes ni de tableaux temporaires, pas de lambdas capturantes dans la boucle chaude.
* **Ancrage sur os sans allocation :** pour attacher un VFX à une main ou une lame, **`GetBoneTransforms()` est banni** (alloue un tableau à chaque appel) ; lire exclusivement **`BoneWorldTransforms`** (`ReadOnlySpan` zéro allocation).
* **Retours visuels UI 100 % événementiels :** aucun `WorldPanel` spawné par sort, impact ou dégât flottant ; tout remonte via le bus événementiel vers le HUD Razor batché.
* **4 propriétés verrouillées sur tous les `ParticleEffect` :** `Collision = false`, `Shadows = false`, `FollowerPrefab = null`, `CollisionPrefab = null`. Aucune dérogation.
* **`SceneDynamicObject` strictement banni :** utiliser un pool de `ModelRenderer` ou `CommandList.DrawModelInstanced`.
* **Faisceaux et éclairs :** toujours `BeamEffect` ou ruban mesh animé par UV scroll — jamais une file de sprites alignés.
* **Aucune passe RenderTarget dédiée en v1 :** pas de passe fumée demi-résolution tant que le plafond de 60–80 sprites tient au profileur (et en cas d'ajout futur, taille strictement figée pour éviter le bug Borealis `#12760`).

---

## 5. Lumières dynamiques et Décals

* **`Shadows = false` sur 100 % des lumières de sorts.** Les ombres dynamiques sont réservées exclusivement au soleil directionnel.
* **0 lumière sur les attaques légères / spammables.** Maximum **1 `PointLight`** par sort majeur ou impact lourd, avec une durée **≤ 0,5 s** et un rayon court.
* **Pool global plafonné à 16 `PointLight` simultanées** sur toute la zone (éviction immédiate de la lumière la plus éloignée dès qu'une 17e est demandée).
* **Décals d'impact en ring-buffer fixe :** **32 décals actifs max** au sol sur toute la scène (le 33e recycle le plus ancien), texture **512×512 max**.

---

## 6. Textures VFX et VRAM (Régime sec)

* **Plafonds de résolution non négociables :** **512×512 max** pour les bruits, masques, décals et sprites individuels ; **1024×1024 max absolu** pour un Texture Sheet / Flipbook complet.
* **Zéro texture colorée pour les effets :** 100 % des bruits et masques sont en **niveaux de gris packés dans les 4 canaux RGBA** (1 texture = 4 masques différents). La couleur est injectée uniquement par le `Material` en HDR.
* **RGB flooding obligatoire** sur tous les pixels d'alpha nul des textures VFX pour éliminer tout liséré sombre ou gris au filtrage bilinéaire.

---

## 7. Réseau 30 Hz, Culling de foule et VFX persistants sur Avatars

* **Zéro composant VFX sur `sbox-server` :** aucun `ParticleEffect`, aucune lumière, aucun mesh VFX dans un préfabriqué réseau. Garde-fou `if ( Application.IsHeadless ) return;` en première ligne du `ClientVfxSystem`.
* **1 seul événement réseau compact :** `(SpellVfxId, ElementId, Pos, Dir)` agrégé en fin de tick 30 Hz dans la `SpatialGrid` (cellules 2048 u) via un RPC `Unreliable | DiscardOnDelay | HostOnly`.
* **Coupes franches par distance sur les sorts lancés (avant `Emit()`) :**
  * **0 à 15 m :** effet complet (mesh + particules + lumière si autorisée + décal).
  * **15 à 30 m :** mesh + 40 % des particules opaques/additives, **0 fumée**, **0 lumière**, **0 décal**.
  * **Au-delà de 30 m :** silhouette mesh simplifiée seule ou 1 flash additif unique.
  * **Hors frustum caméra :** **0 particule émise** (test frustum CPU avant tout appel `Emit()`).
* **Couplage des VFX persistants au cap d'avatars haute qualité :** les auras, armes enchantées et particules de `CorruptionLevel` sur personnages suivent le budget d'`AvatarLodSystem` — actifs uniquement sur le **Tier 0 proche** (cap **configurable**, ex. 12–16 avatars max), réduits au seul paramètre shader sans particule en Tier 1, et **totalement coupés** en Tier 2 et hors frustum.
* **Scalabilité exposée en options :** le cap d'avatars avec VFX persistants et le multiplicateur global de densité de particules restent **configurables** (jamais figés en dur).

---

## 8. Tableau couperet et test de validation en foule

Aucun sort n'est validé tant qu'il ne respecte pas ces plafonds ni le stress-test en condition réelle d'Enclave.

| Métrique | Sort courant / spammable | Gros sort / Impact AoE | Plafond global scène |
| :--- | :--- | :--- | :--- |
| **Meshes VFX (Opaque / Cutout, ≤ 300 tris)** | 1 à 2 meshes simples | 2 à 4 meshes simples | Pool fixe (64 actifs max) |
| **Particules Opaques (Débris)** | 0 à 6 | 8 à 15 | 250 max |
| **Particules Additives (Étincelles)** | 4 à 10 (≤ 0,25 s) | 12 à 25 (≤ 0,5 s) | 300 max |
| **Particules Alpha-Blend (Fumée)** | **0** | **3 à 6 max** (taille bornée) | **60 à 80 max** |
| **`PointLight` (sans ombres)** | **0** | **1 max** (≤ 0,5 s) | **16 max** |
| **Décals au sol** | **0** | **1 max** | **32 max** (ring-buffer) |
| **Budget GPU VFX (machine de dev)** | — | — | **≤ 0,8 ms** |
| **Budget CPU client VFX (machine de dev)** | — | — | **≤ 0,3 ms** (0 octet alloué) |
| **Frame globale machine de dev (en foule)** | — | — | **≤ 4–5 ms** (y compris 1% lows) |

### Protocole de validation bloquant (s&box)

1. **Stress-test en foule :** déclencher **50 copies du sort en boucle au milieu de 50 à 80 avatars animés** (jamais dans une scène vide) en 1080p natif sans upscaler, puis contrôler `overlay_gpu 1`, le profileur CPU F11 (`ProfileScope` sur `ClientVfxSystem`), `SceneCameraDebugMode.Overdraw`, `QuadOverdraw` et les **1% lows**.
2. **Test à froid (Cold Cache PSO) :** purger le cache shader compilé, passer l'écran de chargement avec le rig de warmup actif sur la caméra principale, puis déclencher en jeu tous les éléments et paliers de `CorruptionLevel` pour confirmer **zéro pic PSO** supérieur à 16,6 ms.

> **Critère de rejet :** Si les VFX dépassent **0,8 ms GPU** ou **0,3 ms CPU**, si la frame globale dépasse **4–5 ms** sur machine de dev, si un pic de frame ou de compilation PSO apparaît, ou si le sort vire au rouge/blanc en `Overdraw`, on corrige avant de passer au sort suivant.