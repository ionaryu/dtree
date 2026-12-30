using DriveTree.Core.Models;
using DriveTree.Core.Scanning;

namespace DriveTree.Tests;

internal static class MftTreeAssemblerTests
{
    public static void Run()
    {
        TestRunner.Run("MFT assembler rebuilds folders, hard links, orphans and exclusions", () =>
        {
            const ushort seq = 1;
            var rootRef = MftRecordBuilder.Frn(5, 5);
            var usersRef = MftRecordBuilder.Frn(25, seq);
            var aliceRef = MftRecordBuilder.Frn(26, seq);
            var junctionRef = MftRecordBuilder.Frn(27, seq);
            var detachedRef = MftRecordBuilder.Frn(28, seq);

            var records = new List<(long Number, byte[] Bytes)>
            {
                // Directories
                (25, new MftRecordBuilder(seq, directory: true).AddStandardInformation(0x10)
                    .AddFileName(rootRef, "Users").Finish()),
                (26, new MftRecordBuilder(seq, directory: true).AddStandardInformation(0x10)
                    .AddFileName(usersRef, "Alice").Finish()),
                (27, new MftRecordBuilder(seq, directory: true).AddStandardInformation(0x10 | 0x400)
                    .AddFileName(usersRef, "Junction", flags: 0x400).Finish()),
                (28, new MftRecordBuilder(seq, directory: true).AddStandardInformation(0x10)
                    .AddFileName(MftRecordBuilder.Frn(999, seq), "Detached").Finish()),

                // NTFS metafile (record number below 24) must never appear in user totals.
                (6, new MftRecordBuilder(seq).AddStandardInformation(0x20)
                    .AddFileName(rootRef, "meta.bin").AddNonResidentData(1500, 2000).Finish()),

                // Ordinary files in Alice
                (30, new MftRecordBuilder(seq).AddStandardInformation(0x20)
                    .AddFileName(aliceRef, "movie.mkv").AddNonResidentData(100_000, 104_857).Finish()),
                (31, new MftRecordBuilder(seq).AddStandardInformation(0x20)
                    .AddFileName(aliceRef, "tiny.txt").AddResidentData(new byte[100]).Finish()),
                (37, new MftRecordBuilder(seq).AddStandardInformation(0x20)
                    .AddFileName(aliceRef, "DOSFILE.TXT", nameSpace: 2).AddResidentData(new byte[50]).Finish()),
                (38, new MftRecordBuilder(seq).AddStandardInformation(0x20)
                    .AddFileName(aliceRef, "longname.data", nameSpace: 1)
                    .AddFileName(aliceRef, "LONGNA~1.DAT", nameSpace: 2)
                    .AddNonResidentData(300, 500).Finish()),

                // Data header relocated to an extension record.
                (39, new MftRecordBuilder(seq).AddStandardInformation(0x20)
                    .AddFileName(aliceRef, "extended.bin").Finish()),
                (90, new MftRecordBuilder(seq, extension: true, baseReference: MftRecordBuilder.Frn(39, seq))
                    .AddNonResidentData(2500, 3000).Finish()),

                // One file with two hard links: counted in Alice, listed-but-aliased in root.
                (32, new MftRecordBuilder(seq).AddStandardInformation(0x20)
                    .AddFileName(aliceRef, "linkA.bin")
                    .AddFileName(rootRef, "linkB.bin")
                    .AddNonResidentData(4000, 5000).Finish()),

                // Files with missing or stale parent references go to the synthetic bucket.
                (33, new MftRecordBuilder(seq).AddStandardInformation(0x20)
                    .AddFileName(MftRecordBuilder.Frn(999, seq), "orphan.bin")
                    .AddNonResidentData(400, 700).Finish()),
                (34, new MftRecordBuilder(seq).AddStandardInformation(0x20)
                    .AddFileName(MftRecordBuilder.Frn(26, 2), "seqmismatch.bin")
                    .AddNonResidentData(600, 1000).Finish()),

                // Below a junction and below a detached directory: excluded from totals.
                (35, new MftRecordBuilder(seq).AddStandardInformation(0x20)
                    .AddFileName(junctionRef, "underjunction.bin").AddNonResidentData(700, 1200).Finish()),
                (36, new MftRecordBuilder(seq).AddStandardInformation(0x20)
                    .AddFileName(detachedRef, "underdetached.bin").AddNonResidentData(1400, 1500).Finish()),

                // Root-level file
                (41, new MftRecordBuilder(seq).AddStandardInformation(0x20)
                    .AddFileName(rootRef, "secondroot.bin").AddNonResidentData(1000, 1500).Finish())
            };

            var tracker = new ScanProgressTracker(ScanEngineUsed.NtfsMft, null, CancellationToken.None, @"C:\");
            var assembler = new MftTreeAssembler(@"C:\", rootRef, tracker);
            foreach (var (number, bytes) in records.OrderBy(r => r.Number))
                assembler.ProcessRecord(bytes, number, 512);

            var tree = assembler.Build();
            var root = tree.Root;
            var users = root.Directories.Single(d => d.Name == "Users");
            var alice = users.Directories.Single(d => d.Name == "Alice");
            var junction = users.Directories.Single(d => d.Name == "Junction");
            var orphanBucket = root.Directories.Single(d => d.IsSynthetic);

            Check.Equal(9, root.TotalFiles, "root counted files");
            Check.Equal(4, root.TotalDirectories, "root descendant folders");
            Check.Equal(116_557L, root.AllocatedSize, "root allocated total");
            Check.Equal(108_950L, root.LogicalSize, "root logical total");
            Check.Equal(113_357L, users.AllocatedSize, "Users allocated");
            Check.Equal(106_950L, alice.LogicalSize, "Alice logical");
            Check.Equal(6, alice.TotalFiles, "Alice counted files");
            Check.Equal(6, alice.Files.Count, "Alice lists no duplicate DOS alias");
            Check.True(alice.Files.Any(f => f.Name == "DOSFILE.TXT"), "DOS-only name kept");
            Check.True(alice.Files.Any(f => f.Name == "longname.data"), "long name kept");
            Check.True(alice.Files.All(f => f.Name != "LONGNA~1.DAT"), "DOS alias removed");
            Check.Equal(3000L, alice.Files.Single(f => f.Name == "extended.bin").AllocatedSize, "extension data used");
            Check.Equal(5000L, alice.Files.Single(f => f.Name == "linkA.bin").AllocatedSize, "primary hard link counted");
            Check.Equal(1, tree.HardLinkAliases, "hard link aliases");
            Check.Equal(1, root.Files.Count(f => f.Name == "linkB.bin" && !f.Counted), "root lists hard link alias");
            Check.True(!root.Files.Any(f => f.Name == "linkB.bin" && f.Counted), "alias is not counted");

            Check.True(junction.IsReparsePoint, "junction flagged");
            Check.Equal(0, junction.Directories.Count, "junction children not attached");
            Check.Equal(0L, junction.AllocatedSize, "junction has no counted bytes");

            Check.Equal(2, orphanBucket.TotalFiles, "orphan bucket files");
            Check.Equal(1700L, orphanBucket.AllocatedSize, "orphan bucket allocated");
            Check.True(orphanBucket.IsSynthetic, "bucket is virtual");
            Check.True(orphanBucket.Files.Any(f => f.Name == "seqmismatch.bin"), "sequence mismatch caught");

            Check.Equal(2L, tree.OrphanFiles, "orphan count");
            Check.Equal(3L, tree.ExcludedFiles, "excluded user/metafile count");
            Check.Equal(4700L, tree.ExcludedBytes, "excluded bytes");
            Check.True(!root.Directories.Any(d => d.Name == "Detached"), "detached folder not reachable");
            Check.Equal(0L, tree.InvalidRecords, "no invalid records");
            Check.Equal(17L, tree.TotalMftRecords, "all synthetic in-use records parsed");

            var rootRows = root.BuildEntries(SizeMetric.Allocated);
            Check.Equal("Users", rootRows[0].Name, "largest child sorted first");
            Check.True(rootRows.Any(r => r.Name == "linkB.bin" && r.IsHardLinkAlias), "alias row flagged");
            Check.True(rootRows.Any(r => r.Name == "연결 정보가 없는 항목" && r.IsSynthetic), "virtual bucket shown");
        });

        TestRunner.Run("MFT assembler rejects damaged in-use records and skips zero slots", () =>
        {
            var tracker = new ScanProgressTracker(ScanEngineUsed.NtfsMft, null, CancellationToken.None, @"C:\");
            var assembler = new MftTreeAssembler(@"C:\", MftRecordBuilder.Frn(5, 5), tracker);
            assembler.ProcessRecord(new byte[1024], 30, 512);

            var damaged = new MftRecordBuilder().AddFileName(MftRecordBuilder.Frn(5, 5), "torn.txt").Finish();
            damaged[510] ^= 0xFF; // break the update sequence trailer
            assembler.ProcessRecord(damaged, 31, 512);

            var tree = assembler.Build();
            Check.Equal(1L, tree.InvalidRecords, "torn in-use record is reported");
            Check.Equal(0, tree.Root.TotalFiles, "damaged record contributes nothing");
        });
    }
}
