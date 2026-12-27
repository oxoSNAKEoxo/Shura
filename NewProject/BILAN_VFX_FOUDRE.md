# Bilan du pilote Foudre

Le [pilote Foudre](../Assets/spell_vfx/scenes/spell-vfx-lightning-pilot.scene) regroupe sept presets et huit usages. Le projectile et l’explosion partagent une définition. Les trois priorités confirmées sont le cœur blanc à bord bleu froid, les salves au sol dans une brume basse et le lien parcouru d’impulsions et de branches.

| Primitive | Résultat par rapport au plan |
| --- | --- |
| Projectile | Trait allongé et rapide, tête lumineuse, petites branches et étincelles de vol. La chronologie du pilote permet de séparer le vol de l’arrivée. |
| Explosion | Décharge radiale brève à la destination. Le noyau, les branches et les étincelles sont isolables. L’impulsion occupe un rayon visiblement plus grand que le contact. |
| Impact | Flash compact au point de contact et quelques arcs courts. Les étincelles sont émises en une salve, puis s’éteignent rapidement. |
| Zone | Six branches principales par salve de près, avec des intervalles où la brume reste visible entre les décharges. La brume est simulée visuellement par neuf nappes douces au ras du sol. Les ramifications emploient aussi des micro-arcs issus de l’atlas Shura. |
| Aura | Arcs autour du personnage et près de la lame. Les ancrages suivent la cible et de fines étincelles se libèrent. |
| Dash | Déplacement continu du personnage. Le bord électrique de l’aura s’active pendant l’accélération, tandis qu’un sillage brisé et les étincelles marquent son trajet. |
| Traînée | Le balayage interpole la base et la pointe de l’arme. Un voile très fin accompagne les deux bords électriques. Les étincelles naissent par distance. |
| Lien | Trajet principal lisible entre les torses, branches changeantes et impulsions qui avancent vers la cible. Le pilote montre un personnage fixe et un second en mouvement. |

La géométrie des arcs est recalculée à 20 Hz. Les positions des extrémités suivent la simulation à chaque pas. Le trait et les micro-arcs partagent un atlas 512² à couverture en alpha, dérivé des masques locaux de Shura. L’énergie et la brume réutilisent le shader de sprites déjà présent et son rendu local. Les emplacements, les historiques et les tampons sont préalloués. Les niveaux de détail réduisent ou coupent les couches selon la distance et le frustum. La brume suit les limites de la zone avec des nappes de sprites dans le monde.

## Vérification

- Dans le pilote, les huit usages produisent une géométrie au moment prévu. Le vol passe à l’explosion à la fin de sa course et le contact produit une salve de 25 étincelles. Les quatre couches de la zone sont isolables. La brume seule produit neuf nappes, sans arcs ni étincelles.
- Au déclenchement direct, le lien a gardé son extrémité mobile à l’ancrage attendu à chacun des paliers testés. Les particules sont réduites à mi-distance et coupées au loin et hors champ. Le lien et ses particules sont entièrement retirés après l’arrêt et leur extinction.
- Les captures de la zone pendant et entre deux salves, du lien, de l’aura, du dash et de la traînée ont permis de vérifier la palette, le contour et le mouvement. L’analyse confirme que le pilote respecte la direction convenue pour cette passe de réglage visuel.
- Le contrôle des références Shura passe à 30/30 pour la Foudre et 121/121 sur le catalogue après redémarrage de l’éditeur.

Le profilage de production en foule, le cache PSO froid et le resserrage des quantités de particules restent à mesurer conformément au [guide de conversion](GUIDE_CONVERSION_SHURA_VERS_SPELLVFX.md).
