# Plan audio des sorts Feu, Foudre et Eau

Proposition à valider avant intégration. Le catalogue compte 24 usages répartis sur 21 presets. Pour chaque élément, le projectile et son explosion partagent un preset et disposent chacun de leur événement sonore. L’impact de contact a son propre preset.

## Les sons de Shura

Les chemins courts du plan renvoient aux événements `.sound` sous `Assets/audio/techniques/`. Le tableau donne la durée totale du fichier source à sa vitesse d’origine. Les fenêtres proposées plus bas correspondent à la durée de lecture visée, fondu compris. Les coupes et les boucles restent à vérifier à l’écoute.

| Événement Shura | Fichier source | Durée | Usage dans Shura |
| --- | --- | ---: | --- |
| [`fireball/cast`](../Assets/audio/techniques/fireball/cast.sound) | `cast.flac` | 4,087 s | Préparation de Fireball. Pose de Fire Wall et lancement de Dragon Breath. |
| [`fireball/prepare`](../Assets/audio/techniques/fireball/prepare.sound) | `prepare.flac` | 2,043 s | Activation d’Ember Strike et amorce d’Explosive Seal, en fenêtres courtes. |
| [`fireball/flight`](../Assets/audio/techniques/fireball/flight.sound) | `flight.flac` | 1,115 s | Suit Fireball du lancement à l’impact ou à la fin. Sert aussi de souffle à Fire Wall et Dragon Breath. |
| [`fireball/impact`](../Assets/audio/techniques/fireball/impact.sound) | `impact.flac` | 3,158 s | Arrivée de Fireball, impact d’Ember Strike et d’Explosive Seal, contact avec Fire Wall. |
| [`lightning/cast`](../Assets/audio/techniques/lightning/cast.sound) | `cast.wav` | 2,402 s | Charge de Lightning Thrust et Sweep. Lancement de Thrust, Guard et Wall, avec arrêt à la fin de l’effet ou à l’impact selon le sort. |
| [`lightning/impact`](../Assets/audio/techniques/lightning/impact.sound) | `impact.wav` | 1,191 s | Décharge à l’activation et à l’impact de Bolt. Contact de Guard, Thrust et Wall. Lancement et contact de Sweep. |
| [`water/cast`](../Assets/audio/techniques/water/cast.sound) | `cast.wav` | 0,816 s | Charge et lancement de Water Jet. Mise en place de Surge, Wall, Veil et Prison. |
| [`water/impact`](../Assets/audio/techniques/water/impact.sound) | `impact.wav` | 3,792 s | Contact de Jet, Surge, Wall et Veil. Fermeture de Veil et Prison. Shura borne ces lectures entre 0,75 et 1,20 s selon le cas. |
| [`melee/swing`](../Assets/audio/techniques/melee/swing.sound) | `swing.wav` | 0,240 s | Départ du geste Frontal. |
| [`melee/impact`](../Assets/audio/techniques/melee/impact.sound) | `impact.wav` | 0,180 s | Contact de Frontal. |
| [`SW_Fire_Slash_01_.WAV`](../SourceAssets/Unreal/vfx/fire/audio/SW_Fire_Slash_01_.WAV) | Archive Unreal | 1,480 s | Source du portage Fire Slash à auditionner. Aucun événement de technique Shura relevé pour ce fichier. |

Références Shura principales. [Fireball](../Code/Techniques/Definitions/Fireball.cs), [Fire Wall](../Code/Techniques/Definitions/FireWall.cs), [Lightning Bolt](../Code/Techniques/Definitions/LightningBolt.cs), [Lightning Sweep](../Code/Techniques/Definitions/LightningSweep.cs), [Water Jet](../Code/Techniques/Definitions/WaterJet.cs), [Water Veil](../Code/Techniques/Definitions/WaterVeil.cs), [Water Prison](../Code/Techniques/Definitions/WaterPrison.cs), [Frontal](../Code/Techniques/Definitions/Frontal.cs) et [cycle de lecture audio](../Code/Techniques/TechniqueAudio.cs).

## Feu

Le couple vol et explosion reprend Fireball. Fire Wall donne la référence de la zone. Le souffle bref sert au mouvement et le crépitement de fond aux effets qui persistent.

| VFX | Son proposé et référence | Déclenchement et position | Durée visée |
| --- | --- | --- | --- |
| Projectile | `fireball/flight`, comme Fireball. | Au départ effectif. Suit le projectile et s’arrête à l’impact, à la disparition ou à l’annulation. | Temps de vol, 0,19 s en pilote. Fondu de 0,03 s à l’arrivée au plus. |
| Explosion | `fireball/impact`, comme Fireball et Explosive Seal. Prendre l’attaque et la queue du feu. | Une fois au point de détonation, dès le premier éclat. | 1,60–1,85 s, avec une fin progressive. |
| Impact | Attaque de `fireball/impact`, comme Ember Strike, en version courte. | Au contact, à la position touchée. | 0,35–0,45 s, fondu final de 0,08 s. |
| Zone | `fireball/cast` court pour la pose, puis boucle discrète extraite de `fireball/flight`. Association reprise de Fire Wall. | À l’allumage et au centre de la zone. La boucle tient pendant l’émission des flammes. | Pose de 0,40 s. Fond pendant les 5 s d’émission du pilote, sortie sur 0,25 s. |
| Aura | Attaque douce de `fireball/prepare`, d’après l’activation d’Ember Strike. | À l’attache initiale, sur le porteur ou l’arme. Une seule lecture si les deux s’allument ensemble. | 0,20–0,30 s. L’aura reste silencieuse après l’allumage. |
| Dash | Extrait de `fireball/flight` pour accompagner l’accélération. | Au premier déplacement, sur le personnage, jusqu’au freinage. | 0,24 s de déplacement, puis une queue de 0,08–0,12 s. |
| Traînée | `SW_Fire_Slash_01_.WAV` à essayer en premier. `melee/swing` avec une touche de `fireball/flight` si la version archivée couvre trop le geste. | Au départ du balayage qui produit la traînée, près de sa source. Un déclenchement par geste. | 0,40–0,60 s pour la version Slash, avec une queue courte qui peut dépasser le geste. |
| Lien | Mise en place courte avec `fireball/prepare`, puis boucle douce extraite de `fireball/flight`, d’après le souffle de Fire Wall. | À l’établissement, au milieu du segment. Le son suit les deux extrémités via ce point. | Attaque de 0,20 s. Fond tant que le lien existe, fondu de 0,20 s à la rupture. |

## Foudre

Bolt donne l’attaque de référence. La densité vient de quelques impulsions nettes ponctuant les effets persistants. Les arcs visuels d’une même salve partagent un seul son.

| VFX | Son proposé et référence | Déclenchement et position | Durée visée |
| --- | --- | --- | --- |
| Projectile | Attaque de `lightning/cast`, comme le lancement de Lightning Guard. | Au départ effectif, sur le projectile. Arrêt à l’arrivée ou à l’annulation. | Temps de vol, 0,175 s en pilote. Fondu de 0,02–0,03 s à l’arrivée. |
| Explosion | `lightning/impact`, comme Bolt, avec sa décroissance. | Une fois à la position de la décharge principale. | 0,80–0,95 s. |
| Impact | Attaque de `lightning/impact` raccourcie, comme le contact de Bolt. | Au premier contact, sur la cible au point touché. | 0,20–0,30 s, fondu final de 0,05 s. |
| Zone | Couche basse tirée de `lightning/cast`, d’après Lightning Wall. Claquement de `lightning/impact` aux salves principales. | Fond au centre à l’apparition du nuage. Décharge au premier arc de chaque salve audible, dans le nuage. | Fond pour les 4 s actives du pilote, sortie de 0,15 s. Décharges de 0,12–0,20 s, espacées d’au moins 0,40 s. |
| Aura | Court fragment de `lightning/cast`, d’après la mise en charge de Thrust. | À l’attache au personnage ou au katana, une seule voix si l’activation est commune. | 0,20–0,30 s. Son d’attache seul. |
| Dash | Attaque de `lightning/cast`, sur le modèle de Thrust. | Au premier déplacement. Suit le personnage, puis s’éteint au freinage. | 0,24 s et une queue de 0,06–0,10 s. |
| Traînée | `melee/swing` et bref accent de `lightning/impact`, d’après le lancement de Sweep. | Au passage de la lame. Les deux couches partent au même instant, une fois par geste. | 0,24–0,32 s pour l’ensemble. |
| Lien | Une impulsion courte de `lightning/impact`, reprise de la décharge de Bolt. | À l’établissement, puis au passage des impulsions fortes. Une voix ponctuelle suit la position de l’impulsion sur le lien. | 0,10–0,18 s par impulsion, intervalle de départ de 0,45–0,70 s. Arrêt des impulsions à la rupture. |

## Eau

Water Jet fournit le départ et le contact. Water Surge, Water Veil et Water Prison servent de référence pour une masse d’eau, un filet continu et leur retombée. Les petits éclats restent en retrait du splash principal.

| VFX | Son proposé et référence | Déclenchement et position | Durée visée |
| --- | --- | --- | --- |
| Projectile | `water/cast` dans une fenêtre courte, comme au lancement de Water Jet. | Au départ effectif, sur la masse d’eau. Sortie à la collision ou à la disparition. | Temps de vol, 0,30 s en pilote. Fondu de 0,04 s à l’arrivée au plus. |
| Explosion | `water/impact` dans la fenêtre de Water Surge et Water Jet, avec l’attaque du splash et sa retombée. | Une fois au point d’éclatement. | 0,85–1,10 s. |
| Impact | Début de `water/impact`, en raccourcissant le contact de Water Veil. | À la surface touchée, au premier splash. | 0,30–0,40 s, fondu final de 0,07 s. |
| Zone | `water/cast` à la formation, puis boucle douce à monter à partir d’une portion de retombée de `water/impact`. Water Wall sert de référence pour la pose. | Au centre de la flaque dès sa formation. Le fond accompagne l’agitation de la surface. | Pose de 0,30–0,45 s. Fond pour les 4 s actives du pilote, sortie de 0,25 s. |
| Aura | `water/cast` court, d’après la mise en place de Water Veil. | Au premier contact de l’eau avec le porteur ou l’arme. Une seule voix si l’attache est commune. | 0,25–0,35 s. Son d’attache seul. |
| Dash | `water/cast` sur la poussée et une touche de `water/impact` pour le premier groupe de splashs clairement visible. | Jet au premier déplacement, suit le personnage. Splash au point d’émission, pendant le mouvement. Une lecture pour le groupe. | Jet sur les 0,24 s du dash. Splash de 0,18–0,25 s avec fondu final. |
| Traînée | `melee/swing` avec un fragment de `water/cast` pour le passage de la lame. Références Frontal et Water Jet. | Au début du balayage, près de la lame, une fois par geste. | 0,30–0,42 s pour l’ensemble. |
| Lien | `water/cast` raccourci à la mise en eau, puis boucle fine tirée de la retombée de `water/impact`, d’après Veil et Prison. | Une seule source au milieu du lien, qui se déplace avec les extrémités. | Mise en eau de 0,20–0,25 s, fond pendant l’attache, sortie de 0,20 s. |

## Intégration et essais après validation

1. **Écouter les sources et caler les coupes.** Reprendre les événements et les réglages existants de Shura. Préparer les variantes courtes localement au catalogue. Les fichiers d’origine sont des lectures ponctuelles. Pour les fonds de zone et de lien, vérifier qu’un fragment tient en boucle avec un fondu de raccord et garde le timbre attendu. Si aucun passage ne s’y prête, essayer des accents espacés pour le Feu et la Foudre, et la pose suivie d’une retombée unique pour l’Eau.
2. **Lier les sons aux événements du sort.** Prendre le départ, la collision, l’attache, le premier mouvement du dash et la fin effective comme déclencheurs. En pilote, le dash part environ 0,10 s après l’anticipation. En jeu, suivre le mouvement réel. Pour une technique Shura qui joue déjà le même événement, vérifier la responsabilité du déclenchement pour éviter les doublons. Les préparations et les contacts additionnels restent pilotés par la technique qui les possède.
3. **Vérifier le cycle complet en écoute.** Jouer chaque VFX isolé dans sa scène pilote, puis en combinaison dans une scène de jeu. Tester une collision anticipée, un dash annulé, une arme et un personnage avec aura, deux personnages en mouvement reliés par un lien, la disparition d’une cible et plusieurs zones actives. Vérifier l’arrêt des voix au changement d’effet et les reprises après pause. Le déplacement manuel dans la timeline du pilote reste silencieux pour éviter de rejouer les événements déjà traversés.

Les choix à valider avant de passer à l’intégration sont les auras audibles à l’attache, le fond tenu des liens Feu et Eau, les impulsions du lien Foudre et l’essai du Fire Slash archivé. Les fenêtres indiquées donnent un point de départ commun pour comparer les effets à l’écoute.


## Décision finale validée — Audio hybride Eau
- **Zone Eau (`water-zone`)** : volontairement **sans boucle continue** (`zone-start` seul) pour éviter le bruit de chasse d'eau sur une flaque stagnante.
- **Aura Eau (`water-aura`)** : boucle sous-marine étouffée (`underwater_or_space_engine_0.ogg`, 45–550 Hz).
- **Lien Eau (`water-tether`)** : mélange sous-marin étouffé (72 %, 55–1100 Hz) + vague douce `wave_02.flac` (28 %, 120–1600 Hz).
