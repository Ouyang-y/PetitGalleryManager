using System;
using System.IO;

namespace GalleryAssistant.Models
{
    public enum ImageKind
    {
        Original = 0,
        Thumbnail = 1,
        Preview = 2
    }

    public static class ImageKindInfo
    {
        public static string Suffix(ImageKind kind)
        {
            switch (kind)
            {
                case ImageKind.Original: return "_原图";
                case ImageKind.Thumbnail: return "_缩略图";
                default: return "_预览";
            }
        }

        public static string DisplayName(ImageKind kind)
        {
            switch (kind)
            {
                case ImageKind.Original: return "原图";
                case ImageKind.Thumbnail: return "缩略图";
                default: return "预览";
            }
        }

        public static string ShortName(ImageKind kind)
        {
            switch (kind)
            {
                case ImageKind.Original: return "原";
                case ImageKind.Thumbnail: return "缩";
                default: return "预";
            }
        }

        public static string CompanionExtension(ImageKind kind)
        {
            switch (kind)
            {
                case ImageKind.Original: return ".cache";
                case ImageKind.Thumbnail: return ".tn";
                default: return ".up";
            }
        }

        public static bool TryParseCompanionExtension(string extension, out ImageKind kind)
        {
            switch ((extension ?? string.Empty).ToLowerInvariant())
            {
                case ".cache":
                    kind = ImageKind.Original;
                    return true;
                case ".tn":
                    kind = ImageKind.Thumbnail;
                    return true;
                case ".up":
                    kind = ImageKind.Preview;
                    return true;
                default:
                    kind = ImageKind.Original;
                    return false;
            }
        }

        public static readonly ImageKind[] All = { ImageKind.Original, ImageKind.Thumbnail, ImageKind.Preview };

        public static bool IsImageExtension(string extension)
        {
            switch ((extension ?? string.Empty).ToLowerInvariant())
            {
                case ".png":
                case ".jpg":
                case ".jpeg":
                case ".webp":
                case ".bmp":
                case ".gif":
                case ".tif":
                case ".tiff":
                    return true;
                default:
                    return false;
            }
        }

        public static ImageKind? KindFromFileName(string path)
        {
            string name = Path.GetFileNameWithoutExtension(path);
            foreach (ImageKind kind in All)
            {
                if (name.EndsWith(Suffix(kind), StringComparison.OrdinalIgnoreCase))
                {
                    return kind;
                }
            }
            return null;
        }

        public static bool KindFromFileName(string path, out ImageKind kind)
        {
            ImageKind? parsed = KindFromFileName(path);
            kind = parsed ?? ImageKind.Original;
            return parsed.HasValue;
        }

        public static string StripSuffix(string fileNameWithoutExtension, ImageKind kind)
        {
            string suffix = Suffix(kind);
            if (fileNameWithoutExtension.EndsWith(suffix, StringComparison.OrdinalIgnoreCase))
            {
                return fileNameWithoutExtension.Substring(0, fileNameWithoutExtension.Length - suffix.Length);
            }
            return fileNameWithoutExtension;
        }
    }
}
