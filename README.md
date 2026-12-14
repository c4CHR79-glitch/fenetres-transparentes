# NEXUS — Fenêtres transparentes

Application Windows en Rust pour régler l'opacité de chaque fenêtre indépendamment.

## Interface verre optique

L'interface Rust utilise egui et l'API DWM/Acrylic de Windows lorsqu'elle est disponible :

- arrière-plan translucide avec halos cyan et violet animés;
- cartes semi-transparentes avec reflets lumineux;
- textes nets renforcés au-dessus du fond translucide;
- filtre de verre dépoli teinté sur les fenêtres modifiées, pour flouter et assombrir légèrement ce qui se trouve derrière;
- recherche et commandes dans une interface pleine largeur;
- retour automatique à l'état initial à la fermeture.

## Utilisation

- Cliquez sur **Actualiser** pour détecter les fenêtres visibles.
- Chaque fenêtre apparaît sur une carte avec son propre curseur d'opacité.
- Réglez le curseur, puis cliquez sur **Appliquer** sur cette carte pour appliquer l'opacité et le filtre de verre dépoli.
- **Restaurer** revient à l'état initial de cette fenêtre; **Tout restaurer** restaure toutes les fenêtres modifiées.
- Les fenêtres modifiées sont aussi restaurées à la fermeture. La recherche filtre par titre ou application.

Le filtre dépend de l'API Acrylic de Windows et peut être indisponible sur certaines fenêtres; l'application l'indique alors et conserve le réglage d'opacité. Windows ne permet pas de lire l'effet Acrylic privé déjà configuré par une autre application : la restauration désactive le filtre ajouté par NEXUS, mais peut aussi retirer un effet Acrylic préexistant sur cette fenêtre. Certaines fenêtres peuvent refuser la modification, notamment en cas de différence de privilèges ou si l'application gère elle-même sa transparence.

## Prérequis et lancement

Windows 10/11 et Rust stable. Dans le dossier du projet :

```sh
cargo run --release
```

Pour générer un exécutable Windows :

```powershell
cargo build --release
```

L’exécutable se trouve dans `target/release/nexus-window-opacity.exe`.
