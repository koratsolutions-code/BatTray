using BatTray.App.Diagnostics;
using BatTray.Core.Settings;
using Microsoft.Win32;

namespace BatTray.App.Services;

/// <summary>"Start with Windows" through the per-user Run key (no admin rights needed).</summary>
internal static class AutoStart
{
    private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string ApprovedKey = @"Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\Run";
    private const string ValueName = "BatTray";

    private static string Command => $"\"{Environment.ProcessPath}\"";

    /// <summary>True when BatTray will really start with Windows.</summary>
    public static bool IsEnabled() => HasRunEntry() && !IsBlockedByWindows();

    /// <summary>True when BatTray asked to start with Windows but it was switched off in Task Manager or Windows Settings.</summary>
    public static bool IsOverridden() => HasRunEntry() && IsBlockedByWindows();

    private static bool HasRunEntry()
    {
        using var key = Registry.CurrentUser.OpenSubKey(RunKey);
        return key?.GetValue(ValueName) is string value && value.Length > 0;
    }

    private static bool IsBlockedByWindows()
    {
        using var key = Registry.CurrentUser.OpenSubKey(ApprovedKey);
        return StartupApproval.IsBlocked(key?.GetValue(ValueName) as byte[]);
    }

    /// <summary>Applies the user's choice in Settings; turning it on also lifts Windows' own switch.</summary>
    public static void SetByUser(bool enabled)
    {
        SetEnabled(enabled);
        if (!enabled || !IsBlockedByWindows())
            return;
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(ApprovedKey, writable: true);
            key?.DeleteValue(ValueName, throwOnMissingValue: false);
            Log.Info("Start with Windows: allowed again in Windows' start-up apps.");
        }
        catch (Exception ex)
        {
            Log.Error("Could not lift the Windows start-up switch.", ex);
        }
    }

    /// <summary>Adds or removes the Run entry only; a switch-off made in Windows is respected.</summary>
    public static void SetEnabled(bool enabled)
    {
        try
        {
            using var key = Registry.CurrentUser.CreateSubKey(RunKey);
            if (enabled)
                key.SetValue(ValueName, Command);
            else
                key.DeleteValue(ValueName, throwOnMissingValue: false);
            Log.Info($"Start with Windows {(enabled ? "enabled" : "disabled")}.");
        }
        catch (Exception ex)
        {
            Log.Error("Could not change the start-with-Windows setting.", ex);
        }
    }

    /// <summary>If enabled from an older install location, points the entry at the current executable.</summary>
    public static void RefreshPathIfEnabled()
    {
        using var key = Registry.CurrentUser.OpenSubKey(RunKey);
        if (key?.GetValue(ValueName) is string value && !string.Equals(value, Command, StringComparison.OrdinalIgnoreCase))
            SetEnabled(true);
    }
}
