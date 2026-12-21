# Shura — Instructions pour les agents (Codex et Antigravity)

## Carte du dépôt

- Cadrage et design : [Project Brief](docs/PROJECT_BRIEF.md) · [Game Design](docs/GAME_DESIGN.md) · [Feuille de route](docs/ROADMAP.md)
- Techniques et VFX : [Techniques](docs/TECHNIQUES.md) · [Socle VFX modulaire](docs/VFX_MODULAIRE.md) · [Portage Niagara](SourceAssets/Unreal/vfx/PORTAGE_NIAGARA.md)
- Rendu et shaders : [Registre Borealis](docs/RENDU_BOREALIS.md) · [Protocole rendu](.agents/skills/shura-rendu/SKILL.md) · [Shaders Slang Borealis](.agents/skills/sbox-slang-shader-engineer/SKILL.md) · [Lighting Design](.agents/skills/lighting-design/SKILL.md)

## Conventions de nommage

- Utiliser l'anglais pour le code et les ressources : `PascalCase` pour types, méthodes, propriétés et enums ; `camelCase` pour variables locales et paramètres ; `_camelCase` pour champs privés.
- Le français reste autorisé pour les textes affichés en jeu (UI) et la documentation.

## Modifications visuelles et de rendu

S'applique à **tout ce qui peut modifier l'image finale** : shaders (`.shader`, `.hlsl`), matériaux (`.vmat`), textures et import (`.meta`), modèles/LOD (`.vmdl`), prefabs de décor, éclairage/post-traitement (`.scene`), caméras, et code C# sous `Code/Environment/` ou touchant `RenderAttributes` / `CommandList`.

1. **Activer la compétence** [shura-rendu](.agents/skills/shura-rendu/SKILL.md) et consulter [RENDU_BOREALIS.md](docs/RENDU_BOREALIS.md) avant toute édition.
2. **Adapter l'exigence à l'étendue d'impact** :
   - **Global** (éclairage, skybox, DDGI, post-traitement, exposition, bloom, réglages de rendu globaux, `Scene.RenderAttributes`, passes plein écran `CommandList`, `.hlsl` partagés, shaders maîtres) → analyse d'impact complète, validation explicite de l'utilisateur pour tout ajout risqué, interrupteur A/B (ConVar/attribut), commit atomique.
   - **Famille** (matériau/texture partagé, prefabs de végétation, palette VFX) → vérifier la famille + une vue d'ensemble.
   - **Local** (ressource utilisée à un seul endroit) → confirmer qu'elle est locale puis vérifier l'objet.
3. **Ne rien supposer sur Borealis** : vérifier dans `Exports/Borealis-*/core/shaders/` (ou `sbox-public`) ou marquer explicitement **Hypothèse**.
4. **Une seule variable par essai**, vérification prioritairement sans images (compilation, compteurs de rendu, mesures chiffrées), et mise à jour de `docs/RENDU_BOREALIS.md` + en-tête du shader.

## Corrections VFX dans Shura

Pour tout portage ou correctif VFX, suivre [Portage Niagara](SourceAssets/Unreal/vfx/PORTAGE_NIAGARA.md).

Appliquer chaque correction au niveau qui possède le comportement. Corriger le shader ou le matériau partagé pour le rendu, l'émetteur maître pour la simulation, et la variante source quand le défaut ne concerne que ses paramètres. Les systèmes assemblés et les scènes utilisent cette source.

VFX Review sert à isoler, déclencher et observer les ressources du jeu. Avant de terminer une correction, vérifier la ressource seule, ses compositions concernées et son déclenchement dans une scène sans VFX Review.

Pour les nouveaux lots, utiliser les dossiers `Assets/vfx/<élément>/` et le tag `vfx-review-surface` conformément au Portage Niagara. La scène VFX Review génère son catalogue à partir de ces ressources en mode édition. Lancer `vfx_quick_check` sur l'élément touché après un import ou un correctif et sur tout le catalogue en fin de lot, puis vérifier les écarts visuels aux instants utiles.
