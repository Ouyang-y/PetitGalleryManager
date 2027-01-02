using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using GalleryAssistant.Models;

namespace GalleryAssistant.Services
{
    public static class AlbumLabels
    {
        private static string FileName(string uid)
        {
            if (!LibraryPaths.IsValidUid(uid)) throw new ArgumentException("UID 无效");
            return Path.Combine(AppSettings.SettingsDirectory, "album-" + uid + ".tsv");
        }

        public static Dictionary<string, AlbumKind> Read(string uid)
        {
            var map = new Dictionary<string, AlbumKind>(StringComparer.OrdinalIgnoreCase);
            if (!LibraryPaths.IsValidUid(uid)) return map;
            var path = FileName(uid);
            if (!File.Exists(path)) return map;
            foreach (var line in File.ReadLines(path))
            {
                var parts = line.Split('\t');
                if (parts.Length == 2 && Enum.TryParse(parts[1], out AlbumKind kind)
                    && Enum.IsDefined(typeof(AlbumKind), kind)) map[parts[0]] = kind;
            }
            return map;
        }

        public static void Save(string uid, string id, AlbumKind kind)
        {
            var path = FileName(uid);
            var map = Read(uid);
            if (kind == AlbumKind.Unknown) map.Remove(id);
            else map[id] = kind;
            Directory.CreateDirectory(AppSettings.SettingsDirectory);
            var temp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
            try
            {
                File.WriteAllLines(temp, map.Select(pair => pair.Key + "\t" + pair.Value), Encoding.UTF8);
                if (File.Exists(path)) File.Replace(temp, path, null);
                else File.Move(temp, path);
            }
            finally { if (File.Exists(temp)) File.Delete(temp); }
        }
    }
}
