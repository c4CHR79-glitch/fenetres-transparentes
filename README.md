# Fenêtres transparentes

Application Windows au thème futuriste pour régler l'opacité de chaque fenêtre indépendamment.

## Utilisation

- Cliquez sur **Actualiser** pour détecter les fenêtres visibles.
- Chaque fenêtre apparaît sur une carte avec son propre curseur d'opacité.
- Réglez le curseur, puis cliquez sur **Appliquer** sur cette carte.
- **Restaurer** revient à l'état initial de cette fenêtre; **Tout restaurer** restaure toutes les fenêtres modifiées.
- Les fenêtres modifiées sont aussi restaurées à la fermeture. La recherche filtre par titre ou application.

Certaines fenêtres peuvent refuser la modification, notamment en cas de différence de privilèges ou si l'application gère elle-même sa transparence.

## Prérequis et lancement

Windows 10/11 et .NET 8 SDK. Dans le dossier du projet :

```powershell
dotnet run
```
