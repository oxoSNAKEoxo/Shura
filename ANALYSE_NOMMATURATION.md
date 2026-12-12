# Shura — Convention de nommage et plan de migration

## Objectif

Employer l’anglais pour les noms techniques de Shura et adopter les usages de nommage de s&box. Le même concept garde le même vocabulaire dans le code et dans les ressources. Par exemple, `TechniqueId.Fireball`, `Fireball.cs` et `fireball.prefab` se retrouvent à partir de « fireball ».

Les textes affichés et la documentation peuvent rester en français. Les noms de ressources tierces et les chemins des sources Unreal restent ceux de leur provenance. Les exports déjà publiés restent des archives. Les notes personnelles pourront être rangées dans `Tracking/` lors du lot documentaire.

## Référence s&box

Prendre comme référence les modèles de projet livrés avec l’installation s&box utilisée par Shura, puis les ressources équivalentes dans `core/` et les addons Facepunch inclus. Les exemples ci-dessous ont été vérifiés dans la version installée `26.12.08a`.

| Élément | Règle | Exemple |
|---|---|---|
| Types, namespaces, méthodes, propriétés, valeurs d’enum et champs internes ou publics | Anglais, `PascalCase` | `WaterJet`, `VfxReviewCatalog` |
| Variables locales et paramètres | `camelCase` | `impactRadius` |
| Champs privés d’instance et champs statiques privés | `_camelCase` et `s_camelCase` respectivement. Constantes et champs statiques readonly en `PascalCase`. | `_radius`, `s_instances`, `DefaultRadius` |
| Fichier C# ou Razor | Nom du type principal, avec un suffixe descriptif pour une partie | `VfxReviewPreview.cs`, `TechniqueField.Vfx.cs` |
| Fichier de définition d’une technique | Nom du `TechniqueId` et du champ correspondant dans `TechniqueDefinitions` | `WaterJet.cs`, `TechniqueDefinitions.WaterJet` |
| Dossiers et ressources du jeu sous `Assets/` | Noms anglais. Pour une nouvelle ressource, reprendre la forme employée par les exemples s&box équivalents. Pour un renommage, conserver la forme existante quand elle correspond déjà à un usage livré avec le moteur. | `top_down_example.scene` dans le modèle de contrôleur, `reward-unbox.scene` dans l’addon Menu, `wood_bullet.prefab` dans `core/` |
| Chemins de ressources utilisés dans le jeu | Relatifs à `Assets/`, avec `/` et le nom de la ressource cible | `vfx/water/spells/water-jet.prefab` |
| Textures | Nom de base commun, suffixe du canal attendu par le shader | `sand_color.png`, `sand_normal.png`, `sand_rough.png` |

Le modèle `game.playercontroller` livre `CustomTopDownController.cs` sans namespace explicite. Le code de l’éditeur livré utilise aussi des fichiers partiels comme `TreeView.Example.cs`. Suivre ce style de nommage et conserver les namespaces existants de Shura lors des déplacements. L’`.editorconfig` de Facepunch désactive la correspondance obligatoire entre namespace et dossier. [.editorconfig de Facepunch](https://github.com/Facepunch/sbox-public/blob/master/.editorconfig)

Pour le remplissage automatique des matériaux, employer le suffixe du canal attendu par le shader. Les shaders standard suivent notamment `_color`, `_normal` et `_rough`. Pour un shader personnalisé ou un canal hérité ambigu (`_S`, `_VEC`, `_PIV`, `_T`), vérifier le matériau et le shader consommateurs avant de choisir le nom. [Conventions de nommage s&box](https://sbox.game/dev/doc/assets/naming-conventions)

## Écarts observés et cibles

| Écart | Cible |
|---|---|
| `BouleDeFeu.cs` et `JetDEau.cs` alors que les identifiants sont déjà `Fireball` et `WaterJet` | Aligner les noms de fichier, les champs et les helpers sur `TechniqueId`. Les 60 entrées du catalogue sont couvertes dans [Renommage C#](RENOMMAGE_CODE.md). |
| `SpellReview*` et `SpellVfx*Widget` dans les outils de revue | Donner le préfixe `VfxReview` aux types de catalogue, d’aperçu et d’interface concernés. Conserver les noms qui désignent les composants, les couches ou la composition d’un sort et dont le rôle reste distinct. |
| Classes partielles de gameplay réparties entre leurs dossiers et `Code/Presentation/` | Rapprocher les parties VFX de leur type principal et conserver le namespace partagé des classes partielles. Les fichiers de définition restent sous `Definitions/`. |
| `Assets/meshes/` contient des FBX et `Assets/models/` contient des définitions de modèles `.vmdl` | Rapprocher les paires confirmées sous `Assets/models/`, avec le même nom de base. Vérifier les chemins de maillage dans les `.vmdl`. Les modèles sans paire gardent leur place dans l’arbre. |
| `Assets/textures/Imposter/` et `Assets/textures/Impostor/` | Unifier dans le dossier existant `Assets/textures/Impostor/`. Vérifier les collisions entre les destinations et les références des matériaux. |
| Préfixes hérités (`SM_`, `mi_`, `ky_`, `T_`) et suffixe `-shura` dans les ressources du jeu | Quand un nom est ambigu, choisir la cible d’après une ressource s&box équivalente et le rôle du fichier. Les ressources livrées emploient aussi des préfixes de rôle, par exemple `prefab_ash_bin_base_a.prefab` dans Flatgrass. |
| Export nommé d’après le jalon Borealis et casse propre à l’arborescence générée | Nommer les futurs dossiers d’export d’après Shura, par exemple `shura-20261209-001912`. Contrôler les chemins dans l’export produit par s&box, indépendamment de la présentation de l’arbre source. |

## Ordre de migration

1. **Noms C#.** Appliquer la table de [Renommage C#](RENOMMAGE_CODE.md) en gardant les noms et valeurs numériques de `TechniqueId`. Mettre à jour les appels en C# et Razor. Compiler le jeu et l’éditeur.
2. **Organisation du code.** Déplacer les fichiers et rapprocher les parties décrites dans le même document. Compiler et vérifier que les scènes et prefabs qui utilisent ces composants s’ouvrent dans s&box.
3. **Ressources.** Construire une table par lot avec l’ancien chemin, le nouveau chemin et les références à mettre à jour. Traiter ensemble la ressource, ses métadonnées et ses données associées. Vérifier les collisions en ignorant la casse et les renommages de casse seule sous Windows. Mettre à jour les chemins dans les scènes, prefabs, matériaux, modèles, code, configuration et outils. Recompiler les ressources dérivées avec s&box et vérifier un export si le lot affecte des chemins publiés.
4. **Documentation et contrôle.** Mettre à jour les exemples et les liens affectés à chaque lot. Vérifier les conventions sur les fichiers concernés et contrôler les anciennes références. Toute vérification automatisée du nom de fichier doit accepter les classes partielles et les fichiers de définition décrits dans le plan C#.

Pour chaque lot touchant les VFX, suivre le [Portage Niagara](SourceAssets/Unreal/vfx/PORTAGE_NIAGARA.md). Conserver la structure `Assets/vfx/<élément>/`, le tag `vfx-review-surface` et la découverte du catalogue en mode édition. Lors d’un renommage de `vfx-review.scene`, mettre à jour ses consommateurs et la procédure dans le même lot. Exécuter `vfx_quick_check` sur les éléments touchés, puis sur l’ensemble du catalogue en fin de lot. Vérifier l’effet isolé, ses compositions et son déclenchement dans une scène de jeu aux instants utiles.
