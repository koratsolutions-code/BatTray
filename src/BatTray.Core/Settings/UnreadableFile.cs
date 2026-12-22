namespace BatTray.Core.Settings;

/// <summary>Keeps a copy of a settings file that could not be read, before a new one replaces it.</summary>
internal static class UnreadableFile
{
    /// <summary><c>settings.json</c> → <c>settings.unreadable.json</c>, in the same folder.</summary>
    public static string CopyPath(string path) =>
        Path.Combine(Path.GetDirectoryName(path) ?? string.Empty,
            Path.GetFileNameWithoutExtension(path) + ".unreadable" + Path.GetExtension(path));

    /// <summary>Throws when the copy cannot be made, so the caller does not overwrite the only one.</summary>
    public static void Keep(string path)
    {
        if (!File.Exists(path))
            return;
        File.Copy(path, CopyPath(path), overwrite: true);
        CoreDiagnostics.Write($"The unreadable file was kept as {CopyPath(path)}.");
    }
}
