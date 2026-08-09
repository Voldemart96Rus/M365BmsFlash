Firmware layout
===============

  Firmware/<Model>/<Version>/
    stlink.hex           — ST-Link / M365BmsFlash (IVT@0x8000 + FIRM@0x9000)
    stlink_fulldump.hex  — optional FLASH+EEPROM dump (if present)
    downg/
      FIRM.bin           — raw image for m365 DownG ZIP
      README.txt

Models: M365, PRO, Lite, 1S, Pro2, Mi3, E, ESX, Max, T15
Source cache / rebuild: Firmware/_sh_download/ (reorganize_firmware.py)
Non-STM8 (F2/G2/Max 1.7) not included.
