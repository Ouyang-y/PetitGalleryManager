using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using GalleryAssistant.Models;

namespace GalleryAssistant.Services
{
    public sealed class LibraryLoadProgress
    {
        public string Message { get; set; }
        public int Done { get; set; }
        public int Total { get; set; }
    }

    public static class LibraryService
    {
        /// <summary>
        /// Loads an external UID library and fills in any missing decoded images from the
        /// encrypted companions. Built-in data is never decoded here.
        /// </summary>
        public static ExternalLibrarySnapshot LoadExternal(string externalRoot, string uid,
            Action<string, LogLevel> log, IProgress<LibraryLoadProgress> progress, CancellationToken token)
        {
            ExternalLibrarySnapshot snapshot = LibraryScanner.ScanExternal(externalRoot, uid);
            if (snapshot.Items.Count == 0) return snapshot;
            if (string.IsNullOrEmpty(snapshot.RestoredDir))
            {
                snapshot.RestoredDir = LibraryPaths.GetRestoredDir(snapshot.UidDir);
            }

            uint uidValue;
            if (!XorCrypto.TryParseUid(uid, out uidValue))
            {
                Report(log, "UID 无效，无法自动解码缺失图片：" + uid, LogLevel.Error);
                return snapshot;
            }

            var tasks = new List<KeyValuePair<GalleryItem, ImageKind>>();
            foreach (GalleryItem item in snapshot.Items)
            {
                foreach (ImageKind kind in ImageKindInfo.All)
                {
                    if (item.Has(kind)) continue;
                    if (!string.IsNullOrEmpty(item.GetCompanionPath(kind)))
                        tasks.Add(new KeyValuePair<GalleryItem, ImageKind>(item, kind));
                }
            }
            if (tasks.Count == 0) return snapshot;

            try
            {
                Directory.CreateDirectory(snapshot.RestoredDir);
            }
            catch (Exception ex)
            {
                Report(log, "无法创建已还原目录：" + ex.Message, LogLevel.Error);
                return snapshot;
            }

            var state = new LibraryLoadProgress
            {
                Message = "正在补齐缺失图片…",
                Total = tasks.Count,
                Done = 0
            };
            if (progress != null) progress.Report(state);
            token.ThrowIfCancellationRequested();

            int decoded = 0;
            int failed = 0;
            foreach (var task in tasks)
            {
                token.ThrowIfCancellationRequested();
                GalleryItem item = task.Key;
                ImageKind kind = task.Value;
                string companion = item.GetCompanionPath(kind);
                try
                {
                    byte[] plain = XorCrypto.ReadAndDecrypt(companion, uidValue);
                    DecodedImageFormat format = XorCrypto.DetectFormat(plain);
                    if (format == null)
                    {
                        failed++;
                        Report(log, item.Id + " " + ImageKindInfo.DisplayName(kind) +
                                    "：解密后不是可识别的 PNG/JPEG，请确认 UID 是否正确", LogLevel.Error);
                    }
                    else
                    {
                        if (!format.IsComplete)
                        {
                            Report(log, item.Id + " " + ImageKindInfo.DisplayName(kind) +
                                        "：警告，图片结构校验失败", LogLevel.Warning);
                        }
                        string target = Path.Combine(snapshot.RestoredDir,
                            item.Id + ImageKindInfo.Suffix(kind) + format.Extension);
                        WriteAtomicFile(target, plain);
                        snapshot.DecodedImageCount++;
                        decoded++;
                    }
                }
                catch (OperationCanceledException)
                {
                    throw;
                }
                catch (Exception ex)
                {
                    failed++;
                    Report(log, item.Id + " " + ImageKindInfo.DisplayName(kind) + " 解码失败：" + ex.Message,
                        LogLevel.Error);
                }
                state.Done++;
                state.Message = "正在补齐缺失图片 " + state.Done + " / " + state.Total;
                if (progress != null) progress.Report(state);
            }

            if (decoded > 0)
            {
                snapshot = LibraryScanner.ScanExternal(externalRoot, uid);
                snapshot.DecodedImageCount = decoded;
            }
            if (failed > 0)
            {
                Report(log, "缺失图片自动补齐完成：成功 " + decoded + " 张，失败 " + failed + " 张", LogLevel.Warning);
            }
            else if (decoded > 0)
            {
                Report(log, "缺失图片自动补齐完成：解密 " + decoded + " 张。", LogLevel.Info);
            }
            return snapshot;
        }

        public static void ApplyBuiltInFlags(ExternalLibrarySnapshot external, BuiltInLibrarySnapshot builtIn)
        {
            LibraryScanner.ApplyBuiltInFlags(external, builtIn);
        }

        public static void WriteAtomicFile(string target, byte[] data)
        {
            string temp = target + "." + Guid.NewGuid().ToString("N") + ".tmp";
            try
            {
                File.WriteAllBytes(temp, data);
                if (File.Exists(target)) File.Delete(target);
                File.Move(temp, target);
            }
            finally
            {
                try { if (File.Exists(temp)) File.Delete(temp); }
                catch (Exception) { }
            }
        }

        private static void Report(Action<string, LogLevel> log, string message, LogLevel level)
        {
            if (log != null) log(message, level);
        }
    }
}
