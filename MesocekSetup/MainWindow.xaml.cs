using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Security.Principal;
using System.Windows;
using Microsoft.Win32;

namespace MesocekSetup;

public partial class MainWindow : Window
{
    private const string UninstRegPath = @"Software\Microsoft\Windows\CurrentVersion\Uninstall\MesocekLauncher";
    private int _step = 1;
    private bool _isUninstallMode;
    private string _uninstallTargetDir = "";

    public MainWindow()
    {
        InitializeComponent();

        var args = Environment.GetCommandLineArgs();
        for (int i = 1; i < args.Length; i++)
        {
            if (args[i].Equals("--uninstall", StringComparison.OrdinalIgnoreCase))
            {
                _isUninstallMode = true;
                _uninstallTargetDir = i + 1 < args.Length ? args[i + 1] : AppDomain.CurrentDomain.BaseDirectory;
            }
        }

        Loaded += OnSetupLoaded;
    }

    private void OnSetupLoaded(object sender, RoutedEventArgs e)
    {
        if (_isUninstallMode)
        {
            Title = "Удаление — mesocek Launcher";
            TxtSubHeader.Text = "Мастер удаления mesocek Launcher";
            ChkLaunchAfter.Visibility = Visibility.Collapsed;
            ChkLaunchAfter.IsChecked = false;
            _ = RunUninstallAsync();
            return;
        }

        SetDefaultPathForScope();
        ShowStep(1);
    }

    private void OnScopeChanged(object sender, RoutedEventArgs e)
    {
        if (IsLoaded) SetDefaultPathForScope();
    }

    private void SetDefaultPathForScope()
    {
        bool allUsers = RadAllUsers.IsChecked == true;
        string root = allUsers
            ? Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles)
            : Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        if (!allUsers) root = Path.Combine(root, "Programs");
        TxtInstallDir.Text = Path.Combine(root, "mesocek Launcher");
        UpdateDiskLabel();
    }

    private void UpdateDiskLabel()
    {
        try
        {
            string? driveRoot = Path.GetPathRoot(TxtInstallDir.Text);
            if (!string.IsNullOrEmpty(driveRoot))
            {
                var di = new DriveInfo(driveRoot);
                double freeGb = di.AvailableFreeSpace / 1073741824.0;
                TxtDiskInfo.Text = $"Требуется: ~185 МБ · Свободно на диске {driveRoot}: {freeGb:0.0} ГБ";
                return;
            }
        }
        catch { }
        TxtDiskInfo.Text = "Требуется на диске: ~185 МБ";
    }

    private void OnBrowseDir(object sender, RoutedEventArgs e)
    {
        var dlg = new Microsoft.Win32.OpenFolderDialog
        {
            Title = "Выберите папку для установки mesocek Launcher",
            InitialDirectory = Directory.Exists(TxtInstallDir.Text)
                ? TxtInstallDir.Text
                : Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData)
        };
        if (dlg.ShowDialog(this) == true)
        {
            string chosen = dlg.FolderName;
            if (!chosen.EndsWith("mesocek Launcher", StringComparison.OrdinalIgnoreCase))
                chosen = Path.Combine(chosen, "mesocek Launcher");
            TxtInstallDir.Text = chosen;
            UpdateDiskLabel();
        }
    }

    private void ShowStep(int step)
    {
        _step = step;
        Page1.Visibility = step == 1 ? Visibility.Visible : Visibility.Collapsed;
        Page2.Visibility = step == 2 ? Visibility.Visible : Visibility.Collapsed;
        Page3.Visibility = step == 3 ? Visibility.Visible : Visibility.Collapsed;
        Page4.Visibility = step == 4 ? Visibility.Visible : Visibility.Collapsed;

        BtnBack.Visibility = step == 2 ? Visibility.Visible : Visibility.Collapsed;
        BtnCancel.IsEnabled = step < 4;
        BtnNext.IsEnabled = step != 3;
        BtnNext.Content = step switch
        {
            1 => "Далее →",
            2 => "Установить",
            4 => "Готово",
            _ => "Установка..."
        };
    }

    private void OnBack(object sender, RoutedEventArgs e)
    {
        if (_step == 2) ShowStep(1);
    }

    private void OnNext(object sender, RoutedEventArgs e)
    {
        if (_step == 1)
        {
            ShowStep(2);
        }
        else if (_step == 2)
        {
            string dir = TxtInstallDir.Text.Trim();
            if (string.IsNullOrWhiteSpace(dir))
            {
                MessageBox.Show("Укажите корректный путь установки.", "Установка", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }
            if (RadAllUsers.IsChecked == true && !IsAdmin())
            {
                var ans = MessageBox.Show(
                    "Установка для всех пользователей в Program Files требует прав администратора. Перезапустить установщик от имени администратора?",
                    "Требуются права администратора", MessageBoxButton.YesNo, MessageBoxImage.Question);
                if (ans == MessageBoxResult.Yes)
                {
                    try
                    {
                        string? self = Environment.ProcessPath;
                        if (!string.IsNullOrEmpty(self))
                        {
                            Process.Start(new ProcessStartInfo(self) { UseShellExecute = true, Verb = "runas" });
                            Application.Current.Shutdown();
                            return;
                        }
                    }
                    catch { }
                }
                return;
            }
            _ = RunInstallAsync(dir, ChkDesktopShortcut.IsChecked == true, ChkStartMenuShortcut.IsChecked == true);
        }
        else if (_step == 4)
        {
            if (ChkLaunchAfter.IsChecked == true)
            {
                string exe = Path.Combine(TxtInstallDir.Text.Trim(), "SampLauncher.exe");
                if (File.Exists(exe))
                {
                    Process.Start(new ProcessStartInfo(exe)
                    {
                        WorkingDirectory = Path.GetDirectoryName(exe),
                        UseShellExecute = true
                    });
                }
            }
            Close();
        }
    }

    private void OnCancel(object sender, RoutedEventArgs e) => Close();

    private static bool IsAdmin()
    {
        using var id = WindowsIdentity.GetCurrent();
        return new WindowsPrincipal(id).IsInRole(WindowsBuiltInRole.Administrator);
    }

    private async Task RunInstallAsync(string targetDir, bool desktopShortcut, bool startMenuShortcut)
    {
        ShowStep(3);
        try
        {
            TxtInstallPhase.Text = "Закрытие запущенных копий лаунчера...";
            PbInstall.Value = 12;
            TxtInstallLog.Text = $"Папка установки: {targetDir}";
            await Task.Delay(150);

            foreach (var old in Process.GetProcessesByName("SampLauncher"))
            {
                try { old.Kill(); old.WaitForExit(1500); } catch { }
            }

            Directory.CreateDirectory(targetDir);

            TxtInstallPhase.Text = "Распаковка mesocek Launcher (v0.5.0)...";
            PbInstall.Value = 45;
            await Task.Run(() =>
            {
                var asm = Assembly.GetExecutingAssembly();
                string? resName = asm.GetManifestResourceNames().FirstOrDefault(n => n.EndsWith("payload.zip", StringComparison.OrdinalIgnoreCase));
                if (string.IsNullOrEmpty(resName))
                    throw new InvalidOperationException("Встроенный архив payload.zip не найден.");

                using var resStream = asm.GetManifestResourceStream(resName)!;
                using var zip = new ZipArchive(resStream, ZipArchiveMode.Read);
                zip.ExtractToDirectory(targetDir, overwriteFiles: true);

                // Copy self as uninstaller
                string? selfPath = Environment.ProcessPath;
                if (!string.IsNullOrEmpty(selfPath) && File.Exists(selfPath))
                    File.Copy(selfPath, Path.Combine(targetDir, "MesocekUninstall.exe"), overwrite: true);
            });

            string installedExe = Path.Combine(targetDir, "SampLauncher.exe");
            string uninstallExe = Path.Combine(targetDir, "MesocekUninstall.exe");

            TxtInstallPhase.Text = "Создание ярлыков...";
            PbInstall.Value = 75;
            await Task.Delay(120);

            if (desktopShortcut)
            {
                string desk = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
                CreateShortcut(Path.Combine(desk, "mesocek Launcher.lnk"), installedExe, targetDir, "mesocek Launcher (v0.5.0)");
            }
            if (startMenuShortcut)
            {
                string sm = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Programs), "mesocek Launcher");
                Directory.CreateDirectory(sm);
                CreateShortcut(Path.Combine(sm, "mesocek Launcher.lnk"), installedExe, targetDir, "mesocek Launcher (v0.5.0)");
                CreateShortcut(Path.Combine(sm, "Удалить mesocek Launcher.lnk"), uninstallExe, targetDir, "Удалить mesocek Launcher", $"--uninstall \"{targetDir}\"");
            }

            TxtInstallPhase.Text = "Регистрация в Windows...";
            PbInstall.Value = 92;
            using (var rk = Registry.CurrentUser.CreateSubKey(UninstRegPath))
            {
                rk.SetValue("DisplayName", "mesocek Launcher (v0.5.0)");
                rk.SetValue("DisplayVersion", "0.5.0");
                rk.SetValue("Publisher", "Mesochek");
                rk.SetValue("DisplayIcon", $"{installedExe},0");
                rk.SetValue("InstallLocation", targetDir);
                rk.SetValue("UninstallString", $"\"{uninstallExe}\" --uninstall \"{targetDir}\"");
                rk.SetValue("NoModify", 1, RegistryValueKind.DWord);
                rk.SetValue("NoRepair", 1, RegistryValueKind.DWord);
            }

            PbInstall.Value = 100;
            TxtFinishSummary.Text = $"mesocek Launcher установлен в:\n{targetDir}\n\nПри первом запуске откроется короткий мастер: он спросит ваш ник, папку с GTA SA и стиль лаунчера.";
            ShowStep(4);
        }
        catch (Exception ex)
        {
            MessageBox.Show($"Ошибка установки:\n{ex.Message}", "Ошибка", MessageBoxButton.OK, MessageBoxImage.Error);
            ShowStep(2);
        }
    }

    private async Task RunUninstallAsync()
    {
        ShowStep(3);
        TxtInstallPhase.Text = "Удаление mesocek Launcher...";
        PbInstall.Value = 30;
        await Task.Delay(250);

        foreach (var proc in Process.GetProcessesByName("SampLauncher"))
        {
            try { proc.Kill(); proc.WaitForExit(1500); } catch { }
        }

        try { Registry.CurrentUser.DeleteSubKeyTree(UninstRegPath, false); } catch { }
        try
        {
            string deskLnk = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), "mesocek Launcher.lnk");
            if (File.Exists(deskLnk)) File.Delete(deskLnk);
            string smDir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Programs), "mesocek Launcher");
            if (Directory.Exists(smDir)) Directory.Delete(smDir, true);
        }
        catch { }

        string exeInDir = Path.Combine(_uninstallTargetDir, "SampLauncher.exe");
        if (File.Exists(exeInDir)) { try { File.Delete(exeInDir); } catch { } }
        string cfgInDir = Path.Combine(_uninstallTargetDir, "launcher_config.json");
        if (File.Exists(cfgInDir)) { try { File.Delete(cfgInDir); } catch { } }
        string uninstInDir = Path.Combine(_uninstallTargetDir, "MesocekUninstall.exe");
        if (File.Exists(uninstInDir))
        {
            try
            {
                string cmd = $"/c ping 127.0.0.1 -n 3 >nul & del /F /Q \"{uninstInDir}\" & rmdir \"{_uninstallTargetDir}\"";
                Process.Start(new ProcessStartInfo("cmd.exe", cmd)
                {
                    CreateNoWindow = true,
                    WindowStyle = ProcessWindowStyle.Hidden,
                    UseShellExecute = false
                });
            }
            catch { }
        }

        PbInstall.Value = 100;
        TxtFinishTitle.Text = "mesocek Launcher удалён";
        TxtFinishSummary.Text = $"Лаунчер удалён с компьютера (ваша папка GTA SA осталась нетронутой).";
        ShowStep(4);
    }

    private static void CreateShortcut(string lnkPath, string targetPath, string workingDir, string description, string? args = null)
    {
        Type? wshType = Type.GetTypeFromProgID("WScript.Shell");
        if (wshType == null) return;
        dynamic? shell = Activator.CreateInstance(wshType);
        if (shell == null) return;
        try
        {
            dynamic sc = shell.CreateShortcut(lnkPath);
            sc.TargetPath = targetPath;
            sc.WorkingDirectory = workingDir;
            sc.Description = description;
            sc.IconLocation = $"{targetPath},0";
            if (!string.IsNullOrEmpty(args)) sc.Arguments = args;
            sc.Save();
        }
        finally
        {
            Marshal.FinalReleaseComObject(shell);
        }
    }
}
