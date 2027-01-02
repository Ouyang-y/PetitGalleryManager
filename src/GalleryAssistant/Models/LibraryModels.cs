using System;
using System.Collections.Generic;
using System.Linq;

namespace GalleryAssistant.Models
{
    public enum AlbumKind { Unknown, Local, Shared, LocalEstimated, SharedEstimated }

    public sealed class AlbumCapacity
    {
        public const int Limit = 100;
        public int Local { get; }
        public int Shared { get; }
        public int Unknown { get; }
        public int Estimated { get; }
        public int LocalFree => Math.Max(0, Limit - Local - Unknown);
        public int SharedFree => Math.Max(0, Limit - Shared - Unknown);
        public bool Full => LocalFree == 0 && SharedFree == 0;
        public string Summary => $"本地 {Local}/100   分享 {Shared}/100" +
            (Unknown > 0 ? $"   待确认 {Unknown}" : "") + (Estimated > 0 ? "（含推断）" : "");
        public string FreeText => $"本地 {LocalFree}   分享 {SharedFree}";

        public AlbumCapacity(IEnumerable<AlbumKind> kinds)
        {
            foreach (var kind in kinds)
            {
                if (kind == AlbumKind.LocalEstimated || kind == AlbumKind.SharedEstimated) Estimated++;
                if (kind == AlbumKind.Local || kind == AlbumKind.LocalEstimated) Local++;
                else if (kind == AlbumKind.Shared || kind == AlbumKind.SharedEstimated) Shared++;
                else Unknown++;
            }
        }

        public string Check(IEnumerable<GalleryItem> added)
        {
            var need = new AlbumCapacity(added.Select(i => i.Album));
            int local = Math.Max(0, need.Local + need.Unknown - LocalFree);
            int shared = Math.Max(0, need.Shared + need.Unknown - SharedFree);
            if (local + shared == 0) return null;
            return (local > 0 ? $"本地超出 {local} 张。 " : "") +
                   (shared > 0 ? $"分享超出 {shared} 张。 " : "") +
                   (need.Unknown + Unknown > 0 ? "待确认照片在两类各预留一个位置，可右键校正。" : "");
        }
    }

    public sealed class BuiltInEntry
    {
        public AlbumKind Album { get; set; }
        public GalleryItem Card { get; set; }
        public bool DuplicateInExternal { get; set; }

        public BuiltInEntry(string id)
        {
            Id = id;
            AllFiles = new List<string>();
        }

        public string Id { get; private set; }
        public string Uid { get; set; }
        public string CachePath { get; set; }
        public string TnPath { get; set; }
        public string UpPath { get; set; }
        public List<string> AllFiles { get; set; }

        public string GetCompanionPath(ImageKind kind)
        {
            switch (kind)
            {
                case ImageKind.Original: return CachePath;
                case ImageKind.Thumbnail: return TnPath;
                default: return UpPath;
            }
        }

    }

    public sealed class ExternalLibrarySnapshot
    {
        public string Uid { get; set; }
        public string UidDir { get; set; }
        public string RestoredDir { get; set; }
        public List<GalleryItem> Items { get; set; }
        public HashSet<string> Ids { get; set; }
        public int DecodedImageCount { get; set; }
        public List<string> Warnings { get; set; }

        public ExternalLibrarySnapshot()
        {
            Items = new List<GalleryItem>();
            Ids = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            Warnings = new List<string>();
        }

        public int Count { get { return Ids.Count; } }
    }

    public sealed class BuiltInLibrarySnapshot
    {
        public string Uid { get; set; }
        public string UidDir { get; set; }
        public List<BuiltInEntry> Entries { get; set; }
        public HashSet<string> Ids { get; set; }

        public AlbumCapacity Capacity => new AlbumCapacity(Entries.Select(i => i.Album));

        public BuiltInLibrarySnapshot()
        {
            Entries = new List<BuiltInEntry>();
            Ids = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        }

        public int Count { get { return Ids.Count; } }
    }

    public sealed class LibraryCounts
    {
        public int BuiltIn { get; set; }
        public int External { get; set; }
        public int Total { get; set; }
    }

    public static class LibraryCountHelper
    {
        public static LibraryCounts Combine(IEnumerable<string> builtInIds, IEnumerable<string> externalIds)
        {
            var builtIn = new HashSet<string>(builtInIds ?? Enumerable.Empty<string>(), StringComparer.OrdinalIgnoreCase);
            var external = new HashSet<string>(externalIds ?? Enumerable.Empty<string>(), StringComparer.OrdinalIgnoreCase);
            var union = new HashSet<string>(builtIn, StringComparer.OrdinalIgnoreCase);
            union.UnionWith(external);
            return new LibraryCounts { BuiltIn = builtIn.Count, External = external.Count, Total = union.Count };
        }
    }
}
