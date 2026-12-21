---
name: shura-rendu
description: >-
  Protocole obligatoire pour toute modification visuelle ou de rendu dans Shura :
  shaders (.shader, .hlsl), matériaux (.vmat), textures et import (.meta),
  modèles/LOD (.vmdl), prefabs de décor, éclairage/post-traitement (.scene),
  caméras et code C# sous Code/Environment/ ou touchant RenderAttributes et CommandList.
---

# Shura — Protocole de modification visuelle et de rendu

Ce protocole s'applique à **tout ce qui peut modifier l'image finale**, pas seulement aux shaders.

## 1. Périmètre et niveaux d'exigence

Adapter la rigueur à **l'étendue de l'impact**, pas au type de fichier :

| Niveau | Ce qui est concerné | Exigence |
|---|---|---|
| **Global** | Éclairage de scène, skybox, DDGI, post-traitement, exposition, bloom, réglages de rendu globaux (`ClutterRenderSettings`, LOD, impostors), `Scene.RenderAttributes` (`SurfaceWetness`), passes plein écran (`CommandList`, `GrabFrameTexture`), `.hlsl` partagés, shaders maîtres, paramètres caméra/AA | Analyse d'impact complète avant édition, validation explicite de l'utilisateur pour tout ajout risqué (nouvelle passe, nouvel attribut global, `.hlsl` partagé), interrupteur (ConVar ou attribut) pour A/B, commit atomique dédié |
| **Famille** | Matériau ou texture partagé par plusieurs modèles, prefabs de végétation, palette VFX (`.vfxpal`), densité de clutter | Vérifier la famille concernée + une vue d'ensemble |
| **Local** | Un modèle, matériau ou prefab utilisé à un seul endroit | Confirmer d'abord qu'il est réellement local, puis vérifier l'objet seul |

## 2. Protocole en 5 temps

1. **Avant d'éditer (énoncer le plan)** :
   - Symptôme observé.
   - Cause supposée, avec son statut explicite : **Confirmé (source)**, **Confirmé (mesure)** ou **Hypothèse** (voir [docs/RENDU_BOREALIS.md](../../../docs/RENDU_BOREALIS.md)).
   - Ressource propriétaire du comportement.
   - Étendue d'impact prédite (Global / Famille / Local) et fichiers/vues concernés.
   - Effet visible attendu.

2. **Vérifier Borealis dans les sources** :
   - Ne jamais affirmer un comportement du moteur (reverse Z, alpha, MSAA, `DithersLodFade`, ordre des passes, bindless) de mémoire.
   - Vérifier d'abord dans `Exports/Borealis-*/core/shaders/` ou `Facepunch/sbox-public`, sinon marquer explicitement **Hypothèse**.

3. **Une variable par essai + interrupteur** :
   - Modifier une seule variable ou cause à la fois.
   - Tout ajout risqué (passe plein écran, modification de pipeline, nouvel attribut global) doit exposer un interrupteur (ConVar ou attribut) pour permettre un A/B immédiat et un repli sans annuler le reste.

4. **Vérification prioritairement sans images** :
   - Contrôler d'abord la compilation des shaders et matériaux (aucune erreur `describe failed` dans les journaux s&box).
   - Contrôler les compteurs de rendu (nombre de passes, `CommandList` par caméra, draw calls, temps de frame) et la cohérence des attributs.
   - Si un banc de comparaison chiffrée est disponible, lire uniquement le résumé texte/chiffré. **Ne pas charger d'images pleines dans le contexte IA**, sauf si un chiffre signale un écart inattendu.
   - Pour les VFX, suivre en plus [PORTAGE_NIAGARA.md](../../../SourceAssets/Unreal/vfx/PORTAGE_NIAGARA.md) (`vfx_quick_check` + vérification hors VFX Review).

5. **Capitaliser et isoler** :
   - Mettre à jour [docs/RENDU_BOREALIS.md](../../../docs/RENDU_BOREALIS.md) avec tout nouveau fait confirmé ou piège découvert.
   - Documenter en en-tête de chaque shader modifié : rôle, passes concernées, attributs lus, invariants à ne pas casser, et décisions écartées avec leur raison.
   - Faire un commit atomique par correctif de rendu (ne jamais mélanger avec du gameplay ou de la refactorisation).
