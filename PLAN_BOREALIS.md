# Plan de travail de Shura après Borealis

Le premier jalon est un duel jouable à deux dans l’arène, avec une boule de feu lisible, un coup frontal animé et une parade. Les deux joueurs doivent pouvoir expliquer ce qui a touché, ce qui a été interrompu et pourquoi. Les constats de départ sont dans l’[audit Borealis](AUDIT_BOREALIS.md).

| Ordre | Travail | Résultat pour passer à la suite |
|---|---|---|
| 1 | Git, puis compatibilité des matériaux | Un état de référence reproductible et des ressources du duel qui rendent correctement sous Borealis. |
| 2 | Combat, présentation et animation | Le duel complet fonctionne tantôt comme hôte, tantôt comme client. |
| 3 | Mesures et publication locale | Le coût du duel est mesuré et un paquet local permet de rejouer le même scénario. |
| 4 | Particules natives, LOD et éclairage | Chaque essai se termine par une décision fondée sur le rendu, le coût ou le temps d’édition. |

Le relevé des règles de combat peut commencer pendant le diagnostic des matériaux. Une migration de rendu et une modification de ses courbes doivent être essayées séparément pour que l’on puisse expliquer un changement à l’image.

## Journal d’exécution

- **Git.** Point de départ `07ca3a8`, tag `baseline-borealis-26.12.08`. Git LFS a vérifié 1 245 fichiers et le checkout de référence a récupéré les binaires. Le plus gros fichier directement inscrit dans Git est un export Niagara textuel de 7,06 Mio.
- **Compatibilité moteur.** Les trois matériaux témoins ont reproduit une erreur d’include. Sur cette installation Steam, 133 en-têtes absents ont été restaurés depuis la révision publique Facepunch du 8 décembre `fb2ad6c`, avec vérification des empreintes et en conservant les fichiers déjà présents. Le manifeste local des ajouts est dans `%TEMP%/shura-borealis-restored-headers.json`. Les trois matériaux témoins ont ensuite été recompilés. Les conversions Slang automatiques ont été essayées puis retirées après un contrôle visuel dégradé.
- **Combat.** Les commandes de projectile direct et de coup frontal convergent vers le lanceur. Le test du RPC côté hôte a créé un seul projectile sur deux demandes rapprochées, accepté la commande de mêlée par slot et confirmé l’interruption d’une charge de boule de feu. Au second essai, le client a rejoint l’arène malgré des tentatives de téléchargement de textures générées en échec. Avec deux joueurs présents, un lancement côté hôte a traversé charge, vol et impact joueur. La parade et la réapparition pilotées par le client restent à éprouver.
- **Animation.** Le coup frontal utilise le clip `Melee_Punch_Attack_Right`. Le geste atteint l’extension mesurée de la main au changement de phase. Le test côté hôte a observé le clip pendant la préparation et la reprise de l’AnimGraph après le geste. Il reste à comparer ce que voit le client et à caler les événements de son et de traînée.
- **Publication locale.** L’arène est la scène de démarrage. L’aperçu avec les règles ciblées estime 437 fichiers et 415,9 Mo. L’export `Exports/Borealis-20261209-001912` contient l’arène, les trois sons de la boule de feu, sa palette et ses deux prefabs. L’exécutable a démarré et créé le joueur local. Ce paquet date d’avant le commit du coup frontal animé. Le journal de son premier lancement indique 74,3 s pour le chargement du jeu sur cette machine, alors que l’éditeur et le client de test étaient également actifs.
- **Référence VFX intermédiaire.** Après retrait des conversions Slang, le catalogue donne 109 réussites sur 121. Sur 48 pas et trois angles, le sol de l’aura d’eau produit des pixels visibles. Les cinq maîtres de feu en échec restent invisibles sous les trois angles à ce stade.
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

- [ ] Capturer trois scénarios reproductibles avec les mêmes réglages et cadrages. Utiliser l’arène au repos, le duel, puis plusieurs effets et champs simultanés. Relever le premier lancement à froid et les répétitions à chaud.
- [ ] Comparer les temps d’image CPU et GPU en p50 et p99, les allocations et pauses GC, le coût de la transparence et les appels de dessin. Refaire le relevé hors éditeur. Utiliser le profiler Borealis et placer des marqueurs locaux si une capture ne permet pas de localiser un coût.
- [ ] Relever le trafic hôte/client, le nombre d’objets répliqués et le coût des recherches de cibles avec plusieurs champs actifs. Le format de référence reste le duel à deux. Refaire ce test au nombre de joueurs visé si le format du jeu s’élargit.
- [ ] Corriger le poste dominant mesuré et rejouer le même scénario. Envisager un registre ou une requête spatiale si les recherches de cibles deviennent significatives. Examiner les allocations du HUD ou le rattrapage des pas d’émetteur si les pics les désignent.

**Validation.** Une capture reproductible montre le coût courant et la source des principaux pics dans le duel. Les budgets de performance sont choisis selon le matériel et la cadence visés.

## 6. Particules natives

- [ ] Comparer le renderer actuel et `ParticleSpriteRenderer` sur une étincelle simple, avec la même simulation et une même graine. Tester taille projetée, couleur, orientation, extinction et coût lors d’une salve.
- [ ] Faire un essai de ruban natif sur un seul mouvement si le renderer permet de reproduire les propriétés nécessaires. Vérifier continuité à faible cadence, largeur en virage, UV et extinction après arrêt.
- [ ] Isoler une couche d’eau réfractive puis superposer deux jets. Mesurer à deux résolutions et vérifier les occlusions et l’ordre de transparence avant de changer la capture du fond.

**Validation.** Chaque comparaison donne une décision par type de couche. Étendre un renderer natif s’il conserve les caractéristiques visibles et apporte un gain mesuré ou simplifie sensiblement la création de variantes. Les simulations Niagara de référence restent disponibles pour comparer. [Portage Niagara](SourceAssets/Unreal/vfx/PORTAGE_NIAGARA.md)

## 7. Arbres et LOD

- [ ] Vérifier d’abord le matériau du billboard et observer la transition de l’arbre tropical témoin autour des deux derniers seuils.
- [ ] Faire une copie de ce modèle sans LOD auteur. Vérifier que les LOD automatiques s’appliquent à son mode de placement réel, puis rejouer un trajet dans un bosquet à densité constante.
- [ ] Comparer silhouette, ombres, vent et scintillement en mouvement, ainsi que le temps GPU près et loin. Utiliser le même trajet si les seuils existants méritent un ajustement.

**Validation.** La décision porte sur le modèle testé et sa famille. Garder les LOD actuels sur les arbres tant que l’alternative n’atteint pas la même qualité avec un avantage concret. Les accessoires opaques sans billboard peuvent servir de premier cas d’adoption plus large.

## 8. Décor et éclairage

- [ ] Tester le lightmapper sur un secteur statique de l’arène, avec les flashes et lumières des sorts dynamiques. Comparer à exposition fixe la lisibilité d’un adversaire à contre-jour, le coût et la taille des données produites.
- [ ] Revoir les volumes de post-traitement sur le trajet du duel si des transitions d’exposition masquent un signal de combat.
- [ ] Diviser le prefab de décor par responsabilité uniquement si les modifications de terrain, de placement ou d’ambiance se gênent en pratique. Vérifier alors ses deux scènes utilisatrices.

**Validation.** Le secteur pilote permet de choisir l’éclairage selon la lisibilité en combat et le coût observé. Le découpage du décor reste une décision d’édition fondée sur un besoin constaté.

## 9. Paquet jouable

- [ ] Prévoir un accès à l’arène depuis le paquet de test. Vérifier la scène de démarrage, qui pointe actuellement sur `minimal`, et la capacité effective du lobby pour l’essai.
- [ ] Produire un paquet local, puis le lancer sur un profil propre. Vérifier les ressources chargées par chemin depuis C#, notamment les prefabs, palettes et sons du duel. Tester aussi le tout premier lancement, qui peut déclencher des compilations de shaders.
- [ ] Rejouer à deux la préparation interrompue, la parade, l’impact contre le décor et la réapparition. Consigner ce que chaque joueur voit et entend.

**Validation.** Deux joueurs peuvent lancer le même paquet et terminer le scénario de duel avec toutes les ressources présentes. Ce paquet sert de référence pour les prochains sorts et essais de rendu.
