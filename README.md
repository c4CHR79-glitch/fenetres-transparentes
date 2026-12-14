# Fenêtres transparentes

Petite application Windows pour choisir les fenêtres visibles à modifier et régler leur opacité.

## Fonctionnement

- La liste affiche les fenêtres visibles avec un titre et le nom de leur application.
- Cochez une ou plusieurs fenêtres, choisissez l'opacité, puis cliquez sur **Appliquer**.
- Utilisez **Restaurer sélection** ou **Tout restaurer** pour revenir à l'état initial.
- Les fenêtres modifiées sont également restaurées à la fermeture de l'application.

L'application ne modifie que les fenêtres que vous cochez. Windows et certaines applications peuvent refuser la modification, notamment en cas de différence de privilèges (exécution en administrateur) ou lorsque l'application gère elle-même sa transparence. Les fenêtres protégées et certaines surfaces accélérées par GPU peuvent ne pas être compatibles.

## Prérequis

- Windows 10 ou 11
- .NET 8 SDK pour compiler

## Compiler et lancer

Depuis un terminal dans le dossier du projet :

```powershell
dotnet run
```

Pour produire l'exécutable :

```powershell
dotnet publish -c Release -r win-x64 --self-contained false
```
