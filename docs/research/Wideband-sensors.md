# Wideband sensors

Where the curves of the sensors in [`sensors/`](../../sensors) come from ([#22](https://github.com/VIRUXE/honda-rom-editor/issues/22)). A curve says what lambda the voltage of a sensor's output stands for; [From the frames to the pipeline](Datalog-feed.md#lambda) says what is done with it.

**How each statement is known.** Every curve was read in the maker's own document, which the table names with the address it was read at. Several makers' sites refuse to be read by a program or no longer have the document; there a copy of the maker's document at a dealer, at a manual collection or in the Internet Archive was read, and the address is that of the copy. `SensorsTests` holds figures typed in from the documents by hand and compares the files with them. **No sensor was measured**, and no output was read by an ECU.

## The files

One file for a sensor, `<id>.sensor.toml`, in `sensors/`, copied beside the program as the packs and the ECU files are. `Sensors.LoadDirectory` reads every such file of a directory, so a user's own sensor is one more file. A file that makes no curve is reported with the reason, and the others are read.

```toml
id = "aem-x-series"
name = "AEM X-Series inline 30-0310"
doc = "The inline wideband controller 30-0310 of the X-Series by AEM, a box in the cable without a gauge."
source_kind = "maker"
source = "Instruction manual 10-0310, page 6"
unit = "afr"
stoich = 14.65
points = [[0.5, 8.50], [4.5, 18.00]]
not_measuring = [{ from = 0, to = 0.5, why = "the sensor is not ready" }]
```

| Key | Meaning |
|---|---|
| `id`, `name` | What the program and the user call the sensor. The id has lower-case letters, digits and `-` |
| `doc` | In plain words, which sensor it is |
| `unit` | What the points are given in: `"lambda"` or `"afr"`. It has to be there |
| `stoich` | With `"afr"` only, and required there: the AFR the maker takes for lambda 1 |
| `points` | Pairs of a voltage and what it stands for, the voltages rising. Two points are a straight line |
| `offset` | Optional: what is added to every reading, in lambda |
| `not_measuring` | Optional: voltages `from` and `to`, both included, at which the output is no mixture, and `why` |
| `output` | Optional: which output of the controller, at which setting, the points are for |
| `source_kind` | Whose curve it is: `"maker"`, the sensor's maker gives it; `"program"`, another tuning program uses it and nothing of the maker's was found; `"own"`, whoever wrote the file measured it or set the output so. It has to be there |
| `source` | The document, or the program and its file, the points are from. Required unless they are `"own"` |
| `url` | Optional: where the document was read |
| `notices` | Optional: what a user has to know |

An unknown key is refused. The unit has to be said because 14.7 typed where lambda is meant would otherwise be a curve like any other; a curve that lies wholly above a lambda of 5 or below 0.3 is refused too, as one in the other unit than it says. Both ends of a curve are no reading whether `not_measuring` names them or not.

**From AFR to lambda** is one division, by the maker's own ratio: 14.7, 14.64 or 14.65. The files keep the maker's numbers.

## The sensors that ship

| Sensor | Given in | The curve | Output and setting | Read in |
|---|---|---|---|---|
| Innovate LC-1 | AFR and lambda, 14.7 | 0 V = 7.35, 5 V = 22.39 | Analog output 2 (brown), factory setting | LC-1 manual 1.5 of 16 March 2006, sections 6.5 and 7.9, [copy](https://www.racedom.com/media/catalog/down/LC-1_Manual.pdf) |
| Innovate LC-2 | AFR, 14.7 | The same | Analog output 1 (yellow), factory setting | LC-2 manual, sections 2.2, 5.3.1 and 5.3.2, [copy](https://sdda.semadata.org/Standard/Auto%20Meter/LC-2_Manual.pdf) |
| AEM gauge 30-4110 | AFR and lambda, 14.64 | 0 V = 10.00, 4.99 V = 19.98 | Switch at P0, as it comes, or P1 | Installation Instructions for 30-4110, tables 2 and 3, [copy](https://images.carid.com/aem/custom-gauges/pdf/30-4110-installation-instructions.pdf) |
| The same, as a narrowband | Lambda | 35 points from 0.07 to 0.905 V | Switch at P4 | The same, table 3 |
| AEM controllers 30-2300 and 30-2301 | AFR and lambda, 14.64 | 33 points from 0 to 4.99 V, not a straight line | The 0 to 5 V output, orange, and blue for the second sensor | Installation Instructions 10-2300 Rev 4 of 2003, page 7, [copy](https://www.bmotorsports.com/download/products/o2/30-2300_30-2301.pdf) |
| AEM X-Series inline 30-0310 | AFR and lambda, 14.65 | 0.5 V = 8.50, 4.5 V = 18.00 | The analog output | Instruction manual 10-0310 of 29 September 2015, page 6, [copy](https://bar-tek.com/media/80/e9/29/1706516779/30-0310-X-Series-Inline-Wideband-UEGO-Sensor-Controller.pdf) |
| PLX SM-AFR | AFR and lambda, 14.7 | 2 x volts + 10 | The 0 to 5 V wideband output | SM-AFR Manual V5.1, [PLX](https://cdn.shopify.com/s/files/1/0054/6786/5134/files/PLX-AFRManualV5_1_1.pdf) |
| PLX M-300 | AFR and lambda, 14.7 | The same | The 0 to 5 V linear wideband output | M-300 TE User's Guide, the specifications, [copy](https://www.manualsdir.com/manuals/570357/plx-devices-m-300-te.html?page=4) |
| Zeitronix Zt-2, model 2010 | AFR, 14.7 | 2 x volts + 9.6 | White wire, factory setting | Zt-2 Model 2010 instructions, [Zeitronix](https://www.zeitronix.com/installation/Zt-2_Model2010_Instructions.pdf) |
| Zeitronix Zt-3 | AFR, 14.7 | The same | White wire, factory setting | Zt-3 instructions, [Zeitronix](https://www.zeitronix.com/installation/Zt-3%20Instructions.pdf) |
| FJO CWC0002 | AFR, 14.7 | 26 points from 0.81 to 3.10 V | The analog output | Installation guide MWI0002 revision I, section 8, [Internet Archive](https://web.archive.org/web/20040522031536/http://fjoinc.com:80/PDFs/MWI0002%20rev%20I%20(WBO2%20Controller%20with%20RPM&AUX%20Installation%20Manual).pdf) |
| Tech Edge DIY-WB | Lambda | 31 points from 1.40 to 2.90 V | Vout, pin 7 | DIY-WB Data, [Tech Edge](https://www.techedge.com.au/vehicle/wbo2/wblambda.htm) |
| Tech Edge 3A1, 2J | AFR, 14.7 | 2 x volts + 9 | WBlin, default mapping | The pages of the [3A1](https://www.wbo2.com/3a1/default.htm) and the [2J](https://wbo2.com/2j/default.htm) |
| 14point7 Spartan 3 | Lambda | 0 V = 0.68, 5 V = 1.36 | High performance linear output, factory setting | User manual of 24 November 2021, [14point7](https://cdn.shopify.com/s/files/1/0189/1312/files/Spartan_3_User_Manual_05f586d2-18ff-4d86-b72b-8c1d7818e26d.pdf) |
| 14point7 Spartan 3 Lite v2 | Lambda | The same | Green wire, factory setting | User manual of 21 September 2023, [14point7](https://cdn.shopify.com/s/files/1/0189/1312/files/Spartan_3_Lite_v2_User_Manual_Sept_21_2023.pdf) |
| MoTeC PLM | Lambda | 0 V = 0.500, 5 V = 1.750 | The configuration for M8 and M800 ECUs; the manual names none as the factory's | PLM User Manual, Analog Output, [copy](https://www.manualsdir.com/manuals/322362/motec-plm.html?page=5) |

What was worked out and not read:

- **FJO CWC0002**: the table in the guide ends at AFR 15.00 and leaves out 14.75. Those points, 14.75 and 16 to 20, were read off the graph beside it. Read the same way, the graph agrees with the table within 0.01 V.
- **The ratio of Innovate, Zeitronix, FJO and Tech Edge** is not always printed next to the curve. Innovate's follows from the two ends given in both units (7.35 is 0.5), FJO's from its own table (14.7 is 1.00), the others' from their statement that 14.7 is lambda 1.
- **AEM 30-2300**: the points are the AFR of its table, which has more digits than the lambda beside it.
- **X-Series**: the table of the manual rounds; the points are its two ends, and its formula, 2.3750 x volts + 7.3125, is the line through them.

## What the output says outside measurement

| Sensor | What the maker says | In the file |
|---|---|---|
| AEM X-Series | Below 0.5 V the sensor is not ready, above 4.5 V there is an error | `not_measuring`; also the ends of the curve |
| Innovate LC-2 | 0 V while it warms up and on an error, unless changed | `not_measuring`; also the end of the curve |
| Innovate LC-1 | A voltage that can be programmed. The manual does not state one from the factory without contradicting itself | A notice |
| AEM 30-4110 | 2.35 V with the sensor unplugged | A notice |
| AEM 30-2300 and 30-2301 | 4.00 V with the sensor unplugged | A notice |
| PLX SM-AFR | 2.30 to 2.40 V with the sensor unplugged and at the start of the warm-up, 5 V in air | A notice; 5 V is the end of the curve |
| MoTeC PLM | A voltage that can be set, while it is not active or the output is disabled | A notice |
| Tech Edge DIY-WB | About 4 V in free air | A notice; 4 V is beyond the end of the curve |
| The others | Nothing was found | |

**An unplugged AEM 30-4110, AEM 30-2300 or PLX SM-AFR cannot be told from an engine at lambda 1.** The voltage lies in the middle of the curve. Leaving it out would leave out the readings around lambda 1 of every sensor that works, so it is said to the user and not filtered.

## Against CROME's list

CROME, an older tuning program, lets its user pick from a list of sensors too. Its numbers were compared with the ones above after those had been read; none was taken from it.

| Sensor in CROME | Against the maker's |
|---|---|
| Innovate | Differs. CROME goes from 0.5 at 0.5 V to 1.5 at 4.5 V, the maker's factory setting from 0.5 at 0 V to 1.523 at 5 V. At 2.5 V that is 1.0 against 1.012, at 1 V 0.625 against 0.705 |
| MoTeC PLM | Differs. CROME reaches 1.5 at 4.5 V, the maker's configuration for M8 and M800 ECUs at 4 V |
| AEM UEGO | The same line; CROME has it from 0.5 to 3.38 V only |
| FJO CWC0002 | Agrees closely where both have points; CROME has fewer |
| DIY-WB | Within 0.001 at the points of both. CROME has none between 2.40 and 2.90 V, where the maker's curve bends |
| PLX | The same line |
| Zeitronix | Another output: a polynomial for the curved output of the models before 2010 |

Where they differ, a sensor whose output was set to CROME's curve needs a file of its own with that curve.

## What is open

- **A factory narrowband.** Makers give a voltage for rich and one for lean, 800 to 1000 mV and 100 to 200 mV in [NTK's leaflet](https://ngksparkplugs.com/wp-content/uploads/2019/04/Oxygen-Sensors.pdf), and no curve between. The imitation of the AEM 30-4110 is the only table of a maker that was found. It is one maker's idea of such a sensor, and its name says so.
- **Horiba LD-01**, which CROME offers: no document of the maker's with the output was found.
- **The curved output of the Zeitronix Zt-2 before 2010**, which CROME offers: the maker shows a graph of 600 by 195 pixels, too coarse to read points off.
- **AEM 30-4100 and 30-2310** have no file of their own. The manual of the gauge [30-4100](https://documents.aemelectronics.com/techlibrary_30-4100_digital_wideband_uego_gauge.pdf) prints the line of the 30-4110, 0 V = 10.00 and 4.99 V = 19.98, and that of the inline controller [30-2310](https://documents.aemelectronics.com/techlibrary_30-2310_inline_wideband_uego_controller.pdf) the line of the X-Series, 2.375 x volts + 7.3125. The files of those two serve. Unplugged, the 30-4100 stands at 2.35 V like the 30-4110; the manual of the 30-2310 gives no voltage for a sensor that does not measure.
- **The load of the ECU's input.** FJO asks for 1 megohm or more and Tech Edge for more than 100 kilohms. What the oxygen sensor input of these ECUs loads an output with was not measured, and a load too heavy reads richer than it is.
- **Outputs against a ground of their own.** AEM's X-Series and Tech Edge's WBlin give the voltage between two wires. The ECU's input measures against its own ground.
