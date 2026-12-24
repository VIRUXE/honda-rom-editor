# The Moates Ostrich

What the emulator driver sends to a Moates Ostrich and what comes back, for [#23](https://github.com/VIRUXE/honda-rom-editor/issues/23): the commands byte by byte, where a 32 KB Honda ROM lies in the emulator's memory, how the speed is settled, and what a change written while the engine runs does to the ECU.

**No real Ostrich was used.** The commands are from published sources; everything measured was measured on the Ostrich that [hondaecu-cli](https://github.com/VIRUXE/hondaecu-cli) models in the virtual ECU's ROM socket. What a real one has to confirm is listed at the end.

## Sources

- The Moates hardware protocol sheet, version 19, "the sheet" below. A copy is in [mstrand/ostrich2](https://github.com/mstrand/ostrich2), `docs/Moates Hardware Protocols v19.xls`. It has one page for the Ostrich and one for the Ostrich 2.0, and one for the Demon, another Moates emulator with most of the same commands.
- [mstrand/ostrich2](https://github.com/mstrand/ostrich2), a client for the Ostrich 2.0.
- [keith-daigle/moates](https://github.com/keith-daigle/moates), a client for both.
- [piersfinlayson/one-rom-ostrich](https://github.com/piersfinlayson/one-rom-ostrich), a device that answers as an Ostrich 2.0.
- eCtune 1.3 as [CobraRTP publishes it](https://cobrartp.com/downloads/), read in a decompiled copy: what a tuning program in use sends to these devices, and what it expects back.
- The emulator's own page, [MOATES_PROTOCOL.md](https://github.com/VIRUXE/hondaecu-cli/blob/main/docs/MOATES_PROTOCOL.md).

## The commands

Every command but the version ends in a check: the sum of the bytes before it, modulo 256. A read is answered with the bytes and their sum. A command that changes something is answered `O` (`4F`), and one that is not carried out `?` (`3F`): a wrong sum, a bank that is not there, a command the device does not know.

| Command | Bytes, without the sum | Answer |
|---|---|---|
| Version | `56 56`, and no sum | Three bytes: major, minor, `4F` |
| Serial number | `4E 53` | Vendor, eight bytes of serial number, sum |
| Read 1 to 255 bytes | `52 n hh ll` | n bytes, sum |
| Write 1 to 255 bytes | `57 n hh ll`, then n bytes | `4F` |
| Read n pages of 256 | `5A 52 n mm hh` | n x 256 bytes, sum |
| Write n pages of 256 | `5A 57 n mm hh`, then n x 256 bytes | `4F` |
| Which bank does the ECU run from | `42 45 52` | One byte, 0 to 8 |
| Which bank is read and written | `42 52 52` | One byte, 0 to 7, or 8 after bank 8 was selected |
| Read and write in bank b | `42 52 b` | `4F` |
| Run the ECU from bank b | `42 45 b` | `4F` |
| Start with bank b at power-on, and perhaps run from it at once (see [Banks](#banks)) | `42 53 b` | `4F` |
| Change to 921600 baud | `53 00` | `4F`, still at the old speed |

- **The version tells the devices apart.** The driver takes any reply with `O` as the third byte for an Ostrich, and only the name depends on the major number, so a wrong number costs a wrong name and nothing else. Where each value comes from:

  | Reply | Taken as | Source |
  |---|---|---|
  | Major 10 (`0A`), third byte `O` | Ostrich 1.0 | The sheet: "x is typically 10 for Ostrich", and it writes a version as "10.12.O" |
  | Major 20 (`14`), third byte `O` | Ostrich 2.0 | keith-daigle/moates, and eCtune, which asks for "Ostrich 2:20.04 or higher". The sheet's own 2.0 page repeats "typically 10", and One ROM, which answers `14 09 4F`, notes its reply as "Unverified. Real units may reply 10 07 'O' instead" |
  | Third byte `D` | Demon | The sheet's Demon page |
  | Major 11 | Demon | eCtune only, for what it calls an old Demon |
  | Major 5 | Chip burner | The sheet: "5 for BURN1" |

  A Demon and a chip burner are named and sent nothing more.
- **The vendor byte may stand in the way, so it is tried.** The sheet gives `52`, `57`, `5A 52` and `5A 57` a second, longer form "when crypted", on its Ostrich pages too, and does not say there when it applies. Its Demon page does, for the Demon: "Vendor ID byte selection will determine encryption method, no encryption for ID=0". No source says so of an Ostrich, nor with what vendor one is sold. eCtune can set the vendor of an Ostrich to 1 and back to 0.

  When the vendor is not 0, the driver reads one page in the plain form (`5A 52 01 00 80`, the first 256 bytes of the ROM) before it goes on. That changes nothing in the device, not even the bank, is 257 bytes to receive, and is not the command the sheet calls disruptive. If the bytes and their sum are right, the Ostrich is used as any other and its vendor stays in what the driver says of it. If not, the device is found again and the read is tried once more. After two bad answers opening it ends with a message that names the vendor, says that a plain read was tried twice and what became of it (not answered, refused, answered in part, or with bytes that do not add up), and says to set the vendor back to 0. A device that waits for the longer form gives no answer; that takes about 5 s to find out. The driver does not know the encrypted forms.

  The read shows that plain reads are taken, not that plain writes are. By the sheet both have the longer form in the same case. A device that waited for the longer form of a write would not answer the plain one, and the driver would report that. On a Demon a change of vendor wipes the memory, by the sheet; its Ostrich pages do not say so of an Ostrich.
- **The serial number has a trap.** When the vendor and the serial number are all zero, keith-daigle/moates saw the sum of the request (`A1`) in place of the reply's. Both are taken.
- **Blocks are 4 KB.** One command can carry 64 KB, but the sheet says speed is only gained up to about 4 KB, "n=16".
- **A small change is one command.** Fewer than 256 bytes go in a single `57`, wherever they start, so a change is taken whole or not at all.
- **A refusal looks like the start of a block.** `3F` in place of 4 KB is one byte, and `3F` is also a byte a ROM can hold. After a first byte of `3F` the driver waits 0.2 s for a second: when none comes it is a refusal, otherwise the block is read as any other.
- **Reading is not free.** The sheet says of `52` that it is "usually disruptive to the emulation", and of the writes that they are "non-disruptive to target device operation". It says neither of `5A 52`, which whole pages are read with. A ROM should be read and compared with the engine off until a real unit shows otherwise.

The sheet's encrypted forms, the commands that change the vendor or the serial number, and the address trace are not used.

## Where the ROM is

The memory is 512 KB in eight banks of 64 KB, and an address in a command is an address in one bank. The socket of a 27C256 has no line for the sixteenth address bit, and sees the upper half of the bank; the sheet puts a 32 KB file at 8000 to FFFF.

**ROM address `a` is address `8000 + a` in the bank.** The fuel cell at ROM `7051` is written with `57 01 F0 51`. The driver takes ROM addresses only and adds the `8000` itself, so nothing can be written where the ECU does not read. On One ROM with a 27C256 image the same address works too: its program drops the bits the chip does not have.

The byte `mm` of the page commands is the address above 64 KB. It counts only when bank 8, "all banks as one", is selected. The driver never selects it and sends zero.

## Banks

There are three settings: the bank commands read and write (0 again at power-on), the bank the ECU runs from, and the bank it runs from after power-on. The last is kept in a memory the sheet warns will wear out.

When the first two differ, a change is answered `O` and never reaches the engine. Another program can have left them so; a lost command or a restart of the device can make them so. This is how the driver keeps them together:

- **When it opens the device** it asks which bank the ECU runs from (`42 45 52`) and selects that one for reading and writing (`42 52 b`).
- **When it has the ECU run from another bank** (`42 45 b`) it asks again which one that is, and reading and writing follow what the device says.
- **Before each block that is read or written**, 4 KB at most, it asks which bank that will go to (`42 52 52`). When it is not the bank it should be, the driver asks for the running bank and selects the right one again before it sends the block. At the start of every read, write or comparison it asks for the running bank too.
- **After any missing or wrong answer** it asks for the running bank and selects the bank for reading and writing again, before the next command is sent. If either is not answered well, that command is not sent. So a write is never called good after the selection before it was lost.
- **It says only what the device said.** While a change of the running bank has no answer, `RunningBank` is null, and it is asked for before the next command.

The bank selected again is the one the driver was working in. After a restart that need not be the bank the ECU runs from: the device is back at its start bank, and `RunningBank` and `SelectedBank` then differ. The driver does not move the ECU, or the writes, to another bank by itself.

**A restart need not make any answer go wrong.** If the device restarts between two commands and the port stays open, reading and writing are back at bank 0 and nothing says so. Without the question before each block, the next write would go to bank 0 and be called good, and a comparison would be made with the wrong bank. The running bank is asked for as well because bank 0 is also the bank most work is done in: there a restart does not show in the first answer, but it can have put the ECU on another bank. What is left is a restart in the moment between the question and the block.

The question is asked before each block and not once for a whole ROM: a restart after the first block would otherwise send the rest over whatever bank 0 holds, and a comparison afterwards would find the damage and not undo it. What that costs is under [Tried on the virtual ECU](#tried-on-the-virtual-ecu). A question that goes wrong does not end the transfer, since it changes nothing: the device is found again and the block is sent. So a device that does not know this question still works, 0.7 s slower for each block. The sheet has it on both its Ostrich pages, and One ROM answers it.

**What `42 53 b` does at once is not clear.** The sheet: "Select which bank to emulate from and make it persistent upon power cycle". That can mean the start bank only, or the running bank as well. mstrand/ostrich2 sends it in place of `42 45 b` for a lasting change, which fits the second; the virtual ECU and its page take the first. The driver asks for the running bank after it and goes by the answer: if the ECU runs from the new bank, reads and writes that went to the running bank follow.

**The sheet gives the Ostrich 1.0 the same banks as the 2.0.** The driver therefore does not decide by the version. A device with bank 0 only, as One ROM is, answers the question, and refuses the others itself. A device with no banks is taken to be one that answers `?` to the question about its running bank, as to a command it does not know; choosing a bank is then refused without sending anything, and nothing is asked before a block. No source says that there is such an Ostrich, or what one would answer.

**One `?` is not enough for that**, because a question damaged on the way gets the same answer. While it opens the device the driver asks up to three times, each time after it has let the line go silent and has found the device again by its version. Three refusals mean no banks. One good answer means banks. Anything else (silence, a bank above 8, or these mixed with refusals) opens nothing and is reported. A device with no banks takes 1.3 s longer to open for it.

## The speed

An Ostrich 1.0 starts at 115200 baud and can be told to change to 921600; with firmware 10.12 it is always at 921600. The sheet has no speed command on the 2.0 page, and the clients open a 2.0 at 921600. The change is forgotten at power-off.

On a serial port the driver opens the port at 921600 and asks for the version. If no Ostrich answers, it opens the port at 115200 and asks again; only when an Ostrich answers there does it send `53 00 53`, and opens the port at 921600 once more. A device that refuses is used at 115200.

A port has to be closed and opened again for each change, up to three times, and Windows may not have released it: the [.NET documentation](https://learn.microsoft.com/dotnet/api/system.io.ports.serialport.close) advises waiting between the two, "as the port may not be closed instantly". The driver tries five times, 0.1 s apart, and then reports that the port did not open again. **The Ostrich can be left at 921600 baud then**, or when its answer to `53 00 53` is lost. That does no harm to the next attempt, which starts at 921600; a program that looks at 115200 only will not find the device until it has lost its power.

A TCP connection has no speed, so there is nothing to change and the command is not sent. That is why the speed is not part of a link: the caller hands over either a link that is open, or a function that opens a port at a given speed.

## When an answer goes wrong

A device that got part of a command waits for the rest and takes the next command for it. The virtual ECU's Ostrich and One ROM both give up after half a second of silence. The sheet gives no such time. After any missing or wrong answer the driver waits for 0.6 s of silence, asks for the version, twice at most, and sets the banks right (see [Banks](#banks)); only then does it send the next command. It does not repeat the command that went wrong by itself, except the questions: which bank, and the plain read on a device with a vendor.

## Tried on the virtual ECU

The factory P28 ROM `37820-P28-L50.bin`, and the ROM the P28-230 project builds with the HRE stream routine, which logs the injector time while the Ostrich is written to.

- **Identify**: version `14 04 4F`, serial number `45 4D 55 4C 41 54 45 44`.
- **The address**: 32 KB read from ROM address 0 are the ROM file byte for byte.
- **Bank 1** was filled with the ROM inverted and read back equal; three bytes changed in it were found by the comparison, with the first address; bank 0 was as before.
- **Time**: 32 KB are read in 1 ms and written in 1 ms, one byte is read in 0.05 ms. This is a socket on one computer and says nothing about a real device: at 921600 baud 32 KB are 0.36 s on the line, and at 115200 2.8 s.
- **A command cut short**: with the first four bytes of a 16-byte write already sent, the driver finds the device. The same in the middle of a session swallows the question about the bank, and the read after it is made all the same, about 2.7 s late.
- **A restart nobody noticed**: the virtual ECU's Ostrich cannot restart by itself, so its two banks were set back to 0 by commands sent past the driver. The next write is in bank 2, where it was meant to go, bank 0 is as before, and the driver says that the ECU runs from bank 0. A comparison after another such restart is made with bank 2.
- **What asking for the bank costs**: a question takes 0.03 ms. A change of one byte goes from 0.04 ms to 0.10 ms with its two questions, and 32 KB from 0.5 ms to 0.8 ms with nine (medians of 1,000 and of 300). Asked only once, at the start, 32 KB would take about 0.6 ms. On a real device the line and the USB adapter decide: with the "10-20 mS at the most" the sheet gives for an answer, a small change takes up to 40 ms longer and 32 KB up to 0.18 s longer. That is an estimate, not a measurement.
- **A vendor**: set to vendor 1, the virtual ECU's Ostrich goes on answering plain commands, and the driver uses it. That is how it was written and says nothing about a real one.
- **A damaged question on opening**: with the sum of the first question about the bank changed on the way, the driver still knows the device has banks.
- **A lost selection**: the ECU is put on bank 2 and the command that has writes go there too is dropped on the way. The next write is in bank 2, and bank 0 is as before. Before the driver selected the bank again, that write was in bank 0 and was called good.
- **A refused read**: a request for 4 KB with a wrong sum is known to be refused after 0.22 s.
- **A cell changed at idle**: 800 rpm, 35 kPa, fuel cell `7051` up by `20`. The injector time in the log goes from 716 or 717 to between 818 and 823 (means of 50 frames, four runs, half a second after the write).

### Mending the checksum afterwards is not enough

The factory program adds up its ROM in passes, all the time, and restarts when a pass does not come to zero. A pass that is under way when a cell changes has added the old cell and then adds the new checksum byte at the end of the ROM. It comes out wrong although the ROM is right.

Changes of cell `7051` by `20` and back, every 0.5 to 1.2 s for 55 s, on the same ROM. A restart shows as the stream of frames stopping.

| How the sum was kept | Changes | Restarts |
|---|---|---|
| Not at all, one change | 1 | 10, the first after 2.7 s |
| The byte at `7FFF`, in a second command straight after | 186 (three runs) | 20 |
| Cell `7058` in the same command, seven bytes away | 127 (two runs) | 0 |

About one change in nine restarted the ECU in the second case. That fits: `7051` to `7FFF` is 12 % of the ROM, the chance that a pass is between the two. Putting both in one command does not help when they are far apart, because the pass still takes its time from one to the other.

So a program that edits a running factory ROM needs a byte near the change to take up the difference, or a ROM whose self-check is off. The driver writes what it is given; this is for the emulator session ([#122](https://github.com/VIRUXE/honda-rom-editor/issues/122)) to settle.

## How to see it again

```
hondaecu-cli serve 37820-P28-L50.bin --ostrich-tcp 5555 --line 5556 --control 5557
hondaecu-cli moates --tcp 5555 id
hondaecu-cli moates --tcp 5555 read -o top.bin --start 0x8000 --length 32768
dotnet test tests/HRE.Tests --filter "FullyQualifiedName~Ostrich" --logger "console;verbosity=detailed"
```

`top.bin` is then the ROM file. The tests in `OstrichVirtualEcuTests` do the rest and print the times and the injector values; they need the workspace described on the wiki page [Testing without hardware](https://github.com/VIRUXE/honda-rom-editor/wiki/Testing-without-hardware). For the restarts, start a stream (`C3`) on the serial socket of the stream ROM, write `7051` and `7FFF` through the Ostrich again and again at uneven intervals, and watch for the frames to stop.

## To be confirmed on a real unit

For [#39](https://github.com/VIRUXE/honda-rom-editor/issues/39):

- Everything above on an Ostrich 1.0 and on a 2.0, and what an Ostrich 1.0 with old firmware answers to the bank commands: whether there is one without banks, and whether it then answers `?` or nothing. One that answers nothing is not opened today.
- The version replies: what an Ostrich 2.0 answers, 20 or 10 as the major number, and whether there are Demons that answer 11.
- The vendor byte: what an Ostrich reports as it is sold, and whether one with another vendor than 0 answers plain reads and writes. The driver now finds out about reads by itself: it opens such a device when it answers a plain read, and says so when it does not. What has to be seen is which of the two happens, and, when it opens, that a write arrives.
- Whether `42 53 b` also changes the bank the ECU runs from at once.
- Whether the device can restart with its port still open, and what the three bank settings are then. The sheet says that the read and write bank is 0 again. The driver now asks before each block, so a write does not depend on the answer; what is open is whether it happens, and what the ECU runs from afterwards.
- How long the questions about the bank take over USB, for a small change and for a whole ROM.
- The change of speed. It was tried on scripts only: there was no serial port at hand, and closing a port and opening it again straight away at another speed is not tried on a USB adapter either.
- How long the device waits for the rest of a command. If it is longer than 0.6 s, finding it again takes more tries than the driver makes.
- Whether reading, with either command, disturbs a running ECU.
- Whether a small write that crosses a page is taken as one, and what the ECU reads at the moment of a write.
- What a 28-pin socket sees when the ECU runs from bank 8. The driver takes it to be bank 0, as the virtual ECU does.
