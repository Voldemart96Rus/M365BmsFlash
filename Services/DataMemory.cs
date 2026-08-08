using System.IO;

namespace M365BmsFlash.Services;

/// <summary>Minimal DATA MEMORY helpers for post-flash init (AA AA @ 0x1000).</summary>
public static class DataMemory
{
    public const uint Base = 0x1000;
    public const uint MagicAddress = 0x1000;
    public const ushort MagicUid = 0xAAAA;

    public static void ArmUidMagic(IntelHexFile hex)
    {
        hex.Write(MagicAddress, 0xAA);
        hex.Write(MagicAddress + 1, 0xAA);
    }

    public static ushort ReadMagic(IntelHexFile hex) => hex.ReadUInt16Le(MagicAddress);

    public static string WriteMinimalEepromHexToTemp(Action<IntelHexFile>? mutate = null)
    {
        var hex = new IntelHexFile();
        mutate?.Invoke(hex);
        var path = Path.Combine(Path.GetTempPath(), $"m365_eeprom_{Guid.NewGuid():N}.hex");
        hex.Save(path);
        return path;
    }
}
