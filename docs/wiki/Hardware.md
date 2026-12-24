# Hardware

One driver, for the Moates Ostrich protocol, is in: it finds the device, reads, writes, changes the ROM while the engine runs, compares, and chooses banks. It has been tried on the virtual ECU's Ostrich only. There is no common device layer yet; one comes when a device needs another driver. To come: the other devices below, address tracing, the datalog port of an emulator, and the use of an emulator from the window. A device is recognised by its reply to the identify command, never by COM number.

| Device | Link | Notes |
|---|---|---|
| Moates Ostrich 1.0 / 2.0 | Serial, 921600 baud (115200 fallback), 8-bit sum checksum | Bulk read and write, live byte write, verify, eight banks, change of speed. Driver in; to be confirmed on a real unit |
| One ROM with its Ostrich-compatible plugin | Two USB serial ports: control, and a datalog passthrough fixed at 38400 baud | No speed switch, no address trace, bank 0 only. Edits go live at once and are saved to flash 3 s after the last one; a save can stall the datalog stream for up to about a second |
| CobraRTP | Serial, 921600 baud; datalogging on a separate port | Not tried. eCtune asks it for its version as an Ostrich, but sends it changes and uploads in the encrypted form of the commands, which the driver does not have; whether it takes the plain form is to be confirmed on a real unit |

## Moates Ostrich

- **Found by its answer.** The version it reports tells an Ostrich 1.0 from a 2.0. Another Moates device (a Demon, a chip burner) is named, and nothing else is sent to it.
- **Speed.** It is looked for at 921600 baud, then at 115200, where an Ostrich 1.0 can start; there it is asked to change to 921600, and is used at 115200 if it does not.
- **The ROM is in the upper half of a bank.** The emulator's banks are 64 KB, and the ECU's 32 KB socket sees 8000 to FFFF of one. The driver works with the addresses of the ROM file, 0 to 7FFF, and adds the 8000 itself.
- **Vendor.** An Ostrich that is set to another vendor than 0 may take encrypted commands only. The driver tries a small plain read: when the answer is right the Ostrich is used as any other, and when it is not the message says what was tried and to set it back to vendor 0. What a real unit does is to be confirmed.
- **Banks.** What is read and written is the bank the ECU runs from, unless another is selected. The emulator is asked which bank that is before each block, and after any missing or wrong answer the bank is selected again before anything is written, so an emulator that restarted unnoticed does not get a change in the wrong bank. By the maker's sheet the Ostrich 1.0 has the same banks as the 2.0; a device that refuses the question about its bank three times is taken to have none.
- **Reading back is for an engine that is off.** The maker's sheet warns that the command that reads fewer than 256 bytes usually disturbs what the ECU reads at that moment. It does not say so of the command for whole pages, which a whole ROM is read with, and it says that writes do not disturb. Until a real unit shows otherwise, both ways of reading are for an engine that is off.
- **A factory ROM checks itself while it runs** and restarts the ECU when its sum is wrong. On the virtual ECU a changed cell could restart it even with the checksum mended straight after.

The commands, the measurements and what a real unit has to confirm are in the research note [The Moates Ostrich](https://github.com/VIRUXE/honda-rom-editor/blob/main/docs/research/Ostrich.md).

Address tracing (the emulator reporting which ROM addresses the ECU reads) is a stretch goal, to be confirmed on a real Ostrich.

Public protocol references: the Moates hardware protocol sheet, [mstrand/ostrich2](https://github.com/mstrand/ostrich2), [keith-daigle/moates](https://github.com/keith-daigle/moates), [piersfinlayson/one-rom](https://github.com/piersfinlayson/one-rom) and [one-rom-ostrich](https://github.com/piersfinlayson/one-rom-ostrich).
