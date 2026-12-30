using System.Buffers.Binary;
using System.Text;

namespace DriveTree.Tests;

/// <summary>Builds minimal but structurally valid NTFS FILE records for parser and tree tests.</summary>
internal sealed class MftRecordBuilder
{
    private const int SectorSize = 512;
    private readonly int _recordSize;
    private readonly byte[] _bytes;
    private readonly int _usaOffset;
    private readonly int _usaCount;
    private readonly int _firstAttribute;
    private int _position;

    public MftRecordBuilder(
        ushort sequence = 1,
        bool directory = false,
        bool inUse = true,
        bool extension = false,
        ulong baseReference = 0,
        ushort hardLinkCount = 1,
        int recordSize = 1024)
    {
        _recordSize = recordSize;
        _bytes = new byte[recordSize];
        _usaOffset = 0x30;
        _usaCount = recordSize / SectorSize + 1;
        _firstAttribute = Align8(_usaOffset + _usaCount * 2);
        _position = _firstAttribute;

        Encoding.ASCII.GetBytes("FILE", _bytes.AsSpan(0, 4));
        BinaryPrimitives.WriteUInt16LittleEndian(_bytes.AsSpan(0x04), (ushort)_usaOffset);
        BinaryPrimitives.WriteUInt16LittleEndian(_bytes.AsSpan(0x06), (ushort)_usaCount);
        BinaryPrimitives.WriteUInt16LittleEndian(_bytes.AsSpan(0x10), sequence);
        BinaryPrimitives.WriteUInt16LittleEndian(_bytes.AsSpan(0x12), hardLinkCount);
        BinaryPrimitives.WriteUInt16LittleEndian(_bytes.AsSpan(0x14), (ushort)_firstAttribute);
        ushort flags = 0;
        if (inUse)
            flags |= 0x0001;
        if (directory)
            flags |= 0x0002;
        BinaryPrimitives.WriteUInt16LittleEndian(_bytes.AsSpan(0x16), flags);
        BinaryPrimitives.WriteUInt32LittleEndian(_bytes.AsSpan(0x1C), (uint)recordSize);
        BinaryPrimitives.WriteUInt64LittleEndian(_bytes.AsSpan(0x20), extension ? baseReference : 0);
    }

    public MftRecordBuilder AddStandardInformation(uint fileAttributes = 0x20, long lastWrite = 0)
    {
        var value = new byte[0x48];
        BinaryPrimitives.WriteInt64LittleEndian(value.AsSpan(0x08), lastWrite);
        BinaryPrimitives.WriteUInt32LittleEndian(value.AsSpan(0x20), fileAttributes);
        return AddResident(0x10, value);
    }

    public MftRecordBuilder AddFileName(
        ulong parentReference,
        string name,
        byte nameSpace = 1,
        uint flags = 0,
        long lastWrite = 0)
    {
        var encoded = Encoding.Unicode.GetBytes(name);
        var value = new byte[0x42 + encoded.Length];
        BinaryPrimitives.WriteUInt64LittleEndian(value.AsSpan(0), parentReference);
        BinaryPrimitives.WriteInt64LittleEndian(value.AsSpan(0x10), lastWrite);
        BinaryPrimitives.WriteUInt32LittleEndian(value.AsSpan(0x38), flags);
        value[0x40] = (byte)name.Length;
        value[0x41] = nameSpace;
        encoded.CopyTo(value.AsSpan(0x42));
        return AddResident(0x30, value);
    }

    public MftRecordBuilder AddResidentData(byte[] content) => AddResident(0x80, content);

    public MftRecordBuilder AddNonResidentData(
        long logicalSize,
        long allocatedSize,
        ushort attributeFlags = 0,
        long? totalAllocatedSize = null)
    {
        var headerSize = totalAllocatedSize.HasValue || attributeFlags != 0 ? 0x48 : 0x40;
        var length = Align8(headerSize + 8);
        var attribute = new byte[length];
        BinaryPrimitives.WriteUInt32LittleEndian(attribute.AsSpan(0), 0x80);
        BinaryPrimitives.WriteUInt32LittleEndian(attribute.AsSpan(4), (uint)length);
        attribute[8] = 1;
        attribute[9] = 0;
        BinaryPrimitives.WriteUInt16LittleEndian(attribute.AsSpan(0x0C), attributeFlags);
        BinaryPrimitives.WriteInt64LittleEndian(attribute.AsSpan(0x10), 0);
        BinaryPrimitives.WriteInt64LittleEndian(attribute.AsSpan(0x18), 0);
        BinaryPrimitives.WriteUInt16LittleEndian(attribute.AsSpan(0x20), (ushort)headerSize);
        BinaryPrimitives.WriteInt64LittleEndian(attribute.AsSpan(0x28), allocatedSize);
        BinaryPrimitives.WriteInt64LittleEndian(attribute.AsSpan(0x30), logicalSize);
        BinaryPrimitives.WriteInt64LittleEndian(attribute.AsSpan(0x38), logicalSize);
        if (headerSize >= 0x48)
            BinaryPrimitives.WriteInt64LittleEndian(attribute.AsSpan(0x40), totalAllocatedSize ?? allocatedSize);
        attribute[headerSize] = 0;
        Buffer.BlockCopy(attribute, 0, _bytes, _position, length);
        _position += length;
        return this;
    }

    public MftRecordBuilder AddRawDataRuns(byte[] runs, long logicalSize, long allocatedSize)
    {
        var length = Align8(0x40 + runs.Length + 1);
        var attribute = new byte[length];
        BinaryPrimitives.WriteUInt32LittleEndian(attribute.AsSpan(0), 0x80);
        BinaryPrimitives.WriteUInt32LittleEndian(attribute.AsSpan(4), (uint)length);
        attribute[8] = 1;
        BinaryPrimitives.WriteUInt16LittleEndian(attribute.AsSpan(0x0C), 0);
        BinaryPrimitives.WriteInt64LittleEndian(attribute.AsSpan(0x18), 0);
        BinaryPrimitives.WriteUInt16LittleEndian(attribute.AsSpan(0x20), 0x40);
        BinaryPrimitives.WriteInt64LittleEndian(attribute.AsSpan(0x28), allocatedSize);
        BinaryPrimitives.WriteInt64LittleEndian(attribute.AsSpan(0x30), logicalSize);
        runs.CopyTo(attribute.AsSpan(0x40));
        Buffer.BlockCopy(attribute, 0, _bytes, _position, length);
        _position += length;
        return this;
    }

    private MftRecordBuilder AddResident(uint type, byte[] value)
    {
        var length = Align8(0x18 + value.Length);
        var attribute = new byte[length];
        BinaryPrimitives.WriteUInt32LittleEndian(attribute.AsSpan(0), type);
        BinaryPrimitives.WriteUInt32LittleEndian(attribute.AsSpan(4), (uint)length);
        attribute[8] = 0;
        BinaryPrimitives.WriteUInt32LittleEndian(attribute.AsSpan(0x10), (uint)value.Length);
        BinaryPrimitives.WriteUInt16LittleEndian(attribute.AsSpan(0x14), 0x18);
        value.CopyTo(attribute.AsSpan(0x18));
        Buffer.BlockCopy(attribute, 0, _bytes, _position, length);
        _position += length;
        return this;
    }

    public byte[] Finish()
    {
        BinaryPrimitives.WriteUInt32LittleEndian(_bytes.AsSpan(_position), 0xFFFFFFFF);
        _position += 4;
        BinaryPrimitives.WriteUInt32LittleEndian(_bytes.AsSpan(0x18), (uint)_position);

        // USA fixup: store the real tail words in the array, then replace tails with the USN.
        const ushort updateSequenceNumber = 0xA55A;
        BinaryPrimitives.WriteUInt16LittleEndian(_bytes.AsSpan(_usaOffset), updateSequenceNumber);
        for (var i = 1; i < _usaCount; i++)
        {
            var tail = i * SectorSize - 2;
            var original = BinaryPrimitives.ReadUInt16LittleEndian(_bytes.AsSpan(tail));
            BinaryPrimitives.WriteUInt16LittleEndian(_bytes.AsSpan(_usaOffset + i * 2), original);
            BinaryPrimitives.WriteUInt16LittleEndian(_bytes.AsSpan(tail), updateSequenceNumber);
        }
        return (byte[])_bytes.Clone();
    }

    public static ulong Frn(long recordNumber, ushort sequence = 1) =>
        ((ulong)sequence << 48) | ((ulong)recordNumber & 0x0000FFFFFFFFFFFFUL);

    private static int Align8(int value) => (value + 7) & ~7;
}
