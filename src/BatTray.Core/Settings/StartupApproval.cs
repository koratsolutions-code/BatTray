namespace BatTray.Core.Settings;

/// <summary>
/// Reads the flag Windows keeps in <c>Explorer\StartupApproved\Run</c> when a start-up app is switched off in Task
/// Manager or in Settings › Apps › Startup. The Run entry stays, but Windows ignores it.
/// </summary>
public static class StartupApproval
{
    /// <summary>True when the stored value means "switched off": an odd first byte. No value means allowed.</summary>
    public static bool IsBlocked(byte[]? value) => value is { Length: > 0 } && (value[0] & 1) != 0;
}
