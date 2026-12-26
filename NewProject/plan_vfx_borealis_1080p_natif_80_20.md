# Plan VFX — Architecture Borealis (1080p Natif & Règle 80/20)

## 1. Les 3 points de vigilance techniques (Slang / Vulkan / Borealis)

### A. Master Shader unique vs Blend State Vulkan (PSO)
Un seul Master Shader VFX pilote tous les éléments et les paliers de `CorruptionLevel` sans `[Feature]`, `[Specialize]` ni `Material.SetFeature(...)`. Comme le *Blend State* (Opaque/Cutout vs Additif) est figé dans le PSO Vulkan et ne se pilote pas par uniforme :
*   **Master Shader VFX (1 PSO unique) :** couvre la majorité **Opaque / Cutout** dans le *Visibility Buffer* lorsque l'effet en utilise (tous les éléments + `CorruptionLevel` pilotés uniquement par `material.Set(...)`, jamais par `Scene.RenderAttributes.Set`). Le ratio 80/20 est un **plafond pour limiter le transparent (≤ 20 %)**, jamais une obligation d'ajouter de l'opaque s'il n'est pas nécessaire.
*   **Finitions transparentes (20 %) :** déléguées aux shaders fixes des **3 pools `ParticleEffect`** et de **`BeamEffect`** (ou au maximum un mini-shader additif sans permutation, pré-chauffé une fois). Résultat : **zéro compilation PSO en combat**.

### B. Stabiliser les bords Cutout (`clip`) sous CMAA2 en 1080p natif
Sans TAA, FSR, DLSS ni dithering, `clip()` est strictement binaire et peut faire scintiller les découpes fines à distance.
*   **Filtrage avant `clip()` :** utiliser `float fw = fwidth( mask );` pour détecter les zones où le bruit varie plus vite qu'un pixel écran et comprimer le contraste du masque afin d'éliminer les micro-îlots isolés d'un pixel.
*   **Liseré de bordure indexé sur `fwidth()` :** borner la largeur minimale de la bordure d'érosion (incandescente pour le Feu, écume mate pour l'Eau, arête sèche pour le Mana brut) à `max( edgeWidth, fw * 1.5 )` pour que CMAA2 lise un contour continu et stable.

### C. Warmup `PreloadManifest` sur la passe de scène réelle
Sous Vulkan, un PSO dépend de la signature exacte du *RenderPass* (formats de *color* et *depth attachment*). Un warmup effectué sur un `RenderTarget` isolé ou sur une caméra secondaire au format différent risquerait de recompiler un PSO au premier lancement en jeu.
*   **Garde-fou :** inscrire 100 % des matériaux d'éléments, paliers de `CorruptionLevel`, décals et Texture Sheets au `PreloadManifest`, puis exécuter le warmup pendant **2 à 3 frames derrière le panneau Razor opaque de l'écran de chargement directement via la caméra principale de gameplay** (jamais sur un `RenderTarget` isolé ni sur une caméra secondaire au format différent), en rendant au moins une instance active de chaque combinaison fixe (`MasterSpellVfx_Cutout`, mini-shader Additif si utilisé, les 3 pools `ParticleEffect`, `BeamEffect`, `Decal`).
*   **Re-warmup sur changement d'AA :** si le joueur modifie le mode d'anti-aliasing en cours de partie (CMAA2 ↔ MSAA 2×), rejouer 1 frame du rig de warmup à l'application des paramètres graphiques.

---

## 2. Les 5 éléments verrouillés (1 Master Shader + 1 texture RGBA 512×512)

### Positionnement des deux cas tranchés
*   **Mana brut / Arcane (Socle neutre + Spécialisation) :** c'est la magie par défaut que tout joueur possède au départ (renforcement mêlée, impulsions, ondes cinétiques de base). Un joueur qui choisit de s'y spécialiser au lieu d'investir dans un élément physique débloque sa version avancée : **force brute / rendement pur plus élevé et anti-magie** (pression sur la garde, rupture d'incantation, perturbation de Mana), au prix de l'absence d'effets de statut élémentaires (brûlure, terrain détrempé, etc.).
*   **Eau (à la place de Glace) :** sert de socle technique pour l'ajout futur d'autres liquides. Sous contrainte **80/20 sans réfraction (`GrabPass` banni)**, elle est traitée comme de l'**eau dense sous pression et écumante** : surface opaque sombre à très faible *Roughness* (le spéculaire vend le liquide) + bordure d'écume mate sous le seuil Bloom + décals qui mouillent le sol.

### Channel Packing (1 texture 512×512 niveaux de gris, RGB flooding obligatoire)
*   **Canal R :** Bruit doux organique (Perlin/Simplex) — Feu, remous de l'Eau, volutes de Corruption.
*   **Canal G :** Cellules / fractures (Voronoi) — Foudre, veines de Corruption, craquelures d'impact.
*   **Canal B :** Stries directionnelles étirées — flux de l'Eau, Foudre, Impulsions/Dash, traînées d'épée.
*   **Canal A :** Masque d'arêtes nettes / formes géométriques — Mana brut / Arcane, découpes sèches.

### Déclinaison des 5 Materials (zéro nouveau shader)

| Élément (`Material`) | Rôle & Identité | Mix RGBA | Coupe `clip()` & HDR (seuil Bloom 3 à 1,2) | Débris Opaques (Pool 1 / Instancing) & Décals (512×512) |
| :--- | :--- | :--- | :--- | :--- |
| **Mana brut / Arcane** | Socle neutre gratuit au départ ; spécialisation **force brute & anti-magie** (puissance pure, pas d'effet de statut). | `A` + `B` | Découpes géométriques tendues et sèches ; teinte blanc-gris froid / argenté (pas de violet fluo), pic HDR supérieur à 1,2 très bref uniquement au point d'impact ou de rupture. | Fins éclats géométriques / anneaux secs qui se rétractent par érosion ; décal de fracture sèche ou sceau discret au sol. |
| **Feu** | Pression offensive, dégâts sur la durée, zone de déni. | `R` + `B` (tirage vertical) | Érosion organique montante ; corps rouge-braise sombre sous 1,2, cœur fin orange-blanc supérieur à 1,2. | Escarbilles / cendres solides noircies + rares braises additives (gravité négative) ; décal de suie mate avec braises décroissantes. |
| **Eau** | Pression physique / recul sur garde, ralentissement, pont naturel vers le Soin et base des futurs liquides. | `R` (remous) + `B` (flux) | Corps opaque bleu-ardoise sombre à **très faible *Roughness*** (reflets spéculaires vifs, zéro réfraction) ; bordure d'érosion en **écume blanche mate sous 1,2**. | Paquets de gouttes / éclaboussures solides sombres et brillantes (≤ 30 tris, gravité sèche) ; décal PBR qui assombrit le sol et écrase sa *roughness* (effet détrempé). |
| **Foudre** | Vitesse d'exécution, punition d'incantation, choc bref. | `B` + `G` (temps quantifié) | Découpe nerveuse via `BeamEffect` / ruban ; cœur blanc pur supérieur à 1,2 très étroit et court (≤ 0,15 s) pour ne pas aveugler. | Étincelles additives ultra-rapides (≤ 0,15 s) + éclats de roche (trim sheets décor) à l'impact ; décal de brûlure sèche en étoile. |
| **Corruption** | Voie risquée / altération, pilotée en continu par l'uniforme `CorruptionLevel`. | `R` + `G` (défilement lent) | Érosion épaisse et visqueuse, masse sombre mate sous 1,2 + fine veine interne contrastée dosée par `CorruptionLevel`. | Croûtes / éclats sombres partageant les trim sheets de terrain corrompu ; décal sombre organique. |

---

## 3. Recettes corrigées des 6 primitives (Règle 80/20, plafond transparent, zéro réfraction)

> *Rappel :* le ratio 80/20 sert à **limiter la transparence**, pas à imposer de l'opaque là où il est inutile. Si un effet ou une couche (ex. `Aura Ember`) ne nécessite pas de volume opaque, on ne force pas de géométrie opaque artificielle.

Chaque mesh primitif respecte un plafond strict de **≤ 250–300 triangles sans biseau**, un **LOD obligatoire à 20 m** et un découpage serré (6–8 sommets minimum sur tout motif transparent pour bannir les quads vides à plus de 30 %).

| Primitive | Volume principal (80 % Opaque / Cutout) | Finitions (20 % Additif / Pools / Lumière / Décal) | LOD & Culling (15 m / 30 m / Avatars) |
| :--- | :--- | :--- | :--- |
| **Projectile** | 1 noyau Cutout/Opaque (≤ 150 tris, érosion directionnelle + léger *vertex offset* par shader ; goutte massive/jet tendu pour l'Eau, trait sec pour Mana brut). | Fin ruban mesh additif court (UV scroll) + 4–8 étincelles (≤ 0,25 s). **0 lumière** sur projectile spammable ; 1 `PointLight` (≤ 0,5 s) + 1 décal (ring-buffer 32) uniquement sur impact lourd. | 15–30 m : noyau + 40 % particules, 0 lumière/décal. Au-delà de 30 m : silhouette noyau seule ou 1 flash bref. |
| **Onde / Frappe** | 1 croissant/arc mesh Cutout (≤ 250 tris, UV dans le sens du balayage, érosion sèche en 0,2 s ; vague d'eau écumante ou lame d'air/mana) + 4–10 débris solides (pool Opaque : gravier, gouttes, cendres). | Liseré de coupe (HDR supérieur à 1,2 sur Feu/Foudre, écume mate sur Eau) + 6–10 étincelles additives courtes. 0 fumée en version courante ; 3–4 sprites fumée plafonnés max sur impact lourd. | Bascule sur arc simplifié (≤ 80 tris) au-delà de 20 m ; coupure des petits débris. |
| **Zone au sol** | 1 `Decal` (512×512 max : sol détrempé, suie, fracture, corruption) + anneau d'éclats/roches/gouttes solides rendus via **`CommandList.DrawModelInstanced`** (trim sheets de l'Enclave/tuiles ou Master Cutout). | Rares particules additives lentes sur le bord ; 1 `PointLight` courte (≤ 0,5 s) uniquement au déclenchement majeur. | Au-delà de 15 m : 0 décal, 0 lumière. Au-delà de 20 m : silhouette instanciée/anneau Cutout bas uniquement. |
| **Impulsion / Dash** | 1 cône creux ou 2 lames en Cutout pur (≤ 180 tris, canal `B` en érosion rapide sur 0,15 s) + 4–6 éclats solides (gravier, gerbe d'eau, cendres) au point d'appui. Remplace intégralement toute distorsion réfractive. | Fine traînée additive (≤ 0,2 s) + *FOV punch* client. 0 lumière, 0 fumée. | 15–30 m : cône Cutout seul + 40 % débris. Au-delà de 30 m : 1 flash additif unique au départ. |
| **Aura / Posture** | **Zéro sphère ou halo transparent.** En **Tier 0** (`AvatarLodSystem`, cap configurable 12–16 avatars) : fin ruban/lame Cutout ancré sans allocation via `BoneWorldTransforms` + paramètre uniforme sur le shader de l'arme/armure. | Rares étincelles du pool Additif en Tier 0 uniquement. **Tier 1 :** paramètre shader seul (0 particule, 0 mesh VFX). **Tier 2 & hors frustum :** totalement coupé. | Piloté intégralement par le budget d'`AvatarLodSystem`. |
| **Emprise / Lien** | `BeamEffect` ou ruban mesh serré animé par UV scroll (≤ 150 tris, jamais une file de sprites) ancré sur os via `BoneWorldTransforms` + anneau Cutout fin sur la cible. | Flash additif court (≤ 0,25 s) au point d'accroche ; 0 fumée, 0 lumière continue. | Au-delà de 20 m : ruban simplifié sans anneau secondaire ni étincelles. |

---

## 4. Pipeline `ClientVfxSystem` & Garde-fous Borealis

*   **Étanchéité serveur :** 0 composant VFX dans les préfabriqués réseau ; `if ( Application.IsHeadless ) return;` en première ligne de `ClientVfxSystem`.
*   **Réception réseau 30 Hz :** 1 seul événement compact `(SpellVfxId, ElementId, Pos, Dir)` agrégé en fin de tick dans la `SpatialGrid` (cellules **2048 u**) via RPC `Unreliable | DiscardOnDelay | HostOnly`.
*   **Culling CPU avant tout `Emit()` :**
    *   Hors frustum caméra → **0 particule**, **0 lumière**.
    *   **0 à 15 m :** effet complet (mesh + particules + lumière si autorisée + décal).
    *   **15 à 30 m :** mesh + 40 % des particules opaques/additives (modulé par l'option de densité globale), 0 fumée, 0 lumière, 0 décal.
    *   **Au-delà de 30 m :** silhouette mesh simplifiée seule ou 1 flash additif unique.
*   **Pools fixes & discipline mémoire (0 Spawn/Destroy, 0 allocation dans `OnUpdate`) :**
    *   **64** `ModelRenderer` poolés (+ `CommandList.DrawModelInstanced` pour multi-copies ; `SceneDynamicObject` banni).
    *   **3 pools `ParticleEffect` fixes** (Opaque/Débris, Additif, Fumée plafonnée) avec les 4 propriétés verrouillées (`Collision = false`, `Shadows = false`, `FollowerPrefab = null`, `CollisionPrefab = null`), `ApparentSizeFade` et `CameraFadeNear` actifs sur 100 % des transparents.
    *   **16 `PointLight`** max (`Shadows = false`, éviction immédiate de la plus éloignée à la 17e demande).
    *   **32 `Decal`** max en ring-buffer fixe (512×512 max).
    *   **Ancrages sur os :** lecture exclusive de `BoneWorldTransforms` (`ReadOnlySpan`, `GetBoneTransforms()` banni).
    *   **UI :** 100 % événementielle vers le HUD Razor batché (0 `WorldPanel`).
    *   **RenderTarget dédié :** aucun en V1 (pas de passe fumée demi-résolution).

---

## 5. Tableau couperet & protocole de validation en foule

| Métrique | Sort courant / spammable | Gros sort / Impact AoE | Plafond global scène |
| :--- | :--- | :--- | :--- |
| **Meshes VFX (Opaque / Cutout, ≤ 300 tris)** | 1 à 2 meshes simples | 2 à 4 meshes simples | Pool fixe (**64** actifs max) |
| **Particules Opaques (Débris)** | 0 à 6 | 8 à 15 | **250** max |
| **Particules Additives (Étincelles)** | 4 à 10 (≤ 0,25 s) | 12 à 25 (≤ 0,5 s) | **300** max |
| **Particules Alpha-Blend (Fumée)** | **0** | 3 à 6 max (≤ 2 couches, taille bornée) | **60 à 80** max |
| **`PointLight` (sans ombres)** | **0** | 1 max (≤ 0,5 s, rayon court) | **16** max |
| **Décals au sol (512×512 max)** | **0** | 1 max | **32** max (ring-buffer) |
| **Budget GPU VFX (machine de dev)** | — | — | **≤ 0,8 ms** |
| **Budget CPU client VFX (machine de dev)** | — | — | **≤ 0,3 ms** (0 octet alloué) |
| **Frame globale machine de dev (en foule)** | — | — | **≤ 4–5 ms** (y compris 1 % lows) |

**Protocole de validation bloquant :** déclencher **50 copies du sort en boucle** au milieu de **50 à 80 avatars animés** (jamais en scène vide) en **1080p natif sans upscaler**, puis vérifier `overlay_gpu 1`, le profileur CPU `F11` (`ProfileScope` sur `ClientVfxSystem`), `SceneCameraDebugMode.Overdraw`, `QuadOverdraw` et les **1 % lows**. Tant qu'un seuil dépasse, qu'un pic de frame apparaît ou qu'un effet vire au rouge/blanc en Overdraw, le sort est corrigé avant de passer au suivant.