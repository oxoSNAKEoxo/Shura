# Bilan du pilote Foudre

Le [pilote Foudre](../Assets/spell_vfx/scenes/spell-vfx-lightning-pilot.scene) regroupe sept presets et huit usages. Le projectile et l’explosion partagent une définition. Les trois priorités confirmées sont le cœur blanc à bord bleu froid, les salves au sol dans une brume basse et le lien parcouru d’impulsions et de branches.

| Primitive | Résultat par rapport au plan |
| --- | --- |
| Projectile | Le filament accompagne la tête mobile. Les motifs Bolt apparaissent près de la tête, restent brefs et se dispersent vers l’arrière. |
| Explosion | Le trait se reforme brièvement jusqu’au point d’arrivée. La retombée électrique associe des ramifications courtes et jusqu’à cinq sprites du Bolt de Shura. |
| Impact | Une frappe courte converge sur le point de contact. Un éclair ponctuel et des sprites électriques plus compacts accompagnent la salve d’étincelles. |
| Zone | Des électrocutions se succèdent dans le volume. Quelques filaments descendent brièvement vers le sol et les motifs Bolt prolongent leur scintillement. Les volutes avant masquent une partie des décharges et s’éclairent près des frappes. |
| Aura | Les motifs Bolt habillent le personnage. Sur la lame, le maillage de `lightning-sword` reprend la forme électrique allongée de Shura et suit l’axe entre les deux attaches. |
| Dash | L’aura électrique accompagne le personnage. Le sillage garde son filament et laisse des motifs Bolt brefs le long du trajet. |
| Traînée | Le `lightning-slash-trail` court de Shura fournit le ruban, le profil du masquage et les couches Bolt et Spark. Les points du ruban sont échantillonnés à 50/s, vivent 0,159091 s et interpolent les deux attaches de l’arme. |
| Lien | Un filament fin suit les torses. Des impulsions distinctes avancent sur ce chemin et portent chacune une courte ramification et un motif Bolt. |

Shura utilise deux rendus complémentaires. Le trait de `LightningStrikeVfx` relie deux points précis avec un filament effilé, un halo et des branches. `LightningBoltEmitter` et `LightningAuraBoltEmitter` utilisent quatre motifs d’électrocution, choisis selon l’âge de chaque sprite. Spell VFX combine les deux selon l’usage. Les traits gardent la géométrie à 32 Hz, tandis que chaque motif parcourt les quatre images avec sa propre orientation, sa durée et son scintillement.

Le ruban de Slash reprend les masques Body, Core et Cloud de Shura. Le matériau utilise le shader fixe de la traînée Feu avec la palette bleu froid de Spell VFX. La couche Bolt conserve son débit de référence de 221/s et Spark son débit de 800/s au palier proche, pendant le mouvement. Les sprites Bolt sont resserrés et assombris pour garder le bord du ruban lisible. Une fois le geste arrêté, les points et les particules terminent chacun leur durée de vie.

Le maillage `SM_GroundAttack_01` et les masques d’orbe Cloud et Vertex Noise de Sword sont intégrés dans le module. Le shader maître Cutout conserve la forme maillée et anime sa couverture. L’échelle et le centrage sont adaptés à la longueur réelle de la lame. Pour les arrivées, Flare reprend le masque lié par le prefab d’origine et sa forme étirée, réglée à l’échelle de l’impact.

Le nuage conserve treize volutes. Le rendu compose les volutes arrière, les décharges, puis les volutes avant, avec le mélange alpha du shader de sprites. La partition est calculée selon l’angle de vue et les volutes reçoivent un éclaircissement local, à proximité de chaque décharge. Les matériaux et les tampons restent locaux à Spell VFX.

## Vérification

- Dans le pilote, les huit usages produisent une géométrie au moment prévu. Le vol passe à l’explosion et le contact produit une salve de 25 étincelles. Au cadrage par défaut de la zone, la salve testée produit 756 sommets électriques répartis entre décharges et motifs Bolt. Les volutes arrière (108 sommets) et avant (144 sommets) subsistent entre les salves. Les quatre couches sont isolables.
- Au déclenchement direct, le lien a gardé son extrémité mobile à l’ancrage attendu à chacun des paliers testés. Les particules sont réduites à mi-distance et coupées au loin et hors champ. Le lien et ses particules sont entièrement retirés après l’arrêt et leur extinction.
- Le Slash de Shura et le Slash Spell VFX ont été observés sur la même trajectoire Kwang. Le ruban, Sword et le Flare ont été isolés dans le pilote. Hors pilote, les points ont été mesurés à 0,020 s d’intervalle et la traînée termine ses Bolts après l’arrêt avant de libérer son emplacement.
- Les captures de la zone pendant et entre deux salves, du lien, de l’aura, du dash et de la traînée ont permis de vérifier la palette, le contour et le mouvement. L’analyse confirme que le pilote respecte la direction convenue pour cette passe de réglage visuel.
- Le contrôle des références Shura passe à 30/30 pour la Foudre et 121/121 sur le catalogue après redémarrage de l’éditeur.

Le profilage de production en foule, le cache PSO froid et le resserrage des quantités de particules restent à mesurer conformément au [guide de conversion](GUIDE_CONVERSION_SHURA_VERS_SPELLVFX.md).
