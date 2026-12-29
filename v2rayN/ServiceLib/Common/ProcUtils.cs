namespace ServiceLib.Common;

public static class ProcUtils
{
    private static readonly string _tag = "ProcUtils";

    public static void ProcessStart(string? fileName, string arguments = "")
    {
        _ = ProcessStart(fileName, arguments, null);
    }

    public static int? ProcessStart(string? fileName, string arguments, string? dir)
    {
        if (fileName.IsNullOrEmpty())
        {
            return null;
        }
        try
        {
            if (fileName.Contains(' '))
            {
                fileName = fileName.AppendQuotes();
            }
            if (arguments.Contains(' '))
            {
                arguments = arguments.AppendQuotes();
            }

            Process proc = new()
            {
                StartInfo = new ProcessStartInfo
                {
                    UseShellExecute = true,
                    FileName = fileName,
                    Arguments = arguments,
                    WorkingDirectory = dir ?? string.Empty
                }
            };
            _ = proc.Start();
            return dir is null ? null : proc.Id;
        }
        catch (Exception ex)
        {
            Logging.SaveLog(_tag, ex);
        }
        return null;
    }

    public static bool RebootAsAdmin(bool blAdmin = true)
    {
        try
        {
            var fileName = Utils.GetExePath();
            var workingDirectory = Utils.StartupPath();

            // MSIX packaged installs live under WindowsApps, whose ACL blocks direct
            // runas elevation (and a directly elevated process would lose its package
            // identity). Elevate through the package execution alias instead, the same
            // way Windows Terminal does for "Run as administrator". Required for TUN.
            if (blAdmin && Utils.IsWindows() && Utils.IsPackagedInstall())
            {
                var aliasPath = Utils.GetAppExecutionAliasPath();
                if (aliasPath.IsNotEmpty())
                {
                    fileName = aliasPath;
                    // The package directory under WindowsApps is not accessible to the
                    // unelevated caller, so point the working directory somewhere writable.
                    workingDirectory = Utils.GetBinConfigPath();
                }
            }

            ProcessStartInfo startInfo = new()
            {
                UseShellExecute = true,
                Arguments = Global.RebootAs,
                WorkingDirectory = workingDirectory,
                FileName = fileName.AppendQuotes(),
                Verb = blAdmin ? "runas" : null,
            };
            return Process.Start(startInfo) != null;
        }
        catch (Exception ex)
        {
            Logging.SaveLog(_tag, ex);
            return false;
        }
    }
}
