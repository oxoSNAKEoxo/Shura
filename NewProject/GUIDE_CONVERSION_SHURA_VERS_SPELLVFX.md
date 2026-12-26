# Passerelle : Adapter un VFX Shura à nos contraintes (s&box / Borealis)

Ce document explique **comment faire entrer les VFX existants du projet Shura dans nos contraintes de production**, sans imposer d’architecture, de structure de code ni de méthode d’implémentation précise. Tu es libre de la manière dont tu conçois la solution tant que les principes ci-dessous sont respectés.

---

## 1. Contexte & priorité actuelle

* Les VFX déjà présents dans Shura servent de **référence visuelle et comportementale** (direction artistique : rendu semi-réaliste, pas cartoon).
* Le but est de les adapter pour un nouveau projet **autonome et extractible**, visant du **1080p natif à 60 FPS** (1% lows ≤ 16,6 ms) en combat de masse (**50 à 80 joueurs**).
* **Priorité en cours** : pour l’instant, **on met de côté les plafonds de quantité de particules** (ils seront resserrés plus tard). L’objectif immédiat est de respecter **toutes les autres contraintes** tout en restant visuellement proche des références Shura.

---

## 2. Comment entrer dans chaque famille de contraintes

### A. Transparence & Overdraw (règle du 80/20)

* **80/20 est un plafond, pas un quota** : quand un effet combine opaque/cutout et transparent, la transparence reste minoritaire (≤ 20 % du volume visuel). Il n’est jamais obligatoire d’ajouter de l’opaque là où il n’y en a pas besoin (ex. une couche pure d’étincelles).
* **Coques et volumes principaux** : remplacer autant que possible les surfaces alpha-blend / translucides par de l’**Opaque** ou du **Cutout (`clip`)** dans le Visibility Buffer, avec stabilisation analytique des bords (`fwidth` plafonné à `0.25` avant `clip()`) pour rester propre sous CMAA2.
* **Additif et fumée** : réserver l’additif aux petites surfaces et éclats ; limiter fortement la fumée alpha-blend (absente sur les sorts spammables, réservée aux impacts majeurs).
* **Interdits stricts** : zéro dithering transparent, zéro réfraction / `GrabPass` / distorsion d’écran, zéro quad plein comportant plus de **30 % de vide** autour du motif.
* **Garde-fous caméra obligatoires** : `ApparentSizeFade` et `CameraFadeNear` actifs sur **100 % des transparents** (si un shader custom remplace le rendu standard des sprites, il doit réimplémenter ces fondus).

### B. Shaders & discipline PSO Vulkan

* **Zéro permutation** : pas de `[Feature]`, pas de `StaticCombo`, pas de `Material.SetFeature`, pas de `Scene.RenderAttributes.Set` ni d’`Attribute(...)` globaux.
* **Nombre minimal de shaders fixes** : viser un socle très réduit (1 shader Cutout maître + 1 mini-shader additif fixe si nécessaire). Si un besoin visuel précis (ex. découpe animée de particules, dégradé par pixel cœur clair → bord coloré) ne tient pas avec le rendu standard, un petit shader additif fixe sans permutation est acceptable **à condition de le documenter comme exception** et de le valider au profileur.
* **Variation par matériau** : changer d’élément, de teinte ou de profil d’effet = créer un nouveau matériau (`.vmat`), jamais un nouveau shader ni une permutation.
* **Protection HDR** : protéger tout `pow()` (ex. `pow( max( x, 1e-4 ), p )`) pour éviter les `NaN` susceptibles de produire des carrés noirs dans le Bloom HDR. Seul le cœur chaud dépasse le seuil `Bloom 3` (`> 1.2`).
* **Warmup PSO réel** : précharger 100 % des matériaux, textures et meshes, puis échauffer chaque shader/combinaison fixe **directement sur la caméra principale de gameplay** (jamais sur un `RenderTarget` isolé ni une caméra secondaire).

### C. Textures & VRAM

* **Résolutions plafonnées** : **512×512 max** pour les bruits, masques, décals et sprites individuels ; **1024×1024 max** pour un Texture Sheet / Flipbook complet (les textures Shura `2048×2048` ou EXR 16-bit doivent être réduites et converties).
* **Niveaux de gris stricts (`R == G == B`)** : pas de texture colorée pour les effets. Les masques et bruits sont regroupés (packés) en RGBA ; la couleur est injectée uniquement en HDR linéaire via le matériau ou le shader.
* **Canal Alpha & RGB flooding** : porter la silhouette utile dans le canal **Alpha** et appliquer un **RGB flooding** sur tous les pixels d’alpha nul pour éviter les lisérés sombres/gris au filtrage bilinéaire.
* **Compression & samplers** : privilégier **BC7** (éviter BC1/DXT1 qui crée du bleeding entre canaux). Si plusieurs masques indépendants partagent une texture, isoler la silhouette critique dans le canal **Alpha** (plan séparé en BC7/BC3). Utiliser des samplers distincts si nécessaire (`CLAMP` pour un masque de silhouette, `WRAP` pour des bruits qui défilent).

### D. CPU client, pools & isolation

* **Zéro `Spawn` / `Destroy` de `GameObject` en combat**, zéro émetteur dédié par sort, zéro allocation dans la boucle chaude (`OnUpdate` / rendu).
* **Interdits moteur** : zéro `SceneDynamicObject`, zéro `GetBoneTransforms()` (utiliser `BoneWorldTransforms`).
* **Client uniquement & culling** : garde-fou `Application.IsHeadless` dès l’entrée, culling frustum CPU et paliers de distance (0–15 m complet, 15–30 m réduit sans fumée/lumière/décal, > 30 m silhouette ou flash unique).
* **4 verrous obligatoires sur tous les `ParticleEffect`** : `Collision = false`, `Shadows = false`, `FollowerPrefab = null`, `CollisionPrefab = null`.
* **Autonomie** : ne pas dépendre du code métier, des shaders ni des matériaux de Shura pour garder le nouveau projet proprement extractible.

---

## 3. Pièges factuels à connaître (sources Shura & s&box / Borealis)

* **sRGB vs Linéaire** : les palettes de Shura (`*.vfxpal` / `*_palette.hlsl`) sont écrites en **sRGB**, alors que les matériaux/shaders émettent en **linéaire**. Une couleur sRGB copiée telle quelle paraît beaucoup trop jaune/délavée.
* **Textures Shura opaques** : plusieurs masques/bruits de Shura (`spark_mask`, `fire_mask`, `cloud_blur`, `T_ky_dust02uni_4x4`, etc.) ont `Alpha = 255` partout. La forme utile est dans la luminance RGB et doit être replacée dans l’Alpha si nécessaire.
* **Paramètres répartis à plusieurs endroits dans Shura** : ne jamais se fier à un seul prefab. Les vraies valeurs (échelles globales, multiplicateurs d’impact, surcharges de drag/vitesse/distance fade, courbes de taille/opacité) sont réparties entre :
  1. les prefabs maîtres,
  2. les surcharges des prefabs assemblés,
  3. le code C# des émetteurs (ordre exact des calculs, ex. vélocité calculée avant l’échelle de dispersion, `DistanceFade` mesuré depuis le point de naissance),
  4. les définitions de techniques.
* **Comportements s&box / Borealis à vérifier (ne rien supposer)** :
  * `Particle.DeathTime` est un temps absolu (`BornTime + life`) et doit être réaffirmé dans `OnStep` pour ne pas être écrasé.
  * Un `ParticleEffect` écrase les valeurs posées en code si `ApplyShape`, `ApplyColor`, `ApplyAlpha`, `Damping` ou `StartVelocity` restent actifs.
  * `FaceVelocity` aligne l’axe vertical (`+Y`) de la texture sur le sens de déplacement projeté.
  * Toujours vérifier tout comportement moteur dans les sources Borealis plutôt que de le deviner.

---

## 4. Critère de validation finale

Une fois le rendu visuel validé et proche de la référence Shura :

1. **Réappliquer les plafonds de quantité** définis dans la charte.
2. **Stress-test en foule** : déclencher **50 copies du sort en boucle au milieu de 50 à 80 avatars animés** en 1080p natif sans upscaler.
3. **Contrôles bloquants** : `overlay_gpu 1`, profileur CPU (`F11`), `Overdraw` / `QuadOverdraw`, **1% lows**, et test **Cold Cache PSO**.
4. **Budget cible** : VFX **≤ 0,8 ms GPU**, **≤ 0,3 ms CPU** (0 octet alloué), frame globale machine de dev **≤ 4–5 ms**, **0 pic PSO** > 16,6 ms. Toute exception shader est conservée tant qu’elle tient ce budget.
