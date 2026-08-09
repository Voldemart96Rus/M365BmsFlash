"""
Rebuild Firmware/<Model>/<Version>/{stlink.hex, downg/FIRM.bin} from _sh_download bins.

stlink.hex  — IVT @ 0x8000 + FIRM @ 0x9000 (ST-Link / STM8 flasher)
downg/FIRM.bin — raw ScooterHacking image (DownG ZIP payload)
"""
from __future__ import annotations

import shutil
from pathlib import Path

ROOT = Path(__file__).resolve().parent
FW = ROOT.parent

# (source under _sh_download, model folder, version folder)
# Skip non-STM8: f2, g2, max 1.7.x
ENTRIES: list[tuple[str, str, str]] = [
    ("m365/1.0.7.bin", "M365", "1.0.7"),
    ("m365/1.1.5.bin", "M365", "1.1.5"),
    ("m365/1.2.6.bin", "M365", "1.2.6"),
    ("pro/1.1.6.bin", "PRO", "1.1.6"),
    ("pro/1.2.6.bin", "PRO", "1.2.6"),
    ("lite/BMS128.bin", "Lite", "1.2.8"),
    ("lite/BMS141.bin", "Lite", "1.4.1"),
    ("1s/1.2.8.bin", "1S", "1.2.8"),
    ("1s/1.4.1.bin", "1S", "1.4.1"),
    ("pro2/1.2.8.bin", "Pro2", "1.2.8"),
    ("pro2/1.4.1.bin", "Pro2", "1.4.1"),
    ("mi3/1.4.1.bin", "Mi3", "1.4.1"),
    ("e/1.4.9.bin", "E", "1.4.9"),
    ("e/1.5.8.bin", "E", "1.5.8"),
    ("e/1.6.0.bin", "E", "1.6.0"),
    ("esx/1.2.2.bin", "ESX", "1.2.2"),
    ("esx/1.3.6.bin", "ESX", "1.3.6"),
    ("esx/1.4.1.bin", "ESX", "1.4.1"),
    ("esx/1.4.6.bin", "ESX", "1.4.6"),
    ("esx/1.4.9.bin", "ESX", "1.4.9"),
    ("esx/1.5.8.bin", "ESX", "1.5.8"),
    ("esx/1.6.0.bin", "ESX", "1.6.0"),
    ("max/1.3.4.bin", "Max", "1.3.4"),
    ("max/1.5.3.bin", "Max", "1.5.3"),
    ("max/1.5.5.bin", "Max", "1.5.5"),
    ("max/1.5.6.bin", "Max", "1.5.6"),
    ("max/1.5.8.bin", "Max", "1.5.8"),
    ("t15/1.1.7.bin", "T15", "1.1.7"),
]

# Optional fulldumps (FLASH+EEPROM) kept next to stlink.hex
FULLDUMPS = {
    ("M365", "1.2.6"): FW / "bms1.2.6_fulldump.hex",
    ("Pro2", "1.2.8"): FW / "bms1.2.8_fulldump.hex",
    ("Lite", "1.2.8"): FW / "bms1.2.8_fulldump.hex",
    ("1S", "1.2.8"): FW / "bms1.2.8_fulldump.hex",
}


def write_ihex(path: Path, mem: dict[int, int]) -> None:
    path.parent.mkdir(parents=True, exist_ok=True)
    lines: list[str] = []
    addrs = sorted(mem)
    i = 0
    while i < len(addrs):
        start = addrs[i]
        chunk = [mem[start]]
        i += 1
        while i < len(addrs) and addrs[i] == start + len(chunk) and len(chunk) < 16:
            chunk.append(mem[addrs[i]])
            i += 1
        addr16 = start & 0xFFFF
        n = len(chunk)
        rec = [n, (addr16 >> 8) & 0xFF, addr16 & 0xFF, 0] + chunk
        ck = (~sum(rec) + 1) & 0xFF
        lines.append(":" + "".join(f"{x:02X}" for x in rec) + f"{ck:02X}")
    lines.append(":00000001FF")
    path.write_text("\n".join(lines) + "\n", encoding="ascii")


def bin_to_stlink_mem(data: bytes) -> dict[int, int]:
    mem: dict[int, int] = {}
    for i, b in enumerate(data[:0x80]):
        mem[0x8000 + i] = b
    for a in range(0x8080, 0x9000):
        mem[a] = 0x00
    for i, b in enumerate(data):
        mem[0x9000 + i] = b
    return mem


def write_downg_readme(folder: Path, model: str, version: str, size: int) -> None:
    folder.mkdir(parents=True, exist_ok=True)
    (folder / "README.txt").write_text(
        f"DownG payload for {model} BMS {version}\n"
        f"FIRM.bin size: {size} bytes (code image, same as ScooterHacking download)\n\n"
        "Pack with M365BmsTool → «Подготовить для DownG» or zip manually:\n"
        "  FIRM.bin + info.txt (md5 of FIRM.bin)\n",
        encoding="utf-8",
    )


def main() -> None:
    for src_rel, model, version in ENTRIES:
        src = ROOT / src_rel
        if not src.exists():
            print("missing", src_rel)
            continue
        data = src.read_bytes()
        if not data or data[0] != 0x82:
            print("skip non-IVT", src_rel)
            continue

        out_dir = FW / model / version
        stlink = out_dir / "stlink.hex"
        downg = out_dir / "downg"
        firm = downg / "FIRM.bin"

        write_ihex(stlink, bin_to_stlink_mem(data))
        downg.mkdir(parents=True, exist_ok=True)
        firm.write_bytes(data)
        write_downg_readme(downg, model, version, len(data))

        key = (model, version)
        if key in FULLDUMPS and FULLDUMPS[key].exists():
            shutil.copy2(FULLDUMPS[key], out_dir / "stlink_fulldump.hex")

        print(f"OK {model}/{version}  FIRM={len(data)}  -> stlink.hex + downg/FIRM.bin")

    # README at Firmware root
    (FW / "README.txt").write_text(
        "Firmware layout\n"
        "===============\n\n"
        "  Firmware/<Model>/<Version>/\n"
        "    stlink.hex           — ST-Link / M365BmsFlash (IVT@0x8000 + FIRM@0x9000)\n"
        "    stlink_fulldump.hex  — optional FLASH+EEPROM dump (if present)\n"
        "    downg/\n"
        "      FIRM.bin           — raw image for m365 DownG ZIP\n"
        "      README.txt\n\n"
        "Models: M365, PRO, Lite, 1S, Pro2, Mi3, E, ESX, Max, T15\n"
        "Source cache / rebuild: Firmware/_sh_download/ (reorganize_firmware.py)\n"
        "Non-STM8 (F2/G2/Max 1.7) not included.\n",
        encoding="utf-8",
    )
    print("wrote Firmware/README.txt")


if __name__ == "__main__":
    main()
