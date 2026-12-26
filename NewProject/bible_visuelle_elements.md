# Bible Visuelle des 5 Éléments — Rendu Relativement Réaliste (Charte 80/20)

Ce document verrouille la direction artistique **relativement réaliste** (physiquement crédible, zéro néon cartoon) des 5 éléments et l'audit des assets de **Shura** à reprendre, convertir ou créer.

---

## 1. Les 5 identités élémentaires sous la Charte 80/20

| Élément | Signature réaliste | Volume principal (80 % Cutout / Opaque) | Finitions (20 % Additif / Pools / Décal) |
| :--- | :--- | :--- | :--- |
| **Feu** *(Pilote)* | Courbe corps noir (charbon → rouge-brique → ambre → micro-cœur blanc-chaud), langues ascendantes torsadées. | Noyau dense (`112 tris`) + enveloppe déchirée (`96 tris`) avec **domain warping vertical**, dégradé 3 tons + Fresnel inversé, bordure de coupe HDR `> 1,2`. | Cœur additif fin (`MasterSpellVfx_Additive`), braises fines à gravité négative (`≤ 0,22 s`), escarbilles sombres opaques, `PointLight` chaude `≤ 0,4 s` + décal suie sur impact lourd. |
| **Eau** | Masse dense sous pression, **zéro réfraction**, spéculaire vif sur corps sombre + écume blanc cassé mate. | Corps bleu-ardoise très sombre (`Roughness 0,06`, `0` émission), normale perturbée animée, liseré écume mate (`< 1,0`). | Paquets de gouttes opaques brillantes à gravité lourde, zéro halo bleu fluo, décal PBR détrempé sur impact lourd. |
| **Foudre** | Claquement instantané saccadé (`18–24 pas/s`), lignes brisées rasoir, cœur blanc pur très fin. | Rubans/lames brisées (`B`+`G`, temps quantifié), cœur blanc `> 2,5` très étroit + `BeamEffect` pour les arcs. | Étincelles ultra-rapides (`≤ 0,15 s`), micro-arcs flipbook (`electric-atlas.png`), éclats de roche opaques, décal brûlure étoile. |
| **Mana brut / Arcane** | Force cinétique sèche, géométrie tendue, argent-ivoire désaturé (zéro violet fluo). | Arêtes franches (`A`+`B`, zéro distorsion organique), corps acier/argent mat-satiné `< 1,2`, érosion nette. | Lamelles sèches opaques, traits d'étincelles rectilignes courts (`≤ 0,18 s`), décal fracture sèche/sceau discret. |
| **Corruption** | Goudron/ichor organique lourd, défilement lent, croûte mate + veines internes désaturées. | Silhouette boursouflée (`R`+`G` lent + distorsion visqueuse), corps noir-prune mat (`Roughness 0,78`), veines dosées par `CorruptionLevel`. | Croûtes sombres opaques, rares filaments pourpres sombres lents, décal organique persistant. |

---

## 2. Audit des assets Shura (`Assets/vfx/`)

| Besoin | Existant dans Shura (repris / converti) | Manquant (à créer ou sourcer) |
| :--- | :--- | :--- |
| **Texture Master Cutout RGBA 512×512** | `R` = `fire/textures/fractal_noise.png`<br>`G` = `lightning/textures/weapon-lightning-tile.png` (512)<br>`B` = `fire/textures/weapon_fire_tile.png`<br>`A` = `fire/textures/slash_ice_pattern.png` (512) | Masque géométrique encore plus sec à affiner pour le canal `A` (Mana brut) et veines organiques dédiées pour Corruption si besoin. |
| **Normal map animée** | `water/textures/T_Water_N.png` (256), `T_water_NRM.PNG` (512) | À brancher pour la passe de finition Eau / Corruption (optionnelle, 0 permutation PSO). |
| **Sprites / flipbooks particules** | `fire/textures/spark_mask.png` (256, copié en `t_spell_spark_mask.png`), `flare_mask.png`, `grdbasefire2.png` (2048 → à réduire si utilisé), `lightning/textures/electric-atlas.png` (512), `water/textures/T_raindrop.PNG` (256). | Atlas 2×2 réaliste compact (braise, goutte, étincelle sèche, micro-arc) si un seul pool additif doit mélanger les 5 éléments en foule. |
| **Meshes VFX sculptés (≤ 300 tris + LOD 20 m)** | `sm_ky_cylinderbend04.vmdl`, `sm_ky_sphereharf03.vmdl`, `sm_ky_circle_midpoly.vmdl`, `sm-groundattack-01.vmdl`, `sm-groundattackrock-02.vmdl` (à auditer en triangles). | Primitives sculptées dédiées (`ProjectileShroudLod0` = 96 tris, croissant de frappe, cône dash, 3–4 micro-débris 3D opaques). |
| **Décals PBR 512×512** | Aucun décal PBR sol dédié. | 5 décals réalistes (suie Feu, détrempé Eau, brûlure étoile Foudre, fracture Mana brut, ichor Corruption). |
| **Mini-shader Additif** | Références : `cascade_fireball_aura.shader`, `fire_weapon.shader`, `fire_slash_ribbon.shader`. | `Assets/spell_vfx/shaders/master_spell_vfx_additive.shader` (1 PSO fixe, 0 permutation). |
