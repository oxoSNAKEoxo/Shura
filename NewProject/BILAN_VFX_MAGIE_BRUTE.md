# Magie brute dans Spell VFX

Le [pilote Arcane](../Assets/spell_vfx/scenes/spell-vfx-arcane-pilot.scene) regroupe sept presets. Le projectile expose aussi son explosion seule dans le mode **Explosion**, ce qui couvre huit primitives.

| Primitive | Composition et lecture |
| --- | --- |
| Aura | Le matériau nacré suit le personnage et le katana. Les reflets glissent sur les plis selon la vue et quelques éclats se libèrent en espace monde. |
| Impact | Une onde courte et une salve de 18 éclats marquent le contact. Le volume et la durée restent inférieurs à ceux de l’explosion. |
| Projectile | Un noyau nacré allongé se déplace avec un sillage court. L’émission est répartie le long du trajet entre deux pas de simulation. |
| Explosion | Les nappes s’ouvrent en volume à l’arrivée, avec une salve radiale de 32 éclats. Le preset montre aussi cette phase seule. |
| Zone | Des arcs espacés se propagent près du sol sur un rayon de 74 unités. Les éclats montent dans la zone pendant les trois secondes d’activité. |
| Dash | Un voile continu suit le trajet du personnage. Sa largeur et son opacité diminuent avec l’âge de chaque échantillon. Les éclats sont éjectés sur les côtés et vers l’arrière. |
| Traînée | Le ruban suit les deux extrémités de la lame. Les points sont interpolés et s’effacent suivant leur âge, ce qui évite de relier deux positions après une rupture de mouvement. |
| Lien | Deux nappes croisées suivent les deux porteurs. Une impulsion lumineuse défile le long du raccord et quelques éclats s’en détachent. |

Les volumes reprennent le matériau de l’aura et de l’impact. Les rubans utilisent le mode Arcane du shader de traînée existant. Celui-ci réemploie le tampon de sommets des effets élémentaires et le préchauffage de la caméra principale. Les éclats utilisent le pool élémentaire partagé. La famille ne demande pas de copie d’écran.

Les huit primitives ont été comparées dans la scène pilote. L’explosion est plus large que l’impact, le sillage du dash reste continu, et le lien suit le porteur mobile. Le plafond de débit a ramené les éclats de la traînée de 103 à 20 au même instant du geste dans le pilote. Le gain des rubans a été abaissé pour garder la lecture argentée du voile, notamment sur le dash et la traînée.

Les réglages, mesures et déclenchements audio sont détaillés dans le [bilan sonore](BILAN_VFX_MAGIE_BRUTE_AUDIO.md). Le coût GPU en foule reste à mesurer.
