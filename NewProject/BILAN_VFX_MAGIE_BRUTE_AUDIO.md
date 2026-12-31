# Sons de magie brute

La magie brute sonne aux apparitions, aux déplacements et aux contacts.
Le slash combine une coupe d’air enregistrée avec une trace de verre joué à
l’archet. Le contact associe un choc de céramique et de verre à une courte
résonance. La zone et le lien jouent un son à leur apparition. L’aura est
silencieuse.

Les sept événements conservent leurs réglages de volume, de distance et
d’atténuation issus des profils Eau correspondants. Les WAV sont en mono à
44,1 kHz, autour de −14,4 à −19,3 dBFS RMS, avec des crêtes plafonnées à −1 dBFS.

## Prises sources

Toutes les prises sont publiées sous [CC0 1.0](https://creativecommons.org/publicdomain/zero/1.0/).
Le script utilise les MP3 HQ publics de Freesound, renommés comme indiqué.

| Fichier de travail | Prise |
| --- | --- |
| `impact.mp3` | [Glass Shards Impact 05, BlondPanda](https://freesound.org/people/BlondPanda/sounds/778608/) |
| `crunch.mp3` | [Glass Shards Crunching 07, BlondPanda](https://freesound.org/people/BlondPanda/sounds/778600/) |
| `scrape.mp3` | [Glass Shards Being Moved 07, BlondPanda](https://freesound.org/people/BlondPanda/sounds/778591/) |
| `shards.mp3` | [Glass Shards Moving, JelloApocalypse](https://freesound.org/people/JelloApocalypse/sounds/802591/) |
| `grains.mp3` | [Slow Pebble Tumble, bbrocer](https://freesound.org/people/bbrocer/sounds/398698/) |
| `cloth.mp3` | [Foley Clothes Jacket Whoosh Sequence, Nox_Sound](https://freesound.org/people/Nox_Sound/sounds/495390/) |
| `rustle.mp3` | [Various Fabric Cloth Foley, Mediasaur](https://freesound.org/people/Mediasaur/sounds/789041/) |
| `bowed-glass.mp3` | [Wine Glass Resonances by Violin Bow - 03, robin.kaf](https://freesound.org/people/robin.kaf/sounds/711891/) |
| `bamboo.mp3` | [swoosh_bamboo_03, Evan_McLoud](https://freesound.org/people/Evan_McLoud/sounds/850166/) |
| `ceramic.mp3` | [Ceramic clack / glass hit, SamsterBirdies](https://freesound.org/people/SamsterBirdies/sounds/745291/) |

## Déclenchements

| Primitive | Déclenchement observé dans le pilote à 60 images/s | Durée du fichier et portée d’atténuation |
| --- | --- | --- |
| Projectile | Son de vol à l’image 0 avec suivi du noyau | 0,43 s, 200 à 1 800 unités |
| Explosion | Son à l’arrivée du projectile, image 20 | 0,92 s, 450 à 4 500 unités |
| Impact | Son de contact à l’image 0 | 0,32 s, 300 à 2 800 unités |
| Zone | Pose à l’image 0 | 0,74 s, 260 à 2 400 unités |
| Aura | Silencieuse | |
| Dash | Son au premier déplacement mesurable, image 7 | 0,49 s, 260 à 2 400 unités |
| Traînée | Son dès le premier mouvement de la lame, image 2 | 0,32 s, 200 à 1 800 unités |
| Lien | Son au raccord, image 1, au milieu du lien | 0,52 s, 200 à 1 600 unités |

Les ressources Arcane sont des sons ponctuels. Le contrôle perceptif du mix
reste à faire.

Le script `Tools/build_spell_vfx_arcane_audio.py` reproduit le traitement à
partir des dix fichiers téléchargés. La variable `SPELL_VFX_ARCANE_SOURCE`
désigne le dossier qui les contient.
