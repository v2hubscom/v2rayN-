using System.Diagnostics;
using System.Windows.Forms;

namespace Launcher;

static class Program
{
    internal const string AppDisplayName = "v2rayN+";
    static string? launchTarget;

    [STAThread]
    static void Main()
    {
        try
        {
            Application.SetHighDpiMode(HighDpiMode.SystemAware);
            Application.EnableVisualStyles();

            var form = new LauncherForm();
            form.LaunchRequested += target =>
            {
                launchTarget = target;
                form.Close();
            };
            Application.Run(form);

            if (launchTarget == "wpf")
                LaunchApp(GetWpfExe());
            else if (launchTarget == "desktop")
                LaunchApp(GetDesktopExe());
        }
        catch (Exception ex)
        {
            MessageBox.Show($"Launcher Error:\n{ex}\n\nBaseDir: {AppContext.BaseDirectory}",
                $"{AppDisplayName} Launcher", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }

    static void LaunchApp(string exePath)
    {
        if (File.Exists(exePath))
        {
            Process.Start(new ProcessStartInfo
            {
                FileName = exePath,
                WorkingDirectory = Path.GetDirectoryName(exePath)
            });
        }
        else
        {
            MessageBox.Show($"未找到:\n{exePath}", "错误", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }

    static string GetBaseDir()
    {
        return AppContext.BaseDirectory.TrimEnd(Path.DirectorySeparatorChar);
    }

    static string GetWpfExe()
    {
        // MSIX package: Launcher is at root, WPF in WPF/ subfolder
        var wpfExe = Path.Combine(GetBaseDir(), "WPF", "v2rayN.exe");
        if (File.Exists(wpfExe)) return wpfExe;

        // Debug mode: resolve via solution root
        var dir = GetBaseDir();
        for (int i = 0; i < 4; i++)
            dir = Path.GetDirectoryName(dir) ?? dir;
        return Path.Combine(dir, "v2rayN", "bin", "Debug",
            "net10.0-windows10.0.19041.0", "v2rayN.exe");
    }

    static string GetDesktopExe()
    {
        // MSIX package: Launcher is at root, Desktop in Desktop/ subfolder
        var desktopExe = Path.Combine(GetBaseDir(), "Desktop", "v2rayN.exe");
        if (File.Exists(desktopExe)) return desktopExe;

        // Debug mode: resolve via solution root
        var dir = GetBaseDir();
        for (int i = 0; i < 4; i++)
            dir = Path.GetDirectoryName(dir) ?? dir;
        return Path.Combine(dir, "v2rayN.Desktop", "bin", "Debug",
            "net10.0", "v2rayN.exe");
    }
}

public class LauncherForm : Form
{
    public event Action<string>? LaunchRequested;

    public LauncherForm()
    {
        Text = Program.AppDisplayName;
        Size = new Size(420, 260);
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = false;
        MinimizeBox = false;
        StartPosition = FormStartPosition.CenterScreen;
        ShowInTaskbar = true;

        var iconPath = Path.Combine(AppContext.BaseDirectory, "v2rayN.ico");
        if (File.Exists(iconPath))
            Icon = new Icon(iconPath);

        BackColor = Color.White;

        var layout = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            RowCount = 2,
            Padding = new Padding(20, 20, 20, 20)
        };
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 50));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 50));

        var btnWpf = CreateButton("WPF 版本", "Windows 专用");
        btnWpf.Click += (_, _) => LaunchRequested?.Invoke("wpf");

        var btnDesktop = CreateButton("Avalonia 跨平台版本", "Windows / Linux / macOS");
        btnDesktop.Click += (_, _) => LaunchRequested?.Invoke("desktop");

        // Show only buttons for builds that are actually packaged
        var baseDir = AppContext.BaseDirectory;
        var hasWpf = File.Exists(Path.Combine(baseDir, "WPF", "v2rayN.exe"));
        var hasDesktop = File.Exists(Path.Combine(baseDir, "Desktop", "v2rayN.exe"));
        if (hasWpf && hasDesktop)
        {
            layout.Controls.Add(btnWpf, 0, 0);
            layout.Controls.Add(btnDesktop, 0, 1);
            ActiveControl = btnWpf;
        }
        else if (hasWpf)
        {
            layout.Controls.Add(btnWpf, 0, 0);
            layout.SetRowSpan(btnWpf, 2);
            ActiveControl = btnWpf;
        }
        else if (hasDesktop)
        {
            layout.Controls.Add(btnDesktop, 0, 0);
            layout.SetRowSpan(btnDesktop, 2);
            ActiveControl = btnDesktop;
        }
        else
        {
            // Debug mode: neither packaged build exists, show both
            layout.Controls.Add(btnWpf, 0, 0);
            layout.Controls.Add(btnDesktop, 0, 1);
            ActiveControl = btnWpf;
        }
        Controls.Add(layout);
    }

    private Button CreateButton(string title, string subtitle)
    {
        var btn = new Button
        {
            Size = new Size(360, 80),
            FlatStyle = FlatStyle.Flat,
            BackColor = Color.FromArgb(245, 245, 245),
            Anchor = AnchorStyles.None,
            Cursor = Cursors.Hand
        };
        btn.FlatAppearance.BorderColor = Color.FromArgb(200, 200, 200);
        btn.FlatAppearance.BorderSize = 1;
        btn.FlatAppearance.MouseOverBackColor = Color.FromArgb(230, 230, 255);

        btn.Text = $"{title}\n{subtitle}";
        btn.Font = new Font("Microsoft YaHei UI", 10f);

        return btn;
    }
}
