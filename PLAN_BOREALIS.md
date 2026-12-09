# Plan de travail de Shura après Borealis

Le jalon de jouabilité est accepté après l’essai en arène du 9 décembre 2026. La référence pour la suite est le jeu avec les shaders Slang, les techniques déclenchées et les déplacements testés. Les constats de départ sont dans l’[audit Borealis](AUDIT_BOREALIS.md).

| Ordre | Travail | Résultat pour passer à la suite |
|---|---|---|
| 1 | Git, puis compatibilité des matériaux | Un état de référence reproductible et des ressources du duel qui rendent correctement sous Borealis. |
| 2 | Combat, présentation et animation | Le duel complet fonctionne tantôt comme hôte, tantôt comme client. |
| 3 | Publication locale | Un paquet local permet de rejouer le scénario avec les changements actuels. |
| 4 | LOD automatiques des modèles | Utiliser la génération de Borealis sur les modèles du projet. |
| 5 | Particules natives | Reprendre les essais après la décision sur les LOD. |
| Reporté | Éclairage | Reprendre le chantier sur une map plus proche de la version finale. |
| Reporté | Analyse des performances | Reprendre les mesures lors de l’analyse approfondie. |

Le relevé des règles de combat peut commencer pendant le diagnostic des matériaux. Une migration de rendu et une modification de ses courbes doivent être essayées séparément pour que l’on puisse expliquer un changement à l’image.

## Point d’avancement du 9 décembre 2026

| Chantier | État | Reste à valider |
|---|---|---|
| 1. Git et état de référence | Dépôt local, tag Borealis et récupération des fichiers LFS vérifiés. | Ouvrir et reconstruire le jeu depuis le checkout propre. Les dernières corrections de rendu de la boule de feu et du contrôle VFX restent à versionner. |
| 2. Matériaux et Slang | Migration acceptée après l’essai en arène. Les 16 shaders sont convertis et les 64 matériaux de végétation retrouvent leurs textures. Le catalogue atteint 121/121 à chaud. | Reprendre ce chantier si une régression de migration est reproductible. |
| 3. Commandes et combat | Jalon accepté après l’essai des techniques et des déplacements. Les essais côté hôte ont couvert le double déclenchement, l’interruption et l’impact. | Garder les vérifications côté client, la parade, le KO et la réapparition pour un essai multijoueur ultérieur. |
| 4. Présentation et animation | Le coup frontal est animé. Les couches de feu ont été rétablies et les compositions déclenchées directement dans l’arène. | Valider le geste, les sons et les effets vus côté client. Caler les événements de son et de traînée, puis vérifier leur arrêt à l’interruption. |
| 5. Performances et réseau | Analyse approfondie reportée. Deux lancements et une session au repos ont été profilés en éditeur. | Conserver les captures et reprendre le protocole lors de l’analyse dédiée. |
| 6. Particules natives | Pilotes réalisés sur les étincelles, le Slash Feu et le ruban réfractif Eau. Les effets testés gardent leur rendu spécialisé. | Les mesures de coût sous charge restent reportées. |
| 7. Arbres et LOD | Passage aux LOD automatiques de Borealis après essai du tropical témoin. Les modèles du projet conservent leur maillage de base. | Employer la même convention pour les prochains imports. |
| 8. Décor et éclairage | Reporté à une map plus proche de la version finale. | Reprendre le lightmapper et le post-traitement sur cette carte. |
| 9. Paquet jouable | Le premier export local démarre dans l’arène et contient les ressources du duel. | Refaire le paquet avec l’animation et les corrections Slang. |

Le joueur a accepté le jalon après un essai des techniques et des déplacements en arène. La parade, le KO et la réapparition à deux restent à vérifier à l’occasion d’un essai réseau. Les défauts déjà présents avant Borealis sortent du périmètre de la migration. La publication locale et les essais de rendu peuvent avancer pendant le report de l’analyse des performances.

## Journal d’exécution

- **Git.** Point de départ `07ca3a8`, tag `baseline-borealis-26.12.08`. Git LFS a vérifié 1 245 fichiers et le checkout de référence a récupéré les binaires. Le plus gros fichier directement inscrit dans Git est un export Niagara textuel de 7,06 Mio.
- **Compatibilité moteur.** Les trois matériaux témoins ont reproduit une erreur d’include. Sur cette installation Steam, 133 en-têtes absents ont été restaurés depuis la révision publique Facepunch du 8 décembre `fb2ad6c`, avec vérification des empreintes et en conservant les fichiers déjà présents. Le manifeste local des ajouts est dans `%TEMP%/shura-borealis-restored-headers.json`. Les trois matériaux témoins ont ensuite été recompilés. Les conversions Slang automatiques ont été essayées puis retirées après un contrôle visuel dégradé.
- **Combat.** Les commandes de projectile direct et de coup frontal convergent vers le lanceur. Le test du RPC côté hôte a créé un seul projectile sur deux demandes rapprochées, accepté la commande de mêlée par slot et confirmé l’interruption d’une charge de boule de feu. Au second essai, le client a rejoint l’arène malgré des tentatives de téléchargement de textures générées en échec. Avec deux joueurs présents, un lancement côté hôte a traversé charge, vol et impact joueur. La parade et la réapparition pilotées par le client restent à éprouver.
- **Animation.** Le coup frontal utilise le clip `Melee_Punch_Attack_Right`. Le geste atteint l’extension mesurée de la main au changement de phase. Le test côté hôte a observé le clip pendant la préparation et la reprise de l’AnimGraph après le geste. Il reste à comparer ce que voit le client et à caler les événements de son et de traînée.
- **Publication locale.** L’arène est la scène de démarrage. L’aperçu avec les règles ciblées estime 437 fichiers et 415,9 Mo. L’export `Exports/Borealis-20261209-001912` contient l’arène, les trois sons de la boule de feu, sa palette et ses deux prefabs. L’exécutable a démarré et créé le joueur local. Ce paquet date d’avant le commit du coup frontal animé. Le journal de son premier lancement indique 74,3 s pour le chargement du jeu sur cette machine, alors que l’éditeur et le client de test étaient également actifs.
- **Référence VFX intermédiaire.** Après retrait des premières conversions Slang, le catalogue donnait 109 réussites sur 121. Sur 48 pas et trois angles, le sol de l’aura d’eau produisait des pixels visibles. Cinq maîtres du feu restaient invisibles à ce stade.
- **Migration Slang et rendu.** Le noyau d’impact Feu retrouve ses textures (`168210e`). Les modèles de vol et la soumission des maillages ont aussi été corrigés dans le dossier de travail. Les 16 shaders ont ensuite été convertis (`3b0c7e3`). Sur s&box 26.12.08a, les 100 matériaux associés se chargent et le catalogue atteint 121/121 à chaud. Les effets Feu, Foudre et Eau ont été déclenchés directement dans l’arène après un échec de création du lobby lors de cet essai. La correction du shader `wet_foliage` (`a02c145`) rétablit les textures de ses 64 matériaux, avec le rendu de la fougère et de l’écorce vérifié par mesure de pixels.
- **Particules natives.** Avec la simulation des 55 étincelles d’impact et le sprite existant, le pilote natif a rendu des traits verticaux blancs, là où le renderer actuel produit des traînées orange orientées dans le sens du mouvement. Le pilote reste une comparaison et le renderer de jeu est conservé. Le coût comparatif, le ruban et la réfraction restent à mesurer.
- **Mesures et environnement.** Les relevés en arène ont été perturbés par la compilation des shaders, le transfert des ressources et le démarrage du paquet. Ils ne donnent pas de comparaison exploitable du duel ou de la salve. Les essais de LOD et de lightmapper restent à mener dans une session de mesure dédiée, à partir de matériaux vérifiés visuellement.

## 1. Git et état de référence

- [ ] Initialiser le dépôt local. Inventorier les sources et les fichiers générés, puis définir les règles LFS pour les gros binaires avant le premier ajout. Conserver les sources Unreal, les recettes d’import et, pour ce premier instantané, l’exception existante des `.shader_c`.
- [ ] Faire un premier commit et lui associer le build moteur, les résultats VFX connus et le chemin de l’arène. Garder les migrations de shader dans des commits distincts.
- [ ] Ouvrir un checkout propre dans l’éditeur, vérifier la compilation et lancer l’arène. Identifier les éventuels fichiers qui doivent être ajoutés au dépôt ou régénérés.

**Validation.** Le checkout permet de rouvrir Shura, de reproduire l’état visuel connu et de revenir à ce point après un essai.

## 2. Matériaux et migration Slang

- [ ] Reproduire sur la version moteur installée les erreurs de trois matériaux témoins. Prendre une surface de décor, un billboard et une couche de feu qui échoue. Vérifier la présence des includes de compatibilité et le résultat d’une recompilation réelle.
- [ ] Si la chaîne historique recompile, vérifier les ressources concernées et mettre à jour le relevé d’erreurs. Si un shader partagé demeure bloquant, porter un cas simple en Slang, puis le shader VFX nécessaire au duel. Préserver les propriétés des matériaux et les paramètres transmis par C#.
- [ ] Vérifier qu’une modification de palette atteint le nouveau shader, puis contrôler exposition, émission, opacité, profondeur et fusion. Comparer les instants de charge, de pic et d’extinction aux références disponibles.
- [ ] Diagnostiquer les échecs du catalogue par couple maître et variante. Commencer par le vol et l’impact du feu, puis traiter l’aura d’eau et reproduire le cas intermittent de l’épée de foudre. Contrôler la graine, le cadrage et l’instant attendu avant d’attribuer l’échec au rendu.

**Validation.** Les matériaux nécessaires au duel et au test de végétation compilent et s’affichent. Chaque correction VFX est vérifiée sur la ressource seule, ses compositions et un déclenchement dans une scène sans VFX Review. Lancer `vfx_quick_check` sur l’élément touché puis sur tout le catalogue en fin de lot. Chaque échec restant est associé à un cas reproductible ou à une limite identifiée du contrôle. [Portage Niagara](SourceAssets/Unreal/vfx/PORTAGE_NIAGARA.md)

## 3. Commandes et règles de combat

- [ ] Relever le comportement actuel par bouton et par slot pour le projectile direct et le coup frontal. Couvrir visée, réglages du projectile, équipement, sprint, interruption, recharge et réactivation.
- [ ] Faire passer les deux entrées par la même validation hôte. Préserver les différences voulues entre techniques et donner à chaque lancement réussi un seul point de consommation de la recharge. Vérifier ce qui arrive à une action en cours quand une nouvelle demande est refusée.
- [ ] Rejouer les cas depuis l’hôte et le client distant, dont bouton et slot pressés dans le même intervalle, parade, mise KO et réapparition avec équipement conservé. Vérifier que les deux joueurs observent la même issue.

**Validation.** Une seule action part par intention acceptée. À technique et état identiques, les deux entrées appliquent les mêmes règles. Les 50 définitions peuvent évoluer au rythme des techniques travaillées. [Lanceur](Code/Techniques/TechniqueCaster.cs)

## 4. Présentation des techniques et animation

- [ ] Prendre la boule de feu comme pilote. Tracer les phases de préparation, vol, impact, interruption et fin. À chaque phase, préciser le prefab, le son, l’attache et la condition de nettoyage. Extraire les références d’habillage dans un profil éditable si le pilote permet de les régler sans toucher à la définition de combat.
- [ ] Donner aux effets joués un contrat simple de création, d’attache, d’arrêt d’émission et de fin de traîne. Faire piloter ces mêmes ressources par VFX Review avec son horloge et sa graine. Vérifier les prefabs existants avant de renommer un type sérialisé.
- [ ] Intégrer un geste de coup frontal avec anticipation, phase active et récupération. L’hôte fixe la touche. Les événements de clip synchronisent gestes, sons et traînées côté présentation. À l’interruption ou au KO, la présentation nettoie ses effets même si le clip s’arrête en cours.
- [ ] Jouer le duel avec les sélections courte et longue portée. Observer la préparation à distance, la parade au contact et l’impact contre le décor. Affiner les signaux visuels et sonores à partir de ce que le défenseur comprend effectivement.

**Validation.** La préparation donne au défenseur le temps de prendre une décision. Le joueur distant voit un geste et des effets cohérents avec l’issue du combat. Aucun son ni effet attaché ne persiste après interruption ou réapparition hors de la durée prévue.

## 5. Performances et réseau

L’analyse approfondie est reportée. Les mesures du 9 décembre ont été faites en éditeur sur s&box 26.12.08a, avec un processus déjà démarré, dans `scenes/multiplayer-practice.scene`.

| Mesure | Résultat |
|---|---|
| Deux passages en mode jeu | Image maximale de 1 359 et 2 034 ms. Le moteur passe 627 et 882 ms dans `HostFiles.ReadAndPublishContent`, tandis que la désérialisation principale dure 311 et 356 ms et que la construction de la collision du terrain prend 175 et 199 ms. Le GPU est occupé 5,4 et 9,1 ms sur ces images. |
| Pic suivant lors du premier passage | Un pic de 727 ms se concentre dans `WaitForContent.Continuation`. La plus longue pause GC de la capture atteint 717 ms et le journal signale une restitution du tas de cette durée. |
| Arène au repos à chaud | 900 images sur 10 s. Le profiler indique 2,46 ms au p50 et 7,52 ms au p99 côté thread principal, 6,26 ms de temps GPU médian et 429 appels de dessin médians. |

Les captures sont enregistrées localement dans `%LOCALAPPDATA%/sbox/profiles`, avec les horodatages `073858` et `073955` pour les lancements et `073933` pour le repos. Aucun des blocages de plus de 7 s des anciens journaux n’a été reproduit dans ces fenêtres. À la reprise, comparer les phases de lancement du paquet à jour et mesurer la charge des techniques avec un cadrage fixe.

- [ ] Capturer trois scénarios reproductibles avec les mêmes réglages et cadrages. Utiliser l’arène au repos, le duel, puis plusieurs effets et champs simultanés. Relever le premier lancement à froid et les répétitions à chaud.
- [ ] Comparer les temps d’image CPU et GPU en p50 et p99, les allocations et pauses GC, le coût de la transparence et les appels de dessin. Refaire le relevé hors éditeur. Utiliser le profiler Borealis et placer des marqueurs locaux si une capture ne permet pas de localiser un coût.
- [ ] Relever le trafic hôte/client, le nombre d’objets répliqués et le coût des recherches de cibles avec plusieurs champs actifs. Le format de référence reste le duel à deux. Refaire ce test au nombre de joueurs visé si le format du jeu s’élargit.
- [ ] Corriger le poste dominant mesuré et rejouer le même scénario. Envisager un registre ou une requête spatiale si les recherches de cibles deviennent significatives. Examiner les allocations du HUD ou le rattrapage des pas d’émetteur si les pics les désignent.

**Validation.** Une capture reproductible montre le coût courant et la source des principaux pics dans le duel. Les budgets de performance sont choisis selon le matériel et la cadence visés.

## 6. Particules natives

- [ ] Comparer le renderer actuel et `ParticleSpriteRenderer` sur une étincelle simple, avec la même simulation et une même graine. Tester taille projetée, couleur, orientation, extinction et coût lors d’une salve.
- [x] Essayer le ruban natif sur le mouvement du Slash Feu. Comparer les mêmes points, un rythme d’échantillonnage plus faible et l’extinction.
- [x] Isoler le ruban réfractif d’eau puis superposer deux jets. Vérifier le fond capturé, l’occlusion et l’ordre des couches à deux résolutions.

**Ruban Feu.** Essai effectué sur la trajectoire Kwang pendant 0,487 s, avec la durée de vie de 0,25 s du maître. À 400 ms et avec les mêmes douze points, le rendu actuel modifie 2 310 pixels et le rendu natif avec le même matériau en modifie 8 558. En réduisant la largeur native au tiers, il en modifie 2 568, mais l’intersection des masques rapportée à leur union reste de 12 %. À 15 Hz, la ligne native ne dispose que de quatre points autour du pic et cesse de dessiner entre 550 et 650 ms. À 800 ms, les trois variantes n’affichent plus de ruban. Le système natif suit une particule et utilise les UV et le profil d’une ligne. Le ruban actuel oriente la largeur avec la pose de la lame, interpole la trajectoire et passe le fondu de chaque point à son shader. [Renderer natif](https://github.com/Facepunch/sbox-public/blob/master/engine/Sandbox.Engine/Scene/Components/Particles/Renderers/ParticleTrailRenderer.cs)

**Ruban Eau.** Sur un fond rayé, désactiver la réfraction modifie 160 pixels en 384 × 216 et 310 en 768 × 432 au seuil de trois niveaux de couleur. Le centre de l’obstacle opaque reste intact devant les deux jets. Intervertir les jets affecte 2 et 4 pixels à ces résolutions pour ce cadrage. Le `ParticleTrailRenderer` affiche le matériau de ligne témoin mais aucun pixel du matériau Eau. Le dessin actuel capture et lie `SlashFrame`, dont le shader a besoin. Garder ce dessin pour le ruban réfractif. [Capture du fond](Code/Vfx/Fire/FireSlashRibbon.cs) · [Shader du ruban](Assets/shaders/water_ribbon.shader)

**Contrôles en moteur.** Les compositions de Slash Feu et Eau se sont déclenchées et éteintes en lecture normale dans une scène temporaire. Les contrôles ciblés ont donné Feu 60/60 et Eau 30/30. Le catalogue complet a donné 117/121 sur deux passages, avec les cas déjà observés de l’épée de foudre et du sol de l’aura d’eau, chacun en variante et en maître. Les pilotes n’ont demandé aucun changement aux ressources jouées.

**Validation.** Chaque comparaison donne une décision par type de couche. Étendre un renderer natif s’il conserve les caractéristiques visibles et apporte un gain mesuré ou simplifie sensiblement la création de variantes. Les simulations Niagara de référence restent disponibles pour comparer. [Portage Niagara](SourceAssets/Unreal/vfx/PORTAGE_NIAGARA.md)

## 7. Arbres et LOD

Sur s&box 26.12.08a, le [tropical témoin](Assets/models/vegetation/trees/sm_tree_tropic_01.vmdl) et sa [copie avec le seul LOD0](Assets/models/vegetation/trees/sm_tree_tropic_01_lod_trial.vmdl) ont été rendus avec un `ModelRenderer`, comme dans le prefab de décor. Les deux utilisent le même FBX et les mêmes matériaux. Le moteur génère effectivement six niveaux par matériau sur la copie.

| Géométrie | Base | Niveaux suivants, en triangles |
|---|---:|---|
| Chaîne actuelle | 3 845 | 2 307, 1 923, 1 345, puis 4 pour le billboard |
| Tronc automatique | 946 | 467, 232, 104, 45, 22, 13 |
| Lianes automatiques | 952 | 476, 238, 119, 59, 29, 16 |
| Feuillage automatique | 1 947 | 972, 486, 243, 121, 60, 30 |

Borealis choisit le niveau par matériau. En additionnant le niveau le plus simplifié de chacun des trois matériaux, on obtient 59 triangles. Ce total décrit la géométrie disponible, indépendamment du choix effectué à un cadrage donné.

Sur des rendus de 768 × 432 à deux azimuts, le recouvrement des masques de pixels entre les versions est de 97 à 98 % à 2 400 et 4 800 unités. Une fois le billboard sélectionné, le recouvrement descend à 44–57 % selon l’angle et la distance. Dans un cadrage du test, le billboard est confirmé à 5 400 unités par le rendu du LOD4 forcé. Ces valeurs dépendent du cadrage et la comparaison de masques ne juge ni le vent, ni les ombres, ni le scintillement en mouvement.

**Décision après essai en jeu.** Utiliser les LOD automatiques de Borealis pour les modèles du projet. La migration retire les groupes explicites de 76 modèles, dont 65 qui avaient des niveaux simplifiés et 11 qui déclaraient seulement le niveau de base. Les maillages FBX restent disponibles. Les billboards qui servaient de dernier LOD sortent des chaînes de rendu. La génération est déjà active dans Shura. Les futurs modèles importés suivent la même convention avec le maillage de base seul.

Après recompilation, les 76 modèles contiennent un seul niveau explicite et conservent le même nombre de triangles par matériau au LOD0. La génération de cinq ou six niveaux selon la partie du modèle a été observée sur Tropical 01 et Tropical 02.

La comparaison visuelle ci-dessus porte sur `sm_tree_tropic_01`. Borealis génère des niveaux lorsque le modèle est éligible et qu’il trouve une simplification. Réserver les mesures GPU en bosquet à la reprise de l’analyse des performances. [Conditions de génération dans Borealis](https://github.com/Facepunch/sbox-public/blob/master/engine/Borealis.Backend/BackendModel.cs)

## 8. Décor et éclairage

Les essais d’éclairage sont reportés à une map plus proche de la version finale.

- [ ] Tester le lightmapper sur un secteur statique de l’arène, avec les flashes et lumières des sorts dynamiques. Comparer à exposition fixe la lisibilité d’un adversaire à contre-jour, le coût et la taille des données produites.
- [ ] Revoir les volumes de post-traitement sur le trajet du duel si des transitions d’exposition masquent un signal de combat.
- [ ] Diviser le prefab de décor par responsabilité uniquement si les modifications de terrain, de placement ou d’ambiance se gênent en pratique. Vérifier alors ses deux scènes utilisatrices.

**Validation.** Le secteur pilote permet de choisir l’éclairage selon la lisibilité en combat et le coût observé. Le découpage du décor reste une décision d’édition fondée sur un besoin constaté.

## 9. Paquet jouable

- [ ] Prévoir un accès à l’arène depuis le paquet de test. Vérifier la scène de démarrage, qui pointe actuellement sur `minimal`, et la capacité effective du lobby pour l’essai.
- [ ] Produire un paquet local, puis le lancer sur un profil propre. Vérifier les ressources chargées par chemin depuis C#, notamment les prefabs, palettes et sons du duel. Tester aussi le tout premier lancement, qui peut déclencher des compilations de shaders.
- [ ] Rejouer à deux la préparation interrompue, la parade, l’impact contre le décor et la réapparition. Consigner ce que chaque joueur voit et entend.

**Validation.** Deux joueurs peuvent lancer le même paquet et terminer le scénario de duel avec toutes les ressources présentes. Ce paquet sert de référence pour les prochains sorts et essais de rendu.
