using System;
using System.IO;
using System.Linq;
using System.Runtime.Versioning;
using Microsoft.Win32;

namespace SteamAppInfoParser;

static class SteamLocator
{
    /// <summary>
    /// Finds the root of the Steam installation.
    /// </summary>
    /// <returns>The path, or <c>null</c> if Steam is not found.</returns>
    public static string GetSteamPath()
    {
        if (OperatingSystem.IsWindows())
        {
            return GetRegistryPath(Registry.CurrentUser, "SOFTWARE\\Valve\\Steam", "SteamPath")
                ?? GetRegistryPath(Registry.LocalMachine, "SOFTWARE\\WOW6432Node\\Valve\\Steam", "InstallPath")
                ?? GetRegistryPath(Registry.LocalMachine, "SOFTWARE\\Valve\\Steam", "InstallPath");
        }
        else if (OperatingSystem.IsLinux())
        {
            var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            var dataHome = Environment.GetEnvironmentVariable("XDG_DATA_HOME");

            if (string.IsNullOrEmpty(dataHome))
            {
                dataHome = Path.Join(home, ".local", "share");
            }

            string[] paths =
            [
                Path.Join(home, ".steam", "root"),
                Path.Join(home, ".steam", "steam"),
                Path.Join(dataHome, "Steam"),
                Path.Join(home, ".steam", "debian-installation"),
                Path.Join(home, ".var", "app", "com.valvesoftware.Steam", ".local", "share", "Steam"),
                Path.Join(home, "snap", "steam", "common", ".local", "share", "Steam"),
            ];

            return paths.FirstOrDefault(path => Directory.Exists(Path.Join(path, "appcache")));
        }
        else if (OperatingSystem.IsMacOS())
        {
            var home = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
            return Path.Join(home, "Steam");
        }

        throw new PlatformNotSupportedException();
    }

    [SupportedOSPlatform("windows")]
    private static string GetRegistryPath(RegistryKey root, string keyName, string valueName)
    {
        using var key = root.OpenSubKey(keyName);
        var path = key?.GetValue(valueName) as string;

        return string.IsNullOrEmpty(path) ? null : path;
    }
}
