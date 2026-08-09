using System.IO;
using System.Text;

namespace M365BmsFlash.Services;

/// <summary>Minimal DATA MEMORY helpers for post-flash init (AA AA @ 0x1000).</summary>
public static class DataMemory
{
    public const uint Base = 0x1000;
    public const uint End = 0x13FF;
    public const int Size = 0x400; // 1 KB
    public const uint MagicAddress = 0x1000;
    public const uint SerialAddress = 0x1020;
    public const uint UidAddress = 0x10E0;
    public const ushort MagicUid = 0xAAAA;
    public const ushort MagicNormal = 0x5A5A;
    public const int SerialLength = 14;
    public const int UidLength = 16;

    public static bool Contains(uint address) => address >= Base && address <= End;

    public const uint AltBaseStm8S = 0x4000; // иногда в дампах STM8S-карта

    /// <summary>Есть ли в HEX байты DATA MEMORY (0x1000… / 0x4000… / относительные 0…0x3FF).</summary>
    public static bool HasEepromPayload(IntelHexFile source)
    {
        if (source.Memory.Keys.Any(Contains))
            return true;
        if (source.Memory.Keys.Any(a => a >= AltBaseStm8S && a < AltBaseStm8S + Size))
            return true;

        // Чистый EEPROM-дамп с адресами от 0 (без flash)
        var hasFlash = source.Memory.Keys.Any(a => a >= ProgramMemory.Start);
        if (hasFlash) return false;
        return source.Memory.Keys.Any(a => a < Size);
    }

    /// <summary>Ровно 1 KB @ 0x1000…0x13FF из любого HEX (fulldump / EEPROM / 0x4000 / относи 0-based).</summary>
    public static IntelHexFile ToFullImage(IntelHexFile source)
    {
        var full = new IntelHexFile();
        var absolute = source.Memory.Keys.Any(Contains);
        var alt4000 = !absolute && source.Memory.Keys.Any(a => a >= AltBaseStm8S && a < AltBaseStm8S + Size);
        var relative = !absolute && !alt4000
            && !source.Memory.Keys.Any(a => a >= ProgramMemory.Start)
            && source.Memory.Keys.Any(a => a < Size);

        for (uint i = 0; i < Size; i++)
        {
            byte b = 0x00;
            if (absolute)
                source.Memory.TryGetValue(Base + i, out b);
            else if (alt4000)
                source.Memory.TryGetValue(AltBaseStm8S + i, out b);
            else if (relative)
                source.Memory.TryGetValue(i, out b);
            full.Write(Base + i, b);
        }

        return full;
    }

    public static IntelHexFile LoadFull(string path) => ToFullImage(IntelHexFile.Load(path));

    public static void RewriteAsFull(string path) => LoadFull(path).Save(path);

    public static string MaterializeFullTemp(string sourceHexPath)
    {
        var tmp = Path.Combine(Path.GetTempPath(), $"m365_eeprom_full_{Guid.NewGuid():N}.hex");
        LoadFull(sourceHexPath).Save(tmp);
        return tmp;
    }

    public static void ArmUidMagic(IntelHexFile hex)
    {
        hex.Write(MagicAddress, 0xAA);
        hex.Write(MagicAddress + 1, 0xAA);
    }

    /// <summary>Обычный magic после инициализации (закрыть AA AA).</summary>
    public static void CloseUidMagic(IntelHexFile hex)
    {
        hex.WriteUInt16Le(MagicAddress, MagicNormal);
    }

    public static ushort ReadMagic(IntelHexFile hex) => hex.ReadUInt16Le(MagicAddress);

    public static byte[] ReadUid(IntelHexFile hex) => hex.ReadBytes(UidAddress, UidLength);

    public static string ReadSerial(IntelHexFile hex)
    {
        var bytes = hex.ReadBytes(SerialAddress, SerialLength);
        var sb = new StringBuilder(SerialLength);
        foreach (var b in bytes)
            sb.Append(b is >= 32 and < 127 ? (char)b : '.');
        return sb.ToString().TrimEnd('\0', ' ', '.');
    }

    /// <summary>UID area looks filled (not blank erased EEPROM).</summary>
    public static bool HasUid(IntelHexFile hex)
    {
        var uid = ReadUid(hex);
        var allZero = uid.All(b => b == 0x00);
        var allFf = uid.All(b => b == 0xFF);
        return !allZero && !allFf;
    }

    public static bool LooksInitialized(IntelHexFile hex) => HasUid(hex);

    public static string UidHex(IntelHexFile hex) =>
        BitConverter.ToString(ReadUid(hex)).Replace('-', ' ');

    /// <summary>
    /// UID @0x10E0: в начале служебные байты, дальше ASCII (часто «G» + цифры).
    /// Для имени файла берём эту строку; если пусто — «00».
    /// </summary>
    public static string DecodeUidAscii(ReadOnlySpan<byte> uid)
    {
        var sb = new StringBuilder(uid.Length);
        var started = false;
        foreach (var b in uid)
        {
            if (b is >= (byte)'0' and <= (byte)'9'
                or >= (byte)'A' and <= (byte)'Z'
                or >= (byte)'a' and <= (byte)'z')
            {
                sb.Append((char)b);
                started = true;
            }
            else if (started)
            {
                // конец ASCII-поля (нули / мусор после строки)
                break;
            }
        }

        return sb.ToString();
    }

    public static string DecodeUidAscii(IntelHexFile hex) => DecodeUidAscii(ReadUid(hex));

    /// <summary>Токен UID для имени: ASCII или «00».</summary>
    public static string UidFileToken(IntelHexFile? hex)
    {
        if (hex is null || !HasUid(hex))
            return "00";
        var ascii = DecodeUidAscii(hex);
        return string.IsNullOrWhiteSpace(ascii) ? "00" : SanitizeFileToken(ascii);
    }

    /// <summary>Токен SN для имени или «00».</summary>
    public static string SerialFileToken(IntelHexFile? hex)
    {
        if (hex is null) return "00";
        var cleaned = new StringBuilder();
        foreach (var c in ReadSerial(hex))
        {
            if (c is >= '0' and <= '9' or >= 'A' and <= 'Z' or >= 'a' and <= 'z')
                cleaned.Append(c);
        }

        return cleaned.Length == 0 ? "00" : SanitizeFileToken(cleaned.ToString());
    }

    /// <summary>Имя файла: SN_UID (если нет — 00).</summary>
    public static string SnUidFileToken(IntelHexFile? hex) =>
        $"{SerialFileToken(hex)}_{UidFileToken(hex)}";

    public static string SanitizeFileToken(string token)
    {
        foreach (var c in Path.GetInvalidFileNameChars())
            token = token.Replace(c, '_');
        return token;
    }

    public static string SuggestDataMemoryFileName(IntelHexFile? hex) =>
        $"bms_data_memory_{SnUidFileToken(hex)}.hex";

    public static string SuggestProgramMemoryFileName(string? snUidToken = null)
    {
        var token = string.IsNullOrWhiteSpace(snUidToken) ? "00_00" : snUidToken;
        return $"bms_program_memory_{token}.hex";
    }

    public static string SuggestInitFileName(IntelHexFile? hex) =>
        $"bms_eeprom_init_{SnUidFileToken(hex)}.hex";

    public static string DescribeInitNeed(IntelHexFile hex)
    {
        if (LooksInitialized(hex))
        {
            var magic = ReadMagic(hex);
            if (magic == MagicUid)
                return "UID есть, но magic ещё AA AA — лучше закрыть (инициализация допишет 5A 5A) или не трогать, если самокат уже работает.";
            return "Инициализация НЕ нужна — UID на месте.";
        }

        return "Нужна инициализация — UID пуст (будет ошибка 22).";
    }

    public static string DescribeState(IntelHexFile hex)
    {
        var magic = ReadMagic(hex);
        var magicText = magic == MagicUid ? "AA AA (открыта / ждёт UID)"
            : magic == MagicNormal ? "5A 5A (закрыта)"
            : $"0x{magic:X4}";
        var sn = ReadSerial(hex);
        var snText = string.IsNullOrWhiteSpace(sn) ? "—" : sn;
        var uidAscii = DecodeUidAscii(hex);
        var uidText = string.IsNullOrWhiteSpace(uidAscii)
            ? (HasUid(hex) ? UidHex(hex) : "пусто")
            : uidAscii;
        return $"Magic: {magicText}  |  SN: {snText}  |  UID: {uidText}";
    }

    public static string WriteMinimalEepromHexToTemp(Action<IntelHexFile>? mutate = null)
    {
        var hex = new IntelHexFile();
        mutate?.Invoke(hex);
        var path = Path.Combine(Path.GetTempPath(), $"m365_eeprom_{Guid.NewGuid():N}.hex");
        hex.Save(path);
        return path;
    }

    // --- редактируемые поля EEPROM (смещения от Base) ---
    public const uint OffDesignCapacity = 0x30;
    public const uint OffRealCapacity = 0x32;
    public const uint OffNominalVoltage = 0x34;
    public const uint OffCycles = 0x36;
    public const uint OffCharged = 0x38;
    public const uint OffMaxVoltage = 0x3A;
    public const uint OffMaxDischarge = 0x3C;
    public const uint OffMaxCharge = 0x3E;
    public const uint OffDate = 0x40;
    public const uint OffSerialTrailer = 0x2E;

    public static string SerialTrailerHex(IntelHexFile hex) =>
        $"{hex.Read(Base + OffSerialTrailer):X2} {hex.Read(Base + OffSerialTrailer + 1):X2}";

    public static void WriteSerial(IntelHexFile hex, string serial)
    {
        var cleaned = (serial ?? string.Empty).Trim().ToUpperInvariant();
        if (cleaned.Length > SerialLength)
            throw new ArgumentException($"Серийник максимум {SerialLength} символов.");
        if (cleaned.Any(c => c > 0x7F))
            throw new ArgumentException("Серийник только ASCII.");

        var buf = new byte[SerialLength];
        Encoding.ASCII.GetBytes(cleaned, 0, cleaned.Length, buf, 0);
        for (var i = cleaned.Length; i < SerialLength; i++)
            buf[i] = (byte)'0';
        hex.WriteBytes(SerialAddress, buf);
    }

    public static ushort ReadU16(IntelHexFile hex, uint offset) =>
        hex.ReadUInt16Le(Base + offset);

    public static void WriteU16(IntelHexFile hex, uint offset, ushort value) =>
        hex.WriteUInt16Le(Base + offset, value);

    public static ushort DesignCapacityMah(IntelHexFile hex) => ReadU16(hex, OffDesignCapacity);
    public static ushort RealCapacityMah(IntelHexFile hex) => ReadU16(hex, OffRealCapacity);
    public static ushort NominalVoltageMv(IntelHexFile hex) => ReadU16(hex, OffNominalVoltage);
    public static ushort Cycles(IntelHexFile hex) => ReadU16(hex, OffCycles);
    public static ushort Charged(IntelHexFile hex) => ReadU16(hex, OffCharged);
    public static ushort MaxVoltageCentivolts(IntelHexFile hex) => ReadU16(hex, OffMaxVoltage);
    public static ushort MaxDischargeCentiAmps(IntelHexFile hex) => ReadU16(hex, OffMaxDischarge);
    public static ushort MaxChargeCentiAmps(IntelHexFile hex) => ReadU16(hex, OffMaxCharge);
    public static ushort DateRaw(IntelHexFile hex) => ReadU16(hex, OffDate);

    public static (int Year, int Month, int Day) ManufactureDate(IntelHexFile hex)
    {
        var d = DateRaw(hex);
        var day = d & 0x1F;
        var month = (d >> 5) & 0x0F;
        var year = 2000 + ((d >> 9) & 0x7F);
        return (year, month, day);
    }

    public static void WriteManufactureDate(IntelHexFile hex, int year, int month, int day)
    {
        if (year < 2000 || year > 2127)
            throw new ArgumentException("Год даты: 2000…2127.");
        if (month is < 1 or > 12)
            throw new ArgumentException("Месяц: 1…12.");
        if (day is < 1 or > 31)
            throw new ArgumentException("День: 1…31.");
        WriteU16(hex, OffDate, (ushort)(((year - 2000) << 9) | (month << 5) | day));
    }
}
