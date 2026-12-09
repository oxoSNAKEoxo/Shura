# Corrections VFX dans Shura

Pour tout portage ou correctif VFX, suivre [Portage Niagara](SourceAssets/Unreal/vfx/PORTAGE_NIAGARA.md).

Appliquer chaque correction au niveau qui possède le comportement. Corriger le shader ou le matériau partagé pour le rendu, l’émetteur maître pour la simulation, et la variante source quand le défaut ne concerne que ses paramètres. Les systèmes assemblés et les scènes utilisent cette source.

VFX Review sert à isoler, déclencher et observer les ressources du jeu. Avant de terminer une correction, vérifier la ressource seule, ses compositions concernées et son déclenchement dans une scène sans VFX Review.

Pour les nouveaux lots, utiliser les dossiers `Assets/vfx/<élément>/` et le tag `vfx-review-surface` conformément au Portage Niagara. La scène VFX Review génère son catalogue à partir de ces ressources en mode édition. Lancer `vfx_quick_check` sur l’élément touché après un import ou un correctif et sur tout le catalogue en fin de lot, puis vérifier les écarts visuels aux instants utiles.
