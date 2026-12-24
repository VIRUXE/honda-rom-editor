# Application

The editor is one window: a menu bar, a list of what the open ROM holds, a page for what is selected, and a status bar. A table's page is its cells, with two pictures of the table beside them, a surface and a graph, and what is said of the table under them. What is changed can be undone step by step and is saved with the checksum corrected. It is built to the [[Design principles]]: usable with the keyboard alone and with a screen reader, in plain words, with the technical detail one command away.

![The main window with a fuel map selected: its cells first, in colours from blue for the smallest value to red for the largest; beside them the table as a surface and as a graph; under them the keys, what the table is and how to read it](https://raw.githubusercontent.com/VIRUXE/honda-rom-editor/main/docs/assets/shell.png)

Run it with `dotnet run --project src/HRE.App`, or start `HondaRomEditor.exe`. A ROM file or a tune given on the command line is opened.

> Early version. It opens ROM files and tunes, lets you change their tables and settings, saves ROM files with the checksum corrected, and builds the ROM of a tune for the ECU you pick. It cannot log the engine or work with an emulator yet.

## Starting

![The start page: a button to open a file and one to start a new tune, the note about this early version, what a ROM is, which ROMs can be opened](https://raw.githubusercontent.com/VIRUXE/honda-rom-editor/main/docs/assets/start.png)

With no file open the page has the whole window. It offers, top to bottom: the button **Open a file...**, which has the keyboard focus, and beside it **Start a new tune**; the files opened lately; what this version cannot do yet; what a ROM is; and the kinds of ROM this version can open.

## Opening a file

A tune (a `.hre` file) opens like a ROM, and the window then works on the tune; see [Tunes](#tunes). Three ways lead to the same thing: **File > Open...** (Ctrl+O) or the button on the start page; dropping a file anywhere on the window; **File > Recent files** or the list on the start page.

The program finds out by itself what kind of file it is, and what kind of ROM (see [[Supported ROMs]]). It is never asked of the user.

A file that is not opened leaves the window as it was and is explained above the page, with a button for the way on:

| What is wrong | What the window says |
|---|---|
| The file is gone | "... is no longer there. It may have been moved, renamed or deleted." It is also taken off the recent files |
| It is a folder | "... is a folder, not a file. Choose the ROM file inside it." |
| Another program holds it | "Another program is using ... Close it there, then try again." |
| Windows refuses | "Windows did not let this program read ..." |
| It is empty | "... is empty. The copy, the download or the read from the chip did not finish." |
| It is smaller than a ROM | "... is too small to be a ROM", with both sizes |
| It is far larger than a ROM | "... is too large to be a ROM". Such a file is not read at all |
| The right size, but no known ROM | "This version does not know the ROM in ...", with a link to the list of ROMs that open. The file's SHA-256 is in the technical details, for a report |

Opening never changes the file. When the ROM that is open has changes that are not saved, the program first asks what to do with them (see [Saving](#saving)); a file that would not open anyway is explained without that question. Opening the ROM that is already open asks the same, and when the changes are saved, the file is read after they are written: the window shows the ROM with them.

## The list

**Overview** comes first, then **Notes**; under them the groups (Fuel, Ignition) with their tables and settings, in the order the description of the ROM gives them. The groups are always open. Pointing at an entry shows what it is.

| Selected | The page shows |
|---|---|
| Overview | What kind of ROM the file was recognised as; whether its checksum is correct, with what a checksum is; its size; what it holds, group by group; its add-ons and whether each is on; the first line of the notes; and **Make a tune from this ROM**, or why a tune cannot be made from it yet |
| Tune from this ROM | In the list once **File > Make a tune from this ROM** was used: what of the ROM carries over to a tune and what does not, with **Start the tune**. See [Tunes](#tunes) |
| Notes | What you wrote about this tune, in a field to write in: see [Notes](#notes) |
| A group | Its tables and settings, each with its description |
| A table | Its cells, to read and to change, straight under its name. Beside them, or under them in a narrow window, the table as a surface and as a graph. Under them: the keys that work in the cells; what the table is, in a sentence; what its rows and columns stand for, how many steps each has and from where to where they run; the range of its values; whether the engine computer uses it with VTEC on or off |
| A setting | Its value in a field, to read and to change, with its unit beside it. Under it: the keys that work in the field; what the setting is; from where to where it can be set, and in which steps. A value the ROM's description marks as fixed is shown, not offered for change |

## The cells of a table

A table's page starts with its cells, and they take the keyboard focus when the page is reached with F6: one row for each step of the rows (engine speed, for the fuel and ignition maps), one column for each step of the columns (engine load). The steps are written along the top and down the left side. Each cell has a colour between blue, for the smallest value of the table, and red, for the largest, so that the shape of a table shows at a glance; the number is always there too.

| To | Do |
|---|---|
| Move | Arrow keys; Home and End within a row; Ctrl+Home and Ctrl+End to the first and the last cell. Or click a cell |
| Select more cells | Hold Shift while moving, or drag with the mouse. Ctrl+A selects all. Ctrl with a click adds single cells |
| Change the selected cells | Type a number and press Enter. Esc leaves them as they were. F2 changes the number that is there |
| Raise or lower them | + and -. Each press is one step, the smallest change the cell can take |
| Raise or lower them more | Page Up and Page Down. Each press is the larger step of the table: one degree in an ignition table, two percent of each cell in a fuel table and the others. A cell always moves at least one step |
| Set them, add to them or change them by a percentage | **Edit > Change selected cells...** (Ctrl+E). Choose one of the three ways, type the amount and press Enter. A negative amount takes away; a percentage may have decimals. The window opens on a percentage for fuel and on an amount for ignition |
| Fill the cells between two ends in a straight line | Set the two ends, select from one to the other, then **Edit > Interpolate** (Ctrl+I). A block is filled from its four corners; a row or a column from its two ends. **Edit > Interpolate along the rows** and **along the columns** fill each selected row, or column, between its own first and last selected cell |
| Even out cells that stand out from their neighbours | Select the cells around the bump, a few cells wider than the bump itself, then **Edit > Smooth...** (Ctrl+M). Choose the selected cells or the whole table, the cells all around each one or along the rows only, and a threshold under which a cell is left alone, then press Enter |
| Copy and paste | Ctrl+C and Ctrl+V. What is copied is text, one line per row with tabs between values, so it goes to and from a spreadsheet. One copied number is pasted into every selected cell; a block is laid down from the top left selected cell |
| See all of these | The right mouse button, or the menu key, on the cells. A right click on a cell outside the selection selects that cell first |

A number may be typed with a point or with a comma as its decimal mark. It is stored as the nearest value the cell can hold; a number that is too large or too small becomes the largest or the smallest the cell can hold, and the line under the cells says so. That line says what the last action did.

A change of many cells at once says what it came to after each cell was rounded to what it can hold, when that differs from what was asked: "Changed 12 cells by +4 percent. After rounding to what a cell holds, they changed by +3.6 to +4.4 percent." Cells that could not go as far as asked are counted: "2 cells stopped at the end of what they can hold." A percentage is of the size of each value, so plus raises a negative value too.

Interpolation spaces the cells evenly, as they are drawn: 20 and, five cells further, 30 make 22, 24, 26 and 28 between them. The ends keep their values. Each cell between is stored as the nearest value it can hold, and the whole fill is one step for undo. With fewer than three cells in a line there is nothing between the ends to fill, and the line under the cells says so.

Smoothing pulls a cell that stands out halfway towards what its neighbours say it should be: the middle of each pair of cells on opposite sides of it, beside it, above and below it, and across its corners (beside it only, along the rows). A cell at 62 among cells at 50 becomes 56; smooth again to bring it nearer. A cell on a straight line or an even slope is left as it is, so only bumps move. The cells around the selection are read but not changed. A corner of the table, or along the rows the first and the last column, has no cells on both sides and keeps its value. The threshold is in percent for fuel, in degrees for ignition and in lambda for a lambda table: with 3 percent, a cell less than 3 percent from its neighbours is left alone. The window remembers the neighbours and the threshold of each kind for next time, but always opens on the selected cells, as smoothing the whole table also changes cells that were right. The smoothing is one step for undo.

A fuel table of the factory programs can be read three ways, chosen above its cells: **Stored value**, the number the ROM keeps; **Injector time (ms)**, how long the injectors stay open each time; and **Duty cycle (%)**, how much of each engine cycle they are open. The engine gets the same fuel in all three. Injector time is the stored value turned into milliseconds the way the program does it, for a warm engine with every correction at 1, plus the dead time of the injectors at 14 volts, read from **Injector Dead Time**. Duty cycle is that time over the length of an engine cycle at the engine speed of the row: an injector opens once every two turns of the crank. In the duty cycle view a triangle in the top left corner marks the cells over 85 percent, where the injectors are near the end of what they can deliver; a screen reader says so with the cell. Every change works in each view: a time or a duty typed in is stored as the cell that gives it, and the graph and the surface show the same view. The choice stays for the next fuel table until it is changed.

While a number is being typed, + and - are part of the number. To type a negative number, press F2 first.

Cells are written with as many decimals as tell one step from the next: a table that moves in steps of 0.25 shows two.

The page follows the table: the range under **How to read it** is that of the cells as they are now. A screen reader reads a cell as its place and its value ("RPM 3000, MAP kPa 75: 33.5").

The grid can also show where the engine is running, by framing the cells around that point, and how many logged readings fell in each cell. Both wait for the datalogger.

## The surface and the graph

Two pictures of the table stand beside its cells, where a change to a cell shows in them at once. In a window too narrow for that they stand under the cells. They hold nothing of their own: they draw the cells, mark the cell the keyboard is on, and change cells through the grid, so every change made in a picture is the same step, undone the same way, as one made in the cells.

**The surface** is the whole table seen from above and to one side. Each cell is a corner of it, as high as its value and in the colour it has in the cells; the first row is at the back and the first column on the left, as if the cells were laid flat. The two sides at the front carry the steps they run between, and the upright at the left the smallest and the largest value. The cell the keyboard is on is marked with a dot, and so are the selected cells.

| To | Do |
|---|---|
| Turn and tilt it | Drag it with the mouse, or press the arrow keys. It is never seen from underneath |
| Go back to the view it starts with | Home |
| Move to a cell | Click its corner |

**The graph** shows one column of the table as a line, with a point for each row: the column of the cell the keyboard is on, named above the line. The other columns are drawn faintly behind it, to compare it with. The points are spaced evenly, as the cells are, and each has the colour of its cell; the value of the cell the keyboard is on is written beside its point. A table of a single row is drawn as its one line, along its columns.

| To | Do |
|---|---|
| Change a cell | Drag its point up or down. While it is dragged the point shows the value it will be stored as, and the number beside it follows. Esc lets go without a change |
| Change several cells together | Select them in the cells, then drag the point of one of them: the others move by the same amount |
| Raise or lower the cell a step | The up and down arrow keys |
| Move along the line | The left and right arrow keys, or click a point |
| Go to the next column | Ctrl with the left and right arrow keys, or click a point of another line |
| Change, interpolate, smooth, copy or paste the selected cells | The right mouse button, or the menu key: the same menu as in the cells, in the surface too. A right click on a point outside the selection selects that point first |

A point cannot be dragged past what its cell can hold. A drag is one step for undo, however many cells it moved.

A screen reader reads each picture by its name ("Graph of Fuel Map (Low Cam)") and what it shows in words: where the smallest and the largest values are, and the cell the keyboard is on. The values themselves are read in the cells.

## A setting

A setting is a single value, such as a rev limit. Its page starts with the value in a field, which takes the keyboard focus when the page is reached with F6.

| To | Do |
|---|---|
| Set it | Type a number and press Enter, or leave the field. Emptying the field leaves the value as it was |
| Raise or lower it | The up and down arrow keys, or the two small buttons in the field. Each press is one step, the smallest change the setting can take |

As in a table, a point or a comma may be typed as the decimal mark, the number is stored as the nearest step, and a number outside what the setting can be becomes the nearest it can be; the line under the field says so. A screen reader reads the field as the name of the setting, its value, and the smallest and largest it can be.

## Notes

**Notes** in the list, or **View > Notes** (Ctrl+Shift+N), opens a page to write down what the tune is for: the car, the parts fitted, what was changed and why, with the date. Enter starts a new line and Tab leaves the field. The notes count as a change: the title bar says "(changes not saved)" and saving saves them with the ROM. Ctrl+Z in the field takes back the last typing; the notes are not steps of **Edit > Undo**.

Example: "B16A2, 310 cc injectors, 3 bar MAP sensor, 0.5 bar boost. 12 March: raised rev limit to 8400. 20 March: 2 degrees less ignition above 6000 rpm after knock on the dyno."

Where the notes are kept:

- Normally at the end of the ROM file, after the ROM. A chip programmer writes the first 32 KB, as much as the chip holds, so the notes never reach the chip, and the engine computer never sees them. The ROM is not changed by them: its checksum and the way it is recognised are the same with or without notes.
- Some programmers complain about a file longer than the chip. For those, tick **Keep the notes in a separate file beside the ROM file** on the notes page: from the next save the ROM file holds the ROM alone, and the notes go in a text file beside it with `.notes.txt` added to the name (`tune.bin.notes.txt`), which Notepad opens. The choice is remembered for every file.
- When a file is opened, its notes are read from the end of the ROM file, or, when it has none there, from the file beside it. When notes read from the file beside are saved into the ROM file, or are all deleted, the file beside is removed, so that it cannot bring old notes back.

How the notes are stored at the end of the file: the text in UTF-8, then its length in bytes as a 32-bit number with the low byte first, then the eight letters `HRENOTES`. A file that does not end that way has no notes, and all of it is the ROM. The notes hold up to 32,000 characters.

## Undo and redo

Every change is one step: typing a value into one cell or into fifty, a press of + or - or of Page Up or Page Down, a change from the change window, a paste, a new value of a setting. **Edit > Undo** (Ctrl+Z) takes the last step back and **Edit > Redo** (Ctrl+Y) makes it again; both name the step in the menu ("Undo Change Fuel Map (Low Cam)"). The steps go back to the moment the file was opened, and saving does not end them. What the command did is written on the line under the cells or the field.

While a number is being typed into a cell, or in the notes, Ctrl+Z takes back the typing, not the last step.

## Saving

**File > Save** (Ctrl+S) writes the ROM to its file. **File > Save as...** (Ctrl+Shift+S) asks for a name, writes the ROM there, and goes on working in that file; the first file stays as it is.

- The checksum is corrected on the way, without asking. A file that was opened with a wrong checksum has a correct one after a save.
- The first time the program replaces a file, it keeps the file as it was next to it, under the same name with `.bak` added (`tune.bin.bak`), and says so above the page. That copy is made once and never overwritten: it stays the file as it was before this program first changed it. To go back to it, rename it.
- The ROM is written to a temporary file that then takes the place of the ROM file in one step, so a crash or a power cut cannot leave half a ROM.
- What is being typed into a cell or a field is taken as typed and saved with the rest.
- The notes are saved too: after the ROM in the same file, or in a file beside it. See [Notes](#notes).

While there are changes that are not saved, the title bar says "(changes not saved)" after the name of the file and the status bar says "Changes not saved".

A tune is saved the same way, to its `.hre` file, with the kept copy named `<name>.hre.bak`; a new tune asks for a name. The checksum does not come into it: a tune holds no ROM. **File > Export ROM...** (Ctrl+Shift+E) writes the ROM of the open tune, built for the ECU picked and with its checksum corrected, to a `.bin` file; a file that is there is replaced and no copy is kept, because the file dialog asked. See [[Tunes]].

A file that cannot be written is explained above the page, with the button **Save as...**; the changes stay in the window:

| What is wrong | What the window says |
|---|---|
| Another program holds the file | "Another program is using ... Close the file there and save again, or save under another name." |
| Windows refuses: the file is read-only, or the folder cannot be written to | "Windows did not let this program write ..." |
| The name is not one Windows accepts | "That is not a file name Windows accepts" |
| Anything else | "... could not be saved", with what Windows said in the technical details |

Closing the file, opening another one and closing the window ask first when there are changes that are not saved: "Save the changes to ...?", with **Save**, **Don't save** and **Cancel**. Enter saves, Esc goes back to the ROM. When the save does not go through, the ROM stays open. This is the only question the program asks.

## Tunes

A tune is the changes you made, kept apart from the ECU it will run in, in a `.hre` file. **File > New tune** (Ctrl+N), or **Start a new tune** on the start page, starts one; **File > Open...** opens one; **File > Make a tune from this ROM** (Ctrl+Shift+T) shows what of the open ROM carries over to a tune, and starts one from it. While a tune is open, a bar under the menu shows the file name and the ECU list (Alt+U), with whether the tune fits the ECU picked, in words, a symbol and a colour. The list has **Features** besides the tables, and **Notes** once the ROM is built, and **File > Export ROM...** (Ctrl+Shift+E) writes the ROM built for the ECU picked. How a tune is kept, what each state means and what is not in yet is on the page [[Tunes]].

## Technical details

**View > Technical details** (Ctrl+T), or the button at the foot of a page, shows on every page what only matters to someone working on the bytes: the full path, the SHA-256, the identifier of the ROM's description, the platform, the checksum rule, addresses, cell widths, scaling and how the steps of rows and columns are stored. The choice is remembered.

Every value on a page is a field that can be reached with Tab, selected and copied.

## Text size

**View > Larger text** (Ctrl++), **Smaller text** (Ctrl+-) and **Normal text size** (Ctrl+0) set the size of all text, from the normal size up to twice that. The list widens with it and pages grow taller. The choice is remembered.

## Keyboard

| Key | Does |
|---|---|
| Alt, then the underlined letter | Opens a menu; every command has a letter |
| Ctrl+O, Ctrl+W | Open a file, close it |
| Ctrl+N | New tune |
| Ctrl+Shift+T | Make a tune from the ROM that is open: shows what carries over first |
| Ctrl+S, Ctrl+Shift+S | Save; save as another file |
| Ctrl+Shift+E | Export the ROM of the open tune |
| Alt+U | Moves to the ECU list of an open tune |
| Ctrl+Z, Ctrl+Y | Undo, redo |
| Ctrl+E | Change the selected cells of a table: set, add or percent |
| F6, Shift+F6 | Moves between the list and the page; with a tune open, the ECU list too |
| Tab, Shift+Tab | Moves through the cells, the pictures, the fields and the buttons of the page, and to the divider, which the arrow keys move |
| Page Up, Page Down, Ctrl+Home, Ctrl+End | Scroll the page. In the cells of a table Page Up and Page Down raise and lower the selected cells by the larger step, and Ctrl+Home and Ctrl+End move between cells |
| Arrow keys, Shift, a number, Enter, Esc, F2, +, -, Page Up, Page Down, Ctrl+A, Ctrl+C, Ctrl+V, Ctrl+E, Ctrl+I, Ctrl+M | In the cells of a table: see [The cells of a table](#the-cells-of-a-table) |
| Arrow keys, Home | In the surface of a table: turn and tilt it, and bring back the view it starts with |
| Arrow keys, Ctrl with left and right, Esc | In the graph of a table: see [The surface and the graph](#the-surface-and-the-graph) |
| A number, Enter, the up and down arrow keys | In the field of a setting: see [A setting](#a-setting) |
| Ctrl+Shift+N | Notes |
| Ctrl+T | Technical details |
| Ctrl++, Ctrl+-, Ctrl+0 | Text size |
| F1 | Opens this page |

While a command is highlighted in a menu, the status bar says what it does.

## Status bar

| Field | Meaning |
|---|---|
| File | The name of the open file; the full path when pointed at. "No file open" otherwise |
| Changes | "Changes not saved", while there are any |
| Kind of ROM | What the file was recognised as; for a tune, the program it is made on ("P28-230 program") |
| Checksum | "Checksum correct", "Checksum wrong" or "No checksum" (some kinds of ROM have none), with a symbol and a colour that say the same. It is the checksum of the file, as it was opened or last saved: changing a table does not make it wrong, and saving makes it correct |

## What is remembered

The place and size of the window, the width of the list, the text size, whether technical details are shown, whether notes are kept in a file beside the ROM, and the eight files opened last, ROMs and tunes. The ECU of each tune file, and the ECU picked last, are remembered too: a tune that was opened before comes back on its ECU, and a tune with none remembered starts on the one picked last. They are kept in `%AppData%\HondaRomEditor\settings.json`; deleting the file brings the defaults back. A place that is no longer on any screen is not restored.

## Windows contrast themes

When a Windows contrast theme is on, the window takes all its colours from it. Otherwise it has one look, black, and no setting to change it.

## Help menu

**Getting started** (F1) opens this page, **Which ROMs can be opened** opens [[Supported ROMs]], **Report a problem** opens the issue list. **About** shows the version and copies the versions of the program, .NET and Windows for a report.
