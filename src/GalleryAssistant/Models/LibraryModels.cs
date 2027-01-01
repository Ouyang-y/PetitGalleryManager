using System;
using System.Collections.Generic;
using System.Linq;

namespace GalleryAssistant.Models
{
    public sealed class BuiltInEntry
    {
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
