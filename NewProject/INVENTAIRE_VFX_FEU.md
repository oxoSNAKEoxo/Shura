# Inventaire des VFX Feu

Ce document décrit le lot Feu au point de sauvegarde `29b3180`. Il couvre huit usages visuels répartis sur sept presets. Le projectile et l’explosion sont deux phases de Fireball. L’impact de contact dispose de son propre preset.

- [Scène pilote Feu](../Assets/spell_vfx/scenes/spell-vfx-fire-pilot.scene) pour rejouer les effets et isoler leurs couches.
- [Guide de conversion](GUIDE_CONVERSION_SHURA_VERS_SPELLVFX.md) pour les contraintes communes.
- [Registre du rendu](../docs/RENDU_BOREALIS.md) pour l’historique, les mesures et les décisions techniques.

## 1. Projectile

| | Décision |
| --- | --- |
| **Repris de Shura** | La forme de la boule de feu Cascade, avec un noyau allongé et une enveloppe de traînée, ainsi que l’association des flammes `DustFire` et de la fumée. [Fireball de Shura](../Assets/vfx/fire/spells/fireball.prefab) · [Émetteur Cascade](../Code/Vfx/Fire/CascadeFireballEmitter.cs) |
| **Transformé** | Les silhouettes des volumes Shura ont été reconstruites en géométrie autonome. La tête passe de 180 à 56 triangles et la traînée de 156 à 40 au LOD distant. Les volumes utilisent le matériau cutout du projet et les particules des atlas importés et retraités dans Spell VFX. |
| **Inventé** | Le placement avancé et la préémission des premiers sprites font partir les flammes avec le projectile. La fumée de vol est réservée à la vue proche. |
| **Pourquoi** | Garder une tête et une direction de vol lisibles à 850 unités/s dans le pilote, avec des ressources extractibles et un détail réduit au loin. [Preset Fireball](../Assets/spell_vfx/spells/fireball.svfx) · [Géométrie](../Code/SpellVfx/SpellVfxMeshLibrary.cs) |

## 2. Explosion

| | Décision |
| --- | --- |
| **Repris de Shura** | L’impact lourd de Fireball, avec les étincelles, les flammes `DustFire`, le cœur incandescent et la fumée. [Impact Fireball de Shura](../Assets/vfx/fire/ky-hit-fire-shura.prefab) |
| **Transformé** | Le cœur devient une nuée de petites braises. Les flammes rapides dessinent le premier front, les plus larges persistent derrière. La fumée part à +0,07 s, se dilate sous l’impulsion radiale, puis ralentit et monte. Sa durée de vie est bornée à 2,45 s. |
| **Inventé** | Une composition resserrée autour de l’impulsion, avec des phases de disparition distinctes pour le cœur, le front et la fumée. Un réglage dédié fait sortir la fumée du volume initial avant sa montée. |
| **Pourquoi** | Faire lire un souffle bref et volumétrique, puis la dissipation. Dans le pilote, la phase est rejouable seule ou à la fin du vol. [Preset commun au vol et à l’explosion](../Assets/spell_vfx/spells/fireball.svfx) |

## 3. Impact de contact

| | Décision |
| --- | --- |
| **Repris de Shura** | Le Fire Hit de garde à 55 % d’échelle. Le preset conserve 9 flammes compactes, 1 flash fin de 0,16 s et 25 étincelles rapidement freinées. [Fire Hit de Shura](../Assets/vfx/fire/fire-hit.prefab) · [Courbes de l’impact Shura](../Code/Vfx/Fire/FireImpactEffect.cs) |
| **Transformé** | Les trois couches sont simulées dans les pools Core, Flames et Sparks. Les courbes de taille et d’opacité sont échantillonnées dans le runtime, avec un âge propre à l’effet et un allègement selon la distance. |
| **Inventé** | Une entrée de déclenchement autonome et une boucle dédiée dans le studio. Chaque couche peut être isolée. |
| **Pourquoi** | Marquer précisément un contact ou une garde. La durée courte et l’échelle compacte le distinguent de l’explosion lourde. [Preset Fire Hit](../Assets/spell_vfx/spells/fire-hit.svfx) · [Simulation](../Code/SpellVfx/ClientVfxSystem.FireHit.cs) |

## 4. Zone au sol

| | Décision |
| --- | --- |
| **Repris de Shura** | Les flammes du mur de feu. Les 9 foyers hauts et les 4 foyers bas apportent leurs cadences, leurs plages de vie et le rythme de l’animation. [Mur de feu](../Assets/vfx/fire/spells/fire-wall.prefab) |
| **Transformé** | Les 13 foyers sont répartis sur un disque, avec des phases indépendantes. L’atlas 8 × 8 conserve un cadre commun à 30 images/s. La largeur, la hauteur, la naissance et la vitesse verticale des flammes sont passées à demi-échelle, avec les mêmes cadences et durées de vie. |
| **Inventé** | L’assemblage de sol en cendres et braises, les éclats de surface et la fumée de zone. Les volutes naissent près des pointes des foyers et s’élargissent en montant au-dessus du feu. |
| **Pourquoi** | Retrouver la continuité d’une flamme du mur tout en lisant une zone au sol et une fumée portée par la chaleur. [Preset Zone de Feu](../Assets/spell_vfx/spells/fire-zone.svfx) |

## 5. Aura de personnage ou d’arme

| | Décision |
| --- | --- |
| **Repris de Shura** | L’aspect fin et rouge des braises Ember1/2 de la traînée de lame. La turbulence de la Traînée de Feu porte ensuite la dispersion des braises détachées. [Traînée de Shura en boucle](../Assets/vfx/fire/fire-slash-trail-loop.prefab) · [Traînée convertie](../Assets/spell_vfx/spells/fire-trail.svfx) |
| **Transformé** | La palette du feu sert à un voile fin, accompagné de braises et d’étincelles. Les rubans courts s’appuient sur les articulations du personnage. Le katana reçoit un profil courbe et effilé près de sa lame. |
| **Inventé** | Une pose suivie avec une réponse de 0,15 s. Le bord du halo s’étire vers la pose retardée. Une partie des braises peut se détacher du bord arrière en mouvement et continuer en espace monde. |
| **Pourquoi** | Faire lire un état qui enveloppe et suit la cible. Le halo révèle sa forme au repos, et les particules donnent un sillage discret en mouvement. Essai sur personnage et katana. [Preset Aura de Feu](../Assets/spell_vfx/spells/fire-aura.svfx) · [Attache et suivi](../Code/SpellVfx/ClientVfxSystem.FireAura.cs) · [Contour articulé](../Code/SpellVfx/ClientVfxSystem.FireAuraBody.cs) |

## 6. Dash

| | Décision |
| --- | --- |
| **Repris de Shura** | La parenté visuelle vient des braises de la traînée de lame, adaptées dans Spell VFX. Le halo vient de l’aura créée dans le pilote. |
| **Transformé** | Le bord retardé de l’aura s’étire davantage pendant l’accélération. Les braises et les étincelles sont déposées par distance, éjectées vers l’arrière et sur les côtés, puis freinées et dispersées. L’impulsion dépend de la vitesse de déplacement. |
| **Inventé** | Une surface 3D continue balaie une section humanoïde stylisée le long du trajet. L’ouverture arrière montre une silhouette plus diffuse qui se dissipe par zones. Le halo peut être ajouté pour la ruée ou renforcé s’il est déjà actif. |
| **Pourquoi** | Montrer le trajet d’une avance rapide. Le pilote parcourt 220 unités en 0,24 s, avec une lecture de profil et de dos. Les ancrages suivent un déplacement fourni par l’appelant. [Preset Dash de Feu](../Assets/spell_vfx/spells/fire-dash.svfx) · [Éjection](../Code/SpellVfx/ClientVfxSystem.FireDash.cs) · [Volume du sillage](../Code/SpellVfx/ClientVfxSystem.FireDashWake.cs) |

## 7. Traînée d’arme

| | Décision |
| --- | --- |
| **Repris de Shura** | Le ruban cœur/corps de la traînée de lame, le masque des flammes, leur pivot, leurs courbes d’échelle et d’opacité, ainsi que les deux groupes de braises Ember1/2. [Traînée Shura](../Assets/vfx/fire/fire-slash-trail.prefab) · [Variante boucle](../Assets/vfx/fire/fire-slash-trail-loop.prefab) |
| **Transformé** | Les masques sont regroupés dans deux textures 512². Le shader fixe anime la distorsion du masque en UV sans lecture de l’écran. Les braises naissent près de la pointe par distance, puis les champs Curl en espace monde dispersent la ligne. |
| **Inventé** | Un ruban Hermite adaptatif entre deux ancrages locaux de base et de pointe, avec repli si les ancrages sont proches. Trois gestes de lame et des arrêts dans le pilote montrent la réaction et l’extinction. |
| **Pourquoi** | Garder l’arc du geste sur les translations et rotations rapides. Cette primitive sert de référence commune pour le détachement des particules de l’aura et du dash. [Preset Traînée de Feu](../Assets/spell_vfx/spells/fire-trail.svfx) · [Simulation](../Code/SpellVfx/ClientVfxSystem.FireTrail.cs) · [Ruban](../Code/SpellVfx/ClientVfxSystem.FireTrailRibbon.cs) |

## 8. Lien entre deux entités

| | Décision |
| --- | --- |
| **Repris de Shura** | Indirectement, le masque des flammes de lame et le comportement de dispersion des braises, déjà convertis dans la Traînée de Feu. |
| **Transformé** | Les flammes s’écoulent le long d’une courbe entre deux ancrages. Les braises sont émises tout le long et partent sur les côtés en espace monde. Le mouvement des deux extrémités est pris en compte au moment de la naissance. |
| **Inventé** | Un fil courbé et amorti, avec deux points d’attache indépendants, une émission qui fonctionne aussi à l’arrêt et un fondu de rupture de 0,24 s. Le studio présente un personnage fixe et un second en déplacement. |
| **Pourquoi** | Faire lire une connexion stable, avec une circulation du feu et des particules qui s’échappent. [Preset Lien de Feu](../Assets/spell_vfx/spells/fire-tether.svfx) · [Ancrages et simulation](../Code/SpellVfx/ClientVfxSystem.FireTether.cs) · [Rendu](../Code/SpellVfx/ClientVfxSystem.FireTetherRender.cs) |

## Ce que les autres éléments peuvent reprendre

- **Le contrat des primitives.** Séparer déplacement, événement, simulation et rendu. Un projectile peut composer une explosion lourde. Le contact bref se déclenche seul. Aura, dash, traînée et lien reçoivent leurs ancrages de l’appelant.
- **Les modes de naissance.** Le temps convient à une zone, une aura au repos ou un lien stable. La distance parcourue convient à une traînée d’arme ou un dash. Les effets attachés distinguent la partie qui suit la cible des particules qui s’en détachent en espace monde.
- **La méthode de revue.** Couches isolables, avance image par image, déclenchement direct, arrêt et extinction. Contrôler les différents paliers de distance, les vues latérales et dans l’axe et les trajectoires rapides.
- **L’état de validation.** Le dernier contrôle du catalogue Shura donne 60/60 pour le Feu et 119/121 au total avec les deux contrôles `Floor` Eau déjà signalés. Ce contrôle couvre le catalogue de référence. Les nouveaux presets ont été vérifiés dans le pilote et, pour les cas documentés, au déclenchement direct. La validation du coût en foule et le resserrage des plafonds de particules restent à faire.
