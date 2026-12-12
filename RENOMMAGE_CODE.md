# Renommage C# — Table de correspondance

Plan de migration du code C# selon la [convention de nommage de Shura](ANALYSE_NOMMATURATION.md). La correspondance des techniques vient du catalogue `Code/Techniques/TechniqueCatalog.cs`.

## 1. Fichiers de définition de techniques

Le catalogue contient 60 techniques. La table prévoit 58 renommages de fichiers et conserve les deux noms déjà conformes. Le nom du fichier et celui du champ `TechniqueDefinition` reprennent le `TechniqueId`. Mettre à jour toutes les références au champ et conserver les noms et valeurs numériques de l’enum.

| Fichier actuel | Fichier cible | `TechniqueId` |
|---|---|---|
| `Explosion.cs` | `Explosion.cs` | `Explosion` |
| `ZonePosee.cs` | `GroundZone.cs` | `GroundZone` |
| `Onde.cs` | `Wave.cs` | `Wave` |
| `TirInstantane.cs` | `Ray.cs` | `Ray` |
| `ProjectileDirect.cs` | `Projectile.cs` | `Projectile` |
| `ProjectileEnCloche.cs` | `Lob.cs` | `Lob` |
| `CoupFrontal.cs` | `Frontal.cs` | `Frontal` |
| `Balayage.cs` | `Sweep.cs` | `Sweep` |
| `Enchainement.cs` | `Combo.cs` | `Combo` |
| `SautCharge.cs` | `Jump.cs` | `Jump` |
| `Ruee.cs` | `Dash.cs` | `Dash` |
| `BoostDeVitesse.cs` | `Speed.cs` | `Speed` |
| `Garde.cs` | `Guard.cs` | `Guard` |
| `Parade.cs` | `Parry.cs` | `Parry` |
| `ProtectionAbsorbante.cs` | `Shield.cs` | `Shield` |
| `DeplacementForce.cs` | `Force.cs` | `Force` |
| `Entrave.cs` | `Snare.cs` | `Snare` |
| `Interruption.cs` | `Interrupt.cs` | `Interrupt` |
| `Soin.cs` | `Heal.cs` | `Heal` |
| `Renforcement.cs` | `Resistance.cs` | `Resistance` |
| `Dissipation.cs` | `Cleanse.cs` | `Cleanse` |
| `ObstacleTemporaire.cs` | `Wall.cs` | `Wall` |
| `Piege.cs` | `Trap.cs` | `Trap` |
| `ObjetActif.cs` | `Emitter.cs` | `Emitter` |
| `ExplosionDeRepoussement.cs` | `PushExplosion.cs` | `PushExplosion` |
| `ExplosionRepoussementEtDegats.cs` | `DamagingPushExplosion.cs` | `DamagingPushExplosion` |
| `LeurreIllusoire.cs` | `Decoy.cs` | `Decoy` |
| `Substitution.cs` | `Substitution.cs` | `Substitution` |
| `BouleDeFeu.cs` | `Fireball.cs` | `Fireball` |
| `Camouflage.cs` | `Disguise.cs` | `Disguise` |
| `CourseSurParoi.cs` | `WallRun.cs` | `WallRun` |
| `LancerRapide.cs` | `QuickThrow.cs` | `QuickThrow` |
| `FilDEntrave.cs` | `Tripwire.cs` | `Tripwire` |
| `SceauExplosif.cs` | `ExplosiveSeal.cs` | `ExplosiveSeal` |
| `EcranDeBrume.cs` | `Mist.cs` | `Mist` |
| `RafaleDeVent.cs` | `WindGust.cs` | `WindGust` |
| `BalayageBas.cs` | `LowSweep.cs` | `LowSweep` |
| `BulleDEau.cs` | `WaterPrison.cs` | `WaterPrison` |
| `OndeSonore.cs` | `SoundWave.cs` | `SoundWave` |
| `SoinCanalise.cs` | `ChannelHeal.cs` | `ChannelHeal` |
| `MarionnetteDeCombat.cs` | `Puppet.cs` | `Puppet` |
| `PerceeChargee.cs` | `ChargedThrust.cs` | `ChargedThrust` |
| `RetourABalise.cs` | `RecallMark.cs` | `RecallMark` |
| `EntraveAuSol.cs` | `GroundBind.cs` | `GroundBind` |
| `DefenseReactive.cs` | `ReactiveDefense.cs` | `ReactiveDefense` |
| `NueeDirigee.cs` | `Swarm.cs` | `Swarm` |
| `Permutation.cs` | `Swap.cs` | `Swap` |
| `DeviationDeProjectile.cs` | `Deflect.cs` | `Deflect` |
| `TraitDeFoudre.cs` | `LightningBolt.cs` | `LightningBolt` |
| `JetDEau.cs` | `WaterJet.cs` | `WaterJet` |
| `EcranDeFlammes.cs` | `FlameScreen.cs` | `FlameScreen` |
| `SouffleDuDragon.cs` | `DragonBreath.cs` | `DragonBreath` |
| `MurDeFeu.cs` | `FireWall.cs` | `FireWall` |
| `GardeDEtincelles.cs` | `LightningGuard.cs` | `LightningGuard` |
| `PerceeFoudroyante.cs` | `LightningThrust.cs` | `LightningThrust` |
| `BalayageFoudroyant.cs` | `LightningSweep.cs` | `LightningSweep` |
| `MurDeFoudre.cs` | `LightningWall.cs` | `LightningWall` |
| `VoileDEau.cs` | `WaterVeil.cs` | `WaterVeil` |
| `VagueDeRessac.cs` | `WaterSurge.cs` | `WaterSurge` |
| `MurDEau.cs` | `WaterWall.cs` | `WaterWall` |

- `Definitions/DragonBreath.cs` contiendra le champ `TechniqueDefinitions.DragonBreath`. `Code/Techniques/DragonBreath.cs` contient le composant `DragonBreath`, utilisé par `TechniqueActions.StartDragonBreath`.
- Renommer aussi les membres restés en français et leurs usages dans le jeu, les aperçus et l’éditeur. Aligner par exemple `BouleDeFeuVisuals` sur `FireballVisuals`, `BouleDeFeuProjectile` sur `FireballProjectile`, `JetDEauVisuals` sur `WaterJetVisuals`, `JetDEauProjectile` sur `WaterJetProjectile`, `SceauExplosifField` sur `ExplosiveSealField`, `CastSceauExplosif` sur `CastExplosiveSeal` et `CastTraitDeFoudre` sur `CastLightningBolt`. Rechercher les anciens noms avec leurs préfixes et suffixes dans tout le code.

## 2. Fichiers partagés par plusieurs techniques

Ces deux fichiers complètent les 60 fichiers de définition présents dans `Code/Techniques/Definitions/`. Ils portent les noms de leur type partiel et de leur responsabilité.

| Fichier actuel | Fichier cible | Responsabilité |
|---|---|---|
| `Code/Techniques/Definitions/DefensesElementaires.cs` | `Code/Techniques/TechniqueActions.ElementalDefense.cs` | Partie de `TechniqueActions` qui démarre et termine la défense élémentaire et gère l’absorption. |
| `Code/Techniques/Definitions/MursEtRessac.cs` | `Code/Techniques/Definitions/TechniqueDefinitions.ElementalWalls.cs` | Partie de `TechniqueDefinitions` qui contient `CastElementalWall`. |

## 3. Autres renommages C#

| Fichier actuel | Fichier cible | Raison |
|---|---|---|
| `Code/Presentation/ProjectileVfx.BouleDeFeu.cs` | `Code/Vfx/ProjectileVfx.Fireball.cs` | Nom de technique et regroupement du partiel `ProjectileVfx` |
| `Code/Presentation/ProjectileVfx.JetDEau.cs` | `Code/Vfx/ProjectileVfx.WaterJet.cs` | Nom de technique et regroupement du partiel `ProjectileVfx` |
| `Code/Vfx/Review/SpellReviewCatalog.cs` | `Code/Vfx/Review/VfxReviewCatalog.cs` | Type `VfxReviewCatalog` |
| `Code/Vfx/Review/SpellReviewPreview.cs` | `Code/Vfx/Review/VfxReviewPreview.cs` | Type `VfxReviewPreview` et types associés `VfxReviewView`, `VfxReviewStage`, `VfxReviewSpell` |
| `Editor/VfxReviewCatalog.cs` | `Editor/VfxReviewTools.cs` | Le fichier contenait la classe `VfxReviewTools` (incohérence fichier/classe) |
| `Editor/SpellVfxPreviewWidget.cs` | `Editor/VfxReviewPreviewWidget.cs` | Type `VfxReviewPreviewWidget` |
| `Editor/SpellVfxViewport.cs` | `Editor/VfxReviewViewport.cs` | Type `VfxReviewViewport` |

## 4. Déplacements de fichiers (sans renommage)

| Fichier actuel | Destination |
|---|---|
| `Code/Presentation/TechniqueObject.Vfx.cs` | `Code/Techniques/` |
| `Code/Presentation/TechniqueField.Vfx.cs` | `Code/Techniques/` |
| `Code/Presentation/ElementalZone.Vfx.cs` | `Code/Techniques/` |
| `Code/Presentation/ElementalDefense.Vfx.cs` | `Code/Techniques/` |
| `Code/Presentation/MeleeSwing.Vfx.cs` | `Code/Combat/` |
| `Code/Presentation/ElementalSpellVfx.cs` | `Code/Vfx/` |
| `Code/Presentation/ExplosiveSealVfx.cs` | `Code/Vfx/` |
| `Code/Presentation/LightningStrikeVfx.cs` | `Code/Vfx/` |
| `Code/Presentation/LightningThrustVfx.cs` | `Code/Vfx/` |
| `Code/Presentation/ProjectileVfx.cs` | `Code/Vfx/` |
| `Code/Presentation/ProjectileVisuals.cs` | `Code/Vfx/` |
| `Code/Presentation/WaterPrisonVfx.cs` | `Code/Vfx/` |
| `Code/Presentation/TechniqueAudio.cs` | `Code/Techniques/` |

Après ces déplacements, `Code/Presentation/` ne contient que : `CombatHealthHud.razor{,scss}`, `TechniqueHud.razor{,scss}`, `TechniqueDebug.cs`, `PracticeAudioDebug.cs`, `FrontalGesture.cs`.

## 5. Application et vérification

1. Renommer les fichiers et les symboles ensemble. Pour les fichiers des sections 2 et 3 qui changent aussi de dossier, appliquer le renommage avant le déplacement ou dans le même lot. Mettre à jour `TechniqueCatalog.cs`, le reste du code, Razor et les références sérialisées si un nom de type change. Compiler le jeu et l’éditeur.
2. Terminer les déplacements des sections 2 à 4 en conservant les namespaces existants. Compiler et ouvrir les scènes et prefabs qui utilisent les composants déplacés.
3. Vérifier la correspondance entre le catalogue, les champs et les fichiers pour les 60 techniques. Contrôler le nom du type principal lorsque le fichier représente un type et accepter les parties nommées d’après leur rôle, comme `TechniqueField.Vfx.cs` et `VfxQuickCheck.cs`. Rechercher les anciennes références techniques dans le code, les scènes, les prefabs, la configuration et les outils.
4. Pour les changements qui touchent VFX Review ou des composants VFX, vérifier la découverte et l’aperçu en édition, puis la ressource isolée, ses compositions et le déclenchement dans une scène de jeu. Consigner les résultats de `vfx_quick_check` pour les éléments touchés et pour le catalogue en fin de lot, conformément au [Portage Niagara](SourceAssets/Unreal/vfx/PORTAGE_NIAGARA.md).
