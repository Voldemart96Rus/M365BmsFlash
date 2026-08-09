using System.Diagnostics;
using System.IO;
using System.Text;

namespace M365BmsFlash.Services;

public enum ChipStatus
{
    NoLink,
    Open,
    Protected,
    Unknown
}

public sealed record Stm8FlashResult(bool Ok, int ExitCode, string Output, bool LooksProtected)
{
    public static Stm8FlashResult Fail(string message) =>
        new(false, -1, message, message.Contains("protect", StringComparison.OrdinalIgnoreCase));
}

/// <summary>Thin wrapper around bundled Tools/stm8flash.exe + libusb.</summary>
public sealed class Stm8FlashClient
{
    public const string DefaultPart = "stm8l151?6";
    public const string DefaultProgrammer = "stlinkv2";

    /// <summary>Чипы для списка MCU (значение -p stm8flash).</summary>
    public static IReadOnlyList<(string Part, string Label)> KnownParts { get; } =
    [
        ("stm8l151?6", "STM8L151K6 — BMS Xiaomi / Ninebot STM8"),
        ("stm8l152?6", "STM8L152x6 (редко)"),
        ("stm8l151?4", "STM8L151x4 (редко)"),
        ("stm8l151?8", "STM8L151x8 (редко)"),
    ];

    private readonly string _exePath;
    private readonly string _workDir;

    public string Part { get; set; } = DefaultPart;
    public string Programmer { get; set; } = DefaultProgrammer;
    public int TimeoutMs { get; set; } = 120_000;

    public Stm8FlashClient(string? toolsDirectory = null)
    {
        _workDir = toolsDirectory ?? FindToolsDir();
        _exePath = Path.Combine(_workDir, "stm8flash.exe");
    }

    public bool ToolExists => File.Exists(_exePath);

    public string ToolsDirectory => _workDir;

    public static string FindToolsDir()
    {
        var baseDir = AppContext.BaseDirectory;
        var candidates = new[]
        {
            Path.Combine(baseDir, "Tools"),
            Path.GetFullPath(Path.Combine(baseDir, "..", "..", "..", "Tools")),
            Path.Combine(Directory.GetCurrentDirectory(), "Tools"),
        };
        foreach (var c in candidates)
        {
            if (File.Exists(Path.Combine(c, "stm8flash.exe")))
                return c;
        }

        return Path.Combine(baseDir, "Tools");
    }

    public static string FindFirmwareDir()
    {
        var baseDir = AppContext.BaseDirectory;
        var candidates = new[]
        {
            Path.Combine(baseDir, "Firmware"),
            Path.GetFullPath(Path.Combine(baseDir, "..", "..", "..", "Firmware")),
            Path.Combine(Directory.GetCurrentDirectory(), "Firmware"),
        };
        foreach (var c in candidates)
        {
            if (Directory.Exists(c))
                return c;
        }

        return Path.Combine(baseDir, "Firmware");
    }

    public const int FlashSizeBytes = 0x8000; // 32 KB PROGRAM MEMORY
    public const int EepromSizeBytes = 0x400; // 1 KB DATA MEMORY (STM8L151K6)

    public async Task<Stm8FlashResult> ReadFlashAsync(string outHexPath, CancellationToken ct = default)
    {
        var r = await RunWithSwimRetryAsync(
            ["-s", "flash", "-b", FlashSizeBytes.ToString(), "-r", outHexPath], ct).ConfigureAwait(false);
        if (r.Ok && File.Exists(outHexPath))
            ProgramMemory.RewriteAsFull(outHexPath);
        return r;
    }

    public async Task<Stm8FlashResult> WriteFlashAsync(string hexPath, CancellationToken ct = default)
    {
        var full = ProgramMemory.MaterializeFullTemp(hexPath);
        try
        {
            return await RunWithSwimRetryAsync(["-s", "flash", "-w", full], ct).ConfigureAwait(false);
        }
        finally
        {
            try { if (File.Exists(full)) File.Delete(full); } catch { /* ignore */ }
        }
    }

    public async Task<Stm8FlashResult> VerifyFlashAsync(string hexPath, CancellationToken ct = default)
    {
        var full = ProgramMemory.MaterializeFullTemp(hexPath);
        try
        {
            return await RunWithSwimRetryAsync(["-s", "flash", "-v", full], ct).ConfigureAwait(false);
        }
        finally
        {
            try { if (File.Exists(full)) File.Delete(full); } catch { /* ignore */ }
        }
    }

    public async Task<Stm8FlashResult> ReadEepromAsync(string outHexPath, CancellationToken ct = default)
    {
        var r = await RunWithSwimRetryAsync(
            ["-s", "eeprom", "-b", EepromSizeBytes.ToString(), "-r", outHexPath], ct).ConfigureAwait(false);
        if (r.Ok && File.Exists(outHexPath))
            DataMemory.RewriteAsFull(outHexPath);
        return r;
    }

    public async Task<Stm8FlashResult> WriteEepromAsync(string hexPath, CancellationToken ct = default)
    {
        try
        {
            return await WriteEepromImageAsync(IntelHexFile.Load(hexPath), ct).ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            return Stm8FlashResult.Fail("Не разобрать HEX EEPROM: " + ex.Message);
        }
    }

    /// <summary>Пишет только DATA MEMORY (вырезает 0x1000… из fulldump при необходимости).</summary>
    public async Task<Stm8FlashResult> WriteEepromImageAsync(IntelHexFile source, CancellationToken ct = default)
    {
        if (!DataMemory.HasEepromPayload(source))
        {
            return Stm8FlashResult.Fail(
                "В этом HEX нет DATA MEMORY (0x1000…0x13FF).\n" +
                "Нужен EEPROM HEX / fulldump с EEPROM в редакторе, " +
                "или «Инициализировать EEPROM».");
        }

        var tmp = Path.Combine(Path.GetTempPath(), $"m365_eeprom_wr_{Guid.NewGuid():N}.hex");
        try
        {
            // stm8flash ihex_read принимает ТОЛЬКО адреса в диапазоне eeprom — flash в файле ломает запись
            DataMemory.ToFullImage(source).Save(tmp);
            return await RunWithSwimRetryAsync(["-s", "eeprom", "-w", tmp], ct).ConfigureAwait(false);
        }
        finally
        {
            try { if (File.Exists(tmp)) File.Delete(tmp); } catch { /* ignore */ }
        }
    }

    public async Task<Stm8FlashResult> VerifyEepromAsync(string hexPath, CancellationToken ct = default)
    {
        try
        {
            return await VerifyEepromImageAsync(IntelHexFile.Load(hexPath), ct).ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            return Stm8FlashResult.Fail("Не разобрать HEX EEPROM: " + ex.Message);
        }
    }

    public async Task<Stm8FlashResult> VerifyEepromImageAsync(IntelHexFile source, CancellationToken ct = default)
    {
        if (!DataMemory.HasEepromPayload(source))
        {
            return Stm8FlashResult.Fail(
                "В этом HEX нет DATA MEMORY (0x1000…0x13FF) для verify.");
        }

        var tmp = Path.Combine(Path.GetTempPath(), $"m365_eeprom_v_{Guid.NewGuid():N}.hex");
        try
        {
            DataMemory.ToFullImage(source).Save(tmp);
            return await RunWithSwimRetryAsync(["-s", "eeprom", "-v", tmp], ct).ConfigureAwait(false);
        }
        finally
        {
            try { if (File.Exists(tmp)) File.Delete(tmp); } catch { /* ignore */ }
        }
    }

    public Task<Stm8FlashResult> ReadOptAsync(string outPath, CancellationToken ct = default) =>
        RunWithSwimRetryAsync(["-s", "opt", "-r", outPath], ct);

    public Task<Stm8FlashResult> WriteOptAsync(string hexPath, CancellationToken ct = default) =>
        RunWithSwimRetryAsync(["-s", "opt", "-w", hexPath], ct);

    /// <summary>stm8flash -u : reset option bytes / remove write protection (mass erase side-effect).</summary>
    public Task<Stm8FlashResult> UnlockAsync(CancellationToken ct = default) =>
        RunWithSwimRetryAsync(["-u"], ct);

    /// <summary>
    /// Повтор при сбое SWIM: пока MCU крутит прошивку, первый заход часто только сбрасывает чип.
    /// ROP/protected не ретраим.
    /// </summary>
    public async Task<Stm8FlashResult> RunWithSwimRetryAsync(
        IReadOnlyList<string> extraArgs,
        CancellationToken ct = default,
        int maxAttempts = 3)
    {
        Stm8FlashResult? last = null;
        var log = new StringBuilder();
        for (var attempt = 1; attempt <= maxAttempts; attempt++)
        {
            if (attempt > 1)
                await Task.Delay(450, ct).ConfigureAwait(false);

            last = await RunAsync(extraArgs, ct).ConfigureAwait(false);
            log.AppendLine($"--- SWIM попытка {attempt}/{maxAttempts} (exit {last.ExitCode}) ---");
            if (!string.IsNullOrWhiteSpace(last.Output))
                log.AppendLine(TrimOutput(last.Output));

            if (last.LooksProtected)
                return last;
            if (last.Ok)
            {
                if (attempt == 1)
                    return last;
                return new Stm8FlashResult(
                    true,
                    last.ExitCode,
                    $"OK со попытки {attempt}/{maxAttempts}\n" + last.Output,
                    false);
            }
        }

        return new Stm8FlashResult(
            false,
            last?.ExitCode ?? -1,
            "Нет связи / ошибка после нескольких попыток SWIM.\n" + log,
            last?.LooksProtected ?? false);
    }

    /// <summary>
    /// Читает option bytes / пробует flash.
    /// Пока MCU крутит прошивку, первый вход в SWIM часто падает — делаем несколько попыток
    /// (первая обычно сбрасывает чип по NRST, следующая уже видит остановленный MCU).
    /// </summary>
    public async Task<(ChipStatus Status, byte? RopByte, string Detail)> ProbeStatusAsync(CancellationToken ct = default)
    {
        if (!ToolExists)
            return (ChipStatus.NoLink, null, $"Не найден stm8flash.exe в {_workDir}");

        const int maxAttempts = 3;
        var log = new StringBuilder();
        for (var attempt = 1; attempt <= maxAttempts; attempt++)
        {
            if (attempt > 1)
                await Task.Delay(450, ct).ConfigureAwait(false);

            var (status, rop, detail) = await ProbeStatusOnceAsync(ct).ConfigureAwait(false);
            log.AppendLine($"--- попытка {attempt}/{maxAttempts} ---");
            log.AppendLine(detail);

            if (status != ChipStatus.NoLink)
            {
                var prefix = attempt > 1
                    ? $"Связь со SWIM со 2-й+ попытки (MCU был под прошивкой — нужен сброс NRST).\nПопытка {attempt}/{maxAttempts}.\n"
                    : $"Попытка {attempt}/{maxAttempts}.\n";
                return (status, rop, prefix + detail);
            }
        }

        return (ChipStatus.NoLink, null,
            "Нет связи со ST-Link / BMS после нескольких попыток входа в SWIM.\n" +
            "Проверьте: 3.3V, SWIM, GND, RST; драйвер ST-Link; питание BMS.\n" +
            "Если диод моргал — MCU работал; первый запрос мог только сбросить чип — нажмите «Статус» ещё раз.\n\n" +
            TrimOutput(log.ToString()));
    }

    private async Task<(ChipStatus Status, byte? RopByte, string Detail)> ProbeStatusOnceAsync(CancellationToken ct)
    {
        var optPath = Path.Combine(Path.GetTempPath(), $"m365_opt_{Guid.NewGuid():N}.bin");
        try
        {
            var opt = await ReadOptAsync(optPath, ct).ConfigureAwait(false);
            if (opt.LooksProtected || ContainsProtected(opt.Output))
                return (ChipStatus.Protected, null, "Чип закрыт (ROP). Чтение option/flash запрещено.\n" + TrimOutput(opt.Output));

            if (!opt.Ok)
            {
                var flashPath = Path.Combine(Path.GetTempPath(), $"m365_flash_probe_{Guid.NewGuid():N}.bin");
                try
                {
                    var flash = await RunAsync(["-s", "flash", "-b", "16", "-r", flashPath], ct).ConfigureAwait(false);
                    if (flash.LooksProtected || ContainsProtected(flash.Output))
                        return (ChipStatus.Protected, null, "Чип закрыт (ROP).\n" + TrimOutput(flash.Output));
                    if (!flash.Ok)
                        return (ChipStatus.NoLink, null, "Нет связи.\n" + TrimOutput(flash.Output));
                    return (ChipStatus.Open, OptionBytes.RopOff, "Связь есть, flash читается (opt не прочитан).\n" + TrimOutput(flash.Output));
                }
                finally
                {
                    TryDelete(flashPath);
                }
            }

            byte? rop = null;
            if (File.Exists(optPath))
            {
                var bytes = await File.ReadAllBytesAsync(optPath, ct).ConfigureAwait(false);
                if (bytes.Length > 0)
                    rop = bytes[0];
            }

            if (rop is null)
                return (ChipStatus.Unknown, null, TrimOutput(opt.Output));

            var status = OptionBytes.IsRopOff(rop.Value) ? ChipStatus.Open : ChipStatus.Protected;
            return (status, rop, $"{OptionBytes.DescribeRop(rop)} (OPT0=0x{rop.Value:X2})\n" + TrimOutput(opt.Output));
        }
        finally
        {
            TryDelete(optPath);
        }
    }

    public async Task<Stm8FlashResult> RunAsync(IReadOnlyList<string> extraArgs, CancellationToken ct = default)
    {
        if (!ToolExists)
            return Stm8FlashResult.Fail($"Не найден stm8flash.exe:\n{_exePath}");

        var args = new List<string>
        {
            "-c", Programmer,
            "-p", Part,
        };
        args.AddRange(extraArgs);

        var psi = new ProcessStartInfo
        {
            FileName = _exePath,
            WorkingDirectory = _workDir,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            CreateNoWindow = true,
            StandardOutputEncoding = Encoding.UTF8,
            StandardErrorEncoding = Encoding.UTF8,
        };
        foreach (var a in args)
            psi.ArgumentList.Add(a);

        try
        {
            using var proc = new Process { StartInfo = psi, EnableRaisingEvents = true };
            var sb = new StringBuilder();
            proc.OutputDataReceived += (_, e) => { if (e.Data != null) sb.AppendLine(e.Data); };
            proc.ErrorDataReceived += (_, e) => { if (e.Data != null) sb.AppendLine(e.Data); };

            if (!proc.Start())
                return Stm8FlashResult.Fail("Не удалось запустить stm8flash.");

            proc.BeginOutputReadLine();
            proc.BeginErrorReadLine();

            using var reg = ct.Register(() =>
            {
                try { if (!proc.HasExited) proc.Kill(entireProcessTree: true); } catch { /* ignore */ }
            });

            var finished = await WaitForExitAsync(proc, TimeoutMs).ConfigureAwait(false);
            if (!finished)
            {
                try { proc.Kill(entireProcessTree: true); } catch { /* ignore */ }
                return Stm8FlashResult.Fail($"Таймаут stm8flash ({TimeoutMs} мс).\n" + sb);
            }

            var output = sb.ToString();
            var protectedHit = ContainsProtected(output);
            var ok = proc.ExitCode == 0 && !protectedHit;
            return new Stm8FlashResult(ok, proc.ExitCode, output, protectedHit);
        }
        catch (Exception ex)
        {
            return Stm8FlashResult.Fail(ex.Message);
        }
    }

    private static async Task<bool> WaitForExitAsync(Process proc, int timeoutMs)
    {
        using var cts = new CancellationTokenSource(timeoutMs);
        try
        {
            await proc.WaitForExitAsync(cts.Token).ConfigureAwait(false);
            return true;
        }
        catch (OperationCanceledException)
        {
            return false;
        }
    }

    private static bool ContainsProtected(string text) =>
        text.Contains("protect", StringComparison.OrdinalIgnoreCase)
        || text.Contains("protected", StringComparison.OrdinalIgnoreCase)
        || text.Contains("ROP", StringComparison.OrdinalIgnoreCase)
           && text.Contains("fail", StringComparison.OrdinalIgnoreCase);

    private static string TrimOutput(string s)
    {
        s = s.Trim();
        if (s.Length > 1200) s = s[..1200] + "…";
        return s;
    }

    private static void TryDelete(string path)
    {
        try { if (File.Exists(path)) File.Delete(path); } catch { /* ignore */ }
    }
}
