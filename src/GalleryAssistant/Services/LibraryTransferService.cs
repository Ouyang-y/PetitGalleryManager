using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using GalleryAssistant.Models;

namespace GalleryAssistant.Services
{
    public sealed class LibraryOperationProgress
    {
        public string Message { get; set; }
        public int Done { get; set; }
        public int Total { get; set; }
        public string CurrentId { get; set; }
    }

    public sealed class ImportToBuiltInResult
    {
        public int ImportedIds { get; set; }
        public int SkippedDuplicateIds { get; set; }
        public int FailedIds { get; set; }
        public int ImportedFiles { get; set; }
        public List<string> Errors { get; set; }

        public ImportToBuiltInResult()
        {
            Errors = new List<string>();
        }
    }

    public sealed class ExportToExternalOptions
    {
        public bool ExportAll { get; set; }
        public bool Overwrite { get; set; }
        public bool DeleteBuiltIn { get; set; }
        public string DeleteMode { get; set; }
    }

    public sealed class ExportToExternalResult
    {
        public int CandidateIds { get; set; }
        public int ExportedIds { get; set; }
        public int OverwrittenIds { get; set; }
        public int SkippedDuplicateIds { get; set; }
        public int FailedIds { get; set; }
        public int DeletedBuiltInIds { get; set; }
        public int DeletedBuiltInFiles { get; set; }
        public List<string> IncompleteExternalIds { get; set; }
        public List<string> Errors { get; set; }

        public ExportToExternalResult()
        {
            IncompleteExternalIds = new List<string>();
            Errors = new List<string>();
        }
    }

    public static class LibraryTransferService
    {
        /// <summary>
        /// Copies only .cache/.tn/.up from selected external entries to the built-in UID folder.
        /// Existing built-in ids are skipped; the source is left untouched; no image is decoded.
        /// </summary>
        public static ImportToBuiltInResult ImportToBuiltIn(IList<GalleryItem> selectedItems,
            string builtInUidDir, ISet<string> existingBuiltInIds,
            IProgress<LibraryOperationProgress> progress, CancellationToken token, AlbumCapacity capacity = null)
        {
            if (string.IsNullOrEmpty(builtInUidDir)) throw new InvalidOperationException("内置图库目录无效。");
            var result = new ImportToBuiltInResult();
            var existing = new HashSet<string>(
                existingBuiltInIds ?? Enumerable.Empty<string>(), StringComparer.OrdinalIgnoreCase);
            capacity = capacity ?? new AlbumCapacity(existing.Select(id => AlbumKind.Unknown));
            if (capacity.Full) throw new InvalidOperationException("两类均无可用位置，请先核对待确认标签。");

            var distinct = new List<GalleryItem>();
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (GalleryItem item in selectedItems ?? Enumerable.Empty<GalleryItem>())
            {
                if (item != null && !string.IsNullOrEmpty(item.Id) && seen.Add(item.Id)) distinct.Add(item);
            }

            var warning = capacity.Check(distinct.Where(i => !existing.Contains(i.Id)));
            if (warning != null) throw new InvalidOperationException(warning);

            Directory.CreateDirectory(builtInUidDir);
            var state = new LibraryOperationProgress { Total = distinct.Count };
            int processed = 0;
            foreach (GalleryItem item in distinct)
            {
                token.ThrowIfCancellationRequested();
                processed++;
                state.Done = processed;
                state.CurrentId = item.Id;
                if (existing.Contains(item.Id))
                {
                    result.SkippedDuplicateIds++;
                }
                else
                {
                    int copied = 0;
                    foreach (ImageKind kind in ImageKindInfo.All)
                    {
                        string source = item.GetCompanionPath(kind);
                        if (string.IsNullOrEmpty(source) || !File.Exists(source)) continue;
                        string destination = Path.Combine(builtInUidDir, Path.GetFileName(source));
                        try
                        {
                            if (File.Exists(destination))
                            {
                                result.Errors.Add(item.Id + "：内置目录已存在 " + Path.GetFileName(source) + "，已跳过");
                                continue;
                            }
                            File.Copy(source, destination, false);
                            copied++;
                            result.ImportedFiles++;
                        }
                        catch (Exception ex)
                        {
                            result.Errors.Add(item.Id + "：" + Path.GetFileName(source) + " 复制失败：" + ex.Message);
                        }
                    }
                    if (copied > 0)
                    {
                        existing.Add(item.Id);
                        result.ImportedIds++;
                    }
                    else
                    {
                        result.FailedIds++;
                    }
                }
                state.Message = "正在导入 " + state.Done + " / " + state.Total;
                if (progress != null) progress.Report(state);
            }
            return result;
        }

        /// <summary>
        /// Exports the built-in UID library to the external UID library: copies the encrypted
        /// companions unchanged and writes their decrypted images into 已还原.
        /// </summary>
        public static ExportToExternalResult ExportToExternal(
            BuiltInLibrarySnapshot builtIn, ExternalLibrarySnapshot external, string uid,
            ExportToExternalOptions options,
            IProgress<LibraryOperationProgress> progress, CancellationToken token)
        {
            if (builtIn == null) throw new ArgumentNullException("builtIn");
            if (external == null) throw new ArgumentNullException("external");
            if (options == null) options = new ExportToExternalOptions();
            uint uidValue;
            if (!XorCrypto.TryParseUid(uid, out uidValue)) throw new InvalidOperationException("UID 无效，无法解密。");

            string externalUidDir = external.UidDir;
            if (string.IsNullOrEmpty(externalUidDir)) throw new InvalidOperationException("外置图库目录无效。");
            string restoredDir = string.IsNullOrEmpty(external.RestoredDir)
                ? LibraryPaths.GetRestoredDir(externalUidDir)
                : external.RestoredDir;
            Directory.CreateDirectory(externalUidDir);
            Directory.CreateDirectory(restoredDir);

            var externalIds = new HashSet<string>(
                external.Ids ?? Enumerable.Empty<string>(), StringComparer.OrdinalIgnoreCase);
            List<BuiltInEntry> candidates = options.ExportAll
                ? builtIn.Entries.ToList()
                : builtIn.Entries.Where(e => !externalIds.Contains(e.Id)).ToList();

            var result = new ExportToExternalResult { CandidateIds = candidates.Count };
            var deletionCandidates = new List<BuiltInEntry>();
            var state = new LibraryOperationProgress { Total = candidates.Count };
            int processed = 0;
            foreach (BuiltInEntry entry in candidates)
            {
                token.ThrowIfCancellationRequested();
                processed++;
                state.Done = processed;
                state.CurrentId = entry.Id;
                state.Message = "正在导出 " + entry.Id;
                bool duplicate = externalIds.Contains(entry.Id);
                bool incomplete = false;
                try
                {
                    if (duplicate && !options.Overwrite)
                    {
                        result.SkippedDuplicateIds++;
                    }
                    else
                    {
                        foreach (ImageKind kind in ImageKindInfo.All)
                        {
                            string source = entry.GetCompanionPath(kind);
                            if (string.IsNullOrEmpty(source) || !File.Exists(source)) continue;
                            string destination = Path.Combine(externalUidDir, Path.GetFileName(source));
                            File.Copy(source, destination, true);
                        }

                        foreach (ImageKind kind in ImageKindInfo.All)
                        {
                            string source = entry.GetCompanionPath(kind);
                            if (string.IsNullOrEmpty(source) || !File.Exists(source)) continue;
                            byte[] plain;
                            try
                            {
                                plain = XorCrypto.ReadAndDecrypt(source, uidValue);
                            }
                            catch (Exception ex)
                            {
                                result.Errors.Add(entry.Id + " " + ImageKindInfo.DisplayName(kind) +
                                                  " 解密失败：" + ex.Message);
                                incomplete = true;
                                continue;
                            }
                            DecodedImageFormat format = XorCrypto.DetectFormat(plain);
                            if (format == null)
                            {
                                result.Errors.Add(entry.Id + " " + ImageKindInfo.DisplayName(kind) +
                                                  "：解密结果不是 PNG/JPEG，UID 可能不正确");
                                incomplete = true;
                                continue;
                            }
                            if (duplicate && options.Overwrite)
                            {
                                foreach (string old in LibraryScanner.RoleFiles(restoredDir, entry.Id, kind).ToList())
                                {
                                    try { File.Delete(old); }
                                    catch (Exception ex)
                                    {
                                        result.Errors.Add("无法替换旧图片 " + Path.GetFileName(old) + "：" + ex.Message);
                                    }
                                }
                            }
                            string target = Path.Combine(restoredDir,
                                entry.Id + ImageKindInfo.Suffix(kind) + format.Extension);
                            LibraryService.WriteAtomicFile(target, plain);
                        }

                        if (duplicate && options.Overwrite) result.OverwrittenIds++;
                        else result.ExportedIds++;
                    }

                    if (!LibraryScanner.IsExternalComplete(externalUidDir, restoredDir, entry.Id))
                    {
                        incomplete = true;
                        result.IncompleteExternalIds.Add(entry.Id);
                        result.Errors.Add(entry.Id + "：外置图库中该编号的文件不完整，未删除内置数据");
                    }
                    if (incomplete)
                    {
                        if (!duplicate || options.Overwrite) result.FailedIds++;
                    }
                    else
                    {
                        deletionCandidates.Add(entry);
                    }
                }
                catch (OperationCanceledException)
                {
                    throw;
                }
                catch (Exception ex)
                {
                    result.FailedIds++;
                    result.Errors.Add(entry.Id + "：" + ex.Message);
                }
                if (progress != null) progress.Report(state);
            }

            if (options.DeleteBuiltIn && deletionCandidates.Count > 0)
            {
                var paths = new List<string>();
                foreach (BuiltInEntry entry in deletionCandidates)
                {
                    if (entry.AllFiles != null) paths.AddRange(entry.AllFiles);
                    else
                    {
                        if (!string.IsNullOrEmpty(entry.CachePath)) paths.Add(entry.CachePath);
                        if (!string.IsNullOrEmpty(entry.TnPath)) paths.Add(entry.TnPath);
                        if (!string.IsNullOrEmpty(entry.UpPath)) paths.Add(entry.UpPath);
                    }
                }
                bool useRecycle = !string.Equals(options.DeleteMode, "Permanent", StringComparison.OrdinalIgnoreCase);
                GalleryDeleteSummary deleted = GalleryFileDeleteService.DeleteFilesAsync(
                    paths, useRecycle, null, token).GetAwaiter().GetResult();
                result.DeletedBuiltInIds = deletionCandidates.Count;
                result.DeletedBuiltInFiles = deleted.DeletedFiles;
                result.Errors.AddRange(deleted.Errors.Select(e => "删除内置数据：" + e));
            }
            return result;
        }
    }
}
