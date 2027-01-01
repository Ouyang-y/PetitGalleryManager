using System;
using System.IO;
using System.Threading;
using GalleryAssistant.Models;

namespace GalleryAssistant.Services
{
    // A fresh directory for each request. Never use the configured library as a write target.
    public sealed class BuiltInPreviewCache : IDisposable
    {
        private readonly string _root;
        private readonly Action<string, LogLevel> _log;
        public ExternalLibrarySnapshot Images { get; private set; }

        private BuiltInPreviewCache(string root, Action<string, LogLevel> log)
        {
            _root = root;
            _log = log;
        }

        public static BuiltInPreviewCache Create(string gameRoot, BuiltInLibrarySnapshot library,
            Action<string, LogLevel> log, IProgress<LibraryLoadProgress> progress, CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            if (!LibraryPaths.IsValidUid(library.Uid) || !LibraryPaths.IsValidGameRoot(gameRoot))
                throw new InvalidOperationException("请检查游戏目录和 UID。");
            string local = Path.GetTempPath();
            if (string.IsNullOrEmpty(local)) throw new IOException("无法定位本机缓存目录。");
            var parent = new DirectoryInfo(Path.Combine(local, "PetitGalleryManager", "Preview"));
            string game = LibraryPaths.NormalizeFolder(gameRoot);
            for (var dir = parent; dir != null; dir = dir.Parent)
            {
                if (string.Equals(dir.FullName, game, StringComparison.OrdinalIgnoreCase) ||
                    (dir.Exists && (dir.Attributes & FileAttributes.ReparsePoint) != 0))
                    throw new IOException("无法确认预览缓存与游戏目录隔离，已停止预览。");
            }

            var cache = new BuiltInPreviewCache(Path.Combine(parent.FullName, Guid.NewGuid().ToString("N")), log);
            try
            {
                string destination = Path.Combine(cache._root, library.Uid);
                Directory.CreateDirectory(destination);
                foreach (var entry in library.Entries)
                {
                    if (entry.DuplicateInExternal) continue;
                    foreach (ImageKind kind in new[] { ImageKind.Thumbnail, ImageKind.Preview })
                    {
                        token.ThrowIfCancellationRequested();
                        string source = entry.GetCompanionPath(kind);
                        if (string.IsNullOrEmpty(source)) continue;
                        string target = Path.Combine(destination, Path.GetFileName(source));
                        try
                        {
                            using (var input = new FileStream(source, FileMode.Open, FileAccess.Read, FileShare.Read))
                            using (var output = new FileStream(target, FileMode.CreateNew, FileAccess.Write))
                                input.CopyTo(output);
                        }
                        catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
                        {
                            if (File.Exists(target)) File.Delete(target);
                            log?.Invoke(entry.Id + " 复制" + ImageKindInfo.DisplayName(kind) + "失败：" + ex.Message, LogLevel.Warning);
                        }
                    }
                }
                // Only now scan and decode. The decoder receives no game paths.
                token.ThrowIfCancellationRequested();
                cache.Images = LibraryService.LoadExternal(cache._root, library.Uid, log, progress, token);
                token.ThrowIfCancellationRequested();
                return cache;
            }
            catch
            {
                cache.Dispose();
                throw;
            }
        }

        public void Dispose()
        {
            try { if (Directory.Exists(_root)) Directory.Delete(_root, true); }
            catch (Exception ex) { _log?.Invoke("预览缓存清理失败：" + ex.Message, LogLevel.Warning); }
        }
    }
}
