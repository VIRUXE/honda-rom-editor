# Hardware

ROM emulators sit behind one device abstraction (identify, read, write, live write, verify; optional banks, trace and datalog port) with a profile per device. The driver for the Ostrich is in, and has been tried on the virtual ECU only; the others, and the use of an emulator from the window, are to come. Devices are recognised by their reply to the identify command and by USB port description, never by COM number.

| Device | Link | Notes |
|---|---|---|
| Moates Ostrich 1.0 / 2.0 | Serial, 921600 baud (115200 fallback), 8-bit sum checksum | Bulk read and write, live byte write, verify, eight banks, change of speed. Driver in; to be confirmed on a real unit |
| One ROM with its Ostrich-compatible plugin | Two USB serial ports: control, and a datalog passthrough fixed at 38400 baud | No speed switch, no address trace, bank 0 only. Edits go live at once and are saved to flash 3 s after the last one; a save can stall the datalog stream for up to about a second |
| CobraRTP | Serial, 921600 baud; datalogging on a separate port | Driven with the standard Ostrich protocol. To be confirmed on a real unit |

## Moates Ostrich

- **Found by its answer.** The version it reports tells an Ostrich 1.0 from a 2.0. Another Moates device (a Demon, a chip burner) is named, and nothing else is sent to it.
- **Speed.** It is looked for at 921600 baud, then at 115200, where an Ostrich 1.0 can start; there it is asked to change to 921600, and is used at 115200 if it does not.
- **The ROM is in the upper half of a bank.** The emulator's banks are 64 KB, and the ECU's 32 KB socket sees 8000 to FFFF of one. The driver works with the addresses of the ROM file, 0 to 7FFF, and adds the 8000 itself.
- **Banks.** What is read and written is the bank the ECU runs from, unless another is selected. By the maker's sheet the Ostrich 1.0 has the same banks as the 2.0; a device that has none says so when asked.
- **Reading back is for an engine that is off.** The maker's sheet warns that a read usually disturbs what the ECU reads at that moment. Writes do not, by the same sheet.
- **A factory ROM checks itself while it runs** and restarts the ECU when its sum is wrong. On the virtual ECU a changed cell could restart it even with the checksum mended straight after.

The commands, the measurements and what a real unit has to confirm are in the research note [The Moates Ostrich](https://github.com/VIRUXE/honda-rom-editor/blob/main/docs/research/Ostrich.md).

Address tracing (the emulator reporting which ROM addresses the ECU reads) is a stretch goal, to be confirmed on a real Ostrich.

Public protocol references: the Moates hardware protocol sheet, [mstrand/ostrich2](https://github.com/mstrand/ostrich2), [keith-daigle/moates](https://github.com/keith-daigle/moates), [piersfinlayson/one-rom](https://github.com/piersfinlayson/one-rom) and [one-rom-ostrich](https://github.com/piersfinlayson/one-rom-ostrich).
