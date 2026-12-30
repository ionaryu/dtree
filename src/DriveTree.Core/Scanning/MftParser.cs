using System.Buffers.Binary;
using System.Text;

namespace DriveTree.Core.Scanning;

public readonly record struct MftDataRun(long Vcn, long Lcn, long ClusterCount, bool IsSparse);

public readonly record struct MftNameLink(ulong ParentReference, string Name, byte Namespace, uint Flags);

/// <summary>The parts of one in-use NTFS FILE record DriveTree needs.</summary>
public sealed class ParsedMftRecord
{
    public long RecordNumber { get; init; }

    public ushort Sequence { get; init; }

    public ushort HardLinkCount { get; init; }

    public bool IsDirectory { get; init; }

    public bool IsExtension { get; init; }

    public ulong BaseRecordReference { get; init; }

    public List<MftNameLink> Names { get; } = [];

    public bool HasUnnamedData { get; set; }

    /// <summary>Logical size of the unnamed $DATA stream, when its VCN 0 header lives in this record.</summary>
    public long LogicalSize { get; set; }

    /// <summary>Bytes actually allocated for the unnamed $DATA stream.</summary>
    public long AllocatedSize { get; set; }

    public uint FileAttributes { get; set; }

    public long LastWriteFileTime { get; set; }

    public bool IsReparsePoint => (FileAttributes & 0x400) != 0 || Names.Exists(static n => (n.Flags & 0x400) != 0);

    public long ParentRecordNumber(ulong parentReference) => (long)(parentReference & 0x0000FFFFFFFFFFFFUL);
}

/// <summary>
/// Pure NTFS record parser. Fixups are applied separately so the caller can reuse a read buffer.
/// Layout references: FILE record header, resident/non-resident attribute headers and $FILE_NAME.
/// </summary>
public static class MftParser
{
    public const uint AttrStandardInformation = 0x10;
    public const uint AttrAttributeList = 0x20;
    public const uint AttrFileName = 0x30;
    public const uint AttrData = 0x80;
    public const uint AttrEnd = 0xFFFFFFFF;

    private const ushort FlagInUse = 0x0001;
    private const ushort FlagDirectory = 0x0002;
    private const int NonResidentHeaderSize = 0x40;
    private const int NonResidentExtendedHeaderSize = 0x48;

    /// <summary>
    /// Applies the update-sequence (fixup) array in place. Returns false for a torn or malformed
    /// record instead of silently exposing stale sector-tail bytes.
    /// </summary>
    public static bool ApplyFixup(Span<byte> record, int bytesPerSector)
    {
        if (record.Length < 0x30 || bytesPerSector <= 0)
            return false;

        if (record[0] != (byte)'F' || record[1] != (byte)'I' || record[2] != (byte)'L' || record[3] != (byte)'E')
            return false;

        var usaOffset = BinaryPrimitives.ReadUInt16LittleEndian(record[4..]);
        var usaCount = BinaryPrimitives.ReadUInt16LittleEndian(record[6..]);
        if (usaOffset < 0x2A || usaCount < 2)
            return false;

        var sectorCount = (record.Length + bytesPerSector - 1) / bytesPerSector;
        if (usaCount < sectorCount + 1)
            return false;
        if (usaOffset + usaCount * 2 > record.Length)
            return false;

        var updateSequenceNumber = BinaryPrimitives.ReadUInt16LittleEndian(record[usaOffset..]);
        for (var i = 1; i < usaCount; i++)
        {
            var sectorEnd = i * bytesPerSector;
            if (sectorEnd > record.Length)
                return false;

            var trailer = record[(sectorEnd - 2)..];
            if (BinaryPrimitives.ReadUInt16LittleEndian(trailer) != updateSequenceNumber)
                return false;

            var original = BinaryPrimitives.ReadUInt16LittleEndian(record[(usaOffset + i * 2)..]);
            BinaryPrimitives.WriteUInt16LittleEndian(trailer, original);
        }

        return true;
    }

    /// <summary>Parses an in-use base or extension record after fixups have been applied.</summary>
    public static bool TryParse(ReadOnlySpan<byte> record, long recordNumber, out ParsedMftRecord? parsed)
    {
        parsed = null;
        if (record.Length < 0x38)
            return false;
        if (record[0] != (byte)'F' || record[1] != (byte)'I' || record[2] != (byte)'L' || record[3] != (byte)'E')
            return false;

        var flags = BinaryPrimitives.ReadUInt16LittleEndian(record[0x16..]);
        if ((flags & FlagInUse) == 0)
            return false;

        var firstAttribute = BinaryPrimitives.ReadUInt16LittleEndian(record[0x14..]);
        var usedSize = BinaryPrimitives.ReadUInt32LittleEndian(record[0x18..]);
        if (firstAttribute < 0x2A || firstAttribute >= record.Length)
            return false;

        var baseReference = BinaryPrimitives.ReadUInt64LittleEndian(record[0x20..]);
        var parsedRecord = new ParsedMftRecord
        {
            RecordNumber = recordNumber,
            Sequence = BinaryPrimitives.ReadUInt16LittleEndian(record[0x10..]),
            HardLinkCount = BinaryPrimitives.ReadUInt16LittleEndian(record[0x12..]),
            IsDirectory = (flags & FlagDirectory) != 0,
            BaseRecordReference = baseReference,
            IsExtension = (baseReference & 0x0000FFFFFFFFFFFFUL) != 0
        };
        parsed = parsedRecord;

        var end = usedSize >= firstAttribute && usedSize <= record.Length ? (int)usedSize : record.Length;
        var offset = (int)firstAttribute;
        while (offset + 4 <= end)
        {
            var type = BinaryPrimitives.ReadUInt32LittleEndian(record[offset..]);
            if (type == AttrEnd)
                break;
            if (offset + 8 > end)
                break;

            var length = BinaryPrimitives.ReadUInt32LittleEndian(record[(offset + 4)..]);
            if (length < 16 || offset + length > end)
                break;
            var attribute = record.Slice(offset, (int)length);
            var nonResident = attribute[8];
            var nameLength = attribute[9];

            if (type == AttrFileName && nonResident == 0)
                ReadFileName(attribute, parsedRecord);
            else if (type == AttrStandardInformation && nonResident == 0)
                ReadStandardInformation(attribute, parsedRecord);
            else if (type == AttrData && nameLength == 0)
                ReadData(attribute, nonResident, parsedRecord);

            offset += (int)length;
        }

        return true;
    }

    /// <summary>Decodes NTFS mapping pairs into physical extents, tracking the virtual cluster number.</summary>
    public static List<MftDataRun> ParseDataRuns(ReadOnlySpan<byte> buffer)
    {
        var runs = new List<MftDataRun>();
        var pos = 0;
        long currentLcn = 0;
        long currentVcn = 0;

        while (pos < buffer.Length)
        {
            var header = buffer[pos++];
            if (header == 0)
                break;

            var lengthSize = header & 0x0F;
            var offsetSize = (header >> 4) & 0x0F;
            if (lengthSize is 0 or > 8 || offsetSize > 8 || pos + lengthSize + offsetSize > buffer.Length)
                break;

            var clusterCount = ReadUnsigned(buffer.Slice(pos, lengthSize));
            pos += lengthSize;
            if (clusterCount <= 0)
                break;

            if (offsetSize == 0)
            {
                runs.Add(new MftDataRun(currentVcn, -1, clusterCount, true));
                currentVcn += clusterCount;
                continue;
            }

            var delta = ReadSigned(buffer.Slice(pos, offsetSize));
            pos += offsetSize;
            currentLcn += delta;
            if (currentLcn < 0)
                break;

            runs.Add(new MftDataRun(currentVcn, currentLcn, clusterCount, false));
            currentVcn += clusterCount;
        }

        return runs;
    }

    /// <summary>
    /// Reads the mapping pairs of the unnamed, non-resident $DATA attribute in MFT record 0
    /// (the $MFT file itself). The run list is required to read the rest of the table.
    /// </summary>
    public static bool TryReadUnnamedDataRuns(ReadOnlySpan<byte> record, out List<MftDataRun> runs, out long dataSize)
    {
        runs = [];
        dataSize = 0;
        if (record.Length < 0x38 || record[0] != (byte)'F' || record[1] != (byte)'I' || record[2] != (byte)'L' || record[3] != (byte)'E')
            return false;

        var firstAttribute = BinaryPrimitives.ReadUInt16LittleEndian(record[0x14..]);
        if (firstAttribute < 0x2A || firstAttribute >= record.Length)
            return false;

        var offset = (int)firstAttribute;
        while (offset + 8 <= record.Length)
        {
            var type = BinaryPrimitives.ReadUInt32LittleEndian(record[offset..]);
            if (type == AttrEnd)
                break;

            var length = BinaryPrimitives.ReadUInt32LittleEndian(record[(offset + 4)..]);
            if (length < 16 || offset + length > record.Length)
                break;

            if (type == AttrData && record[offset + 9] == 0 && record[offset + 8] == 1 && length >= NonResidentHeaderSize)
            {
                var startVcn = BinaryPrimitives.ReadInt64LittleEndian(record[(offset + 0x10)..]);
                if (startVcn != 0)
                    return false;

                var runOffset = BinaryPrimitives.ReadUInt16LittleEndian(record[(offset + 0x20)..]);
                dataSize = Math.Max(0, BinaryPrimitives.ReadInt64LittleEndian(record[(offset + 0x30)..]));
                if (runOffset < NonResidentHeaderSize || runOffset >= length)
                    return false;

                runs = ParseDataRuns(record.Slice(offset + runOffset, (int)length - runOffset));
                return runs.Count > 0;
            }

            offset += (int)length;
        }

        return false;
    }

    private static void ReadFileName(ReadOnlySpan<byte> attribute, ParsedMftRecord parsed)
    {
        if (!TryGetResidentValue(attribute, out var value) || value.Length < 0x42)
            return;

        var parentReference = BinaryPrimitives.ReadUInt64LittleEndian(value);
        var flags = BinaryPrimitives.ReadUInt32LittleEndian(value[0x38..]);
        var nameLength = value[0x40];
        var nameSpace = value[0x41];
        if (nameLength == 0 || nameLength > 255 || 0x42 + nameLength * 2 > value.Length)
            return;

        var name = Encoding.Unicode.GetString(value.Slice(0x42, nameLength * 2));
        if (name is "." or "..")
            return;

        parsed.Names.Add(new MftNameLink(parentReference, name, nameSpace, flags));
        if (parsed.LastWriteFileTime == 0)
            parsed.LastWriteFileTime = BinaryPrimitives.ReadInt64LittleEndian(value[0x10..]);
    }

    private static void ReadStandardInformation(ReadOnlySpan<byte> attribute, ParsedMftRecord parsed)
    {
        if (!TryGetResidentValue(attribute, out var value) || value.Length < 0x24)
            return;

        parsed.FileAttributes = BinaryPrimitives.ReadUInt32LittleEndian(value[0x20..]);
        if (parsed.LastWriteFileTime == 0)
            parsed.LastWriteFileTime = BinaryPrimitives.ReadInt64LittleEndian(value[0x08..]);
    }

    private static void ReadData(ReadOnlySpan<byte> attribute, byte nonResident, ParsedMftRecord parsed)
    {
        if (parsed.HasUnnamedData)
            return;

        if (nonResident == 0)
        {
            if (attribute.Length < 0x18)
                return;
            var valueLength = BinaryPrimitives.ReadUInt32LittleEndian(attribute[0x10..]);
            parsed.HasUnnamedData = true;
            parsed.LogicalSize = valueLength;
            // Resident data is stored inside the MFT record, so it allocates no clusters of its own.
            parsed.AllocatedSize = 0;
            return;
        }

        if (attribute.Length < NonResidentHeaderSize)
            return;

        // Non-zero starting VCNs describe later extents of the same stream; sizes live in the VCN 0 header.
        var startVcn = BinaryPrimitives.ReadInt64LittleEndian(attribute[0x10..]);
        if (startVcn != 0)
            return;

        var logical = BinaryPrimitives.ReadInt64LittleEndian(attribute[0x30..]);
        var allocated = BinaryPrimitives.ReadInt64LittleEndian(attribute[0x28..]);
        var attributeFlags = BinaryPrimitives.ReadUInt16LittleEndian(attribute[0x0C..]);
        const ushort compressedOrSparse = 0x0001 | 0x8000;
        if ((attributeFlags & compressedOrSparse) != 0 && attribute.Length >= NonResidentExtendedHeaderSize)
        {
            // NTFS stores the real on-disk allocation of compressed/sparse streams at 0x40.
            allocated = BinaryPrimitives.ReadInt64LittleEndian(attribute[0x40..]);
        }

        parsed.HasUnnamedData = true;
        parsed.LogicalSize = Math.Max(0, logical);
        parsed.AllocatedSize = Math.Max(0, allocated);
    }

    private static bool TryGetResidentValue(ReadOnlySpan<byte> attribute, out ReadOnlySpan<byte> value)
    {
        value = default;
        if (attribute.Length < 0x18 || attribute[8] != 0)
            return false;

        var valueLength = BinaryPrimitives.ReadUInt32LittleEndian(attribute[0x10..]);
        var valueOffset = BinaryPrimitives.ReadUInt16LittleEndian(attribute[0x14..]);
        if (valueOffset < 0x18 || valueLength == 0 || valueOffset + valueLength > attribute.Length)
            return false;

        value = attribute.Slice(valueOffset, (int)valueLength);
        return true;
    }

    private static long ReadUnsigned(ReadOnlySpan<byte> buffer, int size)
    {
        long value = 0;
        for (var i = 0; i < size; i++)
            value |= (long)buffer[i] << (8 * i);
        return value;
    }

    private static long ReadUnsigned(ReadOnlySpan<byte> buffer)
    {
        long value = 0;
        for (var i = 0; i < buffer.Length; i++)
            value |= (long)buffer[i] << (8 * i);
        return value;
    }

    private static long ReadSigned(ReadOnlySpan<byte> buffer)
    {
        var value = ReadUnsigned(buffer);
        if (buffer.Length < 8 && (buffer[^1] & 0x80) != 0)
            value |= -1L << (8 * buffer.Length);
        return value;
    }
}
