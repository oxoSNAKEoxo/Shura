# Plan de conversion des VFX Foudre

Objectif. Obtenir les mêmes huit usages que le [lot Feu](INVENTAIRE_VFX_FEU.md), avec une identité électrique et un pilote dédié qui expose chaque couche. L’implémentation démarre après validation de la direction artistique. Les quantités de particules restent provisoires au stade du réglage visuel.

## Point de départ

- **Déjà dans Spell VFX.** Un matériau Foudre cutout, avec une animation quantifiée à 18 pas/s et un cœur bleu-blanc, et un projectile générique à 1 600 unités/s. Le pilote dispose des contrats pour le vol et l’explosion, le contact, la zone, les effets attachés, les traînées et les liens. Les sept fichiers de définition du pilote sont actuellement des presets Feu. [Matériau Foudre](../Assets/spell_vfx/materials/m_spell_lightning.vmat) · [Presets génériques](../Code/SpellVfx/SpellProjectilePresets.cs)
- **Sources à lire pour chaque couche.** Prefab assemblé, surcharges, émetteur maître, courbes C# et export Niagara. Par exemple, la salve lourde Shura a 8 sprites électriques, 1 flash et 61 étincelles. La salve de contact en a 6, 1 et 25 sur le cycle source. Ces valeurs servent de point de comparaison aux versions autonomes. [Inventaire Unreal et Shura](../SourceAssets/Unreal/vfx/README.md#foudre) · [Courbes](../Code/Vfx/Lightning/LightningCurves.cs)
- **Direction proposée.** Arcs fins et brisés, cœur blanc, frange bleu froid peu saturée, ramifications courtes. L’éclair principal a une forme stable entre deux renouvellements autour de 18–24 changements par seconde. Les points d’attache restent suivis à chaque pas de simulation. [Bible visuelle](bible_visuelle_elements.md)

## Les huit primitives

| Primitive | Source ou inspiration | Composition proposée | Particules et espace |
| --- | --- | --- | --- |
| **Projectile** | Foudre générique du socle, traits de la poussée et du filament Shura. [Poussée Shura](../Assets/vfx/lightning/spells/lightning-thrust.prefab) · [Éclair Shura](../Assets/vfx/lightning/spells/lightning-bolt.prefab) | Trait allongé avec une pointe nette et un sillage brièvement chargé. Le pilote permet de suivre le déplacement en ralenti avant l’explosion. | Micro-arcs courts proches de la pointe. Quelques étincelles libérées en espace monde, espacées par distance parcourue. |
| **Explosion** | [Impact lourd Shura](../Assets/vfx/lightning/lightning-impact.prefab) | Noyau blanc compact, branches radiales qui atteignent rapidement leur rayon, puis extinction. Un cercle au sol peut aider à lire la portée si la vue de côté le justifie. | Flash au point d’impact, arcs radiaux très courts, étincelles éjectées en espace monde et freinées. Une trace de brûlure est réservée à l’option lourde de près. |
| **Impact de contact** | [Hit Shura](../Assets/vfx/lightning/lightning-hit.prefab) · [Variante de contact](../Assets/vfx/lightning/presets/impact-contact.prefab) | Flash bref à l’endroit du contact. Petit éventail d’arcs orienté par la normale. Déclenchement unique du preset autonome. | Flash unique, une à trois branches au départ de la normale, peu d’étincelles rapides. Cible initiale d’environ 0,15 s pour les étincelles, à comparer avec les courbes Shura qui persistent davantage. |
| **Zone** | Réseau du mur Shura, adapté à un disque de sol. [Mur de Foudre](../Assets/vfx/lightning/spells/lightning-wall.prefab) | Quelques points fixes matérialisent la surface. Des décharges successives bondissent entre les points et se répondent par groupes. | Micro-arcs ancrés au sol, étincelles brèves à la naissance d’un arc et aux jonctions. L’émission est pilotée au temps et se coupe à la fin de la zone. |
| **Aura** | Sprites et vortex de l’aura, ancrages d’arme de l’épée. [Aura Shura](../Assets/vfx/lightning/lightning-aura.prefab) · [Épée Shura](../Assets/vfx/lightning/lightning-sword.prefab) | Courts arcs accrochés à la silhouette ou à la lame. Des segments s’allument puis glissent vers un autre ancrage. La forme reste lisible sur une cible qui pivote. | Micro-arcs attachés, étincelles qui quittent le bord au mouvement et se dissipent. Démonstration sur personnage et arme. |
| **Dash** | Gestuelle brève de la poussée Shura et continuité entre aura et dash du Feu. | La charge s’étire vers l’arrière. Une ligne brisée relie le trajet rémanent au bord de l’aura, puis se défait du départ vers l’arrivée. | Étincelles éjectées sur les bords aux naissances par distance. Arcs courts le long du passage. Reprise des réglages de l’aura à l’arrivée si elle était déjà active. |
| **Traînée d’arme** | [Traînée Shura](../Assets/vfx/lightning/lightning-slash-trail.prefab) · [Ruban Shura](../Code/Vfx/Lightning/LightningRibbonEmitter.cs) | Ruban mince et dentelé balayé par la base et la pointe de la lame. Le masque et les ruptures indiquent la vitesse du geste. L’extinction se propage après l’arrêt. | Micro-arcs et étincelles concentrés sur le bord balayé, naissances par distance. Les particules restent dans le monde lorsque la lame repart. |
| **Lien** | Le filament et les ramifications du lancer Shura, adaptés au contrat du Lien de Feu. | Un arc principal relie les deux ancrages. De courtes branches changent de forme, et des impulsions parcourent le lien dans le sens source vers cible. | Arcs attachés aux extrémités, quelques étincelles aux bifurcations et à la réception. Démonstration avec un personnage fixe et un personnage mobile, puis une rupture. |

## Bibliothèque visuelle commune

| Famille | Usage prévu |
| --- | --- |
| **Filaments et branches** | Géométrie mince ou cutout pour porter la silhouette du projectile, des arcs au sol, de l’aura, du dash et du lien. Réutiliser les principes d’ancrage, de suivi et d’arrêt du Feu. Les pointes et les ramifications se renouvellent sans faire vibrer les ancrages. |
| **Micro-arcs** | Convertir l’[atlas électrique de Shura](../Assets/vfx/lightning/textures/electric-atlas.png) en masque autonome en niveaux de gris. Usage pour les décharges secondaires de l’explosion, la zone, l’aura et la traînée. Garder la couleur dans les matériaux. |
| **Étincelles sèches** | Traits courts alignés sur la vitesse, nés par salve, par temps ou par distance selon la primitive. Réutiliser le principe du pool et du tampon d’étincelles du Feu. Prévoir une variante matériau Foudre qui puisse coexister avec le Feu sans modifier sa palette. |
| **Flash** | Signal court au contact, à la naissance d’une explosion ou à la coupure du lien si cela facilite la lecture. Le cœur peut atteindre un niveau HDR élevé sur une surface étroite. |

## Ordre de réalisation et validation

1. **Caler le langage électrique.** Construire le filament, le micro-arc et l’étincelle sur le minimum de chemins de rendu. Monter le contact et l’explosion en premier pour caler le contraste et différencier une salve courte d’une décharge lourde. Terminer le projectile et tester aussi le passage vol → explosion.
2. **Tester les attaches.** Reprendre les ancrages de l’aura sur le corps et la lame. Monter la traînée sur plusieurs gestes, puis le dash avec un trajet continu. Vérifier le départ des particules, la fin de leur émission et le rendu de face, de côté et dans l’axe.
3. **Composer la zone et le lien.** Poser les appuis de la zone et vérifier la portée, le repos et l’extinction. Tester le lien à longueur variable, à l’arrêt, quand les deux cibles bougent et à la rupture. Vérifier le recouvrement quand deux cibles se rapprochent. Garder la chronologie, les couches isolables et l’aperçu à deux personnages.
4. **Vérifier la famille entière.** Rejouer chaque preset isolé et composé, puis déclencher directement hors de la revue. Contrôler le hors-champ, les paliers 0–15 m et 15–30 m, la silhouette ou le flash distant, et les transitions de couches. Lancer `vfx_quick_check` sur les références Foudre puis sur le catalogue. Consigner séparément les résultats des presets Spell VFX. [Procédure de portage](../SourceAssets/Unreal/vfx/PORTAGE_NIAGARA.md)

Les limites du [guide](GUIDE_CONVERSION_SHURA_VERS_SPELLVFX.md) s’appliquent aux trois lots. Ressources et code VFX autonomes côté client, pools fixes, aucune allocation dans la boucle chaude, fondus caméra et taille apparente, masques gris et budget d’atlas. Le ruban Shura sert de référence aux formes et aux courbes. Sa réfraction de scène est remplacée par une érosion et une animation du masque. Les shaders fixes et matériaux existants servent de socle. Toute exception est justifiée et mesurée. Le profilage en foule à 1080p natif et la remise en place des plafonds de particules constituent une étape distincte après la validation de la direction visuelle.

## Décisions artistiques à valider

| Élément | Question | Point de départ proposé |
| --- | --- | --- |
| **Foudre** | Quelle palette, blanc aux bords bleu froid ou blanc crème aux bords plus chauds, proches des exports Shura ? | Blanc et bleu froid peu saturé, avec juste assez de chaleur pour le flash lourd. |
| **Foudre** | La zone doit-elle se lire par des arcs au sol qui reviennent en salves, ou par quelques foudroiements verticaux venant du ciel ? | Arcs au sol par salves, pour lire le périmètre et distinguer la zone du foudroiement lourd. |
| **Foudre** | Le lien doit-il rester visible entre les impulsions, ou s’éteindre presque complètement puis se reformer ? | Un fil fin permanent traversé par des décharges plus fortes, pour que la liaison reste lisible quand les personnages bougent. |
| **Eau** | Quelle masse d’eau, bleu-ardoise dense avec écume blanche mate, ou eau visuellement plus claire et plus légère ? | Bleu-ardoise dense, reflets spéculaires et écume pâle, conformément à la bible. Les deux directions sont faisables sans réfraction. |
| **Eau** | Pour l’aura et le lien, préférer une nappe et un filet continus avec des gouttes, ou un contour brisé en gouttelettes et embruns ? | Aura en film mince et lien en filet continu. Les gouttes se détachent et retombent sous la gravité. |
| **Eau** | La zone doit-elle évoquer une flaque agitée avec des ondes ou une zone de jets et de gerbes ? | Flaque à ondes et remous, avec éclaboussures brèves au bord. |

## Repères pour le lot Eau

Les références locales d’Eau couvrent déjà l’impact lourd et le contact, l’aura, le ruban de lame et le jet. Le mur et la prison renseignent la lecture d’une masse et d’une surface au sol. Les maîtres Drop, Splash, Ribbon et Floor permettront de distinguer gouttes lourdes, éventail d’éclaboussures, filet continu et empreinte au sol. Le dash et le lien pourront reprendre les contrats du Feu, avec leur propre comportement liquide. Les deux contrôles `Floor` déjà en échec dans le catalogue Shura devront être repris comme point de comparaison au début du lot. [Eau dans Shura](../SourceAssets/Unreal/vfx/README.md#eau-tropicale) · [Émetteurs Eau](../Assets/vfx/water/emitters/masters) · [Techniques Eau](../Assets/vfx/water/spells)
