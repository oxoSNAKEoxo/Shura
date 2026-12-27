# Bilan du pilote Eau

Le [pilote Eau](../Assets/spell_vfx/scenes/spell-vfx-water-pilot.scene) regroupe sept presets et huit usages. Le projectile et l’explosion partagent une définition et disposent de vues séparées dans le studio. La palette privilégie un bleu pâle, des reflets clairs et des gouttes qui se détachent du mouvement.

| Primitive | Composition et lecture |
| --- | --- |
| Projectile | Un volume de jet étiré, entouré d’un film fin et de gouttes semées selon la distance parcourue. |
| Explosion | À l’arrivée, le jet se défait en gerbes courbes qui s’amincissent. Leurs hauteurs varient et les gouttes poursuivent leur course sous l’effet de la gravité. |
| Impact | Une gerbe basse, plus ramassée, et une seule salve de gouttes. |
| Zone | Une flaque irrégulière sur laquelle se croisent des ondes décentrées. De petites éclaboussures ponctuent la surface. Le volume découpé donne une emprise lisible au sol. |
| Aura | Un film animé enveloppe le personnage et la lame dans le même aperçu. Il suit leurs mouvements, tandis que les gouttes détachées restent en espace monde. |
| Dash | Le personnage avance rapidement en gardant son film. Un ruban continu s’étire sur la distance parcourue et des gouttes sont éjectées vers l’arrière. |
| Traînée | Le ruban suit la base et la pointe de la lame. L’émission des gouttes est liée à la distance balayée. |
| Lien | Un filet continu relie les torses, avec une légère flèche et des reflets qui glissent vers la cible. Les gouttes partent de côté puis retombent. Le pilote associe un personnage fixe et un personnage en mouvement. |

Shura fournit le mouvement des gouttes, le principe du ruban et les références d’éclaboussure au sol. Les masques locaux `T_Water.PNG` et `T_raindrop.PNG` sont convertis en un atlas 512² à couverture en alpha et en niveaux de gris. Le film autour d’un personnage ou d’une arme, son étirement pendant le dash et le filet entre deux personnages sont des compositions propres au nouveau catalogue.

Le jet et la flaque utilisent le shader maître découpé déjà présent et une copie de matériau dédiée, préparée au chargement. Les films, les ondes et les gouttes réutilisent le shader de sprites existant et ses fondus de taille apparente et de proximité. Deux matériaux locaux règlent la palette. Le rendu utilise des tampons et des emplacements préalloués. Les couches sont réduites à mi-distance et les gouttes sont coupées au loin. Les ressources et la simulation de présentation résident dans le module Spell VFX.

## Vérification

- Les huit usages se déclenchent dans le pilote. Le projectile passe du vol à l’explosion, l’impact émet 25 gouttes et l’aura ouvre deux effets simultanés sur le personnage et la lame. La flaque, les ondes et les gouttes de zone sont isolables.
- Lors d’un déclenchement direct, l’extrémité du lien a suivi son ancrage mobile avec une erreur mesurée de zéro. L’arrêt a laissé les gouttes existantes continuer leur chute, puis les emplacements ont été libérés. Le volume de flaque a également été libéré à l’extinction.
- Les captures du pilote confirment la continuité du filet entre les personnages et les ondes au-dessus de la flaque. Le volume de zone est une surface découpée qui simule une flaque claire. Les gouttes restent discrètes en vue large, surtout sur le décor clair.
- `vfx_quick_check` passe à 30/30 sur les références Eau et à 121/121 sur le catalogue Shura.

La passe valide le rendu et le fonctionnement du pilote. La part de transparence à l’écran, les quantités finales de particules, le coût en combat de masse et le cache PSO froid restent à mesurer selon le [guide de conversion](GUIDE_CONVERSION_SHURA_VERS_SPELLVFX.md).
