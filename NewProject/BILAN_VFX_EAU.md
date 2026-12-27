# Bilan du pilote Eau

Le [pilote Eau](../Assets/spell_vfx/scenes/spell-vfx-water-pilot.scene) regroupe sept presets et huit usages. Le projectile et l’explosion partagent une définition et disposent de vues séparées dans le studio. La palette privilégie un bleu pâle, des reflets clairs et des gouttes qui se détachent du mouvement.

| Primitive | Composition et lecture |
| --- | --- |
| Projectile | Un noyau plus compact porte le motif d’eau de Shura. Deux pellicules torsadées prolongent sa surface et leurs reflets se déplacent dans le sens du jet. |
| Explosion | Le jet s’ouvre en nappes larges et irrégulières. L’écume accroche les crêtes des nappes et les gouttes poursuivent leur course sous l’effet de la gravité. |
| Impact | Une gerbe plus courte s’ouvre en trois nappes avec leur propre courbure, accompagnée de la salve d’origine. |
| Zone | Une flaque irrégulière rejoue des ondes courtes depuis des points intérieurs. Le motif de fond reste en place et se déforme légèrement sur lui-même. L’écume apparaît par fragments sur les crêtes. |
| Aura | Trois pans courbes de film longent le personnage et la lame dans le même aperçu. Les motifs et les crêtes suivent la surface de chaque pan, tandis que les gouttes détachées restent en espace monde. |
| Dash | Le personnage avance rapidement en gardant son film. Un ruban continu s’étire sur la distance parcourue et des gouttes sont éjectées vers l’arrière. |
| Traînée | Le ruban suit la base et la pointe de la lame. L’émission des gouttes est liée à la distance balayée. |
| Lien | Un filet continu relie les torses, avec une légère flèche et des reflets qui glissent vers la cible. Les gouttes partent de côté puis retombent. Le pilote associe un personnage fixe et un personnage en mouvement. |

Shura fournit le mouvement des gouttes, le ruban et les références d’éclaboussure au sol. L’atlas 512² rassemble les profils de film, d’écume et de nappe à partir de `T_water.PNG`, `slash_ribbon_core.png` et `T_CloudTiled_03_M.PNG`. Le masque `T_water_google.PNG` fournit le relief du jet et de la flaque. Le masque `T_raindrop.PNG` et la simulation des gouttes sont conservés à l’identique.

Le jet et la flaque utilisent le shader maître découpé avec deux variantes de matériau préparées au chargement. La flaque présente un relief animé localement avec les deux défilements directionnels à zéro. Les films, les ondes et les gouttes réutilisent le shader de sprites existant et ses fondus de taille apparente et de proximité. La texture du film suit les coordonnées de la nappe et le mouvement des filets. Les crêtes d’écume rejoignent le lot des gouttes. Le rendu utilise des tampons et des emplacements préalloués.

## Vérification

- Les huit usages se déclenchent dans le pilote. Le projectile passe du vol à l’explosion, l’impact émet 25 gouttes et l’aura ouvre deux effets simultanés sur le personnage et la lame. La flaque, les ondes et les gouttes de zone sont isolables.
- Lors d’un déclenchement direct, l’extrémité du lien a suivi son ancrage mobile avec une erreur mesurée de zéro. L’arrêt a laissé les gouttes existantes continuer leur chute, puis les emplacements ont été libérés. Le volume de flaque a également été libéré à l’extinction.
- Les captures du pilote couvrent le projectile et son arrivée, l’impact, la flaque, l’aura, le dash, la traînée et le lien. La flaque utilise une surface découpée et des remous superposés. Les gouttes restent discrètes en vue large, surtout sur le décor clair.
- `vfx_quick_check` passe à 30/30 sur les références Eau et à 121/121 sur le catalogue Shura.

La passe valide le rendu et le fonctionnement du pilote. La part de transparence à l’écran, les quantités finales de particules, le coût en combat de masse et le cache PSO froid restent à mesurer selon le [guide de conversion](GUIDE_CONVERSION_SHURA_VERS_SPELLVFX.md).
