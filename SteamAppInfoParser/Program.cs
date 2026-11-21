using System;
using System.IO;
using ValveKeyValue;

namespace SteamAppInfoParser;

class Program
{
    static int Main(string[] args)
    {
        Console.WriteLine("Usage: ./app [path to vdf]");
        Console.WriteLine("Do not specify path if you want to dump both files from your Steam client.");

        if (args.Length > 0)
        {
            var path = args[0];
            int b;

            // Use the second byte to check the type of file
            using (var stream = File.OpenRead(path))
            {
                stream.ReadByte();
                b = stream.ReadByte();
            }

            if (b == 0x44)
            {
                DumpAppInfo(path);
            }
            else if (b == 0x55)
            {
                DumpPackageInfo(path);
            }
            else
            {
                Console.WriteLine($"\"{path}\" has unknown magic.");
                return 1;
            }

            return 0;
        }

        var steamLocation = SteamLocator.GetSteamPath();

        if (steamLocation == null)
        {
            Console.Error.WriteLine("Can not find Steam");
            return 1;
        }

        var appInfoPath = Path.Join(steamLocation, "appcache", "appinfo.vdf");

        if (!File.Exists(appInfoPath))
        {
            // Directory of shard files
            appInfoPath = Path.Join(steamLocation, "appcache", "appinfo");
        }

        DumpAppInfo(appInfoPath);
        DumpPackageInfo(Path.Join(steamLocation, "appcache", "packageinfo.vdf"));

        return 0;
    }

    private static void DumpAppInfo(string path)
    {
        Console.WriteLine($"Reading {path}");

        var appInfo = new AppInfo();

        if (Directory.Exists(path))
        {
            foreach (var filename in Directory.EnumerateFiles(path, "appinfo_*.vdf"))
            {
                appInfo.Read(filename);
            }
        }
        else
        {
            appInfo.Read(path);
        }

        Console.WriteLine($"{appInfo.Apps.Count} apps");

        using var stream = File.OpenWrite("appinfo_text.vdf");

        var serializer = KVSerializer.Create(KVSerializationFormat.KeyValues1Text);

        foreach (var app in appInfo.Apps)
        {
            var root = app.Data.Root;
            root.Add("_token", new KVObject(app.Token));
            root.Add("_changenumber", new KVObject((long)app.ChangeNumber));
            root.Add("_updated", new KVObject(app.LastUpdated.ToString("s")));
            root.Add("_hash", new KVObject(Convert.ToHexString([.. app.Hash])));
            serializer.Serialize(stream, root, $"app_{app.AppID}");
        }

        Console.WriteLine($"Saved to {stream.Name}");
    }

    private static void DumpPackageInfo(string path)
    {
        Console.WriteLine($"Reading {path}");

        var packageInfo = new PackageInfo();
        packageInfo.Read(path);
        Console.WriteLine($"{packageInfo.Packages.Count} packages");

        using var stream = File.OpenWrite("packageinfo_text.vdf");

        var serializer = KVSerializer.Create(KVSerializationFormat.KeyValues1Text);

        foreach (var app in packageInfo.Packages)
        {
            var root = app.Data.Root;
            root.Add("_token", new KVObject(app.Token));
            root.Add("_changenumber", new KVObject((long)app.ChangeNumber));
            root.Add("_hash", new KVObject(Convert.ToHexString([.. app.Hash])));
            serializer.Serialize(stream, root, $"package_{app.SubID}");
        }

        Console.WriteLine($"Saved to {stream.Name}");
    }
}
