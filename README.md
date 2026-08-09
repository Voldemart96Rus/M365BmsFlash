# M365 BMS Flash

Репозиторий: [github.com/Voldemart96Rus/M365BmsFlash](https://github.com/Voldemart96Rus/M365BmsFlash)

WPF-приложение на **.NET 10**: прошивка стоковой BMS через **ST-Link (SWIM)**.

MCU: **STM8L151K6**, PROGRAM MEMORY `0x8000…0xFFFF` (32 KB), DATA MEMORY (EEPROM) `0x1000…0x13FF` (1 KB).

Связанные репозитории:

| Проект | Ссылка | Назначение |
|--------|--------|------------|
| M365BmsTool | [M365BmsTool](https://github.com/Voldemart96Rus/M365BmsTool) | офлайн HEX: EEPROM + константы FLASH, пакет DownG |
| M365BmsLive | [M365BmsLive](https://github.com/Voldemart96Rus/M365BmsLive) | UART: регистры без FLASH |

## Поддерживаемые прошивки BMS

Пресеты лежат в `Firmware/<модель>/<версия>/`:

| Файл | Назначение |
|------|------------|
| `stlink.hex` | ST-Link / вкладка «1. FLASH» (IVT @ `0x8000` + FIRM @ `0x9000`) |
| `stlink_fulldump.hex` | опционально FLASH+EEPROM |
| `downg/FIRM.bin` | сырой образ для ZIP m365 DownG |

Пересборка: `python Firmware/_sh_download/reorganize_firmware.py` (кеш бинарников ScooterHacking в `_sh_download/`).

### Xiaomi M365-линейка (полный патч констант)

| Профиль | Путь | Модели | Патч |
|---------|------|--------|------|
| **1.0.7** | `M365/1.0.7/` | ранний M365 | ёмкость Classic 7800, пороги |
| **1.1.5** | `M365/1.1.5/` | старые платы M365 | Classic 7800 |
| **1.1.6** | `PRO/1.1.6/` | ранний PRO | Classic+Pro; токов −2500/−4500 нет |
| **1.2.6** | `M365/1.2.6/`, `PRO/1.2.6/` | M365, PRO | ёмкости, токи зарядки, пороги |
| **1.2.8** | `Lite/`, `1S/`, `Pro2/` `1.2.8/` | Lite, 1S, PRO2 | то же |
| **1.4.1** | `Lite/`, `1S/`, `Pro2/`, `Mi3/` `1.4.1/` | OTA | ёмкости, −2500/−4500/−6500… |

EEPROM-пресеты SN: **M365/PRO** (`J`/`X`) или **Lite/1S/PRO2** — по профилю FLASH.

### Ninebot STM8 (E / ESX / Max / T15)

Папки `Firmware/E|ESX|Max|T15/<версия>/`. Прошивка ST-Link — да; якоря ёмкостей — из мануалов (скан `AE #imm`).

| Профиль | Когда определяется | Ёмкости в редакторе |
|---------|--------------------|----------------------|
| **max1.5** | есть **15300** или ток **−6999** | Max G30 15300 (+15000/10200) |
| **t15** | **4000** и **4650** | обе ревизии АКБ T15 |
| **esx1.5** | **5100** и **5960** | E22 / E25 (BMS ≥1.5.8) |
| **esx1.4.9** | **5200** и **5960** | ESX / E 1.4.9 |
| **esx1.3** | **5200** или ток **−2499** без Xiaomi-якорей | ESX 1.2.2…1.4.6 |

Токи зарядки: Xiaomi `−2500/−4500/−6500`; Ninebot / ранний M365 — `−2499`; Max — `−6999`. Плюс пороги тока пака (`−800`, `−100`…).

### Не поддерживаются этим флешером

| Образы | Почему |
|--------|--------|
| Ninebot **F2**, **G2**, Max **1.7.x** | другой MCU (не STM8) |
| `*.bin.enc` | зашифрованный OTA |

## Возможности

### Вкладки

0. **Подключение** — схема пинов, файлы/FULL, этапы, ошибки 21/22/23, **ROP**.
1. **FLASH** — пресеты M365-линейки + список SH → редактор; прошить / verify / считать; **ROP**.
2. **EEPROM** — проверить / инициализировать (AA AA → UID → 5A 5A); считать / записать / verify из буфера.
3. **Редактор** — «Открыть HEX…»; сохранить **FLASH** / **EEPROM** / **FULL**; правка полей.

### Редактор (буфер)

| Загружено | Доступно |
|-----------|----------|
| только FLASH | таблица констант (ёмкость, токи если есть, пороги…) |
| только EEPROM | SN, ёмкости EEPROM, циклы, лимиты, дата |
| FULL | оба блока |

- Изменённые константы FLASH (≠ сток) подсвечиваются.
- Перед сохранением — предложение «Применить», если правки не записаны в буфер.
- **FULL** = «Считать FLASH» → «Считать EEPROM» → «Сохранить FULL».

### ROP (Read Out Protection)

- **Открыть ROP (−u)** — снять защиту; **стирает** flash и EEPROM.
- **Закрыть ROP** — снова включить защиту от чтения flash.

### Движок

`Tools\stm8flash.exe` + `libusb-1.0.dll`.

```text
stm8flash -c stlinkv2 -p stm8l151?6 -s flash -w file.hex
stm8flash -c stlinkv2 -p stm8l151?6 -u
```

## Документация (PDF)

Папка [`Docs/`](Docs/): TUTO / M365BMSGuide (RU/EN), `schematics_bms.pdf`. В приложении: **Docs (PDF)…**

## Требования

- Windows, [.NET 10 SDK](https://dotnet.microsoft.com/download) (сборка)
- ST-Link V2 + драйвер (`Drivers\ST-Link\README.txt`)
- **3.3V · SWIM · GND · RST**

## Сборка

```bat
build.bat
```

```bash
dotnet build -c Release
dotnet run -c Release
```

Exe: `bin\Release\net10.0-windows\M365BmsFlash.exe`

## Типичный сценарий (M365 / PRO2)

См. вкладку **«0. Подключение»**. Кратко:

1. ST-Link: `3.3V · SWIM · GND · RST`.
2. При ROP ON — **Открыть ROP** (сотрёт память).
3. Пресет → правки FLASH → **Применить** → **Прошить FLASH**.
4. **Инициализировать EEPROM** (иначе ошибка **22**).
5. SN / ёмкость EEPROM → **Применить** → **Записать EEPROM** (иначе **23** на `3GA…`).  
   Офлайн HEX / **DownG** — [M365BmsTool](https://github.com/Voldemart96Rus/M365BmsTool).
6. Проверка на самокате → по желанию **Закрыть ROP**.

Дамп FULL: **Считать FLASH** → **Считать EEPROM** → **Сохранить FULL**.

## Важно

- Unlock **стирает** flash и EEPROM.
- Чужой образ / option bytes → «кирпич» до следующего Unlock.
- Константы FLASH — на свой риск; неизвестные параметры лучше не трогать.
- Ninebot-пресеты — другой продукт; EEPROM-карта M365 для них не гарантирована.
- Гарантий совместимости со всеми ревизиями нет.

Связанные проекты: [M365BmsTool](https://github.com/Voldemart96Rus/M365BmsTool), [M365BmsLive](https://github.com/Voldemart96Rus/M365BmsLive).
