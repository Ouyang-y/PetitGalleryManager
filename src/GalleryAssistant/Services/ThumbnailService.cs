using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using GalleryAssistant.Models;

namespace GalleryAssistant.Services
{
    public sealed class ThumbnailResult
    {
        public ImageSource Image { get; set; }
        public ImageKind? Kind { get; set; }
        public bool IsFallback { get; set; }
        public string Error { get; set; }
    }

    public sealed class ThumbnailService : IDisposable
    {
        private const int CacheCapacity = 260;
        private readonly object _cacheLock = new object();
        private readonly Dictionary<string, LinkedListNode<CacheEntry>> _cacheMap =
            new Dictionary<string, LinkedListNode<CacheEntry>>(StringComparer.OrdinalIgnoreCase);
        private readonly LinkedList<CacheEntry> _cacheList = new LinkedList<CacheEntry>();
        private readonly SemaphoreSlim _decodeGate;
        private bool _disposed;

        public ThumbnailService()
        {
            int concurrency = Math.Max(2, Math.Min(6, Environment.ProcessorCount / 2));
            _decodeGate = new SemaphoreSlim(concurrency, concurrency);
        }

        public ThumbnailResult TryGetCached(GalleryItem item, ImageKind requested)
        {
            foreach (Candidate candidate in GetCandidates(item, requested))
            {
                if (candidate.Kind != requested && item.Has(requested)) continue;
                ImageSource cached = GetFromCache(candidate.Path);
                if (cached != null)
                {
                    return new ThumbnailResult
                    {
                        Image = cached,
                        Kind = candidate.Kind,
                        IsFallback = candidate.Kind != requested
                    };
                }
            }
            return null;
        }

        public async Task<ThumbnailResult> LoadAsync(GalleryItem item, ImageKind requested, int decodeWidth,
            CancellationToken token)
        {
            if (_disposed) return new ThumbnailResult { Error = "服务已关闭" };
            List<Candidate> candidates = GetCandidates(item, requested);
            if (candidates.Count == 0) return new ThumbnailResult { Error = "没有可用图片" };

            string lastError = null;
            bool requestedTried = false;
            foreach (Candidate candidate in candidates)
            {
                token.ThrowIfCancellationRequested();
                bool canUseCache = candidate.Kind == requested || !item.Has(requested) || requestedTried;
                if (canUseCache)
                {
                    ImageSource cached = GetFromCache(candidate.Path);
                    if (cached != null)
                    {
                        return new ThumbnailResult
                        {
                            Image = cached,
                            Kind = candidate.Kind,
                            IsFallback = candidate.Kind != requested
                        };
                    }
                }

                await _decodeGate.WaitAsync(token).ConfigureAwait(false);
                try
                {
                    if (_disposed) return new ThumbnailResult { Error = "服务已关闭" };
                    var entry = new CacheEntry(candidate.Path, candidate.Kind);
                    // WaitAsync can complete synchronously on the dispatcher. Always move
                    // file IO and WIC decoding to a worker, even when a slot is free.
                    int width = candidate.Kind == ImageKind.Thumbnail ? 0 : decodeWidth;
                    entry.Image = await Task.Run(() => LoadBitmap(candidate.Path, width), token)
                        .ConfigureAwait(false);
                    token.ThrowIfCancellationRequested();
                    if (entry.Image != null)
                    {
                        AddToCache(entry);
                        return new ThumbnailResult
                        {
                            Image = entry.Image,
                            Kind = candidate.Kind,
                            IsFallback = candidate.Kind != requested
                        };
                    }
                }
                catch (OperationCanceledException)
                {
                    throw;
                }
                catch (Exception ex)
                {
                    lastError = ex.Message;
                }
                finally
                {
                    _decodeGate.Release();
                }

                if (candidate.Kind == requested) requestedTried = true;
            }

            return new ThumbnailResult { Error = lastError ?? "无法读取图片" };
        }

        public void Clear()
        {
            lock (_cacheLock)
            {
                _cacheMap.Clear();
                _cacheList.Clear();
            }
        }

        private static List<Candidate> GetCandidates(GalleryItem item, ImageKind requested)
        {
            var candidates = new List<Candidate>();
            AddCandidate(candidates, item, requested);
            if (requested != ImageKind.Preview) AddCandidate(candidates, item, ImageKind.Preview);
            if (requested != ImageKind.Thumbnail) AddCandidate(candidates, item, ImageKind.Thumbnail);
            if (requested != ImageKind.Original) AddCandidate(candidates, item, ImageKind.Original);
            return candidates;
        }

        private static void AddCandidate(List<Candidate> candidates, GalleryItem item, ImageKind kind)
        {
            string path = item.GetPath(kind);
            if (string.IsNullOrEmpty(path)) return;
            foreach (Candidate existing in candidates)
            {
                if (string.Equals(existing.Path, path, StringComparison.OrdinalIgnoreCase)) return;
            }
            candidates.Add(new Candidate { Path = path, Kind = kind });
        }

        private static ImageSource LoadBitmap(string path, int decodeWidth)
        {
            var bitmap = new BitmapImage();
            bitmap.BeginInit();
            bitmap.CacheOption = BitmapCacheOption.OnLoad;
            bitmap.CreateOptions = BitmapCreateOptions.IgnoreColorProfile;
            if (decodeWidth > 0) bitmap.DecodePixelWidth = decodeWidth;
            using (var stream = File.OpenRead(path))
            {
                bitmap.StreamSource = stream;
                bitmap.EndInit();
            }
            bitmap.Freeze();
            return bitmap;
        }

        private ImageSource GetFromCache(string path)
        {
            lock (_cacheLock)
            {
                LinkedListNode<CacheEntry> node;
                if (!_cacheMap.TryGetValue(path, out node)) return null;
                _cacheList.Remove(node);
                _cacheList.AddFirst(node);
                return node.Value.Image;
            }
        }

        private void AddToCache(CacheEntry entry)
        {
            lock (_cacheLock)
            {
                LinkedListNode<CacheEntry> existing;
                if (_cacheMap.TryGetValue(entry.Path, out existing))
                {
                    _cacheList.Remove(existing);
                    _cacheMap.Remove(entry.Path);
                }
                LinkedListNode<CacheEntry> node = _cacheList.AddFirst(entry);
                _cacheMap[entry.Path] = node;
                while (_cacheList.Count > CacheCapacity)
                {
                    LinkedListNode<CacheEntry> last = _cacheList.Last;
                    if (last == null) break;
                    _cacheList.RemoveLast();
                    _cacheMap.Remove(last.Value.Path);
                }
            }
        }

        public void Dispose()
        {
            _disposed = true;
            Clear();
        }

        private sealed class Candidate
        {
            public string Path;
            public ImageKind Kind;
        }

        private sealed class CacheEntry
        {
            public CacheEntry(string path, ImageKind kind)
            {
                Path = path;
                Kind = kind;
            }

            public string Path { get; private set; }
            public ImageKind Kind { get; private set; }
            public ImageSource Image { get; set; }
        }
    }
}
