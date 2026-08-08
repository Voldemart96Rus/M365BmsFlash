# M365 BMS Flash

WPF-приложение на **.NET 10**: прошивка стоковой BMS Xiaomi M365 / Lite / 1S / PRO / PRO2 через **ST-Link (SWIM)**.

MCU: **STM8L151K6**, PROGRAM MEMORY `0x8000…0xFFFF` (32 KB).

Отдельно от:

| Проект | Назначение |
|--------|------------|
| `M365BmsTool` | офлайн-редактор DATA MEMORY HEX |
| `M365BmsLive` | UART: регистры без FLASH |
| **`M365BmsFlash`** | ST-Link: ROP / flash / dump / EEPROM минимум |

## Возможности

1. **Статус** — связь и Read-Out Protection (ROP ON/OFF).
2. **Прошить** — выбрать HEX (или пресет 1.2.6 / 1.2.8), записать flash; при ROP ON — Unlock со стиранием.
3. Checkbox **«После прошивки включить защиту (ROP ON)»**.
4. **Считать** flash в приложение → править страницы → **Сохранить HEX**; открыть существующий дамп.
5. **DATA MEMORY** — Read/Write EEPROM HEX + `AA AA` @ `0x1000`.

Движок: встроенный `Tools\stm8flash.exe` (PlatformIO build) + `libusb-1.0.dll`.

```text
stm8flash -c stlinkv2 -p stm8l151?6 -s flash -w file.hex
stm8flash -c stlinkv2 -p stm8l151?6 -u
```

## Требования

- Windows, [.NET 10 SDK](https://dotnet.microsoft.com/download) (для сборки)
- ST-Link V2 + драйвер (см. `Drivers\ST-Link\README.txt`)
- Проводка 3.3V / SWIM / GND / RST к BMS

## Сборка

```bat
build.bat
```

или:

```bash
dotnet build -c Release
dotnet run -c Release
```

Exe: `bin\Release\net10.0-windows\M365BmsFlash.exe`

## Типичный сценарий

См. вкладку **«0. Подключение»** в приложении (этапы 1…7). Кратко:

1. ST-Link на площадки `3.3V · SWIM · GND · RST`.
2. **Статус** → при ROP ON — Unlock.
3. Прошить 1.2.6 или 1.2.8 → Verify.
4. DATA MEMORY: **AA AA @ 0x1000** (иначе ошибка 22).
5. SN / ёмкость в `M365BmsTool` (иначе ошибка 23 на дефолтном SN).
6. Проверка на самокате.
7. По желанию снова ROP ON.

## Важно

- Снятие ROP / Unlock **стирает** flash и EEPROM.
- Неверная прошивка или option bytes → «кирпич» до следующего Unlock.
- Гарантий совместимости со всеми ревизиями BMS нет.

Связанные проекты: [`M365BmsTool`](../M365BmsTool/), [`M365BmsLive`](../M365BmsLive/).
