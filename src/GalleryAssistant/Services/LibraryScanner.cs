using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using GalleryAssistant.Models;

namespace GalleryAssistant.Services
{
    /// <summary>
    /// Reads the two library layouts without decoding any image content.
    /// External:  &lt;externalRoot&gt;\&lt;UID&gt;\&lt;id&gt;.cache/.tn/.up + 已还原\&lt;id&gt;_原图/缩略图/预览.*
    /// Built-in:  &lt;gameRoot&gt;\PetitPlanet_Data\Persistent\PhData\&lt;UID&gt;\&lt;id&gt;.cache/.tn/.up
    /// </summary>
    public static class LibraryScanner
    {
        public static ExternalLibrarySnapshot ScanExternal(string externalRoot, string uid)
        {
            var snapshot = new ExternalLibrarySnapshot
            {
                Uid = uid,
                UidDir = LibraryPaths.GetExternalUidDir(externalRoot, uid),
                RestoredDir = LibraryPaths.GetRestoredDir(LibraryPaths.GetExternalUidDir(externalRoot, uid))
            };
            if (string.IsNullOrEmpty(snapshot.UidDir) || !Directory.Exists(snapshot.UidDir)) return snapshot;

            var builders = new Dictionary<string, ItemBuilder>(StringComparer.OrdinalIgnoreCase);
            foreach (string file in SafeEnumerateFiles(snapshot.UidDir, "*", SearchOption.TopDirectoryOnly))
            {
                string extension = Path.GetExtension(file);
                ImageKind companionKind;
                if (!ImageKindInfo.TryParseCompanionExtension(extension, out companionKind)) continue;
                string id = Path.GetFileNameWithoutExtension(file);
                if (string.IsNullOrEmpty(id)) continue;
                GetBuilder(builders, id).SetCompanion(companionKind, file);
            }

            if (Directory.Exists(snapshot.RestoredDir))
            {
                foreach (string file in SafeEnumerateFiles(snapshot.RestoredDir, "*", SearchOption.TopDirectoryOnly))
                {
                    if (!ImageKindInfo.IsImageExtension(Path.GetExtension(file))) continue;
                    ImageKind imageKind;
                    if (!ImageKindInfo.KindFromFileName(file, out imageKind)) continue;
                    string id = ImageKindInfo.StripSuffix(Path.GetFileNameWithoutExtension(file), imageKind);
                    if (string.IsNullOrEmpty(id)) continue;
                    GetBuilder(builders, id).SetImage(imageKind, file);
                }
            }

            var labels = AlbumLabels.Read(uid);
            foreach (ItemBuilder builder in builders.Values)
            {
                GalleryItem item = builder.Build(uid);
                if (item != null)
                {
                    if (labels.TryGetValue(item.Id, out var album)) item.Album = album;
                    snapshot.Items.Add(item);
                    snapshot.Ids.Add(item.Id);
                }
            }
            return snapshot;
        }

        public static BuiltInLibrarySnapshot ScanBuiltIn(string gameRoot, string uid)
        {
            string uidDir = LibraryPaths.GetBuiltInUidDir(gameRoot, uid);
            var snapshot = new BuiltInLibrarySnapshot { Uid = uid, UidDir = uidDir };
            if (string.IsNullOrEmpty(uidDir) || !Directory.Exists(uidDir)) return snapshot;

            var builders = new Dictionary<string, BuiltInBuilder>(StringComparer.OrdinalIgnoreCase);
            foreach (string file in SafeEnumerateFiles(uidDir, "*", SearchOption.TopDirectoryOnly))
            {
                string extension = Path.GetExtension(file);
                ImageKind kind;
                if (!ImageKindInfo.TryParseCompanionExtension(extension, out kind)) continue;
                string id = Path.GetFileNameWithoutExtension(file);
                if (string.IsNullOrEmpty(id)) continue;
                BuiltInBuilder builder;
                if (!builders.TryGetValue(id, out builder))
                {
                    builder = new BuiltInBuilder(id);
                    builders.Add(id, builder);
                }
                builder.Set(kind, file);
            }
            var labels = AlbumLabels.Read(uid);
            foreach (BuiltInBuilder builder in builders.Values)
            {
                BuiltInEntry entry = builder.Build(uid);
                if (entry == null) continue;
                if (labels.TryGetValue(entry.Id, out var album)) entry.Album = album;
                snapshot.Entries.Add(entry);
                snapshot.Ids.Add(entry.Id);
            }
            return snapshot;
        }

        public static void ApplyBuiltInFlags(ExternalLibrarySnapshot external, BuiltInLibrarySnapshot builtIn)
        {
            if (external == null || builtIn == null) return;
            foreach (GalleryItem item in external.Items)
            {
                item.IsInBuiltIn = builtIn.Ids.Contains(item.Id);
            }
        }

        /// <summary>True when all three companions and all three role images exist for the id.</summary>
        public static bool IsExternalComplete(string uidDir, string restoredDir, string id)
        {
            if (string.IsNullOrEmpty(uidDir) || string.IsNullOrEmpty(restoredDir) || string.IsNullOrEmpty(id)) return false;
            if (!File.Exists(Path.Combine(uidDir, id + ".cache"))) return false;
            if (!File.Exists(Path.Combine(uidDir, id + ".tn"))) return false;
            if (!File.Exists(Path.Combine(uidDir, id + ".up"))) return false;
            foreach (ImageKind kind in ImageKindInfo.All)
            {
                if (!RoleImageExists(restoredDir, id, kind)) return false;
            }
            return true;
        }

        public static bool RoleImageExists(string restoredDir, string id, ImageKind kind)
        {
            if (string.IsNullOrEmpty(restoredDir) || !Directory.Exists(restoredDir)) return false;
            string prefix = id + ImageKindInfo.Suffix(kind) + ".";
            try
            {
                foreach (string file in Directory.EnumerateFiles(restoredDir, prefix + "*", SearchOption.TopDirectoryOnly))
                {
                    if (!ImageKindInfo.IsImageExtension(Path.GetExtension(file))) continue;
                    if (string.IsNullOrEmpty(Path.GetExtension(file))) continue;
                    return true;
                }
            }
            catch (Exception)
            {
                return false;
            }
            return false;
        }

        public static IEnumerable<string> RoleFiles(string restoredDir, string id, ImageKind kind)
        {
            if (string.IsNullOrEmpty(restoredDir) || !Directory.Exists(restoredDir)) yield break;
            string prefix = id + ImageKindInfo.Suffix(kind) + ".";
            string[] files;
            try { files = Directory.GetFiles(restoredDir, prefix + "*", SearchOption.TopDirectoryOnly); }
            catch (Exception) { yield break; }
            foreach (string file in files)
            {
                if (ImageKindInfo.IsImageExtension(Path.GetExtension(file))) yield return file;
            }
        }

        private static ItemBuilder GetBuilder(Dictionary<string, ItemBuilder> builders, string id)
        {
            ItemBuilder builder;
            if (!builders.TryGetValue(id, out builder))
            {
                builder = new ItemBuilder(id);
                builders.Add(id, builder);
            }
            return builder;
        }

        private static IEnumerable<string> SafeEnumerateFiles(string folder, string pattern, SearchOption option)
        {
            try
            {
                return Directory.EnumerateFiles(folder, pattern, option).ToList();
            }
            catch (Exception)
            {
                return Enumerable.Empty<string>();
            }
        }

        private sealed class ItemBuilder
        {
            private readonly string _id;
            private readonly List<string> _allFiles = new List<string>();
            private readonly HashSet<string> _seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            private readonly Dictionary<ImageKind, string> _images = new Dictionary<ImageKind, string>();
            private readonly Dictionary<ImageKind, string> _companions = new Dictionary<ImageKind, string>();
            private readonly Dictionary<ImageKind, long> _imageSizes = new Dictionary<ImageKind, long>();
            private readonly Dictionary<ImageKind, long> _companionSizes = new Dictionary<ImageKind, long>();
            private DateTime _modified;

            public ItemBuilder(string id)
            {
                _id = id;
            }

            public void SetCompanion(ImageKind kind, string path)
            {
                if (!_companions.ContainsKey(kind)) _companions[kind] = path;
                AddFile(path);
                _companionSizes[kind] = SafeLength(path);
            }

            public void SetImage(ImageKind kind, string path)
            {
                string existing;
                if (!_images.TryGetValue(kind, out existing) || ImagePriority(path) < ImagePriority(existing))
                {
                    _images[kind] = path;
                    _imageSizes[kind] = SafeLength(path);
                }
                AddFile(path);
            }

            public GalleryItem Build(string uid)
            {
                string image = null;
                foreach (ImageKind kind in ImageKindInfo.All)
                {
                    string path;
                    if (_images.TryGetValue(kind, out path)) { image = path; break; }
                }
                if (image == null)
                {
                    foreach (ImageKind kind in ImageKindInfo.All)
                    {
                        string path;
                        if (_companions.TryGetValue(kind, out path)) { image = path; break; }
                    }
                }
                if (image == null) return null;

                var item = new GalleryItem(_id)
                {
                    Uid = uid,
                    OriginalPath = Get(_images, ImageKind.Original),
                    ThumbnailPath = Get(_images, ImageKind.Thumbnail),
                    PreviewPath = Get(_images, ImageKind.Preview),
                    CachePath = Get(_companions, ImageKind.Original),
                    TnPath = Get(_companions, ImageKind.Thumbnail),
                    UpPath = Get(_companions, ImageKind.Preview),
                    OriginalSize = GetSize(_imageSizes, ImageKind.Original),
                    ThumbnailSize = GetSize(_imageSizes, ImageKind.Thumbnail),
                    PreviewSize = GetSize(_imageSizes, ImageKind.Preview),
                    CacheSize = GetSize(_companionSizes, ImageKind.Original),
                    TnSize = GetSize(_companionSizes, ImageKind.Thumbnail),
                    UpSize = GetSize(_companionSizes, ImageKind.Preview),
                    LastWriteTime = _modified,
                    AllFiles = _allFiles.ToList()
                };
                return item;
            }

            private void AddFile(string path)
            {
                if (string.IsNullOrEmpty(path) || !_seen.Add(path)) return;
                _allFiles.Add(path);
                try
                {
                    DateTime time = File.GetLastWriteTime(path);
                    if (time > _modified) _modified = time;
                }
                catch (Exception)
                {
                }
            }

            private static string Get(Dictionary<ImageKind, string> map, ImageKind kind)
            {
                string path;
                return map.TryGetValue(kind, out path) ? path : null;
            }

            private static long GetSize(Dictionary<ImageKind, long> map, ImageKind kind)
            {
                long size;
                return map.TryGetValue(kind, out size) ? size : 0;
            }

            private static long SafeLength(string path)
            {
                try { return new FileInfo(path).Length; }
                catch (Exception) { return 0; }
            }

            private static int ImagePriority(string path)
            {
                switch ((Path.GetExtension(path) ?? string.Empty).ToLowerInvariant())
                {
                    case ".png": return 0;
                    case ".jpg": return 1;
                    case ".jpeg": return 2;
                    case ".webp": return 3;
                    case ".bmp": return 4;
                    case ".gif": return 5;
                    case ".tif": return 6;
                    case ".tiff": return 7;
                    default: return 10;
                }
            }
        }

        private sealed class BuiltInBuilder
        {
            private readonly string _id;
            private readonly Dictionary<ImageKind, string> _paths = new Dictionary<ImageKind, string>();
            private readonly List<string> _files = new List<string>();

            public BuiltInBuilder(string id)
            {
                _id = id;
            }

            public void Set(ImageKind kind, string path)
            {
                if (!_paths.ContainsKey(kind)) _paths[kind] = path;
                _files.Add(path);
            }

            public BuiltInEntry Build(string uid)
            {
                if (_paths.Count == 0) return null;
                string cache, tn, up;
                _paths.TryGetValue(ImageKind.Original, out cache);
                _paths.TryGetValue(ImageKind.Thumbnail, out tn);
                _paths.TryGetValue(ImageKind.Preview, out up);
                return new BuiltInEntry(_id)
                {
                    Uid = uid,
                    CachePath = cache,
                    TnPath = tn,
                    UpPath = up,
                    AllFiles = _files.ToList()
                };
            }
        }
    }
}
