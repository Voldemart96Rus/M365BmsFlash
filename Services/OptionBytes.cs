using System.IO;

namespace M365BmsFlash.Services;

/// <summary>
/// STM8L151 option bytes helpers for Read-Out Protection.
/// In STVP: ROP OFF = 0xAA; any other value enables protection.
/// Writing ROP OFF mass-erases flash + EEPROM.
/// </summary>
public static class OptionBytes
{
    public const uint BaseAddress = 0x4800;
    public const byte RopOff = 0xAA;
    public const byte RopOn = 0x00;

    /// <summary>Create a tiny Intel HEX that sets only ROP (byte 0 of opt area).</summary>
    public static string WriteRopHexToTemp(bool enableProtection)
    {
        var hex = new IntelHexFile();
        hex.Write(BaseAddress, enableProtection ? RopOn : RopOff);
        // complementary byte often expected by tools (NOPT0 = ~OPT0)
        hex.Write(BaseAddress + 1, (byte)~(enableProtection ? RopOn : RopOff));

        var path = Path.Combine(Path.GetTempPath(), $"m365_opt_rop_{(enableProtection ? "on" : "off")}_{Guid.NewGuid():N}.hex");
        hex.Save(path);
        return path;
    }

    public static string DescribeRop(byte? ropByte)
    {
        if (ropByte is null) return "неизвестно";
        return ropByte == RopOff ? "Открыт (ROP OFF)" : "Закрыт (ROP ON)";
    }

    public static bool IsRopOff(byte ropByte) => ropByte == RopOff;
}
