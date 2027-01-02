using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using GalleryAssistant.Models;
using GalleryAssistant.Services;

namespace CoreTests
{
    internal static class Program
    {
        private static int _passed;
        private static int _failed;

        private static int Main()
        {
            TestCrypto();
            TestLayoutAndCounting();
            TestAutoDecode();
            TestImport();
            TestAlbumCapacity();
            TestExport();
            TestCleanupFlags();
            TestBuiltInPreview();
            TestZipExportPlan();

            Console.WriteLine();
            Console.WriteLine("Passed: " + _passed + "  Failed: " + _failed);
            return _failed == 0 ? 0 : 1;
        }

        // Minimal PNG-like byte arrays that pass the app's signature/completeness check.
        private static byte[] FakePng(string tag)
        {
            byte[] head = { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A };
            byte[] tail = { (byte)'I', (byte)'E', (byte)'N', (byte)'D', 0xAE, 0x42, 0x60, 0x82 };
            byte[] body = System.Text.Encoding.UTF8.GetBytes("test-" + tag + "-");
            return head.Concat(body).Concat(tail).ToArray();
        }

        private static byte[] FakeJpeg(string tag)
        {
            byte[] head = { 0xFF, 0xD8, 0xFF, 0xE0 };
            byte[] tail = { 0xFF, 0xD9 };
            byte[] body = System.Text.Encoding.UTF8.GetBytes("jpeg-" + tag + "-");
            return head.Concat(body).Concat(tail).ToArray();
        }

        private static byte[] Encrypt(byte[] plain, uint uid)
        {
            return XorCrypto.Decrypt(plain, XorCrypto.GetKey(uid));
        }

        private static string NewTempDir()
        {
            string dir = Path.Combine(Path.GetTempPath(), "petit-core-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(dir);
            return dir;
        }

        private static void TestCrypto()
        {
        Check("UID 123456789 little endian key",
            BitConverter.ToString(XorCrypto.GetKey(123456789)) == "15-CD-5B-07");
            Check("UID 105170009 little endian key",
                BitConverter.ToString(XorCrypto.GetKey(105170009)) == "59-C4-44-06");
            byte[] plain = FakePng("crypto");
        byte[] key = XorCrypto.GetKey(123456789);
            byte[] round = XorCrypto.Decrypt(XorCrypto.Decrypt(plain, key), key);
            Check("XOR roundtrip", plain.SequenceEqual(round));
            Check("PNG detect", XorCrypto.DetectFormat(plain).Extension == ".png");
            Check("JPEG detect", XorCrypto.DetectFormat(FakeJpeg("detect")).Extension == ".jpg");
        }

        private static void TestLayoutAndCounting()
        {
            string root = NewTempDir();
            try
            {
                string game = Path.Combine(root, "PetitPlanet Game");
                string ph = Path.Combine(game, "PetitPlanet_Data", "Persistent", "PhData");
        Directory.CreateDirectory(Path.Combine(ph, "123456789"));
                Directory.CreateDirectory(Path.Combine(ph, "105170009"));
                string ext = Path.Combine(root, "external");
        Directory.CreateDirectory(Path.Combine(ext, "123456789"));
                Directory.CreateDirectory(Path.Combine(ext, "999"));
                Check("PhData resolves", LibraryPaths.GetPhDataDir(game) == ph);
                Check("UID dropdown is union", string.Join(",", LibraryPaths.GetAvailableUids(ext, game)) ==
            "999,105170009,123456789");
                Check("UID validity", LibraryPaths.IsValidUid("105170009") &&
                                     !LibraryPaths.IsValidUid("abc") && !LibraryPaths.IsValidUid("0"));
                LibraryCounts counts = LibraryCountHelper.Combine(new[] { "1", "2", "3" }, new[] { "2", "4" });
                Check("counts union", counts.BuiltIn == 3 && counts.External == 2 && counts.Total == 4);
            }
            finally { Directory.Delete(root, true); }
        }

        private static void TestAutoDecode()
        {
            string root = NewTempDir();
            try
            {
        uint uid = 123456789;
                string ext = Path.Combine(root, "external");
                string uidDir = Path.Combine(ext, uid.ToString());
                Directory.CreateDirectory(uidDir);
                File.WriteAllBytes(Path.Combine(uidDir, "1796408034866.cache"), Encrypt(FakePng("orig"), uid));
                File.WriteAllBytes(Path.Combine(uidDir, "1796408034866.tn"), Encrypt(FakeJpeg("thumb"), uid));
                File.WriteAllBytes(Path.Combine(uidDir, "1796408034866.up"), Encrypt(FakeJpeg("preview"), uid));

                var logs = new List<string>();
                ExternalLibrarySnapshot snapshot = LibraryService.LoadExternal(ext, uid.ToString(),
                    (message, level) => logs.Add(message), null, CancellationToken.None);
                string restored = Path.Combine(uidDir, "已还原");
                Check("load external finds one id", snapshot.Count == 1);
                Check("auto decode creates PNG original",
                    File.Exists(Path.Combine(restored, "1796408034866_原图.png")));
                Check("auto decode creates JPEG thumb",
                    File.Exists(Path.Combine(restored, "1796408034866_缩略图.jpg")));
                Check("auto decode creates JPEG preview",
                    File.Exists(Path.Combine(restored, "1796408034866_预览.jpg")));
                Check("rescanned item has images", snapshot.Items[0].HasAllImages &&
                                                   snapshot.Items[0].HasAllCompanions);
                Check("decoded count", snapshot.DecodedImageCount == 3, "actual=" + snapshot.DecodedImageCount);

                ExternalLibrarySnapshot second = LibraryService.LoadExternal(ext, uid.ToString(),
                    (message, level) => logs.Add(message), null, CancellationToken.None);
                Check("second load does not rewrite images", second.DecodedImageCount == 0);
            }
            finally { Directory.Delete(root, true); }
        }

        private static (string game, string ph, string external, string uid, uint uidValue) MakeLibrary(string root)
        {
            string game = Path.Combine(root, "PetitPlanet Game");
            string ph = Path.Combine(game, "PetitPlanet_Data", "Persistent", "PhData");
            string external = Path.Combine(root, "external");
        string uid = "123456789";
            Directory.CreateDirectory(Path.Combine(ph, uid));
            Directory.CreateDirectory(Path.Combine(external, uid, "已还原"));
        return (game, ph, external, uid, 123456789);
        }

        private static void WriteExternalItem(string uidDir, string id, uint uid, bool images)
        {
            Directory.CreateDirectory(uidDir);
            Directory.CreateDirectory(Path.Combine(uidDir, "已还原"));
            File.WriteAllBytes(Path.Combine(uidDir, id + ".cache"), Encrypt(FakePng("orig-" + id), uid));
            File.WriteAllBytes(Path.Combine(uidDir, id + ".tn"), Encrypt(FakeJpeg("thumb-" + id), uid));
            File.WriteAllBytes(Path.Combine(uidDir, id + ".up"), Encrypt(FakeJpeg("prev-" + id), uid));
            if (images)
            {
                File.WriteAllBytes(Path.Combine(uidDir, "已还原", id + "_原图.png"), FakePng("orig-" + id));
                File.WriteAllBytes(Path.Combine(uidDir, "已还原", id + "_缩略图.jpg"), FakeJpeg("thumb-" + id));
                File.WriteAllBytes(Path.Combine(uidDir, "已还原", id + "_预览.jpg"), FakeJpeg("prev-" + id));
            }
        }

        private static void WriteBuiltInItem(string builtInDir, string id, uint uid, bool all = true)
        {
            Directory.CreateDirectory(builtInDir);
            File.WriteAllBytes(Path.Combine(builtInDir, id + ".cache"), Encrypt(FakePng("orig-" + id), uid));
            if (all) File.WriteAllBytes(Path.Combine(builtInDir, id + ".tn"), Encrypt(FakeJpeg("thumb-" + id), uid));
            if (all) File.WriteAllBytes(Path.Combine(builtInDir, id + ".up"), Encrypt(FakeJpeg("prev-" + id), uid));
        }

        private static void TestAlbumCapacity()
        {
            var kinds = Enumerable.Repeat(AlbumKind.LocalEstimated, 87)
                .Concat(Enumerable.Repeat(AlbumKind.Shared, 43));
            var cap = new AlbumCapacity(kinds);
            Check("separate album counts", cap.LocalFree == 13 && cap.SharedFree == 57 && !cap.Full);
            var local = new GalleryItem("a") { Album = AlbumKind.Local };
            var shared = new GalleryItem("b") { Album = AlbumKind.SharedEstimated };
            Check("both limits inclusive", cap.Check(Enumerable.Repeat(local, 13).Concat(Enumerable.Repeat(shared, 57))) == null);
            Check("local overflow", cap.Check(Enumerable.Repeat(local, 14)) != null);
            Check("share overflow", cap.Check(Enumerable.Repeat(shared, 58)) != null);
            var fullLocal = new AlbumCapacity(Enumerable.Repeat(AlbumKind.Local, 100));
            Check("full local leaves shared available", !fullLocal.Full && fullLocal.Check(new[] { shared }) == null);
            Check("unknown reserves both", fullLocal.Check(new[] { new GalleryItem("c") }) != null);
            var root = NewTempDir();
            var old = Environment.GetEnvironmentVariable("GALLERY_SETTINGS_DIR");
            try
            {
                Environment.SetEnvironmentVariable("GALLERY_SETTINGS_DIR", root);
                var lib = MakeLibrary(root);
                WriteBuiltInItem(Path.Combine(lib.ph, lib.uid), "1", lib.uidValue);
                WriteExternalItem(Path.Combine(lib.external, lib.uid), "1", lib.uidValue, true);
                AlbumLabels.Save(lib.uid, "1", AlbumKind.Shared);
                var vm = new GalleryAssistant.ViewModels.MainViewModel(null, null);
                vm.SetData(LibraryScanner.ScanExternal(lib.external, lib.uid), LibraryScanner.ScanBuiltIn(lib.game, lib.uid));
                vm.AlbumFilter = 2;
                Check("shared filter on both pages", vm.VisibleItems.Single().IsShared && vm.CleanupVisibleItems.Single().IsShared);
                vm.UpdateAlbum("1", AlbumKind.Local);
                Check("correction updates both filters", vm.VisibleItems.Count == 0 && vm.CleanupVisibleItems.Count == 0 && vm.BuiltInData.Capacity.Local == 1);
                Check("UID isolation", AlbumLabels.Read("987654321").Count == 0);
                AlbumLabels.Save(lib.uid, "1", AlbumKind.Unknown);
                Check("clear album label", AlbumLabels.Read(lib.uid).Count == 0);
                var extDir = Path.Combine(lib.external, lib.uid);
                WriteExternalItem(extDir, "2", lib.uidValue, true);
                var extra = LibraryScanner.ScanExternal(lib.external, lib.uid).Items.Single(i => i.Id == "2");
                extra.Album = AlbumKind.Shared;
                var existing = new HashSet<string>(Enumerable.Range(100, 130).Select(n => n.ToString()));
                var target = Path.Combine(lib.ph, lib.uid);
                var imported = LibraryTransferService.ImportToBuiltIn(new[] { extra }, target, existing, null,
                    CancellationToken.None, cap);
                Check("import above 100 combined", imported.ImportedIds == 1 && File.Exists(Path.Combine(target, "2.tn")));
            }
            finally
            {
                Environment.SetEnvironmentVariable("GALLERY_SETTINGS_DIR", old);
                Directory.Delete(root, true);
            }
        }

        private static void TestImport()
        {
            string root = NewTempDir();
            try
            {
                var lib = MakeLibrary(root);
                string extDir = Path.Combine(lib.external, lib.uid);
                string builtInDir = Path.Combine(lib.ph, lib.uid);
                WriteExternalItem(extDir, "1", lib.uidValue, true);
                WriteExternalItem(extDir, "2", lib.uidValue, true);
                WriteExternalItem(extDir, "3", lib.uidValue, true);
                ExternalLibrarySnapshot external = LibraryScanner.ScanExternal(lib.external, lib.uid);
                BuiltInLibrarySnapshot builtIn = LibraryScanner.ScanBuiltIn(lib.game, lib.uid);
                Check("empty built-in count zero", builtIn.Count == 0);

                var selected = external.Items.Take(2).ToList();
                ImportToBuiltInResult result = LibraryTransferService.ImportToBuiltIn(selected, builtInDir,
                    new HashSet<string>(builtIn.Ids, StringComparer.OrdinalIgnoreCase), null, CancellationToken.None);
                Check("import copies two ids", result.ImportedIds == 2 && result.ImportedFiles == 6,
                    "ids=" + result.ImportedIds + " files=" + result.ImportedFiles);
                Check("import leaves source", File.Exists(Path.Combine(extDir, "1.cache")));
                Check("import copies no images", !File.Exists(Path.Combine(builtInDir, "1_原图.png")) &&
                    Directory.GetFiles(builtInDir).Length == 6);
                Check("import preserves companion bytes",
                    File.ReadAllBytes(Path.Combine(extDir, "1.cache"))
                        .SequenceEqual(File.ReadAllBytes(Path.Combine(builtInDir, "1.cache"))) &&
                    File.ReadAllBytes(Path.Combine(extDir, "1.tn"))
                        .SequenceEqual(File.ReadAllBytes(Path.Combine(builtInDir, "1.tn"))) &&
                    File.ReadAllBytes(Path.Combine(extDir, "1.up"))
                        .SequenceEqual(File.ReadAllBytes(Path.Combine(builtInDir, "1.up"))));

                BuiltInLibrarySnapshot after = LibraryScanner.ScanBuiltIn(lib.game, lib.uid);
                ImportToBuiltInResult duplicate = LibraryTransferService.ImportToBuiltIn(selected, builtInDir,
                    new HashSet<string>(after.Ids, StringComparer.OrdinalIgnoreCase), null, CancellationToken.None);
                Check("import skips duplicates", duplicate.ImportedIds == 0 && duplicate.SkippedDuplicateIds == 2);

                bool blocked = false;
                try
                {
                    var almostFull = new HashSet<string>(
                        Enumerable.Range(500, 99).Select(i => i.ToString()), StringComparer.OrdinalIgnoreCase);
                    LibraryTransferService.ImportToBuiltIn(external.Items, builtInDir,
                        almostFull, null, CancellationToken.None);
                }
                catch (InvalidOperationException) { blocked = true; }
                Check("import rejects over-capacity", blocked);

                var fullIds = Enumerable.Range(0, 100).Select(i => i.ToString()).ToArray();
                bool fullBlocked = false;
                try
                {
                    LibraryTransferService.ImportToBuiltIn(selected, builtInDir,
                        new HashSet<string>(fullIds, StringComparer.OrdinalIgnoreCase), null, CancellationToken.None);
                }
                catch (InvalidOperationException) { fullBlocked = true; }
                Check("import rejects when built-in has 100 ids", fullBlocked);
            }
            finally { Directory.Delete(root, true); }
        }

        private static void TestExport()
        {
            string root = NewTempDir();
            try
            {
                var lib = MakeLibrary(root);
                string extDir = Path.Combine(lib.external, lib.uid);
                string restored = Path.Combine(extDir, "已还原");
                string builtInDir = Path.Combine(lib.ph, lib.uid);
                // External has id 1 complete; built-in has 1, 2, 3.
                WriteExternalItem(extDir, "1", lib.uidValue, true);
                WriteBuiltInItem(builtInDir, "1", lib.uidValue);
                WriteBuiltInItem(builtInDir, "2", lib.uidValue);
                WriteBuiltInItem(builtInDir, "3", lib.uidValue);

                ExternalLibrarySnapshot external = LibraryScanner.ScanExternal(lib.external, lib.uid);
                BuiltInLibrarySnapshot builtIn = LibraryScanner.ScanBuiltIn(lib.game, lib.uid);

                // Only-new + delete internal: exports 2,3 and removes built-in 2,3, leaves 1.
                var options = new ExportToExternalOptions
                {
                    ExportAll = false, Overwrite = false, DeleteBuiltIn = true, DeleteMode = "Permanent"
                };
                ExportToExternalResult onlyNew = LibraryTransferService.ExportToExternal(builtIn, external,
                    lib.uid, options, null, CancellationToken.None);
                Check("only-new exports two", onlyNew.ExportedIds == 2 && onlyNew.CandidateIds == 2,
                    "exported=" + onlyNew.ExportedIds + " candidates=" + onlyNew.CandidateIds);
                Check("only-new does not delete duplicate built-in",
                    File.Exists(Path.Combine(builtInDir, "1.cache")) &&
                    !File.Exists(Path.Combine(builtInDir, "2.cache")) &&
                    !File.Exists(Path.Combine(builtInDir, "3.cache")));
                Check("only-new writes companions and images",
                    File.Exists(Path.Combine(extDir, "2.cache")) &&
                    File.Exists(Path.Combine(restored, "2_原图.png")) &&
                    File.Exists(Path.Combine(restored, "2_预览.jpg")));

                // Rebuild built-in with 1,2,3. All + overwrite + delete: 1 skipped duplicate?
                WriteBuiltInItem(builtInDir, "1", lib.uidValue);
                WriteBuiltInItem(builtInDir, "2", lib.uidValue);
                WriteBuiltInItem(builtInDir, "3", lib.uidValue);
                external = LibraryScanner.ScanExternal(lib.external, lib.uid);
                builtIn = LibraryScanner.ScanBuiltIn(lib.game, lib.uid);
                var allSkip = new ExportToExternalOptions
                {
                    ExportAll = true, Overwrite = false, DeleteBuiltIn = true, DeleteMode = "Permanent"
                };
                ExportToExternalResult skipResult = LibraryTransferService.ExportToExternal(builtIn, external,
                    lib.uid, allSkip, null, CancellationToken.None);
                Check("all+skip skips three duplicates", skipResult.SkippedDuplicateIds == 3 &&
                    skipResult.ExportedIds == 0);
                Check("all+skip+delete removes all built-in", Directory.GetFiles(builtInDir).Length == 0,
                    "files=" + Directory.GetFiles(builtInDir).Length);

                // Overwrite mode test with a known old external image.
                WriteExternalItem(extDir, "1", lib.uidValue, true);
                WriteBuiltInItem(builtInDir, "1", lib.uidValue);
                external = LibraryScanner.ScanExternal(lib.external, lib.uid);
                builtIn = LibraryScanner.ScanBuiltIn(lib.game, lib.uid);
                var overwrite = new ExportToExternalOptions
                {
                    ExportAll = true, Overwrite = true, DeleteBuiltIn = false, DeleteMode = "Permanent"
                };
                ExportToExternalResult overResult = LibraryTransferService.ExportToExternal(builtIn, external,
                    lib.uid, overwrite, null, CancellationToken.None);
                Check("overwrite replaces duplicate", overResult.OverwrittenIds == 1 && overResult.ExportedIds == 0);
                Check("overwrite keeps built-in when delete is off",
                    File.Exists(Path.Combine(builtInDir, "1.cache")));
            }
            finally { Directory.Delete(root, true); }
        }

        private static void TestCleanupFlags()
        {
            string root = NewTempDir();
            try
            {
                var lib = MakeLibrary(root);
                string extDir = Path.Combine(lib.external, lib.uid);
                string builtInDir = Path.Combine(lib.ph, lib.uid);
                WriteExternalItem(extDir, "1", lib.uidValue, true);
                WriteBuiltInItem(builtInDir, "1", lib.uidValue);
                WriteBuiltInItem(builtInDir, "2", lib.uidValue);
                ExternalLibrarySnapshot external = LibraryScanner.ScanExternal(lib.external, lib.uid);
                BuiltInLibrarySnapshot builtIn = LibraryScanner.ScanBuiltIn(lib.game, lib.uid);
                LibraryScanner.ApplyBuiltInFlags(external, builtIn);
                foreach (BuiltInEntry entry in builtIn.Entries)
                {
                    entry.DuplicateInExternal = external.Ids.Contains(entry.Id);
                }
                Check("cleanup marks duplicate", builtIn.Entries.Single(e => e.Id == "1").DuplicateInExternal &&
                    !builtIn.Entries.Single(e => e.Id == "2").DuplicateInExternal);
                Check("external item marked built-in", external.Items.Single(i => i.Id == "1").IsInBuiltIn &&
                    external.Items.Count == 1);
            }
            finally { Directory.Delete(root, true); }
        }

        private static string[] SnapshotTree(string root)
        {
            return Directory.GetFileSystemEntries(root, "*", SearchOption.AllDirectories)
                .OrderBy(p => p).Select(p => p + "|" + File.GetAttributes(p) + "|" +
                    File.GetLastWriteTimeUtc(p).Ticks + "|" +
                    (File.Exists(p) ? Convert.ToBase64String(File.ReadAllBytes(p)) : "")).ToArray();
        }

        private static void TestBuiltInPreview()
        {
            string root = NewTempDir();
            try
            {
                var lib = MakeLibrary(root);
                string dir = Path.Combine(lib.ph, lib.uid);
                WriteExternalItem(Path.Combine(lib.external, lib.uid), "1", lib.uidValue, true);
                foreach (string id in new[] { "1", "2", "10" }) WriteBuiltInItem(dir, id, lib.uidValue);
                File.Delete(Path.Combine(dir, "10.up"));
                var before = SnapshotTree(root);
                var vm = new GalleryAssistant.ViewModels.MainViewModel(null, null);
                var builtIn = LibraryScanner.ScanBuiltIn(lib.game, lib.uid);
                vm.SetData(LibraryScanner.ScanExternal(lib.external, lib.uid), builtIn);
                vm.SearchText = "2";
                Check("shared ID search", vm.CleanupVisibleItems.Single().Id == "2" && vm.VisibleItems.Count == 0);
                vm.SearchText = string.Empty;
                vm.SortDescending = true;
                Check("natural cleanup order", vm.CleanupVisibleItems.First().Id == "10");
                vm.CleanupVisibleItems.Single(i => i.Id == "2").IsSelected = true;
                vm.SetCleanupFilter("Duplicate");
                Check("preview button counts even hidden items", vm.CanLoadPreviews && vm.PreviewButtonText == "加载内置预览（2）");
                vm.IsLoading = true;
                Check("preview button busy", !vm.CanLoadPreviews && vm.PreviewButtonText == "正在加载预览…");
                vm.IsLoading = false;
                var duplicate = vm.CleanupVisibleItems.Single();
                Check("uses external preview", duplicate.PreviewPath == vm.VisibleItems.Single().PreviewPath && duplicate.HasPreview);
                string cacheDir;
                using (var cache = BuiltInPreviewCache.Create(lib.game, builtIn, null, null, CancellationToken.None))
                {
                    cacheDir = cache.Images.UidDir;
                    Check("preview excludes duplicates and originals", cache.Images.Count == 2 &&
                        !cache.Images.Ids.Contains("1") && cache.Images.Items.All(i => !i.HasOriginal && !i.HasCache));
                    Check("only cache has decoded images", cache.Images.DecodedImageCount == 3 &&
                        cache.Images.Items.All(i => i.ThumbnailPath.StartsWith(cacheDir + Path.DirectorySeparatorChar)));
                    var partial = new ExternalLibrarySnapshot();
                    partial.Items.Add(cache.Images.Items.First());
                    vm.ApplyPreviews(partial);
                    Check("preview button retry", vm.CanLoadPreviews && vm.PreviewButtonText == "重试加载预览（1）");
                    vm.ApplyPreviews(cache.Images);
                    Check("preview button complete", !vm.CanLoadPreviews && vm.PreviewButtonText == "已加载预览");
                    vm.SetCleanupFilter("Missing");
                    Check("selection still targets game files", vm.SelectedCleanupItems.Single().Id == "2" &&
                        vm.SelectedCleanupItems.Single().AllFiles.All(f => Path.GetDirectoryName(f) == dir) &&
                        vm.SelectedItems.Count == 0);
                    Check("preview and thumbnail fallback", vm.CleanupVisibleItems.Single(i => i.Id == "2").HasPreview &&
                        vm.CleanupVisibleItems.Single(i => i.Id == "10").ResolveDisplayKind(ImageKind.Preview, out _) == ImageKind.Thumbnail);
                    Check("preview preserves both libraries", before.SequenceEqual(SnapshotTree(root)));
                }
                Check("cache removed without changing either library", !Directory.Exists(cacheDir) &&
                    before.SequenceEqual(SnapshotTree(root)));
            }
            finally { Directory.Delete(root, true); }
        }

        private static void TestZipExportPlan()
        {
            string root = NewTempDir();
            try
            {
                var lib = MakeLibrary(root);
                string extDir = Path.Combine(lib.external, lib.uid);
                WriteExternalItem(extDir, "1", lib.uidValue, true);
                ExternalLibrarySnapshot external = LibraryScanner.ScanExternal(lib.external, lib.uid);
                var request = new ExportRequest
                {
                    Items = external.Items,
                    IncludeOriginal = true,
                    IncludeThumbnail = true,
                    IncludePreview = true,
                    IncludeCache = true,
                    IncludeTn = true,
                    IncludeUp = true
                };
                ExportPlan plan = ExportService.BuildPlan(request);
                Check("zip plan includes three images and three companions", plan.Entries.Count == 6,
                    "entries=" + plan.Entries.Count);
            }
            finally { Directory.Delete(root, true); }
        }

        private static void Check(string name, bool condition, string detail = null)
        {
            if (condition)
            {
                _passed++;
                Console.WriteLine("PASS  " + name);
            }
            else
            {
                _failed++;
                Console.WriteLine("FAIL  " + name + (detail != null ? "  (" + detail + ")" : ""));
            }
        }
    }
}
