"""Build Intel HEX presets into Firmware/<Model>/<Version>/stlink.hex (+ downg/FIRM.bin).

Preferred entry point: reorganize_firmware.py (full tree).
This script stays as a thin alias.
"""
from reorganize_firmware import main

if __name__ == "__main__":
    main()
