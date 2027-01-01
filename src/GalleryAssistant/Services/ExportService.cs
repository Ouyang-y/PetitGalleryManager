using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using GalleryAssistant.Models;

namespace GalleryAssistant.Services
{
    public sealed class ExportRequest
    {
        public List<GalleryItem> Items { get; set; }
        public bool IncludeOriginal { get; set; }
        public bool IncludeThumbnail { get; set; }
        public bool IncludePreview { get; set; }
        public bool IncludeCache { get; set; }
        public bool IncludeTn { get; set; }
        public bool IncludeUp { get; set; }
        public bool IncludeManifest { get; set; }
        public string DestinationPath { get; set; }
        public CompressionLevel Compression { get; set; }

        public ExportRequest()
        {
            Items = new List<GalleryItem>();
            Compression = CompressionLevel.Fastest;
        }
    }

    public sealed class ExportProgress
    {
        public int CompletedFiles { get; set; }
        public int TotalFiles { get; set; }
        public long CompletedBytes { get; set; }
        public long TotalBytes { get; set; }
        public string CurrentFile { get; set; }
        public double Fraction
        {
            get { return TotalBytes <= 0 ? 0 : Math.Min(1.0, (double)CompletedBytes / TotalBytes); }
        }
    }

    public sealed class ExportResult
    {
        public int FileCount { get; set; }
        public long Bytes { get; set; }
        public int SkippedItems { get; set; }
        public List<string> Warnings { get; set; }

        public ExportResult()
        {
            Warnings = new List<string>();
        }
    }

    public static class ExportService
    {
        public static ExportPlan BuildPlan(ExportRequest request)
        {
            var plan = new ExportPlan();
            if (request == null || request.Items == null) return plan;
            var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            foreach (GalleryItem item in request.Items)
            {
                int before = plan.Entries.Count;
                if (request.IncludeOriginal) AddEntry(plan, names, item.OriginalPath, item.OriginalSize, item.Id);
                if (request.IncludeThumbnail) AddEntry(plan, names, item.ThumbnailPath, item.ThumbnailSize, item.Id);
                if (request.IncludePreview) AddEntry(plan, names, item.PreviewPath, item.PreviewSize, item.Id);
                if (request.IncludeCache) AddEntry(plan, names, item.CachePath, item.CacheSize, item.Id);
                if (request.IncludeTn) AddEntry(plan, names, item.TnPath, item.TnSize, item.Id);
                if (request.IncludeUp) AddEntry(plan, names, item.UpPath, item.UpSize, item.Id);
                if (plan.Entries.Count == before) plan.MissingItems.Add(item.Id);
            }

            if (request.IncludeManifest)
            {
                plan.Manifest = BuildManifest(request);
                string manifestName = "导出清单.csv";
                int suffix = 2;
                while (names.Contains(manifestName))
                {
                    manifestName = "导出清单_" + suffix++ + ".csv";
                }
                names.Add(manifestName);
                plan.ManifestEntryName = manifestName;
            }

            plan.TotalBytes = plan.Entries.Sum(e => e.Length) + (plan.Manifest != null ? Utf8WithBom.GetByteCount(plan.Manifest) : 0);
            return plan;
        }

        public static async Task<ExportResult> ExportAsync(ExportRequest request, ExportPlan plan,
            IProgress<ExportProgress> progress, CancellationToken token)
        {
            if (request == null) throw new ArgumentNullException("request");
            if (plan == null) plan = BuildPlan(request);
            if (string.IsNullOrWhiteSpace(request.DestinationPath))
                throw new InvalidOperationException("没有指定导出文件。");
            if (plan.Entries.Count == 0 && plan.Manifest == null)
                throw new InvalidOperationException("所选内容中没有可导出的文件。");

            string destination = request.DestinationPath;
            string directory = Path.GetDirectoryName(destination);
            if (!string.IsNullOrEmpty(directory) && !Directory.Exists(directory))
                Directory.CreateDirectory(directory);

            var result = new ExportResult { SkippedItems = plan.MissingItems.Count };
            result.Warnings.AddRange(plan.Warnings);
            int totalFiles = plan.Entries.Count + (plan.Manifest != null ? 1 : 0);
            var progressState = new ExportProgress
            {
                TotalFiles = totalFiles,
                TotalBytes = plan.TotalBytes
            };
            progress.Report(progressState);

            try
            {
                using (var fileStream = new FileStream(destination, FileMode.Create, FileAccess.Write, FileShare.None,
                           128 * 1024, FileOptions.SequentialScan))
                using (var archive = new ZipArchive(fileStream, ZipArchiveMode.Create))
                {
                    foreach (ExportEntry entry in plan.Entries)
                    {
                        token.ThrowIfCancellationRequested();
                        if (!File.Exists(entry.SourcePath))
                        {
                            result.Warnings.Add("文件已不存在，已跳过：" + entry.SourcePath);
                            continue;
                        }

                        ZipArchiveEntry zipEntry = archive.CreateEntry(entry.EntryName, request.Compression);
                        zipEntry.LastWriteTime = ClampZipTime(entry.LastWriteTime);
                        progressState.CurrentFile = entry.EntryName;
                        progress.Report(progressState);

                        using (var input = new FileStream(entry.SourcePath, FileMode.Open, FileAccess.Read, FileShare.Read,
                                   128 * 1024, FileOptions.SequentialScan))
                        using (Stream output = zipEntry.Open())
                        {
                            await CopyWithProgressAsync(input, output, progressState, progress, plan.TotalBytes,
                                token).ConfigureAwait(false);
                        }
                        progressState.CompletedFiles++;
                        result.FileCount++;
                        result.Bytes += entry.Length;
                        progress.Report(progressState);
                    }

                    if (plan.Manifest != null)
                    {
                        token.ThrowIfCancellationRequested();
                        progressState.CurrentFile = plan.ManifestEntryName;
                        progress.Report(progressState);
                        ZipArchiveEntry manifestEntry = archive.CreateEntry(plan.ManifestEntryName, CompressionLevel.Optimal);
                        using (Stream output = manifestEntry.Open())
                        {
                            byte[] data = Utf8WithBom.GetBytes(plan.Manifest);
                            await output.WriteAsync(data, 0, data.Length, token).ConfigureAwait(false);
                        }
                        long manifestBytes = Utf8WithBom.GetByteCount(plan.Manifest);
                        progressState.CompletedFiles++;
                        progressState.CompletedBytes += manifestBytes;
                        result.FileCount++;
                        result.Bytes += manifestBytes;
                        progress.Report(progressState);
                    }
                }
                return result;
            }
            catch
            {
                try
                {
                    if (File.Exists(destination)) File.Delete(destination);
                }
                catch (Exception)
                {
                }
                throw;
            }
        }

        private static async Task CopyWithProgressAsync(Stream input, Stream output, ExportProgress state,
            IProgress<ExportProgress> progress, long totalBytes, CancellationToken token)
        {
            byte[] buffer = new byte[128 * 1024];
            var stopwatch = Stopwatch.StartNew();
            long lastReport = 0;
            int read;
            while ((read = await input.ReadAsync(buffer, 0, buffer.Length, token).ConfigureAwait(false)) > 0)
            {
                token.ThrowIfCancellationRequested();
                await output.WriteAsync(buffer, 0, read, token).ConfigureAwait(false);
                state.CompletedBytes += read;
                if (stopwatch.ElapsedMilliseconds - lastReport >= 120)
                {
                    lastReport = stopwatch.ElapsedMilliseconds;
                    progress.Report(state);
                }
            }
        }

        private static string BuildManifest(ExportRequest request)
        {
            var sb = new StringBuilder();
            sb.AppendLine("编号,原图,缩略图,预览,.cache,.tn,.up");
            foreach (GalleryItem item in request.Items.OrderBy(i => i.Id, NaturalComparer.Instance))
            {
                var cells = new List<string>
                {
                    Escape(item.Id),
                    request.IncludeOriginal ? Escape(Path.GetFileName(item.OriginalPath)) : "",
                    request.IncludeThumbnail ? Escape(Path.GetFileName(item.ThumbnailPath)) : "",
                    request.IncludePreview ? Escape(Path.GetFileName(item.PreviewPath)) : "",
                    request.IncludeCache ? Escape(Path.GetFileName(item.CachePath)) : "",
                    request.IncludeTn ? Escape(Path.GetFileName(item.TnPath)) : "",
                    request.IncludeUp ? Escape(Path.GetFileName(item.UpPath)) : ""
                };
                sb.AppendLine(string.Join(",", cells));
            }
            return sb.ToString();
        }

        private static readonly Encoding Utf8WithBom = new UTF8Encoding(true);

        private static string Escape(string value)
        {
            if (string.IsNullOrEmpty(value)) return "";
            if (value.IndexOfAny(new[] { ',', '"', '\n', '\r' }) < 0) return value;
            return "\"" + value.Replace("\"", "\"\"") + "\"";
        }

        private static void AddEntry(ExportPlan plan, HashSet<string> names, string path, long length, string id)
        {
            if (string.IsNullOrEmpty(path)) return;
            if (!File.Exists(path)) return;
            string name = Path.GetFileName(path);
            if (string.IsNullOrEmpty(name)) return;
            if (!names.Add(name))
            {
                string extension = Path.GetExtension(name);
                string stem = Path.GetFileNameWithoutExtension(name);
                int suffix = 2;
                do
                {
                    name = stem + "_" + suffix++ + extension;
                } while (!names.Add(name));
                plan.Warnings.Add("ZIP 内存在同名文件，已改名：" + name);
            }
            plan.Entries.Add(new ExportEntry
            {
                SourcePath = path,
                EntryName = name,
                Length = length > 0 ? length : SafeLength(path),
                LastWriteTime = SafeTime(path)
            });
        }

        private static long SafeLength(string path)
        {
            try { return new FileInfo(path).Length; }
            catch (Exception) { return 0; }
        }

        private static DateTime SafeTime(string path)
        {
            try { return File.GetLastWriteTime(path); }
            catch (Exception) { return DateTime.Now; }
        }

        private static DateTimeOffset ClampZipTime(DateTime time)
        {
            if (time.Year < 1980) return new DateTimeOffset(1980, 1, 1, 0, 0, 0, TimeSpan.Zero);
            if (time.Year > 2107) return new DateTimeOffset(2107, 12, 31, 23, 59, 58, TimeSpan.Zero);
            return new DateTimeOffset(DateTime.SpecifyKind(time, DateTimeKind.Local));
        }
    }

    public sealed class ExportEntry
    {
        public string SourcePath { get; set; }
        public string EntryName { get; set; }
        public long Length { get; set; }
        public DateTime LastWriteTime { get; set; }
    }

    public sealed class ExportPlan
    {
        public List<ExportEntry> Entries { get; set; }
        public List<string> MissingItems { get; set; }
        public List<string> Warnings { get; set; }
        public string Manifest { get; set; }
        public string ManifestEntryName { get; set; }
        public long TotalBytes { get; set; }

        public ExportPlan()
        {
            Entries = new List<ExportEntry>();
            MissingItems = new List<string>();
            Warnings = new List<string>();
        }
    }
}
