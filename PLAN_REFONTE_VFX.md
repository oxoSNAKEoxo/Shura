# Shura — Plan de refonte des VFX de techniques

## Résultats des essais d’implémentation

| Partie | Résultat observé |
|---|---|
| Jet d’eau en combat | Dans une scène temporaire avec lanceur, sol et mur, le chemin de lancement du jeu produit une traînée pour le prefab de base et deux pour la variante. À 60 Hz, la variante a deux traînées et un impact à l’image 42. À l’image 66, les deux traînées ont disparu. À l’image 84, le projectile et l’impact ont disparu. Une destruction pendant la charge laisse zéro traînée et zéro impact. |
| Aperçu du document | L’émetteur joué reçoit une durée de vie de 0,20 s, puis 0,63 s après une modification non enregistrée, puis 0,20 s après annulation. Le scénario du Jet d’eau double suit un virage avec les deux émetteurs et leur décalage. Un maître de gouttes et la composition Water Aura s’ouvrent aussi dans le panneau. |
| Trait de foudre | Trois couches, dont un filament dupliqué en mémoire, atteignent la même cible à deux distances dans l’aperçu. Le halo du prefab garde son épaisseur et son opacité d’origine. |
| Souffle du dragon | Dans l’aperçu à l’image 20, le maximum de vitesse du jet central passe d’environ 1 945 à 381 cm/s avec l’obstacle proche. |
| Voile d’eau | Le scénario a un premier contact et un second contact pendant le maintien. Le troisième déclenche la rupture. Les réactions sont toutes terminées à l’image 90. |
| Catalogue | Les scénarios des 15 sorts et de la variante se lancent dans le panneau. La variante est enregistrée dans le catalogue VFX Review d’Eau. Le contrôle rapide donne 30/30 pour Eau, 30/30 pour Foudre, 60/60 pour Feu et 121/121 au premier passage sur le catalogue entier. Le dernier passage donne 119/121 et retrouve les deux échecs du relevé initial, la couche Floor de Water Aura et son maître. |

La comparaison visuelle en combat des autres familles, la validation avec un second client et la migration du comportement spécialisé de chaque sort restent ouvertes. Les tests de lancement du panneau couvrent le chargement des scénarios, puis le passage à l’image 20. Les tests détaillés couvrent les cas listés dans le tableau.

## Mode d’emploi pour l’agent qui exécute la refonte

Commencer à **A0**. Exécuter les cases dans l’ordre. Les sections « Lot » plus bas expliquent le résultat artistique attendu. Les cases ci-dessous servent au suivi de l’implémentation. Cocher une case après avoir exécuté son essai. À côté de la case, indiquer la scène ou la ressource utilisée et le résultat réellement observé. À la reprise, lire ces observations, vérifier le travail déjà présent et reprendre à la première case ouverte.

Travailler depuis la racine de Shura. Lire [les instructions du projet](AGENTS.md), puis le [guide de portage](SourceAssets/Unreal/vfx/PORTAGE_NIAGARA.md). Utiliser la compétence s&box de l’installation pour opérer dans l’éditeur. Pour une modification de prefab, utiliser les outils de l’éditeur et conserver les instances liées. Vérifier la compilation après chaque changement de code avant d’interpréter un résultat visuel.

### A — Établir le point de comparaison

- [x] **A0 · Vérifier l’environnement.** Éditeur Shura 26.12.08a, prefab du Mur de feu actif sans modification en attente et compilation réussie.
- [ ] **A1 · Relever le comportement actuel.** Ouvrir [le Jet d’eau](Assets/vfx/water/spells/water-jet.prefab). Identifier ses étapes Charge, Flight et Contact, le maître des gouttes et celui de l’impact. Dans une copie d’essai, dupliquer les gouttes en vol puis la couche d’impact. Compter séparément les enfants configurés et les émetteurs effectivement lancés. La référence mesurée est 2 enfants → 1 émetteur en vol, 2 → 2 au contact. Si le résultat a déjà changé, inspecter le lecteur existant avant de le remplacer.
- [ ] **A2 · Capturer la référence.** Jouer le Jet d’eau en scène de combat. Relever le temps choisi et conserver une vue à la charge, en vol, au premier contact et après extinction. Exécuter `vfx_quick_check` avec `element = "water"`. Garder les noms des échecs pour comparaison.

### B — Faire jouer une composition complète dans le jeu

- [ ] **B1 · Suivre le chemin de lecture.** Lire `CombatProjectile`, `ProjectileVfx.Update`, `BeginWaterFlight`, `ShowWaterImpact`, puis `SpellVfx.Part`, `SpawnLayer` et `PlayBurst`. Repérer où la phase est choisie, où le prefab est retrouvé par chemin et où le vol ne conserve qu’une instance. Identifier les autres appelants avant de changer une méthode partagée.
- [ ] **B2 · Donner une source au lecteur.** Sur le chemin du Jet d’eau, résoudre la ressource visuelle au démarrage puis passer cette source aux étapes. Permettre aussi à l’appelant de fournir la racine du document ouvert. Vérifier dans une scène temporaire qu’une valeur changée sur cette racine arrive jusqu’au clone joué. Si le clone reçoit la valeur enregistrée, rechercher une nouvelle résolution par chemin entre l’étape et l’instanciation.
- [ ] **B3 · Jouer tous les enfants actifs du vol.** Dans le lecteur migré, énumérer les couches configurées, appliquer une seule fois leur transform locale et garder les instances lancées. Reprendre le test A1 avec un léger décalage entre les deux traînées. Attendu : deux instances en jeu et deux traînées visibles. Désactiver la seconde et vérifier qu’il en reste une. Vérifier aussi la présence du noyau et de l’impact d’origine.
- [ ] **B4 · Traiter le mouvement et la fin.** Faire tourner le porteur dans une scène d’essai. Vérifier que les deux points d’émission suivent le porteur et que les gouttes déjà nées suivent leur espace de simulation. Au contact, appeler l’arrêt sur chaque couche concernée, jouer l’impact une fois, laisser vivre les survivantes, puis vérifier leur disparition. Annuler pendant la charge et vérifier l’absence de départ et d’objet visuel résiduel.

### C — Mettre le rendu à côté du document ouvert

- [ ] **C1 · Construire la vue minimale.** Partir de la session de prefab active. Utiliser une scène temporaire, une caméra et la composition clonée depuis le document. Consulter [la vue de revue existante](Code/Vfx/Review/VfxReviewPreview.cs) pour le pilotage temporel. Ouvrir le Jet d’eau, jouer sa couche de gouttes, fermer puis rouvrir le panneau. Vérifier la libération de la première scène et la conservation de la sélection du document.
- [ ] **C2 · Brancher édition et annulation.** Modifier une surcharge depuis l’inspecteur. Rejouer le clone avec la même graine jusqu’au même instant en gardant la caméra. Vérifier successivement la modification sans sauvegarde, Annuler, Rétablir, enregistrer et rouvrir. Comparer aussi la valeur du maître. Pour isoler une panne, relever les valeurs dans le document, le clone et l’asset enregistré selon le protocole de [l’analyse](ANALYSE_REFONTE_VFX.md).
- [ ] **C3 · Relier sélection et contexte.** Ajouter lecture, pause, pas à pas et isolement. Sélectionner la deuxième traînée, l’isoler, changer sa taille puis revenir à l’assemblage au même instant. Afficher l’origine de la valeur et sa surcharge. En ouvrant un maître seul, vérifier que les mêmes commandes pilotent son aperçu.
- [ ] **C4 · Jouer la séquence.** Envoyer au lecteur de B2 les événements de charge, lancement, virage puis contact depuis le panneau. Conserver la même instance de lecture entre ces événements. Arrêter l’image au début de l’impact : les dernières gouttes du vol doivent encore être observables si leur durée de vie le permet. Exécuter la recette du lot 1 avant de migrer un autre sort.

### D — Étendre le modèle sur trois comportements différents

- [ ] **D1 · Trait de foudre.** Ouvrir [LightningStrikeVfx](Code/Vfx/LightningStrikeVfx.cs) et retrouver les deux appels qui demandent un trait par indice. Extraire une brique d’arc recevant deux points. Régler halo et filament dans leurs instances, puis dupliquer un trait. Déplacer la cible et réordonner les trois enfants. Valider que chacun garde ses réglages et que les trois relient les deux points dans le panneau et en combat.
- [ ] **D2 · Souffle du dragon.** Dans [DragonBreath](Code/Techniques/DragonBreath.cs), suivre la mesure de dégagement et son application à la vitesse. Faire parvenir cette entrée à la présentation. Dans le panneau, déplacer un obstacle devant une voie du souffle et afficher distance et vitesse résultante. Comparer les voies dégagées et obstruées à une situation équivalente en jeu.
- [ ] **D3 · Voile d’eau.** Dans [ElementalDefense](Code/Techniques/ElementalDefense.cs), retrouver les états de contact et de rupture existants. Piloter les couches avec ces entrées. Pendant un seul maintien, provoquer deux contacts distincts puis une rupture. Vérifier deux réactions placées aux bons endroits, une rupture et la fin des effets côté hôte et côté client.

### E — Prouver la création puis migrer

- [ ] **E1 · Créer une variante par le parcours artiste.** Dupliquer le visuel du Jet d’eau, donner des réglages différents à ses deux traînées, choisir un impact existant et affecter la variante à la technique d’essai. La jouer dans le panneau, en revue et en combat. Relever toute intervention C# nécessaire. Si un branchement spécifique au sort reste requis pour son visuel ou sa revue, corriger la découverte ou le lecteur commun et refaire l’essai.
- [ ] **E2 · Migrer un sort à la fois.** Prendre la liste des [15 sorts élémentaires](TECHNIQUES.md). Marquer ceux déjà validés en B–D. Pour chaque sort restant, noter son lecteur, ses phases, ses attaches, les valeurs réellement utilisées et ses dépendances. Capturer la référence, migrer, comparer et consigner le résultat sous son nom. Conserver le lecteur précédent pour les sorts qui en dépendent encore.
- [ ] **E3 · Terminer.** Rechercher les derniers appelants avant tout retrait de code de compatibilité. Mettre à jour le parcours artiste dans TECHNIQUES.md avec la variante testée. Exécuter le contrôle du catalogue entier et comparer les écarts à A2 et à l’état initial consigné dans l’analyse.

**Si un contrôle échoue.** Si l’émetteur seul est déjà incorrect, examiner sa simulation et son matériau. S’il fonctionne seul mais échoue dans la composition, examiner les surcharges, attaches et transforms. Si la composition fonctionne dans le panneau mais échoue en jeu, comparer la source chargée, les événements reçus et leur ordre. Si seul le client distant échoue, relever l’état de combat qu’il a reçu avant de modifier le rendu. Corriger au niveau propriétaire, relancer le même essai, puis vérifier les autres usages de la ressource. Un contrôle rapide réussi ne valide pas à lui seul ces essais.

## Objectifs

1. **Éditer et voir au même endroit.** Ouvrir un émetteur, une composition ou le visuel d’une technique, modifier un réglage et voir le résultat avant sauvegarde. Pouvoir juger une couche isolée, puis la retrouver au même instant dans le sort complet.
2. **Créer des effets par assemblage.** Pour une technique dont la mécanique existe, pouvoir construire une nouvelle apparence à partir de particules, rubans, surfaces, lumières et formes procédurales. Les attaches, les déclenchements et les paramètres artistiques doivent être lisibles et modifiables dans la ressource.

Le Jet d’eau est le premier livrable commun. Le premier chantier réussit si l’artiste peut modifier la traînée dans la fenêtre du prefab. Le second réussit si une deuxième traînée ajoutée au vol est effectivement lancée, déplacée et arrêtée en jeu. Le lecteur actuel permet déjà cette duplication à l’impact et l’ignore en vol. [Analyse et essais dans s&box](ANALYSE_REFONTE_VFX.md)

## Architecture à mettre en place

| Responsable | Décisions qui lui appartiennent |
|---|---|
| Technique de jeu | Produit les événements et les valeurs observables nécessaires au visuel : progression de charge, pose du porteur, point et normale de contact, rupture ou fin. Les règles de collision, de portée, de dégâts et leur autorité réseau restent dans le gameplay. |
| Ressource visuelle du sort | Associe un événement à une ou plusieurs compositions. Déclare leur attache, les entrées qu’elles utilisent et la condition qui termine leur émission. La technique référence cette ressource une seule fois. |
| Composition | Possède les instances liées, leur ordre, leurs décalages et leurs surcharges. Chaque couche activée est jouée. Une couche pilotée individuellement possède un rôle explicite qui survit à son déplacement dans la hiérarchie. |
| Émetteur, forme, matériau | L’émetteur possède la simulation et ses paramètres. La forme calcule une géométrie à partir de ses entrées, par exemple un arc entre deux points. Le matériau et son shader possèdent le rendu partagé. |
| Lecteur et outils | Le lecteur exécute la ressource reçue et suit les instances jusqu’à leur extinction. Le jeu fournit ses événements réels. L’éditeur fournit le document ouvert et un scénario reproductible. VFX Review utilise le même lecteur pour examiner les ressources enregistrées. |

Conserver les prefabs liés comme support de composition initial. Utiliser les composants de particules natifs de s&box pour les nouvelles briques simples et garder les implémentations spécialisées dont dépendent les effets portés. Introduire les propriétés communes au fil des usages vérifiés : émission par salve, temps ou distance, volume de naissance, espace de simulation, forces et courbes de vie. Pour chaque famille migrée, préserver les données transmises aux matériaux, les bornes du rendu et l’ordre des couches translucides. [Règles de portage et de correction](SourceAssets/Unreal/vfx/PORTAGE_NIAGARA.md)

## Lot 1 — Éditer et jouer le Jet d’eau de bout en bout

**Point de départ.** Capturer le sort actuel en charge, en vol, au contact et pendant l’extinction. Relever les ressources et les surcharges réellement utilisées par son lecteur. Le contrôle initial du catalogue compte 119 réussites sur 121 ; les deux échecs connus concernent la couche Floor de water-aura et son maître. Consigner ce point de comparaison avec les captures. [Définition et présentation du Jet d’eau](Code/Techniques/Definitions/WaterJet.cs) · [Lecture actuelle des couches](Code/Vfx/Shared/SpellVfxPart.cs)

**Chantier édition**

1. Ajouter un panneau de lecture associé au prefab ouvert. Jouer une copie temporaire issue de la session d’édition, y compris pour ses enfants liés. Toute modification artistique et son annulation passent par le document de l’éditeur.
2. Relier la sélection de la hiérarchie à l’isolement de la couche. Afficher la source du réglage, sa surcharge locale et, quand une valeur varie pendant le jeu, sa valeur effective à l’instant observé.
3. Ajouter lecture, pause, pas à pas et rejeu à graine fixe. Après une modification, reconstruire l’instance au même instant avec les mêmes événements et conserver le cadrage. Libérer la scène temporaire à la fermeture ou au changement de document.

**Chantier exécution**

1. Faire recevoir au lecteur la ressource à jouer. En aperçu, transmettre la composition issue du document ouvert jusqu’aux couches imbriquées. En jeu, fournir la référence portée par la technique.
2. Migrer Charge, Vol et Contact. À l’entrée en vol, lancer toutes les couches actives et conserver leurs instances. À chaque déplacement, actualiser les attaches. Au contact, couper les émissions concernées, laisser finir les particules survivantes et lancer l’impact selon la normale de surface. Traiter aussi l’annulation de la charge.
3. Relier le panneau à ce lecteur avec un scénario continu comprenant charge, lancement, virage et impact. Conserver le lecteur actuel pour les autres sorts pendant la migration.

**Recette du lot.** Dupliquer la traînée, changer sa taille sans sauvegarder, l’isoler, annuler puis rétablir la modification. Vérifier les deux traînées dans le virage et les dernières gouttes pendant les premières images de l’impact. Enregistrer, rouvrir, puis tirer dans une scène de jeu. Contrôler que les deux couches finissent, que les maîtres conservent leurs réglages et que l’annulation avant lancement ne laisse aucun effet actif.

## Lot 2 — Créer une forme procédurale avec le Trait de foudre

Extraire le calcul de l’arc dans une brique réutilisable recevant deux extrémités. Exposer les réglages qui définissent sa silhouette et sa décroissance. Configurer le halo et le filament dans la composition, avec leurs styles et leur ordre. Dans le panneau, permettre de déplacer les deux extrémités pendant l’édition. [Présentation actuelle du Trait de foudre](Code/Vfx/LightningStrikeVfx.cs)

**Recette du lot.** Ajouter un troisième trait, modifier sa largeur et son amplitude, puis déplacer la cible. Isoler ce trait, réordonner les couches et vérifier que chacune conserve son rôle. Comparer le résultat à courte et longue distance, en aperçu puis lors d’un tir en jeu.

## Lot 3 — Éditer des effets qui réagissent au combat

- **Souffle du dragon.** Fournir à la composition la pose de la bouche, la direction et la distance libre utilisée par chaque jet. Rendre visible la relation entre cette distance et la vitesse des flammes. Le scénario d’édition comporte un obstacle déplaçable. [Comportement actuel du souffle](Code/Techniques/DragonBreath.cs)
- **Voile d’eau.** Déclarer le début du maintien, les contacts répétés et la rupture. Permettre d’injecter deux contacts à des endroits et des instants distincts, puis de rompre le voile pendant qu’une réaction est encore visible. [Comportement actuel des défenses](Code/Techniques/ElementalDefense.cs)

**Recette du lot.** Comparer le souffle en espace libre et devant un obstacle proche. Pour le voile, vérifier le maintien, les deux réactions et la disparition finale. Rejouer ces situations en scène de combat côté hôte et côté client ; vérifier les positions, le nombre de réactions et le nettoyage des instances.

## Lot 4 — Créer une variante, puis migrer le catalogue

1. **Faire l’essai de création.** À partir de la mécanique du Jet d’eau, créer un visuel avec deux traînées différentes et un impact existant. L’affecter à la technique, le retrouver dans le catalogue et le jouer en combat. Relever toute étape nécessitant une modification du C#, une sauvegarde intermédiaire pour voir l’image ou un scénario de revue spécifique. Résoudre ces obstacles avant d’étendre la migration.
2. **Migrer par famille de comportement.** Commencer par les autres projectiles et impacts, puis les zones persistantes et les effets attachés au personnage. Pour chaque sort, relever la configuration active, conserver une référence visuelle, basculer le lecteur et comparer les mêmes événements. Les données de repli des anciens lecteurs doivent être distinguées des surcharges actives.
3. **Achever l’intégration des outils.** Faire découvrir les visuels de technique par leur référence et partager les scénarios réutilisables avec VFX Review. Retirer un ancien chemin de lecture après vérification de ses derniers usages. Mettre à jour le parcours de création dans [TECHNIQUES.md](TECHNIQUES.md) avec la variante effectivement réalisée.

## Validation de chaque livraison

Pour chaque import ou correction, appliquer les règles du projet : vérifier la ressource seule, ses compositions concernées, puis son déclenchement dans une scène sans VFX Review. Lancer `vfx_quick_check` sur l’élément touché et sur tout le catalogue en fin de lot. Respecter les dossiers `Assets/vfx/<élément>/` et le tag `vfx-review-surface` pour les nouveaux matériaux de surface à cataloguer.

Consigner les instants observés, le résultat en jeu et les écarts encore ouverts. Le contrôle rapide mesure un rendu initial. Le passage au lot suivant dépend aussi de la manipulation artistique décrite dans sa recette : modifier une couche, la voir dans son contexte, puis retrouver son comportement lors du vrai déclenchement.
