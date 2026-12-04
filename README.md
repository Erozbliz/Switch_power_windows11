# PowerTray — Switch Power Windows 11

Utilitaire Windows 11 ultra-léger (~18 Ko) pour changer de mode de gestion d'alimentation en un clic depuis la zone de notification, sans dépendance externe.

---

## Aperçu

| Icône et infobulle dans la barre des tâches | Menu contextuel (clic droit) |
| :---: | :---: |
| ![Icône PowerTray dans la barre des tâches](capture/capture1.png) | ![Menu contextuel de PowerTray](capture/capture2.png) |

---

## Fonctionnalités

- **Bascule rapide au clic gauche** entre deux profils favoris configurables (par défaut *Utilisation normale* et *Économie d'énergie*).
- **Menu complet au clic droit** pour sélectionner n'importe quel mode d'alimentation disponible sur la machine.
- **Indicateur visuel en temps réel** : l'icône (éclair blanc sur pastille) change de couleur selon le profil actif et se met à jour automatiquement si le mode est modifié depuis les Paramètres Windows ou `powercfg`.
  - **Vert** : profil *Économie d'énergie*
  - **Orange** : profil *Performance* (*Haute performance*, *Performances optimales*…)
  - **Bleu** : autres profils (*Utilisation normale*, profils personnalisés…)
- **Démarrage avec Windows** configurable directement depuis le menu (`HKCU\Software\Microsoft\Windows\CurrentVersion\Run`).
- **Zéro dépendance** : écrit en C# 5 (.NET Framework 4.x) avec appels natifs `powrprof.dll`.

---

## Installation

### Téléchargement (recommandé)
- [Télécharger PowerTray.exe (dernière version)](https://github.com/Erozbliz/Switch_power_windows11/releases/latest/download/PowerTray.exe)
- Ou consulter toutes les versions sur la page [Releases](https://github.com/Erozbliz/Switch_power_windows11/releases)

### Compilation depuis les sources
Double-cliquez sur `build.bat` (ou exécutez `build.bat nopause` dans un terminal).  
Le script utilise le compilateur `csc.exe` natif de Windows pour générer `PowerTray.exe`.

---

## Utilisation

| Action | Effet |
| :--- | :--- |
| **Clic gauche** | Bascule entre les deux profils favoris |
| **Clic droit** | Affiche tous les profils disponibles (coche sur le profil actif) |
| Clic droit → **Clic gauche bascule entre…** | Permet de choisir les 2 profils associés au clic gauche |
| Clic droit → **Démarrer avec Windows** | Active ou désactive le lancement automatique à l'ouverture de session |
| Clic droit → **Quitter** | Ferme l'application |

---

## Astuce Windows 11

Par défaut, Windows 11 place les nouvelles icônes dans le menu de débordement (`^`). Pour garder PowerTray visible en permanence dans la barre des tâches :

- Ouvrez **Paramètres → Personnalisation → Barre des tâches → Autres icônes de la barre d'état système** et activez **PowerTray**,  
- ou faites simplement glisser l'icône depuis le menu `^` directement vers la barre des tâches.

---

## Structure du projet

- `PowerTray.cs` : code source unique (C# 5, .NET Framework 4.x)
- `build.bat` : script de compilation via `csc.exe`
- `.github/workflows/release.yml` : compilation et publication automatique des releases sur GitHub
- `sp_cifications_powertray_switcher.md` : spécifications initiales
