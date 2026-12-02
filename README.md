# Switch_power_windows11

A rapid way to switch power plans from a Windows 11 laptop.

**PowerTray** est un utilitaire ultra-léger (~18 Ko) qui vit uniquement dans la zone de notification et permet de changer de mode de gestion de l'alimentation en un clic. Aucune dépendance : il se compile avec le `csc.exe` déjà présent dans Windows.

## Compilation

Double-cliquez sur `build.bat` (ou `build.bat nopause` depuis un terminal). Le fichier `PowerTray.exe` est généré à côté du source.

## Utilisation

| Action | Effet |
|--------|-------|
| **Clic gauche** | Bascule entre les deux profils favoris (par défaut *Utilisation normale* ↔ *Économie d'énergie*) |
| **Clic droit** | Liste de tous les profils (coche sur l'actif), un clic active le profil choisi |
| Clic droit → **Clic gauche bascule entre…** | Choix des profils 1 et 2 utilisés par le clic gauche |
| Clic droit → **Démarrer avec Windows** | Ajoute/retire PowerTray du démarrage (`HKCU\...\Run`) |
| Clic droit → **Quitter** | Ferme l'application |

Couleur de l'icône (éclair blanc sur pastille) :
- 🟢 **Vert** : profil Économie
- 🟠 **Orange** : profil Performance (Haute performance, Performances optimales…)
- 🔵 **Bleu** : autres profils (Utilisation normale…)

L'icône se met à jour automatiquement si le profil est changé ailleurs (Paramètres, `powercfg`…).

## Astuce Windows 11

Windows range les nouvelles icônes dans le menu de débordement (**^**). Pour garder PowerTray visible : *Paramètres → Personnalisation → Barre des tâches → Autres icônes de la barre d'état système* → activer **PowerTray**, ou glisser l'icône du menu **^** vers la barre des tâches.

## Fichiers

- `PowerTray.cs` : source unique (C# 5, .NET Framework 4.x)
- `build.bat` : script de compilation
- `sp_cifications_powertray_switcher.md` : spécifications initiales
