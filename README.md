# M365 BMS Flash

Репозиторий: [github.com/Voldemart96Rus/M365BmsFlash](https://github.com/Voldemart96Rus/M365BmsFlash)

WPF-приложение на **.NET 10**: прошивка стоковой BMS Xiaomi M365 / Lite / 1S / PRO / PRO2 через **ST-Link (SWIM)**.

MCU: **STM8L151K6**, PROGRAM MEMORY `0x8000…0xFFFF` (32 KB).

Связанные репозитории:

| Проект | Ссылка | Назначение |
|--------|--------|------------|
| M365BmsTool | [M365BmsTool](https://github.com/Voldemart96Rus/M365BmsTool) | офлайн-редактор DATA MEMORY HEX |
| M365BmsLive | [M365BmsLive](https://github.com/Voldemart96Rus/M365BmsLive) | UART: регистры без FLASH |

## Возможности

1. **Статус** — связь и ROP ON/OFF.
2. **1. FLASH** — пресеты → сразу в редактор; «Прошить» / «Verify» / «Считать FLASH» из буфера; «Открыть/Закрыть ROP».
3. **2. EEPROM** — проверить / инициализировать (AA AA → UID → 5A 5A); считать / записать из буфера редактора (без «Обзор…»).
4. **3. Редактор** — единственное место «Открыть HEX…»; сохранить **FLASH** / **EEPROM** / **FULL**; статус формата буфера.
5. **FULL** = «Считать FLASH» → «Считать EEPROM» (склейка в редакторе) → «Сохранить FULL».

Движок: встроенный `Tools\stm8flash.exe` (PlatformIO build) + `libusb-1.0.dll`.

```text
stm8flash -c stlinkv2 -p stm8l151?6 -s flash -w file.hex
stm8flash -c stlinkv2 -p stm8l151?6 -u
```

## Документация (PDF)

Папка [`Docs/`](Docs/):

| Файл | Описание |
|------|----------|
| `TUTO Flash BMS M365_RU.pdf` | TUTO (Kilian), русский |
| `TUTO Flash BMS M365.pdf` | оригинал FR |
| `M365BMSGuide_RU.pdf` | гайд Topol, русский |
| `M365BMSGuide.pdf` | оригинал EN |
| `schematics_bms.pdf` | схема BMS (Camialfa) |

В приложении: кнопка **Docs (PDF)…**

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

См. вкладку **«0. Подключение»** в приложении (файлы/FULL + этапы 1…7). Кратко:

1. ST-Link: `3.3V · SWIM · GND · RST`.
2. **Статус** → при ROP ON — «Открыть ROP».
3. Пресет на «1. FLASH» (в редактор) → **Прошить FLASH**.
4. «2. EEPROM» → **Инициализировать EEPROM** (иначе ошибка 22).
5. SN / ёмкость в [M365BmsTool](https://github.com/Voldemart96Rus/M365BmsTool) → HEX в редактор → **Записать EEPROM** (иначе ошибка 23).
6. Проверка на самокате.
7. По желанию **Закрыть ROP**.

Дамп FULL с чипа: **Считать FLASH** → **Считать EEPROM** → в редакторе **Сохранить FULL**.

## Важно

- Снятие ROP / Unlock **стирает** flash и EEPROM.
- Неверная прошивка или option bytes → «кирпич» до следующего Unlock.
- Гарантий совместимости со всеми ревизиями BMS нет.

Связанные проекты: [M365BmsTool](https://github.com/Voldemart96Rus/M365BmsTool), [M365BmsLive](https://github.com/Voldemart96Rus/M365BmsLive).
