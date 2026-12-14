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

## Préparation Microsoft Store

Le dossier `packaging/msix` contient le manifeste MSIX x64, les images de l’application et un script PowerShell pour créer et signer le package. L’application est empaquetée en application de bureau à confiance totale (`runFullTrust`), nécessaire pour énumérer et modifier les fenêtres Windows. Cette capacité doit être déclarée clairement dans la fiche Store et peut faire l’objet d’un examen de certification.

Après avoir réservé l’application dans Microsoft Partner Center, récupérez son nom d’identité de package, son éditeur exact et le nom d’éditeur affiché. Préparez un certificat de signature dont le sujet correspond exactement au Publisher du package. Depuis un environnement Windows avec le SDK Windows et Rust installés, exécutez :

```powershell
.\packaging\msix\Build-Msix.ps1 `
  -IdentityName "IDENTITE_PARTNER_CENTER" `
  -Publisher "CN=EDITEUR_PARTNER_CENTER" `
  -PublisherDisplayName "NOM_EDITEUR" `
  -Version "0.4.0.0" `
  -ExePath ".\target\release\nexus-window-opacity.exe" `
  -CertificatePath ".\certificat-editeur.pfx" `
  -CertificatePassword $env:STORE_SIGNING_CERTIFICATE_PASSWORD
```

Le package signé est créé dans `target\store`. Le workflow manuel **Package Microsoft Store MSIX** automatise la compilation et l’empaquetage. Pour l’utiliser, configurez les secrets du dépôt `STORE_SIGNING_CERTIFICATE` (contenu du PFX encodé en base64) et `STORE_SIGNING_CERTIFICATE_PASSWORD`, puis lancez le workflow avec l’identité et l’éditeur fournis par Partner Center. Le MSIX produit est disponible comme artefact du workflow; il doit ensuite être envoyé à Partner Center pour validation et soumission.

La fiche Store doit expliquer que NEXUS lit localement les titres et noms des processus des fenêtres visibles afin de les afficher, et peut changer/restaurer leur opacité. L’application ne transmet pas ces informations. Fournissez aussi les captures d’écran, la classification d’âge, la description et une URL de politique de confidentialité si Partner Center l’exige. Les identifiants et certificats réels ne doivent pas être ajoutés au dépôt.
