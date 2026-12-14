using System.Diagnostics;
using System.Globalization;

namespace MidwayOverlay.Services;

// The helper runs from a private sibling staging directory so Windows can unlock the installed EXE.
internal static class PortableUpdate
{
    internal const string Helper = "MidwayOverlay.Update.exe";
    private const string Prefix = ".midway-update-";
    internal static string NewStage(string installDir) =>
        Directory.CreateDirectory(Path.Combine(installDir, Prefix + Guid.NewGuid().ToString("N"))).FullName;
    private static bool IsStage(string path) =>
        Path.GetFileName(path) is var name && name.StartsWith(Prefix, StringComparison.Ordinal) &&
        Guid.TryParseExact(name[Prefix.Length..], "N", out _) && !File.GetAttributes(path).HasFlag(FileAttributes.ReparsePoint);
    internal static void Clean(string stage)
    {
        if (!IsStage(stage)) throw new IOException("更新临时目录无效。");
        foreach (var n in new[]{ Helper, ReleaseOffer.Exe, ReleaseOffer.Notices, "download.zip", "previous.exe", "previous-notices.zip" })
            File.Delete(Path.Combine(stage, n));
        Directory.Delete(stage);
    }

    internal static void HandOff(string stage, string tag)
    {
        string src = Environment.ProcessPath!;
        if (ReleaseOffer.Number(ReleaseIdentity.Current.Tag) is null || !Path.GetFileName(src).Equals(ReleaseOffer.Exe,StringComparison.OrdinalIgnoreCase) ||
            !Path.GetDirectoryName(stage)!.Equals(Path.GetDirectoryName(src), StringComparison.OrdinalIgnoreCase) || !IsStage(stage))
            throw new InvalidOperationException("仅已发行的便携程序可以就地更新。");
        string helper = Path.Combine(stage,Helper);
        File.Copy(src, helper);
        using var process = Start(helper, "--apply-update", Environment.ProcessId.ToString(CultureInfo.InvariantCulture), tag);
    }

    private static Process Start(string file, params string[] args)
    {
        var info = new ProcessStartInfo(file) { WorkingDirectory = Path.GetDirectoryName(file)!, UseShellExecute = false };
        foreach (var arg in args) info.ArgumentList.Add(arg);
        return Process.Start(info) ?? throw new IOException("无法启动更新进程。");
    }

    internal static int RunHelper(string[] args)
    {
        string helper = Environment.ProcessPath!, stage = Path.GetDirectoryName(helper)!;
        bool smoke = args is [_, _, _, "--smoke-gui"];
        if ((!smoke && args.Length != 3) || !int.TryParse(args[1], out int pid) || pid <= 0 || ReleaseOffer.Number(args[2]) is not { } next ||
            ReleaseOffer.Number(ReleaseIdentity.Current.Tag) is not { } current || next <= current ||
            !Path.GetFileName(helper).Equals(Helper, StringComparison.OrdinalIgnoreCase) || !IsStage(stage)) return 2;
        var target = Path.GetDirectoryName(stage)!;
        string exe = Path.Combine(target, ReleaseOffer.Exe);
        bool parentExited = false;
        try
        {
            try
            {
                using var parent = Process.GetProcessById(pid);
                if (!parent.WaitForExit(60000)) throw new IOException("旧版未退出。");
            }
            catch (ArgumentException) { /* Parent already exited. */ }
            parentExited = true;
            if (!FileVersionInfo.GetVersionInfo(exe).FileVersion!.Equals(FileVersionInfo.GetVersionInfo(helper).FileVersion,StringComparison.Ordinal))
                throw new IOException("安装目录的版本已变更。");
            Install(stage, target, installed =>
            {
                using var check = Start(installed, "--verify-update", args[2]);
                if (!check.WaitForExit(60000)) { check.Kill(true); check.WaitForExit(); throw new IOException("新版启动自检超时。"); }
                if (check.ExitCode != 0) throw new InvalidDataException("新版启动自检失败。");
                string[] restart = ["--finish-update", Path.GetFileName(stage), Environment.ProcessId.ToString(CultureInfo.InvariantCulture)];
                using var launched = Start(installed, smoke ? [..restart,"--smoke-gui"] : restart);
            });
            return 0;
        }
        catch (Exception e)
        {
            File.WriteAllText(Path.Combine(stage,"update-error.txt"), e.Message);
            if (parentExited && File.Exists(exe))
            {
                string[] restart = ["--update-failed", Path.GetFileName(stage)];
                using var restored = Start(exe, smoke ? [..restart,"--smoke-gui"] : restart);
            }
            return 1;
        }
    }

    internal static void Install(string stage, string target, Action<string> verifyAndStart)
    {
        var moved = new Stack<(string Target, string? Backup)>();
        try
        {
            foreach (var (name, backupName) in new[]{ (ReleaseOffer.Notices,"previous-notices.zip"),(ReleaseOffer.Exe,"previous.exe") })
            {
                string dest = Path.Combine(target,name), source = Path.Combine(stage,name);
                if (File.Exists(dest))
                {
                    string backup = Path.Combine(stage,backupName);
                    File.Replace(source,dest,backup);
                    moved.Push((dest,backup));
                }
                else { File.Move(source,dest); moved.Push((dest,null)); }
            }
            verifyAndStart(Path.Combine(target, ReleaseOffer.Exe));
        }
        catch
        {
            while (moved.TryPop(out var pair))
            {
                if (pair.Backup is null) File.Delete(pair.Target);
                else File.Move(pair.Backup,pair.Target,true);
            }
            throw;
        }
    }

    internal static async Task FinishAsync(string[] args)
    {
        if (args.Length < 3 || args[0] != "--finish-update" || Path.GetFileName(args[1]) != args[1] ||
            !int.TryParse(args[2], out int pid) || pid <= 0) return;
        string stage = Path.Combine(AppContext.BaseDirectory,args[1]);
        if (!Directory.Exists(stage) || !IsStage(stage)) return;
        try { using var helper = Process.GetProcessById(pid); await helper.WaitForExitAsync().WaitAsync(TimeSpan.FromSeconds(60)); }
        catch (ArgumentException) { /* Helper already exited. */ }
        Clean(stage);
    }
}
