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

    /// <summary>Каталог известных констант (1.2.6 / 1.2.8 / 1.4.1; часть есть и в 1.1.5 через скан).</summary>
    public static IReadOnlyList<FirmConstDef> Catalog { get; } =
    [
        new()
        {
            Id = "cap_classic", Label = "Ёмкость Classic", Unit = "мА·ч", Group = "Ёмкость",
            Encoding = FirmConstEncoding.UInt16Be, Min = 1000, Max = 20000, Stock = 7800,
            OpcodeAddresses = Mirrored(0xAE84, 0xB76C), // 1.2.6; 1.2.8/1.4.1 — таблицы ниже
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
            Id = "cap_aux_12400", Label = "Неизвестный параметр (сток 12400, 1.4.1)", Unit = "ед.", Group = "Ёмкость",
            Encoding = FirmConstEncoding.UInt16Be, Min = 1000, Max = 20000, Stock = 12400,
        },
        new()
        {
            Id = "cap_aux_7650", Label = "Неизвестный параметр (сток 7650, 1.4.1)", Unit = "ед.", Group = "Ёмкость",
            Encoding = FirmConstEncoding.UInt16Be, Min = 1000, Max = 20000, Stock = 7650,
        },
        // Ninebot (E/ESX/Max/T15): якоря из мануалов; адреса плавают — скан по Stock.
        new()
        {
            Id = "cap_nb_15300", Label = "Ёмкость Max G30", Unit = "мА·ч", Group = "Ёмкость",
            Encoding = FirmConstEncoding.UInt16Be, Min = 1000, Max = 30000, Stock = 15300,
        },
        new()
        {
            Id = "cap_nb_15000", Label = "Неизвестный параметр (сток 15000, Max)", Unit = "ед.", Group = "Ёмкость",
            Encoding = FirmConstEncoding.UInt16Be, Min = 1000, Max = 30000, Stock = 15000,
        },
        new()
        {
            Id = "cap_nb_10200", Label = "Неизвестный параметр (сток 10200, Max/E45)", Unit = "ед.", Group = "Ёмкость",
            Encoding = FirmConstEncoding.UInt16Be, Min = 1000, Max = 30000, Stock = 10200,
        },
        new()
        {
            Id = "cap_nb_5200", Label = "Ёмкость ESX (NEB1002)", Unit = "мА·ч", Group = "Ёмкость",
            Encoding = FirmConstEncoding.UInt16Be, Min = 1000, Max = 20000, Stock = 5200,
        },
        new()
        {
            Id = "cap_nb_5100", Label = "Ёмкость E22 / ES (сток 5100)", Unit = "мА·ч", Group = "Ёмкость",
            Encoding = FirmConstEncoding.UInt16Be, Min = 1000, Max = 20000, Stock = 5100,
        },
        new()
        {
            Id = "cap_nb_5960", Label = "Ёмкость E25 (сток 5960)", Unit = "мА·ч", Group = "Ёмкость",
            Encoding = FirmConstEncoding.UInt16Be, Min = 1000, Max = 20000, Stock = 5960,
        },
        new()
        {
            Id = "cap_nb_4000", Label = "Ёмкость T15 (NEF1001-T)", Unit = "мА·ч", Group = "Ёмкость",
            Encoding = FirmConstEncoding.UInt16Be, Min = 1000, Max = 20000, Stock = 4000,
        },
        new()
        {
            Id = "cap_nb_4650", Label = "Ёмкость T15 (NEF1001-X)", Unit = "мА·ч", Group = "Ёмкость",
            Encoding = FirmConstEncoding.UInt16Be, Min = 1000, Max = 20000, Stock = 4650,
        },
        new()
        {
            Id = "cap_nb_4600", Label = "Неизвестный параметр (сток 4600, ESX/E)", Unit = "ед.", Group = "Ёмкость",
            Encoding = FirmConstEncoding.UInt16Be, Min = 1000, Max = 20000, Stock = 4600,
        },
        // Соседи основной ёмкости в том же блоке (роль не доказана — не путать с mAh пака).
        new()
        {
            Id = "cap_nb_5000", Label = "Рядом с ёмкостью (сток 5000)", Unit = "ед.", Group = "Ёмкость",
            Encoding = FirmConstEncoding.UInt16Be, Min = 1000, Max = 20000, Stock = 5000,
        },
        new()
        {
            Id = "cap_nb_5001", Label = "Рядом с ёмкостью (сток 5001)", Unit = "ед.", Group = "Ёмкость",
            Encoding = FirmConstEncoding.UInt16Be, Min = 1000, Max = 20000, Stock = 5001,
        },
        new()
        {
            Id = "cap_nb_4950", Label = "Рядом с ёмкостью ESX (сток 4950)", Unit = "ед.", Group = "Ёмкость",
            Encoding = FirmConstEncoding.UInt16Be, Min = 1000, Max = 20000, Stock = 4950,
        },
        new()
        {
            Id = "cap_nb_4700", Label = "Рядом с ёмкостью (сток 4700)", Unit = "ед.", Group = "Ёмкость",
            Encoding = FirmConstEncoding.UInt16Be, Min = 1000, Max = 20000, Stock = 4700,
        },
        new()
        {
            Id = "cap_nb_5450", Label = "Рядом с ёмкостью E25 (сток 5450)", Unit = "ед.", Group = "Ёмкость",
            Encoding = FirmConstEncoding.UInt16Be, Min = 1000, Max = 20000, Stock = 5450,
        },
        new()
        {
            Id = "cap_nb_5850", Label = "Рядом с ёмкостью (сток 5850)", Unit = "ед.", Group = "Ёмкость",
            Encoding = FirmConstEncoding.UInt16Be, Min = 1000, Max = 20000, Stock = 5850,
        },
        new()
        {
            Id = "cap_nb_6000", Label = "Рядом с ёмкостью (сток 6000)", Unit = "ед.", Group = "Ёмкость",
            Encoding = FirmConstEncoding.UInt16Be, Min = 1000, Max = 20000, Stock = 6000,
        },
        new()
        {
            Id = "cap_nb_6400", Label = "Рядом с ёмкостью (сток 6400)", Unit = "ед.", Group = "Ёмкость",
            Encoding = FirmConstEncoding.UInt16Be, Min = 1000, Max = 20000, Stock = 6400,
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
            Id = "chg_6500", Label = "Ток зарядки (сток 6500, 1.4.1)", Unit = "мА", Group = "Токи",
            Encoding = FirmConstEncoding.NegMilliAmps, Min = 500, Max = 8000, Stock = 6500,
        },
        new()
        {
            Id = "chg_nb_2499", Label = "Ток зарядки (сток 2499)", Unit = "мА", Group = "Токи",
            Encoding = FirmConstEncoding.NegMilliAmps, Min = 500, Max = 8000, Stock = 2499,
        },
        new()
        {
            Id = "chg_nb_6999", Label = "Ток зарядки Max (сток 6999)", Unit = "мА", Group = "Токи",
            Encoding = FirmConstEncoding.NegMilliAmps, Min = 500, Max = 10000, Stock = 6999,
        },
        // Пороги тока пака (не bleed балансировки). Есть почти во всех STM8-прошивках.
        new()
        {
            Id = "cur_1100", Label = "Порог тока пака (сток 1100)", Unit = "мА", Group = "Токи",
            Encoding = FirmConstEncoding.NegMilliAmps, Min = 100, Max = 8000, Stock = 1100,
            OpcodeAddresses = Mirrored(0x9A61),
        },
        new()
        {
            Id = "cur_800", Label = "Порог тока пака (сток 800)", Unit = "мА", Group = "Токи",
            Encoding = FirmConstEncoding.NegMilliAmps, Min = 100, Max = 8000, Stock = 800,
            OpcodeAddresses = Mirrored(0x9AEE),
        },
        new()
        {
            Id = "cur_nb_999", Label = "Порог тока пака (сток 999)", Unit = "мА", Group = "Токи",
            Encoding = FirmConstEncoding.NegMilliAmps, Min = 100, Max = 8000, Stock = 999,
        },
        new()
        {
            Id = "cur_499", Label = "Порог тока пака (сток 499)", Unit = "мА", Group = "Токи",
            Encoding = FirmConstEncoding.NegMilliAmps, Min = 50, Max = 8000, Stock = 499,
        },
        new()
        {
            Id = "cur_200", Label = "Порог тока пака (сток 200)", Unit = "мА", Group = "Токи",
            Encoding = FirmConstEncoding.NegMilliAmps, Min = 50, Max = 8000, Stock = 200,
        },
        new()
        {
            Id = "cur_100", Label = "Порог тока пака (сток 100)", Unit = "мА", Group = "Токи",
            Encoding = FirmConstEncoding.NegMilliAmps, Min = 50, Max = 8000, Stock = 100,
        },
        new()
        {
            Id = "cell_full", Label = "Ячейка полная (OVP / 100%)", Unit = "мВ", Group = "Напряжения",
            Encoding = FirmConstEncoding.UInt16Be, Min = 3000, Max = 4500, Stock = 4200,
            OpcodeAddresses = Mirrored(0x922B),
        },
        new()
        {
            Id = "cell_full_4230", Label = "Ячейка полная (OVP / 100%)", Unit = "мВ", Group = "Напряжения",
            Encoding = FirmConstEncoding.UInt16Be, Min = 3000, Max = 4500, Stock = 4230,
        },
        new()
        {
            Id = "cell_low", Label = "Ячейка низкая (около UVP)", Unit = "мВ", Group = "Напряжения",
            Encoding = FirmConstEncoding.UInt16Be, Min = 1500, Max = 4000, Stock = 2750,
            OpcodeAddresses = [0x923E, 0xABC4, 0xCA3E, 0xE3C4],
        },
        new()
        {
            Id = "cell_low_2800", Label = "Ячейка низкая (около UVP)", Unit = "мВ", Group = "Напряжения",
            Encoding = FirmConstEncoding.UInt16Be, Min = 1500, Max = 4000, Stock = 2800,
        },
        new()
        {
            Id = "v_4120", Label = "Высокий порог ячейки (~конец заряда)", Unit = "мВ", Group = "Напряжения",
            Encoding = FirmConstEncoding.UInt16Be, Min = 2000, Max = 5000, Stock = 4120,
            OpcodeAddresses = [0xA1CE, 0xAB27, 0xD9CE, 0xE327],
        },
        new()
        {
            Id = "v_4100", Label = "Высокий порог ячейки (~конец заряда)", Unit = "мВ", Group = "Напряжения",
            Encoding = FirmConstEncoding.UInt16Be, Min = 2000, Max = 5000, Stock = 4100,
        },
        new()
        {
            Id = "v_3600", Label = "Мин. для балансировки ячеек", Unit = "мВ", Group = "Напряжения",
            Encoding = FirmConstEncoding.UInt16Be, Min = 2000, Max = 5000, Stock = 3600,
            OpcodeAddresses = Mirrored(0xAC5E),
        },
        new()
        {
            Id = "v_3650", Label = "Номинал ячейки", Unit = "мВ", Group = "Напряжения",
            Encoding = FirmConstEncoding.UInt16Be, Min = 2000, Max = 5000, Stock = 3650,
        },
        // Xiaomi 1.2.6+: окна SOC A/B. Ninebot: окна C…H (тройки high/mid/low).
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
            Id = "v_4185", Label = "Окно C: верхний порог", Unit = "мВ", Group = "Напряжения",
            Encoding = FirmConstEncoding.UInt16Be, Min = 2000, Max = 5000, Stock = 4185,
        },
        new()
        {
            Id = "v_3662", Label = "Окно C: средний порог", Unit = "мВ", Group = "Напряжения",
            Encoding = FirmConstEncoding.UInt16Be, Min = 2000, Max = 5000, Stock = 3662,
        },
        new()
        {
            Id = "v_3403", Label = "Окно C: нижний порог", Unit = "мВ", Group = "Напряжения",
            Encoding = FirmConstEncoding.UInt16Be, Min = 2000, Max = 5000, Stock = 3403,
        },
        new()
        {
            Id = "v_4172", Label = "Окно D: верхний порог", Unit = "мВ", Group = "Напряжения",
            Encoding = FirmConstEncoding.UInt16Be, Min = 2000, Max = 5000, Stock = 4172,
        },
        new()
        {
            Id = "v_3660", Label = "Окно D: средний порог", Unit = "мВ", Group = "Напряжения",
            Encoding = FirmConstEncoding.UInt16Be, Min = 2000, Max = 5000, Stock = 3660,
        },
        new()
        {
            Id = "v_3400", Label = "Окно D: нижний порог", Unit = "мВ", Group = "Напряжения",
            Encoding = FirmConstEncoding.UInt16Be, Min = 2000, Max = 5000, Stock = 3400,
        },
        new()
        {
            Id = "v_4170", Label = "Окно E: верхний порог", Unit = "мВ", Group = "Напряжения",
            Encoding = FirmConstEncoding.UInt16Be, Min = 2000, Max = 5000, Stock = 4170,
        },
        new()
        {
            Id = "v_3700", Label = "Окно E: средний порог", Unit = "мВ", Group = "Напряжения",
            Encoding = FirmConstEncoding.UInt16Be, Min = 2000, Max = 5000, Stock = 3700,
        },
        new()
        {
            Id = "v_4186", Label = "Окно F: верхний порог", Unit = "мВ", Group = "Напряжения",
            Encoding = FirmConstEncoding.UInt16Be, Min = 2000, Max = 5000, Stock = 4186,
        },
        new()
        {
            Id = "v_3687", Label = "Окно F: средний порог", Unit = "мВ", Group = "Напряжения",
            Encoding = FirmConstEncoding.UInt16Be, Min = 2000, Max = 5000, Stock = 3687,
        },
        new()
        {
            Id = "v_3344", Label = "Окно F: нижний порог", Unit = "мВ", Group = "Напряжения",
            Encoding = FirmConstEncoding.UInt16Be, Min = 2000, Max = 5000, Stock = 3344,
        },
        new()
        {
            Id = "v_4183", Label = "Окно G: верхний порог", Unit = "мВ", Group = "Напряжения",
            Encoding = FirmConstEncoding.UInt16Be, Min = 2000, Max = 5000, Stock = 4183,
        },
        new()
        {
            Id = "v_3680", Label = "Окно G: средний порог", Unit = "мВ", Group = "Напряжения",
            Encoding = FirmConstEncoding.UInt16Be, Min = 2000, Max = 5000, Stock = 3680,
        },
        new()
        {
            Id = "v_3470", Label = "Окно G: нижний порог", Unit = "мВ", Group = "Напряжения",
            Encoding = FirmConstEncoding.UInt16Be, Min = 2000, Max = 5000, Stock = 3470,
        },
        new()
        {
            Id = "v_3717", Label = "Окно H: средний порог", Unit = "мВ", Group = "Напряжения",
            Encoding = FirmConstEncoding.UInt16Be, Min = 2000, Max = 5000, Stock = 3717,
        },
        new()
        {
            Id = "v_3142", Label = "Окно H: нижний порог", Unit = "мВ", Group = "Напряжения",
            Encoding = FirmConstEncoding.UInt16Be, Min = 2000, Max = 5000, Stock = 3142,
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

    // 1.2.8: другие адреса ёмкости/токов — отдельная таблица opcode.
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

    // 1.4.1 (PRO2 OTA): образ с 0x9000; зеркало +0x3800 обычно отсутствует.
    private static readonly Dictionary<string, uint[]> Opcodes141 = new()
    {
        ["cap_classic"] = [0x9592, 0x959A, 0xAD60],
        ["cap_pro"] = [0xAB57, 0xAD4E],
        ["cap_aux_5200"] = [0xAD10],
        ["cap_aux_12400"] = [0xAB5D, 0xAB6B, 0xAB87, 0xAD26],
        ["cap_aux_7650"] = [0x95AE, 0x95B6, 0xAB79, 0xAB95, 0xAD72],
        ["chg_pro"] = [0x99D3],
        ["chg_classic"] = [0x99D8],
        ["chg_6500"] = [0x99C1],
        ["cur_1100"] = [0x98DF],
        ["cur_800"] = [0x996C],
        ["cell_full"] = [0x91F6],
        ["cell_low"] = [0x9209, 0xAE63],
        ["v_3600"] = [0xAEFD],
        ["v_3625"] = [0xACDF],
        ["v_3375"] = [0xACE5],
        ["v_3666"] = [0xAD39],
        ["v_3333"] = [0xAD3F],
        ["aux_3000"] = [0xBC62],
        ["aux_10000"] = [0xBC8D],
    };

    // 1.1.6 (PRO early): ёмкости есть, токов −2500/−4500 нет.
    private static readonly Dictionary<string, uint[]> Opcodes116 = new()
    {
        ["cap_classic"] = [0xACE9, 0xB690],
        ["cap_pro"] = [0xACDA, 0xB6AD],
        ["cap_aux_5200"] = [0xACF4, 0xB67E],
        ["cell_full"] = [0x93F2],
        ["cell_low"] = [0x9405, 0xA8A3],
        ["v_4120"] = [0x9D87, 0xA806],
        ["v_3600"] = [0xAA18],
        ["cur_800"] = [0x9C47],
        ["aux_3000"] = [0xB9AC],
        ["aux_10000"] = [0xB9D7],
    };

    // 1.0.7 (M365 early): только Classic 7800.
    private static readonly Dictionary<string, uint[]> Opcodes107 = new()
    {
        ["cap_classic"] = [0xAA9D, 0xB63D],
        ["cap_aux_5200"] = [0xAAA8, 0xB628],
        ["cell_low"] = [0x93C3, 0xC115],
        ["v_4120"] = [0xA181, 0xB800, 0xBFEB],
        ["v_3600"] = [0xA7BF],
        ["cur_800"] = [0x9DBF],
        ["aux_3000"] = [0xB84C],
        ["aux_10000"] = [0xB877],
    };

    public static bool HasFlashImage(IntelHexFile hex) => ProgramMemory.CountPresent(hex) > 0;

    /// <summary>Lite / 1S / PRO2 (общая карта SN/пресетов EEPROM).</summary>
    public static bool IsPro2Family(string profile) => profile is "1.2.8" or "1.4.1";

    /// <summary>M365 / PRO (литера J/X как у классики).</summary>
    public static bool IsClassicFamily(string profile) =>
        profile is "1.0.7" or "1.1.5" or "1.1.6" or "1.2.6";

    /// <summary>Ninebot E / ESX / Max / T15 (STM8, другие якоря ёмкости).</summary>
    public static bool IsNinebotFamily(string profile) =>
        profile is "max1.5" or "esx1.5" or "esx1.4.9" or "esx1.3" or "t15";

    public static string DetectProfile(IntelHexFile hex)
    {
        // Xiaomi M365-линейка: AE + imm по фиксированным адресам.
        if (MatchAeImm(hex, 0xAB57, 12800)) return "1.4.1";
        if (MatchAeImm(hex, 0xAE9E, 12800)) return "1.2.8";
        if (MatchAeImm(hex, 0xAE66, 12800)) return "1.2.6";
        if (MatchAeImm(hex, 0xACDA, 12800) && MatchAeImm(hex, 0xACE9, 7800)) return "1.1.6";
        if (MatchAeImm(hex, 0xACB4, 7800)) return "1.1.5";
        if (MatchAeImm(hex, 0xAA9D, 7800)) return "1.0.7";

        // Ninebot: якоря из мануалов (адреса плавают между минорными версиями).
        if (HasAeImm(hex, 15300) || HasAeNegMa(hex, 6999)) return "max1.5";
        if (HasAeImm(hex, 4000) && HasAeImm(hex, 4650)) return "t15";
        if (HasAeImm(hex, 5100) && HasAeImm(hex, 5960)) return "esx1.5";
        if (HasAeImm(hex, 5200) && HasAeImm(hex, 5960)) return "esx1.4.9";
        if (HasAeImm(hex, 5200)) return "esx1.3";
        // ESX/Max без AE-ёмкости (напр. ESX 1.2.2, Max 1.3.4): по току зарядки.
        if (HasAeNegMa(hex, 2499)) return "esx1.3";
        return "unknown";
    }

    private static bool MatchAeImm(IntelHexFile hex, uint opcodeAddr, ushort imm)
    {
        if (!ProgramMemory.Contains(opcodeAddr) || opcodeAddr + 2 > ProgramMemory.End)
            return false;
        return hex.Read(opcodeAddr) == LdwXImm16 && ReadBe16(hex, opcodeAddr + 1) == imm;
    }

    private static bool HasAeImm(IntelHexFile hex, ushort imm)
    {
        for (uint a = ProgramMemory.Start; a + 2 <= ProgramMemory.End; a++)
        {
            if (hex.Read(a) != LdwXImm16) continue;
            if (ReadBe16(hex, a + 1) == imm)
                return true;
        }

        return false;
    }

    private static bool HasAeNegMa(IntelHexFile hex, int milliAmps) =>
        HasAeImm(hex, Encode(FirmConstEncoding.NegMilliAmps, milliAmps));

    public static IReadOnlyList<FirmConstRow> ReadAll(IntelHexFile hex)
    {
        var profile = DetectProfile(hex);
        var ninebot = IsNinebotFamily(profile);
        var rows = new List<FirmConstRow>();
        foreach (var def in Catalog)
        {
            if (ninebot)
            {
                // M365-ёмкости не используем; cap_aux_5200 дублирует cap_nb_5200.
                // Токи Xiaomi (−4500/−2500/−6500) пропускаем — у Ninebot свои chg_nb_*.
                if (def.Id.StartsWith("cap_classic", StringComparison.Ordinal) ||
                    def.Id.StartsWith("cap_pro", StringComparison.Ordinal) ||
                    def.Id is "cap_aux_15600" or "cap_aux_5200" or "cap_aux_12400" or "cap_aux_7650" ||
                    def.Id is "chg_pro" or "chg_classic" or "chg_6500")
                    continue;
            }
            else if (def.Id.StartsWith("cap_nb_", StringComparison.Ordinal))
            {
                // Токи chg_nb_*/cur_* общие: −2499 есть и в M365 1.0.7/1.1.x.
                continue;
            }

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
            rows = ReadAll(hex)
                .Where(r => r.Id is "chg_nb_2499" or "chg_nb_6999")
                .Select(r => { r.Value = ma; return r; })
                .ToList();
        }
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
            var nb = rows.Where(r => r.Id.StartsWith("cap_nb_", StringComparison.Ordinal)).ToList();
            if (nb.Count == 0)
            {
                summary = "ёмкость в FLASH: не найдена";
                return false;
            }

            summary = "ёмкость в FLASH: " + string.Join(", ", nb.Select(r => $"{r.Label.Replace("Ёмкость ", "", StringComparison.Ordinal)}={r.Value}"));
            var main = nb.FirstOrDefault(r => r.Id is "cap_nb_15300" or "cap_nb_5200" or "cap_nb_5100" or "cap_nb_4000") ?? nb[0];
            classicMah = (ushort)main.Value;
            return true;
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
            var nb = rows.FirstOrDefault(r => r.Id is "chg_nb_2499" or "chg_nb_6999");
            if (nb is null)
            {
                summary = "ток зарядки в FLASH: не найден";
                return false;
            }

            classicMa = nb.Value;
            summary = $"ток зарядки в FLASH: {nb.Value} мА";
            return true;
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
        // Ninebot: только скан по стоку (адреса ёмкостей гуляют между 1.5.3…1.5.8 и т.п.).
        if (IsNinebotFamily(profile))
            return ScanAeByStock(hex, def);

        uint[]? table = null;
        if (profile == "1.4.1" && Opcodes141.TryGetValue(def.Id, out var t141))
            table = t141;
        else if (profile == "1.2.8" && Opcodes128.TryGetValue(def.Id, out var t128))
            table = t128;
        else if (profile == "1.1.6" && Opcodes116.TryGetValue(def.Id, out var t116))
            table = t116;
        else if (profile == "1.0.7" && Opcodes107.TryGetValue(def.Id, out var t107))
            table = t107;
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
