using System.Buffers.Binary;
using System.Text;
using DriveTree.Core.Scanning;

namespace DriveTree.Tests;

internal static class MftParserTests
{
    public static void Run()
    {
        TestRunner.Run("MFT parser reads a non-resident file record and fixups", () =>
        {
            var record = new MftRecordBuilder(sequence: 3)
                .AddStandardInformation(0x20)
                .AddFileName(MftRecordBuilder.Frn(5, 5), "notes.txt")
                .AddNonResidentData(5000, 8192)
                .Finish();

            Check.True(MftParser.ApplyFixup(record, 512), "fixup succeeds");
            Check.True(BinaryPrimitives.ReadUInt16LittleEndian(record.AsSpan(510)) != 0xA55A, "sector 1 trailer restored");
            Check.True(BinaryPrimitives.ReadUInt16LittleEndian(record.AsSpan(1022)) != 0xA55A, "sector 2 trailer restored");
            Check.True(MftParser.TryParse(record, 42, out var parsed), "parse succeeds");
            Check.Equal(42L, parsed!.RecordNumber, "record number");
            Check.Equal((ushort)3, parsed.Sequence, "sequence");
            Check.True(!parsed.IsDirectory && !parsed.IsExtension, "file flags");
            Check.Equal(1, parsed.Names.Count, "one file name");
            Check.Equal("notes.txt", parsed.Names[0].Name, "name");
            Check.Equal(MftRecordBuilder.Frn(5, 5), parsed.Names[0].ParentReference, "parent reference");
            Check.Equal(5000L, parsed.LogicalSize, "logical size");
            Check.Equal(8192L, parsed.AllocatedSize, "allocated size");
            Check.Equal((uint)0x20, parsed.FileAttributes, "attributes");
        });

        TestRunner.Run("MFT fixup rejects a torn record", () =>
        {
            var record = new MftRecordBuilder().AddFileName(MftRecordBuilder.Frn(5, 5), "x").Finish();
            BinaryPrimitives.WriteUInt16LittleEndian(record.AsSpan(510), 0x1234);
            Check.True(!MftParser.ApplyFixup(record, 512), "torn trailer is rejected");
            Check.True(!MftParser.ApplyFixup(new byte[1024], 512), "non-FILE data is rejected");
        });

        TestRunner.Run("MFT resident data uses no extra clusters", () =>
        {
            var record = new MftRecordBuilder()
                .AddFileName(MftRecordBuilder.Frn(5, 5), "tiny.txt")
                .AddResidentData(Encoding.ASCII.GetBytes("hello"))
                .Finish();
            Check.True(MftParser.ApplyFixup(record, 512), "fixup");
            Check.True(MftParser.TryParse(record, 20, out var parsed), "parse");
            Check.True(parsed!.HasUnnamedData, "has data");
            Check.Equal(5L, parsed.LogicalSize, "logical size");
            Check.Equal(0L, parsed.AllocatedSize, "resident allocation");
        });

        TestRunner.Run("MFT compressed data uses its real allocation field", () =>
        {
            var record = new MftRecordBuilder()
                .AddFileName(MftRecordBuilder.Frn(5, 5), "packed.bin")
                .AddNonResidentData(10_000, 12_288, attributeFlags: 0x0001, totalAllocatedSize: 4096)
                .Finish();
            Check.True(MftParser.ApplyFixup(record, 512), "fixup");
            Check.True(MftParser.TryParse(record, 21, out var parsed), "parse");
            Check.Equal(10_000L, parsed!.LogicalSize, "logical");
            Check.Equal(4096L, parsed.AllocatedSize, "real allocated size");
        });

        TestRunner.Run("MFT extension record carries base reference and data size", () =>
        {
            var baseReference = MftRecordBuilder.Frn(42, 3);
            var record = new MftRecordBuilder(sequence: 3, extension: true, baseReference: baseReference)
                .AddNonResidentData(3000, 4096)
                .Finish();
            Check.True(MftParser.ApplyFixup(record, 512), "fixup");
            Check.True(MftParser.TryParse(record, 90, out var parsed), "parse");
            Check.True(parsed!.IsExtension, "extension flag");
            Check.Equal(baseReference, parsed.BaseRecordReference, "base reference");
            Check.True(parsed.HasUnnamedData, "data in extension");
            Check.Equal(4096L, parsed.AllocatedSize, "extension allocation");
        });

        TestRunner.Run("MFT free record is not parsed", () =>
        {
            var record = new MftRecordBuilder(inUse: false)
                .AddFileName(MftRecordBuilder.Frn(5, 5), "deleted.txt")
                .Finish();
            Check.True(MftParser.ApplyFixup(record, 512), "fixup works");
            Check.True(!MftParser.TryParse(record, 30, out _), "free slot returns false");
        });

        TestRunner.Run("MFT mapping pairs decode deltas, multi-byte values and sparse runs", () =>
        {
            byte[] runs =
            [
                0x11, 0x05, 0x10,       // len 5, delta +16  -> LCN 16
                0x11, 0x02, 0xF0,       // len 2, delta -16  -> LCN 0
                0x21, 0x04, 0x00, 0x01, // len 4, delta +256 -> LCN 256
                0x01, 0x03,             // sparse, len 3
                0x00
            ];
            var decoded = MftParser.ParseDataRuns(runs);
            Check.Equal(4, decoded.Count, "run count");
            Check.Equal(new MftDataRun(0, 16, 5, false), decoded[0], "first run");
            Check.Equal(new MftDataRun(5, 0, 2, false), decoded[1], "negative delta");
            Check.Equal(new MftDataRun(7, 256, 4, false), decoded[2], "two-byte delta");
            Check.Equal(new MftDataRun(11, -1, 3, true), decoded[3], "sparse run");
            Check.True(MftParser.ParseDataRuns([0x11, 0x05, 0x10, 0x21, 0x02, 0x00]).Count == 1, "truncated run list stops safely");
        });

        TestRunner.Run("$MFT record 0 exposes its complete run list", () =>
        {
            byte[] runs =
            [
                0x11, 0x02, 0x10, // len 2 at LCN 16
                0x11, 0x02, 0x10, // len 2 at LCN 32
                0x00
            ];
            var record = new MftRecordBuilder()
                .AddFileName(MftRecordBuilder.Frn(5, 5), "$MFT")
                .AddRawDataRuns(runs, 8192, 8192)
                .Finish();
            Check.True(MftParser.ApplyFixup(record, 512), "fixup");
            Check.True(MftParser.TryReadUnnamedDataRuns(record, out var decoded, out var dataSize), "read run list");
            Check.Equal(2, decoded.Count, "runs");
            Check.Equal(16L, decoded[0].Lcn, "first LCN");
            Check.Equal(32L, decoded[1].Lcn, "second LCN");
            Check.Equal(8192L, dataSize, "data size");
        });
    }
}
