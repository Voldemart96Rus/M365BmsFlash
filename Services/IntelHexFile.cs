using System.Globalization;
using System.IO;
using System.Text;

namespace M365BmsFlash.Services;

/// <summary>Minimal Intel HEX reader/writer preserving address layout.</summary>
public sealed class IntelHexFile
{
    private readonly SortedDictionary<uint, byte> _memory = new();

    public IReadOnlyDictionary<uint, byte> Memory => _memory;

    public int Count => _memory.Count;

    public uint? MinAddress => _memory.Count == 0 ? null : _memory.Keys.First();
    public uint? MaxAddress => _memory.Count == 0 ? null : _memory.Keys.Last();

    public static IntelHexFile Load(string path)
    {
        var file = new IntelHexFile();
        uint upper = 0;
        foreach (var raw in File.ReadLines(path))
        {
            var line = raw.Trim();
            if (line.Length < 11 || line[0] != ':')
                continue;

            var count = ParseByte(line, 1);
            var addr = ParseUInt16(line, 3);
            var type = ParseByte(line, 7);
            var data = new byte[count];
            for (var i = 0; i < count; i++)
                data[i] = ParseByte(line, 9 + i * 2);

            switch (type)
            {
                case 0x00:
                    var baseAddr = upper + addr;
                    for (var i = 0; i < data.Length; i++)
                        file._memory[baseAddr + (uint)i] = data[i];
                    break;
                case 0x01:
                    return file;
                case 0x02:
                    upper = (uint)((data[0] << 8) | data[1]) << 4;
                    break;
                case 0x04:
                    upper = (uint)((data[0] << 8) | data[1]) << 16;
                    break;
            }
        }

        return file;
    }

    public static IntelHexFile FromBytes(uint startAddress, byte[] data)
    {
        var file = new IntelHexFile();
        for (var i = 0; i < data.Length; i++)
            file._memory[startAddress + (uint)i] = data[i];
        return file;
    }

    public byte Read(uint address) => _memory.TryGetValue(address, out var b) ? b : (byte)0;

    public void Write(uint address, byte value) => _memory[address] = value;

    public ushort ReadUInt16Le(uint address)
    {
        var lo = Read(address);
        var hi = Read(address + 1);
        return (ushort)(lo | (hi << 8));
    }

    public void WriteUInt16Le(uint address, ushort value)
    {
        Write(address, (byte)(value & 0xFF));
        Write(address + 1, (byte)((value >> 8) & 0xFF));
    }

    public void Clear() => _memory.Clear();

    public void WriteBytes(uint address, ReadOnlySpan<byte> data)
    {
        for (var i = 0; i < data.Length; i++)
            Write(address + (uint)i, data[i]);
    }

    public byte[] ReadBytes(uint address, int length)
    {
        var buf = new byte[length];
        for (var i = 0; i < length; i++)
            buf[i] = Read(address + (uint)i);
        return buf;
    }

    public void Save(string path, int recordSize = 16)
    {
        var sb = new StringBuilder();
        uint currentUpper = 0xFFFFFFFF;

        foreach (var group in GroupContiguous(_memory.Keys, recordSize))
        {
            var start = group[0];
            var upper = start & 0xFFFF0000;
            if (upper != currentUpper)
            {
                currentUpper = upper;
                var hi = (byte)((upper >> 24) & 0xFF);
                var lo = (byte)((upper >> 16) & 0xFF);
                WriteRecord(sb, 0, 0x04, [hi, lo]);
            }

            var payload = new byte[group.Count];
            for (var i = 0; i < group.Count; i++)
                payload[i] = _memory[group[i]];

            WriteRecord(sb, (ushort)(start & 0xFFFF), 0x00, payload);
        }

        WriteRecord(sb, 0, 0x01, []);
        File.WriteAllText(path, sb.ToString());
    }

    private static IEnumerable<List<uint>> GroupContiguous(IEnumerable<uint> addresses, int maxLen)
    {
        List<uint>? current = null;
        foreach (var addr in addresses)
        {
            if (current is null)
            {
                current = [addr];
                continue;
            }

            var last = current[^1];
            var samePage = (addr & 0xFFFF0000) == (last & 0xFFFF0000);
            if (samePage && addr == last + 1 && current.Count < maxLen)
            {
                current.Add(addr);
            }
            else
            {
                yield return current;
                current = [addr];
            }
        }

        if (current is { Count: > 0 })
            yield return current;
    }

    private static void WriteRecord(StringBuilder sb, ushort address, byte type, byte[] data)
    {
        var count = (byte)data.Length;
        var checksum = count;
        checksum += (byte)((address >> 8) & 0xFF);
        checksum += (byte)(address & 0xFF);
        checksum += type;
        foreach (var b in data)
            checksum += b;
        checksum = (byte)((~checksum + 1) & 0xFF);

        sb.Append(':')
          .Append(count.ToString("X2"))
          .Append(address.ToString("X4"))
          .Append(type.ToString("X2"));
        foreach (var b in data)
            sb.Append(b.ToString("X2"));
        sb.Append(checksum.ToString("X2"))
          .Append('\n');
    }

    private static byte ParseByte(string line, int index) =>
        byte.Parse(line.AsSpan(index, 2), NumberStyles.HexNumber);

    private static ushort ParseUInt16(string line, int index) =>
        ushort.Parse(line.AsSpan(index, 4), NumberStyles.HexNumber);
}
