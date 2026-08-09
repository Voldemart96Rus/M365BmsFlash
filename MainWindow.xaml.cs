using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Microsoft.Win32;
using M365BmsFlash.Services;

namespace M365BmsFlash;

public partial class MainWindow : Window
{
    private readonly Stm8FlashClient _flash = new();
    private IntelHexFile? _dump;
    private DumpLayout _dumpLayout = DumpLayout.FlashOnly;
    private uint _pageBase = ProgramMemory.Start;
    private bool _busy;
    private string _fileToken = "00_00";
    private string _ropSummary = "—";
    private string _snSummary = "—";
    private string _uidSummary = "—";
    private string _eepromSummary = "—";
    private string _flashSummary = "—";
    private string _bmsSummary = "—";
    private bool _fwComboSyncing;

    public MainWindow()
    {
        InitializeComponent();
        AppendLog($"Tools: {_flash.ToolsDirectory}\nTool exists: {_flash.ToolExists}");
        PopulateMcuParts();
        RefreshGlobalSummary();
        RefreshDumpLayoutStatus();
        PopulateFirmwareTree();
    }

    private void PopulateMcuParts()
    {
        PartBox.Items.Clear();
        foreach (var (part, label) in Stm8FlashClient.KnownParts)
        {
            PartBox.Items.Add(new ComboBoxItem
            {
                Content = label,
                Tag = part,
                IsSelected = part == Stm8FlashClient.DefaultPart,
            });
        }

        if (PartBox.SelectedIndex < 0 && PartBox.Items.Count > 0)
            PartBox.SelectedIndex = 0;
    }

    private static readonly HashSet<string> FirmwareSkipDirs = new(StringComparer.OrdinalIgnoreCase)
    {
        "_sh_download", "SH", "bin", "obj",
    };

    private void PopulateFirmwareTree()
    {
        _fwComboSyncing = true;
        try
        {
            ConnBmsModelCombo.Items.Clear();
            FwModelCombo.Items.Clear();
            ConnBmsVersionCombo.Items.Clear();
            FwVersionCombo.Items.Clear();

            var root = Stm8FlashClient.FindFirmwareDir();
            if (!Directory.Exists(root))
            {
                ConnBmsHint.Text = "Папка Firmware не найдена.";
                FwPresetHint.Text = ConnBmsHint.Text;
                _bmsSummary = "—";
                RefreshGlobalSummary();
                return;
            }

            var preferred = new[] { "M365", "PRO", "Lite", "1S", "Pro2", "Mi3", "E", "ESX", "Max", "T15" };
            var models = Directory.GetDirectories(root)
                .Select(Path.GetFileName)
                .Where(n => !string.IsNullOrEmpty(n) && !FirmwareSkipDirs.Contains(n!))
                .Where(n => Directory.GetDirectories(Path.Combine(root, n!)).Any(v =>
                    File.Exists(Path.Combine(v, "stlink.hex"))))
                .Cast<string>()
                .OrderBy(n =>
                {
                    var i = Array.FindIndex(preferred, p => p.Equals(n, StringComparison.OrdinalIgnoreCase));
                    return i < 0 ? 1000 : i;
                })
                .ThenBy(n => n, StringComparer.OrdinalIgnoreCase)
                .ToList();

            foreach (var m in models)
            {
                ConnBmsModelCombo.Items.Add(m);
                FwModelCombo.Items.Add(m);
            }

            if (ConnBmsModelCombo.Items.Count > 0)
            {
                ConnBmsModelCombo.SelectedIndex = 0;
                FwModelCombo.SelectedIndex = 0;
            }
            else
            {
                ConnBmsHint.Text = "Нет пресетов. Запустите Firmware/_sh_download/reorganize_firmware.py";
                FwPresetHint.Text = ConnBmsHint.Text;
                _bmsSummary = "—";
                RefreshGlobalSummary();
                return;
            }
        }
        finally
        {
            _fwComboSyncing = false;
        }

        // Заполняем версии и выбираем последнюю (вне sync-флага).
        ReloadFirmwareVersions(preferLatest: true);
    }

    private void ConnBmsModelCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_fwComboSyncing) return;
        if (ConnBmsModelCombo.SelectedItem is not string model) return;

        _fwComboSyncing = true;
        try
        {
            FwModelCombo.SelectedItem = model;
        }
        finally
        {
            _fwComboSyncing = false;
        }

        ReloadFirmwareVersions(preferLatest: true);
    }

    private void FwModelCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_fwComboSyncing) return;
        if (FwModelCombo.SelectedItem is not string model) return;

        _fwComboSyncing = true;
        try
        {
            ConnBmsModelCombo.SelectedItem = model;
        }
        finally
        {
            _fwComboSyncing = false;
        }

        ReloadFirmwareVersions(preferLatest: true);
    }

    private void ConnBmsVersionCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_fwComboSyncing) return;
        if (ConnBmsVersionCombo.SelectedItem is not string version) return;

        _fwComboSyncing = true;
        try
        {
            FwVersionCombo.SelectedItem = version;
        }
        finally
        {
            _fwComboSyncing = false;
        }

        RefreshFwPresetHint();
    }

    private void FwVersionCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_fwComboSyncing) return;
        if (FwVersionCombo.SelectedItem is not string version) return;

        _fwComboSyncing = true;
        try
        {
            ConnBmsVersionCombo.SelectedItem = version;
        }
        finally
        {
            _fwComboSyncing = false;
        }

        RefreshFwPresetHint();
    }

    private void ReloadFirmwareVersions(bool preferLatest)
    {
        var model = ConnBmsModelCombo.SelectedItem as string ?? FwModelCombo.SelectedItem as string;
        _fwComboSyncing = true;
        try
        {
            ConnBmsVersionCombo.Items.Clear();
            FwVersionCombo.Items.Clear();
            if (model is null)
            {
                RefreshFwPresetHint();
                return;
            }

            var modelDir = Path.Combine(Stm8FlashClient.FindFirmwareDir(), model);
            if (!Directory.Exists(modelDir))
            {
                RefreshFwPresetHint();
                return;
            }

            var versions = Directory.GetDirectories(modelDir)
                .Where(v => File.Exists(Path.Combine(v, "stlink.hex")))
                .Select(Path.GetFileName)
                .Where(n => !string.IsNullOrEmpty(n))
                .Cast<string>()
                .OrderByDescending(ParseFirmwareVersion)
                .ThenByDescending(n => n, StringComparer.OrdinalIgnoreCase)
                .ToList();

            foreach (var ver in versions)
            {
                ConnBmsVersionCombo.Items.Add(ver);
                FwVersionCombo.Items.Add(ver);
            }

            if (versions.Count > 0)
            {
                var idx = preferLatest ? 0 : Math.Max(0, ConnBmsVersionCombo.SelectedIndex);
                if (idx >= versions.Count) idx = 0;
                ConnBmsVersionCombo.SelectedIndex = idx;
                FwVersionCombo.SelectedIndex = idx;
            }
        }
        finally
        {
            _fwComboSyncing = false;
        }

        RefreshFwPresetHint();
    }

    /// <summary>1.5.8 → (1,5,8); нечисловые хвосты в конец при равном префиксе.</summary>
    private static Version ParseFirmwareVersion(string name)
    {
        var parts = name.Split('.', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        var nums = new int[4];
        for (var i = 0; i < parts.Length && i < 4; i++)
        {
            var digits = new string(parts[i].TakeWhile(char.IsDigit).ToArray());
            if (int.TryParse(digits, out var n))
                nums[i] = n;
        }

        return new Version(nums[0], nums[1], nums[2], nums[3]);
    }

    private string? SelectedFirmwareVersionDir()
    {
        var model = ConnBmsModelCombo.SelectedItem as string ?? FwModelCombo.SelectedItem as string;
        var version = ConnBmsVersionCombo.SelectedItem as string ?? FwVersionCombo.SelectedItem as string;
        if (model is null || version is null) return null;
        var dir = Path.Combine(Stm8FlashClient.FindFirmwareDir(), model, version);
        return Directory.Exists(dir) ? dir : null;
    }

    private void RefreshFwPresetHint()
    {
        var model = ConnBmsModelCombo.SelectedItem as string ?? FwModelCombo.SelectedItem as string;
        var version = ConnBmsVersionCombo.SelectedItem as string ?? FwVersionCombo.SelectedItem as string;
        var dir = SelectedFirmwareVersionDir();
        if (model is null || version is null || dir is null)
        {
            ConnBmsHint.Text = "Выберите модель BMS.";
            FwPresetHint.Text = "Выберите модель и версию.";
            _bmsSummary = "—";
            RefreshGlobalSummary();
            return;
        }

        var parts = new List<string>();
        if (File.Exists(Path.Combine(dir, "stlink.hex")))
            parts.Add("stlink.hex");
        if (File.Exists(Path.Combine(dir, "stlink_fulldump.hex")))
            parts.Add("stlink_fulldump.hex");
        if (File.Exists(Path.Combine(dir, "downg", "FIRM.bin")))
            parts.Add("downg/FIRM.bin");

        var hint = $"{model} {version}\n{dir}\nФайлы: {string.Join(", ", parts)}";
        ConnBmsHint.Text = $"{model} · BMS {version} — пресеты в Firmware/{model}/{version}/";
        FwPresetHint.Text = hint;
        _bmsSummary = $"{model} {version}";
        RefreshGlobalSummary();
    }

    private void PresetFwStlink_Click(object sender, RoutedEventArgs e)
    {
        var dir = SelectedFirmwareVersionDir();
        if (dir is null)
        {
            MessageBox.Show("Выберите модель и версию.", "FLASH", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }

        LoadPresetAbsolute(Path.Combine(dir, "stlink.hex"));
    }

    private void PresetFwFulldump_Click(object sender, RoutedEventArgs e)
    {
        var dir = SelectedFirmwareVersionDir();
        if (dir is null)
        {
            MessageBox.Show("Выберите модель и версию.", "FLASH", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }

        var path = Path.Combine(dir, "stlink_fulldump.hex");
        if (!File.Exists(path))
        {
            MessageBox.Show("Для этой версии нет stlink_fulldump.hex.\nЗагрузите stlink.hex (только FLASH).",
                "FLASH", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }

        LoadPresetAbsolute(path);
    }

    private void PresetFwOpenFolder_Click(object sender, RoutedEventArgs e)
    {
        var dir = SelectedFirmwareVersionDir();
        if (dir is null || !Directory.Exists(dir))
        {
            MessageBox.Show("Выберите модель и версию.", "FLASH", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }

        System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo
        {
            FileName = dir,
            UseShellExecute = true,
        });
    }

    private void LoadPresetAbsolute(string path)
    {
        if (!File.Exists(path))
        {
            MessageBox.Show("Файл не найден:\n" + path, "FLASH", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        try
        {
            SetDump(IntelHexFile.Load(path), preferLayout: DumpLayout.FlashOnly);
            DumpInfo.Text = $"Пресет: {path} — {ChipDump.Describe(_dumpLayout, _dump!)}";
            MainTabs.SelectedIndex = 3;
            SetStatus("Пресет загружен: " + Path.GetFileName(path));
        }
        catch (Exception ex)
        {
            MessageBox.Show(ex.Message, "FLASH", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private void ApplyClientSettings()
    {
        if (ProgrammerBox.SelectedItem is ComboBoxItem item)
            _flash.Programmer = item.Content?.ToString() ?? Stm8FlashClient.DefaultProgrammer;

        var part = Stm8FlashClient.DefaultPart;
        if (PartBox.SelectedItem is ComboBoxItem partItem && partItem.Tag is string tagged && !string.IsNullOrWhiteSpace(tagged))
            part = tagged.Trim();
        else if (PartBox.SelectedItem is ComboBoxItem legacy && legacy.Content is string text && text.StartsWith("stm8", StringComparison.OrdinalIgnoreCase))
            part = text.Trim();
        _flash.Part = part;
    }

    private async void Status_Click(object sender, RoutedEventArgs e)
    {
        if (!await BeginBusyAsync()) return;
        try
        {
            ApplyClientSettings();
            SetStatus("Вход в SWIM / проверка ROP…");
            var (status, rop, detail) = await _flash.ProbeStatusAsync();
            ApplyStatusBadge(status, rop);
            AppendLog("=== Статус ===\n" + detail);
            SetStatus(status switch
            {
                ChipStatus.Open => "Чип открыт (можно читать/писать).",
                ChipStatus.Protected => "Чип закрыт ROP — нужен Unlock перед прошивкой.",
                ChipStatus.NoLink => "Нет связи. Нужны 3.3V/SWIM/GND/RST; если MCU работал — повторите «Статус».",
                _ => "Статус неизвестен.",
            });
        }
        finally { EndBusy(); }
    }

    private void ApplyStatusBadge(ChipStatus status, byte? rop)
    {
        StatusBadge.Text = status switch
        {
            ChipStatus.Open => OptionBytes.DescribeRop(rop ?? OptionBytes.RopOff),
            ChipStatus.Protected => "Закрыт (ROP ON)",
            ChipStatus.NoLink => "Нет связи",
            _ => "Неизвестно",
        };
        StatusBadge.Foreground = status switch
        {
            ChipStatus.Open => new SolidColorBrush(Color.FromRgb(0x05, 0x96, 0x69)),
            ChipStatus.Protected => new SolidColorBrush(Color.FromRgb(0xDC, 0x26, 0x26)),
            ChipStatus.NoLink => new SolidColorBrush(Color.FromRgb(0xB4, 0x53, 0x09)),
            _ => new SolidColorBrush(Color.FromRgb(0x6B, 0x72, 0x80)),
        };

        _ropSummary = StatusBadge.Text;
        RefreshGlobalSummary();
    }

    private void RefreshGlobalSummary()
    {
        GlobalRopText.Text = "ROP: " + _ropSummary;
        GlobalSnText.Text = "SN: " + _snSummary;
        GlobalUidText.Text = "UID: " + _uidSummary;
        GlobalEepromText.Text = "EEPROM: " + _eepromSummary;
        GlobalFlashText.Text = "Flash: " + _flashSummary;
        GlobalBmsText.Text = "BMS: " + _bmsSummary;
    }

    private string? MaterializeEditorFlashTemp()
    {
        if (_dump is null || ProgramMemory.CountPresent(_dump) == 0)
            return null;
        var tmp = Path.Combine(Path.GetTempPath(), $"m365_editor_flash_{Guid.NewGuid():N}.hex");
        ChipDump.Save(_dump, DumpLayout.FlashOnly, tmp);
        return tmp;
    }

    private async void Flash_Click(object sender, RoutedEventArgs e)
    {
        if (_dump is null || ProgramMemory.CountPresent(_dump) == 0)
        {
            MessageBox.Show(
                "В редакторе нет FLASH.\nВыберите пресет на вкладке «1. FLASH» или «Открыть HEX…» в редакторе / «Считать FLASH».",
                "Flash",
                MessageBoxButton.OK,
                MessageBoxImage.Warning);
            return;
        }

        var path = MaterializeEditorFlashTemp();
        if (path is null) return;

        if (!await BeginBusyAsync()) return;
        try
        {
            ApplyClientSettings();
            SetStatus("Проверка ROP перед прошивкой…");
            var (status, rop, detail) = await _flash.ProbeStatusAsync();
            ApplyStatusBadge(status, rop);
            AppendLog("=== Pre-flash status ===\n" + detail);

            if (status == ChipStatus.NoLink)
            {
                MessageBox.Show("Нет связи со ST-Link / BMS.", "Flash", MessageBoxButton.OK, MessageBoxImage.Error);
                return;
            }

            if (status == ChipStatus.Protected)
            {
                var confirm = MessageBox.Show(
                    "Чип закрыт (ROP ON).\nСнять защиту? Это ПОЛНОСТЬЮ сотрёт flash и EEPROM, затем будет записана прошивка из редактора.",
                    "Unlock + Flash",
                    MessageBoxButton.YesNo,
                    MessageBoxImage.Warning);
                if (confirm != MessageBoxResult.Yes) return;

                SetStatus("Unlock (−u)…");
                var unlock = await _flash.UnlockAsync();
                AppendLog("=== Unlock ===\n" + unlock.Output);
                if (!unlock.Ok)
                {
                    var optOff = OptionBytes.WriteRopHexToTemp(enableProtection: false);
                    try
                    {
                        var wopt = await _flash.WriteOptAsync(optOff);
                        AppendLog("=== Write OPT ROP OFF ===\n" + wopt.Output);
                        if (!wopt.Ok)
                        {
                            MessageBox.Show("Не удалось снять ROP.\n" + unlock.Output, "Flash",
                                MessageBoxButton.OK, MessageBoxImage.Error);
                            return;
                        }
                    }
                    finally { TryDelete(optOff); }
                }
            }

            SetStatus("Прошивка FLASH из редактора…");
            var write = await _flash.WriteFlashAsync(path);
            AppendLog("=== Write flash ===\n" + write.Output);
            if (!write.Ok)
            {
                MessageBox.Show("Ошибка прошивки.\nСм. лог.", "Flash", MessageBoxButton.OK, MessageBoxImage.Error);
                SetStatus("Прошивка не удалась.");
                return;
            }

            SetStatus("Verify…");
            var verify = await _flash.VerifyFlashAsync(path);
            AppendLog("=== Verify ===\n" + verify.Output);

            SetStatus(verify.Ok ? "Прошивка OK (verify passed)." : "Прошивка записана, verify с предупреждениями.");
            _flashSummary = verify.Ok ? "OK (verify)" : "записана (verify с предупреждениями)";
            RefreshGlobalSummary();

            if (DataMemory.HasEepromPayload(_dump))
            {
                SetStatus("В буфере есть EEPROM — запись DATA MEMORY…");
                var ee = await _flash.WriteEepromImageAsync(_dump);
                AppendLog("=== Write EEPROM (из буфера FULL) ===\n" + ee.Output);
                if (!ee.Ok)
                {
                    MessageBox.Show(
                        "Flash записан, но EEPROM из буфера не записался.\nСм. лог.",
                        "Flash",
                        MessageBoxButton.OK,
                        MessageBoxImage.Warning);
                }
                else
                {
                    SetStatus("Verify EEPROM…");
                    var ve = await _flash.VerifyEepromImageAsync(_dump);
                    AppendLog("=== Verify EEPROM (после записи) ===\n" + ve.Output);
                    if (!ve.Ok)
                    {
                        MessageBox.Show(
                            "EEPROM записан, но verify не прошёл.\nСм. лог.",
                            "Flash",
                            MessageBoxButton.OK,
                            MessageBoxImage.Warning);
                    }
                }
            }

            SetStatus("Проверка ROP и EEPROM после прошивки…");
            var (postStatus, postRop, postDetail) = await _flash.ProbeStatusAsync();
            ApplyStatusBadge(postStatus, postRop);
            AppendLog("=== Post-flash status ===\n" + postDetail);

            var needInit = await TryCheckEepromNeedAsync();
            var summary =
                $"Прошивка: {_flashSummary}\n" +
                $"ROP: {_ropSummary}\n" +
                $"EEPROM: {_eepromSummary}";

            if (needInit == true)
            {
                var offer = MessageBox.Show(
                    summary + "\n\nEEPROM нужно инициализировать (иначе ошибка 22).\nЗапустить инициализацию сейчас?",
                    "После прошивки",
                    MessageBoxButton.YesNo,
                    MessageBoxImage.Question);
                if (offer == MessageBoxResult.Yes)
                {
                    MainTabs.SelectedIndex = 2;
                    await InitEepromCoreAsync(showStartPrompt: false);
                }
                else
                {
                    MessageBox.Show(
                        summary + "\n\nИнициализацию можно сделать на вкладке «2. EEPROM».",
                        "Flash",
                        MessageBoxButton.OK,
                        MessageBoxImage.Information);
                }
            }
            else
            {
                MessageBox.Show(
                    summary + (needInit == false
                        ? "\n\nИнициализация EEPROM не требуется."
                        : "\n\nEEPROM проверить не удалось — смотрите лог / вкладку «2. EEPROM»."),
                    "Flash",
                    MessageBoxButton.OK,
                    needInit == false ? MessageBoxImage.Information : MessageBoxImage.Warning);
            }
        }
        finally
        {
            TryDelete(path);
            EndBusy();
        }
    }

    private async void ReadFlash_Click(object sender, RoutedEventArgs e)
    {
        if (!await BeginBusyAsync()) return;
        var tmp = Path.Combine(Path.GetTempPath(), $"m365_flash_read_{Guid.NewGuid():N}.hex");
        try
        {
            ApplyClientSettings();
            SetStatus("Чтение flash…");
            var r = await _flash.ReadFlashAsync(tmp);
            AppendLog("=== Read flash ===\n" + r.Output);
            if (!r.Ok || !File.Exists(tmp))
            {
                MessageBox.Show(
                    r.LooksProtected
                        ? "Чип закрыт ROP — чтение невозможно. Снимите защиту (Unlock)."
                        : "Не удалось считать flash.\nСм. лог.",
                    "Read",
                    MessageBoxButton.OK,
                    MessageBoxImage.Error);
                return;
            }

            SetStatus("Verify FLASH…");
            var verify = await _flash.VerifyFlashAsync(tmp);
            AppendLog("=== Verify FLASH (после чтения) ===\n" + verify.Output);
            if (!verify.Ok)
            {
                MessageBox.Show(
                    "FLASH считан, но verify не совпал с чипом.\nСм. лог.",
                    "Verify",
                    MessageBoxButton.OK,
                    MessageBoxImage.Warning);
            }

            _dump = ProgramMemory.ToFullImage(IntelHexFile.Load(tmp));
            _dumpLayout = DumpLayout.FlashOnly;

            SetStatus("Чтение EEPROM (SN/UID для имени)…");
            await TryRefreshSnUidFromEepromAsync();

            RefreshHexGrid();
            DumpInfo.Text =
                $"Считано FLASH: {ChipDump.Describe(_dumpLayout, _dump)}" +
                (verify.Ok ? " · Verify OK" : " · Verify FAIL") +
                ". Чтобы FULL — «2. EEPROM» → «Считать EEPROM».";

            MainTabs.SelectedIndex = 3;
            SetStatus(verify.Ok
                ? "FLASH считан, Verify OK."
                : "FLASH считан, Verify с ошибкой — см. лог.");
        }
        finally
        {
            TryDelete(tmp);
            EndBusy();
        }
    }

    /// <summary>Читает EEPROM и обновляет _fileToken / сводку SN+UID. Ошибки не блокируют flash.</summary>
    private async Task TryRefreshSnUidFromEepromAsync()
    {
        var tmp = Path.Combine(Path.GetTempPath(), $"m365_eeprom_snuid_{Guid.NewGuid():N}.hex");
        try
        {
            var r = await _flash.ReadEepromAsync(tmp);
            AppendLog("=== EEPROM (SN/UID) ===\n" + r.Output);
            if (!r.Ok || !File.Exists(tmp))
                return;
            ShowEepromState(IntelHexFile.Load(tmp));
        }
        catch (Exception ex)
        {
            AppendLog("EEPROM SN/UID: " + ex.Message);
        }
        finally
        {
            try { if (File.Exists(tmp)) File.Delete(tmp); } catch { /* ignore */ }
        }
    }

    private async void Verify_Click(object sender, RoutedEventArgs e)
    {
        if (_dump is null || ProgramMemory.CountPresent(_dump) == 0)
        {
            MessageBox.Show(
                "В редакторе нет FLASH для сверки.\nЗагрузите пресет / HEX или «Считать FLASH».",
                "Verify",
                MessageBoxButton.OK,
                MessageBoxImage.Warning);
            return;
        }

        var path = MaterializeEditorFlashTemp();
        if (path is null) return;

        if (!await BeginBusyAsync()) return;
        try
        {
            ApplyClientSettings();
            SetStatus("Verify…");
            var r = await _flash.VerifyFlashAsync(path);
            AppendLog("=== Verify ===\n" + r.Output);
            SetStatus(r.Ok ? "Verify OK." : "Verify FAIL.");
            MessageBox.Show(r.Ok ? "Содержимое flash совпадает с буфером редактора." : "Несовпадение или ошибка.\nСм. лог.",
                "Verify", MessageBoxButton.OK, r.Ok ? MessageBoxImage.Information : MessageBoxImage.Warning);
        }
        finally
        {
            TryDelete(path);
            EndBusy();
        }
    }

    private async void Unlock_Click(object sender, RoutedEventArgs e)
    {
        var confirm = MessageBox.Show(
            "Unlock (−u) сбросит option bytes и сотрёт flash/EEPROM.\nПродолжить?",
            "Unlock",
            MessageBoxButton.YesNo,
            MessageBoxImage.Warning);
        if (confirm != MessageBoxResult.Yes) return;

        if (!await BeginBusyAsync()) return;
        try
        {
            ApplyClientSettings();
            SetStatus("Unlock…");
            var r = await _flash.UnlockAsync();
            AppendLog("=== Unlock ===\n" + r.Output);
            SetStatus(r.Ok ? "Unlock OK." : "Unlock завершился с ошибкой.");
            await Status_Click_Core();
        }
        finally { EndBusy(); }
    }

    private async void CloseRop_Click(object sender, RoutedEventArgs e)
    {
        var confirm = MessageBox.Show(
            "Закрыть ROP?\nПосле этого flash нельзя будет считать без Unlock (сотрёт flash и EEPROM).",
            "Закрыть ROP",
            MessageBoxButton.YesNo,
            MessageBoxImage.Question);
        if (confirm != MessageBoxResult.Yes) return;

        if (!await BeginBusyAsync()) return;
        try
        {
            ApplyClientSettings();
            SetStatus("Закрытие ROP…");
            var optOn = OptionBytes.WriteRopHexToTemp(enableProtection: true);
            try
            {
                var w = await _flash.WriteOptAsync(optOn);
                AppendLog("=== Close ROP (OPT ON) ===\n" + w.Output);
                if (!w.Ok)
                {
                    MessageBox.Show("Не удалось закрыть ROP.\nСм. лог.", "ROP",
                        MessageBoxButton.OK, MessageBoxImage.Error);
                    SetStatus("Закрытие ROP не удалось.");
                    return;
                }
            }
            finally { TryDelete(optOn); }

            await Status_Click_Core();
            SetStatus("ROP закрыт.");
            MessageBox.Show("ROP закрыт. Чтение flash заблокировано.", "ROP",
                MessageBoxButton.OK, MessageBoxImage.Information);
        }
        finally { EndBusy(); }
    }

    private async Task Status_Click_Core()
    {
        var (status, rop, detail) = await _flash.ProbeStatusAsync();
        ApplyStatusBadge(status, rop);
        AppendLog(detail);
    }

    private void OpenDump_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new OpenFileDialog
        {
            Filter = "Intel HEX (*.hex;*.ihx)|*.hex;*.ihx|Все файлы|*.*",
            Title = "Открыть HEX (FLASH / EEPROM / FULL)",
        };
        if (dlg.ShowDialog() != true) return;
        try
        {
            SetDump(IntelHexFile.Load(dlg.FileName), preferLayout: null);
            if (_dumpLayout is DumpLayout.EepromOnly or DumpLayout.FlashAndEeprom)
                ShowEepromState(DataMemory.ToFullImage(_dump!));
            DumpInfo.Text = $"Открыт: {dlg.FileName} — {ChipDump.Describe(_dumpLayout, _dump!)}";
            SetStatus(_dumpLayout switch
            {
                DumpLayout.FlashAndEeprom => "Fulldump загружен (FLASH + EEPROM).",
                DumpLayout.EepromOnly => "EEPROM загружен.",
                _ => "Дамп FLASH загружен.",
            });
            if (_dumpLayout == DumpLayout.EepromOnly)
                GotoBox.Text = "1000";
            MainTabs.SelectedIndex = 3;
        }
        catch (Exception ex)
        {
            MessageBox.Show(ex.Message, "Open", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private void SaveFlashDump_Click(object sender, RoutedEventArgs e) =>
        SaveDumpPart(DumpLayout.FlashOnly);

    private void SaveEepromDump_Click(object sender, RoutedEventArgs e) =>
        SaveDumpPart(DumpLayout.EepromOnly);

    private void SaveFullDump_Click(object sender, RoutedEventArgs e) =>
        SaveDumpPart(DumpLayout.FlashAndEeprom);

    private void SaveDumpPart(DumpLayout saveAs)
    {
        if (_dump is null)
        {
            MessageBox.Show("Нет данных в редакторе.", "Save", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        if (saveAs == DumpLayout.FlashOnly && ProgramMemory.CountPresent(_dump) == 0)
        {
            MessageBox.Show("В буфере нет FLASH. Сначала «Считать FLASH» или откройте fulldump.", "Save",
                MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        if (saveAs == DumpLayout.EepromOnly && !DataMemory.HasEepromPayload(_dump))
        {
            MessageBox.Show("В буфере нет EEPROM. Сначала «Считать EEPROM» или откройте HEX с DATA MEMORY.", "Save",
                MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        if (saveAs == DumpLayout.FlashAndEeprom &&
            (ProgramMemory.CountPresent(_dump) == 0 || !DataMemory.HasEepromPayload(_dump)))
        {
            MessageBox.Show(
                "Для FULL нужны и FLASH, и EEPROM.\nСчитайте оба или откройте fulldump.",
                "Save",
                MessageBoxButton.OK,
                MessageBoxImage.Warning);
            return;
        }

        var needFlash = saveAs is DumpLayout.FlashOnly or DumpLayout.FlashAndEeprom;
        var needEe = saveAs is DumpLayout.EepromOnly or DumpLayout.FlashAndEeprom;
        if (!OfferApplyPendingEditsBeforeSave(needFlash, needEe))
            return;

        var dlg = new SaveFileDialog
        {
            Filter = "Intel HEX (*.hex)|*.hex",
            FileName = ChipDump.SuggestFileName(saveAs, _fileToken),
            Title = saveAs switch
            {
                DumpLayout.FlashAndEeprom => "Сохранить FULL (FLASH + EEPROM)",
                DumpLayout.EepromOnly => "Сохранить EEPROM",
                _ => "Сохранить FLASH",
            },
        };
        if (dlg.ShowDialog() != true) return;

        try
        {
            ChipDump.Save(_dump, saveAs, dlg.FileName);
            DumpInfo.Text = $"Сохранён: {dlg.FileName} — {ChipDump.Describe(saveAs, ChipDump.Materialize(_dump, saveAs))}";
            SetStatus(saveAs switch
            {
                DumpLayout.FlashAndEeprom => $"FULL сохранён: {dlg.FileName}",
                DumpLayout.EepromOnly => $"EEPROM сохранён: {dlg.FileName}",
                _ => $"FLASH сохранён: {dlg.FileName}",
            });
        }
        catch (Exception ex)
        {
            MessageBox.Show(ex.Message, "Save", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    /// <summary>
    /// Если в полях FLASH/EEPROM есть правки без «Применить» — предложить применить перед сохранением.
    /// false = пользователь отменил сохранение.
    /// </summary>
    private bool OfferApplyPendingEditsBeforeSave(bool checkFlash, bool checkEeprom)
    {
        var flashPending = checkFlash && HasPendingFlashEdits();
        var eePending = checkEeprom && HasPendingEepromEdits();
        if (!flashPending && !eePending)
            return true;

        var parts = new List<string>();
        if (flashPending) parts.Add("FLASH (таблица констант)");
        if (eePending) parts.Add("EEPROM (поля справа)");
        var what = string.Join(" и ", parts);

        var ans = MessageBox.Show(
            $"Есть несохранённые правки в {what}.\n\n" +
            "Да — применить к буферу, затем сохранить\n" +
            "Нет — сохранить без этих правок\n" +
            "Отмена — не сохранять",
            "Применить правки?",
            MessageBoxButton.YesNoCancel,
            MessageBoxImage.Question);

        if (ans == MessageBoxResult.Cancel)
            return false;

        if (ans == MessageBoxResult.No)
            return true;

        if (flashPending && !TryApplyFlashEdits(showSuccess: false))
            return false;
        if (eePending && !TryApplyEepromEdits(showSuccess: false))
            return false;

        return true;
    }

    private bool HasPendingFlashEdits()
    {
        if (_dump is null || _flashConstRows.Count == 0)
            return false;

        FlashConstGrid.CommitEdit(DataGridEditingUnit.Cell, true);
        FlashConstGrid.CommitEdit(DataGridEditingUnit.Row, true);

        var applied = FirmwarePatch.ReadAll(_dump).ToDictionary(r => r.Id, r => r.Value);
        foreach (var row in _flashConstRows)
        {
            if (!applied.TryGetValue(row.Id, out var v) || v != row.Value)
                return true;
        }

        return false;
    }

    private bool HasPendingEepromEdits()
    {
        if (_dump is null || !DataMemory.HasEepromPayload(_dump))
            return false;

        try
        {
            var snUi = (EditSerialBox.Text ?? "").Trim().ToUpperInvariant().PadRight(14, '0');
            if (snUi.Length > 14) snUi = snUi[..14];
            var snDump = DataMemory.ReadSerial(_dump).Trim().ToUpperInvariant().PadRight(14, '0');
            if (snDump.Length > 14) snDump = snDump[..14];
            if (snUi != snDump) return true;

            if (ParseU16(EditDesignCapBox.Text, "Паспортная ёмкость") != DataMemory.DesignCapacityMah(_dump)) return true;
            if (ParseU16(EditRealCapBox.Text, "Реальная ёмкость") != DataMemory.RealCapacityMah(_dump)) return true;
            if (ParseU16(EditNominalBox.Text, "Номинал") != DataMemory.NominalVoltageMv(_dump)) return true;
            if (ParseU16(EditCyclesBox.Text, "Циклы") != DataMemory.Cycles(_dump)) return true;
            if (ParseU16(EditChargedBox.Text, "Зарядки") != DataMemory.Charged(_dump)) return true;
            if (ParseU16(EditMaxVoltageBox.Text, "Макс. напряжение") != DataMemory.MaxVoltageCentivolts(_dump)) return true;
            if (ParseU16(EditMaxDischargeBox.Text, "Макс. разряд") != DataMemory.MaxDischargeCentiAmps(_dump)) return true;
            if (ParseU16(EditMaxChargeBox.Text, "Макс. заряд") != DataMemory.MaxChargeCentiAmps(_dump)) return true;

            var (y, m, d) = DataMemory.ManufactureDate(_dump);
            if (ParseInt(EditYearBox.Text, "Год") != y) return true;
            if (ParseInt(EditMonthBox.Text, "Месяц") != m) return true;
            if (ParseInt(EditDayBox.Text, "День") != d) return true;
        }
        catch
        {
            // Невалидное число в поле — считаем, что есть правки / нужно дать применить и показать ошибку.
            return true;
        }

        return false;
    }

    private void GotoPage_Click(object sender, RoutedEventArgs e)
    {
        if (!TryParseAddress(GotoBox.Text, out var addr))
        {
            MessageBox.Show("Адрес: hex, например 8000, 1000 или 0x80A0.", "Goto", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        if (!ChipDump.TryClampPage(addr, _dumpLayout, out _pageBase, out var err))
        {
            MessageBox.Show(err ?? "Неверный адрес.", "Goto", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        RefreshHexGrid();
    }

    private void ApplyRow_Click(object sender, RoutedEventArgs e)
    {
        if (_dump is null)
        {
            MessageBox.Show("Нет дампа.", "Edit", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        if (HexGrid.SelectedItem is not HexRow row)
        {
            MessageBox.Show("Выберите строку в таблице.", "Edit", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }

        // re-read possibly edited binding: WPF updates BytesHex on the item if two-way — our column is one-way by default.
        // Use the current cell value from the selected row after user edits (DataGrid commits on lose focus).
        HexGrid.CommitEdit(DataGridEditingUnit.Row, true);
        if (HexGrid.SelectedItem is not HexRow edited)
            return;

        try
        {
            var parts = edited.BytesHex.Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
            if (parts.Length != 16)
                throw new InvalidOperationException("Нужно ровно 16 байт (HEX через пробел).");

            for (var i = 0; i < 16; i++)
            {
                var b = Convert.ToByte(parts[i], 16);
                _dump.Write(edited.Address + (uint)i, b);
            }

            RefreshHexGrid();
            SetStatus($"Применено @ 0x{edited.Address:X4}");
        }
        catch (Exception ex)
        {
            MessageBox.Show(ex.Message, "Edit", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private void SetDump(IntelHexFile source, DumpLayout? preferLayout)
    {
        _dumpLayout = preferLayout ?? ChipDump.DetectLayout(source);
        _dump = ChipDump.Materialize(source, _dumpLayout);
        if (!ChipDump.TryClampPage(
                _dumpLayout == DumpLayout.EepromOnly ? DataMemory.Base : _pageBase,
                _dumpLayout,
                out _pageBase,
                out _))
        {
            _pageBase = _dumpLayout == DumpLayout.EepromOnly ? DataMemory.Base : ProgramMemory.Start;
        }

        RefreshHexGrid();
    }

    private void RefreshHexGrid()
    {
        if (_dump is null)
        {
            HexGrid.ItemsSource = null;
            RefreshDumpLayoutStatus();
            return;
        }

        HexGrid.ItemsSource = ChipDump.BuildPageRows(_dump, _pageBase, _dumpLayout).ToList();
        RefreshDumpLayoutStatus();
    }

    private void RefreshDumpLayoutStatus()
    {
        var hasFlash = _dump is not null && ProgramMemory.CountPresent(_dump) > 0;
        var hasEe = _dump is not null && DataMemory.HasEepromPayload(_dump);
        SaveFlashDumpButton.IsEnabled = hasFlash;
        SaveEepromDumpButton.IsEnabled = hasEe;
        SaveFullDumpButton.IsEnabled = hasFlash && hasEe;
        RefreshTabBufferStatus(hasFlash, hasEe);
        RefreshFieldEditors(hasFlash, hasEe);

        if (_dump is null)
        {
            DumpLayoutStatus.Text = "Формат буфера: — (нет данных)";
            DumpLayoutStatus.Foreground = new SolidColorBrush(Color.FromRgb(0x37, 0x41, 0x51));
            DumpLayoutBorder.Background = new SolidColorBrush(Color.FromRgb(0xF3, 0xF4, 0xF6));
            return;
        }

        DumpLayoutStatus.Text = "Формат буфера: " + ChipDump.StatusLabel(_dumpLayout);
        switch (_dumpLayout)
        {
            case DumpLayout.FlashAndEeprom:
                DumpLayoutStatus.Foreground = new SolidColorBrush(Color.FromRgb(0x06, 0x5F, 0x46));
                DumpLayoutBorder.Background = new SolidColorBrush(Color.FromRgb(0xD1, 0xFA, 0xE5));
                break;
            case DumpLayout.EepromOnly:
                DumpLayoutStatus.Foreground = new SolidColorBrush(Color.FromRgb(0x92, 0x40, 0x0E));
                DumpLayoutBorder.Background = new SolidColorBrush(Color.FromRgb(0xFE, 0xF3, 0xC7));
                break;
            default:
                DumpLayoutStatus.Foreground = new SolidColorBrush(Color.FromRgb(0x1E, 0x3A, 0x8A));
                DumpLayoutBorder.Background = new SolidColorBrush(Color.FromRgb(0xDB, 0xEA, 0xFE));
                break;
        }
    }

    private List<FirmConstRow> _flashConstRows = [];

    private void RefreshFieldEditors(bool hasFlash, bool hasEe)
    {
        FlashEditPanel.IsEnabled = hasFlash;
        EepromEditPanel.IsEnabled = hasEe;

        var profile = hasFlash && _dump is not null
            ? FirmwarePatch.DetectProfile(_dump)
            : "unknown";
        RefreshModelPresetLabels(profile);

        if (!hasFlash || _dump is null)
        {
            FlashPatchInfo.Text = "Нужен буфер с FLASH (пресет / «Считать FLASH» / FULL).";
            _flashConstRows = [];
            FlashConstGrid.ItemsSource = null;
        }
        else
        {
            _flashConstRows = FirmwarePatch.ReadAll(_dump).ToList();
            FlashConstGrid.ItemsSource = _flashConstRows;
            FirmwarePatch.TryReadCapacity(_dump, out _, out _, out var capSummary);
            FirmwarePatch.TryReadChargeCurrent(_dump, out _, out _, out var curSummary);
            FlashPatchInfo.Text = $"Профиль: {profile} · {_flashConstRows.Count} параметров · {capSummary} · {curSummary}";
        }

        if (!hasEe || _dump is null)
        {
            EepromEditInfo.Text = "Нужен буфер с EEPROM («Считать EEPROM» / FULL / HEX).";
            EditSerialBox.Text = "";
            EditTrailerText.Text = "хвост: —";
            EditDesignCapBox.Text = "";
            EditRealCapBox.Text = "";
            EditNominalBox.Text = "";
            EditCyclesBox.Text = "";
            EditChargedBox.Text = "";
            EditMaxVoltageBox.Text = "";
            EditMaxDischargeBox.Text = "";
            EditMaxChargeBox.Text = "";
            EditYearBox.Text = "";
            EditMonthBox.Text = "";
            EditDayBox.Text = "";
            return;
        }

        EepromEditInfo.Text = DataMemory.DescribeState(_dump);
        EditSerialBox.Text = DataMemory.ReadSerial(_dump);
        EditTrailerText.Text = "хвост: " + DataMemory.SerialTrailerHex(_dump);
        EditDesignCapBox.Text = DataMemory.DesignCapacityMah(_dump).ToString(CultureInfo.InvariantCulture);
        EditRealCapBox.Text = DataMemory.RealCapacityMah(_dump).ToString(CultureInfo.InvariantCulture);
        EditNominalBox.Text = DataMemory.NominalVoltageMv(_dump).ToString(CultureInfo.InvariantCulture);
        EditCyclesBox.Text = DataMemory.Cycles(_dump).ToString(CultureInfo.InvariantCulture);
        EditChargedBox.Text = DataMemory.Charged(_dump).ToString(CultureInfo.InvariantCulture);
        EditMaxVoltageBox.Text = DataMemory.MaxVoltageCentivolts(_dump).ToString(CultureInfo.InvariantCulture);
        EditMaxDischargeBox.Text = DataMemory.MaxDischargeCentiAmps(_dump).ToString(CultureInfo.InvariantCulture);
        EditMaxChargeBox.Text = DataMemory.MaxChargeCentiAmps(_dump).ToString(CultureInfo.InvariantCulture);
        var (y, m, d) = DataMemory.ManufactureDate(_dump);
        EditYearBox.Text = y.ToString(CultureInfo.InvariantCulture);
        EditMonthBox.Text = m.ToString(CultureInfo.InvariantCulture);
        EditDayBox.Text = d.ToString(CultureInfo.InvariantCulture);
    }

    /// <summary>Подписи пресетов SN/ёмкости под модель (1.2.6 M365/PRO vs Lite/1S/PRO2).</summary>
    private void RefreshModelPresetLabels(string profile)
    {
        if (FirmwarePatch.IsPro2Family(profile))
        {
            PresetSerialM365Button.Content = "Lite/1S (3J…)";
            PresetSerialProButton.Content = "PRO2 (3X…)";
            PresetCap7800Button.Content = "7800 (Lite/1S)";
            PresetCap12800Button.Content = "12800 (PRO2)";
        }
        else
        {
            PresetSerialM365Button.Content = "M365 (3J…)";
            PresetSerialProButton.Content = "PRO (3X…)";
            PresetCap7800Button.Content = "7800 (M365)";
            PresetCap12800Button.Content = "12800 (PRO)";
        }
    }

    private void ApplyFlashPatch_Click(object sender, RoutedEventArgs e) =>
        TryApplyFlashEdits(showSuccess: true);

    private bool TryApplyFlashEdits(bool showSuccess)
    {
        if (_dump is null || ProgramMemory.CountPresent(_dump) == 0)
        {
            MessageBox.Show("В буфере нет FLASH.", "FLASH", MessageBoxButton.OK, MessageBoxImage.Warning);
            return false;
        }

        if (_flashConstRows.Count == 0)
        {
            MessageBox.Show("Нет распознанных констант FLASH.", "FLASH", MessageBoxButton.OK, MessageBoxImage.Information);
            return false;
        }

        FlashConstGrid.CommitEdit(DataGridEditingUnit.Cell, true);
        FlashConstGrid.CommitEdit(DataGridEditingUnit.Row, true);

        try
        {
            if (!FirmwarePatch.TryApplyRows(_dump, _flashConstRows, out var msg))
            {
                MessageBox.Show(msg, "FLASH", MessageBoxButton.OK, MessageBoxImage.Warning);
                return false;
            }

            RefreshHexGrid();
            if (showSuccess)
            {
                DumpInfo.Text = ChipDump.Describe(_dumpLayout, _dump) + " · " + msg;
                SetStatus(msg);
            }

            return true;
        }
        catch (Exception ex)
        {
            MessageBox.Show(ex.Message, "FLASH", MessageBoxButton.OK, MessageBoxImage.Error);
            return false;
        }
    }

    private void ApplyEepromEdit_Click(object sender, RoutedEventArgs e) =>
        TryApplyEepromEdits(showSuccess: true);

    private bool TryApplyEepromEdits(bool showSuccess)
    {
        if (_dump is null || !DataMemory.HasEepromPayload(_dump))
        {
            MessageBox.Show("В буфере нет EEPROM.", "EEPROM", MessageBoxButton.OK, MessageBoxImage.Warning);
            return false;
        }

        try
        {
            DataMemory.WriteSerial(_dump, EditSerialBox.Text);
            DataMemory.WriteU16(_dump, DataMemory.OffDesignCapacity, ParseU16(EditDesignCapBox.Text, "Паспортная ёмкость"));
            DataMemory.WriteU16(_dump, DataMemory.OffRealCapacity, ParseU16(EditRealCapBox.Text, "Реальная ёмкость"));
            DataMemory.WriteU16(_dump, DataMemory.OffNominalVoltage, ParseU16(EditNominalBox.Text, "Номинал"));
            DataMemory.WriteU16(_dump, DataMemory.OffCycles, ParseU16(EditCyclesBox.Text, "Циклы"));
            DataMemory.WriteU16(_dump, DataMemory.OffCharged, ParseU16(EditChargedBox.Text, "Зарядки"));
            DataMemory.WriteU16(_dump, DataMemory.OffMaxVoltage, ParseU16(EditMaxVoltageBox.Text, "Макс. напряжение"));
            DataMemory.WriteU16(_dump, DataMemory.OffMaxDischarge, ParseU16(EditMaxDischargeBox.Text, "Макс. разряд"));
            DataMemory.WriteU16(_dump, DataMemory.OffMaxCharge, ParseU16(EditMaxChargeBox.Text, "Макс. заряд"));
            DataMemory.WriteManufactureDate(
                _dump,
                ParseInt(EditYearBox.Text, "Год"),
                ParseInt(EditMonthBox.Text, "Месяц"),
                ParseInt(EditDayBox.Text, "День"));

            ShowEepromState(_dump);
            RefreshHexGrid();
            if (showSuccess)
            {
                DumpInfo.Text = ChipDump.Describe(_dumpLayout, _dump) + " · EEPROM поля обновлены";
                SetStatus("EEPROM поля применены к буферу.");
            }

            return true;
        }
        catch (Exception ex)
        {
            MessageBox.Show(ex.Message, "EEPROM", MessageBoxButton.OK, MessageBoxImage.Error);
            return false;
        }
    }

    private void PresetSerialM365_Click(object sender, RoutedEventArgs e)
    {
        EnsureEditSerialLoaded();
        var sn = (EditSerialBox.Text ?? string.Empty).PadRight(14, '0');
        if (sn.Length >= 2)
            sn = sn[0] + "J" + sn[2..];
        EditSerialBox.Text = sn[..14];
    }

    private void PresetSerialPro_Click(object sender, RoutedEventArgs e)
    {
        EnsureEditSerialLoaded();
        var sn = (EditSerialBox.Text ?? string.Empty).PadRight(14, '0');
        if (sn.Length >= 2)
            sn = sn[0] + "X" + sn[2..];
        EditSerialBox.Text = sn[..14];
    }

    private void EnsureEditSerialLoaded()
    {
        if (!string.IsNullOrWhiteSpace(EditSerialBox.Text))
            return;

        var profile = _dump is not null && ProgramMemory.CountPresent(_dump) > 0
            ? FirmwarePatch.DetectProfile(_dump)
            : "unknown";
        // Lite/1S и M365 — литера J; PRO/PRO2 — X. Заглушка с J.
        EditSerialBox.Text = FirmwarePatch.IsPro2Family(profile) ? "3JAGJ181S00001" : "3JAGJ17AED2317";
    }

    private void PresetCap7800_Click(object sender, RoutedEventArgs e)
    {
        EditDesignCapBox.Text = "7800";
        EditRealCapBox.Text = "7800";
    }

    private void PresetCap12800_Click(object sender, RoutedEventArgs e)
    {
        EditDesignCapBox.Text = "12800";
        EditRealCapBox.Text = "12800";
    }

    private void SyncCapacity_Click(object sender, RoutedEventArgs e) =>
        EditRealCapBox.Text = EditDesignCapBox.Text;

    private void PresetNominal3650_Click(object sender, RoutedEventArgs e) =>
        EditNominalBox.Text = "3650";

    private void ResetCycles_Click(object sender, RoutedEventArgs e)
    {
        EditCyclesBox.Text = "0";
        EditChargedBox.Text = "0";
    }

    private void TodayDate_Click(object sender, RoutedEventArgs e)
    {
        var today = DateTime.Today;
        EditYearBox.Text = today.Year.ToString(CultureInfo.InvariantCulture);
        EditMonthBox.Text = today.Month.ToString(CultureInfo.InvariantCulture);
        EditDayBox.Text = today.Day.ToString(CultureInfo.InvariantCulture);
    }

    private static ushort ParseU16(string text, string field)
    {
        if (!ushort.TryParse((text ?? "").Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var v))
            throw new ArgumentException($"Поле «{field}»: нужно число 0…65535.");
        return v;
    }

    private static int ParseInt(string text, string field)
    {
        if (!int.TryParse((text ?? "").Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var v))
            throw new ArgumentException($"Поле «{field}»: нужно целое число.");
        return v;
    }

    private void RefreshTabBufferStatus(bool hasFlash, bool hasEe)
    {
        if (hasFlash)
        {
            FlashBufferStatusText.Text = hasEe
                ? "FLASH загружен в редакторе (буфер FULL: FLASH + EEPROM). Можно «Прошить FLASH»."
                : "FLASH загружен в редакторе. Можно «Прошить FLASH».";
            FlashBufferStatusText.Foreground = new SolidColorBrush(Color.FromRgb(0x06, 0x5F, 0x46));
            FlashBufferStatusBorder.Background = new SolidColorBrush(Color.FromRgb(0xD1, 0xFA, 0xE5));
        }
        else
        {
            FlashBufferStatusText.Text =
                "FLASH не загружен — откройте HEX в «3. Редактор» или выберите пресет ниже / «Считать FLASH».";
            FlashBufferStatusText.Foreground = new SolidColorBrush(Color.FromRgb(0x92, 0x40, 0x0E));
            FlashBufferStatusBorder.Background = new SolidColorBrush(Color.FromRgb(0xFE, 0xF3, 0xC7));
        }

        if (hasEe)
        {
            EepromBufferStatusText.Text = hasFlash
                ? "EEPROM загружен в редакторе (буфер FULL). Можно «Записать EEPROM»."
                : "EEPROM загружен в редакторе. Можно «Записать EEPROM».";
            EepromBufferStatusText.Foreground = new SolidColorBrush(Color.FromRgb(0x06, 0x5F, 0x46));
            EepromBufferStatusBorder.Background = new SolidColorBrush(Color.FromRgb(0xD1, 0xFA, 0xE5));
        }
        else
        {
            EepromBufferStatusText.Text =
                "EEPROM не загружен — откройте HEX в «3. Редактор» или «Считать EEPROM».";
            EepromBufferStatusText.Foreground = new SolidColorBrush(Color.FromRgb(0x92, 0x40, 0x0E));
            EepromBufferStatusBorder.Background = new SolidColorBrush(Color.FromRgb(0xFE, 0xF3, 0xC7));
        }
    }

    private async void ReadEeprom_Click(object sender, RoutedEventArgs e)
    {
        if (!await BeginBusyAsync()) return;
        string? tmp = null;
        try
        {
            ApplyClientSettings();
            tmp = Path.Combine(Path.GetTempPath(), $"m365_ee_read_{Guid.NewGuid():N}.hex");
            SetStatus("Чтение EEPROM…");
            var r = await _flash.ReadEepromAsync(tmp);
            AppendLog("=== Read EEPROM ===\n" + r.Output);
            if (!r.Ok)
            {
                MessageBox.Show("Не удалось считать EEPROM.\nСм. лог.", "EEPROM", MessageBoxButton.OK, MessageBoxImage.Error);
                return;
            }

            SetStatus("Verify EEPROM…");
            var verify = await _flash.VerifyEepromAsync(tmp);
            AppendLog("=== Verify EEPROM (после чтения) ===\n" + verify.Output);
            if (!verify.Ok)
            {
                MessageBox.Show(
                    "EEPROM считан, но verify не совпал с чипом.\nСм. лог.",
                    "Verify",
                    MessageBoxButton.OK,
                    MessageBoxImage.Warning);
            }

            IntelHexFile hex;
            try { hex = DataMemory.ToFullImage(IntelHexFile.Load(tmp)); }
            catch (Exception ex)
            {
                MessageBox.Show("Не разобрать HEX:\n" + ex.Message, "EEPROM", MessageBoxButton.OK, MessageBoxImage.Error);
                return;
            }

            ShowEepromState(hex);
            var verifyNote = verify.Ok ? " · Verify OK" : " · Verify FAIL";

            var flashReady = _dump is not null && ProgramMemory.CountPresent(_dump) > 0;
            if (flashReady)
            {
                _dump = ChipDump.MergeFlashAndEeprom(_dump!, hex);
                _dumpLayout = DumpLayout.FlashAndEeprom;
                RefreshHexGrid();
                DumpInfo.Text = $"Fulldump в редакторе: {ChipDump.Describe(_dumpLayout, _dump)}{verifyNote}";
                MainTabs.SelectedIndex = 3;
                SetStatus(verify.Ok
                    ? "FLASH + EEPROM в редакторе, Verify OK."
                    : "FLASH + EEPROM в редакторе, Verify с ошибкой.");
                return;
            }

            _dump = hex;
            _dumpLayout = DumpLayout.EepromOnly;
            _pageBase = DataMemory.Base;
            GotoBox.Text = "1000";
            RefreshHexGrid();
            DumpInfo.Text = $"EEPROM в редакторе: {ChipDump.Describe(_dumpLayout, _dump)}{verifyNote}";
            MainTabs.SelectedIndex = 3;
            SetStatus(verify.Ok
                ? "EEPROM в редакторе, Verify OK."
                : "EEPROM в редакторе, Verify с ошибкой.");
        }
        finally
        {
            if (tmp != null) TryDelete(tmp);
            EndBusy();
        }
    }

    private async void WriteEeprom_Click(object sender, RoutedEventArgs e)
    {
        if (_dump is null || !DataMemory.HasEepromPayload(_dump))
        {
            MessageBox.Show(
                "В редакторе нет EEPROM.\n«Считать EEPROM», открыть HEX в «3. Редактор», либо «Инициализировать EEPROM».",
                "EEPROM",
                MessageBoxButton.OK,
                MessageBoxImage.Warning);
            return;
        }

        if (!await BeginBusyAsync()) return;
        try
        {
            ApplyClientSettings();
            SetStatus("Запись EEPROM из редактора…");
            var r = await _flash.WriteEepromImageAsync(_dump);
            AppendLog("=== Write EEPROM (редактор) ===\n" + r.Output);
            if (!r.Ok)
            {
                SetStatus("Ошибка записи EEPROM.");
                MessageBox.Show("Ошибка записи.\nСм. лог.", "EEPROM",
                    MessageBoxButton.OK, MessageBoxImage.Error);
                return;
            }

            SetStatus("Verify EEPROM…");
            var verify = await _flash.VerifyEepromImageAsync(_dump);
            AppendLog("=== Verify EEPROM (после записи) ===\n" + verify.Output);
            ShowEepromState(DataMemory.ToFullImage(_dump));
            SetStatus(verify.Ok ? "EEPROM записан, Verify OK." : "EEPROM записан, Verify FAIL.");
            MessageBox.Show(
                verify.Ok
                    ? "EEPROM записан, Verify OK."
                    : "EEPROM записан, но verify не прошёл.\nСм. лог.",
                "EEPROM",
                MessageBoxButton.OK,
                verify.Ok ? MessageBoxImage.Information : MessageBoxImage.Warning);
        }
        finally { EndBusy(); }
    }

    private async void VerifyEeprom_Click(object sender, RoutedEventArgs e)
    {
        if (_dump is null || !DataMemory.HasEepromPayload(_dump))
        {
            MessageBox.Show(
                "В редакторе нет EEPROM для сверки.",
                "Verify",
                MessageBoxButton.OK,
                MessageBoxImage.Warning);
            return;
        }

        if (!await BeginBusyAsync()) return;
        try
        {
            ApplyClientSettings();
            SetStatus("Verify EEPROM…");
            var r = await _flash.VerifyEepromImageAsync(_dump);
            AppendLog("=== Verify EEPROM ===\n" + r.Output);
            SetStatus(r.Ok ? "Verify EEPROM OK." : "Verify EEPROM FAIL.");
            MessageBox.Show(
                r.Ok ? "EEPROM на чипе совпадает с буфером редактора." : "Несовпадение или ошибка.\nСм. лог.",
                "Verify",
                MessageBoxButton.OK,
                r.Ok ? MessageBoxImage.Information : MessageBoxImage.Warning);
        }
        finally { EndBusy(); }
    }

    private async void CheckEeprom_Click(object sender, RoutedEventArgs e)
    {
        if (!await BeginBusyAsync()) return;
        try
        {
            ApplyClientSettings();
            var need = await TryCheckEepromNeedAsync();
            if (need is null)
            {
                MessageBox.Show("Не удалось проверить EEPROM.\nСм. лог.", "Проверка",
                    MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }
        finally { EndBusy(); }
    }

    /// <summary>true = нужна init, false = не нужна, null = ошибка чтения.</summary>
    private async Task<bool?> TryCheckEepromNeedAsync()
    {
        var tmp = Path.Combine(Path.GetTempPath(), $"m365_ee_check_{Guid.NewGuid():N}.hex");
        try
        {
            SetStatus("Проверка EEPROM…");
            var r = await _flash.ReadEepromAsync(tmp);
            AppendLog("=== Check EEPROM ===\n" + r.Output);
            if (!r.Ok)
            {
                SetInitStatus("Не удалось считать EEPROM. Проверьте ST-Link и питание.", needInit: null);
                SetStatus("Проверка EEPROM: ошибка чтения.");
                return null;
            }

            IntelHexFile hex;
            try { hex = IntelHexFile.Load(tmp); }
            catch (Exception ex)
            {
                SetInitStatus("Не разобрать HEX: " + ex.Message, needInit: null);
                SetStatus("Проверка EEPROM: ошибка HEX.");
                return null;
            }

            ShowEepromState(hex);
            var need = !DataMemory.LooksInitialized(hex);
            SetStatus(need ? "Проверка: нужна инициализация." : "Проверка: инициализация не нужна.");
            return need;
        }
        finally
        {
            TryDelete(tmp);
        }
    }

    private async void InitEeprom_Click(object sender, RoutedEventArgs e)
    {
        if (!await BeginBusyAsync()) return;
        try
        {
            await InitEepromCoreAsync(showStartPrompt: true);
        }
        finally { EndBusy(); }
    }

    private async Task InitEepromCoreAsync(bool showStartPrompt)
    {
        if (showStartPrompt)
        {
            var start = MessageBox.Show(
                "Инициализация EEPROM после прошивки FLASH:\n" +
                "1) Считать текущую EEPROM\n" +
                "2) Записать AA AA @ 0x1000\n" +
                "3) Подождать 20 секунд (MCU собирает UID)\n" +
                "4) Считать и проверить UID — только тогда закрыть magic (5A 5A)\n\n" +
                "Нужен подключённый ST-Link и питание BMS (3.3V). Продолжить?",
                "Инициализировать EEPROM",
                MessageBoxButton.YesNo,
                MessageBoxImage.Question);
            if (start != MessageBoxResult.Yes) return;
        }

        string? beforePath = null;
        string? afterPath = null;
        string? writePath = null;
        try
        {
            ApplyClientSettings();

            beforePath = Path.Combine(Path.GetTempPath(), $"m365_ee_before_{Guid.NewGuid():N}.hex");
            SetStatus("Чтение EEPROM (проверка)…");
            var readBefore = await _flash.ReadEepromAsync(beforePath);
            AppendLog("=== Init EEPROM: read before ===\n" + readBefore.Output);
            if (!readBefore.Ok)
            {
                MessageBox.Show("Не удалось считать EEPROM.\nПроверьте ST-Link и питание.\nСм. лог.",
                    "Инициализация", MessageBoxButton.OK, MessageBoxImage.Error);
                SetStatus("Инициализация: ошибка чтения.");
                return;
            }

            IntelHexFile beforeHex;
            try { beforeHex = IntelHexFile.Load(beforePath); }
            catch (Exception ex)
            {
                MessageBox.Show("Не разобрать HEX после чтения:\n" + ex.Message, "Инициализация",
                    MessageBoxButton.OK, MessageBoxImage.Error);
                return;
            }

            ShowEepromState(beforeHex);

            if (DataMemory.LooksInitialized(beforeHex))
            {
                var sn = DataMemory.ReadSerial(beforeHex);
                var uidAscii = DataMemory.DecodeUidAscii(beforeHex);
                var again = MessageBox.Show(
                    "EEPROM уже похоже инициализирована (UID на месте).\n\n" +
                    $"SN: {(string.IsNullOrWhiteSpace(sn) ? "—" : sn)}\n" +
                    $"UID: {(string.IsNullOrWhiteSpace(uidAscii) ? DataMemory.UidHex(beforeHex) : uidAscii)}\n\n" +
                    "Повторная инициализация может пересобрать UID и сбить связку с серийником " +
                    "(ошибка 22/23). Обычно это не нужно.\n\n" +
                    "Всё равно проинициализировать заново?",
                    "Уже инициализирована",
                    MessageBoxButton.YesNo,
                    MessageBoxImage.Warning);
                if (again != MessageBoxResult.Yes)
                {
                    PushEepromIntoEditor(beforeHex);
                    SetStatus("Инициализация отменена — EEPROM уже с UID.");
                    return;
                }
            }

            writePath = DataMemory.WriteMinimalEepromHexToTemp(DataMemory.ArmUidMagic);
            SetStatus("Запись AA AA…");
            var write = await _flash.WriteEepromAsync(writePath);
            AppendLog("=== Init EEPROM: write AA AA ===\n" + write.Output);
            if (!write.Ok)
            {
                MessageBox.Show("Не удалось записать AA AA.\nСм. лог.", "Инициализация",
                    MessageBoxButton.OK, MessageBoxImage.Error);
                SetStatus("Инициализация: ошибка записи AA AA.");
                return;
            }

            const int waitSec = 20;
            for (var left = waitSec; left >= 1; left--)
            {
                SetStatus($"Ожидание инициализации UID… {left} с");
                await Task.Delay(1000);
            }

            afterPath = Path.Combine(Path.GetTempPath(), $"m365_ee_after_{Guid.NewGuid():N}.hex");
            SetStatus("Проверка: чтение EEPROM…");
            var readAfter = await _flash.ReadEepromAsync(afterPath);
            AppendLog("=== Init EEPROM: read after wait ===\n" + readAfter.Output);
            if (!readAfter.Ok)
            {
                MessageBox.Show(
                    "AA AA записан, ждали 20 с, но чтение не удалось.\n" +
                    "Проверьте питание и нажмите «Считать EEPROM» / повторите инициализацию.",
                    "Инициализация", MessageBoxButton.OK, MessageBoxImage.Warning);
                SetStatus("AA AA записан — проверка не удалась.");
                return;
            }

            IntelHexFile afterHex;
            try { afterHex = IntelHexFile.Load(afterPath); }
            catch (Exception ex)
            {
                MessageBox.Show("Не разобрать HEX после ожидания:\n" + ex.Message,
                    "Инициализация", MessageBoxButton.OK, MessageBoxImage.Error);
                return;
            }

            var keepPath = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments),
                "M365BmsFlash",
                DataMemory.SuggestInitFileName(afterHex));
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(keepPath)!);
                File.Copy(afterPath, keepPath, overwrite: true);
            }
            catch
            {
                keepPath = afterPath;
                afterPath = null; // не удалять в finally — это единственная копия
            }

            ShowEepromState(afterHex);

            if (!DataMemory.LooksInitialized(afterHex))
            {
                PushEepromIntoEditor(afterHex);
                SetStatus("UID не появился за 20 с — magic не закрываем.");
                MessageBox.Show(
                    "Прошло 20 с после AA AA, но UID @0x10E0 ещё пуст — 5A 5A не пишем.\n\n" +
                    "Проверьте питание MCU (3.3V+GND), подождите ещё и снова «Инициализировать EEPROM».\n\n" +
                    DataMemory.DescribeState(afterHex),
                    "Инициализация",
                    MessageBoxButton.OK,
                    MessageBoxImage.Warning);
                return;
            }

            if (DataMemory.ReadMagic(afterHex) == DataMemory.MagicUid)
            {
                SetStatus("UID OK — закрытие EEPROM (5A 5A)…");
                var closePath = DataMemory.WriteMinimalEepromHexToTemp(DataMemory.CloseUidMagic);
                try
                {
                    var close = await _flash.WriteEepromAsync(closePath);
                    AppendLog("=== Init EEPROM: close 5A 5A ===\n" + close.Output);
                    if (!close.Ok)
                    {
                        MessageBox.Show(
                            "UID есть, но не удалось записать 5A 5A (закрыть magic).\nСм. лог.",
                            "Инициализация", MessageBoxButton.OK, MessageBoxImage.Warning);
                    }
                    else
                    {
                        await Task.Delay(300);
                        var closedRead = Path.Combine(Path.GetTempPath(), $"m365_ee_closed_{Guid.NewGuid():N}.hex");
                        var rClose = await _flash.ReadEepromAsync(closedRead);
                        AppendLog("=== Init EEPROM: read after close ===\n" + rClose.Output);
                        if (rClose.Ok)
                        {
                            try
                            {
                                afterHex = IntelHexFile.Load(closedRead);
                                try { afterHex.Save(keepPath); } catch { /* ignore */ }
                            }
                            catch
                            {
                                DataMemory.CloseUidMagic(afterHex);
                            }
                        }
                        else
                        {
                            DataMemory.CloseUidMagic(afterHex);
                        }
                        TryDelete(closedRead);
                    }
                }
                finally
                {
                    TryDelete(closePath);
                }
            }

            ShowEepromState(afterHex);
            PushEepromIntoEditor(afterHex);
            SetStatus("EEPROM инициализирована и закрыта (5A 5A).");
            MessageBox.Show(
                "Готово: UID подтверждён после 20 с, magic закрыт (5A 5A).\n\n" +
                $"ROP: {_ropSummary}\n" +
                DataMemory.DescribeState(afterHex) + "\n\n" +
                "Дальше SN (не 3GA…) и параметры — в M365BmsTool, затем открыть HEX в редакторе и «Записать EEPROM».",
                "Инициализация",
                MessageBoxButton.OK,
                MessageBoxImage.Information);
        }
        finally
        {
            if (writePath != null) TryDelete(writePath);
            if (beforePath != null) TryDelete(beforePath);
            if (afterPath != null) TryDelete(afterPath);
        }
    }

    /// <summary>Кладёт EEPROM в редактор (склеивает с FLASH, если он уже есть).</summary>
    private void PushEepromIntoEditor(IntelHexFile eeprom)
    {
        var ee = DataMemory.ToFullImage(eeprom);
        if (_dump is not null && ProgramMemory.CountPresent(_dump) > 0)
        {
            _dump = ChipDump.MergeFlashAndEeprom(_dump, ee);
            _dumpLayout = DumpLayout.FlashAndEeprom;
        }
        else
        {
            _dump = ee;
            _dumpLayout = DumpLayout.EepromOnly;
            _pageBase = DataMemory.Base;
            GotoBox.Text = "1000";
        }

        RefreshHexGrid();
        DumpInfo.Text = ChipDump.Describe(_dumpLayout, _dump);
        MainTabs.SelectedIndex = 3;
    }

    private void ShowEepromState(IntelHexFile hex)
    {
        _fileToken = DataMemory.SnUidFileToken(hex);
        var sn = DataMemory.SerialFileToken(hex);
        var uid = DataMemory.UidFileToken(hex);
        _snSummary = sn;
        _uidSummary = uid;
        EepromMagicText.Text = DataMemory.DescribeState(hex);
        var need = !DataMemory.LooksInitialized(hex);
        SetInitStatus(DataMemory.DescribeInitNeed(hex) + "\n" + DataMemory.DescribeState(hex), needInit: need);
    }

    private void SetInitStatus(string text, bool? needInit)
    {
        EepromInitStatusText.Text = text;
        if (needInit == true)
        {
            EepromInitStatusBorder.Background = new SolidColorBrush(Color.FromRgb(0xFE, 0xF3, 0xC7));
            EepromInitStatusText.Foreground = new SolidColorBrush(Color.FromRgb(0x92, 0x40, 0x0E));
            _eepromSummary = "нужна инициализация";
        }
        else if (needInit == false)
        {
            EepromInitStatusBorder.Background = new SolidColorBrush(Color.FromRgb(0xD1, 0xFA, 0xE5));
            EepromInitStatusText.Foreground = new SolidColorBrush(Color.FromRgb(0x06, 0x5F, 0x46));
            _eepromSummary = "OK (UID есть)";
        }
        else
        {
            EepromInitStatusBorder.Background = new SolidColorBrush(Color.FromRgb(0xF3, 0xF4, 0xF6));
            EepromInitStatusText.Foreground = new SolidColorBrush(Color.FromRgb(0x37, 0x41, 0x51));
            _eepromSummary = "не проверено / ошибка";
        }

        // Короткая первая строка в сводке
        var firstLine = text.Split('\n')[0].Trim();
        if (!string.IsNullOrWhiteSpace(firstLine) && firstLine.Length < 120)
            _eepromSummary = firstLine;
        RefreshGlobalSummary();
    }

    private void OpenDrivers_Click(object sender, RoutedEventArgs e) =>
        OpenFolder("Drivers", "Папка Drivers не найдена.");

    private void OpenDocs_Click(object sender, RoutedEventArgs e) =>
        OpenFolder("Docs", "Папка Docs не найдена.");

    private static void OpenFolder(string name, string missingMessage)
    {
        var dir = Path.Combine(AppContext.BaseDirectory, name);
        if (!Directory.Exists(dir))
            dir = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", name));
        if (!Directory.Exists(dir))
        {
            MessageBox.Show(missingMessage, name, MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }

        System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo
        {
            FileName = "explorer.exe",
            Arguments = dir,
            UseShellExecute = true,
        });
    }

    private async Task<bool> BeginBusyAsync()
    {
        if (_busy)
        {
            MessageBox.Show("Дождитесь завершения текущей операции.", "Busy", MessageBoxButton.OK, MessageBoxImage.Information);
            return false;
        }

        _busy = true;
        FlashButton.IsEnabled = false;
        await Task.Yield();
        return true;
    }

    private void EndBusy()
    {
        _busy = false;
        FlashButton.IsEnabled = true;
    }

    private void SetStatus(string text) => StatusText.Text = text;

    private void AppendLog(string text)
    {
        if (string.IsNullOrWhiteSpace(text)) return;
        LogBox.AppendText(text.TrimEnd() + "\n\n");
        LogBox.ScrollToEnd();
    }

    private static bool TryParseAddress(string text, out uint addr)
    {
        addr = 0;
        text = text.Trim();
        if (text.StartsWith("0x", StringComparison.OrdinalIgnoreCase))
            text = text[2..];
        return uint.TryParse(text, System.Globalization.NumberStyles.HexNumber, null, out addr);
    }

    private static void TryDelete(string path)
    {
        try { if (File.Exists(path)) File.Delete(path); } catch { /* ignore */ }
    }
}
