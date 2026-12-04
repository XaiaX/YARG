using System;
using System.IO;
using System.Linq;

namespace YARG.Helpers
{
    internal static class YoloFirstLaunch
    {
        private static readonly string[] _files = { "settings.json", "song_offsets.json" };
        private static readonly string[] _directories = { "profiles", "custom", "playlists" };

        internal static void Initialize(string root)
        {
            string destination = Path.Combine(root, "yolo");
            string complete = Path.Combine(destination, ".configuration-initialized");
            if (File.Exists(complete)) return;
            Directory.CreateDirectory(destination);
            using var guard = new FileStream(Path.Combine(destination, ".configuration-lock"),
                FileMode.OpenOrCreate, FileAccess.Write, FileShare.None);
            if (File.Exists(complete)) return;

            string ready = Path.Combine(destination, ".configuration-ready");
            if (!Directory.Exists(ready) && !HasConfiguration(destination))
            {
                string source = new[] { "nightly", "release" }.Select(name => Path.Combine(root, name))
                    .FirstOrDefault(HasConfiguration);
                if (source != null)
                {
                    string temp = Path.Combine(destination, ".configuration-" + Guid.NewGuid().ToString("N"));
                    Directory.CreateDirectory(temp);
                    try
                    {
                        foreach (string file in _files)
                            if (File.Exists(Path.Combine(source, file)))
                                File.Copy(Path.Combine(source, file), Path.Combine(temp, file));
                        foreach (string dir in _directories)
                            if (Directory.Exists(Path.Combine(source, dir)))
                                CopyDirectory(Path.Combine(source, dir), Path.Combine(temp, dir));
                        Directory.Move(temp, ready);
                    }
                    finally
                    {
                        if (Directory.Exists(temp)) Directory.Delete(temp, true);
                    }
                }
            }

            // A completed snapshot survives an interruption between individual moves.
            if (Directory.Exists(ready)) PublishDirectory(ready, destination);
            File.WriteAllText(complete, string.Empty);
        }

        private static bool HasConfiguration(string root)
        {
            if (!Directory.Exists(root)) return false;
            return _files.Any(name => File.Exists(Path.Combine(root, name))) ||
                _directories.Any(name => ContainsData(Path.Combine(root, name)));
        }

        private static bool ContainsData(string dir)
        {
            if (!Directory.Exists(dir)) return false;
            return Directory.EnumerateFiles(dir).Any(p => Path.GetFileName(p) != ".DS_Store") ||
                Directory.EnumerateDirectories(dir).Any(p => !IsLink(p) && ContainsData(p));
        }

        private static bool IsLink(string path) => (File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0;

        private static void CopyDirectory(string source, string target)
        {
            if (IsLink(source)) throw new IOException($"Cannot copy linked configuration directory {source}");
            Directory.CreateDirectory(target);
            foreach (string file in Directory.EnumerateFiles(source))
                File.Copy(file, Path.Combine(target, Path.GetFileName(file)));
            foreach (string dir in Directory.EnumerateDirectories(source))
                CopyDirectory(dir, Path.Combine(target, Path.GetFileName(dir)));
        }

        private static void PublishDirectory(string source, string target)
        {
            Directory.CreateDirectory(target);
            foreach (string dir in Directory.GetDirectories(source))
            {
                string dest = Path.Combine(target, Path.GetFileName(dir));
                if (Directory.Exists(dest)) PublishDirectory(dir, dest);
                else Directory.Move(dir, dest);
            }
            foreach (string file in Directory.GetFiles(source))
            {
                string dest = Path.Combine(target, Path.GetFileName(file));
                if (!File.Exists(dest)) File.Move(file, dest);
            }
            Directory.Delete(source, true);
        }
    }
}
