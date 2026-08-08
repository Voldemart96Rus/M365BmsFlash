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
    private uint _pageBase = ProgramMemory.Start;
    private bool _busy;

    public MainWindow()
    {
        InitializeComponent();
        Preset126_Click(this, new RoutedEventArgs());
        AppendLog($"Tools: {_flash.ToolsDirectory}\nTool exists: {_flash.ToolExists}");
    }

    private void ApplyClientSettings()
    {
        if (ProgrammerBox.SelectedItem is ComboBoxItem item)
            _flash.Programmer = item.Content?.ToString() ?? Stm8FlashClient.DefaultProgrammer;
        var part = PartBox.Text.Trim();
        if (!string.IsNullOrWhiteSpace(part))
            _flash.Part = part;
    }

    private async void Status_Click(object sender, RoutedEventArgs e)
    {
        if (!await BeginBusyAsync()) return;
        try
        {
            ApplyClientSettings();
            SetStatus("Проверка связи / ROP…");
            var (status, rop, detail) = await _flash.ProbeStatusAsync();
            ApplyStatusBadge(status, rop);
            AppendLog("=== Статус ===\n" + detail);
            SetStatus(status switch
            {
                ChipStatus.Open => "Чип открыт (можно читать/писать).",
                ChipStatus.Protected => "Чип закрыт ROP — нужен Unlock перед прошивкой.",
                ChipStatus.NoLink => "Нет связи. Проверьте ST-Link и проводку.",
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
    }

    private void BrowseFirmware_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new OpenFileDialog
        {
            Filter = "Intel HEX (*.hex;*.ihx)|*.hex;*.ihx|Все файлы|*.*",
            Title = "Выберите прошивку PROGRAM MEMORY",
        };
        if (dlg.ShowDialog() == true)
            FirmwarePathBox.Text = dlg.FileName;
    }

    private void Preset126_Click(object sender, RoutedEventArgs e) =>
        FirmwarePathBox.Text = Path.Combine(Stm8FlashClient.FindFirmwareDir(), "bms1.2.6_fulldump.hex");

    private void Preset128_Click(object sender, RoutedEventArgs e) =>
        FirmwarePathBox.Text = Path.Combine(Stm8FlashClient.FindFirmwareDir(), "bms1.2.8_fulldump.hex");

    private async void Flash_Click(object sender, RoutedEventArgs e)
    {
        var path = FirmwarePathBox.Text.Trim();
        if (!File.Exists(path))
        {
            MessageBox.Show("Файл прошивки не найден.", "Flash", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        if (!await BeginBusyAsync()) return;
        try
        {
            ApplyClientSettings();
            SetStatus("Проверка ROP перед прошивкой…");
            var (status, _, detail) = await _flash.ProbeStatusAsync();
            AppendLog("=== Pre-flash status ===\n" + detail);

            if (status == ChipStatus.NoLink)
            {
                MessageBox.Show("Нет связи со ST-Link / BMS.", "Flash", MessageBoxButton.OK, MessageBoxImage.Error);
                return;
            }

            if (status == ChipStatus.Protected)
            {
                var confirm = MessageBox.Show(
                    "Чип закрыт (ROP ON).\nСнять защиту? Это ПОЛНОСТЬЮ сотрёт flash и EEPROM, затем будет записана выбранная прошивка.",
                    "Unlock + Flash",
                    MessageBoxButton.YesNo,
                    MessageBoxImage.Warning);
                if (confirm != MessageBoxResult.Yes) return;

                SetStatus("Unlock (−u)…");
                var unlock = await _flash.UnlockAsync();
                AppendLog("=== Unlock ===\n" + unlock.Output);
                if (!unlock.Ok)
                {
                    // fallback: write ROP OFF opt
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

            SetStatus("Прошивка flash…");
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

            if (RopAfterCheck.IsChecked == true)
            {
                var lockConfirm = MessageBox.Show(
                    "Включить ROP снова? После этого чтение flash будет невозможно без Unlock (со стиранием).",
                    "ROP ON",
                    MessageBoxButton.YesNo,
                    MessageBoxImage.Question);
                if (lockConfirm == MessageBoxResult.Yes)
                {
                    var optOn = OptionBytes.WriteRopHexToTemp(enableProtection: true);
                    try
                    {
                        SetStatus("Запись ROP ON…");
                        var w = await _flash.WriteOptAsync(optOn);
                        AppendLog("=== Write OPT ROP ON ===\n" + w.Output);
                    }
                    finally { TryDelete(optOn); }
                }
            }

            // load into editor buffer
            try
            {
                _dump = IntelHexFile.Load(path);
                RefreshHexGrid();
                DumpInfo.Text = $"Буфер из файла прошивки: {path} ({_dump.Count} байт)";
            }
            catch (Exception ex)
            {
                AppendLog("Не удалось загрузить HEX в редактор: " + ex.Message);
            }

            SetStatus(verify.Ok ? "Прошивка OK (verify passed)." : "Прошивка записана, verify с предупреждениями.");
            MessageBox.Show(
                verify.Ok
                    ? "Прошивка записана и проверена.\nПри необходимости считайте flash или настройте DATA MEMORY."
                    : "Прошивка записана. Verify завершился с предупреждениями — смотрите лог.",
                "Flash",
                MessageBoxButton.OK,
                verify.Ok ? MessageBoxImage.Information : MessageBoxImage.Warning);
        }
        finally { EndBusy(); }
    }

    private async void ReadFlash_Click(object sender, RoutedEventArgs e)
    {
        if (!await BeginBusyAsync()) return;
        try
        {
            ApplyClientSettings();
            var tmp = Path.Combine(Path.GetTempPath(), $"m365_flash_read_{Guid.NewGuid():N}.hex");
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

            _dump = IntelHexFile.Load(tmp);
            ProgramMemory.EnsureFullImage(_dump);
            RefreshHexGrid();
            DumpInfo.Text = $"Считано с чипа: {_dump.Count} байт ({ProgramMemory.Start:X4}…{ProgramMemory.End:X4})";
            MainTabs.SelectedIndex = 2;
            SetStatus("Flash считан в приложение.");
        }
        finally { EndBusy(); }
    }

    private async void Verify_Click(object sender, RoutedEventArgs e)
    {
        var path = FirmwarePathBox.Text.Trim();
        if (!File.Exists(path))
        {
            MessageBox.Show("Укажите HEX для сверки.", "Verify", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        if (!await BeginBusyAsync()) return;
        try
        {
            ApplyClientSettings();
            SetStatus("Verify…");
            var r = await _flash.VerifyFlashAsync(path);
            AppendLog("=== Verify ===\n" + r.Output);
            SetStatus(r.Ok ? "Verify OK." : "Verify FAIL.");
            MessageBox.Show(r.Ok ? "Содержимое flash совпадает с файлом." : "Несовпадение или ошибка.\nСм. лог.",
                "Verify", MessageBoxButton.OK, r.Ok ? MessageBoxImage.Information : MessageBoxImage.Warning);
        }
        finally { EndBusy(); }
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
            Title = "Открыть дамп PROGRAM MEMORY",
        };
        if (dlg.ShowDialog() != true) return;
        try
        {
            _dump = IntelHexFile.Load(dlg.FileName);
            RefreshHexGrid();
            DumpInfo.Text = $"Открыт: {dlg.FileName} ({_dump.Count} байт)";
            SetStatus("Дамп загружен.");
        }
        catch (Exception ex)
        {
            MessageBox.Show(ex.Message, "Open", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private void SaveDump_Click(object sender, RoutedEventArgs e)
    {
        if (_dump is null)
        {
            MessageBox.Show("Нет дампа в памяти.", "Save", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        var dlg = new SaveFileDialog
        {
            Filter = "Intel HEX (*.hex)|*.hex",
            FileName = "bms_program_memory.hex",
            Title = "Сохранить дамп flash",
        };
        if (dlg.ShowDialog() != true) return;
        try
        {
            ProgramMemory.EnsureFullImage(_dump);
            _dump.Save(dlg.FileName);
            SetStatus("Дамп сохранён: " + dlg.FileName);
        }
        catch (Exception ex)
        {
            MessageBox.Show(ex.Message, "Save", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private void GotoPage_Click(object sender, RoutedEventArgs e)
    {
        if (!TryParseAddress(GotoBox.Text, out var addr))
        {
            MessageBox.Show("Адрес: hex, например 8000 или 0x80A0.", "Goto", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        _pageBase = addr & ~(uint)(ProgramMemory.PageSize - 1);
        if (_pageBase < ProgramMemory.Start) _pageBase = ProgramMemory.Start;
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

    private void RefreshHexGrid()
    {
        if (_dump is null)
        {
            HexGrid.ItemsSource = null;
            return;
        }

        HexGrid.ItemsSource = ProgramMemory.BuildPageRows(_dump, _pageBase).ToList();
    }

    private void BrowseEeprom_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new OpenFileDialog
        {
            Filter = "Intel HEX (*.hex;*.ihx)|*.hex;*.ihx|Все файлы|*.*",
            Title = "EEPROM / DATA MEMORY HEX",
        };
        if (dlg.ShowDialog() == true)
        {
            EepromPathBox.Text = dlg.FileName;
            TryShowMagic(dlg.FileName);
        }
    }

    private async void ReadEeprom_Click(object sender, RoutedEventArgs e)
    {
        if (!await BeginBusyAsync()) return;
        try
        {
            ApplyClientSettings();
            var dlg = new SaveFileDialog
            {
                Filter = "Intel HEX (*.hex)|*.hex",
                FileName = "bms_data_memory.hex",
                Title = "Куда сохранить EEPROM",
            };
            if (dlg.ShowDialog() != true) return;

            SetStatus("Чтение EEPROM…");
            var r = await _flash.ReadEepromAsync(dlg.FileName);
            AppendLog("=== Read EEPROM ===\n" + r.Output);
            if (!r.Ok)
            {
                MessageBox.Show("Не удалось считать EEPROM.\nСм. лог.", "EEPROM", MessageBoxButton.OK, MessageBoxImage.Error);
                return;
            }

            EepromPathBox.Text = dlg.FileName;
            TryShowMagic(dlg.FileName);
            SetStatus("EEPROM считан.");
        }
        finally { EndBusy(); }
    }

    private async void WriteEeprom_Click(object sender, RoutedEventArgs e)
    {
        var path = EepromPathBox.Text.Trim();
        if (!File.Exists(path))
        {
            MessageBox.Show("Укажите HEX EEPROM.", "EEPROM", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        if (!await BeginBusyAsync()) return;
        try
        {
            ApplyClientSettings();
            SetStatus("Запись EEPROM…");
            var r = await _flash.WriteEepromAsync(path);
            AppendLog("=== Write EEPROM ===\n" + r.Output);
            SetStatus(r.Ok ? "EEPROM записан." : "Ошибка записи EEPROM.");
            MessageBox.Show(r.Ok ? "EEPROM записан." : "Ошибка.\nСм. лог.", "EEPROM",
                MessageBoxButton.OK, r.Ok ? MessageBoxImage.Information : MessageBoxImage.Error);
        }
        finally { EndBusy(); }
    }

    private void ArmMagicFile_Click(object sender, RoutedEventArgs e)
    {
        var path = EepromPathBox.Text.Trim();
        IntelHexFile hex;
        try
        {
            hex = File.Exists(path) ? IntelHexFile.Load(path) : new IntelHexFile();
        }
        catch (Exception ex)
        {
            MessageBox.Show(ex.Message, "Magic", MessageBoxButton.OK, MessageBoxImage.Error);
            return;
        }

        DataMemory.ArmUidMagic(hex);
        var dlg = new SaveFileDialog
        {
            Filter = "Intel HEX (*.hex)|*.hex",
            FileName = Path.GetFileName(path) is { Length: > 0 } n ? n : "bms_data_memory_aaaa.hex",
            Title = "Сохранить EEPROM с AA AA",
        };
        if (dlg.ShowDialog() != true) return;
        hex.Save(dlg.FileName);
        EepromPathBox.Text = dlg.FileName;
        TryShowMagic(dlg.FileName);
        SetStatus("В файл записан magic AA AA @ 0x1000.");
    }

    private async void WriteMagic_Click(object sender, RoutedEventArgs e)
    {
        var confirm = MessageBox.Show(
            "Записать на чип только AA AA @ 0x1000 (остальное EEPROM из файла не трогаем — stm8flash пишет весь образ из HEX)?\n\nБудет создан минимальный HEX с AA AA и отправлен в EEPROM.",
            "AA AA",
            MessageBoxButton.YesNo,
            MessageBoxImage.Question);
        if (confirm != MessageBoxResult.Yes) return;

        if (!await BeginBusyAsync()) return;
        string? tmp = null;
        try
        {
            ApplyClientSettings();
            tmp = DataMemory.WriteMinimalEepromHexToTemp(DataMemory.ArmUidMagic);
            SetStatus("Запись AA AA…");
            var r = await _flash.WriteEepromAsync(tmp);
            AppendLog("=== Write AA AA ===\n" + r.Output);
            SetStatus(r.Ok ? "AA AA записан." : "Ошибка записи AA AA.");
            MessageBox.Show(r.Ok ? "Готово." : "Ошибка.\nСм. лог.", "AA AA",
                MessageBoxButton.OK, r.Ok ? MessageBoxImage.Information : MessageBoxImage.Error);
        }
        finally
        {
            if (tmp != null) TryDelete(tmp);
            EndBusy();
        }
    }

    private void TryShowMagic(string path)
    {
        try
        {
            var hex = IntelHexFile.Load(path);
            var m = DataMemory.ReadMagic(hex);
            EepromMagicText.Text = $"Magic @ 0x1000: 0x{m:X4}" + (m == DataMemory.MagicUid ? " (AA AA)" : "");
        }
        catch
        {
            EepromMagicText.Text = "Magic: —";
        }
    }

    private void OpenDrivers_Click(object sender, RoutedEventArgs e)
    {
        var dir = Path.Combine(AppContext.BaseDirectory, "Drivers");
        if (!Directory.Exists(dir))
            dir = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "Drivers"));
        if (!Directory.Exists(dir))
        {
            MessageBox.Show("Папка Drivers не найдена.", "Drivers", MessageBoxButton.OK, MessageBoxImage.Information);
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
