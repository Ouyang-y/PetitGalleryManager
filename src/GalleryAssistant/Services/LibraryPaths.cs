using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace GalleryAssistant.Services
{
    public static class LibraryPaths
    {
        public const string RestoredFolderName = "已还原";

        public static string NormalizeFolder(string path)
        {
            if (string.IsNullOrWhiteSpace(path)) return null;
            string full = Path.GetFullPath(path.Trim());
            string root = Path.GetPathRoot(full) ?? string.Empty;
            if (!string.IsNullOrEmpty(root) && full.Length <= root.Length) return root;
            return full.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        }

        /// <summary>
        /// Resolves ...\PetitPlanet Game\PetitPlanet_Data\Persistent\PhData.
        /// Accepts a few nearby choices (game root, PhData, Persistent) for convenience.
        /// </summary>
        public static string GetPhDataDir(string gameRoot)
        {
            if (string.IsNullOrWhiteSpace(gameRoot)) return null;
            string root;
            try { root = NormalizeFolder(gameRoot); }
            catch (Exception) { return null; }
            if (!Directory.Exists(root)) return null;

            string candidate = Path.Combine(root, "PetitPlanet_Data", "Persistent", "PhData");
            if (Directory.Exists(candidate)) return candidate;
            candidate = Path.Combine(root, "Persistent", "PhData");
            if (Directory.Exists(candidate)) return candidate;
            candidate = Path.Combine(root, "PhData");
            if (Directory.Exists(candidate)) return candidate;
            if (string.Equals(Path.GetFileName(root), "PhData", StringComparison.OrdinalIgnoreCase)) return root;
            return null;
        }

        public static bool IsValidGameRoot(string gameRoot)
        {
            return GetPhDataDir(gameRoot) != null;
        }

        public static string GetBuiltInUidDir(string gameRoot, string uid)
        {
            string phData = GetPhDataDir(gameRoot);
            if (string.IsNullOrEmpty(phData) || string.IsNullOrEmpty(uid)) return null;
            return Path.Combine(phData, uid);
        }

        public static string GetExternalUidDir(string externalRoot, string uid)
        {
            if (string.IsNullOrWhiteSpace(externalRoot) || string.IsNullOrWhiteSpace(uid)) return null;
            try
            {
                return Path.Combine(NormalizeFolder(externalRoot), uid);
            }
            catch (Exception)
            {
                return null;
            }
        }

        public static string GetRestoredDir(string externalUidDir)
        {
            return string.IsNullOrEmpty(externalUidDir) ? null : Path.Combine(externalUidDir, RestoredFolderName);
        }

        public static bool IsValidUid(string uid)
        {
            uint value;
            return !string.IsNullOrEmpty(uid) && uint.TryParse(uid, out value) && value > 0;
        }

        public static List<string> GetNumericUidFolders(string root)
        {
            var result = new List<string>();
            if (string.IsNullOrWhiteSpace(root)) return result;
            string normalized;
            try { normalized = NormalizeFolder(root); }
            catch (Exception) { return result; }
            if (!Directory.Exists(normalized)) return result;
            try
            {
                foreach (string dir in Directory.EnumerateDirectories(normalized))
                {
                    string name = Path.GetFileName(dir);
                    if (IsValidUid(name) && Directory.Exists(dir)) result.Add(name);
                }
            }
            catch (Exception)
            {
            }
            return result;
        }

        public static List<string> GetAvailableUids(string externalRoot, string gameRoot)
        {
            var ids = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (string uid in GetNumericUidFolders(GetPhDataDir(gameRoot))) ids.Add(uid);
            foreach (string uid in GetNumericUidFolders(externalRoot)) ids.Add(uid);
            return ids
                .Select(u => new { Text = u, Value = ulong.Parse(u) })
                .OrderBy(x => x.Value)
                .Select(x => x.Text)
                .ToList();
        }

        public static bool IsSameOrInsideFolder(string candidate, string parent)
        {
            if (string.IsNullOrWhiteSpace(candidate) || string.IsNullOrWhiteSpace(parent)) return false;
            try
            {
                string candidateFull = NormalizeFolder(candidate);
                string parentFull = NormalizeFolder(parent);
                if (string.Equals(candidateFull, parentFull, StringComparison.OrdinalIgnoreCase)) return true;
                string prefix = parentFull.EndsWith(Path.DirectorySeparatorChar.ToString(), StringComparison.Ordinal)
                    ? parentFull
                    : parentFull + Path.DirectorySeparatorChar;
                return candidateFull.StartsWith(prefix, StringComparison.OrdinalIgnoreCase);
            }
            catch (Exception)
            {
                return false;
            }
        }
    }
}
