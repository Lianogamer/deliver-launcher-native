using Microsoft.Win32;
using System.Diagnostics;
using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;

namespace DeliverLauncherNative;

public partial class MainWindow : Window
{
    public record GameDef(string Id, string Name, string Tag, string Description, string ExeName, string CoverPath);
    public record ModRow(string Name, string Status, string Path, bool IsEnabled, bool IsFolder);
    public record BrowseRow(string Name, string Sub, string Right, string FullName);
    private static string CoverFor(string id) => System.IO.Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Assets", "covers", id + ".jpg");
    private List<GameDef> _games = null!;

    private Dictionary<string, string> _paths = new();
    private Dictionary<string, int> _launches = new();
    private bool _showBg = true;
    private string _lang = "en";
    private bool _autoDetect = true;
    private bool _showThumbs = true;
    private bool _themesColorOnly = false;
    private bool _seasonal = true;
    private bool _autoUpdate = true;
    private bool _shareStats = false;
    private bool _backupBeforeApply = true;
    private bool _keepVanilla = true;
    private bool _bepinexLog = false;
    private string _launchArgs = "";
    private bool _loadingSettings = false;
    private bool _sidebarCollapsed = false;
    private bool _darkTheme = true;
    private string ConfigPath => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "DeliverLauncherNative", "config.json");
    private string UiConfigPath => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "DeliverLauncherNative", "ui.json");

    public MainWindow()
    {
        InitializeComponent();
        StateChanged += (_, __) =>
        {
            if (RootBorder == null) return;
            RootBorder.CornerRadius = WindowState == WindowState.Maximized ? new CornerRadius(0) : new CornerRadius(12);
            RootBorder.BorderThickness = WindowState == WindowState.Maximized ? new Thickness(0) : new Thickness(1);
        };
        LoadConfig();
        _games = new()
        {
            new("lucky-shot","Lucky Shot","CO-OP HORROR","A tense co-op horror game. Work together, stay sharp, and survive.", "LuckyShot.exe", CoverFor("lucky-shot")),
            new("lucky-shot-vr","Lucky Shot VR","VR HORROR","The VR version of Lucky Shot. Same dread, way closer to your face.", "Lucky Shot VR.exe", CoverFor("lucky-shot-vr")),
            new("dodgy-deliveries","Dodgy Deliveries","CO-OP DELIVERY","A chaotic co-op delivery game about bad roads, worse decisions, and getting the package there anyway.", "DodgyDeliveries.exe", CoverFor("dodgy-deliveries")),
            new("ripstack","RIPSTACK","ROGUELIKE","A fast roguelike built around momentum, risk, and stacking power-ups.", "RIPSTACK.exe", CoverFor("ripstack")),
            new("the-5th-door","The 5th Door","PSYCH HORROR","A psychological horror experience focused on atmosphere, tension, and the unknown.", "The5thDoor.exe", CoverFor("the-5th-door")),
            new("web-scaping","Web Scaping","EXPERIMENT","A small web experiment / side project.", "WebScaping.exe", CoverFor("web-scaping")),
        };
        GamesList.ItemsSource = _games;
        GamesList.SelectedIndex = 0;
        ApplySidebarState();
        ApplyThemeIcon();
        ShowHome();
    }

    private GameDef Current => (GamesList.SelectedItem as GameDef) ?? _games[0];

    private void TitleBar_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (e.ClickCount == 2) { Max_Click(sender, e); return; }
        try { DragMove(); } catch { }
    }
    private void Min_Click(object sender, RoutedEventArgs e) => WindowState = WindowState.Minimized;
    private void Max_Click(object sender, RoutedEventArgs e) => WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;
    private void Close_Click(object sender, RoutedEventArgs e) => Close();

    private void HideAll()
    {
        HomeView.Visibility = Visibility.Collapsed;
        ModsView.Visibility = Visibility.Collapsed;
        SettingsView.Visibility = Visibility.Collapsed;
        PacksView.Visibility = Visibility.Collapsed;
        BrowseView.Visibility = Visibility.Collapsed;
        PlaceholderView.Visibility = Visibility.Collapsed;
    }
    private void ShowHome()
    {
        HideAll(); HomeView.Visibility = Visibility.Visible; SetNav("home");
    }
    private void ShowMods()
    {
        HideAll(); ModsView.Visibility = Visibility.Visible; SetNav("mods"); ScanMods_Click(this, new RoutedEventArgs());
    }
    private void ShowSettings()
    {
        HideAll(); SettingsView.Visibility = Visibility.Visible; SetNav("settings"); ConfigPathBox.Text = ConfigPath;
        SyncSettingsUi();
        RefreshBackups_Click(this, new RoutedEventArgs());
    }
    private void ShowPlaceholder(string title, string body)
    {
        HideAll(); PlaceholderView.Visibility = Visibility.Visible;
        PlaceholderTitle.Text = title; PlaceholderBody.Text = body;
    }
    private void SetNav(string key)
    {
        Brush active = (Brush)new System.Windows.Media.BrushConverter().ConvertFromString("#1C1C1F")!;
        Brush normal = System.Windows.Media.Brushes.Transparent;
        Brush activeFg = (Brush)new System.Windows.Media.BrushConverter().ConvertFromString("#F2F2F2")!;
        Brush normalFg = (Brush)new System.Windows.Media.BrushConverter().ConvertFromString("#A8A8AD")!;
        void Set(System.Windows.Controls.Button b, bool on) { b.Background = on ? active : normal; b.Foreground = on ? activeFg : normalFg; }
        Set(NavHome, key=="home"); Set(NavMods, key=="mods"); Set(NavBrowse, key=="browse"); Set(NavPacks, key=="packs"); Set(NavSettings, key=="settings");
    }

    private void NavHome_Click(object sender, RoutedEventArgs e) => ShowHome();
    private void NavMods_Click(object sender, RoutedEventArgs e) => ShowMods();
    private void NavBrowse_Click(object sender, RoutedEventArgs e) { HideAll(); BrowseView.Visibility = Visibility.Visible; SetNav("browse"); if (BrowseList.Items.Count == 0) _ = LoadBrowseAsync(); }
    private void NavPacks_Click(object sender, RoutedEventArgs e) { HideAll(); PacksView.Visibility = Visibility.Visible; SetNav("packs"); LoadPacks(); }
    private void NavSettings_Click(object sender, RoutedEventArgs e) => ShowSettings();

    private void LoadConfig()
    {
        try
        {
            if (File.Exists(ConfigPath))
                _paths = JsonSerializer.Deserialize<Dictionary<string,string>>(File.ReadAllText(ConfigPath)) ?? new();
            if (File.Exists(UiConfigPath))
            {
                var ui = JsonSerializer.Deserialize<Dictionary<string, System.Text.Json.JsonElement>>(File.ReadAllText(UiConfigPath)) ?? new();
                bool B(string k, bool d) => ui.TryGetValue(k, out var v) && (v.ValueKind==JsonValueKind.True || v.ValueKind==JsonValueKind.False) ? v.GetBoolean() : d;
                string S(string k, string d) => ui.TryGetValue(k, out var v) && v.ValueKind==JsonValueKind.String ? (v.GetString() ?? d) : d;
                _showBg = B("showBg", _showBg);
                _lang = S("lang", _lang);
                _autoDetect = B("autoDetect", _autoDetect);
                _showThumbs = B("showThumbs", _showThumbs);
                _themesColorOnly = B("themesColorOnly", _themesColorOnly);
                _seasonal = B("seasonal", _seasonal);
                _autoUpdate = B("autoUpdate", _autoUpdate);
                _shareStats = B("shareStats", _shareStats);
                _backupBeforeApply = B("backupBeforeApply", _backupBeforeApply);
                _keepVanilla = B("keepVanilla", _keepVanilla);
                _bepinexLog = B("bepinexLog", _bepinexLog);
                _launchArgs = S("launchArgs", _launchArgs);
                _sidebarCollapsed = B("sidebarCollapsed", _sidebarCollapsed);
                _darkTheme = B("darkTheme", _darkTheme);
                if (ui.TryGetValue("launches", out var l) && l.ValueKind==JsonValueKind.Object)
                    foreach (var p in l.EnumerateObject()) if (p.Value.TryGetInt32(out var n)) _launches[p.Name] = n;
            }
        }
        catch { _paths = new(); }
    }

    private void SaveConfig()
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(ConfigPath)!);
            File.WriteAllText(ConfigPath, JsonSerializer.Serialize(_paths, new JsonSerializerOptions { WriteIndented = true }));
            var ui = new Dictionary<string, object> {
                { "showBg", _showBg }, { "launches", _launches }, { "lang", _lang },
                { "autoDetect", _autoDetect }, { "showThumbs", _showThumbs }, { "themesColorOnly", _themesColorOnly },
                { "seasonal", _seasonal }, { "autoUpdate", _autoUpdate }, { "shareStats", _shareStats },
                { "backupBeforeApply", _backupBeforeApply }, { "keepVanilla", _keepVanilla }, { "bepinexLog", _bepinexLog },
                { "launchArgs", _launchArgs }, { "sidebarCollapsed", _sidebarCollapsed }, { "darkTheme", _darkTheme }
            };
            File.WriteAllText(UiConfigPath, JsonSerializer.Serialize(ui, new JsonSerializerOptions { WriteIndented = true }));
        }
        catch { }
    }

    private void CollapseBtn_Click(object sender, RoutedEventArgs e)
    {
        _sidebarCollapsed = !_sidebarCollapsed;
        ApplySidebarState();
        SaveConfig();
    }

    private void ApplySidebarState()
    {
        Sidebar.Width = _sidebarCollapsed ? 72 : 240;
        BrandText.Visibility = _sidebarCollapsed ? Visibility.Collapsed : Visibility.Visible;
        LibraryLabel.Visibility = _sidebarCollapsed ? Visibility.Collapsed : Visibility.Visible;
        FooterText.Visibility = _sidebarCollapsed ? Visibility.Collapsed : Visibility.Visible;
        NavHomeText.Visibility = _sidebarCollapsed ? Visibility.Collapsed : Visibility.Visible;
        NavModsText.Visibility = _sidebarCollapsed ? Visibility.Collapsed : Visibility.Visible;
        NavBrowseText.Visibility = _sidebarCollapsed ? Visibility.Collapsed : Visibility.Visible;
        NavPacksText.Visibility = _sidebarCollapsed ? Visibility.Collapsed : Visibility.Visible;
        NavSettingsText.Visibility = _sidebarCollapsed ? Visibility.Collapsed : Visibility.Visible;
        CollapseIcon.Text = _sidebarCollapsed ? "\xE76C" : "\xE76B";
        CollapseBtn.ToolTip = _sidebarCollapsed ? "Expand" : "Collapse";
    }

    private void ThemeBtn_Click(object sender, RoutedEventArgs e)
    {
        _darkTheme = !_darkTheme;
        ApplyThemeIcon();
        SaveConfig();
    }

    private void ApplyThemeIcon()
    {
        // Sun when dark (click to go light), moon when light (click to go dark) - swapped per request
        ThemeIcon.Text = _darkTheme ? "\xE708" : "\xE706"; // moon / sun
        ThemeBtn.ToolTip = _darkTheme ? "Dark mode" : "Light mode";
    }

    private void SyncSettingsUi()
    {
        _loadingSettings = true;
        if (LangCombo != null)
        {
            foreach (var item in LangCombo.Items.OfType<System.Windows.Controls.ComboBoxItem>())
                if ((item.Tag as string) == _lang) { LangCombo.SelectedItem = item; break; }
        }
        if (AutoDetectCheck != null) AutoDetectCheck.IsChecked = _autoDetect;
        if (ShowBgCheck != null) ShowBgCheck.IsChecked = _showBg;
        if (ShowThumbsCheck != null) ShowThumbsCheck.IsChecked = _showThumbs;
        if (ThemesColorOnlyCheck != null) ThemesColorOnlyCheck.IsChecked = _themesColorOnly;
        if (SeasonalCheck != null) SeasonalCheck.IsChecked = _seasonal;
        if (AutoUpdateCheck != null) AutoUpdateCheck.IsChecked = _autoUpdate;
        if (ShareStatsCheck != null) ShareStatsCheck.IsChecked = _shareStats;
        if (BackupBeforeApplyCheck != null) BackupBeforeApplyCheck.IsChecked = _backupBeforeApply;
        if (KeepVanillaCheck != null) KeepVanillaCheck.IsChecked = _keepVanilla;
        if (BepInExLogCheck != null) BepInExLogCheck.IsChecked = _bepinexLog;
        if (LaunchArgsBox != null) LaunchArgsBox.Text = _launchArgs;
        if (SettingsExeText != null) SettingsExeText.Text = string.IsNullOrWhiteSpace(PathBox.Text) ? "Selected game folder / exe." : PathBox.Text;
        if (StatsSummaryText != null) StatsSummaryText.Text = $"Launches: {_launches.Values.Sum()} | Games with paths: {_paths.Count} | Config: {ConfigPath}";
        _loadingSettings = false;
    }

    private void SettingToggled(object sender, RoutedEventArgs e)
    {
        if (_loadingSettings) return;
        _autoDetect = AutoDetectCheck?.IsChecked == true;
        _showThumbs = ShowThumbsCheck?.IsChecked == true;
        _themesColorOnly = ThemesColorOnlyCheck?.IsChecked == true;
        _seasonal = SeasonalCheck?.IsChecked == true;
        _autoUpdate = AutoUpdateCheck?.IsChecked == true;
        _shareStats = ShareStatsCheck?.IsChecked == true;
        _backupBeforeApply = BackupBeforeApplyCheck?.IsChecked == true;
        _keepVanilla = KeepVanillaCheck?.IsChecked == true;
        _bepinexLog = BepInExLogCheck?.IsChecked == true;
        SaveConfig();
    }

    private void LangCombo_Changed(object sender, System.Windows.Controls.SelectionChangedEventArgs e)
    {
        if (_loadingSettings) return;
        if (LangCombo.SelectedItem is System.Windows.Controls.ComboBoxItem item && item.Tag is string tag) { _lang = tag; SaveConfig(); }
    }

    private void LaunchArgsBox_TextChanged(object sender, System.Windows.Controls.TextChangedEventArgs e)
    {
        if (_loadingSettings) return;
        _launchArgs = LaunchArgsBox.Text ?? "";
        SaveConfig();
    }

    private void ShowBgCheck_Changed(object sender, RoutedEventArgs e)
    {
        if (_loadingSettings) { _showBg = ShowBgCheck.IsChecked == true; BgImage.Visibility = _showBg ? Visibility.Visible : Visibility.Collapsed; return; }
        _showBg = ShowBgCheck.IsChecked == true;
        BgImage.Visibility = _showBg ? Visibility.Visible : Visibility.Collapsed;
        SaveConfig();
    }

    private void UpdateCover(GameDef g)
    {
        try
        {
            var baseDir = AppDomain.CurrentDomain.BaseDirectory;
            var file = System.IO.Path.Combine(baseDir, "Assets", "covers", g.Id + ".jpg");
            if (File.Exists(file))
            {
                var img = new System.Windows.Media.Imaging.BitmapImage(new Uri(file, UriKind.Absolute));
                CoverImage.Source = img;
                BgImage.Source = img; BgImage.Visibility = _showBg ? Visibility.Visible : Visibility.Collapsed;
                HeroImage.Source = img;
            }
            else { CoverImage.Source = null; BgImage.Source = null; HeroImage.Source = null; }
        }
        catch { CoverImage.Source = null; BgImage.Source = null; HeroImage.Source = null; }
    }

    private void GamesList_SelectionChanged(object sender, System.Windows.Controls.SelectionChangedEventArgs e)
    {
        if (GamesList.SelectedItem is not GameDef g) return;
        GameTitle.Text = g.Name;
        GameTag.Text = g.Tag;
        GameDesc.Text = g.Description;
        _paths.TryGetValue(g.Id, out var pth);
        PathBox.Text = pth ?? "";
        StatusText.Text = string.IsNullOrWhiteSpace(pth) ? "No path set." : (File.Exists(pth) ? "Ready." : "Path set (file not found).");
        var root = !string.IsNullOrWhiteSpace(pth) ? (File.Exists(pth) ? (System.IO.Path.GetDirectoryName(pth) ?? "") : pth) : "";
        var bepinex = !string.IsNullOrWhiteSpace(root) && Directory.Exists(System.IO.Path.Combine(root, "BepInEx", "core"));
        BepStatusText.Text = string.IsNullOrWhiteSpace(root) ? "BepInEx: unknown" : (bepinex ? "BepInEx: installed" : "BepInEx: not installed");
        StatBep.Text = string.IsNullOrWhiteSpace(root) ? "—" : (bepinex ? "Yes" : "No");
        StatGame.Text = g.Name;
        _launches.TryGetValue(g.Id, out var lc);
        StatLaunches.Text = lc.ToString();
        var plugins = System.IO.Path.Combine(root, "BepInEx", "plugins");
        var modCount = 0;
        if (Directory.Exists(plugins)) { modCount += Directory.GetDirectories(plugins).Length; modCount += Directory.GetFiles(plugins, "*.dll*").Length; }
        StatMods.Text = modCount.ToString();
        UpdateCover(g);
    }

    private void Browse_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new OpenFileDialog { Title = "Select game exe", Filter = "Game exe (*.exe)|*.exe|All files (*.*)|*.*" };
        if (dlg.ShowDialog() == true)
        {
            PathBox.Text = dlg.FileName;
            _paths[Current.Id] = dlg.FileName;
            SaveConfig();
            StatusText.Text = "Saved: " + dlg.FileName;
        }
    }

    private void AutoDetect_Click(object sender, RoutedEventArgs e)
    {
        var current = PathBox.Text?.Trim();
        var dir = "";
        if (!string.IsNullOrWhiteSpace(current))
            dir = File.Exists(current) ? (Path.GetDirectoryName(current) ?? "") : current;
        if (string.IsNullOrWhiteSpace(dir) || !Directory.Exists(dir))
        {
            StatusText.Text = "Select a folder/exe first, then auto-detect.";
            return;
        }
        var candidate = Path.Combine(dir, Current.ExeName);
        if (File.Exists(candidate))
        {
            PathBox.Text = candidate;
            _paths[Current.Id] = candidate;
            SaveConfig();
            StatusText.Text = "Detected: " + candidate;
            return;
        }
        var exe = Directory.GetFiles(dir, "*.exe").FirstOrDefault(f => !f.Contains("UnityCrashHandler", StringComparison.OrdinalIgnoreCase));
        if (exe != null)
        {
            PathBox.Text = exe;
            _paths[Current.Id] = exe;
            SaveConfig();
            StatusText.Text = "Detected: " + exe;
        }
        else StatusText.Text = "No exe found in folder.";
    }

    private void OpenThunderstore_Click(object sender, RoutedEventArgs e)
    {
        var community = Current.Id switch { "lucky-shot" => "lucky-shot", "lucky-shot-vr" => "lucky-shot-vr", "dodgy-deliveries" => "dodgy-deliveries", "the-5th-door" => "the-5th-door", _ => Current.Id };
        var url = $"https://thunderstore.io/c/{community}/";
        try { Process.Start(new ProcessStartInfo { FileName = url, UseShellExecute = true }); } catch { }
    }

    private void OpenDiscord_Click(object sender, RoutedEventArgs e)
    {
        try { Process.Start(new ProcessStartInfo { FileName = "https://discord.com/invite/wWaQ2B8uBF", UseShellExecute = true }); } catch { }
    }

    private void OpenFolder_Click(object sender, RoutedEventArgs e)
    {
        var p = PathBox.Text?.Trim();
        var dir = File.Exists(p) ? Path.GetDirectoryName(p) : p;
        if (!string.IsNullOrWhiteSpace(dir) && Directory.Exists(dir))
            Process.Start(new ProcessStartInfo { FileName = dir, UseShellExecute = true });
        else StatusText.Text = "Folder not found.";
    }

    private async void InstallBepInEx_Click(object sender, RoutedEventArgs e)
    {
        var p = PathBox.Text?.Trim();
        var root = File.Exists(p) ? (System.IO.Path.GetDirectoryName(p) ?? "") : (p ?? "");
        if (string.IsNullOrWhiteSpace(root) || !Directory.Exists(root)) { ModsSub.Text = "Set game folder first."; return; }
        try
        {
            ModsSub.Text = "Downloading BepInEx...";
            using var http = new System.Net.Http.HttpClient();
            http.DefaultRequestHeaders.UserAgent.ParseAdd("DeliverLauncherNative/0.1");
            var url = "https://github.com/BepInEx/BepInEx/releases/download/v5.4.23.4/BepInEx_win_x64_5.4.23.4.zip";
            var bytes = await http.GetByteArrayAsync(url);
            var tmpZip = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "bepinex-" + Guid.NewGuid().ToString("n") + ".zip");
            await File.WriteAllBytesAsync(tmpZip, bytes);
            System.IO.Compression.ZipFile.ExtractToDirectory(tmpZip, root, true);
            try { File.Delete(tmpZip); } catch {}
            ModsSub.Text = "BepInEx installed to " + root;
            ScanMods_Click(sender, e);
        }
        catch (Exception ex) { ModsSub.Text = "BepInEx install failed: " + ex.Message; }
    }

    private void OpenPlugins_Click(object sender, RoutedEventArgs e)
    {
        var p = PathBox.Text?.Trim();
        var root = File.Exists(p) ? (System.IO.Path.GetDirectoryName(p) ?? "") : (p ?? "");
        var plugins = System.IO.Path.Combine(root, "BepInEx", "plugins");
        if (Directory.Exists(plugins)) Process.Start(new ProcessStartInfo { FileName = plugins, UseShellExecute = true });
        else StatusText.Text = "Plugins folder not found.";
    }
    private void OpenConfigFolder_Click(object sender, RoutedEventArgs e)
    {
        var dir = System.IO.Path.GetDirectoryName(ConfigPath)!;
        Directory.CreateDirectory(dir);
        Process.Start(new ProcessStartInfo { FileName = dir, UseShellExecute = true });
    }
    private void DeleteMod_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            var sel = ModsList.SelectedItem as string;
            if (string.IsNullOrWhiteSpace(sel)) { StatusText.Text = "Select a mod first."; return; }
            var p = PathBox.Text?.Trim();
            var root = File.Exists(p) ? (System.IO.Path.GetDirectoryName(p) ?? "") : (p ?? "");
            var plugins = System.IO.Path.Combine(root, "BepInEx", "plugins");
            if (!Directory.Exists(plugins)) return;
            foreach (var file in Directory.GetFiles(plugins, "*.*", SearchOption.AllDirectories))
            {
                var name = System.IO.Path.GetFileName(file);
                if (!sel.StartsWith(name) && !sel.StartsWith(System.IO.Path.GetFileNameWithoutExtension(name))) continue;
                File.Delete(file);
                ScanMods_Click(sender, e);
                StatusText.Text = "Deleted: " + name;
                return;
            }
            // maybe folder
            foreach (var dir in Directory.GetDirectories(plugins))
            {
                var name = System.IO.Path.GetFileName(dir);
                if (sel.StartsWith(name))
                {
                    Directory.Delete(dir, true);
                    ScanMods_Click(sender, e);
                    StatusText.Text = "Deleted: " + name;
                    return;
                }
            }
            StatusText.Text = "Could not delete selected item.";
        }
        catch (Exception ex) { StatusText.Text = "Delete failed: " + ex.Message; }
    }

    private void ToggleMod_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            if (ModsList.SelectedItem is not ModRow sel || string.IsNullOrWhiteSpace(sel.Path)) { StatusText.Text = "Select a mod first."; return; }
            if (sel.IsFolder)
            {
                // toggle first dll in folder
                var dll = Directory.GetFiles(sel.Path, "*.dll").FirstOrDefault() ?? Directory.GetFiles(sel.Path, "*.dll.disabled").FirstOrDefault();
                if (dll == null) { StatusText.Text = "No dll found in folder."; return; }
                TogglePath(dll);
            }
            else TogglePath(sel.Path);
            ScanMods_Click(sender, e);
            StatusText.Text = "Toggled: " + sel.Name;
        }
        catch (Exception ex) { StatusText.Text = "Toggle failed: " + ex.Message; }
    }
    private static void TogglePath(string path)
    {
        if (path.EndsWith(".dll.disabled", StringComparison.OrdinalIgnoreCase))
            File.Move(path, path.Substring(0, path.Length - ".disabled".Length));
        else if (path.EndsWith(".dll", StringComparison.OrdinalIgnoreCase))
            File.Move(path, path + ".disabled");
    }

    private void ScanMods_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            var p = PathBox.Text?.Trim();
            var root = File.Exists(p) ? (Path.GetDirectoryName(p) ?? "") : (p ?? "");
            var plugins = Path.Combine(root, "BepInEx", "plugins");
            var bepinex = Directory.Exists(Path.Combine(root, "BepInEx", "core"));
            if (string.IsNullOrWhiteSpace(root) || !Directory.Exists(root))
            {
                ModsList.ItemsSource = new[] { new ModRow("Kein Spielordner gesetzt.", "info", "", false, false) };
                ModsSub.Text = "Scannt BepInEx/plugins im ausgewählten Spielordner.";
                return;
            }
            var bepinexNote = bepinex ? "BepInEx: installed" : "BepInEx: not installed";
            if (!Directory.Exists(plugins))
            {
                ModsList.ItemsSource = new[] { new ModRow("Kein BepInEx/plugins Ordner gefunden.", "info", "", false, false) };
                ModsSub.Text = bepinexNote + " | " + plugins;
                return;
            }
            var items = new List<ModRow>();
            foreach (var dir in Directory.GetDirectories(plugins))
            {
                var name = Path.GetFileName(dir);
                var dlls = Directory.GetFiles(dir, "*.dll");
                var disabled = Directory.GetFiles(dir, "*.dll.disabled");
                var enabled = dlls.Length > 0;
                items.Add(new ModRow(name, enabled ? "Enabled" : "Disabled", dir, enabled, true));
            }
            foreach (var file in Directory.GetFiles(plugins, "*.dll*"))
            {
                var name = Path.GetFileName(file);
                var enabled = name.EndsWith(".dll", StringComparison.OrdinalIgnoreCase);
                items.Add(new ModRow(name, enabled ? "Enabled" : "Disabled", file, enabled, false));
            }
            if (items.Count == 0) items.Add(new ModRow("Keine Mods gefunden.", "info", "", false, false));
            ModsList.ItemsSource = items;
            ModsSub.Text = bepinexNote + " | " + items.Count + " items | " + plugins;
        }
        catch (Exception ex)
        {
            ModsList.ItemsSource = new[] { new ModRow("Scan failed: " + ex.Message, "error", "", false, false) };
        }
    }


    private record BrowsePkg(string FullName, string Name, string Owner, int Downloads, string DownloadUrl, string PackageUrl);
    private List<BrowsePkg> _browsePkgs = new();
    private List<BrowseRow> _browseRows = new();
    private async System.Threading.Tasks.Task LoadBrowseAsync()
    {
        try
        {
            BrowseSub.Text = "Loading Thunderstore...";
            using var http = new System.Net.Http.HttpClient();
            var community = Current.Id switch { "lucky-shot" => "lucky-shot", "lucky-shot-vr" => "lucky-shot-vr", "dodgy-deliveries" => "dodgy-deliveries", "the-5th-door" => "the-5th-door", _ => Current.Id };
            var url = $"https://thunderstore.io/c/{community}/api/v1/package/";
            var json = await http.GetStringAsync(url);
            using var doc = System.Text.Json.JsonDocument.Parse(json);
            var list = new List<BrowsePkg>();
            foreach (var pkg in doc.RootElement.EnumerateArray().Take(300))
            {
                var name = pkg.TryGetProperty("name", out var n) ? n.GetString() : null;
                var owner = pkg.TryGetProperty("owner", out var o) ? o.GetString() : null;
                var full = pkg.TryGetProperty("full_name", out var fn) ? fn.GetString() : $"{owner}-{name}";
                var downloads = pkg.TryGetProperty("downloads", out var d) && d.TryGetInt32(out var di) ? di : 0;
                var pkgUrl = pkg.TryGetProperty("package_url", out var pu) ? pu.GetString() : "";
                var dl = "";
                if (pkg.TryGetProperty("versions", out var vers) && vers.ValueKind==System.Text.Json.JsonValueKind.Array && vers.GetArrayLength()>0)
                {
                    var v0 = vers[0];
                    if (v0.TryGetProperty("download_url", out var du)) dl = du.GetString() ?? "";
                }
                if (!string.IsNullOrWhiteSpace(name)) list.Add(new BrowsePkg(full ?? $"{owner}-{name}", name!, owner ?? "", downloads, dl, pkgUrl ?? ""));
            }
            _browsePkgs = list;
            ApplyBrowseFilter();
            BrowseSub.Text = $"Thunderstore: {community} ({_browsePkgs.Count} shown)";
        }
        catch (Exception ex)
        {
            BrowseSub.Text = "Browse load failed (no community/API or network).";
            BrowseList.ItemsSource = new[] { new BrowseRow("Browse load failed", ex.Message, "", "") };
        }
    }
    private BrowsePkg? SelectedBrowsePkg()
    {
        if (BrowseList.SelectedItem is not BrowseRow sel) return null;
        return _browsePkgs.FirstOrDefault(x => x.FullName.Equals(sel.FullName, StringComparison.OrdinalIgnoreCase));
    }
    private void OpenBrowse_Click(object sender, RoutedEventArgs e)
    {
        var p = SelectedBrowsePkg();
        if (p == null) return;
        var url = !string.IsNullOrWhiteSpace(p.PackageUrl) ? p.PackageUrl : $"https://thunderstore.io/c/{Current.Id}/p/{p.Owner}/{p.Name}/";
        try { Process.Start(new ProcessStartInfo { FileName = url, UseShellExecute = true }); } catch { }
    }
    private async void InstallBrowse_Click(object sender, RoutedEventArgs e)
    {
        var p = SelectedBrowsePkg();
        if (p == null) { StatusText.Text = "Select a mod first."; return; }
        if (string.IsNullOrWhiteSpace(p.DownloadUrl)) { StatusText.Text = "No download URL."; return; }
        var root = File.Exists(PathBox.Text?.Trim()) ? (System.IO.Path.GetDirectoryName(PathBox.Text.Trim()) ?? "") : (PathBox.Text?.Trim() ?? "");
        if (string.IsNullOrWhiteSpace(root) || !Directory.Exists(root)) { StatusText.Text = "Set game folder first."; return; }
        try
        {
            BrowseSub.Text = "Installing " + p.Name + "...";
            using var http = new System.Net.Http.HttpClient();
            var bytes = await http.GetByteArrayAsync(p.DownloadUrl);
            var tmpZip = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "dl-" + Guid.NewGuid().ToString("n") + ".zip");
            await File.WriteAllBytesAsync(tmpZip, bytes);
            var tmpDir = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "dl-" + Guid.NewGuid().ToString("n"));
            System.IO.Compression.ZipFile.ExtractToDirectory(tmpZip, tmpDir);
            var plugins = System.IO.Path.Combine(root, "BepInEx", "plugins", p.FullName);
            Directory.CreateDirectory(plugins);
            // copy dlls (and everything) into plugin folder
            foreach (var file in Directory.GetFiles(tmpDir, "*.*", SearchOption.AllDirectories))
            {
                var rel = System.IO.Path.GetRelativePath(tmpDir, file);
                // prefer BepInEx/plugins content if present
                var dest = System.IO.Path.Combine(plugins, System.IO.Path.GetFileName(file));
                if (file.EndsWith(".dll", StringComparison.OrdinalIgnoreCase) || file.EndsWith(".cfg", StringComparison.OrdinalIgnoreCase) || file.EndsWith(".json", StringComparison.OrdinalIgnoreCase) || file.EndsWith(".png", StringComparison.OrdinalIgnoreCase))
                {
                    File.Copy(file, dest, true);
                }
            }
            // fallback: if nothing copied, copy all
            if (!Directory.GetFiles(plugins).Any())
            {
                foreach (var file in Directory.GetFiles(tmpDir, "*.*", SearchOption.AllDirectories))
                    File.Copy(file, System.IO.Path.Combine(plugins, System.IO.Path.GetFileName(file)), true);
            }
            try { File.Delete(tmpZip); Directory.Delete(tmpDir, true); } catch {}
            BrowseSub.Text = "Installed: " + p.FullName;
            StatusText.Text = "Installed: " + p.FullName;
        }
        catch (Exception ex) { BrowseSub.Text = "Install failed: " + ex.Message; }
    }
    private void LoadBrowse_Click(object sender, RoutedEventArgs e) => _ = LoadBrowseAsync();
    private void BrowseSearch_TextChanged(object sender, System.Windows.Controls.TextChangedEventArgs e) => ApplyBrowseFilter();
    private void ApplyBrowseFilter()
    {
        var q = BrowseSearch.Text?.Trim() ?? "";
        IEnumerable<BrowsePkg> items = _browsePkgs;
        if (!string.IsNullOrWhiteSpace(q)) items = items.Where(x => x.FullName.Contains(q, StringComparison.OrdinalIgnoreCase) || x.Name.Contains(q, StringComparison.OrdinalIgnoreCase) || x.Owner.Contains(q, StringComparison.OrdinalIgnoreCase));
        _browseRows = items.Take(200).Select(x => new BrowseRow(x.Name, x.Owner, x.Downloads + " downloads", x.FullName)).ToList();
        BrowseList.ItemsSource = _browseRows;
    }

    private string PacksConfigPath => System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "DeliverLauncherNative", "packs.json");
    private void LoadPacks()
    {
        try {
            if (!File.Exists(PacksConfigPath)) { PacksList.ItemsSource = new[] { "No packs yet." }; return; }
            var packs = System.Text.Json.JsonSerializer.Deserialize<List<string>>(File.ReadAllText(PacksConfigPath)) ?? new List<string>();
            PacksList.ItemsSource = packs.Count==0 ? new[] { "No packs yet." } : packs;
        } catch { PacksList.ItemsSource = new[] { "Could not load packs." }; }
    }
    private void RefreshBackups_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            var p = PathBox.Text?.Trim();
            var root = File.Exists(p) ? (System.IO.Path.GetDirectoryName(p) ?? "") : (p ?? "");
            var dir = System.IO.Path.Combine(root, "BepInEx", "backups");
            if (!Directory.Exists(dir)) { BackupsList.ItemsSource = new[] { "No backups." }; return; }
            var items = Directory.GetFiles(dir).Select(f => System.IO.Path.GetFileName(f)).OrderByDescending(x=>x).ToList();
            BackupsList.ItemsSource = items.Count == 0 ? new[] { "No backups." } : items;
        }
        catch (Exception ex) { BackupsList.ItemsSource = new[] { "Backup list failed: " + ex.Message }; }
    }

    private void CreateBackup_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            var p = PathBox.Text?.Trim();
            var root = File.Exists(p) ? (System.IO.Path.GetDirectoryName(p) ?? "") : (p ?? "");
            var plugins = System.IO.Path.Combine(root, "BepInEx", "plugins");
            if (!Directory.Exists(plugins)) { StatusText.Text = "No plugins folder to backup."; return; }
            var dir = System.IO.Path.Combine(root, "BepInEx", "backups");
            Directory.CreateDirectory(dir);
            var name = $"backup-{DateTime.Now:yyyyMMdd-HHmmss}.zip";
            var zip = System.IO.Path.Combine(dir, name);
            if (File.Exists(zip)) File.Delete(zip);
            System.IO.Compression.ZipFile.CreateFromDirectory(plugins, zip);
            StatusText.Text = "Backup created: " + name;
            RefreshBackups_Click(sender, e);
        }
        catch (Exception ex) { StatusText.Text = "Backup failed: " + ex.Message; }
    }

    private void ResetGame_Click(object sender, RoutedEventArgs e)
    {
        var id = Current.Id;
        if (_paths.ContainsKey(id)) _paths.Remove(id);
        SaveConfig();
        PathBox.Text = "";
        StatusText.Text = "Reset saved path for " + Current.Name;
        SyncSettingsUi();
    }

    private void CreatePack_Click(object sender, RoutedEventArgs e)
    {
        var name = (NewPackName.Text ?? "").Trim();
        if (string.IsNullOrWhiteSpace(name)) return;
        List<string> packs = new();
        try { if (File.Exists(PacksConfigPath)) packs = System.Text.Json.JsonSerializer.Deserialize<List<string>>(File.ReadAllText(PacksConfigPath)) ?? new(); } catch {}
        var entry = $"{Current.Name}: {name}";
        if (!packs.Contains(entry)) packs.Add(entry);
        Directory.CreateDirectory(System.IO.Path.GetDirectoryName(PacksConfigPath)!);
        File.WriteAllText(PacksConfigPath, System.Text.Json.JsonSerializer.Serialize(packs, new System.Text.Json.JsonSerializerOptions{ WriteIndented=true }));
        NewPackName.Text = "";
        LoadPacks();
    }
    private void Play_Click(object sender, RoutedEventArgs e)
    {
        var path = PathBox.Text?.Trim();
        if (string.IsNullOrWhiteSpace(path) || !File.Exists(path))
        {
            StatusText.Text = "Bitte eine gültige .exe auswählen.";
            return;
        }
        try
        {
            var psi = new ProcessStartInfo { FileName = path, WorkingDirectory = Path.GetDirectoryName(path) ?? "", UseShellExecute = true };
            if (!string.IsNullOrWhiteSpace(_launchArgs)) psi.Arguments = _launchArgs;
            Process.Start(psi);
            _paths[Current.Id] = path;
            _launches[Current.Id] = (_launches.TryGetValue(Current.Id, out var lc) ? lc : 0) + 1;
            StatLaunches.Text = _launches[Current.Id].ToString();
            SaveConfig();
            StatusText.Text = "Started: " + Path.GetFileName(path);
        }
        catch (Exception ex)
        {
            StatusText.Text = "Start failed: " + ex.Message;
        }
    }
}
