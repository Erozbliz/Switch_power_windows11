# Spécifications : Utilitaire System Tray de changement de profil d'alimentation (Windows 11)

## 1. Objectif
Créer un utilitaire Windows 11 ultra-léger, résidant uniquement dans la zone de notification (*System Tray*), permettant de basculer rapidement entre les profils d'alimentation configurés dans le Panneau de configuration Windows (ex. `utilisation normal'` et `eco`).

## 2. Contraintes techniques (Zéro dépendance)
- **Langage :** C# (compatible C# 5 / .NET Framework 4.x).
- **Compilateur :** Utiliser uniquement `csc.exe` intégré nativement à Windows 11 (`C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe`). Aucune installation de SDK .NET, NuGet ou Visual Studio ne doit être requise.
- **Structure :** Un seul fichier source `PowerTray.cs` compilé en un seul exécutable autonome `PowerTray.exe` (sans fenêtre console).
- **Ressources :** Aucune icône `.ico` externe. Les icônes doivent être dessinées dynamiquement en mémoire via `System.Drawing`.
- **Performance :** Ne pas appeler `powercfg.exe` en sous-processus. Utiliser directement l'API Win32 (`PowrProf.dll` via P/Invoke).

---

## 3. Fonctionnalités attendues

### A. Gestion des profils d'alimentation (`PowrProf.dll`)
Implémenter une classe dédiée utilisant P/Invoke sur `PowrProf.dll` :
- `PowerEnumerate` (avec `ACCESS_SCHEME = 16`) : lister dynamiquement tous les GUID des profils d'alimentation présents sur la machine (sans rien coder en dur).
- `PowerReadFriendlyName` : récupérer le nom lisible de chaque profil (UTF-16 / Unicode).
- `PowerGetActiveScheme` : récupérer le GUID du profil actuellement actif (penser à libérer la mémoire retournée via `LocalFree` de `kernel32.dll`).
- `PowerSetActiveScheme` : activer immédiatement le profil sélectionné.

### B. Interface System Tray (`System.Windows.Forms.NotifyIcon`)
Utiliser un `ApplicationContext` personnalisé (aucune `Form` visible) :
1. **Instance unique :** Utiliser un `System.Threading.Mutex` nommé au démarrage pour empêcher l'ouverture de plusieurs instances en parallèle.
2. **Clic gauche sur l'icône :** Bascule instantanément vers le profil suivant dans la liste (avec 2 profils, cela alterne immédiatement entre `utilisation normal'` et `eco`). Met à jour l'icône et l'infobulle.
3. **Clic droit sur l'icône (`ContextMenuStrip`) :**
   - Rafraîchir dynamiquement la liste des profils et le profil actif à l'événement `Opening` du menu (pour rester synchronisé si l'utilisateur change de profil ailleurs).
   - Afficher chaque profil avec une coche (`Checked = true`) sur le profil actif. Cliquer sur un profil l'active immédiatement.
   - Ajouter un séparateur.
   - Option **Démarrer avec Windows** (case à cocher qui lit/écrit/supprime le chemin de l'exécutable dans `HKCU\Software\Microsoft\Windows\CurrentVersion\Run`).
   - Option **Quitter** (masque proprement `NotifyIcon.Visible = false`, libère les ressources et appelle `Application.Exit()`).
4. **Infobulle au survol (`NotifyIcon.Text`) :** Afficher le nom du profil actif (attention : tronquer impérativement à 63 caractères maximum, limite de `NotifyIcon.Text`).

### C. Icône dynamique en mémoire
- Dessiner un `Bitmap` (32x32, fond transparent, anti-aliasing activé) représentant un indicateur lisible dans la barre des tâches Windows 11 :
  - **Vert** (ex. `#22C55E`) si le nom du profil actif contient `eco` ou `éco` (insensible à la casse).
  - **Bleu** (ex. `#3B82F6`) ou **Blanc/Gris clair** pour les autres profils (ex. `utilisation normal'`).
- Convertir le `Bitmap` en `Icon` via `GetHicon()` et **libérer l'ancien handle** avec `DestroyIcon` (`user32.dll`) à chaque changement d'icône pour éviter toute fuite mémoire GDI.

---

## 4. Compilation et livrables attendus

L'agent doit créer :
1. `PowerTray.cs` : le code source complet, propre et commenté.
2. `build.bat` : un script simple qui compile `PowerTray.cs` en `PowerTray.exe` avec la commande suivante :

```bat
@echo off
set CSC=C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe
"%CSC%" /nologo /target:winexe /optimize+ /out:PowerTray.exe /reference:System.Windows.Forms.dll /reference:System.Drawing.dll PowerTray.cs
if %errorlevel% equ 0 (
    echo Compilation reussie : PowerTray.exe genere.
) else (
    echo Erreur de compilation.
)
pause
```

## 5. Checklist de vérification pour l'agent
- [ ] Le code compile sans erreur ni avertissement avec `csc.exe` (.NET Framework 4.x, syntaxe C# 5 stricte : pas d'interpolation de chaînes `$""`, pas de `nameof()`, pas d'opérateur `?.`).
- [ ] `PowerTray.exe` se lance sans ouvrir de fenêtre console.
- [ ] Les profils du Panneau de configuration apparaissent bien au clic droit avec le bon encodage des accents.
- [ ] Le clic gauche bascule bien d'un profil à l'autre et change la couleur de l'icône.
- [ ] La vérification via `powercfg /getactivescheme` dans un terminal confirme que le profil actif a bien changé.