# M365 BMS Flash

Репозиторий: [github.com/Voldemart96Rus/M365BmsFlash](https://github.com/Voldemart96Rus/M365BmsFlash)

WPF-приложение на **.NET 10**: прошивка стоковой BMS Xiaomi M365 / Lite / 1S / PRO / PRO2 через **ST-Link (SWIM)**.

MCU: **STM8L151K6**, PROGRAM MEMORY `0x8000…0xFFFF` (32 KB), DATA MEMORY (EEPROM) `0x1000…0x13FF` (1 KB).

Связанные репозитории:

| Проект | Ссылка | Назначение |
|--------|--------|------------|
| M365BmsTool | [M365BmsTool](https://github.com/Voldemart96Rus/M365BmsTool) | офлайн HEX: EEPROM + константы FLASH, пакет DownG |
| M365BmsLive | [M365BmsLive](https://github.com/Voldemart96Rus/M365BmsLive) | UART: регистры без FLASH |

## Возможности

### Вкладки

0. **Подключение** — схема пинов, файлы/FULL, этапы прошивки, ошибки 21/22/23, пояснение **ROP**.
1. **FLASH** — пресеты `1.2.6` (M365/PRO) / `1.2.8` (Lite/1S/PRO2) / `1.1.5` → сразу в редактор; прошить / verify / считать FLASH; **Открыть / Закрыть ROP**.
2. **EEPROM** — проверить / инициализировать (AA AA → UID → 5A 5A); считать / записать / verify из буфера редактора (без «Обзор…»).
3. **Редактор** — единственное место «Открыть HEX…»; сохранить **FLASH** / **EEPROM** / **FULL**; правка полей.

### Редактор (буфер)

| Загружено | Доступно |
|-----------|----------|
| только FLASH | таблица констант прошивки (ёмкость, ток зарядки, пороги…) |
| только EEPROM | SN, ёмкости EEPROM, циклы, лимиты, дата |
| FULL (FLASH + EEPROM) | оба блока |

- Пресеты SN/ёмкости подстраиваются под профиль FLASH: **M365/PRO** или **Lite/1S/PRO2**.
- Изменённые константы FLASH (значение ≠ сток) подсвечиваются.
- Перед сохранением, если правки не нажаты «Применить» — предложение применить к буферу.
- **FULL** = «Считать FLASH» → «Считать EEPROM» (склейка) → «Сохранить FULL».

### ROP (Read Out Protection)

**ROP** — защита от чтения flash (option byte).

- **Открыть ROP (−u)** — снять защиту; **полностью стирает** flash и EEPROM.
- **Закрыть ROP** — снова включить защиту; чтение flash без Unlock станет невозможным.

### Движок

Встроенный `Tools\stm8flash.exe` (PlatformIO build) + `libusb-1.0.dll`.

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
- Проводка **3.3V · SWIM · GND · RST** к BMS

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

См. вкладку **«0. Подключение»** в приложении. Кратко:

1. ST-Link: `3.3V · SWIM · GND · RST`.
2. **Статус** → при ROP ON — **Открыть ROP** (сотрёт flash и EEPROM).
3. Пресет на «1. FLASH» (в редактор) → при необходимости правка констант FLASH → **Применить к FLASH** → **Прошить FLASH**.
4. «2. EEPROM» → **Инициализировать EEPROM** (иначе ошибка **22** — нет UID).
5. В редакторе: SN (M365/Lite: `J`, PRO/PRO2: `X`), ёмкость → **Применить к EEPROM** → **Записать EEPROM** (иначе ошибка **23** на дефолтном `3GA…`).  
   Офлайн-правка HEX / пакет **DownG** — в [M365BmsTool](https://github.com/Voldemart96Rus/M365BmsTool).
6. Проверка на самокате.
7. По желанию **Закрыть ROP** (защита от чтения).

Дамп FULL с чипа: **Считать FLASH** → **Считать EEPROM** → **Сохранить FULL**.

### Пресеты прошивки

| Файл / пресет | Модели |
|---------------|--------|
| BMS **1.2.6** | M365, PRO |
| BMS **1.2.8** | Lite, 1S, PRO2 |
| BMS **1.1.5** | старые платы (по гайду) |

## Важно

- Снятие ROP / Unlock **стирает** flash и EEPROM.
- Неверная прошивка или option bytes → «кирпич» до следующего Unlock.
- Константы FLASH (ёмкости в коде, токи, пороги мВ) правятся на свой риск; неизвестные параметры лучше не трогать.
- Гарантий совместимости со всеми ревизиями BMS нет.

Связанные проекты: [M365BmsTool](https://github.com/Voldemart96Rus/M365BmsTool), [M365BmsLive](https://github.com/Voldemart96Rus/M365BmsLive).
