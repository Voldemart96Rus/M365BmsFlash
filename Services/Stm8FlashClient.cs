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

    public Task<Stm8FlashResult> ReadFlashAsync(string outHexPath, CancellationToken ct = default) =>
        RunAsync(["-s", "flash", "-r", outHexPath], ct);

    public Task<Stm8FlashResult> WriteFlashAsync(string hexPath, CancellationToken ct = default) =>
        RunAsync(["-s", "flash", "-w", hexPath], ct);

    public Task<Stm8FlashResult> VerifyFlashAsync(string hexPath, CancellationToken ct = default) =>
        RunAsync(["-s", "flash", "-v", hexPath], ct);

    public Task<Stm8FlashResult> ReadEepromAsync(string outHexPath, CancellationToken ct = default) =>
        RunAsync(["-s", "eeprom", "-r", outHexPath], ct);

    public Task<Stm8FlashResult> WriteEepromAsync(string hexPath, CancellationToken ct = default) =>
        RunAsync(["-s", "eeprom", "-w", hexPath], ct);

    public Task<Stm8FlashResult> ReadOptAsync(string outPath, CancellationToken ct = default) =>
        RunAsync(["-s", "opt", "-r", outPath], ct);

    public Task<Stm8FlashResult> WriteOptAsync(string hexPath, CancellationToken ct = default) =>
        RunAsync(["-s", "opt", "-w", hexPath], ct);

    /// <summary>stm8flash -u : reset option bytes / remove write protection (mass erase side-effect).</summary>
    public Task<Stm8FlashResult> UnlockAsync(CancellationToken ct = default) =>
        RunAsync(["-u"], ct);

    public async Task<(ChipStatus Status, byte? RopByte, string Detail)> ProbeStatusAsync(CancellationToken ct = default)
    {
        if (!ToolExists)
            return (ChipStatus.NoLink, null, $"Не найден stm8flash.exe в {_workDir}");

        var optPath = Path.Combine(Path.GetTempPath(), $"m365_opt_{Guid.NewGuid():N}.bin");
        try
        {
            var opt = await ReadOptAsync(optPath, ct).ConfigureAwait(false);
            if (opt.LooksProtected || ContainsProtected(opt.Output))
                return (ChipStatus.Protected, null, "Чип закрыт (ROP). Чтение option/flash запрещено.\n" + TrimOutput(opt.Output));

            if (!opt.Ok)
            {
                // fallback: try tiny flash read
                var flashPath = Path.Combine(Path.GetTempPath(), $"m365_flash_probe_{Guid.NewGuid():N}.bin");
                try
                {
                    var flash = await RunAsync(["-s", "flash", "-b", "16", "-r", flashPath], ct).ConfigureAwait(false);
                    if (flash.LooksProtected || ContainsProtected(flash.Output))
                        return (ChipStatus.Protected, null, "Чип закрыт (ROP).\n" + TrimOutput(flash.Output));
                    if (!flash.Ok)
                        return (ChipStatus.NoLink, null, "Нет связи со ST-Link / BMS.\n" + TrimOutput(flash.Output));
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
