// =============================================================================
//  PowerTray.cs - Utilitaire System Tray de changement de mode d'alimentation
//  Cible : Windows 11, .NET Framework 4.x, syntaxe C# 5 stricte.
//  Compilation : build.bat (csc.exe natif, aucune dépendance externe).
//
//  - Clic gauche  : bascule entre deux profils « favoris » (configurables).
//  - Clic droit   : liste des profils, choix des favoris, démarrage auto, quitter.
//  - L'icône se met à jour en temps réel si le profil change ailleurs.
// =============================================================================

using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Windows.Forms;
using Microsoft.Win32;

namespace PowerTray
{
    // -------------------------------------------------------------------------
    //  Modèle : un mode d'alimentation (GUID + nom lisible)
    // -------------------------------------------------------------------------
    internal sealed class PowerScheme
    {
        public Guid Id;
        public string Name;

        public PowerScheme(Guid id, string name)
        {
            Id = id;
            Name = name;
        }
    }

    // -------------------------------------------------------------------------
    //  Accès aux modes d'alimentation via PowrProf.dll (P/Invoke, sans powercfg)
    // -------------------------------------------------------------------------
    internal static class PowerManager
    {
        // GUID standard Windows (identiques quelle que soit la langue du système)
        public static readonly Guid Balanced         = new Guid("381b4222-f694-41f0-9685-ff5bb260df2e");
        public static readonly Guid PowerSaver       = new Guid("a1841308-3541-4fab-bc81-f71556f20b4a");
        public static readonly Guid HighPerformance  = new Guid("8c5e7fda-e8bf-4a96-9a85-a6e23a8c635c");
        public static readonly Guid UltimatePerf     = new Guid("e9a42b02-d5df-448d-aa00-03f14749eb61");

        private const uint ACCESS_SCHEME       = 16;
        private const uint ERROR_SUCCESS       = 0;
        private const uint ERROR_MORE_DATA     = 234;
        private const uint ERROR_NO_MORE_ITEMS = 259;

        [DllImport("powrprof.dll")]
        private static extern uint PowerEnumerate(IntPtr rootPowerKey, IntPtr schemeGuid,
            IntPtr subGroupOfPowerSettingsGuid, uint accessFlags, uint index,
            byte[] buffer, ref uint bufferSize);

        [DllImport("powrprof.dll")]
        private static extern uint PowerReadFriendlyName(IntPtr rootPowerKey, ref Guid schemeGuid,
            IntPtr subGroupOfPowerSettingsGuid, IntPtr powerSettingGuid,
            byte[] buffer, ref uint bufferSize);

        [DllImport("powrprof.dll")]
        private static extern uint PowerGetActiveScheme(IntPtr userRootPowerKey, out IntPtr activePolicyGuid);

        [DllImport("powrprof.dll")]
        private static extern uint PowerSetActiveScheme(IntPtr userRootPowerKey, ref Guid schemeGuid);

        [DllImport("kernel32.dll")]
        private static extern IntPtr LocalFree(IntPtr hMem);

        /// <summary>Liste dynamiquement tous les modes d'alimentation de la machine.</summary>
        public static List<PowerScheme> GetSchemes()
        {
            var list = new List<PowerScheme>();
            for (uint index = 0; ; index++)
            {
                byte[] buffer = new byte[16];          // taille d'un GUID
                uint size = (uint)buffer.Length;
                uint res = PowerEnumerate(IntPtr.Zero, IntPtr.Zero, IntPtr.Zero,
                                          ACCESS_SCHEME, index, buffer, ref size);
                if (res != ERROR_SUCCESS)
                    break;                               // ERROR_NO_MORE_ITEMS ou erreur : fin

                Guid id = new Guid(buffer);
                list.Add(new PowerScheme(id, GetFriendlyName(id)));
            }
            return list;
        }

        /// <summary>Nom lisible (UTF-16) d'un mode d'alimentation.</summary>
        public static string GetFriendlyName(Guid id)
        {
            // 1er appel : récupère la taille nécessaire du tampon
            uint size = 0;
            uint res = PowerReadFriendlyName(IntPtr.Zero, ref id, IntPtr.Zero, IntPtr.Zero, null, ref size);
            if ((res != ERROR_SUCCESS && res != ERROR_MORE_DATA) || size == 0)
                return id.ToString();

            // 2e appel : lecture effective du nom
            byte[] buffer = new byte[size];
            res = PowerReadFriendlyName(IntPtr.Zero, ref id, IntPtr.Zero, IntPtr.Zero, buffer, ref size);
            if (res != ERROR_SUCCESS)
                return id.ToString();

            string name = Encoding.Unicode.GetString(buffer).TrimEnd('\0').Trim();
            return name.Length > 0 ? name : id.ToString();
        }

        /// <summary>GUID du mode actuellement actif (Guid.Empty en cas d'échec).</summary>
        public static Guid GetActive()
        {
            IntPtr ptr;
            if (PowerGetActiveScheme(IntPtr.Zero, out ptr) != ERROR_SUCCESS || ptr == IntPtr.Zero)
                return Guid.Empty;
            try
            {
                return (Guid)Marshal.PtrToStructure(ptr, typeof(Guid));
            }
            finally
            {
                LocalFree(ptr);                          // mémoire allouée par PowrProf
            }
        }

        /// <summary>Active immédiatement un mode. Retourne le code d'erreur Win32 (0 = succès).</summary>
        public static uint SetActive(Guid id)
        {
            return PowerSetActiveScheme(IntPtr.Zero, ref id);
        }
    }

    // -------------------------------------------------------------------------
    //  Catégorie visuelle d'un profil (détermine la couleur de l'icône)
    // -------------------------------------------------------------------------
    internal enum SchemeKind
    {
        Normal,
        Eco,
        Performance
    }

    internal static class SchemeClassifier
    {
        public static SchemeKind Classify(Guid id, string name)
        {
            string n = (name ?? string.Empty).ToLowerInvariant();

            // Économie : GUID standard ou nom (FR/EN), insensible à la casse
            if (id == PowerManager.PowerSaver ||
                n.Contains("eco") || n.Contains("éco") || n.Contains("saver") || n.Contains("économie"))
                return SchemeKind.Eco;

            // Performance : GUID standard ou nom contenant « perf »
            if (id == PowerManager.HighPerformance || id == PowerManager.UltimatePerf || n.Contains("perf"))
                return SchemeKind.Performance;

            return SchemeKind.Normal;
        }
    }

    // -------------------------------------------------------------------------
    //  Dessin de l'icône en mémoire : pastille colorée + éclair blanc
    // -------------------------------------------------------------------------
    internal static class IconFactory
    {
        private static readonly Color Green  = ColorTranslator.FromHtml("#22C55E");
        private static readonly Color Blue   = ColorTranslator.FromHtml("#3B82F6");
        private static readonly Color Orange = ColorTranslator.FromHtml("#F97316");

        // Silhouette de l'éclair, en coordonnées normalisées (0..1)
        private static readonly float[,] Bolt =
        {
            { 0.60f, 0.10f },
            { 0.27f, 0.56f },
            { 0.47f, 0.56f },
            { 0.40f, 0.90f },
            { 0.73f, 0.44f },
            { 0.53f, 0.44f }
        };

        public static Color ColorFor(SchemeKind kind)
        {
            switch (kind)
            {
                case SchemeKind.Eco:         return Green;
                case SchemeKind.Performance: return Orange;
                default:                     return Blue;
            }
        }

        /// <summary>
        /// Crée une icône. Le handle HICON retourné doit être libéré par l'appelant
        /// avec DestroyIcon (Icon.FromHandle ne prend pas possession du handle).
        /// </summary>
        public static Icon Create(SchemeKind kind, int size, out IntPtr hIcon)
        {
            using (var bmp = new Bitmap(size, size, PixelFormat.Format32bppArgb))
            using (var g = Graphics.FromImage(bmp))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                g.Clear(Color.Transparent);

                // Pastille de couleur
                using (var disc = new SolidBrush(ColorFor(kind)))
                    g.FillEllipse(disc, 0.5f, 0.5f, size - 1f, size - 1f);

                // Éclair blanc
                var pts = new PointF[Bolt.GetLength(0)];
                for (int i = 0; i < pts.Length; i++)
                    pts[i] = new PointF(Bolt[i, 0] * size, Bolt[i, 1] * size);
                using (var white = new SolidBrush(Color.White))
                    g.FillPolygon(white, pts);

                hIcon = bmp.GetHicon();
                return Icon.FromHandle(hIcon);
            }
        }
    }

    // -------------------------------------------------------------------------
    //  Démarrage avec Windows (HKCU\...\Run)
    // -------------------------------------------------------------------------
    internal static class AutoStart
    {
        private const string RunKey    = @"Software\Microsoft\Windows\CurrentVersion\Run";
        private const string ValueName = "PowerTray";

        private static string ExePath
        {
            get { return Application.ExecutablePath; }
        }

        /// <summary>Vrai si la clé Run pointe vers cet exécutable précis.</summary>
        public static bool IsEnabled()
        {
            using (RegistryKey key = Registry.CurrentUser.OpenSubKey(RunKey, false))
            {
                if (key == null) return false;
                string value = key.GetValue(ValueName) as string;
                if (string.IsNullOrEmpty(value)) return false;
                return string.Equals(value.Trim().Trim('"'), ExePath, StringComparison.OrdinalIgnoreCase);
            }
        }

        public static void Enable()
        {
            using (RegistryKey key = Registry.CurrentUser.CreateSubKey(RunKey))
            {
                // Guillemets indispensables si le chemin contient des espaces
                key.SetValue(ValueName, "\"" + ExePath + "\"", RegistryValueKind.String);
            }
        }

        public static void Disable()
        {
            using (RegistryKey key = Registry.CurrentUser.OpenSubKey(RunKey, true))
            {
                if (key != null)
                    key.DeleteValue(ValueName, false);
            }
        }
    }

    // -------------------------------------------------------------------------
    //  Profils favoris du clic gauche (HKCU\Software\PowerTray)
    // -------------------------------------------------------------------------
    internal static class Favorites
    {
        private const string Key = @"Software\PowerTray";
        private static readonly string[] ValueNames = { "Favorite1", "Favorite2" };

        /// <summary>
        /// Retourne les deux favoris, validés contre la liste réelle des profils.
        /// Par défaut : Utilisation normale / Économie d'énergie (ou les deux premiers profils).
        /// </summary>
        public static Guid[] Load(List<PowerScheme> schemes)
        {
            var result = new Guid[2];
            using (RegistryKey key = Registry.CurrentUser.OpenSubKey(Key, false))
            {
                for (int i = 0; i < 2; i++)
                {
                    Guid g;
                    string s = key != null ? key.GetValue(ValueNames[i]) as string : null;
                    if (s != null && Guid.TryParse(s, out g) && Exists(schemes, g))
                        result[i] = g;
                }
            }

            // Valeurs par défaut si absentes ou invalides (profil supprimé, etc.)
            if (result[0] == Guid.Empty)
                result[0] = PickDefault(schemes, PowerManager.Balanced, result[1]);
            if (result[1] == Guid.Empty)
                result[1] = PickDefault(schemes, PowerManager.PowerSaver, result[0]);
            return result;
        }

        public static void Save(Guid first, Guid second)
        {
            using (RegistryKey key = Registry.CurrentUser.CreateSubKey(Key))
            {
                key.SetValue(ValueNames[0], first.ToString(), RegistryValueKind.String);
                key.SetValue(ValueNames[1], second.ToString(), RegistryValueKind.String);
            }
        }

        private static bool Exists(List<PowerScheme> schemes, Guid id)
        {
            foreach (PowerScheme s in schemes)
                if (s.Id == id) return true;
            return false;
        }

        private static Guid PickDefault(List<PowerScheme> schemes, Guid preferred, Guid exclude)
        {
            if (preferred != exclude && Exists(schemes, preferred))
                return preferred;
            foreach (PowerScheme s in schemes)
                if (s.Id != exclude) return s.Id;
            return schemes.Count > 0 ? schemes[0].Id : Guid.Empty;
        }
    }

    // -------------------------------------------------------------------------
    //  Fenêtre cachée recevant la notification « mode d'alimentation changé »
    //  (aucun polling : Windows nous prévient via WM_POWERBROADCAST)
    // -------------------------------------------------------------------------
    internal sealed class PowerWatcher : NativeWindow, IDisposable
    {
        private const int WM_POWERBROADCAST            = 0x0218;
        private const int PBT_POWERSETTINGCHANGE       = 0x8013;
        private const int DEVICE_NOTIFY_WINDOW_HANDLE  = 0;
        private static readonly Guid GUID_ACTIVE_POWERSCHEME = new Guid("31F9F286-5084-42FE-B720-2B0264993763");

        [DllImport("user32.dll", SetLastError = true)]
        private static extern IntPtr RegisterPowerSettingNotification(IntPtr hRecipient, ref Guid powerSettingGuid, int flags);

        [DllImport("user32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool UnregisterPowerSettingNotification(IntPtr handle);

        private IntPtr _notifyHandle;

        public event EventHandler ActiveSchemeChanged;

        public PowerWatcher()
        {
            CreateHandle(new CreateParams());            // fenêtre invisible (pas de WS_VISIBLE)
            Guid setting = GUID_ACTIVE_POWERSCHEME;
            _notifyHandle = RegisterPowerSettingNotification(Handle, ref setting, DEVICE_NOTIFY_WINDOW_HANDLE);
        }

        protected override void WndProc(ref Message m)
        {
            if (m.Msg == WM_POWERBROADCAST && m.WParam.ToInt64() == PBT_POWERSETTINGCHANGE)
            {
                EventHandler handler = ActiveSchemeChanged;
                if (handler != null)
                    handler(this, EventArgs.Empty);
                m.Result = new IntPtr(1);
                return;
            }
            base.WndProc(ref m);
        }

        public void Dispose()
        {
            if (_notifyHandle != IntPtr.Zero)
            {
                UnregisterPowerSettingNotification(_notifyHandle);
                _notifyHandle = IntPtr.Zero;
            }
            if (Handle != IntPtr.Zero)
                DestroyHandle();
        }
    }

    // -------------------------------------------------------------------------
    //  Contexte applicatif : icône de notification + menu (aucune Form visible)
    // -------------------------------------------------------------------------
    internal sealed class TrayContext : ApplicationContext
    {
        private const int MaxTooltipLength = 63;         // limite de NotifyIcon.Text

        [DllImport("user32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool DestroyIcon(IntPtr hIcon);

        private readonly NotifyIcon _tray;
        private readonly ContextMenuStrip _menu;
        private readonly PowerWatcher _watcher;
        private Icon _icon;
        private IntPtr _hIcon = IntPtr.Zero;
        private bool _disposed;

        public TrayContext()
        {
            _menu = new ContextMenuStrip();
            _menu.Opening += OnMenuOpening;

            _tray = new NotifyIcon();
            _tray.ContextMenuStrip = _menu;
            _tray.MouseClick += OnTrayMouseClick;

            UpdateUi();
            _tray.Visible = true;

            _watcher = new PowerWatcher();
            _watcher.ActiveSchemeChanged += delegate { UpdateUi(); };
        }

        // --- Clic gauche : bascule entre les deux favoris ---------------------
        private void OnTrayMouseClick(object sender, MouseEventArgs e)
        {
            if (e.Button != MouseButtons.Left)
                return;

            List<PowerScheme> schemes = PowerManager.GetSchemes();
            Guid[] fav = Favorites.Load(schemes);
            if (fav[0] == fav[1])
            {
                ShowError("Choisissez deux profils différents dans le menu « Clic gauche bascule entre… ».");
                return;
            }

            Guid active = PowerManager.GetActive();
            Activate(active == fav[0] ? fav[1] : fav[0]);
        }

        // --- Clic droit : reconstruction du menu à chaque ouverture -----------
        private void OnMenuOpening(object sender, System.ComponentModel.CancelEventArgs e)
        {
            BuildMenu();
            e.Cancel = false;                            // nécessaire si le menu était vide
        }

        private void BuildMenu()
        {
            // Libère les anciens éléments
            var old = new List<ToolStripItem>();
            foreach (ToolStripItem it in _menu.Items) old.Add(it);
            _menu.Items.Clear();
            foreach (ToolStripItem it in old) it.Dispose();

            List<PowerScheme> schemes = PowerManager.GetSchemes();
            Guid active = PowerManager.GetActive();

            // 1. Liste des profils (coche sur le profil actif)
            foreach (PowerScheme s in schemes)
            {
                Guid id = s.Id;
                var item = new ToolStripMenuItem(Escape(s.Name));
                item.Checked = id == active;
                item.Click += delegate { Activate(id); };
                _menu.Items.Add(item);
            }

            _menu.Items.Add(new ToolStripSeparator());

            // 2. Choix des deux favoris du clic gauche
            Guid[] fav = Favorites.Load(schemes);
            var favMenu = new ToolStripMenuItem("Clic gauche bascule entre…");
            for (int slot = 0; slot < 2; slot++)
            {
                var slotMenu = new ToolStripMenuItem(
                    string.Format("Profil {0} : {1}", slot + 1, Escape(NameOf(schemes, fav[slot]))));
                foreach (PowerScheme s in schemes)
                {
                    int targetSlot = slot;
                    Guid id = s.Id;
                    var item = new ToolStripMenuItem(Escape(s.Name));
                    item.Checked = id == fav[slot];
                    item.Click += delegate { SetFavorite(targetSlot, id); };
                    slotMenu.DropDownItems.Add(item);
                }
                favMenu.DropDownItems.Add(slotMenu);
            }
            _menu.Items.Add(favMenu);

            _menu.Items.Add(new ToolStripSeparator());

            // 3. Démarrer avec Windows
            var autoItem = new ToolStripMenuItem("Démarrer avec Windows");
            autoItem.Checked = AutoStart.IsEnabled();
            autoItem.Click += OnAutoStartClick;
            _menu.Items.Add(autoItem);

            // 4. Quitter
            var quitItem = new ToolStripMenuItem("Quitter");
            quitItem.Click += OnQuitClick;
            _menu.Items.Add(quitItem);
        }

        // --- Actions ----------------------------------------------------------
        private void Activate(Guid id)
        {
            uint res = PowerManager.SetActive(id);
            if (res != 0)
                ShowError(string.Format("Impossible d'activer le profil (erreur 0x{0:X8}).", res));
            UpdateUi();
        }

        private void SetFavorite(int slot, Guid id)
        {
            List<PowerScheme> schemes = PowerManager.GetSchemes();
            Guid[] fav = Favorites.Load(schemes);
            int other = 1 - slot;
            if (fav[other] == id)
                fav[other] = fav[slot];                  // évite deux favoris identiques : échange
            fav[slot] = id;
            try
            {
                Favorites.Save(fav[0], fav[1]);
            }
            catch (Exception ex)
            {
                ShowError("Impossible d'enregistrer les favoris : " + ex.Message);
            }
        }

        private void OnAutoStartClick(object sender, EventArgs e)
        {
            try
            {
                if (AutoStart.IsEnabled()) AutoStart.Disable();
                else AutoStart.Enable();
            }
            catch (Exception ex)
            {
                ShowError("Impossible de modifier le démarrage automatique : " + ex.Message);
            }
        }

        private void OnQuitClick(object sender, EventArgs e)
        {
            _tray.Visible = false;                       // retire l'icône immédiatement
            Application.Exit();                          // le reste est libéré dans Dispose()
        }

        // --- Mise à jour de l'icône et de l'infobulle -------------------------
        private void UpdateUi()
        {
            if (_disposed) return;

            Guid active = PowerManager.GetActive();
            string name = active == Guid.Empty ? "Profil inconnu" : PowerManager.GetFriendlyName(active);
            SchemeKind kind = SchemeClassifier.Classify(active, name);

            // Nouvelle icône à la taille native (DPI) de la zone de notification
            IntPtr newHandle;
            Icon newIcon = IconFactory.Create(kind, SystemInformation.SmallIconSize.Width, out newHandle);
            _tray.Icon = newIcon;

            // Libération de l'ancienne icône APRÈS affectation de la nouvelle
            ReleaseIcon();
            _icon = newIcon;
            _hIcon = newHandle;

            string text = "PowerTray - " + name;
            _tray.Text = text.Length > MaxTooltipLength ? text.Substring(0, MaxTooltipLength) : text;
        }

        private void ReleaseIcon()
        {
            if (_icon != null)
            {
                _icon.Dispose();
                _icon = null;
            }
            if (_hIcon != IntPtr.Zero)
            {
                DestroyIcon(_hIcon);                     // évite la fuite de handles GDI
                _hIcon = IntPtr.Zero;
            }
        }

        private void ShowError(string message)
        {
            _tray.ShowBalloonTip(4000, "PowerTray", message, ToolTipIcon.Error);
        }

        // --- Utilitaires ------------------------------------------------------
        private static string Escape(string text)
        {
            return text.Replace("&", "&&");              // « & » = mnémonique dans les menus
        }

        private static string NameOf(List<PowerScheme> schemes, Guid id)
        {
            foreach (PowerScheme s in schemes)
                if (s.Id == id) return s.Name;
            return "(aucun)";
        }

        // --- Libération des ressources ----------------------------------------
        protected override void Dispose(bool disposing)
        {
            if (!_disposed && disposing)
            {
                _disposed = true;
                _watcher.Dispose();
                _tray.Visible = false;
                _tray.Dispose();
                _menu.Dispose();
                ReleaseIcon();
            }
            base.Dispose(disposing);
        }
    }

    // -------------------------------------------------------------------------
    //  Point d'entrée
    // -------------------------------------------------------------------------
    internal static class Program
    {
        [DllImport("user32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool SetProcessDPIAware();

        [STAThread]
        private static void Main()
        {
            bool createdNew;
            using (var mutex = new Mutex(true, @"Local\PowerTray_SingleInstance", out createdNew))
            {
                if (!createdNew)
                    return;                              // une instance tourne déjà

                SetProcessDPIAware();                    // icône nette à 125 % / 150 %
                Application.EnableVisualStyles();
                Application.SetCompatibleTextRenderingDefault(false);

                using (var context = new TrayContext())
                    Application.Run(context);

                mutex.ReleaseMutex();                    // garde aussi le mutex en vie jusqu'ici
            }
        }
    }
}
