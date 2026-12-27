# Bilan du pilote Foudre

Le [pilote Foudre](../Assets/spell_vfx/scenes/spell-vfx-lightning-pilot.scene) regroupe sept presets et huit usages. Le projectile et l’explosion partagent une définition. Les trois priorités confirmées sont le cœur blanc à bord bleu froid, les salves au sol dans une brume basse et le lien parcouru d’impulsions et de branches.

| Primitive | Résultat par rapport au plan |
| --- | --- |
| Projectile | Trait allongé et rapide, tête lumineuse, petites branches et étincelles de vol. La chronologie du pilote permet de séparer le vol de l’arrivée. |
| Explosion | Le trait se reforme brièvement jusqu’au point d’arrivée. La retombée électrique associe des ramifications courtes et jusqu’à cinq sprites du Bolt de Shura. |
| Impact | Une frappe courte converge sur le point de contact. Un éclair ponctuel et des sprites électriques plus compacts accompagnent la salve d’étincelles. |
| Zone | Les décharges au sol s’allument avec de petits décalages au sein de chaque salve. Entre les décharges, treize volutes à différentes hauteurs forment le nuage bas. |
| Aura | Arcs autour du personnage et près de la lame. Les ancrages suivent la cible et de fines étincelles se libèrent. |
| Dash | Déplacement continu du personnage. Le bord électrique de l’aura s’active pendant l’accélération, tandis qu’un sillage brisé et les étincelles marquent son trajet. |
| Traînée | Le balayage interpole la base et la pointe de l’arme. Un voile très fin accompagne les deux bords électriques. Les étincelles naissent par distance. |
| Lien | Trajet principal lisible entre les torses, branches changeantes et impulsions qui avancent vers la cible. Le pilote montre un personnage fixe et un second en mouvement. |

Le trait reprend le scintillement à 32 Hz, le filament effilé et le halo du Bolt de Shura. Les jonctions des bandes partagent leurs sommets et les branches naissent sur la trajectoire principale. Les extrémités suivent la simulation à chaque pas. Les sprites d’impact reprennent les quatre motifs électriques de l’atlas Shura. Le nuage simule le volume avec des volutes espacées en profondeur, triées avec la caméra et éclaircies au rythme des salves. Les deux atlas réutilisent le shader de sprites. Les emplacements, les historiques et les tampons sont préalloués.

## Vérification

- Dans le pilote, les huit usages produisent une géométrie au moment prévu. Le vol passe à l’explosion à la fin de sa course et le contact produit une salve de 25 étincelles. La version révisée produit 234 sommets de nuage, soit 13 volutes, pendant et entre les salves.
- Au déclenchement direct, le lien a gardé son extrémité mobile à l’ancrage attendu à chacun des paliers testés. Les particules sont réduites à mi-distance et coupées au loin et hors champ. Le lien et ses particules sont entièrement retirés après l’arrêt et leur extinction.
- Les captures de la zone pendant et entre deux salves, du lien, de l’aura, du dash et de la traînée ont permis de vérifier la palette, le contour et le mouvement. L’analyse confirme que le pilote respecte la direction convenue pour cette passe de réglage visuel.
- Le contrôle des références Shura passe à 30/30 pour la Foudre et 121/121 sur le catalogue après redémarrage de l’éditeur.

Le profilage de production en foule, le cache PSO froid et le resserrage des quantités de particules restent à mesurer conformément au [guide de conversion](GUIDE_CONVERSION_SHURA_VERS_SPELLVFX.md).
