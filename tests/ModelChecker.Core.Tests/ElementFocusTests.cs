using ModelChecker.Core;

namespace ModelChecker.Core.Tests;

/// <summary>The line that says which element is shown, and the zoomed area around it.</summary>
public sealed class ElementFocusTests
{
    private static readonly Point3 PlanRight = new(1, 0, 0);
    private static readonly Point3 PlanUp = new(0, 1, 0);

    [Fact]
    public void Fail_line_names_element_level_status_and_problem()
    {
        using var _ = Texts.Use(Language.English);
        Assert.Equal("Showing: RC 10cm · B1F · Fail: Top is 300 mm above L2.",
            ElementFocus.InfoLine("RC 10cm", "B1F", Status.Fail, "Top is 300 mm above L2."));
    }

    [Fact]
    public void Pass_line_says_there_is_nothing_to_fix()
    {
        using var _ = Texts.Use(Language.English);
        Assert.Equal("Showing: RC 10cm · B1F · Pass: On B1F as assigned. Nothing to fix here.",
            ElementFocus.InfoLine("RC 10cm", "B1F", Status.Pass, "On B1F as assigned."));
        Assert.Equal("Showing: Room 12 · Pass: ok. Nothing to fix here.",
            ElementFocus.InfoLine("Room 12", "", Status.Pass, "ok"));
    }

    [Fact]
    public void Level_part_is_left_out_when_there_is_no_level()
    {
        using var _ = Texts.Use(Language.English);
        Assert.Equal("Showing: Door 7 · To review: Fire Rating is empty.",
            ElementFocus.InfoLine("Door 7", null, Status.Warning, "Fire Rating is empty."));
    }

    [Fact]
    public void Spanish_lines()
    {
        using var _ = Texts.Use(Language.Spanish);
        Assert.Equal("Mostrando: RC 10cm · B1F · Falla: falta el dato.",
            ElementFocus.InfoLine("RC 10cm", "B1F", Status.Fail, "falta el dato."));
        Assert.Equal("Mostrando: RC 10cm · B1F · Correcto: En B1F, como está asignado. No hay nada que corregir.",
            ElementFocus.InfoLine("RC 10cm", "B1F", Status.Pass, "En B1F, como está asignado."));
        Assert.Equal("Mostrando: Puerta 7 · Por revisar: revisar.",
            ElementFocus.InfoLine("Puerta 7", " ", Status.Warning, "revisar."));
        Assert.Equal("Se muestra en magenta en la vista. Pulse Dejar de mostrar antes de guardar.", Texts.ShownInMagenta);
        Assert.StartsWith("Las habitaciones no admiten el magenta", Texts.RoomOnlySelected);
        Assert.StartsWith("Sigue en magenta", Texts.StillShownFromBefore);
        Assert.Equal("Revisar modelo", Texts.CheckModelFirst);
        Assert.Equal("Revisando…", Texts.Checking);
    }

    [Fact]
    public void Small_element_gets_the_minimum_area()
    {
        // A 1 ft cube: far smaller than the minimum, so the area is 26 ft wide around its centre.
        var (a, b) = ElementFocus.ZoomRectangle(new Point3(0, 0, 0), new Point3(1, 1, 1), PlanRight, PlanUp);
        Assert.Equal(new Point3(0.5 - 13, 0.5 - 13, 0.5), a);
        Assert.Equal(new Point3(0.5 + 13, 0.5 + 13, 0.5), b);
    }

    [Fact]
    public void Large_element_gets_room_around_it()
    {
        // A wall 40 ft long: half its diagonal is 20 ft, so the area reaches 50 ft each way from the centre.
        var min = new Point3(0, 0, 0);
        var max = new Point3(40, 0, 0);
        Assert.Equal(50, ElementFocus.HalfSize(min, max), 6);
        var (a, b) = ElementFocus.ZoomRectangle(min, max, PlanRight, PlanUp);
        Assert.Equal(new Point3(-30, -50, 0), a);
        Assert.Equal(new Point3(70, 50, 0), b);
    }

    [Fact]
    public void Diagonal_3D_view_still_gets_a_real_rectangle()
    {
        // Looking along the box's diagonal: its own corners would land on one point on screen.
        var s = Math.Sqrt(0.5);
        var right = new Point3(s, -s, 0);
        var up = new Point3(0, 0, 1);
        var (a, b) = ElementFocus.ZoomRectangle(new Point3(0, 0, 0), new Point3(10, 10, 10), right, up);
        var diff = b - a;
        var acrossScreen = diff.X * right.X + diff.Y * right.Y + diff.Z * right.Z;
        var upScreen = diff.X * up.X + diff.Y * up.Y + diff.Z * up.Z;
        Assert.True(acrossScreen > 26 && upScreen > 26);
        Assert.Equal(acrossScreen, upScreen, 6);
    }
}
