using HRE.Core;
using HRE.Definitions;

namespace HRE.Tests;

/// <summary>
/// The plan of an import, on images made here: a ROM whose tables lie at one set of addresses and
/// a program whose tables lie at another, under symbols. What is carried over is the ROM's stored
/// bytes; anything that would need converting is refused with its reason.
/// </summary>
public class TuneImportTests {
    private const int Size = 0x400;

    // The ROM: a fuel table of 2 x 3 with a multiplier per column, an ignition table that reads the same steps, a word, a byte, a switch.
    private static readonly Axis RomRpm = Axis.At("RPM", 0x110, null, AxisEncoding.Bytes) with { Scale = 50f };
    private static readonly Axis RomLoad = Axis.At("MAP kPa", 0x118, null, AxisEncoding.Bytes) with { Scale = 0.5f, Bias = 10f };
    private static readonly ParamDef RomFuel = new() { Category = "Fuel", Name = "Fuel", Offset = 0x100, Kind = new ParamKind.Table(2, 3), Scale = 0.25f, Vtec = false, RowAxis = RomRpm, ColAxis = RomLoad, Multiplier = new ColumnMultiplier(0x106, MultiplierKind.Linear) };
    private static readonly ParamDef RomIgn = new() { Category = "Ignition", Name = "Ignition", Offset = 0x120, Kind = new ParamKind.Table(2, 3), Unit = "°", Scale = 0.25f, Bias = -6f, RowAxis = RomRpm, ColAxis = RomLoad };
    private static readonly ParamDef RomLimit = new() { Category = "Limits", Name = "Rev Limiter", Offset = 0x130, Kind = new ParamKind.Word(0, ushort.MaxValue), Unit = "rpm" };
    private static readonly ParamDef RomTrim = new() { Category = "Idle", Name = "Idle Trim", Offset = 0x134, Kind = new ParamKind.ByteValue(0, 255) };
    private static readonly ParamDef RomKnock = new() { Category = "Options", Name = "Knock Control", Offset = 0x136, Kind = new ParamKind.Switch(0x04) };

    // The program: the same things, elsewhere, each part under a symbol.
    private static readonly Axis Rpm = RomRpm with { Symbol = "rpm_steps", Offset = 0x210 };
    private static readonly Axis Load = RomLoad with { Symbol = "load_steps", Offset = 0x218 };
    private static readonly ParamDef Fuel = RomFuel with { Symbol = "fuel", Offset = 0x200, RowAxis = Rpm, ColAxis = Load, Multiplier = new ColumnMultiplier(0x206, MultiplierKind.Linear, "fuel_multipliers") };
    private static readonly ParamDef Ign = RomIgn with { Symbol = "ign", Offset = 0x220, RowAxis = Rpm, ColAxis = Load };
    private static readonly ParamDef Limit = RomLimit with { Symbol = "rev_limit", Offset = 0x230, Kind = new ParamKind.Word(3000, 11000) };
    private static readonly ParamDef Trim = RomTrim with { Symbol = "idle_trim", Offset = 0x234 };
    private static readonly ParamDef Knock = RomKnock with { Symbol = "options", Offset = 0x236 };

    private static readonly ParamDef[] RomDefs = [RomFuel, RomIgn, RomLimit, RomTrim, RomKnock];
    private static readonly ParamDef[] ProgramDefs = [Fuel, Ign, Limit, Trim, Knock];

    /// <summary>An image with the same contents at <paramref name="at"/> as the ROM has at 0x100 and the program at 0x200.</summary>
    private static RomImage Image(int at) {
        var bytes = new byte[Size];
        new byte[] { 10, 20, 30, 40, 50, 60, /* multipliers */ 4, 4, 8 }.CopyTo(bytes, at);
        new byte[] { 20, 80 }.CopyTo(bytes, at + 0x10);
        new byte[] { 0, 100, 200 }.CopyTo(bytes, at + 0x18);
        new byte[] { 64, 66, 68, 70, 72, 74 }.CopyTo(bytes, at + 0x20);
        new byte[] { 0x1B, 0x58 }.CopyTo(bytes, at + 0x30);
        bytes[at + 0x34] = 7;
        bytes[at + 0x36] = 0x81;
        return new RomImage(bytes);
    }

    private static readonly RomImage Rom = Image(0x100);
    private static readonly RomImage Program = Image(0x200);

    private static TuneImport Plan(RomImage rom, IReadOnlyList<ParamDef>? romDefs = null, IReadOnlyList<ParamDef>? programDefs = null) =>
        TuneImports.Plan(rom, romDefs ?? RomDefs, Program, programDefs ?? ProgramDefs);

    private static ImportItem Item(TuneImport plan, string name) => Assert.Single(plan.Items, i => i.Name == name);

    private static ImportRefusal? Refusal(TuneImport plan, string name) => Item(plan, name).Refusal;

    [Fact]
    public void ATableThatIsTheSameIsCarriedOverWithNothingToChange() {
        var plan = Plan(Rom);
        Assert.Empty(plan.Overlay.Edits);
        Assert.Equal(["Fuel", "Ignition", "Rev Limiter", "Idle Trim", "Knock Control"], plan.Items.Select(i => i.Name));
        Assert.All(plan.Items, i => Assert.True(i.Carried));
        Assert.Equal(new ImportItem("Fuel", "Fuel", null, 6, 0, 0), Item(plan, "Fuel"));
        Assert.Equal(new ImportItem("Rev Limiter", "Limits", null, 1, 0, 0), Item(plan, "Rev Limiter"));
        Assert.Empty(plan.NotInProgram);
        Assert.Empty(plan.NotInRom);
    }

    [Fact]
    public void ATableWithChangedCellsGivesExactlyThoseChangedValues() {
        var plan = Plan(Rom.With([(0x101, 21), (0x105, 61), (0x123, 71)]));
        Assert.Equal([new OverlayEdit("fuel", 1, 21), new OverlayEdit("fuel", 5, 61), new OverlayEdit("ign", 3, 71)], plan.Overlay.Edits);
        Assert.Equal(new ImportItem("Fuel", "Fuel", null, 6, 2, 0), Item(plan, "Fuel"));
        Assert.Equal(new ImportItem("Ignition", "Ignition", null, 6, 1, 0), Item(plan, "Ignition"));
    }

    [Fact]
    public void ChangedStepsAreCarriedOverUnderTheSymbolOfTheSteps() {
        // Both tables of the ROM read the steps, and both are carried over, so the steps are too: once.
        var plan = Plan(Rom.With([(0x111, 90), (0x119, 110)]));
        Assert.Equal([new OverlayEdit("load_steps", 1, 110), new OverlayEdit("rpm_steps", 1, 90)], plan.Overlay.Edits);
        Assert.Equal(new ImportItem("Fuel", "Fuel", null, 6, 0, 2), Item(plan, "Fuel"));
        Assert.Equal(new ImportItem("Ignition", "Ignition", null, 6, 0, 2), Item(plan, "Ignition"));
    }

    [Fact]
    public void ChangedMultipliersAreCarriedOverAndCountTheCellsOfTheirColumn() {
        var plan = Plan(Rom.With(0x108, 16));
        Assert.Equal([new OverlayEdit("fuel_multipliers", 2, 16)], plan.Overlay.Edits);
        // The third column of both rows now stands for another amount of fuel.
        Assert.Equal(new ImportItem("Fuel", "Fuel", null, 6, 2, 0), Item(plan, "Fuel"));

    }

    [Fact]
    public void MultipliersTheProgramGivesNoNameAreNotChanged() {
        // A tune changes a place only by its name: multipliers without one cannot be changed, as the build tracks no change of them.
        var unnamed = Fuel with { Multiplier = new ColumnMultiplier(0x206, MultiplierKind.Linear) };
        var defs = new[] { unnamed, Ign, Limit, Trim, Knock };
        var changed = Plan(Rom.With([(0x101, 21), (0x108, 16)]), null, defs);
        Assert.Equal(new ImportRefusal.MultipliersNotKept(), Refusal(changed, "Fuel"));
        Assert.Empty(changed.Overlay.Edits);
        Assert.True(Item(changed, "Ignition").Carried);

        // The same multipliers as the program's: the cells are carried over, and nothing is written for the multipliers.
        var same = Plan(Rom.With(0x101, 21), null, defs);
        Assert.Equal(new ImportItem("Fuel", "Fuel", null, 6, 1, 0), Item(same, "Fuel"));
        Assert.Equal([new OverlayEdit("fuel", 1, 21)], same.Overlay.Edits);
    }

    [Fact]
    public void ATableOfAnotherSizeIsRefused() {
        var wide = RomFuel with { Kind = new ParamKind.Table(1, 6), Multiplier = null };
        var plan = Plan(Rom.With(0x101, 21), [wide, RomIgn, RomLimit, RomTrim, RomKnock]);
        Assert.Equal(new ImportRefusal.AnotherSize(1, 6, 2, 3), Refusal(plan, "Fuel"));
        Assert.Equal(new ImportItem("Fuel", "Fuel", new ImportRefusal.AnotherSize(1, 6, 2, 3), 0, 0, 0), Item(plan, "Fuel"));
        Assert.Empty(plan.Overlay.Edits);
        Assert.True(Item(plan, "Ignition").Carried);
    }

    public static TheoryData<string, ParamDef> OtherForms() => new() {
        { "scale", RomFuel with { Scale = 0.5f } },
        { "bias", RomFuel with { Bias = 1f } },
        { "unit", RomFuel with { Unit = "ms" } },
        { "conversion", RomFuel with { Conversion = Conversion.Reciprocal } },
        { "cell", RomFuel with { Cell = CellFormat.U16BigEndian, Kind = new ParamKind.Table(1, 3) } },
        { "cam", RomFuel with { Vtec = true } },
        { "no multipliers", RomFuel with { Multiplier = null } },
        { "other multipliers", RomFuel with { Multiplier = new ColumnMultiplier(0x106, MultiplierKind.Exponent) } },
    };

    [Theory]
    [MemberData(nameof(OtherForms))]
    public void ATableKeptInAnotherFormIsRefused(string what, ParamDef romFuel) {
        var plan = Plan(Rom.With(0x101, 21), [romFuel, RomIgn, RomLimit, RomTrim, RomKnock]);
        // A cell of two bytes makes the table another size first; everything else is the form.
        ImportRefusal expected = what == "cell" ? new ImportRefusal.AnotherSize(1, 3, 2, 3) : new ImportRefusal.AnotherForm();
        Assert.Equal(expected, Refusal(plan, "Fuel"));
        Assert.Empty(plan.Overlay.Edits);
    }

    [Fact]
    public void ACellOfAnotherWidthIsAnotherForm() {
        var words = Fuel with { Cell = CellFormat.U16BigEndian, Kind = new ParamKind.Table(2, 3), Multiplier = null };
        var plan = Plan(Rom, [RomFuel with { Multiplier = null }, RomIgn, RomLimit, RomTrim, RomKnock], [words, Limit, Trim, Knock]);
        Assert.Equal(new ImportRefusal.AnotherForm(), Refusal(plan, "Fuel"));
    }

    public static TheoryData<Axis> OtherSteps() => new() {
        RomLoad with { Scale = 1f },
        RomLoad with { Bias = 0f },
        RomLoad with { Encoding = AxisEncoding.PlainBytes },
        RomLoad with { Conversion = Conversion.Reciprocal },
        RomLoad with { Label = "Throttle %" },
    };

    [Theory]
    [MemberData(nameof(OtherSteps))]
    public void StepsCountedInAnotherWayAreRefused(Axis romLoad) {
        var plan = Plan(Rom, [RomFuel with { ColAxis = romLoad }, RomIgn, RomLimit, RomTrim, RomKnock]);
        Assert.Equal(new ImportRefusal.AnotherSteps("MAP kPa"), Refusal(plan, "Fuel"));
        Assert.True(Item(plan, "Ignition").Carried);
    }

    [Fact]
    public void StepsThatAreNotInTheRomCannotBeComparedUnlessTheyAreEqualLists() {
        var listed = Axis.Fixed("RPM", [1000, 4000]);
        // The ROM lists its steps, the program keeps them: what the program's bytes should be is not known.
        Assert.Equal(new ImportRefusal.StepsNotKept("RPM"), Refusal(Plan(Rom, [RomFuel with { RowAxis = listed }, RomIgn, RomLimit, RomTrim, RomKnock]), "Fuel"));
        // The program lists them, the ROM keeps them.
        Assert.Equal(new ImportRefusal.StepsNotKept("RPM"), Refusal(Plan(Rom, null, [Fuel with { RowAxis = listed }, Ign, Limit, Trim, Knock]), "Fuel"));
        // Both list them: the same list is the same steps, another list is not.
        var both = Plan(Rom.With(0x101, 21), [RomFuel with { RowAxis = listed }, RomIgn, RomLimit, RomTrim, RomKnock], [Fuel with { RowAxis = listed }, Ign, Limit, Trim, Knock]);
        Assert.Equal(new ImportItem("Fuel", "Fuel", null, 6, 1, 0), Item(both, "Fuel"));
        var other = Plan(Rom, [RomFuel with { RowAxis = Axis.Fixed("RPM", [1000, 5000]) }, RomIgn, RomLimit, RomTrim, RomKnock], [Fuel with { RowAxis = listed }, Ign, Limit, Trim, Knock]);
        Assert.Equal(new ImportRefusal.StepsNotKept("RPM"), Refusal(other, "Fuel"));
    }

    [Fact]
    public void StepsTheProgramGivesNoNameCarryOverOnlyWhenTheyAreTheSame() {
        var unnamed = new[] { Fuel with { RowAxis = Rpm with { Symbol = null } }, Ign with { RowAxis = Rpm with { Symbol = null } }, Limit, Trim, Knock };
        Assert.True(Item(Plan(Rom.With(0x101, 21), null, unnamed), "Fuel").Carried);
        Assert.Equal(new ImportRefusal.StepsNotKept("RPM"), Refusal(Plan(Rom.With(0x111, 90), null, unnamed), "Fuel"));
    }

    [Fact]
    public void ACurveIsRefused() {
        var curve = RomFuel with { Kind = new ParamKind.Table(1, 3), CellStride = 2, Multiplier = null };
        Assert.Equal(new ImportRefusal.Curve(), Refusal(Plan(Rom, [curve, RomIgn, RomLimit, RomTrim, RomKnock]), "Fuel"));
        var steps = RomFuel with { ColAxis = RomLoad with { Stride = 2 } };
        Assert.Equal(new ImportRefusal.Curve(), Refusal(Plan(Rom, [steps, RomIgn, RomLimit, RomTrim, RomKnock]), "Fuel"));
        Assert.Equal(new ImportRefusal.Curve(), Refusal(Plan(Rom, null, [Fuel with { CellStride = 2 }, Ign, Limit, Trim, Knock]), "Fuel"));
    }

    [Fact]
    public void ATableAgainstAValueIsRefused() {
        var plan = Plan(Rom, [RomFuel, RomLimit with { Name = "Idle Trim" }, RomTrim with { Name = "Rev Limiter" }, RomKnock with { Name = "Ignition" }]);
        Assert.Equal(new ImportRefusal.AnotherKind(), Refusal(plan, "Ignition"));
        // A word is not a byte, and neither is a switch.
        Assert.Equal(new ImportRefusal.AnotherForm(), Refusal(plan, "Rev Limiter"));
        Assert.Equal(new ImportRefusal.AnotherForm(), Refusal(plan, "Idle Trim"));
        Assert.Equal(new ImportRefusal.AnotherForm(), Refusal(Plan(Rom, [RomFuel, RomIgn, RomLimit, RomTrim, RomKnock with { Kind = new ParamKind.Switch(0x08) }]), "Knock Control"));
        Assert.Equal(new ImportRefusal.AnotherForm(), Refusal(Plan(Rom, [RomFuel, RomIgn, RomLimit with { Cell = CellFormat.U16LittleEndian }, RomTrim, RomKnock]), "Rev Limiter"));
        Assert.Equal(new ImportRefusal.AnotherForm(), Refusal(Plan(Rom, [RomFuel, RomIgn, RomLimit with { Scale = 2f }, RomTrim, RomKnock]), "Rev Limiter"));
    }

    [Fact]
    public void AValueIsCarriedOverWhenTheProgramAllowsIt() {
        // 7000 is stored as 0x1B58; 8200 is 0x2008.
        var plan = Plan(Rom.With([(0x130, 0x20), (0x131, 0x08), (0x134, 9)]));
        Assert.Equal([new OverlayEdit("idle_trim", 0, 9), new OverlayEdit("rev_limit", 0, 0x20), new OverlayEdit("rev_limit", 1, 0x08)], plan.Overlay.Edits);
        Assert.Equal(new ImportItem("Rev Limiter", "Limits", null, 1, 1, 0), Item(plan, "Rev Limiter"));
        Assert.Equal(new ImportItem("Idle Trim", "Idle", null, 1, 1, 0), Item(plan, "Idle Trim"));
    }

    [Fact]
    public void AValueOutsideWhatTheProgramAllowsIsRefused() {
        // 12000 rpm is 0x2EE0.
        var plan = Plan(Rom.With([(0x130, 0x2E), (0x131, 0xE0)]));
        Assert.Equal(new ImportRefusal.OutOfRange(12000f, 3000f, 11000f, "rpm"), Refusal(plan, "Rev Limiter"));
        Assert.Empty(plan.Overlay.Edits);

        // What is shown falls while what is stored rises: least and most are still the smaller and the larger.
        var period = new ParamDef[] { Fuel, Ign, Limit with { Conversion = Conversion.Reciprocal, Scale = 1_000_000f, Kind = new ParamKind.Word(100, 200) }, Trim, Knock };
        var refused = Plan(Rom, [RomFuel, RomIgn, RomLimit with { Conversion = Conversion.Reciprocal, Scale = 1_000_000f }, RomTrim, RomKnock], period);
        var outside = Assert.IsType<ImportRefusal.OutOfRange>(Refusal(refused, "Rev Limiter"));
        Assert.Equal(142.857f, outside.Value, 2);
        Assert.Equal((5000f, 10000f, "rpm"), (outside.Least, outside.Most, outside.Unit));
    }

    [Fact]
    public void AFixedValueIsRefusedUnlessItIsTheSame() {
        var fixedLimit = new ParamDef[] { Fuel, Ign, Limit with { Kind = new ParamKind.Word(7000, 7000) }, Trim, Knock };
        Assert.True(Item(Plan(Rom, null, fixedLimit), "Rev Limiter").Carried);
        var plan = Plan(Rom.With(0x131, 0x59), null, fixedLimit);
        Assert.Equal(new ImportRefusal.Fixed(), Refusal(plan, "Rev Limiter"));
        Assert.Empty(plan.Overlay.Edits);
    }

    [Fact]
    public void ASwitchTakesOnlyItsBits() {
        // The ROM's byte differs in the switch's bit and in another one; only the switch's is taken.
        var plan = Plan(Rom.With(0x136, 0x85 ^ 0x40));
        Assert.Equal([new OverlayEdit("options", 0, 0x85)], plan.Overlay.Edits);
        Assert.Equal(new ImportItem("Knock Control", "Options", null, 1, 1, 0), Item(plan, "Knock Control"));
        // Other bits alone change nothing.
        Assert.Empty(Plan(Rom.With(0x136, 0xC1)).Overlay.Edits);
    }

    [Fact]
    public void TwoSwitchesInOneByteAreCarriedOverTogether() {
        var romDefs = RomDefs.Append(RomKnock with { Name = "Launch Control", Kind = new ParamKind.Switch(0x10) }).ToArray();
        var programDefs = ProgramDefs.Append(Knock with { Name = "Launch Control", Kind = new ParamKind.Switch(0x10) }).ToArray();
        var plan = Plan(Rom.With(0x136, 0x95), romDefs, programDefs);
        Assert.Equal([new OverlayEdit("options", 0, 0x95)], plan.Overlay.Edits);
        Assert.All(plan.Items, i => Assert.True(i.Carried));
        Assert.Equal((1, 1), (Item(plan, "Knock Control").Changed, Item(plan, "Launch Control").Changed));
    }

    [Fact]
    public void TwoTablesThatShareStepsAndAgreeAreCarriedOverWithOneSetOfChangedValues() {
        var plan = Plan(Rom.With(0x119, 110));
        Assert.Equal([new OverlayEdit("load_steps", 1, 110)], plan.Overlay.Edits);
        Assert.True(Item(plan, "Fuel").Carried);
        Assert.True(Item(plan, "Ignition").Carried);
    }

    [Fact]
    public void TwoTablesThatShareStepsAndDisagreeAreBothRefused() {
        // In this ROM the ignition table has load steps of its own, which differ from the fuel table's.
        var ownLoad = RomIgn with { ColAxis = RomLoad with { Offset = 0x140 } };
        var rom = Rom.With([(0x140, 0), (0x141, 90), (0x142, 180), (0x101, 21)]);
        var plan = Plan(rom, [RomFuel, ownLoad, RomLimit, RomTrim, RomKnock]);
        Assert.Equal(new ImportRefusal.SharedWith("Ignition"), Refusal(plan, "Fuel"));
        Assert.Equal(new ImportRefusal.SharedWith("Fuel"), Refusal(plan, "Ignition"));
        Assert.Empty(plan.Overlay.Edits);
        Assert.True(Item(plan, "Rev Limiter").Carried);
    }

    [Fact]
    public void ATableThatSharesChangedStepsWithOneNotCarriedOverIsRefused() {
        // The ignition table is another size in this ROM, so it stays the program's, and its steps with it.
        var small = RomIgn with { Kind = new ParamKind.Table(1, 3) };
        var changedSteps = Plan(Rom.With([(0x119, 110), (0x101, 21)]), [RomFuel, small, RomLimit, RomTrim, RomKnock]);
        Assert.Equal(new ImportRefusal.SharedWith("Ignition"), Refusal(changedSteps, "Fuel"));
        Assert.Empty(changedSteps.Overlay.Edits);

        // With the same steps nothing of the other table changes, and the fuel table is carried over.
        var sameSteps = Plan(Rom.With(0x101, 21), [RomFuel, small, RomLimit, RomTrim, RomKnock]);
        Assert.Equal([new OverlayEdit("fuel", 1, 21)], sameSteps.Overlay.Edits);
        Assert.True(Item(sameSteps, "Fuel").Carried);

        // A table the ROM does not have at all reads the steps too.
        var plan = Plan(Rom.With(0x119, 110), [RomFuel, RomLimit, RomTrim, RomKnock]);
        Assert.Equal(new ImportRefusal.SharedWith("Ignition"), Refusal(plan, "Fuel"));
        Assert.Equal(["Ignition"], plan.NotInRom.Select(d => d.Name));
    }

    [Fact]
    public void ARefusalThatFollowsFromAnotherIsFound() {
        // Fuel and ignition share the load steps; ignition and a third table share the rpm steps of the high cam.
        var romHigh = RomIgn with { Name = "High", Offset = 0x150, RowAxis = RomRpm with { Offset = 0x160 }, ColAxis = RomLoad with { Offset = 0x168 } };
        var romIgn = RomIgn with { RowAxis = RomRpm with { Offset = 0x160 } };
        var high = Ign with { Name = "High", Symbol = "high", Offset = 0x250, RowAxis = Rpm with { Symbol = "rpm_high", Offset = 0x260 }, ColAxis = Load with { Symbol = "load_high", Offset = 0x268 } };
        var ign = Ign with { RowAxis = high.RowAxis };
        var program = Program.With([(0x260, 20), (0x261, 80), (0x269, 100), (0x26A, 200)]);
        // The third table is another size, so it is not carried over. Then the ignition table, whose rpm steps changed,
        // is refused; then the fuel table, whose load steps changed with the ignition table's.
        var rom = Rom.With([(0x160, 20), (0x161, 90), (0x169, 100), (0x16A, 200), (0x119, 110)]);
        var plan = TuneImports.Plan(rom, [RomFuel, romIgn, romHigh with { Kind = new ParamKind.Table(1, 3) }], program, [Fuel, ign, high]);
        Assert.Equal(new ImportRefusal.AnotherSize(1, 3, 2, 3), Refusal(plan, "High"));
        Assert.Equal(new ImportRefusal.SharedWith("High"), Refusal(plan, "Ignition"));
        Assert.Equal(new ImportRefusal.SharedWith("Ignition"), Refusal(plan, "Fuel"));
        Assert.Empty(plan.Overlay.Edits);
    }

    [Fact]
    public void ANameThatOccursTwiceIsRefused() {
        var twiceInRom = Plan(Rom.With(0x101, 21), [RomFuel, RomIgn with { Name = "Fuel" }, RomLimit, RomTrim, RomKnock]);
        Assert.Equal(new ImportRefusal.TwoOfOneName(InRom: true), Refusal(twiceInRom, "Fuel"));
        Assert.Empty(twiceInRom.Overlay.Edits);
        Assert.Equal(["Ignition"], twiceInRom.NotInRom.Select(d => d.Name));

        var twiceInProgram = Plan(Rom, null, [Fuel, Ign with { Name = "Fuel" }, Limit, Trim, Knock]);
        Assert.Equal(new ImportRefusal.TwoOfOneName(InRom: false), Refusal(twiceInProgram, "Fuel"));
        Assert.Equal(["Fuel", "Rev Limiter", "Idle Trim", "Knock Control"], twiceInProgram.Items.Select(i => i.Name));
        Assert.Equal(["Ignition"], twiceInProgram.NotInProgram.Select(d => d.Name));
    }

    [Fact]
    public void WhatTheProgramLacksAndWhatTheRomLacksAreListed() {
        var plan = Plan(Rom, [RomFuel, RomIgn, RomTrim with { Name = "Idle Speed" }, RomKnock], [Fuel, Ign, Limit, Knock]);
        Assert.Equal(["Fuel", "Ignition", "Knock Control"], plan.Items.Select(i => i.Name));
        Assert.Equal(["Idle Speed"], plan.NotInProgram.Select(d => d.Name));
        Assert.Equal(["Rev Limiter"], plan.NotInRom.Select(d => d.Name));
    }

    [Fact]
    public void ApplyingThePlanShowsTheRomsNumbersInTheProgram() {
        var rom = Rom.With([(0x100, 99), (0x104, 1), (0x107, 6), (0x110, 30), (0x11A, 0), (0x125, 3), (0x131, 0x59), (0x136, 0x00)]);
        var plan = Plan(rom);
        Assert.All(plan.Items, i => Assert.True(i.Carried));
        var symbols = new Dictionary<string, int> { ["fuel"] = 0x200, ["fuel_multipliers"] = 0x206, ["rpm_steps"] = 0x210, ["load_steps"] = 0x218, ["ign"] = 0x220, ["rev_limit"] = 0x230, ["idle_trim"] = 0x234, ["options"] = 0x236 };
        var built = Program.With(plan.Overlay.Edits.Select(e => (symbols[e.Symbol] + (int)e.Offset, e.Value)));
        foreach (var (theirs, mine) in RomDefs.Zip(ProgramDefs)) {
            if (mine.Kind is ParamKind.Table t) {
                for (var r = 0; r < t.Rows; r++) {
                    for (var c = 0; c < t.Cols; c++) Assert.Equal(ParamAccess.CellDisplay(rom, theirs, r, c), ParamAccess.CellDisplay(built, mine, r, c));
                }
                Assert.Equal(ParamAccess.AxisValues(rom, theirs.RowAxis, t.Rows), ParamAccess.AxisValues(built, mine.RowAxis, t.Rows));
                Assert.Equal(ParamAccess.AxisValues(rom, theirs.ColAxis, t.Cols), ParamAccess.AxisValues(built, mine.ColAxis, t.Cols));
            } else if (mine.Kind is ParamKind.Switch) {
                Assert.Equal(ParamAccess.IsOn(rom, theirs), ParamAccess.IsOn(built, mine));
            } else {
                Assert.Equal(ParamAccess.Value(rom, theirs), ParamAccess.Value(built, mine));
            }
        }
        // The bit of the options byte that is not the switch's stays the program's.
        Assert.Equal(0x81, built[0x236]);
    }

    [Fact]
    public void TheChangedValuesAreSortedAndNoneIsTwice() {
        var plan = Plan(Rom.With([(0x125, 3), (0x119, 110), (0x100, 99), (0x134, 1)]));
        Assert.Equal(OverlayOps.Sorted(plan.Overlay).Edits, plan.Overlay.Edits);
        Assert.Equal(plan.Overlay.Edits.Count, plan.Overlay.Edits.Select(e => (e.Symbol, e.Offset)).Distinct().Count());
        Assert.Equal(4, plan.Overlay.Edits.Count);
    }

    [Fact]
    public void AProgramTableWithoutASymbolIsNotAProgram() {
        Assert.Throws<ArgumentException>(() => Plan(Rom, null, [Fuel with { Symbol = null }, Ign, Limit, Trim, Knock]));
    }

    [Fact]
    public void ATableThatDoesNotLieInsideItsImageIsNotRead() {
        Assert.Throws<ArgumentException>(() => Plan(Rom, [RomFuel with { Offset = Size - 2 }, RomIgn, RomLimit, RomTrim, RomKnock]));
        Assert.Throws<ArgumentException>(() => Plan(Rom, null, [Fuel with { Offset = Size - 2 }, Ign, Limit, Trim, Knock]));
    }
}
