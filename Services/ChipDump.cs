namespace M365BmsFlash.Services;

/// <summary>Формат буфера редактора.</summary>
public enum DumpLayout
{
    FlashOnly,
    EepromOnly,
    FlashAndEeprom,
}

/// <summary>Сборка/сохранение дампов и страницы hex-редактора.</summary>
public static class ChipDump
{
    public const int PageSize = 256;

    public static DumpLayout DetectLayout(IntelHexFile hex)
    {
        var hasFlash = ProgramMemory.CountPresent(hex) > 0;
        var hasEe = DataMemory.HasEepromPayload(hex);
        if (hasFlash && hasEe) return DumpLayout.FlashAndEeprom;
        if (hasEe) return DumpLayout.EepromOnly;
        return DumpLayout.FlashOnly;
    }

    /// <summary>Нормализует образ под редактор.</summary>
    public static IntelHexFile Materialize(IntelHexFile source, DumpLayout layout) =>
        layout switch
        {
            DumpLayout.EepromOnly => DataMemory.ToFullImage(source),
            DumpLayout.FlashAndEeprom => Merge(
                ProgramMemory.ToFullImage(source),
                DataMemory.ToFullImage(source)),
            _ => ProgramMemory.ToFullImage(source),
        };

    public static IntelHexFile MergeFlashAndEeprom(IntelHexFile flash, IntelHexFile eeprom) =>
        Materialize(Merge(flash, eeprom), DumpLayout.FlashAndEeprom);

    private static IntelHexFile Merge(IntelHexFile a, IntelHexFile b)
    {
        var m = new IntelHexFile();
        foreach (var (addr, val) in a.Memory)
            m.Write(addr, val);
        foreach (var (addr, val) in b.Memory)
            m.Write(addr, val);
        return m;
    }

    public static void Save(IntelHexFile dump, DumpLayout layout, string path) =>
        Materialize(dump, layout).Save(path);

    public static string SuggestFileName(DumpLayout layout, string? snUidToken) =>
        layout switch
        {
            DumpLayout.FlashAndEeprom =>
                $"bms_fulldump_{(string.IsNullOrWhiteSpace(snUidToken) ? "00_00" : snUidToken)}.hex",
            DumpLayout.EepromOnly =>
                $"bms_data_memory_{(string.IsNullOrWhiteSpace(snUidToken) ? "00_00" : snUidToken)}.hex",
            _ => DataMemory.SuggestProgramMemoryFileName(snUidToken),
        };

    public static string Describe(DumpLayout layout, IntelHexFile dump) =>
        layout switch
        {
            DumpLayout.FlashAndEeprom =>
                $"fulldump: flash {ProgramMemory.Size} B + EEPROM {DataMemory.Size} B ({dump.Count} байт)",
            DumpLayout.EepromOnly =>
                $"EEPROM: {DataMemory.Size} B @ {DataMemory.Base:X4}…{DataMemory.End:X4} ({dump.Count} байт)",
            _ =>
                $"flash: {ProgramMemory.Size} B @ {ProgramMemory.Start:X4}…{ProgramMemory.End:X4} ({dump.Count} байт)",
        };

    public static string StatusLabel(DumpLayout layout) =>
        layout switch
        {
            DumpLayout.FlashAndEeprom => "FLASH + EEPROM (fulldump)",
            DumpLayout.EepromOnly => "только EEPROM",
            _ => "только FLASH",
        };

    public static bool TryClampPage(uint address, DumpLayout layout, out uint pageBase, out string? error)
    {
        error = null;

        var allowEe = layout is DumpLayout.EepromOnly or DumpLayout.FlashAndEeprom;
        var allowFlash = layout is DumpLayout.FlashOnly or DumpLayout.FlashAndEeprom;

        if (allowEe && DataMemory.Contains(address))
        {
            pageBase = address & ~(uint)(PageSize - 1);
            if (pageBase < DataMemory.Base) pageBase = DataMemory.Base;
            var maxBase = DataMemory.End + 1 - (uint)PageSize;
            if (pageBase > maxBase) pageBase = maxBase;
            return true;
        }

        if (allowFlash && ProgramMemory.Contains(address))
        {
            pageBase = address & ~(uint)(PageSize - 1);
            if (pageBase < ProgramMemory.Start) pageBase = ProgramMemory.Start;
            if (pageBase > ProgramMemory.End - (PageSize - 1))
                pageBase = ProgramMemory.End - (uint)(PageSize - 1);
            return true;
        }

        pageBase = allowEe && !allowFlash ? DataMemory.Base : ProgramMemory.Start;
        error = layout switch
        {
            DumpLayout.FlashAndEeprom => "Адрес: EEPROM 1000…13FF или flash 8000…FFFF.",
            DumpLayout.EepromOnly => "Адрес: EEPROM 1000…13FF (hex).",
            _ => "Адрес: flash 8000…FFFF (hex).",
        };
        return false;
    }

    public static IEnumerable<HexRow> BuildPageRows(IntelHexFile hex, uint pageBase, DumpLayout layout)
    {
        if (!TryClampPage(pageBase, layout, out pageBase, out _))
            pageBase = layout == DumpLayout.EepromOnly ? DataMemory.Base : ProgramMemory.Start;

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
}
