# Analyse et critique de l'architecture de Shura

Date : 9 décembre 2026 (jalon Borealis, s&box 26.12.08)

## Méthode

- Lecture complète du code C# (`Code/`, `Editor/`) et des documents de référence
  (`PROJECT_BRIEF.md`, `GAME_DESIGN.md`, `TECHNIQUES.md`, `ROADMAP.md`,
  `AUDIT_BOREALIS.md`, `PLAN_BOREALIS.md`).
- Analyse statique : **pas d'exécution dans le moteur** (contrainte VRAM), mais
  compilation des deux projets via `dotnet build` et vérification croisée des
  références de ressources entre le code et `shura.sbproj`.
- Le catalogue de techniques compte **60 valeurs d'enum** (`TechniqueId`),
  **54 fichiers de définition** et **60 entrées de dictionnaire** dans
  `TechniqueCatalog`.

## Vue d'ensemble de l'architecture

| Couche | Contenu | Observations |
|---|---|---|
| `Code/Techniques/` | Système de techniques : `TechniqueId` (enum), `TechniqueCatalog`, 54 fichiers `TechniqueDefinitions`, `TechniqueCaster`, `TechniqueActions`, `TechniqueLoadout`, `TechniqueCast` | Le cœur du gameplay. Un seul point d'entrée de lancement (`TechniqueCaster.RequestTechnique`). |
| `Code/Techniques/Definitions/` | 54 fichiers, chacun un `static partial class TechniqueDefinitions` portant des `static readonly TechniqueDefinition` | Une définition par technique (parfois plusieurs par fichier : `MursEtRessac.cs` en contient 5). |
| `Code/Combat/` | `CombatProjectile`, `LobbedProjectile`, `MeleeSwing`, `CombatHealth`, `CombatStatusEffects`, `CombatFeedback`, profils | Deux systèmes de projectiles distincts. |
| `Code/Techniques/` (composants) | `TechniqueField`, `ElementalZone`, `ElementalDefense`, `TechniqueObject`, `DragonBreath` | **Cinq systèmes parallèles** gérant des familles de gameplay proches. |
| `Code/Vfx/` | Portage Niagara : émetteurs (`FireEmitters`, `LightningEmitter`, `WaterSpriteEmitter`…), `TimedVfxEmitter`, `VfxCompositeEffect`, `VfxPalette`, `VfxLightEffect` | Architecture de portage cohérente (maîtres → variantes → composant de révision). |
| `Code/Presentation/` | `ElementalSpellVfx` (helpers), `ProjectileVfx`, `LightningStrikeVfx`, `WaterPrisonVfx`, `ExplosiveSealVfx`, `ElementalSpellImpact`, `FrontalGesture`, `TechniqueAudio` | Chaque effet de combat a un composant dédié, répétant les mêmes motifs. |
| `Code/Player/` | `PlayerMovement` | Sprint, saut chargé, ruée, déplacement forcé. |
| `Editor/` | `VfxReviewCatalog`, `VfxQuickCheck`, `VfxPaletteCompiler`, `VfxReviewWindow`, `ClutterByDefinitionTool` + histoire de strokes, `LodGroupsWindow` | Outils d'édition avec MCP tools (`vfx_review_sync`, `vfx_quick_check`). |

## Constats critiques

### F1 — Deux sources de vérité pour les techniques du build de départ

Le « Projectile direct » et le « Coup frontal » (les deux techniques du build de
départ, au clic gauche/droit) ne utilisent **pas** leur profil de définition au
lancement.

- `TechniqueCaster.RequestTechnique` (Code/Techniques/TechniqueCaster.cs)
  spécial-casse `TechniqueId.Projectile` et `TechniqueId.Frontal` et appelle
  respectivement `projectile.Cast(controller, point, direction)` et
  `melee.Swing(controller, rotation)`.
- `BasicProjectileAttack.Cast` (Code/Techniques/Definitions/Projectile.cs)
  lit ses propres propriétés `[Property]` (`ChargeDuration`, `TravelSpeed`,
  `TravelDistance`, `Damage`) — dont les valeurs par défaut proviennent des
  constantes de la définition, mais qui sont **écrivables sur le prefab joueur**
  (`Assets/prefabs/practice-player.prefab`).
- De même, `BasicMeleeAttack.Swing` override `TechniqueDefinitions.CoupFrontalSwing`
  avec les propriétés du composant.

En revanche, les autres projectiles (`BouleDeFeu`, `LancerRapide`, `JetDEau`)
utilisent bien le profil `Definition.Projectile` via
`CombatProjectile.StartCast(technique)` → `Profile = Definition.Projectile`.

**Conséquence** : le profil de la définition (`DirectProjectile`) n'est que
partiellement utilisé (seul `CombatProjectile` le lit en absence d'override),
et les valeurs effectives du build de départ sont celles des propriétés du
composant. Changer `DirectChargeDuration` dans la définition ne modifie pas le
projectile tiré au clic gauche. C'est le point le plus important à normaliser.

### F2 — Cinq systèmes parallèles pour des familles de gameplay proches

| Concept | Système 1 | Système 2 |
|---|---|---|
| Zone / explosion / onde / piège / marqueur / émetteur | `TechniqueField` (`FieldKind`) | — |
| Mur élémentaire / vague de ressac | `ElementalZone` | `TechniqueField` avec `FieldKind.Wall` (obstacle temporaire) |
| Bouclier élémentaire | `ElementalDefense` | — |
| Objet persistant (leurre, balise, marionnette, nuée, fil) | `TechniqueObject` | — |
| Projectile | `CombatProjectile` | `LobbedProjectile` (projectile en cloche) |
| Mêlée | `MeleeSwing` | — |

Chaque système a sa propre logique de réseau, de cycle de vie et de rendu.
L'obstacle temporaire (`TechniqueField`, `FieldKind.Wall`) et les murs
élémentaires (`ElementalZone`) sont deux composants distincts qui « font un
mur », avec des profils et des comportements différents. L'unification n'est
pas triviale (les murs élémentaires infligent des dégâts répétés, la vague de
ressac a une vitesse et une repoussée), mais le partage d'un socle commun
(lifecycle, réseau, rendu de zone) est un gain clair.

### F3 — Catalogue : 4 points de contact pour ajouter une technique

Ajouter une technique exige actuellement :
1. une nouvelle valeur dans l'enum `TechniqueId` (noms anglais) ;
2. un fichier (ou une section) dans `Code/Techniques/Definitions/` ;
3. une entrée dans le dictionnaire statique `TechniqueCatalog.Definitions` ;
4. éventuellement une entrée dans `BuildPresets` / les groupes d'application.

Le dictionnaire est manuel et le `TechniqueCatalog.Get(id)` fait un index direct
(`Definitions[id]`) : une entrée manquante lève `KeyNotFoundException` à
l'exécution. Les groupes d'application (`ApplicationGroups`) sont dérivés par
différence d'ensembles, ce qui est robuste, mais l'ordre d'affichage dans le
menu suit l'ordre de l'enum, pas l'ordre de définition.

### F4 — VFX : portage cohérent, mais base d'émetteur spécifique au feu et couche de présentation dupliquée

- Le portage Niagara suit la norme `PORTAGE_NIAGARA.md` : préfab maîtres sous
  `Assets/vfx/<élément>/emitters/masters/`, variantes, composant
  `VfxReviewEffect`, palette `.vfxpal` compilée en HLSL par
  `VfxPaletteCompiler` (bloc généré entre `// BEGIN PALETTE VALUES` et
  `// END PALETTE VALUES`).
- **Mais** `TimedVfxEmitter` (base partagée, Code/Vfx/shared/TimedVfxEmitter.cs)
  est codé pour le feu : `PreviewPath` de `NiagaraTimedEmitter` retourne les
  chemins `FireSlashPreviewMotion` (KwangSlashPath, etc.) quel que soit l'élément,
  et `ResetTimeline` instancie un `FireSlashPreviewMotion`. Un émetteur d'eau ou
  d'éclair qui hérite de `NiagaraTimedEmitter` reçoit des poses de preview
  feu. `WaterSpriteEmitter` (344 lignes) a donc dû développer sa propre logique.
- La couche `Code/Presentation/` répète pour chaque effet le même schéma
  (`TimeSince _age`, `ElementalSpellVfx.Colors(element)`, gestion de
  `LineRenderer`, destruction côté hôte) : `ElementalSpellImpact`,
  `LightningStrikeVfx`, `LightningThrustVfx`, `WaterPrisonVfx`,
  `ExplosiveSealVfx`, `ProjectileVfx`. Un composant de base commun
  (« effet de combat temporisé ») éliminerait cette duplication.
- **Autorité mixte** : plusieurs composants de VFX sont détruits côté hôte
  (`if (Networking.IsHost && _age >= Duration) GameObject.Destroy()`) tandis
  que le rendu tourne côté client. Le temps de vie est donc géré par deux
  parties avec un seul horloge non synchronisée (voir F5).

### F5 — Réseau : 16 avertissements SB3003 (champs lus côté hôte sans sync)

La compilation du projet `Code` produit 16 avertissements SB3003 (et 4
avertissements CS1570 sur des commentaires XML, hors réseau) : des champs
lus par le code hôte qui sont réinitialisés en migration de hôte. Exemples :

- `TechniqueField._expires`, `TechniqueField._nextPulse`
- `DragonBreath._age`, `DragonBreath._nextPulse`
- `ElementalZone._age`, `ElementalZone._breakEnds`
- `ElementalDefense._ends`
- `TechniqueObject._expires`
- `MeleeSwing._phaseEnds`
- `ElementalSpellImpact._age`, `LightningStrikeVfx._age`

C'est un risque concret de désynchronisation en multi-joueur à 64 joueurs :
après une migration de hôte, le champ de durée d'un champ / d'une zone / d'une
défense est réinitialisé, ce qui peut prolonger ou raccourcir un effet.
Ces champs sont des « horloges locales » qui ne devraient pas être synchronisées
mais reconstruites à partir d'états synchronisés (par ex. un timestamp de
naissance synchronisé + une durée).

### F6 — Publication : la liste de ressources de `shura.sbproj` est incomplète

Avec `PublishUsedAssetsOnly: true`, seules les ressources listées dans
`shura.sbproj` (et leurs dépendances) sont publiées. Le code charge à l'exécution
trois préfab absents de la liste :

- `vfx/fire/fire-hit.prefab` (référencé par `ElementalSpellImpact`)
- `vfx/fire/emitters/masters/impact-flame.prefab` (id.)
- `vfx/fire/emitters/masters/fireball-embers.prefab` (référencé par DragonBreath/ElementalDefense/ElementalZone via ElementalSpellVfx.FireDust)

Ces trois effets (impact feu, flamme d'impact, braises de boule de feu)
disparaîtront dans un build publié. De même, les matériaux référencés par le
code (`vfx/water/materials/water.vmat`, `models/dev/sphere.vmdl`,
`models/dev/box.vmdl`) ne sont pas listés — ils sont peut-être couverts par
les dépendances de préfab listés, mais ce n'est pas garanti. Un script d'audit
croisant (références du code vs liste de ressources) devrait être ajouté à
`vfx_quick_check`.

### F7 — Entrées clavier gérées dans plusieurs composants

- `TechniqueCaster.OnUpdate` lit directement `Input.Pressed("Attack1")` /
  `Input.Pressed("Attack2")` et les touches d'emplacement via
  `TechniqueLoadout.SlotPressed`.
- `TechniqueLoadout.HandleMenuInput` lit `Input.Pressed("TechniqueMenu")`,
  `SlotNext`/`SlotPrev`/`Slot0`.

La logique d'entrée est répartie entre deux composants, et la lecture d'entrée
est faite chaque frame dans `OnUpdate`. Un composant d'entrée dédié (ou au
moins une seule méthode de consultation) simplifierait le suivi.

### F8 — Outils d'édition : quelques fragilités

- `ClutterByDefinitionTool` utilise la réflexion sur une méthode privée du
  moteur (`ClutterComponent.RebuildVolumeLayer`) et trouve le bouton « Clear All »
  par son texte : fragile à chaque mise à jour du moteur (le projet est figé
  sous 26.12.08, ce qui masque le problème).
- `VfxPaletteCompiler` est robuste (scanning 1 s / s, blocs générés entre
  marqueurs, file de compilation des shaders), mais son état (`LastResourceEdit`,
  `LastSeen`) est un `static` réinitialisé seulement au changement de racine
  de projet.
- `VfxQuickCheck` est l'outil le plus coûteux en VRAM (24+ frames rendus par
  effet, deux caméras, scène temporaire) : c'est lui qui justifie l'analyse
  statique pour les lots.

### F9 — Pas de projet de tests

Aucun projet d'unit tests. La validation est : compilation + `vfx_quick_check`
(engine) + jeu manuel. Les parties purement logiques (`TechniqueLoadout`,
`VfxPaletteCompiler`, `TechniqueArea.Intersects`, `VfxSpawnVolume`) sont
testables hors moteur.

### F10 — Divers

- `Nullable` désactivé dans les csproj : les nulls sont gérés par des checks
  (`IsValid()`) récurrents, mais il n'y a pas de sécurité de type.
- Nommage bilingue : `TechniqueId` et les valeurs d'enum sont en anglais, les
  définitions en français. Ce n'est pas un défaut, mais c'est une source
  d'incohérence à trancher.
- `TechniqueActions` est un composant « fourre-tout » : il porte l'état de
  l'heal canalisé, de la prison, de la charge, du souffle du dragon, du fil,
  de la balise, de la marionnette, de la nuée, de la défense élémentaire.
  `ExpirePlaced` est répété pour chaque technique.

## Recommandations de simplification et de normalisation

Priorisées par rapport à l'objectif de simplification.

### R1 — Une source de vérité par technique (le plus impactant)

- Retirer les propriétés `[Property]` de `BasicProjectileAttack` et
  `BasicMeleeAttack`, ou les transformer en alias qui lisent la définition :
  `ChargeDuration => TechniqueCatalog.Get(TechniqueId.Projectile).Projectile.Launch.ChargeDuration`.
- Garder le profil de la définition comme valeur canonique ; le composant
  devient un simple déclencheur.
- Pour les techniques qui ont besoin d'être réglées par le prefab joueur
  (cas actuel du « Projectile direct »), ajouter un mécanisme de
  « surcharge de profil » dans le profil lui-même plutôt que de dupliquer les
  propriétés.

### R2 — Normaliser les « zones » (TechniqueField / ElementalZone)

- Extraire un socle commun de zone : cycle de vie, réseau, rendu de zone,
  application d'effet. Les murs élémentaires et les obstacles temporaires
  peuvent partager le même composant avec un profil différent.
- `ElementalZone` pourrait devenir un type de `TechniqueField` (avec un
  profil dédié) si la mécanique (dégâts répétés, repoussée, vitesse) tient dans
  le profil. Sinon, partager au minimum le rendu de zone et le cycle de vie.

### R3 — Registre de techniques dérivé

- Un seul point de déclaration des techniques : un fichier (ou un
  `static` par élément) qui expose une liste de `(TechniqueId, TechniqueDefinition)`.
  Le dictionnaire de `TechniqueCatalog` serait construit à partir de cette
  liste, avec une assertion de complétude (chaque valeur de l'enum doit être
  mappée) à l'initialisation.
- Les groupes d'application pourraient être déclarés explicitement par
  élément (Feu/Foudre/Eau) plutôt que dérivés par différence d'ensembles.

### R4 — Normaliser la couche VFX

- Rendre `TimedVfxEmitter` agnostique de l'élément : la pose de preview serait
  fournie par chaque sous-type (un `PreviewMotion` par élément) plutôt que
  codé en dur pour le feu.
- Créer un composant de base commun pour les effets de combat temporisés
  (âge, palette de couleur, gestion de `LineRenderer`, destruction) afin de
  réduire la duplication entre `ElementalSpellImpact`, `LightningStrikeVfx`,
  `LightningThrustVfx`, `WaterPrisonVfx`, `ExplosiveSealVfx`.
- Unifier l'autorité de destruction : soit tout côté hôte, soit tout côté
  client avec un timestamp de naissance synchronisé.

### R5 — Fixer le réseau (SB3003)

- Pour chaque champ signalé, soit synchroniser un état minimal
  (timestamp de naissance + durée), soit reconstruire l'état local à partir
  d'états synchronisés. L'objectif : 0 avertissement SB3003.

### R6 — Audit des ressources de publication

- Ajouter à `vfx_quick_check` (ou un nouvel outil) une vérification croisée :
  chaque chemin `vfx/…` ou `models/…` référencé dans le code doit être présent
  dans la liste `Resources` de `shura.sbproj`.
- Ajouter les trois préfab manquants (ou vérifier qu'ils sont couverts par les
  dépendances).

### R7 — Un projet de tests

- Créer un projet de tests (xUnit ou NUnit) pour la logique hors moteur :
  `TechniqueLoadout`, `TechniqueArea.Intersects`, `VfxSpawnVolume`,
  `VfxPaletteCompiler` (parse de palette).
- L'objectif est de pouvoir valider une refonte sans lancer le moteur.

## Validation réalisée (sans moteur)

| Test | Résultat |
|---|---|
| `dotnet build` sur `Code/shura.csproj` | **0 erreur**, 20 avertissements (16 SB3003 + 4 CS1570, voir F5) |
| `dotnet build` sur `Editor/shura.editor.csproj` | **0 erreur**, 26 avertissements hérités (20 du projet Code, 6 du moteur) |
| Recensement des références de VFX du code vs liste de `shura.sbproj` | 3 préfab manquants (voir F6) |
| Recensement des entrées du dictionnaire vs valeurs d'enum | 60 entrées / 60 valeurs (complet) |
| Recensement des fichiers de définition | 54 fichiers |

## Blocages

- **Pas d'exécution moteur** (contrainte VRAM) : l'analyse est statique ; les
  temps de vie, les effets réseau en migration de hôte et le rendu réel ne
  sont pas vérifiés à l'exécution.
- Le comportement exact des techniques dépend des préfab et des matériaux
  d'assets qui ne sont pas lus en entier ici (seul le code C# a été analysé).

## Fichiers produits

- `ANALISE_ARCHITECTURE.md` (ce document)

## Prochaine étape recommandée

Commencer par **R1** (une source de vérité par technique) et **R5** (fixer le
réseau, 0 avertissement SB3003) : ce sont les deux points qui ont le plus d'impact
sur la simplification et qui sont les plus faciles à valider par compilation.
Ensuite **R3** (registre de techniques) et **R6** (audit de publication) qui
sont des gains sans refonte importante.
