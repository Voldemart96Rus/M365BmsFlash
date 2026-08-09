import hashlib
from pathlib import Path
from collections import defaultdict

root = Path(__file__).resolve().parent
bins = sorted(root.rglob("*.bin"))


def md5(b: bytes) -> str:
    return hashlib.md5(b).hexdigest()


def find_ae(data: bytes, val: int) -> list[int]:
    hi, lo = (val >> 8) & 0xFF, val & 0xFF
    return [i for i in range(len(data) - 2) if data[i] == 0xAE and data[i + 1] == hi and data[i + 2] == lo]


def looks_stm8_ivt(data: bytes) -> bool:
    if len(data) < 64:
        return False
    jp = sum(1 for i in range(0, 64, 4) if data[i] == 0x82)
    return jp >= 8


def at_base(data: bytes, base: int, abs_addr: int):
    off = abs_addr - base
    if 0 <= off < len(data):
        return data[off]
    return None


def classify(data: bytes) -> str:
    for base in (0x9000, 0x8000):
        tag = "" if base == 0x9000 else f"@{base:X}"
        if at_base(data, base, 0xAB57) == 0xAE:
            return f"1.4.1{tag}"
        if at_base(data, base, 0xAE9E) == 0xAE:
            return f"1.2.8{tag}"
        if at_base(data, base, 0xAE66) == 0xAE:
            return f"1.2.6{tag}"
        if at_base(data, base, 0xACB4) == 0xAE:
            return f"1.1.5{tag}"
        # pro 1.1.6 / m365 1.0.7 heuristics later
    return "unknown"


rows = []
by_md5: dict[str, list[str]] = defaultdict(list)
for p in bins:
    data = p.read_bytes()
    h = md5(data)
    rel = str(p.relative_to(root)).replace("\\", "/")
    by_md5[h].append(rel)
    caps = {k: len(find_ae(data, v)) for k, v in [("7800", 7800), ("12800", 12800), ("12400", 12400), ("15600", 15600)]}
    chg = {k: len(find_ae(data, ((-v) & 0xFFFF))) for k, v in [("2500", 2500), ("4500", 4500), ("6500", 6500)]}
    rows.append(
        {
            "path": rel,
            "size": len(data),
            "md5": h,
            "stm8ish": looks_stm8_ivt(data),
            "head": data[:8].hex(),
            "profile": classify(data),
            "caps": caps,
            "chg": chg,
            "ae_count": sum(1 for i in range(len(data) - 2) if data[i] == 0xAE),
        }
    )

print("=== FILES ===")
for r in rows:
    print(
        f"{r['path']:28} size={r['size']:5} stm8={str(r['stm8ish']):5} "
        f"prof={r['profile']:12} md5={r['md5'][:10]} ae={r['ae_count']:4} "
        f"caps={r['caps']} chg={r['chg']}"
    )

print("\n=== UNIQUE BY MD5 ===")
for h, paths in sorted(by_md5.items(), key=lambda x: (-len(x[1]), x[0])):
    print(f"{h} x{len(paths)} :: {paths}")

fw = Path(__file__).resolve().parents[1]


def parse_ihex(path: Path) -> dict[int, int]:
    mem: dict[int, int] = {}
    base = 0
    for line in path.read_text().splitlines():
        if not line.startswith(":"):
            continue
        n = int(line[1:3], 16)
        addr = int(line[3:7], 16)
        typ = int(line[7:9], 16)
        data = bytes(int(line[9 + 2 * i : 11 + 2 * i], 16) for i in range(n))
        if typ == 0:
            for i, b in enumerate(data):
                mem[base + addr + i] = b
        elif typ == 4:
            base = int(line[9:13], 16) << 16
    return mem


print("\n=== MATCH LOCAL PRESETS (slice @0x9000) ===")
presets = {
    "1.2.6": fw / "bms1.2.6_fulldump.hex",
    "1.2.8": fw / "bms1.2.8_fulldump.hex",
    "1.1.5": fw / "bms_program_memory_v1.1.5.hex",
    "1.4.1": fw / "bms1.4.1_program.hex",
}
md5_to_paths = {r["md5"]: r["path"] for r in rows}
# also reverse list
for name, path in presets.items():
    mem = parse_ihex(path)
    matched = False
    for r in rows:
        sz = r["size"]
        firm = bytes(mem.get(0x9000 + i, 0xFF) for i in range(sz))
        if md5(firm) == r["md5"]:
            print(f"preset {name} == {r['path']} (size {sz})")
            matched = True
            break
    if not matched:
        # compare first N of known firm sizes
        for sz in (13739, 13728, 14156, 13461):
            firm = bytes(mem.get(0x9000 + i, 0xFF) for i in range(sz))
            h = md5(firm)
            hits = [x["path"] for x in rows if x["md5"] == h]
            if hits:
                print(f"preset {name} firm[{sz}] == {hits}")
                matched = True
                break
    if not matched:
        print(f"preset {name}: no downloaded bin equal to @0x9000 slice")

# Cross-compare unknown STM8-like images: find unique AE 7800/12800 sites for new profiles
print("\n=== NEW STM8-LIKE / UNKNOWN DETAIL ===")
for r in rows:
    if r["profile"] != "unknown" and "1.4.1" not in r["profile"] and "1.2." not in r["profile"] and "1.1.5" not in r["profile"]:
        continue
    if r["profile"] != "unknown" and r["stm8ish"]:
        continue
    if not r["stm8ish"] and r["profile"] == "unknown":
        print(f"NON-STM8? {r['path']} size={r['size']} head={r['head']} ae={r['ae_count']}")
        continue
    if r["profile"] == "unknown" and r["stm8ish"]:
        data = (root / r["path"]).read_bytes()
        # list interesting AE imm
        vals = defaultdict(list)
        for i in range(len(data) - 2):
            if data[i] != 0xAE:
                continue
            v = (data[i + 1] << 8) | data[i + 2]
            if 500 <= v <= 20000 or v >= 0x8000:
                vals[v].append(i)
        interesting = sorted(vals.items(), key=lambda x: -len(x[1]))[:25]
        print(f"UNKNOWN STM8 {r['path']} size={r['size']} md5={r['md5'][:12]}")
        for v, offs in interesting:
            neg = v - 0x10000 if v >= 0x8000 else None
            extra = f" (~{neg})" if neg is not None else ""
            print(f"  {v}{extra} x{len(offs)} @ {[hex(0x9000 + o) for o in offs[:4]]}")
