# Analyse d'architecture de Shura (méthode dekko)

Date : 10 décembre 2026. Outil : **dekko 1.14.0** (`C:\Users\Clement\.local\bin\dekko.exe`),
cartographie générée dans `.dekko/`.

> **Note méthodologique.** Le map initial (généré le 10/12) ne contenait que **7 symboles**
> (les 4 fichiers Python) : le C# est un langage « Tier-2 » chez dekko et exige le package
> `tree-sitter-language-pack`, qui n'était pas installé dans l'environnement du binaire.
> J'ai installé ce package dans le venv du dekko (`uv pip install tree-sitter-language-pack`)
> puis régénéré la carte en complet : `dekko map . --full --force`.
> Résultat : **148 fichiers, 1 062 symboles** (1 055 C# + 7 Python), **1 166 arêtes d'appel
> résolues**, **215 sites d'appel ambigus** (15,6 % des 1 381 tentatives d'appel), 1 631 appels externes.
> La carte reflète l'**arbre de travail actuel** (voir §6 : 20 fichiers C# non commités).

---

## 1. Architecture — sous-systèmes / modules majeurs

Détectés par analyse de communautés (dekko `communities`) et lecture du code. Le projet est un
jeu d'action multijoueur (64 joueurs, tick 50 Hz) construit sur le **moteur Sandbox (sbox)** en C#
(.NET 11), avec un HUD en Razor (AspNetCore.Components) et un portage Niagara de VFX.

| Sous-système | Emplacement | Rôle |
|---|---|---|
| **Techniques / cœur du gameplay** | `Code/Techniques/` | Système de techniques : `TechniqueId` (enum, 60 valeurs), `TechniqueCatalog` (dictionnaire statique, 60 entrées), `TechniqueCaster` (point d'entrée d'input), `TechniqueCast`, `TechniqueLoadout`, `TechniqueActions`, `TechniqueField`, `ElementalZone`, `ElementalDefense`, `TechniqueObject`, `DragonBreath`, `GroundTargeting` + 54 fichiers de définition. |
| **Combat** | `Code/Combat/` | `CombatProjectile`, `LobbedProjectile` (deux systèmes de projectiles distincts), `MeleeSwing`, `CombatHealth`, `CombatStatusEffects`, `CombatFeedback`, profils. |
| **Joueur** | `Code/Player/` | `PlayerMovement` (sprint, saut chargé, ruée, déplacement forcé). |
| **Environnement** | `Code/Environment/` | `SurfaceWetness`. |
| **Présentation / VFX de combat** | `Code/Presentation/` | Un composant dédié par effet : `ElementalSpellVfx`, `ProjectileVfx`, `LightningStrikeVfx`, `LightningThrustVfx`, `WaterPrisonVfx`, `ExplosiveSealVfx`, `FrontalGesture`, `TechniqueAudio`, HUD Razor. |
| **Portage VFX (Niagara)** | `Code/Vfx/` | Émetteurs feu/foudre/eau, `Shared` (TimedVfxEmitter, VfxCurves, VfxPalette, VfxReviewEffect…), `Review` (VfxReviewElement, VfxReviewOverview, SpellReviewCatalog, SpellReviewPreview). |
| **Entraînement** | `Code/Training/` | `PracticeLobby`, `PracticeTrainingBot`, `PracticeTrainingStation`. |
| **Outils d'édition** | `Editor/` | `VfxReviewCatalog`, `VfxQuickCheck`, `VfxReviewWindow`, `VfxPaletteCompiler`, `ClutterByDefinitionTool`, `LodGroupsWindow`, + histoires de strokes. Outils MCP (`vfx_quick_check`, `vfx_review_sync`). |
| **Outils VS** | `Tools/HlslPalettePicker/` | Extension Visual Studio (tagging de palettes HLSL). |
| **SourceAssets (portage)** | `SourceAssets/Unreal/vfx/` | Scripts Python de portage depuis Unreal (bake de sprites, extraction de trajectoires). |
| **Contenu** | `Assets/`, `scenes/`, `shura.sbproj` | Préfabs, matériaux, scènes, manifeste du jeu (`PublishUsedAssetsOnly: true`). |

---

## 2. Modules critiques (hotspots, load-bearing, fan-in/fan-out)

### Charges portantes (fan-in — le plus appelé)
| Symbole | fan-in | Pourquoi c'est porteur |
|---|---|---|
| `TechniqueCatalog.Get(id)` | **109** | Hub central : **toute** la game passe par la lecture d'une définition de technique. Une signature ou un comportement changeant impacte tout. |
| `FireSlashRibbon.Add(...)` | 49 | Utilité VFX feu très réutilisée. |
| `LodGroupsSettings.Load()` | 30 | Chargement des groupes LOD (outil d'édition). |
| `CombatStatusEffects.Push(...)` | 15 | Application d'effets de statut en combat. |
| `TechniqueObject.Spawn(...)` | 14 | Spawn d'objets persistants. |
| `SpellVfx.Part(...)` | 13 | Accès à une partie d'effet de sort. |
| `TechniqueField.Spawn(...)` | 12 | Spawn de zone/champ. |

### Orchestrateurs (fan-out — le plus appelant)
| Symbole | fan-out | Rôle |
|---|---|---|
| `SpellReviewCatalog.Stages(id)` | 17 | Catalogue de révision des sorts (VFX Review). |
| `TechniqueCaster.RequestTechnique(...)` | 13 | **Cœur du déclenchement** d'une technique. |
| `VfxReviewOverview(...)` | 12 | Aperçu VFX Review. |
| `PlayerMovement.PreInput()` | 8 | Pré-input du joueur. |
| `ElementalZone.OnUpdate()` | 8 | Mise à jour par frame d'une zone élémentaire. |
| `TechniqueActions.OnFixedUpdate()` | 7 | État de l'action (fourre-tout). |

### Fichiers les plus grands (nombre de symboles)
`CascadeFireballEmitter.cs` (31), `AdvancedFireHitEmitter.cs` (26), `ElementalSpellVfx.cs` (25),
`MeleeSwing.cs` (22), `FireEmitters.cs` (22), `FireImpactEffect.cs` (22), `SpellVfxPart.cs` (22),
`LodGroupsWindow.cs` (22), `FireSlashTrailEffect.cs` (21), `ClutterByDefinitionTool.cs` (21).
→ Ces fichiers concentrent beaucoup de logique ; leur taille est un signal de complexité.

---

## 3. Graph d'appels principal

**Pas de `main()` unique.** Le moteur Sandbox pilote des **callbacks de cycle de vie**
(`OnUpdate`, `OnFixedUpdate`, `OnStart`, `OnDisabled`, `OnDestroyed`) appelés sur chaque
composant. Le graph d'appel est donc « en étoile » autour de ces callbacks.

### Chemins d'appels majeurs (vérifiés par `dekko trace`)
1. **Boucle de gameplay :**
   `TechniqueCaster.OnUpdate` → `TryRequestTechnique` → `RequestTechnique` →
   { `BasicProjectileAttack.Cast` **ou** `BasicMeleeAttack.Swing` **ou** `TechniqueCast.LaunchProjectile` → `CombatProjectile.StartCast` }
   puis, par frame : `CombatProjectile.OnFixedUpdate` → `CombatProjectile.Advance`.
2. **VFX :** définition de technique → émetteur (`VfxReviewEffect` / `TimedVfxEmitter` /
   `NiagaraTimedEmitter`) → rendu.
3. **VFX Review :** `VfxReviewOverview` → `SpellReviewCatalog.Stages` → `SpellReviewPreview`.

### Symboles hub
- **`TechniqueCatalog.Get`** : hub d'entrée unique vers toutes les définitions (fan-in 109).
- **`TechniqueCaster.RequestTechnique`** : hub de déclenchement (fan-out 13, fan-in 1).
- **`CombatProjectile.Advance`** / **`CombatProjectile.OnFixedUpdate`** : boucle de vie des projectiles.

### Entrées / sorties du système
- **Entrées** : callbacks moteur (cycle de vie), lecture d'input (`Input.Pressed`), scènes/prefabs.
- **Sorties** : appels moteur (`Scene.Trace`, `Components.Get<T>()`, `Rpc.*`, `GameObject.Destroy`),
  rendu (émetteurs VFX), audio (`TechniqueAudioPlayback.Play`).

---

## 4. Dépendances et couplage

### Communautés (dekko `communities`)
7 communautés significatives + 29 modules à un seul fichier :

| # | Communauté | Fichiers | Cohésion |
|---|---|---|---|
| 1 | Techniques + Combat + Training (TechniqueCatalog) | 29 | 0,44 |
| 2 | Techniques/Definitions + TechniqueField/Cast | 24 | 0,51 |
| 3 | Vfx/Fire + Vfx/Shared (émetteurs) | 20 | 0,66 |
| 4 | Techniques + Presentation (sorts) | 19 | 0,58 |
| 5 | Editor + Vfx/Review + FireSlashRibbon | 15 | 0,51 |
| 6 | Techniques/Definitions + TechniqueObject | 12 | 0,42 |
| 7 | PlayerMovement + techniques de déplacement | 4 | 0,56 |

### Ponts entre communautés (couplage fort)
- **#1 ↔ #4** : 59 arêtes (Techniques ↔ Presentation)
- **#1 ↔ #3** : 39 arêtes (Techniques ↔ VFX émetteurs)
- **#1 ↔ #6** : 34 arêtes (Techniques ↔ TechniqueObject)
- **#4 ↔ #5** : 32 arêtes (Presentation ↔ Editor)
- **#3 ↔ #5** : 23 arêtes (VFX ↔ Editor)

**Constat :** la couche `Techniques` est fortement couplée à la fois à la **Presentation** et aux
**émetteurs VFX**. Les 54 fichiers de `Definitions` sont répartis sur **5 communautés** : ils ne
s'entrent pas en interaction entre eux et sont chacun rattachés à un sous-système différent
(combat, zone, objet, déplacement, présentation). C'est un signe que la notion « définition de
technique » est traversante et faiblement décentralisée.

### Points de fragilité du couplage
- `TechniqueCatalog` : dictionnaire statique manuel de 60 entrées → tout ajout de technique exige
  de toucher l'enum + le fichier de définition + ce dictionnaire.
- `TechniqueCaster` spécial-casse `TechniqueId.Projectile` et `TechniqueId.Frontal` (bypass du
  profil de définition).
- Hiérarchie VFX incohérente : `TimedVfxEmitter` est codée pour le feu (`FireSlashPreviewMotion`),
  mais les émetteurs feu (`FireImpactEffect`, `FireSlashTrailEffect`) héritent directement de
  `VfxReviewEffect`, tandis que foudre/eau héritent de `TimedVfxEmitter`/`NiagaraTimedEmitter`.
- Cinq systèmes parallèles gérant des familles proches (zones/objets/projetsiles).
- `TechniqueActions` : composant « fourre-tout » portant l'état de nombreux sorts.

---

## 5. Points d'entrée

**Démarrage du système** (chaîne vérifiée dans `shura.sbproj` + scènes + prefab) :
1. `shura.sbproj` → `StartupScene = scenes/multiplayer-practice.scene`.
2. La scène contient `PracticeLobby` qui spawn les joueurs depuis `prefabs/practice-player.prefab`.
3. Ce prefab porte **7 composants** : `BasicMeleeAttack`, `BasicProjectileAttack`, `CombatFeedback`,
   `CombatHealth`, `CombatStatusEffects`, `PlayerMovement`, `TechniqueCaster`.
4. Le moteur appelle leurs callbacks de cycle de vie à chaque tick → le jeu démarre.

**Interactions extérieures :**
- **Input** : `TechniqueCaster.OnUpdate` lit `Input.Pressed("Attack1"/"Attack2")` + `TechniqueLoadout`
  (menu/slots). L'entrée est répartie entre deux composants.
- **MCP / édition** : `VfxReviewTools.QuickCheck` (`vfx_quick_check`), `VfxReviewTools.Sync`
  (`vfx_review_sync`), `VfxReviewWindow`, `LodGroupsWindow`.
- **Scripts Python** (SourceAssets) : pipeline de portage, non exécutés par le jeu.
- **Scène de revue VFX** : `scenes/vfx-review.scene` (VfxReviewElement + VfxReviewHud).

---

## 6. Fragilités

### Code mort (`dekko unused`)
**428 symboles inutilisés** : 128 classes, 300 méthodes.
- ~100 de ces méthodes sont des **callbacks moteur** (`OnStart` 17, `OnUpdate` 30, `OnFixedUpdate` 17,
  `OnDisabled` 19, `OnDestroy` 6, `OnEnabled` 11, `OnLoad` 1, `OnPreRender` 1) — « inutilisés »
  statiquement mais appelés par le moteur : c'est un **artefact structurel** qui noie le signal.
- 69 portent le marqueur `[dispatch?]` (appel possible via polymorphisme/horloge, non attribuable).
- Classes réellement suspectes (potentiellement mortes) : `MeleeAppearance`, `MeleeSwing.SwingPhase`,
  `ProjectileMuzzle`, `FrontalGesture`, `DamageResult`, `CombatFeedback.Notice`.

### Symboles ambigus (`dekko ambiguous`)
**215 sites d'appel ambigus** (15,6 % des 1 381 tentatives), **30 noms en collision** :
`Create` (41 sites), `Clear` (28), `Report` (19), `Sample` (16), `Delete` (14), `Select` (13),
`Spawn` (9), `Apply` (8), `Emit` (7), `Tint` (7).
→ Une part significative de l'appel du graph d'appels n'est pas attribuable avec certitude ;
les noms génériques (`Create`, `Clear`, `Spawn`) sont une source d'ambiguïté tant pour l'analyse
que pour un lecteur.

### Fichiers non indexés / sans symbole
- **3 fichiers sans aucun symbole** : `Code/Assembly.cs`, `Editor/Assembly.cs` (seulement
  `global using`), `SourceAssets/Unreal/vfx/fire/export-staff-spin-fx-trail.py`.
- **6 fichiers Razor/scss + 1 csproj** suivis par git mais **absents du map** :
  `CombatHealthHud.razor`/`.scss`, `TechniqueHud.razor`/`.scss`, `VfxReviewHud.razor`/`.scss`,
  `HlslPalettePicker.csproj`. La logique des HUD Razor est donc **invisible par le graph d'appel**.

### Risques / structure fragile
- **16 avertissements SB3003** : champs lus côté hôte mais non synchronisés, réinitialisés à la
  migration de hôte (`_age`, `_nextPulse`, `_expires`, `_phaseEnds`, `_breakEnds`, `_ends`,
  `_respawnIn`, `_flightEnds`, `_comboNext`, `_feedbackFor`). Risque de désynchronisation
  multi-joueur (64 joueurs).
- **Liste de ressources de `shura.sbproj` incomplète** (`PublishUsedAssetsOnly: true`) : ~24
  ressources référencées dans le code sont **absentes** de la liste `Resources` — notamment les
  **15 préfab `vfx/*/spells/*`** (non commités, nouveaux), `vfx/fire/fire-hit.prefab`,
  `vfx/fire/emitters/masters/{impact-flame,fireball-embers}.prefab`, `vfx/water/materials/water.vmat`,
  `models/dev/{box,sphere}.vmdl`, `models/citizen_human/human.vmdl`,
  `prefabs/practice-player.prefab`, `prefabs/visual-study-environment.prefab`.
  Risque : ces effets disparaîtront dans un build publié sauf si couverts par des dépendances.
- **3 chemins de modèle référencés mais absents de `Assets/`** : `models/dev/box.vmdl`,
  `models/dev/sphere.vmdl`, `models/citizen_human/human.vmdl` (peut-être fournis par le moteur,
  à confirmer).
- **Aucun projet de tests** ; validation par compilation + `vfx_quick_check` (moteur) + manuel.
- **Nullable désactivé** ; **nommage bilingue** (enum anglais, définitions français).
- **Travail non commité** : 27 fichiers modifiés + **20 fichiers C# non tracés** + 4 dossiers
  `Assets/vfx/*/spells/` non tracés — un sous-système « sorts » en cours qui dévie fortement de
  l'HEAD. Le map/call-graph reflète cet état en cours, pas le commit.

---

## 7. Recommandations (actions concrètes)

1. **Une source de vérité par technique (impact majeur).** Retirer le special-casing de
   `Projectil`/`Frontal` dans `TechniqueCaster` et les propriétés `[Property]` de
   `BasicProjectileAttack`/`BasicMeleeAttack` (ou les transformer en alias sur la définition).
   La définition devient la valeur canonique ; le composant devient un simple déclencheur.
2. **Registre de techniques dérivé.** Construire le dictionnaire `TechniqueCatalog.Definitions`
   à partir d'une liste unique `(TechniqueId, TechniqueDefinition)` avec une assertion de
   complétude à l'initialisation (chaque valeur de l'enum mappée, chaque définition enregistrée).
3. **Normaliser les zones.** Extraire un socle commun (cycle de vie, réseau, rendu) partagé entre
   `TechniqueField`, `ElementalZone`, `ElementalDefense` ; partager au minimum le rendu de zone.
4. **Normaliser la hiérarchie VFX.** Rendre `TimedVfxEmitter` agnostique de l'élément (pose de
   preview fournie par chaque sous-type) et aligner les émetteurs feu sous la même base que
   foudre/eau. Créer un composant de base commun pour les effets de combat temporisés (âge, palette,
   `LineRenderer`, destruction) et unifier l'autorité de destruction (hôte vs client).
5. **Fixer le réseau (0 avertissement SB3003).** Pour chaque champ signalé, synchroniser un état
   minimal (timestamp de naissance + durée) ou reconstruire l'état local à partir d'états synchronisés.
6. **Audit des ressources de publication.** Ajouter à `vfx_quick_check` (ou un nouvel outil) une
   vérification croisée : chaque chemin `vfx/…`/`models/…`/`prefabs/…` référencé dans le code doit
   être dans la liste `Resources` de `shura.sbproj` (ou couverte par une dépendance). Ajouter les
   15 préfab `spells/*` et les préfab/emitters manquants.
7. **Un projet de tests.** xUnit/NUnit pour la logique hors moteur : `TechniqueLoadout`,
   `TechniqueArea.Intersects`, `VfxSpawnVolume`, `VfxPaletteCompiler` (parse), et la complétude
   du `TechniqueCatalog`. Permet de valider une refonte sans moteur.
8. **Réduire l'ambiguïté des noms.** Remplacer les noms génériques les plus collisionnels
   (`Create`, `Clear`, `Report`, `Spawn`, `Apply`) par des noms plus spécifiques ou les scoper,
   pour améliorer tant la lisibilité que l'attribution du graph d'appels.
9. **Commit / revue du sous-système « sorts ».** Le travail en cours (20 fichiers C# non commités +
   15 préfab spells) doit être révisé et engagé pour que la carte d'appel reflète un état stable,
   et que les nouvelles ressources soient ajoutées à `shura.sbproj`.
10. **Indexer les HUD Razor** dans l'analyse (ou documenter leur absence du graph d'appel) pour
    éviter de sous-estimer la logique de présentation.

---

## Fichiers produits
- `ANALISE_ARCHITECTURE_DEKKO.md` (ce document).
- `.dekko/map.json`, `.dekko/MAP.md`, `.dekko/map/` (15 pages) — carte régénérée (`--full --force`).
- `.dekko/callgraph-file-level.mmd` — graph d'appel au niveau fichier (export mermaid).

## Tests exécutés
- `dekko map . --full --force` → 148 fichiers, 1 062 symboles, 1 166 arêtes.
- `dekko summary`, `stats`, `communities`, `ambiguous`, `unused`, `deps` — lectures de la carte.
- `dekko trace` (5 chemins) — validation des chemins d'appel majeurs (voir §3).
- `dekko export --format mermaid --granularity file` — export du graph d'appel.
- `dotnet build Code/shura.csproj` → **0 erreur, 18 avertissements** (16 SB3003 + 2 CS1570).
- `dotnet build Editor/shura.editor.csproj` → **0 erreur, 0 avertissement**.
- Croisement manuel : 60 valeurs d'enum `TechniqueId` vs 60 entrées du dictionnaire
  `TechniqueCatalog` → **parfaitement alignées** ; 37 références de ressources dans le code vs
  `Assets/` → 34 présentes, 3 modèles manquants ; ~24 ressources référencées mais absentes de
  `shura.sbproj`.

## Blocages
- **Pas d'exécution moteur** (contrainte VRAM) : les boucles par frame, les effets réseau en
  migration de hôte et le rendu réel ne sont pas vérifiés à l'exécution ; l'analyse est statique.
- Le comportement exact des techniques dépend des préfab/matériaux d'assets qui ne sont pas lus
  en entier ici (seul le code C# a été analysé).
- La carte reflète l'arbre de travail **non commité** (20 fichiers C# nouveaux) : les résultats
  décrivent l'état en cours, pas l'HEAD.
- 3 modèles (`models/dev/*`, `models/citizen_human/human.vmdl`) absents de `Assets/` : à confirmer
  si fournis par le moteur ou réellement manquants.

## Prochaine étape recommandée
Commencer par **R1** (source de vérité par technique) et **R5** (réseau, 0 SB3003) : impact le plus
fort et validation la plus facile par compilation. Puis **R3** (registre de techniques) et **R6**
(audit de publication). En parallèle, engager/reviser le sous-système « sorts » non commité.
