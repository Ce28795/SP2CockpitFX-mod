using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Reflection;
using System.Text.RegularExpressions;
using System.Windows.Forms;
using Microsoft.Win32;

public class InstallerForm : Form
{
    private ComboBox _games;
    private Label _status;
    private Button _install;
    private Button _uninstall;
    private Button _play;

    public InstallerForm()
    {
        Text = "SP2 Cockpit FX 安装器";
        Width = 640;
        Height = 300;
        StartPosition = FormStartPosition.CenterScreen;
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = false;

        Label title = new Label();
        title.Text = "SP2 Cockpit FX - SimplePlanes 2 座舱效果插件";
        title.Font = new System.Drawing.Font(title.Font.FontFamily, 12f, System.Drawing.FontStyle.Bold);
        title.Left = 16; title.Top = 12; title.Width = 600; title.Height = 24;
        Controls.Add(title);

        Label hint = new Label();
        hint.Text = "选择 SimplePlanes 2 游戏目录（默认自动检测），然后点“安装”。需要已安装 BepInEx 5。";
        hint.Left = 16; hint.Top = 44; hint.Width = 600; hint.Height = 36;
        Controls.Add(hint);

        _games = new ComboBox();
        _games.DropDownStyle = ComboBoxStyle.DropDown;
        _games.Left = 16; _games.Top = 90; _games.Width = 500;
        Controls.Add(_games);

        Button browse = new Button();
        browse.Text = "浏览...";
        browse.Left = 524; browse.Top = 88; browse.Width = 84;
        browse.Click += delegate { BrowseFolder(); };
        Controls.Add(browse);

        _install = new Button();
        _install.Text = "安装";
        _install.Left = 16; _install.Top = 136; _install.Width = 140; _install.Height = 34;
        _install.Click += delegate { InstallPlugin(); };
        Controls.Add(_install);

        _uninstall = new Button();
        _uninstall.Text = "卸载";
        _uninstall.Left = 168; _uninstall.Top = 136; _uninstall.Width = 140; _uninstall.Height = 34;
        _uninstall.Click += delegate { UninstallPlugin(); };
        Controls.Add(_uninstall);

        _play = new Button();
        _play.Text = "启动游戏";
        _play.Left = 320; _play.Top = 136; _play.Width = 140; _play.Height = 34;
        _play.Click += delegate { PlayGame(); };
        Controls.Add(_play);

        _status = new Label();
        _status.Left = 16; _status.Top = 186; _status.Width = 590; _status.Height = 60;
        Controls.Add(_status);

        List<string> found = DetectGames();
        foreach (string g in found)
        {
            _games.Items.Add(g);
        }
        if (_games.Items.Count > 0)
        {
            _games.SelectedIndex = 0;
            SetStatus("已自动找到游戏目录：" + _games.Items[0].ToString(), false);
        }
        else
        {
            SetStatus("没有自动找到 SimplePlanes 2，请点“浏览...”选择游戏目录。", true);
        }
    }

    private void SetStatus(string text, bool error)
    {
        _status.Text = text;
        _status.ForeColor = error ? System.Drawing.Color.Firebrick : System.Drawing.Color.DarkGreen;
    }

    private void BrowseFolder()
    {
        FolderBrowserDialog dialog = new FolderBrowserDialog();
        dialog.Description = "选择 SimplePlanes 2 安装目录（包含 SimplePlanes 2.exe）";
        if (dialog.ShowDialog() == DialogResult.OK)
        {
            if (File.Exists(Path.Combine(dialog.SelectedPath, "SimplePlanes 2.exe")))
            {
                _games.Text = dialog.SelectedPath;
                SetStatus("已选择游戏目录。", false);
            }
            else
            {
                MessageBox.Show("这个目录里没有 SimplePlanes 2.exe，请选择正确的游戏目录。", "路径不对", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
        }
    }

    private string GameDir()
    {
        string dir = (_games.Text ?? "").Trim().TrimEnd('\\', '/');
        if (dir.Length == 0) return dir;
        if (File.Exists(Path.Combine(dir, "SimplePlanes 2.exe"))) return dir;
        string lower = dir.ToLowerInvariant();
        if (lower.EndsWith("\\bepinex\\plugins") || lower.EndsWith("/bepinex/plugins"))
        {
            DirectoryInfo bep = Directory.GetParent(dir);
            DirectoryInfo root = ((bep != null) ? bep.Parent : null);
            if (root != null && File.Exists(Path.Combine(root.FullName, "SimplePlanes 2.exe"))) return root.FullName;
        }
        if (lower.EndsWith("\\bepinex") || lower.EndsWith("/bepinex"))
        {
            DirectoryInfo root = Directory.GetParent(dir);
            if (root != null && File.Exists(Path.Combine(root.FullName, "SimplePlanes 2.exe"))) return root.FullName;
        }
        return dir;
    }

    private void InstallPlugin()
    {
        string game = GameDir();
        if (game.Length == 0 || !File.Exists(Path.Combine(game, "SimplePlanes 2.exe")))
        {
            MessageBox.Show("请先选择正确的游戏目录（包含 SimplePlanes 2.exe）。", "提示", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }
        string core = Path.Combine(game, "BepInEx\\core\\BepInEx.dll");
        if (!File.Exists(core))
        {
            if (!InstallBepInEx(game))
            {
                return;
            }
        }
        try
        {
            string pluginDir = Path.Combine(game, "BepInEx\\plugins\\SP2CockpitFX");
            Directory.CreateDirectory(pluginDir);
            string target = Path.Combine(pluginDir, "SP2CockpitFX.dll");
            if (File.Exists(target))
            {
                string backup = target + ".bak-" + DateTime.Now.ToString("yyyyMMdd-HHmmss");
                File.Copy(target, backup, true);
            }
            Stream stream = Assembly.GetExecutingAssembly().GetManifestResourceStream("SP2CockpitFX.dll");
            if (stream == null)
            {
                MessageBox.Show("安装器内缺少插件 DLL，安装包可能损坏。", "错误", MessageBoxButtons.OK, MessageBoxIcon.Error);
                return;
            }
            using (FileStream file = new FileStream(target, FileMode.Create, FileAccess.Write))
            {
                byte[] buffer = new byte[81920];
                int read;
                while ((read = stream.Read(buffer, 0, buffer.Length)) > 0)
                {
                    file.Write(buffer, 0, read);
                }
            }
            stream.Close();
            SetStatus("安装完成：" + target, false);
            MessageBox.Show("安装完成！\n\n插件位置：\n" + target + "\n\n启动游戏后打开 Gravy Mod Menu 的「座舱效果」页面调整。", "安装成功", MessageBoxButtons.OK, MessageBoxIcon.Information);
        }
        catch (Exception ex)
        {
            SetStatus("安装失败：" + ex.Message, true);
            MessageBox.Show("安装失败：\n" + ex.Message, "错误", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }

    private bool InstallBepInEx(string game)
    {
        try
        {
            Stream stream = Assembly.GetExecutingAssembly().GetManifestResourceStream("BepInEx_win_x64_5.4.23.6.zip");
            if (stream == null)
            {
                MessageBox.Show("安装器内没有内置 BepInEx 5，请手动安装 BepInEx 5.4.23.6 (x64) 后再试。", "缺少 BepInEx", MessageBoxButtons.OK, MessageBoxIcon.Error);
                return false;
            }
            SetStatus("未检测到 BepInEx 5，正在自动安装 5.4.23.6 x64...", false);
            string root = Path.GetFullPath(game).TrimEnd('\\') + "\\";
            using (ZipArchive archive = new ZipArchive(stream, ZipArchiveMode.Read))
            {
                foreach (ZipArchiveEntry entry in archive.Entries)
                {
                    string dest = Path.GetFullPath(Path.Combine(game, entry.FullName));
                    if (!dest.StartsWith(root, StringComparison.OrdinalIgnoreCase)) continue;
                    if (string.IsNullOrEmpty(entry.Name))
                    {
                        Directory.CreateDirectory(dest);
                        continue;
                    }
                    Directory.CreateDirectory(Path.GetDirectoryName(dest));
                    entry.ExtractToFile(dest, true);
                }
            }
            stream.Close();
            if (!File.Exists(Path.Combine(game, "BepInEx\\core\\BepInEx.dll")))
            {
                MessageBox.Show("BepInEx 自动安装失败：核心文件没有解压出来。", "BepInEx 安装失败", MessageBoxButtons.OK, MessageBoxIcon.Error);
                return false;
            }
            SetStatus("BepInEx 5.4.23.6 自动安装完成，继续安装插件。", false);
            return true;
        }
        catch (Exception ex)
        {
            SetStatus("BepInEx 自动安装失败：" + ex.Message, true);
            MessageBox.Show("BepInEx 自动安装失败：\n" + ex.Message, "错误", MessageBoxButtons.OK, MessageBoxIcon.Error);
            return false;
        }
    }

    private void UninstallPlugin()
    {
        string game = GameDir();
        if (game.Length == 0)
        {
            MessageBox.Show("请先选择游戏目录。", "提示", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }
        string pluginDir = Path.Combine(game, "BepInEx\\plugins\\SP2CockpitFX");
        if (!Directory.Exists(pluginDir))
        {
            MessageBox.Show("没有找到已安装的 SP2 Cockpit FX。", "提示", MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }
        if (MessageBox.Show("确定要删除已安装的 SP2 Cockpit FX 吗？", "确认卸载", MessageBoxButtons.YesNo, MessageBoxIcon.Question) == DialogResult.Yes)
        {
            try
            {
                Directory.Delete(pluginDir, true);
                SetStatus("已卸载。", false);
            }
            catch (Exception ex)
            {
                MessageBox.Show("卸载失败：\n" + ex.Message, "错误", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }
    }

    private void PlayGame()
    {
        string game = GameDir();
        string exe = Path.Combine(game, "SimplePlanes 2.exe");
        if (File.Exists(exe))
        {
            Process.Start(new ProcessStartInfo(exe) { WorkingDirectory = game });
        }
        else
        {
            MessageBox.Show("找不到 SimplePlanes 2.exe。", "提示", MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
    }

    private static List<string> DetectGames()
    {
        List<string> candidates = new List<string>();
        string[] keys = new string[] {
            @"HKEY_CURRENT_USER\Software\Valve\Steam",
            @"HKEY_LOCAL_MACHINE\SOFTWARE\WOW6432Node\Valve\Steam",
            @"HKEY_LOCAL_MACHINE\SOFTWARE\Valve\Steam"
        };
        foreach (string key in keys)
        {
            try
            {
                object value = Registry.GetValue(key, "SteamPath", null);
                if (value != null) candidates.Add(value.ToString());
            }
            catch { }
        }
        string programFilesX86 = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86);
        string programFiles = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);
        if (!string.IsNullOrEmpty(programFilesX86)) candidates.Add(Path.Combine(programFilesX86, "Steam"));
        if (!string.IsNullOrEmpty(programFiles)) candidates.Add(Path.Combine(programFiles, "Steam"));

        List<string> result = new List<string>();
        Dictionary<string, bool> seen = new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);
        foreach (string steam in candidates)
        {
            if (string.IsNullOrEmpty(steam)) continue;
            string steamPath = steam.Replace('/', '\\').TrimEnd('\\');
            if (!Directory.Exists(steamPath)) continue;
            AddIfValid(result, seen, Path.Combine(steamPath, @"steamapps\common\SimplePlanes 2"));
            string vdf = Path.Combine(steamPath, @"steamapps\libraryfolders.vdf");
            if (File.Exists(vdf))
            {
                try
                {
                    string text = File.ReadAllText(vdf);
                    foreach (Match match in Regex.Matches(text, "\"path\"\\s+\"([^\"]+)\""))
                    {
                        string lib = match.Groups[1].Value.Replace("\\\\", "\\").Replace('/', '\\').TrimEnd('\\');
                        AddIfValid(result, seen, Path.Combine(lib, @"steamapps\common\SimplePlanes 2"));
                    }
                }
                catch { }
            }
        }
        foreach (DriveInfo drive in DriveInfo.GetDrives())
        {
            if (drive.DriveType != DriveType.Fixed) continue;
            try
            {
                string root = drive.RootDirectory.FullName;
                string[] libraryRoots = new string[] {
                    Path.Combine(root, "Steam"),
                    Path.Combine(root, "SteamLibrary"),
                    Path.Combine(root, "Games", "Steam"),
                    Path.Combine(root, "Program Files (x86)", "Steam"),
                    Path.Combine(root, "Program Files", "Steam")
                };
                foreach (string lib in libraryRoots)
                {
                    if (!Directory.Exists(lib)) continue;
                    AddIfValid(result, seen, Path.Combine(lib, @"steamapps\common\SimplePlanes 2"));
                    try
                    {
                        string manifest = Path.Combine(lib, @"steamapps\appmanifest_2840470.acf");
                        if (File.Exists(manifest))
                        {
                            Match m = Regex.Match(File.ReadAllText(manifest), "\"installdir\"\\s+\"([^\"]+)\"");
                            if (m.Success)
                            {
                                AddIfValid(result, seen, Path.Combine(lib, "steamapps", "common", m.Groups[1].Value));
                            }
                        }
                    }
                    catch { }
                }
                AddIfValid(result, seen, Path.Combine(root, "SimplePlanes 2"));
            }
            catch { }
        }
        return result;
    }

    private static void AddIfValid(List<string> list, Dictionary<string, bool> seen, string path)
    {
        if (!File.Exists(Path.Combine(path, "SimplePlanes 2.exe"))) return;
        string key = path.ToLowerInvariant();
        if (seen.ContainsKey(key)) return;
        seen[key] = true;
        list.Add(path);
    }
}

public static class Program
{
    [STAThread]
    public static void Main()
    {
        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);
        Application.Run(new InstallerForm());
    }
}
