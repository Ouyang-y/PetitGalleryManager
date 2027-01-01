using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.VisualBasic.FileIO;

namespace GalleryAssistant.Services
{
    public sealed class GalleryDeleteProgress
    {
        public int Processed { get; set; }
        public int Total { get; set; }
        public int Deleted { get; set; }
        public int Failed { get; set; }
        public string CurrentFile { get; set; }
    }

    public sealed class GalleryDeleteSummary
    {
        public int DeletedFiles { get; set; }
        public int FailedFiles { get; set; }
        public List<string> Errors { get; set; }

        public GalleryDeleteSummary()
        {
            Errors = new List<string>();
        }
    }

    public static class GalleryFileDeleteService
    {
        /// <summary>
        /// Shell file operations (especially the Recycle Bin) are safest on an STA thread.
        /// </summary>
        public static Task<GalleryDeleteSummary> DeleteFilesAsync(IEnumerable<string> paths, bool useRecycleBin,
            IProgress<GalleryDeleteProgress> progress, CancellationToken token)
        {
            List<string> snapshot = paths == null ? new List<string>() : paths.ToList();
            var completion = new TaskCompletionSource<GalleryDeleteSummary>();
            var thread = new Thread(() =>
            {
                try
                {
                    completion.SetResult(DeleteFiles(snapshot, useRecycleBin, progress, token));
                }
                catch (Exception ex)
                {
                    completion.SetException(ex);
                }
            });
            thread.IsBackground = true;
            thread.SetApartmentState(ApartmentState.STA);
            thread.Name = "GalleryFileDelete";
            thread.Start();
            return completion.Task;
        }

        public static GalleryDeleteSummary DeleteFiles(IEnumerable<string> paths, bool useRecycleBin,
            IProgress<GalleryDeleteProgress> progress, CancellationToken token)
        {
            var summary = new GalleryDeleteSummary();
            var distinct = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            if (paths != null)
            {
                foreach (string path in paths)
                {
                    if (!string.IsNullOrEmpty(path)) distinct.Add(path);
                }
            }
            List<string> files = distinct.ToList();
            var state = new GalleryDeleteProgress { Total = files.Count };
            int processed = 0;
            foreach (string path in files)
            {
                token.ThrowIfCancellationRequested();
                processed++;
                state.Processed = processed;
                state.CurrentFile = Path.GetFileName(path);
                try
                {
                    if (File.Exists(path))
                    {
                        if (useRecycleBin)
                        {
                            FileSystem.DeleteFile(path, UIOption.OnlyErrorDialogs,
                                RecycleOption.SendToRecycleBin, UICancelOption.DoNothing);
                        }
                        else
                        {
                            File.Delete(path);
                        }
                        summary.DeletedFiles++;
                    }
                }
                catch (Exception ex)
                {
                    summary.FailedFiles++;
                    summary.Errors.Add(Path.GetFileName(path) + "：" + ex.Message);
                }
                state.Deleted = summary.DeletedFiles;
                state.Failed = summary.FailedFiles;
                if (progress != null) progress.Report(state);
            }
            return summary;
        }
    }
}
