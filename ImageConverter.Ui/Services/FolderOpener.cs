using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace ImageConverter.Services;

/// <summary>
/// Opens a folder in the system file manager (Explorer, Nautilus, Dolphin …), optionally with
/// files selected. If the helper program is missing (e.g. xdg-open on a minimal Linux system), it
/// reports this instead of crashing the program.
/// </summary>
public static class FolderOpener
{
    /// <summary>At most this many folder windows are opened for one export into several folders.</summary>
    internal const int MaxFolders = 5;

    private const int DbusTimeoutMs = 5000;

    /// <summary>Tries to open <paramref name="folder"/> in the file manager.</summary>
    /// <param name="folder">Path of the folder to open.</param>
    /// <returns><c>false</c> if no file manager could be started.</returns>
    public static bool TryOpen(string folder)
    {
        foreach (var (file, args) in Candidates(folder))
            if (TryStart(file, args) is { } p)
            {
                p.Dispose();
                return true;
            }
        return false;
    }

    /// <summary>
    /// Shows <paramref name="files"/> in the file manager: their folders open with the files selected.
    /// Falls back to opening the folders when the file manager cannot select files.
    /// </summary>
    /// <param name="files">Absolute paths of the files to show.</param>
    /// <returns><c>false</c> if no file manager could be started.</returns>
    /// <remarks>
    /// Linux: the freedesktop D-Bus interface <c>org.freedesktop.FileManager1.ShowItems</c> (Nautilus,
    /// Dolphin, Nemo, Caja, Thunar …) via <c>dbus-send</c> or <c>gdbus</c>; the call waits for the reply
    /// so that a missing service leads to the fallback. Windows: <c>explorer /select,</c> with the first
    /// file of each folder. macOS: <c>open -R</c>. Runs on a worker thread, because the D-Bus call can
    /// take a moment while the file manager starts.
    /// </remarks>
    public static Task<bool> TryShowFilesAsync(IReadOnlyList<string> files) => Task.Run(() => TryShowFiles(files));

    private static bool TryShowFiles(IReadOnlyList<string> files)
    {
        var groups = GroupByFolder(files);
        if (groups.Count == 0) return false;

        if (OperatingSystem.IsWindows())
            return groups.Aggregate(false, (any, g) =>
                TryStartRaw("explorer.exe", $"/select,\"{g.Files[0]}\"") || TryOpen(g.Folder) || any);
        if (OperatingSystem.IsMacOS())
            return groups.Aggregate(false, (any, g) => TryRun("open", ["-R", g.Files[0]], 0) || TryOpen(g.Folder) || any);

        var uris = groups.SelectMany(g => g.Files).Select(ToFileUri).ToList();
        if (TryRun("dbus-send", DbusSendArgs(uris), DbusTimeoutMs + 1000)
            || TryRun("gdbus", GdbusArgs(uris), DbusTimeoutMs + 1000))
            return true;
        return groups.Aggregate(false, (any, g) => TryOpen(g.Folder) || any);
    }

    /// <summary>The files grouped by folder in the order of their first appearance, at most <see cref="MaxFolders"/> folders.</summary>
    internal static List<(string Folder, List<string> Files)> GroupByFolder(IReadOnlyList<string> files) =>
        files.Where(f => !string.IsNullOrEmpty(f))
            .Select(Path.GetFullPath)
            .Distinct(StringComparer.Ordinal)
            .GroupBy(f => Path.GetDirectoryName(f) ?? "", StringComparer.Ordinal)
            .Where(g => g.Key.Length > 0)
            .Take(MaxFolders)
            .Select(g => (g.Key, g.ToList()))
            .ToList();

    /// <summary>
    /// A <c>file://</c> URI of an absolute Unix path (RFC 8089): every byte of the UTF-8 path outside
    /// the unreserved characters and the slash is percent-encoded.
    /// </summary>
    /// <remarks>
    /// Built by hand rather than with <see cref="Uri"/>, which leaves commas and some other characters
    /// as they are and treats a literal "%" ambiguously; <c>dbus-send</c> separates array elements at
    /// commas, so a comma in a file name has to arrive as <c>%2C</c>.
    /// </remarks>
    internal static string ToFileUri(string path)
    {
        var sb = new StringBuilder("file://", path.Length + 16);
        foreach (var b in Encoding.UTF8.GetBytes(path))
        {
            var c = (char)b;
            if (c is (>= 'A' and <= 'Z') or (>= 'a' and <= 'z') or (>= '0' and <= '9') or '-' or '.' or '_' or '~' or '/')
                sb.Append(c);
            else
                sb.Append('%').Append(b.ToString("X2"));
        }
        return sb.ToString();
    }

    internal static string[] DbusSendArgs(IReadOnlyList<string> uris) =>
    [
        "--session", "--print-reply", $"--reply-timeout={DbusTimeoutMs}", "--type=method_call",
        "--dest=org.freedesktop.FileManager1", "/org/freedesktop/FileManager1",
        "org.freedesktop.FileManager1.ShowItems", "array:string:" + string.Join(',', uris), "string:",
    ];

    internal static string[] GdbusArgs(IReadOnlyList<string> uris) =>
    [
        "call", "--session", "--timeout", (DbusTimeoutMs / 1000).ToString(),
        "--dest", "org.freedesktop.FileManager1", "--object-path", "/org/freedesktop/FileManager1",
        "--method", "org.freedesktop.FileManager1.ShowItems",
        "[" + string.Join(',', uris.Select(u => $"'{u}'")) + "]", "",
    ];

    private static (string File, string[] Args)[] Candidates(string folder) =>
        OperatingSystem.IsWindows() ? [("explorer.exe", [folder])]
        : OperatingSystem.IsMacOS() ? [("open", [folder])]
        : [("xdg-open", [folder]), ("gio", ["open", folder])];

    /// <summary>Starts the program; with <paramref name="waitMs"/> &gt; 0 it waits for a successful exit.</summary>
    private static bool TryRun(string file, string[] args, int waitMs)
    {
        if (TryStart(file, args, quiet: waitMs > 0) is not { } p) return false;
        using (p)
        {
            if (waitMs <= 0) return true;
            if (!p.WaitForExit(waitMs))
            {
                // No answer in time: the file manager is probably still starting and will show the files.
                return true;
            }
            return p.ExitCode == 0;
        }
    }

    private static Process? TryStart(string file, string[] args, bool quiet = false)
    {
        try
        {
            var psi = new ProcessStartInfo(file)
            {
                UseShellExecute = false,
                RedirectStandardOutput = quiet,
                RedirectStandardError = quiet,
            };
            foreach (var a in args) psi.ArgumentList.Add(a);
            var p = Process.Start(psi);
            if (p is not null && quiet)
            {
                // Drain the replies so that the helper never blocks on a full pipe.
                p.OutputDataReceived += (_, _) => { };
                p.ErrorDataReceived += (_, _) => { };
                p.BeginOutputReadLine();
                p.BeginErrorReadLine();
            }
            return p;
        }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException)
        {
            return null;   // not present or not startable: the caller tries the next candidate
        }
    }

    /// <summary>
    /// Explorer parses its command line itself and does not understand <c>"/select,C:\a b\x.png"</c> as one
    /// argument; the path has to be quoted after the comma, which only a raw argument string can express.
    /// </summary>
    private static bool TryStartRaw(string file, string arguments)
    {
        try
        {
            using var _ = Process.Start(new ProcessStartInfo(file, arguments) { UseShellExecute = false });
            return true;
        }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException)
        {
            return false;
        }
    }
}
