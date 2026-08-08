# Драйверы ST-Link для M365BmsFlash

Нужен **ST-Link V2** (или V2-1 / V3) и USB-драйвер ST.

## Установка

1. Подключите ST-Link к ПК.
2. Установите драйвер ST:
   - из пакета `sttoolset_pack42.exe` (лежит рядом в `Desktop\m365\`), или
   - [STSW-LINK009](https://www.st.com/en/development-tools/stsw-link009.html) с сайта ST.
3. В Диспетчере устройств должен появиться **STM32 STLink** / **ST-Link**.

## Проводка к BMS

См. вкладку **«0. Подключение»** в приложении:

| Пин BMS (M365/Lite/1S L→R) | ST-Link |
|----------------------------|---------|
| 3.3V | 3.3V |
| SWIM | SWIM |
| GND | GND |
| RST | RST |

Пины на клонах ST-Link могут быть в другом порядке — сверьте подписи на корпусе.

## Примечание

Приложение использует `Tools\stm8flash.exe` + `libusb-1.0.dll` (не STVP).  
ST Visual Programmer ставить не обязательно, но он полезен как запасной инструмент.
