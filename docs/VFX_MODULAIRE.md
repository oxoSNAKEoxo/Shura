# Socle VFX modulaire

## Objectif

Le socle sépare les **faits fournis par le gameplay**, les **réactions déclarées par une technique** et les **presets visuels**. Les émetteurs et assemblages existants restent utilisables sans réécriture. Ils deviennent des presets que le lecteur contextuel instancie, plutôt que le contrat obligatoire de chaque sort.

Le critère de migration est la conservation approximative du rendu existant. Les comparaisons de contrôle sont faites à graine et instant égaux, sans exiger une égalité bit à bit dans tous les futurs usages.

## Composants

### `VfxPlaybackContext`

Transporte les faits dont une composition a besoin : scène, lanceur, cible, origine, direction, point et normale de contact, progression de charge, dimensions de zone, vitesse, graine, timestamp et attaches nommées.

Le contexte ne contient aucune règle de dégâts, de collision ou de ciblage. Le gameplay reste propriétaire de ces règles.

### `VfxEventLayer`

Déclare une réaction :

- `EventId` : événement qui instancie le preset ;
- `StopEventId` : événement qui arrête son émission ;
- `Effect` : prefab dont la racine contient un `VfxReviewEffect` ;
- `Attachment` : origine, lanceur, cible, contact ou attache nommée ;
- `FollowAttachment` : suivi pendant la vie ou pose initiale seulement ;
- `OffsetCm`, `RotationOffset`, `Scale` et `ScaleSource` ;
- `Delay` et `Duration` ;
- `AllowRetrigger` pour les événements répétés.

Une couche peut uniquement arrêter une autre couche en laissant `Effect` vide. L'arrêt avant la fin du délai annule l'instanciation. L'arrêt après l'instanciation laisse les particules survivantes terminer leur vie.

### `VfxEffectPlayer`

Lit les couches enfants et possède leurs instances. `OneShot` détruit le lecteur après la dernière survivante ; désactivé, il attend d'autres événements ou un arrêt explicite.

`PreviewEventId` choisit l'événement utilisé par VFX Review. Sans réglage, le lecteur utilise `activate`, ou le premier événement déclaré si aucune couche `activate` n'existe. Le retour arrière reconstruit les instances avec la même graine.

## Modules d'émission

`VfxEmissionModule` sépare la planification des naissances de la simulation et du rendu. Les modules sont des composants d'authoring ; ils ne créent aucun objet de simulation dans les prefabs.

Deux premiers modules sont disponibles :

- `VfxBurstEmission` : `Count`, `Interval`, `StartDelay` et `Duration` ;
- `VfxRateEmission` : `Rate`, `StartDelay` et `Duration` ;
- `VfxDistanceEmission` : `SpacingCm`, `MaximumStepDistanceCm` et `MaximumBirthsPerStep`.

Plusieurs modules peuvent cibler une même couche. `TargetEmitter` indique le nom de l'émetteur sur la composition parente. Un module placé directement sur un émetteur ne nécessite pas de cible explicite. Cette organisation évite d'ajouter des composants aux instances liées des maîtres et rend les associations visibles à la racine de la composition.

`LightningSpriteEmitter`, `LightningRibbonEmitter` et `WaterSpriteEmitter` utilisent les modules lorsqu'ils en trouvent. En leur absence, leur planification historique reste inchangée. La durée de l'émetteur borne les modules finis ; un débit ou une répétition sans borne reste actif jusqu'à l'arrêt explicite. Les particules déjà nées terminent leur vie normalement.

L'émission par distance interpole position et temps à chaque franchissement d'espacement. Un porteur immobile ne produit pas de nouvelle particule. Une téléportation au-delà de `MaximumStepDistanceCm` ne rejoue pas le trajet. Les variants `water-slash-trail-distance.prefab` et `trail-thrust-distance.prefab` servent de validation ; ils ne remplacent pas les réglages temporels actuellement utilisés par les sorts.

## Existant migré

Deux chemins réels utilisent le socle :

- **Trait de foudre — Contact** : `spells/masters/bolt-contact.prefab`, alimenté par `ElementalSpellImpact` avec le point et la normale de contact ;
- **Percée foudroyante — Traînée** : `spells/masters/thrust-flight.prefab`, alimentée par `LightningThrustVfx` avec la position et la direction de ruée.

Les variants historiques `presets/impact-bolt.prefab` et `presets/trail-thrust.prefab` servent de référence A/B. Les variants `presets/impact-bolt-modules.prefab` et `presets/trail-thrust-modules.prefab` utilisés en jeu produisent les mêmes naissances avec des modules à la racine. Les autres phases et techniques continuent d'utiliser leurs lecteurs actuels.

Des compositions de référence existent aussi pour comparer le lecteur direct et le lecteur contextuel sur les impacts Feu, Eau et Lightning ainsi que sur les deux traînées Lightning.

## Créer une réaction

1. Créer un prefab avec un `VfxEffectPlayer` à la racine.
2. Ajouter un enfant avec un `VfxEventLayer`.
3. Choisir l'événement, le preset et l'attache. Ajouter les offsets et la modulation nécessaires.
4. Depuis le gameplay, fournir un `VfxPlaybackContext` et appeler `Dispatch` avec l'identifiant de l'événement. Aucun type d'émetteur ne doit être référencé par la technique.
5. Vérifier la composition seule, son événement dans le chemin de jeu et son extinction. VFX Review utilise le même lecteur.

Un événement peut être commun (`contact`, `flight`, `cancelled`, etc.) ou propre à une technique (`parry`, par exemple). Les nouveaux modules de simulation ou de rendu restent réservés aux capacités réellement nouvelles.

## Contrôles

```powershell
sbox-cli --call lightning_correction_check
sbox-cli --call vfx_architecture_check
sbox-cli --call vfx_quick_check '{"element":"lightning"}'
sbox-cli --call vfx_quick_check
```

`vfx_architecture_check` compare les démarrages directs et contextuels : matériaux, renderers actifs, nombre de particules, positions, vitesses, tailles et alpha. Il couvre aussi les variants historiques et modulaires, les salves et débits combinés, l'équivalence de l'ancien `SpawnSpacingCm`, l'arrêt à l'arrêt du porteur, la protection contre les téléportations, les événements répétés et personnalisés, les attaches nommées, la modulation par charge, les délais, l'arrêt avec survivantes, le nettoyage et le retour arrière de l'aperçu. Aucun fichier image n'est produit.

## Limites actuelles

- Les salves, débits temporels et naissances par distance sont modularisés pour les sprites et rubans Lightning ainsi que pour les sprites Water. Les formes de naissance, les forces, les autres familles et les autres types de renderers restent à décomposer progressivement.
- La modulation déclarative couvre actuellement l'échelle et les sources du contexte. Elle ne prétend pas encore remplacer toutes les propriétés des émetteurs.
- `Seed` et `Timestamp` appartiennent au contrat, mais leur synchronisation réseau reste à implémenter.
- Les autres sorts et les autres phases du Trait et de la Percée restent à migrer progressivement.
- Le contrôle rapide historique ne couvre pas encore toutes les réactions des techniques ; les scénarios de jeu restent nécessaires.
