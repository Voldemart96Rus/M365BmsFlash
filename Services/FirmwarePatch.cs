namespace M365BmsFlash.Services;

/// <summary>Как хранится константа после опкода LDW X,#imm16 (0xAE).</summary>
public enum FirmConstEncoding
{
    /// <summary>Безнаковое big-endian (ёмкость, мВ…).</summary>
    UInt16Be,
    /// <summary>Отрицательный ток: в прошивке −mA как int16 BE, в UI показываем |mA|.</summary>
    NegMilliAmps,
}

/// <summary>Описание патчируемого параметра FLASH.</summary>
public sealed class FirmConstDef
{
    public required string Id { get; init; }
    public required string Label { get; init; }
    public required string Unit { get; init; }
    public required string Group { get; init; }
    public required FirmConstEncoding Encoding { get; init; }
    public required int Min { get; init; }
    public required int Max { get; init; }
    /// <summary>Сток для поиска (u16 BE или положительный mA для NegMilliAmps).</summary>
    public required int Stock { get; init; }
    /// <summary>Адреса опкода AE (если известны). Иначе — скан по Stock.</summary>
    public uint[]? OpcodeAddresses { get; init; }
}

/// <summary>Строка редактора констант FLASH.</summary>
public sealed class FirmConstRow : System.ComponentModel.INotifyPropertyChanged
{
    private int _value;

    public required string Id { get; init; }
    public required string Group { get; init; }
    public required string Label { get; init; }
    public required string Unit { get; init; }
    public required int Stock { get; init; }
    public required int SiteCount { get; init; }

    public int Value
    {
        get => _value;
        set
        {
            if (_value == value) return;
            _value = value;
            PropertyChanged?.Invoke(this, new System.ComponentModel.PropertyChangedEventArgs(nameof(Value)));
            PropertyChanged?.Invoke(this, new System.ComponentModel.PropertyChangedEventArgs(nameof(IsModified)));
        }
    }

    /// <summary>Значение отличается от стока прошивки.</summary>
    public bool IsModified => Value != Stock;

    public string SitesText => SiteCount.ToString();

    public event System.ComponentModel.PropertyChangedEventHandler? PropertyChanged;
}

/// <summary>
/// Патч зашитых констант в PROGRAM MEMORY (LDW X,#imm16 / 0xAE), в духе BMSpatcher + расширенный набор.
/// </summary>
public static class FirmwarePatch
{
    private const byte LdwXImm16 = 0xAE;
    private const uint Mirror = 0x3800;

    private static uint[] Mirrored(params uint[] primary) =>
        primary.Concat(primary.Select(a => a + Mirror)).ToArray();

    /// <summary>Каталог известных констант (1.2.6 / 1.2.8; часть есть и в 1.1.5 через скан).</summary>
    public static IReadOnlyList<FirmConstDef> Catalog { get; } =
    [
        new()
        {
            Id = "cap_classic", Label = "Ёмкость Classic", Unit = "мА·ч", Group = "Ёмкость",
            Encoding = FirmConstEncoding.UInt16Be, Min = 1000, Max = 20000, Stock = 7800,
            OpcodeAddresses = Mirrored(0xAE84, 0xB76C), // 1.2.6; 1.2.8 перекрывается сканом
        },
        new()
        {
            Id = "cap_pro", Label = "Ёмкость Pro", Unit = "мА·ч", Group = "Ёмкость",
            Encoding = FirmConstEncoding.UInt16Be, Min = 1000, Max = 20000, Stock = 12800,
            OpcodeAddresses = Mirrored(0xAE66, 0xB79B),
        },
        new()
        {
            Id = "cap_aux_15600", Label = "Неизвестный параметр (сток 15600)", Unit = "ед.", Group = "Ёмкость",
            Encoding = FirmConstEncoding.UInt16Be, Min = 1000, Max = 30000, Stock = 15600,
            OpcodeAddresses = Mirrored(0xAE75, 0xB77E),
        },
        new()
        {
            Id = "cap_aux_5200", Label = "Неизвестный параметр (сток 5200)", Unit = "ед.", Group = "Ёмкость",
            Encoding = FirmConstEncoding.UInt16Be, Min = 1000, Max = 20000, Stock = 5200,
            OpcodeAddresses = Mirrored(0xAE8F, 0xB75A),
        },
        new()
        {
            Id = "chg_pro", Label = "Ток зарядки Pro", Unit = "мА", Group = "Токи",
            Encoding = FirmConstEncoding.NegMilliAmps, Min = 500, Max = 8000, Stock = 4500,
            OpcodeAddresses = Mirrored(0x9B4A),
        },
        new()
        {
            Id = "chg_classic", Label = "Ток зарядки Classic", Unit = "мА", Group = "Токи",
            Encoding = FirmConstEncoding.NegMilliAmps, Min = 500, Max = 8000, Stock = 2500,
            OpcodeAddresses = Mirrored(0x9B4F),
        },
        new()
        {
            Id = "cur_1100", Label = "Неизвестный параметр (сток 1100 мА)", Unit = "мА", Group = "Токи",
            Encoding = FirmConstEncoding.NegMilliAmps, Min = 100, Max = 8000, Stock = 1100,
            OpcodeAddresses = Mirrored(0x9A61),
        },
        new()
        {
            Id = "cur_800", Label = "Неизвестный параметр (сток 800 мА)", Unit = "мА", Group = "Токи",
            Encoding = FirmConstEncoding.NegMilliAmps, Min = 100, Max = 8000, Stock = 800,
            OpcodeAddresses = Mirrored(0x9AEE),
        },
        new()
        {
            Id = "cell_full", Label = "Ячейка полная (OVP / 100%)", Unit = "мВ", Group = "Напряжения",
            Encoding = FirmConstEncoding.UInt16Be, Min = 3000, Max = 4500, Stock = 4200,
            OpcodeAddresses = Mirrored(0x922B),
        },
        new()
        {
            Id = "cell_low", Label = "Ячейка низкая (около UVP)", Unit = "мВ", Group = "Напряжения",
            Encoding = FirmConstEncoding.UInt16Be, Min = 1500, Max = 4000, Stock = 2750,
            OpcodeAddresses = [0x923E, 0xABC4, 0xCA3E, 0xE3C4],
        },
        new()
        {
            Id = "v_4120", Label = "Высокий порог ячейки (~конец заряда)", Unit = "мВ", Group = "Напряжения",
            Encoding = FirmConstEncoding.UInt16Be, Min = 2000, Max = 5000, Stock = 4120,
            OpcodeAddresses = [0xA1CE, 0xAB27, 0xD9CE, 0xE327],
        },
        new()
        {
            Id = "v_3600", Label = "Мин. для балансировки ячеек", Unit = "мВ", Group = "Напряжения",
            Encoding = FirmConstEncoding.UInt16Be, Min = 2000, Max = 5000, Stock = 3600,
            OpcodeAddresses = Mirrored(0xAC5E),
        },
        new()
        {
            Id = "v_3625", Label = "Окно A: верхний порог", Unit = "мВ", Group = "Напряжения",
            Encoding = FirmConstEncoding.UInt16Be, Min = 2000, Max = 5000, Stock = 3625,
            OpcodeAddresses = Mirrored(0xB73D),
        },
        new()
        {
            Id = "v_3375", Label = "Окно A: нижний порог", Unit = "мВ", Group = "Напряжения",
            Encoding = FirmConstEncoding.UInt16Be, Min = 2000, Max = 5000, Stock = 3375,
            OpcodeAddresses = Mirrored(0xB743),
        },
        new()
        {
            Id = "v_3666", Label = "Окно B: верхний порог", Unit = "мВ", Group = "Напряжения",
            Encoding = FirmConstEncoding.UInt16Be, Min = 2000, Max = 5000, Stock = 3666,
            OpcodeAddresses = Mirrored(0xB783),
        },
        new()
        {
            Id = "v_3333", Label = "Окно B: нижний порог", Unit = "мВ", Group = "Напряжения",
            Encoding = FirmConstEncoding.UInt16Be, Min = 2000, Max = 5000, Stock = 3333,
            OpcodeAddresses = Mirrored(0xB789),
        },
        new()
        {
            Id = "aux_3000", Label = "Неизвестный параметр (сток 3000)", Unit = "ед.", Group = "Прочее",
            Encoding = FirmConstEncoding.UInt16Be, Min = 100, Max = 20000, Stock = 3000,
            OpcodeAddresses = Mirrored(0xBB36),
        },
        new()
        {
            Id = "aux_10000", Label = "Неизвестный параметр (сток 10000)", Unit = "ед.", Group = "Прочее",
            Encoding = FirmConstEncoding.UInt16Be, Min = 100, Max = 30000, Stock = 10000,
            OpcodeAddresses = Mirrored(0xBB61),
        },
    ];

    // 1.2.8: другие адреса ёмкости/токов — добавляем вторым профилем через скан Stock,
    // плюс отдельные таблицы для точных opcode.
    private static readonly Dictionary<string, uint[]> Opcodes128 = new()
    {
        ["cap_classic"] = Mirrored(0xAEBC, 0xB6B7),
        ["cap_pro"] = Mirrored(0xAE9E, 0xB6E6),
        ["cap_aux_15600"] = Mirrored(0xAEAD, 0xB6C9),
        ["cap_aux_5200"] = Mirrored(0xAEC7, 0xB6A5),
        ["chg_pro"] = Mirrored(0x96C5),
        ["chg_classic"] = Mirrored(0x96CA),
        ["cur_1100"] = Mirrored(0x95DC),
        ["cur_800"] = Mirrored(0x9669),
        ["cell_full"] = Mirrored(0x922B),
        ["cell_low"] = [0x923E, 0xACC8, 0xCA3E, 0xE4C8],
        ["v_4120"] = [0xA1DE, 0xAC2B, 0xD9DE, 0xE42B],
        ["v_3600"] = Mirrored(0xAD62),
        ["v_3625"] = Mirrored(0xB688),
        ["v_3375"] = Mirrored(0xB68E),
        ["v_3666"] = Mirrored(0xB6CE),
        ["v_3333"] = Mirrored(0xB6D4),
        ["aux_3000"] = Mirrored(0xBB1A),
        ["aux_10000"] = Mirrored(0xBB45),
    };

    public static bool HasFlashImage(IntelHexFile hex) => ProgramMemory.CountPresent(hex) > 0;

    public static string DetectProfile(IntelHexFile hex)
    {
        if (hex.Read(0xAE9E) == LdwXImm16) return "1.2.8";
        if (hex.Read(0xAE66) == LdwXImm16) return "1.2.6";
        if (hex.Read(0xACB4) == LdwXImm16) return "1.1.5";
        return "unknown";
    }

    public static IReadOnlyList<FirmConstRow> ReadAll(IntelHexFile hex)
    {
        var profile = DetectProfile(hex);
        var rows = new List<FirmConstRow>();
        foreach (var def in Catalog)
        {
            var imm = ResolveImmAddresses(hex, def, profile);
            if (imm.Count == 0) continue;
            var raw = ReadBe16(hex, imm[0]);
            var value = Decode(def.Encoding, raw);
            rows.Add(new FirmConstRow
            {
                Id = def.Id,
                Group = def.Group,
                Label = def.Label,
                Unit = def.Unit,
                Stock = def.Stock,
                Value = value,
                SiteCount = imm.Count,
            });
        }

        return rows;
    }

    public static bool TryApplyRows(IntelHexFile hex, IEnumerable<FirmConstRow> rows, out string message)
    {
        var profile = DetectProfile(hex);
        var applied = 0;
        var notes = new List<string>();
        foreach (var row in rows)
        {
            var def = Catalog.FirstOrDefault(d => d.Id == row.Id);
            if (def is null) continue;
            if (row.Value < def.Min || row.Value > def.Max)
            {
                message = $"{def.Label}: допустимо {def.Min}…{def.Max} {def.Unit}.";
                return false;
            }

            var imm = ResolveImmAddresses(hex, def, profile);
            if (imm.Count == 0) continue;

            var encoded = Encode(def.Encoding, row.Value);
            foreach (var addr in imm)
                WriteBe16(hex, addr, encoded);
            applied++;
            notes.Add($"{def.Label}→{row.Value}");
        }

        if (applied == 0)
        {
            message = "Нет известных констант для этого FLASH.";
            return false;
        }

        message = $"FLASH: обновлено {applied}: " + string.Join(", ", notes);
        return true;
    }

    /// <summary>BMSpatcher-стиль: обе ёмкости (Classic+Pro+соседи 15600/5200 не трогаем) → одно значение.</summary>
    public static bool TryApplyCapacity(IntelHexFile hex, ushort mah, out string message)
    {
        var rows = ReadAll(hex)
            .Where(r => r.Id is "cap_classic" or "cap_pro")
            .Select(r => { r.Value = mah; return r; })
            .ToList();
        if (rows.Count == 0)
        {
            // 1.1.5: только classic через скан
            var def = Catalog.First(d => d.Id == "cap_classic");
            var imm = ScanAeByStock(hex, def);
            if (imm.Count == 0)
            {
                message = "Ёмкость FLASH не найдена.";
                return false;
            }

            foreach (var a in imm)
                WriteBe16(hex, a, mah);
            message = $"FLASH: ёмкость → {mah} мА·ч ({imm.Count} мест).";
            return true;
        }

        return TryApplyRows(hex, rows, out message);
    }

    public static bool TryApplyChargeCurrent(IntelHexFile hex, int ma, out string message)
    {
        var rows = ReadAll(hex)
            .Where(r => r.Id is "chg_classic" or "chg_pro")
            .Select(r => { r.Value = ma; return r; })
            .ToList();
        if (rows.Count == 0)
        {
            message = "Ток зарядки FLASH не найден.";
            return false;
        }

        return TryApplyRows(hex, rows, out message);
    }

    public static bool TryReadCapacity(IntelHexFile hex, out ushort? classicMah, out ushort? proMah, out string summary)
    {
        classicMah = null;
        proMah = null;
        var rows = ReadAll(hex);
        var c = rows.FirstOrDefault(r => r.Id == "cap_classic");
        var p = rows.FirstOrDefault(r => r.Id == "cap_pro");
        if (c is null && p is null)
        {
            summary = "ёмкость в FLASH: не найдена";
            return false;
        }

        classicMah = c is null ? null : (ushort)c.Value;
        proMah = p is null ? null : (ushort)p.Value;
        if (classicMah == proMah && classicMah is not null)
            summary = $"ёмкость в FLASH: {classicMah} мА·ч";
        else
            summary = $"ёмкость в FLASH: Classic {classicMah?.ToString() ?? "—"} / Pro {proMah?.ToString() ?? "—"}";
        return true;
    }

    public static bool TryReadChargeCurrent(IntelHexFile hex, out int? classicMa, out int? proMa, out string summary)
    {
        classicMa = null;
        proMa = null;
        var rows = ReadAll(hex);
        var c = rows.FirstOrDefault(r => r.Id == "chg_classic");
        var p = rows.FirstOrDefault(r => r.Id == "chg_pro");
        if (c is null && p is null)
        {
            summary = "ток зарядки в FLASH: не найден";
            return false;
        }

        classicMa = c?.Value;
        proMa = p?.Value;
        if (classicMa == proMa && classicMa is not null)
            summary = $"ток зарядки в FLASH: {classicMa} мА";
        else
            summary = $"ток зарядки в FLASH: Classic {classicMa?.ToString() ?? "—"} / Pro {proMa?.ToString() ?? "—"}";
        return true;
    }

    private static List<uint> ResolveImmAddresses(IntelHexFile hex, FirmConstDef def, string profile)
    {
        uint[]? table = null;
        if (profile == "1.2.8" && Opcodes128.TryGetValue(def.Id, out var t128))
            table = t128;
        else
            table = def.OpcodeAddresses;

        var fromTable = new List<uint>();
        if (table is not null)
        {
            foreach (var op in table)
            {
                if (!ProgramMemory.Contains(op) || op + 2 > ProgramMemory.End) continue;
                if (hex.Read(op) != LdwXImm16) continue;
                fromTable.Add(op + 1);
            }
        }

        if (fromTable.Count > 0)
            return fromTable.Distinct().OrderBy(a => a).ToList();

        return ScanAeByStock(hex, def);
    }

    private static List<uint> ScanAeByStock(IntelHexFile hex, FirmConstDef def)
    {
        var stockRaw = Encode(def.Encoding, def.Stock);
        var hits = new List<uint>();
        for (uint a = ProgramMemory.Start; a + 2 <= ProgramMemory.End; a++)
        {
            if (hex.Read(a) != LdwXImm16) continue;
            if (ReadBe16(hex, a + 1) == stockRaw)
                hits.Add(a + 1);
        }

        return hits;
    }

    private static int Decode(FirmConstEncoding enc, ushort raw) =>
        enc == FirmConstEncoding.NegMilliAmps ? -unchecked((short)raw) : raw;

    private static ushort Encode(FirmConstEncoding enc, int value) =>
        enc == FirmConstEncoding.NegMilliAmps
            ? (ushort)((-value) & 0xFFFF)
            : (ushort)value;

    private static ushort ReadBe16(IntelHexFile hex, uint address) =>
        (ushort)((hex.Read(address) << 8) | hex.Read(address + 1));

    private static void WriteBe16(IntelHexFile hex, uint address, ushort value)
    {
        hex.Write(address, (byte)((value >> 8) & 0xFF));
        hex.Write(address + 1, (byte)(value & 0xFF));
    }
}
