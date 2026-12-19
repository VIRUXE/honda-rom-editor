# Design principles

Every part of the interface is held to these rules, and a change that touches the interface is checked against the list at the end.

## Tuning comes first

The program is a tuning tool, and tuning decides everything else on this page. What is built next is what a tuner needs next: reading and changing tables and settings, saving a ROM that runs, logging the engine, tuning from the log, working through an emulator. The window is laid out around that work, and nothing a tuner needs to do it is hidden or thinned out to make a page look simpler.

The rest of this page is how that work is presented, not a line of work beside it. The interface must be **accessible**, **modern** and **easy for first-time users** who are not technical, and it must **use what the platform offers** (.NET, WinForms, the newest C#) in place of hand-made substitutes. Each tuning feature is built to these rules as it is made.

## Who it is for

Someone tuning the engine computer of a Honda, from a file read from its chip. Many have done it for years with other programs and expect the tables, the names and the numbers they know. Others are at their first ROM: they may never have seen hexadecimal and may not know what a checksum or a table is. Both are served by the same window. It is made for the work of tuning, explains itself to someone new, and keeps the technical detail one command away.

## Wording

1. Say what a thing means before how it is stored. "How much fuel the engine gets at each engine speed and engine load" comes first; the address comes last.
2. One word per thing, everywhere:

   | In the window | Not |
   |---|---|
   | ROM, ROM file | image, binary, dump |
   | Kind of ROM | definition pack, pack id, platform |
   | Table; setting (a single value) | parameter |
   | Steps (of a row or a column) | breakpoints |
   | Checksum, explained where it first appears as "a self-check built into the ROM" | |
   | Add-on, on or off | patch, applied |
   | Program (that a tune is made on) | base |
   | Changed value | edit, overlay entry |
   | Build the ROM | assemble |

   The names the community uses for tables ("Fuel Map (Low Cam)") stay as they are: tutorials and forums use them. Each gets a description under it.
3. Addresses, hexadecimal, hashes, byte counts of encodings, identifiers and chip names appear only in sections marked technical, which are shown with **View > Technical details** (Ctrl+T) or the button at the foot of a page.
4. A problem says what happened and what to do, in at most three short sentences, and offers the way on as a button. It never shows the system's own message outside the technical details, never says "error", "invalid" or "failed", and never blames the user.
5. Every number has its unit and is rounded for reading: whole numbers from a thousand up, one decimal below. Sizes are written with their unit and a thousands separator ("32,768 bytes", "1 byte"). The cells of a table are the exception, because they are changed as well as read: they have as many decimals, three at most, as tell one step from the next.
6. The interface is in English with fixed number formats: a point as the decimal mark, as the tuning programs and tutorials write table values. A number typed with a comma is understood too.
7. Sentence case. A button names what it does ("Open a file...", "Choose another file..."); three dots only when the command asks for more before acting.
8. The program says what it cannot do yet, where the user would look for it.

## Behaviour

- What is worked on comes first on its page. A table's page starts with its cells, straight under its name; the keys, the description and the ranges stand under them, where they are read once and are not in the way afterwards.
- The next step is always on the screen as a button, with the keyboard focus on it at start. Nothing important is only in a menu.
- Opening a file never changes it. A file that cannot be opened leaves what was open as it was, and the explanation appears above the page.
- A file is recognised by the program; the user is never asked what kind of ROM it is.
- What can go wrong with a file is told apart: missing, a folder, in use, not allowed, empty, too small, too large, the right size but unknown.
- The window remembers where it was, the width of the list, the text size, whether technical details are shown, and the files opened lately.
- A fault in the program is told in the window, which keeps running.

Editing and saving:

- Every change is one step that can be undone, named in the menu. Changes are not confirmed one by one.
- The checksum is corrected when saving, without asking.
- Saving never destroys the file that was opened: the first time a file is replaced, the file as it was is kept next to it as a copy, and that copy is never overwritten. The ROM is written through a temporary file, so that a crash cannot leave half a ROM.
- A file that cannot be written leaves the changes where they are, and the explanation offers saving under another name.
- The program asks only before what cannot be undone, and the button that is safe is the default. There is one such question: whether to save the changes before a ROM is left.

## Accessibility

- **Keyboard.** Every command is reachable without a mouse: access keys on every menu and item, shortcuts for the common ones, Tab through the page, F6 between the list and the page, arrow keys on the divider. The focus is always visible.
- **Screen readers.** The window is made of standard controls, each with a name: text as labels, values as read-only fields named after their row, actions as buttons, notices as groups with their heading as the name, the cells of a table as the cells of a standard grid named after their row and column. Nothing that carries information is only painted: what is drawn over a cell is in its description, and the surface and the graph of a table, which draw what its cells hold, say in words where its smallest and largest values are. What an action did is announced.
- **Contrast.** Text at least 7 : 1 on its background, dimmed and coloured text at least 4.5 : 1, anything that shows a state or the edge of a control at least 3 : 1. The text of a table cell is black on every colour a cell can take, at 7 : 1 or more. A unit test holds the palette to this.
- **Colour is never the only signal.** A state is words, and a symbol beside them; colour comes third.
- **Text size.** View > Larger text enlarges everything up to twice the size, and pages grow taller instead of clipping. Sizes are derived from the font, so display scaling and Windows' own text size carry through.
- **Windows contrast themes.** When the user turns one on, every colour comes from that theme. The program has one look and no theme setting; the system's accessibility setting is not a theme of the program and wins over it.
- **No motion** that the user did not cause.

## Look

- True black, light text, and Honda red as the one accent, used sparingly: the main button of a page and the thin bar of the selected row. Fills of selections and highlighted menu items are neutral grey. Red is never text: it is too faint on black.
- A page is one reading column, no wider than is comfortable to read, starting at the top left.
- Notices stand on a slightly lighter card with a coloured edge and a symbol: information, good, warning, problem.
- Symbols come from the icon font of Windows; they follow the text size and the colour around them. No emoji.
- Standard controls in their current Windows look; laid out in the Visual Studio designer and looking there as they do when the program runs; custom drawing, inside the control so that the designer shows it, only where a standard control cannot do the job: the selection of the list, the cells of a table, which are the standard grid with each cell drawn in the colour of its value, and the surface and the graph of a table.

## What the platform offers, and what is used

See the research note [What .NET 11, WinForms and C# 15 offer](https://github.com/VIRUXE/honda-rom-editor/blob/main/docs/research/Platform-features.md) for what was checked on the installed SDK and why each thing is or is not used.

## Checklist for a change to the interface

- [ ] Does it serve the work of tuning, with everything a tuner needs for the task on the page?
- [ ] Can it be done with the keyboard alone, and is the focus visible at each step?
- [ ] Does every new control have a name a screen reader can read, and is every new piece of information in a control and not only painted?
- [ ] Is every new string in the window's words, with technical detail in a technical section?
- [ ] Does every new problem say what happened and what to do, with a button for the way on?
- [ ] Do new colours come from `DarkTheme`, with their pairs added to the contrast test?
- [ ] Are all sizes derived from the font or scaled from 96 dpi, with no fixed pixel positions?
- [ ] Is it right at twice the text size (`HRE.Shots --zoom=2`)?
- [ ] Are the wording, the names and the roles covered by tests, and the pictures in `docs/assets` retaken?

Some things can only be judged by a person at the machine and are checked before a release: reading the window with Narrator, a display at 150 % scaling, a Windows contrast theme, and Windows' text size setting.
