# Analyse d'architecture globale de Shura (méthode dekko)

Date : 10 décembre 2026. Outil : **dekko 1.14.0** (`C:\Users\Clement\.local\bin\dekko.exe`),
cartographie générée dans `.dekko/` (`dekko map .`, map frais, commit `eb36c70`).

## Méthode et périmètre

| Indicateur | Valeur |
|---|---|
| Fichiers indexés | 148 (144 C#, 4 Python) |
| Symboles | 1 062 (1 055 C#, 7 Python) |
| Arêtes d'appel résolues | 1 166 (1 381 tentatives d'appel) |
| Sites d'appel ambigus | 215 (15,6 %) |
| Appels externes non résolus | ~1 631 (C# : les imports sont par construction « externes » chez dekko) |
| Communautés détectées | 7 multi-fichiers + 25 fichiers isolés |

**Limite importante :** le graph d'imports C# n'est pas résolu intra-répo (dekko le gère
comme « external by design »), donc `dekko deps` (0 arêtes import) sous-estime les
dépendances de module. Les signaux fiables ici sont : call graph, communautés, fan-in/fan-out,
`unused`, `ambiguous`, plus la vérification par `grep` sur l'arbre de travail.

**État de l'arbre de travail au moment de l'analyse** : 27 fichiers modifiés + 58 non tracés
(17 C#, 19 préfab `spells/*`, 4 dossiers `Assets/vfx/*/spells/`). Le map reflète l'état
non commité, pas le HEAD.

---

## 1. Architecture — sous-systèmes / modules majeurs

Shura est un jeu d'action multijoueur (64 joueurs, tick 50 Hz) construit sur le moteur
**Sandbox (sbox)** en C# (.NET 11), avec un HUD en Razor (AspNetCore.Components) et un
portage Niagara de VFX.

| Sous-système | Emplacement | Rôle |
|---|---|---|
| **Techniques / cœur du gameplay** | `Code/Techniques/` | Système de techniques : `TechniqueId` (enum, 60 valeurs), `TechniqueCatalog` (dictionnaire statique 60 entrées), `TechniqueCaster` (entrée input), `TechniqueCast`, `TechniqueField`, `TechniqueActions`, `TechniqueObject`, `TechniqueLoadout`, `ElementalZone`, `ElementalDefense`, `DragonBreath`, `GroundTargeting` + 54 fichiers de définition. |
| **Combat** | `Code/Combat/` | `CombatProjectile`, `LobbedProjectile` (deux systèmes distincts), `MeleeSwing`, `CombatHealth`, `CombatStatusEffects`, `CombatFeedback`, `ProjectileProfile`. |
| **Joueur** | `Code/Player/` | `PlayerMovement` (sprint, saut chargé, ruée, déplacement forcé). |
| **Environnement** | `Code/Environment/` | `SurfaceWetness` (seul fichier). |
| **Présentation / VFX de combat** | `Code/Presentation/` | Un composant dédié par effet + HUD Razor (`TechniqueHud`, `CombatHealthHud`, `VfxReviewHud`). |
| **Portage VFX (Niagara)** | `Code/Vfx/` | Émetteurs feu/foudre/eau, `Shared` (TimedVfxEmitter, VfxCurves, VfxPalette, VfxReviewEffect…), `Review` (VfxReviewElement, VfxReviewOverview, SpellReviewCatalog, SpellReviewPreview). |
| **Entraînement** | `Code/Training/` | `PracticeLobby`, `PracticeTrainingBot`, `PracticeTrainingStation`. |
| **Outils d'édition** | `Editor/` | `VfxReviewCatalog`, `VfxQuickCheck`, `VfxReviewWindow`, `VfxPaletteCompiler`, `ClutterByDefinitionTool`, `LodGroupsWindow`, outils MCP (`vfx_quick_check`, `vfx_review_sync`). |
| **Outils VS** | `Tools/HlslPalettePicker/` | Extension Visual Studio (tagging de palettes HLSL). |
| **SourceAssets (portage)** | `SourceAssets/Unreal/vfx/` | Scripts Python de portage depuis Unreal (bake de sprites, extraction de trajectoires) — non exécutés par le jeu. |
| **Contenu** | `Assets/`, `scenes/`, `shura.sbproj` | Préfabs, matériaux, scènes, manifeste du jeu (`PublishUsedAssetsOnly: true`). |

### Communautés détectées (dekko `communities`)

| # | Communauté | Fichiers | Cohésion |
|---|---|---|---|
| 1 | Techniques + Combat + Training (centré sur TechniqueCatalog) | 29 | 0,44 |
| 2 | Definitions + TechniqueField/Cast | 24 | 0,51 |
| 3 | Vfx/Fire + Vfx/Shared (émetteurs) | 20 | 0,66 |
| 4 | Techniques + Presentation (sorts élémentaires) | 19 | 0,58 |
| 5 | Editor + Vfx/Review + FireSlashRibbon | 15 | 0,51 |
| 6 | Definitions + TechniqueObject | 12 | 0,42 |
| 7 | PlayerMovement + techniques de déplacement | 4 | 0,56 |

25 fichiers forment des communautés à fichier unique (voir §6).

---

## 2. Modules critiques (hotspots, load-bearing, fan-in/fan-out)

### Charges portantes (fan-in — le plus appelé)

| Symbole | fan-in | Pourquoi c'est porteur |
|---|---|---|
| `TechniqueCatalog.Get(id)` | **109** | Hub central : toute la game passe par la lecture d'une définition de technique. Tout changement de signature/impact impacte l'ensemble. |
| `FireSlashRibbon.Add(...)` | 49 | Utilité VFX feu très réutilisée (émetteurs + édition + review). |
| `LodGroupsSettings.Load()` | 30 | Chargement des groupes LOD — utilisé depuis 15+ fichiers hors d'`Editor` (couplage Editor→Code). |
| `CombatStatusEffects.Push(...)` | 15 | Application d'effets de statut en combat. |
| `TechniqueObject.Spawn(...)` | 14 | Spawn d'objets persistants. |
| `SpellVfx.Part(...)` | 13 | Accès à une partie d'effet de sort. |
| `TechniqueField.Spawn(...)` | 12 | Spawn de zone/champ. |

### Orchestrateurs (fan-out — le plus appelant)

| Symbole | fan-out | Rôle |
|---|---|---|
| `SpellReviewCatalog.Stages(id)` | 17 | Catalogue de révision des sorts (VFX Review) — **mais le classeur entier est mort** (voir §6). |
| `TechniqueCaster.RequestTechnique(...)` | 13 | **Cœur du déclenchement** d'une technique. |
| `VfxReviewOverview(...)` | 12 | Aperçu VFX Review. |
| `PlayerMovement.PreInput()` | 8 | Pré-input du joueur. |
| `PerceeChargee.TickCharge()` | 8 | État de charge. |
| `ElementalZone.OnUpdate()` | 8 | Mise à jour par frame d'une zone élémentaire. |

### Concentration d'arêtes par fichier (appel entrant + sortant)

| Fichier | Arêtes |
|---|---|
| `Code/Techniques/TechniqueCatalog.cs` | 111 |
| `Code/Vfx/ElementalSpellVfx.cs` | 95 |
| `Editor/LodGroupsWindow.cs` | 78 |
| `Code/Vfx/Fire/FireImpactEffect.cs` | 76 |
| `Code/Vfx/Shared/SpellVfxPart.cs` | 73 |
| `Editor/ClutterByDefinitionTool.cs` | 72 |
| `Code/Vfx/Fire/CascadeFireballEmitter.cs` | 69 |
| `Code/Techniques/TechniqueCaster.cs` | 68 |
| `Code/Vfx/Fire/FireSlashRibbon.cs` | 65 |
| `Code/Vfx/Review/VfxReviewCatalog.cs` | 56 |

### Fichiers les plus gros

| Fichier | Lignes |
|---|---|
| `Code/Vfx/Fire/AdvancedFireHitEmitter.cs` | 660 |
| `Code/Vfx/Fire/CascadeFireballEmitter.cs` | 630 |
| `Code/Vfx/Fire/FireSlashTrailEffect.cs` | 476 |
| `Code/Vfx/Fire/FireImpactEffect.cs` | 443 |
| `Code/Vfx/Review/VfxReviewHud.razor` | 410 |
| `Code/Vfx/Lightning/LightningSpriteEmitter.cs` | 382 |
| `Editor/LodGroupsWindow.cs` | 367 |
| `Editor/ClutterByDefinitionTool.cs` | 361 |
| `Code/Combat/MeleeSwing.cs` | 353 |
| `Code/Vfx/Water/WaterSpriteEmitter.cs` | 344 |

→ Concentration élevée dans `Code/Vfx/Fire` (6 fichiers > 330 lignes) : risque de
complexité et de conflits de fusion.

---

## 3. Graph d'appels principal

### Démarrage du système

**Pas de `main()` unique.** Le moteur Sandbox pilote les **callbacks de cycle de vie**
(`OnStart`, `OnUpdate`, `OnFixedUpdate`, `OnDisabled`, `OnDestroyed`) sur chaque composant.
Le graph d'appel est donc « en étoile » autour de ces callbacks (ce qui explique un bon
part de l'`unused` : ~100 callbacks moteur statiquement « inutilisés »).

Chaîne de démarrage (vérifiée) :

1. `shura.sbproj` → `StartupScene = scenes/multiplayer-practice.scene`.
2. La scène contient `PracticeLobby` qui spawn les joueurs depuis `prefabs/practice-player.prefab`.
3. Ce prefab porte **13 composants** (vérifié dans le JSON) :
   `Sandbox.PlayerController`, `Sandbox.Rigidbody`, `Sandbox.Movement.MoveModeWalk`,
   `Shura.BasicProjectileAttack`, `Shura.BasicMeleeAttack`, `Shura.CombatHealth`,
   `Shura.PlayerMovement`, `Shura.CombatStatusEffects`, `Shura.TechniqueCaster`,
   `Shura.CombatFeedback`, `Sandbox.CapsuleCollider`, `Sandbox.BoxCollider`,
   `Sandbox.SkinnedModelRenderer`.
4. Le moteur appelle leurs callbacks de cycle de vie à chaque tick → le jeu démarre.

### Chemins d'appels majeurs (vérifiés par `dekko trace`)

1. **Boucle de gameplay :**
   `TechniqueCaster.OnUpdate` → `TechniqueCaster.TryRequestTechnique` →
   `TechniqueCaster.RequestTechnique` (Rpc.Host, OwnerOnly) →
   { `TechniqueCast.LaunchProjectile` → `CombatProjectile.StartCast` **ou**
   `TechniqueCast` → `MeleeSwing` } puis par tick :
   `CombatProjectile.OnFixedUpdate` → `CombatProjectile.Advance`.
2. **VFX Review :** `VfxReviewHud.razor` → `new VfxReviewOverview(element, camera, anchor)` →
   `VfxReviewElement.EmittersFor` / `LodGroupsSettings.Load` ; le catalogue de stages passe
   par `SpellReviewCatalog.For`/`Stages` (**orphané** — voir §6).
3. **Émission VFX :** définition de technique → émetteur (`TimedVfxEmitter` / `NiagaraTimedEmitter` /
   `VfxReviewEffect`) → rendu.

### Symboles hub

- **`TechniqueCatalog.Get`** : hub d'entrée unique vers toutes les définitions (fan-in 109).
- **`TechniqueCaster.RequestTechnique`** : hub de déclenchement (fan-out 13, fan-in 1).
- **`CombatProjectile.Advance` / `OnFixedUpdate`** : boucle de vie des projectiles.
- **`LodGroupsSettings.Load`** : hub d'édition transverse (30 appels, 15+ fichiers hors Editor).

### Entrées / sorties du système

- **Entrées** : callbacks moteur, input (`Input.Pressed("Attack1"/"Attack2")`, slots du
  `TechniqueLoadout`), scènes/prefabs, MCP (`vfx_quick_check`, `vfx_review_sync`).
- **Sorties** : appels moteur (`Scene.Trace`, `Components.Get<T>()`, `Rpc.*`, `GameObject.Destroy`),
  rendu (émetteurs VFX), audio (`TechniqueAudioPlayback.Play`), HUD Razor.

---

## 4. Dépendances et couplage

### Ponts entre communautés (couplage fort, arêtes inter-communautés)

| Pont | Arêtes | Interprétation |
|---|---|---|
| #1 ↔ #4 (Techniques ↔ Presentation) | 59 | La logique de techniques est entremêlée avec la présentation des sorts. |
| #1 ↔ #3 (Techniques ↔ VFX émetteurs) | 39 | Les techniques appellent directement les émetteurs VFX. |
| #1 ↔ #6 (Techniques ↔ TechniqueObject) | 34 | Couplage technique/objet persistant. |
| #4 ↔ #5 (Presentation ↔ Editor) | 32 | L'éditorial touche directement la présentation et les émetteurs feu. |
| #3 ↔ #5 (VFX ↔ Editor) | 23 | L'Editor dépend fortement du code VFX de jeu. |

### Points de fragilité du couplage

- **`Code/Techniques/Definitions` est coupé en 5 communautés** : les 54 définitions ne
  s'entretiennent pas entre elles ; chacune est rattachée à un sous-système différent
  (combat, zone, objet, déplacement, présentation). La notion « définition de technique »
  est traversante et faiblement décentralisée.
- **`TechniqueCatalog`** : dictionnaire statique manuel de 60 entrées → tout ajout de
  technique exige de toucher l'enum + le fichier de définition + ce dictionnaire (3 points de
  modification, cohérence 60/60 vérifiée mais tenue à la main).
- **`TechniqueCaster`** spécial-casse `TechniqueId.Projectile` et `TechniqueId.Frontal`
  (bypass du profil de définition, lecture de `BasicProjectileAttack`/`BasicMeleeAttack`) →
  **deux sources de vérité** pour ces techniques (le composant et la définition).
- **Hiérarchie VFX incohérente** : `TimedVfxEmitter` est codée pour le feu
  (`FireSlashPreviewMotion`), mais les émetteurs feu (`FireImpactEffect`,
  `FireSlashTrailEffect`) héritent directement de `VfxReviewEffect`, tandis que foudre/eau
  héritent de `TimedVfxEmitter`/`NiagaraTimedEmitter`. Trois bases de VFX temporisées
  coexistent.
- **Cinq systèmes parallèles** gérant des familles proches (zones : `TechniqueField` /
  `ElementalZone` / `ElementalDefense` ; objets : `TechniqueObject` ; projectiles :
  `CombatProjectile` / `LobbedProjectile`).
- **`TechniqueActions`** : composant « fourre-tout » portant l'état de nombreux sorts
  (fan-in élevé, 8 appels sortants de `TickCharge` dans `PerceeChargee`).
- **`Editor` ↔ `Code`** : l'Editor appelle `LodGroupsSettings.Load` (30 fois),
  `FireSlashRibbon.Add`, et des émetteurs feu — l'outil d'édition et la logique de jeu sont
  entrelacés (communauté 5 inclut les deux).
- 130 fichiers sur 148 ont au moins une arête d'appel ; les 18 restants sont sans arête
  résolue (voir §6).

---

## 5. Points d'entrée

### Démarrage

1. `shura.sbproj` → `StartupScene = scenes/multiplayer-practice.scene`.
2. `PracticeLobby` → spawn des joueurs depuis `prefabs/practice-player.prefab`
   (13 composants, liste ci-dessus §3).
3. Le moteur appelle les callbacks de cycle de vie à chaque tick (50 Hz).

### Interactions extérieures

- **Input joueur** : `TechniqueCaster.OnUpdate` lit `Input.Pressed("Attack1"/"Attack2")`
  + les slots du `TechniqueLoadout` (`HandleMenuInput`, `SlotPressed`).
  L'entrée est répartie entre deux composants (`TechniqueCaster` + `TechniqueLoadout`) —
  le mapping slot→technique vit dans `TechniqueLoadout`, la validation dans
  `TechniqueCaster` (couplage circulaire de logique).
- **MCP / édition** : `VfxReviewTools.QuickCheck` (`vfx_quick_check`),
  `VfxReviewTools.Sync` (`vfx_review_sync`) + `AutoSyncReview` (par frame),
  `VfxReviewWindow`, `LodGroupsWindow`, `ClutterByDefinitionTool`.
- **Scripts Python** (`SourceAssets/Unreal/vfx/fire/`) : pipeline de portage, non exécutés
  par le jeu.
- **Scène de revue VFX** : `scenes/vfx-review.scene` (VfxReviewElement + VfxReviewHud).
- **ConVar** : `shura_debug_techniques`, `shura_debug_audio` (`TechniqueDebug`).

---

## 6. Fragilités

### Code mort (`dekko unused` : 428 symboles)

428 symboles sans appel entrant. Interprétation :

- **~100 sont des callbacks moteur** (`OnStart` 17, `OnUpdate` 30, `OnFixedUpdate` 17,
  `OnDisabled` 19, `OnDestroy` 6, `OnEnabled` 11) : statiquement inutilisés mais appelés
  dynamiquement par le moteur → **artefact structurel** qui noie le signal.
- **~68 portent le marqueur `[dispatch?]`** : appel possible via polymorphisme /
  référence nulle (`feedback?.Report(...)`) non attribuable par le résolveur.
- **Classes réellement suspectes** (vérifié par grep) :
  - **`SpellReviewCatalog` + `SpellReviewPreview`** : **aucun appelant nulle part dans le
    codebase** (vérifié par grep : `For` n'a pas d'appelant, le constructeur de
    `SpellReviewPreview` non plus). Le classeur entier est mort — il semble avoir été
    remplacé par le flux « préfab `spells/*` » découvert par `VfxReviewCatalog.Discover()`.
    ~27 symboles morts.
  - `MeleeAppearance`, `MeleeSwing.SwingPhase`, `ProjectileMuzzle`, `FrontalGesture`,
    `DamageResult`, `CombatFeedback.Notice` : marqués `unused` mais **usages intra-fichier**
    (ex. `SwingPhase` utilisé 6× dans `MeleeSwing`, `DamageResult` retourné par
    `TakeDamage` et testé dans `CombatProjectile`) → faux positifs du résolveur.
  - `CombatFeedback.Notices` est lu **uniquement depuis un fichier Razor**
    (`CombatHealthHud.razor`) → invisible du graph d'appels.

### Symboles ambigus (`dekko ambiguous`)

**215 sites d'appel ambigus (15,6 % des 1 381 tentatives d'appel)**, 30 noms en collision :

| Nom | Sites | Fichiers concernés |
|---|---|---|
| `Create` | 41 | 33 |
| `Clear` | 28 | 21 |
| `Report` | 19 | 10 |
| `Sample` | 16 | 9 |
| `Delete` | 14 | 14 |
| `Select` | 13 | 10 |
| `Spawn` | 9 | 7 |
| `Apply` | 8 | 7 |
| `Emit` | 7 | 5 |
| `Tint` | 7 | 7 |

→ Une partie significative du graph d'appels n'est pas attribuable avec certitude ; les noms
génériques sont une source d'ambiguïté pour l'analyse **et** pour un lecteur.

### Fichiers non indexés / non connectés

- **25 fichiers isolés** (communautés à fichier unique) : `Code/Assembly.cs`,
  `Code/Combat/ProjectileProfile.cs`, `Code/Environment/SurfaceWetness.cs`,
  `Code/Vfx/ProjectileVisuals.cs`, `Code/Presentation/TechniqueDebug.cs`,
  `Code/Techniques/GroundTargeting.cs`, `Code/Techniques/TechniqueDefinition.cs`,
  `Code/Techniques/TechniqueId.cs`, 10 fichiers de courbes VFX (`*Curves.cs`),
  `Code/Vfx/Fire/FireEmitters.cs`, `Code/Vfx/Fire/FireImpactCurlField.cs`,
  `Code/Vfx/Shared/NiagaraTimedEmitter.cs`, `Code/Vfx/Shared/VfxLightEffect.cs`,
  `Code/Vfx/Shared/VfxPalette.cs`, 2 `Assembly.cs`, 4 scripts Python.
  (Certains sont des types/pure data — attendu ; d'autres comme `FireEmitters.cs`
  (22 symboles, 142 lignes) ou `NiagaraTimedEmitter.cs` sont des **classes de base**
  non appelées directement — le découplage par héritage les isole.)
- **18 fichiers sans aucune arête d'appel résolue**.
- **6 fichiers Razor/scss + 1 csproj suivis par git mais absents du map** :
  `CombatHealthHud.razor`/`.scss`, `TechniqueHud.razor`/`.scss`, `VfxReviewHud.razor`/`.scss`,
  `HlslPalettePicker.csproj` → la logique des HUD Razor est **invisible par le graph d'appel**
  (ex. lecture de `feedback.Notices` dans `CombatHealthHud.razor`).

### Risques / structure fragile (vérifiés)

- **13 avertissements SB3003** (build `dotnet build Code/shura.csproj` : 18 avertissements
  au total — 13 SB3003 + 4 CS1570 + 1 CS0649) : champs lus côté hôte mais non synchronisés,
  réinitialisés à la migration de hôte : `_age`, `_nextPulse`, `_expires`, `_phaseEnds`,
  `_breakEnds`, `_flightEnds`, `_comboNext`, `_feedbackFor`, `_respawnIn` —
  **risque de désynchronisation multi-joueur** (64 joueurs).
- **Liste de ressources de `shura.sbproj` incomplète** (`PublishUsedAssetsOnly: true`) :
  40 références de ressources dans le code ; **6 présentes sur disque mais absentes de la
  liste `Resources`** → elles seront **supprimées d'un build publié** :
  `audio/techniques/fireball/`, `materials/dev/primary_white_emissive.vmat`,
  `models/dev/box.vmdl`, `models/dev/sphere.vmdl`, `models/citizen_human/human.vmdl`,
  `vfx/{folder}/{folder}-palette.vfxpal` (template).
- **6 références en code sans fichier sur disque** (même liste que ci-dessus : les 3 modèles
  dev, la matériau dev, l'audio, la palette template) — à confirmer si fournis par le moteur.
- **3 787 assets sur disque jamais référencés par le code** → masse morte potentielle
  (mais certains peuvent être chargés dynamiquement via les scènes/prefabs).
- **Deux systèmes de projectiles** (`CombatProjectile` + `LobbedProjectile`) sans base
  partagée apparente.
- **Aucun projet de tests** ; validation par compilation + `vfx_quick_check` + manuel.
- **Nullable désactivé** ; **nommage bilingue** (enum anglais, définitions français).
- **Travail non commité** : 27 fichiers modifiés + 58 non tracés (17 C# + 19 préfab
  `spells/*` + 4 dossiers `Assets/vfx/*/spells/`) — un sous-système « sorts » en cours qui
  dévie fortement du HEAD. Le map reflète cet état en cours, pas le commit.
- **Hiérarchie VFX incohérente** (voir §4) : trois bases d'émetteurs temporisés
  coexistent (`VfxReviewEffect`, `TimedVfxEmitter`, `NiagaraTimedEmitter`).

---

## 7. Recommandations (actions concrètes)

1. **Retirer le module VFX Review mort.** `SpellReviewCatalog` + `SpellReviewPreview`
   n'ont aucun appelant dans tout le codebase. Soit les supprimer, soit les relier au flux
   actuel (découverte des préfab `spells/*` + `VfxReviewHud.razor`). Impact : -27 symboles
   morts, -56 arêtes fantômes, cohésion du module `Review` rétablie.
2. **Registre de techniques dérivé (source de vérité unique).** Construire
   `TechniqueCatalog.Definitions` à partir d'une liste unique `(TechniqueId,
   TechniqueDefinition)` avec assertion de complétude à l'initialisation (chaque valeur de
   l'enum mappée, chaque définition enregistrée). Supprime la maintenance manuelle
   60/60 et les `KeyNotFoundException` latents de `Get()`.
3. **Éliminer le special-casing Projectile/Frontal dans `TechniqueCaster`.** Les
   `BasicProjectileAttack`/`BasicMeleeAttack` deviennent des alias de définitions ; la
   définition devient la valeur canonique, le composant un simple déclencheur. Réduit la
   dépendance de 23 fichiers sur `TechniqueId`/catalogue.
4. **Corriger le réseau (0 SB3003).** Pour chaque champ signalé (`_age`, `_nextPulse`,
   `_expires`, `_phaseEnds`, `_breakEnds`, `_flightEnds`, `_comboNext`, `_feedbackFor`,
   `_respawnIn`), soit synchroniser un état minimal (timestamp de naissance + durée), soit
   reconstruire l'état local à partir d'états synchronisés. Impact direct sur la cohérence
   64 joueurs à la migration de hôte.
5. **Audit des ressources de publication.** Ajouter un check croisé dans
   `vfx_quick_check` (ou un nouvel outil) : chaque chemin `vfx/…`/`models/…`/`prefabs/…`/
   `audio/…` référencé dans le code doit être dans la liste `Resources` de `shura.sbproj`
   (ou couvert par une dépendance). Ajouter les ressources manquantes.
6. **Normaliser la hiérarchie VFX.** Rendre `TimedVfxEmitter` agnostique de l'élément
   (pose de preview fournie par chaque sous-type), aligner les émetteurs feu sous la même
   base que foudre/eau, et unifier l'autorité de destruction (hôte vs client).
7. **Un projet de tests.** xUnit/NUnit pour la logique hors moteur : `TechniqueLoadout`,
   `TechniqueArea.Intersects`, `VfxPaletteCompiler` (parse), complétude du
   `TechniqueCatalog`, `SpellVfxPart`. Permet de valider la refonte sans moteur.
8. **Réduire l'ambiguïté des noms.** Remplacer les noms génériques les plus
   collisionnels (`Create`, `Clear`, `Report`, `Spawn`, `Apply`) par des noms spécifiques ou
   les scoper. Améliore la lisibilité **et** l'attribution du graph d'appels (15,6 % d'ambiguïté
   actuellement).
9. **Commit / revue du sous-système « sorts ».** Le travail en cours (17 C# non commités +
   19 préfab `spells/*`) doit être révisé et engagé ; les préfab `spells/*` doivent être
   ajoutés à `shura.sbproj` pour que la carte d'appel reflète un état stable et que les
   ressources soient publiées.
10. **Découper les fichiers les plus gros.** `AdvancedFireHitEmitter.cs` (660 lignes),
    `CascadeFireballEmitter.cs` (630), `FireSlashTrailEffect.cs` (476),
    `FireImpactEffect.cs` (443), `VfxReviewHud.razor` (410) : extraire les sous-composants
    (ex. séparer courbes, rendu, logique de cycle de vie) pour réduire le risque de
    conflits de fusion et d'erreurs.

---

## Fichiers produits

- `ANALISE_ARCHITECTURE_GLOBALE.md` (ce document).
- `.dekko/map.json`, `.dekko/MAP.md`, `.dekko/map/` (15 pages) — carte régénérée.
- `.dekko/callgraph-file-level.mmd` — graph d'appel au niveau fichier (export mermaid).

## Tests exécutés

- `dekko map .` → 148 fichiers, 1 062 symboles, 1 166 arêtes.
- `dekko status` → map fresh (commit eb36c70).
- `dekko summary`, `stats`, `communities`, `ambiguous`, `unused`, `deps` — lectures de la carte.
- `dekko trace` (chemins de gameplay et VFX Review) — validation des chemins d'appel majeurs.
- `dekko query callers/callees` — vérification des hubs.
- `dotnet build Code/shura.csproj --no-incremental` → 0 erreur, 18 avertissements
  (13 SB3003 + 4 CS1570 + 1 CS0649).
- Croisement manuel : 60 valeurs d'enum `TechniqueId` vs 60 entrées du dictionnaire
  `TechniqueCatalog` → parfaitement alignées ; 40 références de ressources dans le code vs
  `Assets/` → 34 présentes, 6 manquantes ; 6 présentes sur disque mais absentes de
  `shura.sbproj`.
- Grep de vérification des classes « mortes » (`SpellReviewCatalog`, `SpellReviewPreview`,
  `SwingPhase`, `DamageResult`, `FrontalGesture`, `Notices`).

## Blocages

- Pas d'exécution moteur (contrainte VRAM) : les boucles par frame, les effets réseau en
  migration de hôte et le rendu réel ne sont pas vérifiés à l'exécution ; l'analyse est
  statique.
- Le comportement exact des techniques dépend des préfab/matériaux d'assets qui ne sont pas
  lus en entier (seul le code C# a été analysé).
- La carte reflète l'arbre de travail **non commité** (17 C# nouveaux) : les résultats
  décrivent l'état en cours, pas le HEAD.
- 3 modèles (`models/dev/*`, `models/citizen_human/human.vmdl`) absents de `Assets/` : à
  confirmer si fournis par le moteur ou réellement manquants.

## Prochaines étapes recommandées

Commencer par **R1** (module VFX Review mort) et **R4** (réseau, 0 SB3003) : impact direct,
validation la plus facile par compilation + grep. Puis **R2** (registre de techniques),
**R5** (audit de publication) et **R9** (engagement du sous-système « sorts »).
