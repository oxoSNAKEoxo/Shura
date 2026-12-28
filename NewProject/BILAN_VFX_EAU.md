# Bilan du pilote Eau

Le [pilote Eau](../Assets/spell_vfx/scenes/spell-vfx-water-pilot.scene) regroupe sept presets et huit usages. Le projectile et l’explosion partagent une définition et disposent de vues séparées dans le studio. La palette privilégie un bleu pâle, des reflets clairs et des gouttes qui se détachent du mouvement.

| Primitive | Composition et lecture |
| --- | --- |
| Projectile | Un noyau plus compact porte le motif d’eau de Shura. Deux pellicules torsadées prolongent sa surface et leurs reflets se déplacent dans le sens du jet. |
| Explosion | Les 18 sprites de `water-impact` reprennent le masque Splash de Shura, sa croissance et sa fragmentation. Ils s’ouvrent vite, puis se dispersent et laissent les gouttes poursuivre leur course. |
| Impact | Les 12 sprites du Splash de `water-hit` sont adaptés à l’échelle d’un contact. Le Flare et les gouttes ont leurs propres couches. |
| Zone | Deux couches de relief à des échelles différentes défilent en sens opposés. Les petits remous se détachent sur le fond, les reflets brillants sont plus doux et la bordure du maillage est plus fine. |
| Aura | Des nappes courbes plus jointives longent le personnage et la lame. La couverture du matériau laisse moins de trous dans les nappes. Le visage et la lame restent visibles. |
| Dash | Le film s’étire sur la distance parcourue. Les Splash de Shura naissent tous les 32 cm de déplacement, s’écartent vers les côtés et l’arrière, puis retombent en espace monde. Les gouttes conservent leur propre couche. |
| Traînée | Le `water-slash-trail` de Shura fournit le ruban Body/Core et son bruit, avec une durée de 0,322727 s et un échantillonnage à 46,55456 points/s. Le profil de mouvement utilise le champ Curl de la référence. Des fragments Splash et les gouttes naissent par distance. |
| Lien | Le filet garde sa courbure entre les torses. Ses variations de largeur et ses ondulations sont réduites, et la texture défile plus lentement. Les gouttes partent de côté puis retombent. |

Shura fournit le mouvement des gouttes, le ruban et l’éclaboussure. Les assemblages `water-hit` et `water-impact` appellent tous deux le maître `water-splash`. Ses formes viennent de `T_water.PNG`. Spell VFX précalcule la fragmentation dans l’atlas pour réutiliser le shader de sprites existant. Les tailles, la gravité et les vitesses viennent du maître et le contact resserre la gerbe à 72 % de l’explosion. Le masque `T_raindrop.PNG` et la simulation des gouttes sont conservés à l’identique.

Water Veil et Water Prison utilisent `water.vmat` et deux lectures de `T_Water_N.png`. Spell VFX reconstruit un relief scalaire à partir de cette normale. Le jet, la flaque et le voile lisent ce relief aux échelles 1 et 0,7, avec des vitesses UV de +0,05 et −0,05. Le shader maître Cutout reproduit les reflets par la pente du relief. Le matériau original combine directement deux normales et réfracte le décor. Cette version utilise la pente du masque et les nappes découpées pour rester dans la charte.

La palette des trois matériaux locaux de surface, d’écume et de ruban reprend les bleus froids et les reflets clairs de `water-palette.vfxpal`. Les couches de Splash et de gouttes gardent leur simulation. Les maillages du voile sont mis en cache et passent par le pool de maillages.

## Vérification

- Les huit usages se déclenchent dans le pilote. Le projectile passe du vol au Splash d’arrivée, l’impact conserve son émission de 25 gouttes et l’aura ouvre deux effets simultanés sur le personnage et la lame. Le Splash, le Flare et les gouttes de l’impact sont isolables.
- Lors d’un déclenchement direct, l’extrémité du lien a suivi son ancrage mobile avec une erreur mesurée de zéro. L’arrêt a laissé les gouttes existantes continuer leur chute, puis les emplacements ont été libérés. Le volume de flaque a également été libéré à l’extinction.
- Le voile a été vérifié seul puis avec les reflets et les gouttes. En déclenchement direct, les deux maillages ont suivi le personnage et la lame pendant des translations et des rotations, avec un écart de centrage mesuré de zéro. L’arrêt libère les deux instances et les gouttes terminent leur course.
- La couche Splash du dash s’isole dans le pilote. Elle est visible pendant le mouvement et s’éteint après l’arrêt. Une discontinuité de pose ouvre un nouvel historique, ce qui évite de semer des Splash entre les deux emplacements.
- Les captures du pilote couvrent le projectile et son arrivée, l’impact, la flaque, l’aura, le dash, la traînée et le lien. La flaque utilise une surface découpée et des remous superposés. Les gouttes restent discrètes en vue large, surtout sur le décor clair.
- Le montage original de Slash et le port sont comparés sur la trajectoire Kwang. Les couches ruban et Splash du port ont été isolées. Les mesures de la simulation donnent un pas de 0,02148 s, soit 46,55456 points/s, et confirment l’extinction après l’arrêt.
- `vfx_quick_check` passe à 30/30 sur les références Eau et à 121/121 sur le catalogue Shura.

La passe valide le rendu et le fonctionnement du pilote. La part de transparence à l’écran, les quantités finales de particules, le coût en combat de masse et le cache PSO froid restent à mesurer selon le [guide de conversion](GUIDE_CONVERSION_SHURA_VERS_SPELLVFX.md).
