# SHURA — Document de cadrage

**Version :** 0.3  
**Statut :** Préproduction  
**Moteur :** S&box — Facepunch Studios  
**Langage principal :** C#  
**Nom de code :** Shura  
**Genre principal :** PvP multijoueur en 3D

---

## 1. Présentation du projet

Shura est un projet de jeu multijoueur PvP en 3D développé avec le moteur S&box.

Le projet s'inspire des expériences de combat ninja et de lanceurs de sorts présentes notamment sur Garry's Mod, dans lesquelles les joueurs incarnent des combattants capables d'utiliser différentes techniques surnaturelles.

L'objectif est de retrouver certaines sensations de ces expériences tout en développant un gameplay, une identité visuelle et, éventuellement, un univers propres au jeu.

Shura ne doit reprendre aucun personnage, nom, symbole, asset protégé ou élément d'univers spécifique à Naruto.

Le nom Shura constitue pour le moment un nom de code. Il pourra éventuellement devenir le nom définitif du jeu.

## 2. Contexte du développement

Le développeur dispose déjà d'une expérience en programmation et en développement de jeux vidéo, notamment avec Godot.

Il a précédemment utilisé S&box, mais n'a pas travaillé avec ce moteur depuis environ deux ans.

Il est donc nécessaire de tenir compte des évolutions du moteur, de son architecture, de ses API et de ses outils.

Le développeur souhaite profiter de Shura pour reprendre en main S&box, approfondir ses connaissances du développement multijoueur et expérimenter davantage dans le domaine du rendu graphique en temps réel.

Codex intervient comme assistant technique, partenaire de développement et outil d'accompagnement dans cette démarche.

## 3. Initialisation du projet

Le projet sera créé manuellement par le développeur depuis l'éditeur officiel de S&box.

Configuration initiale recommandée :

- Nom du projet : Shura.
- Type de projet : Game.
- Starting Point : Game – Empty.
- Nom du dossier : Shura.
- Namespace C# suggéré : Shura.
- Nom du dépôt Git suggéré : shura.

Codex interviendra directement sur le projet ainsi créé.

Il ne doit pas générer un nouveau projet S&box, recréer artificiellement sa structure ou remplacer les fichiers de configuration produits par l'éditeur sans raison justifiée.

Lors de sa première intervention, Codex devra examiner la structure existante du projet, identifier les fichiers de configuration, les ressources, les scènes éventuelles et les conventions utilisées.

Le choix d'un projet vide ne signifie pas que tous les systèmes devront être développés manuellement. Les composants natifs et les ressources officielles de S&box pourront être exploités lorsqu'ils présentent un intérêt.

La configuration réellement générée par l'éditeur prévaut sur les suggestions de structure présentées dans ce document.

## 4. Objectifs du projet

Shura poursuit plusieurs objectifs complémentaires :

- Reprendre en main le moteur S&box.
- Acquérir davantage d'expérience dans le développement multijoueur.
- Concevoir un système de combat PvP intéressant et approfondi.
- Développer des compétences en rendu graphique temps réel.
- Expérimenter la création de shaders et d'effets visuels.
- Exploiter les avantages de la 3D concernant l'intégration d'assets externes.
- Aboutir progressivement à un jeu jouable susceptible d'intéresser une communauté de joueurs.

Le projet possède donc à la fois une dimension de production et une dimension d'apprentissage.

La qualité de l'expérience finale est importante, mais la compréhension des technologies et des systèmes employés constitue également un objectif.

## 5. Vision du jeu

Le cœur du jeu repose sur des affrontements entre joueurs incarnant des combattants capables d'utiliser des techniques surnaturelles.

Les orientations générales envisagées sont :

- Des affrontements dynamiques.
- Des techniques aux fonctions et propriétés variées.
- Une mobilité intéressante.
- Une profondeur mécanique favorisant la maîtrise individuelle.
- Des possibilités de contre-jeu.
- Des combats spectaculaires et lisibles.
- Une identité graphique distinctive.

Ces orientations ne constituent pas encore des spécifications définitives.

Les mécaniques exactes devront être conçues, expérimentées et validées progressivement avec le développeur.

Il ne faut pas chercher à reproduire directement le système de combat d'un jeu existant.

## 6. Périmètre du projet

### 6.1. Priorité : PvP

Le PvP constitue le cœur et la priorité du projet.

Shura doit pouvoir fonctionner et présenter un intérêt indépendamment de toute dimension RP.

La priorité est de construire des fondations de gameplay solides et de démontrer l'intérêt des affrontements entre joueurs.

### 6.2. Évolution potentielle vers le RP

Si le gameplay PvP s'avère convaincant et que le projet rencontre un certain succès, une évolution vers une expérience RP pourra être envisagée.

Cette évolution pourrait éventuellement introduire :

- Des factions ou organisations.
- Des espaces sociaux.
- Une progression persistante.
- Des spécialisations.
- Un univers original plus développé.
- Des interactions économiques et sociales.
- Des systèmes de réputation.

Ces fonctionnalités sont hors du périmètre initial.

L'architecture ne doit pas empêcher une telle évolution, mais elle ne doit pas non plus être complexifiée inutilement pour anticiper des besoins hypothétiques.

Aucun système RP ne doit être développé sans décision explicite du développeur.

## 7. Direction artistique

### 7.1. Philosophie générale

La direction artistique constitue un axe important de Shura.

L'objectif est de consacrer une véritable attention à l'apparence du jeu, sans pour autant transformer le projet en un chantier de production massive de modèles 3D et de textures.

Le développeur souhaite principalement travailler sur le rendu, les effets visuels et l'ambiance générale.

La 3D est notamment privilégiée pour sa capacité à intégrer plus facilement des assets provenant de différentes sources et à les harmoniser à travers les matériaux, l'éclairage et les shaders.

L'identité graphique du jeu devra autant que possible reposer sur la manière dont les assets sont présentés et intégrés, plutôt que sur la création systématique de ressources originales.

### 7.2. Axes de recherche graphique

Les domaines suivants présentent un intérêt particulier :

- Shaders personnalisés.
- Shading stylisé.
- Matériaux.
- Éclairage.
- Ombres.
- Colorimétrie.
- Post-processing.
- Effets de particules.
- Effets de distorsion.
- Effets visuels des techniques.
- Traînées et impacts.
- Brume et effets atmosphériques.
- Ambiance générale des environnements.

Le projet doit également permettre d'expérimenter différentes techniques de rendu et de comprendre leur fonctionnement.

Aucun style graphique précis n'est encore imposé.

Le cel shading, le rendu stylisé, le semi-réalisme et les différentes approches inspirées de l'animation japonaise constituent des pistes possibles, mais non validées.

### 7.3. Utilisation des assets externes

L'utilisation de modèles, textures, animations et autres ressources existantes est encouragée lorsque cela permet de réduire la charge de production.

Une attention particulière devra être accordée à :

- La compatibilité technique.
- La cohérence graphique.
- La compatibilité des animations et des squelettes.
- Les performances.
- Les licences d'utilisation.

Les assets temporaires pourront être remplacés progressivement.

Il n'est pas nécessaire d'attendre la définition complète de la direction artistique pour commencer à développer le gameplay.

### 7.4. Lisibilité du combat

Le rendu spectaculaire ne doit pas compromettre la compréhension des affrontements.

Le joueur doit pouvoir identifier l'origine d'une attaque, son déclenchement, sa portée, ses effets et les éventuelles possibilités de réaction.

Les effets graphiques doivent renforcer la communication des informations de gameplay.

Il faudra également prendre en compte les performances graphiques lorsque plusieurs joueurs utilisent simultanément leurs techniques.

### 7.5. Expérimentation graphique

La recherche graphique doit être considérée comme un chantier à part entière et non comme une simple étape de finition.

Des scènes de test indépendantes pourront être utilisées pour expérimenter les shaders, les matériaux, les effets visuels et les ambiances.

Ces expérimentations pourront être menées parallèlement au développement du gameplay, sans nécessairement être intégrées immédiatement au jeu principal.

## 8. Orientations techniques

### 8.1. Environnement

- Moteur : S&box.
- Langage principal : C#.
- Environnement : 3D.
- Architecture : conventions actuelles de S&box.
- Multijoueur : fonctionnalités réseau natives du moteur lorsqu'elles sont adaptées.
- Rendu : systèmes et outils graphiques proposés par S&box.

Il est important de distinguer les anciennes API du moteur de celles actuellement disponibles.

Les implémentations devront être fondées sur la documentation actuelle et sur les fonctionnalités réellement accessibles dans la version installée.

### 8.2. Ressources techniques de référence

Les sources officielles devront être privilégiées :

- Site officiel : https://sbox.game/
- Documentation : https://sbox.game/dev/doc/
- Référence des API : https://sbox.game/api/
- Ressources d'apprentissage : https://sbox.game/learn/
- Code source public : https://github.com/Facepunch/sbox-public
- Ressources destinées aux assistants IA, si disponibles : https://sbox.game/llms.txt

Codex devra vérifier la disponibilité et l'actualité de ces ressources.

Lorsque la documentation est insuffisante, Codex devra examiner les exemples officiels, les API disponibles et, si nécessaire, le code source public du moteur.

Il ne doit pas inventer des classes, méthodes, propriétés ou fonctionnalités en se fondant uniquement sur ses connaissances générales.

### 8.3. Architecture du projet

Le projet devra privilégier une architecture :

- Modulaire.
- Compréhensible.
- Maintenable.
- Extensible.
- Adaptée au développement itératif.
- Compatible avec les conventions du moteur.

Il convient d'éviter les abstractions prématurées, les frameworks internes inutilement complexes et les systèmes génériques dont aucun besoin concret n'a encore été identifié.

Les fonctionnalités natives du moteur doivent être privilégiées lorsqu'elles répondent correctement aux besoins.

Les responsabilités liées au gameplay, à la présentation visuelle, aux entrées utilisateur et au réseau devront être séparées lorsque cela présente un intérêt réel.

Il n'est pas nécessaire de définir immédiatement une architecture complète pour l'ensemble du jeu.

### 8.4. Multijoueur

Le multijoueur doit être pris en compte dès le début du développement.

Il ne doit pas être ajouté tardivement à un système initialement conçu exclusivement pour le solo.

Une attention particulière devra être portée à :

- L'autorité réseau.
- La validation des actions.
- La synchronisation des états.
- La réactivité des commandes.
- La latence.
- La détection des impacts.
- La prédiction côté client.
- La compensation de latence.
- La prévention des manipulations côté client.
- La gestion des connexions et déconnexions.

Les décisions critiques pour le PvP, notamment les dégâts, les ressources, les temps de recharge, la validation des techniques et les conditions de victoire, devront autant que possible relever d'une autorité de confiance.

Les données transmises par les clients ne doivent pas être considérées comme fiables par défaut.

Les effets purement visuels ne nécessitent pas nécessairement le même traitement réseau que les événements de gameplay.

L'architecture réseau définitive reste à déterminer en fonction des possibilités de S&box et des besoins du jeu.

Les fonctionnalités de gameplay devront être régulièrement testées en conditions multijoueurs, et pas uniquement depuis l'instance locale du développeur.

## 9. Système de combat

Le système de combat représente le principal chantier de gameplay.

Il devra être développé progressivement, en commençant par des interactions simples avant d'introduire davantage de complexité.

Les domaines à étudier comprennent :

- Le déplacement.
- La gestion de la caméra.
- Le ciblage.
- Les attaques de base.
- Les techniques surnaturelles.
- Les projectiles.
- Les attaques de zone.
- Les mécaniques défensives.
- Les interruptions.
- Les effets de contrôle.
- Les ressources de combat.
- Les temps de recharge.
- Les interactions entre techniques.
- Les animations et leurs interactions avec le gameplay.

La présence et le fonctionnement exact de ces mécaniques restent à déterminer.

Cette liste constitue un ensemble de pistes de réflexion et non une liste de fonctionnalités obligatoires.

### 9.1. Système de techniques

À terme, il serait intéressant de disposer d'un système permettant de créer, modifier et expérimenter différentes techniques sans devoir réécrire une grande partie du code.

Les besoins d'un tel système devront être identifiés à partir des premières techniques réellement implémentées.

Il faudra notamment réfléchir à la séparation entre :

- Les conditions d'utilisation.
- Le déclenchement.
- Le ciblage.
- Les coûts éventuels.
- Les temps de recharge.
- La résolution des effets de gameplay.
- Les animations.
- Les effets visuels et sonores.
- La réplication réseau.

Une approche orientée données pourra être envisagée, notamment si les ressources personnalisées de S&box permettent de répondre efficacement à ces besoins.

Cette approche ne constitue toutefois pas une décision définitive.

### 9.2. Déplacement et caméra

Le déplacement et la caméra devront faire l'objet d'une réflexion spécifique.

Il pourra être intéressant d'expérimenter le Player Controller natif de S&box avant de décider s'il convient de le conserver, de l'étendre ou de développer une solution personnalisée.

Il ne faut pas supposer dès maintenant que le jeu nécessitera un contrôleur entièrement personnalisé.

De même, aucune perspective de caméra n'a encore été définitivement sélectionnée.

## 10. Progression du développement

La progression suivante constitue une proposition de travail. Elle pourra évoluer selon les décisions et les expérimentations.

### Phase 0 — Analyse du projet et préparation

- Examiner le projet créé depuis l'éditeur.
- Identifier les conventions actuelles de S&box.
- Comprendre les outils et API disponibles.
- Identifier les fonctionnalités natives pertinentes.
- Préparer les bases de la documentation du projet.
- Déterminer les premières étapes avec le développeur.

### Phase 1 — Reprise en main du moteur

- Créer un environnement de test simple.
- Expérimenter les composants natifs.
- Tester le contrôle d'un personnage.
- Expérimenter différentes configurations de caméra.
- Tester une connexion entre plusieurs joueurs.
- Comprendre le fonctionnement du réseau.

### Phase 2 — Fondations du combat

- Définir les premières mécaniques de combat.
- Développer les états nécessaires aux personnages.
- Expérimenter les premières interactions offensives et défensives.
- Implémenter un nombre limité de techniques.
- Vérifier le fonctionnement multijoueur.
- Évaluer les sensations de jeu.

### Phase 3 — Prototype PvP

- Construire un environnement de combat.
- Introduire un ensemble limité de techniques.
- Mettre en place une boucle de jeu complète.
- Tester régulièrement les affrontements.
- Identifier les problèmes de gameplay, de réseau et de performances.

### Chantier transversal — Recherche graphique

Ce chantier pourra être mené en parallèle des autres phases, dès le début du projet.

- Expérimenter différents styles de rendu.
- Comprendre le fonctionnement des shaders de S&box.
- Créer des shaders personnalisés.
- Expérimenter les matériaux et l'éclairage.
- Travailler les effets visuels des techniques.
- Développer une ambiance graphique cohérente.
- Évaluer les performances et la lisibilité.

### Phase 4 — Consolidation

- Améliorer les mécaniques ayant démontré leur intérêt.
- Corriger les problèmes techniques.
- Enrichir progressivement le contenu.
- Organiser des tests avec davantage de joueurs.
- Évaluer les perspectives d'évolution du projet.

## 11. État des décisions

### Décisions validées

- Le projet porte le nom de Shura.
- Le moteur utilisé est S&box.
- Le jeu est développé en 3D.
- Le PvP constitue la priorité initiale.
- Une évolution vers le RP est envisageable en cas de succès.
- Le jeu s'inspire des expériences de combat ninja et de techniques surnaturelles.
- Le jeu doit posséder une identité indépendante de Naruto.
- La recherche graphique constitue un objectif important.
- La production manuelle de modèles et textures n'est pas une priorité.
- Le développeur initialise lui-même le projet depuis l'éditeur S&box.

### Décisions restant à prendre

- Nom commercial définitif.
- Univers et terminologie.
- Style graphique précis.
- Perspective et comportement de la caméra.
- Système de déplacement.
- Système de ciblage.
- Nombre de joueurs par partie.
- Modes de jeu.
- Organisation des techniques.
- Présence éventuelle de classes ou de spécialisations.
- Ressources de combat.
- Mécaniques défensives.
- Système de progression.
- Architecture réseau définitive.
- Conditions de victoire.

Codex ne doit pas interpréter l'absence de décision comme une autorisation de définir librement ces éléments.

Les décisions importantes de gameplay devront être discutées avec le développeur.

## 12. Consignes destinées à Codex

Codex intervient comme assistant technique et partenaire de développement.

### 12.1. Principes généraux

1. Considérer ce document comme un cadrage général et non comme un cahier des charges définitif.
2. Travailler à partir du projet S&box existant.
3. Examiner le code et les ressources existantes avant d'introduire de nouveaux systèmes.
4. Consulter la documentation actuelle de S&box.
5. Vérifier l'existence et la compatibilité des API utilisées.
6. Privilégier les fonctionnalités natives lorsqu'elles répondent correctement aux besoins.
7. Éviter la sur-ingénierie et les abstractions prématurées.
8. Distinguer les décisions validées des propositions.
9. Ne pas prendre de décisions importantes de game design sans validation.
10. Signaler les limites techniques, les compromis et les incertitudes.
11. Prendre en compte les implications réseau des fonctionnalités de gameplay.
12. Favoriser les implémentations pouvant être testées rapidement.
13. Expliquer les décisions techniques importantes.
14. Ne pas introduire de systèmes RP ou de persistance sans demande explicite.
15. Maintenir la documentation en cohérence avec les décisions réellement prises.
16. Éviter de modifier des systèmes sans rapport avec la tâche en cours.
17. Ne pas sacrifier la compréhension du code au profit d'une automatisation excessive.

### 12.2. Collaboration avec l'éditeur

Le développeur dispose de l'éditeur S&box et pourra réaliser manuellement certaines opérations lorsque cela est préférable.

Codex devra déterminer quelles opérations peuvent être réalisées de manière fiable en modifiant directement les fichiers et lesquelles nécessitent une intervention dans l'éditeur.

Lorsqu'une intervention manuelle est nécessaire, Codex devra fournir des instructions précises :

- Scène ou ressource à ouvrir.
- GameObject à créer ou modifier.
- Composant à ajouter.
- Propriétés à configurer.
- Références à attribuer.
- Procédure de vérification.

Codex ne doit pas prétendre avoir testé une fonctionnalité dans l'éditeur lorsqu'il n'a pas pu le faire.

Les limitations de son accès à l'environnement de développement devront être clairement signalées.

### 12.3. Dimension pédagogique

Le développeur souhaite comprendre les systèmes mis en place, particulièrement ceux concernant S&box, le multijoueur et le rendu graphique.

Codex ne doit donc pas uniquement produire du code fonctionnel.

Lorsque cela est pertinent, il devra également expliquer :

- Le fonctionnement des systèmes natifs utilisés.
- Les raisons des choix d'architecture.
- Les alternatives possibles.
- Les avantages et inconvénients des différentes approches.
- Les implications en matière de performances et de réseau.
- Les possibilités de modification et d'expérimentation.

Les explications devront rester proportionnées à la complexité de la tâche.

### 12.4. Documentation et suivi

À mesure que le projet évolue, il pourra être pertinent de distinguer les documents suivants :

- `PROJECT_BRIEF.md` : vision générale et cadrage du projet.
- `AGENTS.md` : consignes permanentes destinées aux assistants de développement.
- `GAME_DESIGN.md` : mécaniques de gameplay validées.
- `ARCHITECTURE.md` : architecture technique réellement retenue.
- `ROADMAP.md` : progression et objectifs de développement.

Ces documents devront être introduits progressivement selon les besoins, sans créer artificiellement une documentation excessive dès le départ.

## 13. Critères de réussite initiaux

Le premier prototype devra permettre d'évaluer les questions suivantes :

- Les affrontements sont-ils intéressants à jouer ?
- Le déplacement et les actions sont-ils satisfaisants ?
- Les techniques offrent-elles des possibilités de réaction et de maîtrise ?
- Le multijoueur est-il suffisamment stable et réactif ?
- Les systèmes permettent-ils d'expérimenter facilement ?
- Le rendu graphique peut-il posséder une identité distinctive sans nécessiter une production importante d'assets originaux ?
- Le projet permet-il au développeur d'approfondir sa compréhension de S&box et du rendu temps réel ?

La réussite initiale ne sera pas mesurée par la quantité de contenu, mais par la qualité des fondations et le potentiel d'évolution du projet.

## 14. Première intervention attendue de Codex

Après avoir pris connaissance de ce document, Codex devra :

1. Examiner le projet S&box existant.
2. Identifier son état initial et sa structure.
3. Prendre connaissance des conventions et fonctionnalités actuelles du moteur.
4. Présenter les principales possibilités techniques pertinentes pour Shura.
5. Identifier les éventuelles contraintes du moteur.
6. Proposer une première étape de développement concrète.
7. Identifier les décisions qui doivent être discutées avec le développeur.

Cette première intervention doit principalement permettre d'établir une compréhension commune du projet et de préparer le développement.

Codex ne doit pas commencer à implémenter l'ensemble du jeu, inventer ses mécaniques ou construire une architecture complète à partir de ce seul document.

Le développement sera réalisé progressivement, en collaboration avec le développeur.

---

**Shura — Document de cadrage, version 0.3.**