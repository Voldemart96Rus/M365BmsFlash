namespace M365BmsFlash.Services;

/// <summary>STM8L151K6 PROGRAM MEMORY map (32 KB flash).</summary>
public static class ProgramMemory
{
    public const uint Start = 0x8000;
    public const uint End = 0xFFFF;
    public const int Size = 0x8000; // 32 KB
    public const int PageSize = 256;

    public static bool Contains(uint address) => address >= Start && address <= End;

    public static IEnumerable<HexRow> BuildPageRows(IntelHexFile hex, uint pageBase)
    {
        pageBase &= ~(uint)(PageSize - 1);
        if (pageBase < Start) pageBase = Start;
        if (pageBase > End) pageBase = End - (PageSize - 1);

        for (var i = 0; i < PageSize; i += 16)
        {
            var addr = pageBase + (uint)i;
            var bytes = hex.ReadBytes(addr, 16);
            yield return new HexRow(
                addr,
                $"0x{addr:X4}",
                string.Join(' ', bytes.Select(b => b.ToString("X2"))));
        }
    }

    public static void EnsureFullImage(IntelHexFile hex)
    {
        for (uint a = Start; a <= End; a++)
        {
            if (!hex.Memory.ContainsKey(a))
                hex.Write(a, 0x00);
        }
    }
}

public sealed class HexRow
{
    public HexRow(uint address, string addressHex, string bytesHex)
    {
        Address = address;
        AddressHex = addressHex;
        BytesHex = bytesHex;
    }

    public uint Address { get; }
    public string AddressHex { get; }
    public string BytesHex { get; set; }
}
