using TeleVerktyg.Core;

namespace TeleVerktyg.Tests;

public class CoreTests
{
    private static NumberItem Item(long id, string level = "Plan 10", double elev = 0, string room = "1001", double x = 0, double y = 0)
        => new(id, level, elev, room, x, y);

    [Fact]
    public void Numrerar_plan_rum_och_position_i_ordning()
    {
        var items = new[]
        {
            Item(1, "Plan 11", 3.6, "1101"),
            Item(2, room: "1010"), Item(3, room: "1002", x: 5, y: 8.1), Item(4, room: "1002", x: 1, y: 7.9), Item(5, room: "1002", x: 0, y: 2),
        };
        var r = Numbering.Assign(items, NumberPattern.Parse("{plannr}-{nr:3}"), 1, Restart.PerLevel, []);
        Assert.Equal("10-001", r.Assigned[4]);
        Assert.Equal("10-002", r.Assigned[3]);
        Assert.Equal("10-003", r.Assigned[5]);
        Assert.Equal("10-004", r.Assigned[2]);
        Assert.Equal("11-001", r.Assigned[1]);
    }

    [Fact]
    public void Hoppar_over_upptagna_nummer()
    {
        var r = Numbering.Assign([Item(1), Item(2, x: 1)], NumberPattern.Parse("d-{nr:2}"), 1, Restart.Never, ["D-01 ", "D-03"]);
        Assert.Equal(["d-02", "d-04"], r.Assigned.Values);
    }

    [Fact]
    public void Omstart_per_rum_ar_unikt_aven_utan_rum_i_monstret()
    {
        var items = new[] { Item(1), Item(2, room: "1002") };
        Assert.Equal(["1", "2"], Numbering.Assign(items, NumberPattern.Parse("{nr}"), 1, Restart.PerRoom, []).Assigned.Values);
        Assert.Equal(["1001-1", "1002-1"], Numbering.Assign(items, NumberPattern.Parse("{rum}-{nr}"), 1, Restart.PerRoom, []).Assigned.Values);
    }

    [Fact]
    public void Objekt_utan_rum_redovisas_nar_monstret_kraver_rum()
    {
        var r = Numbering.Assign([Item(1, room: "")], NumberPattern.Parse("{rum}-{nr}"), 1, Restart.PerRoom, []);
        Assert.Empty(r.Assigned);
        Assert.Equal([1L], r.WithoutRoom);
    }

    [Theory]
    [InlineData("{plan}")]
    [InlineData("{våning}-{nr}")]
    [InlineData("{rum:3}-{nr}")]
    [InlineData("{nr")]
    [InlineData("")]
    public void Felaktigt_monster_avvisas(string p) => Assert.Throws<FormatException>(() => NumberPattern.Parse(p));

    [Fact]
    public void Kabellangd_samma_plan()
    {
        // 2,4 upp + 10 + 5 + 0,7 ned = 18,1; +10 % = 19,91; +5 = 24,91
        var len = Cable.Estimate(new(0, 0, 0.3, 0), new(10, -5, 2, 0), new(2.7, 5, 10));
        Assert.Equal(24.91, len, 6);
    }

    [Fact]
    public void Kabellangd_mellan_plan_och_narmaste_rack()
    {
        var s = new CableSettings(2.7, 0, 0);
        var outlet = new CablePoint(0, 0, 3.9, 3.6);
        var racks = new CablePoint[] { new(0, 0, 2, 0), new(20, 0, 5.6, 3.6) };
        Assert.Equal(2.4 + 3.6 + 0.7, Cable.Estimate(outlet, racks[0], s), 6);
        Assert.Equal(0, Cable.Nearest(outlet, racks, s).Rack);
    }

    [Fact]
    public void Kontroll_hittar_fel()
    {
        var f = Checks.Run([
            new(1, 7, "A1", "P", "1", 0, 0, 0), new(2, 7, "a1 ", "P", "1", 5, 0, 0),
            new(3, 7, "", "P", "", 5.01, 0, 0), new(4, 8, "A4", "P", "1", 5, 0, 0)]);
        Assert.Equal(
            [(1L, "Samma nummer på 2 objekt"), (2, "Ligger ovanpå likadant objekt"), (2, "Samma nummer på 2 objekt"),
             (3, "Hittar inget rum"), (3, "Ligger ovanpå likadant objekt"), (3, "Saknar nummer")],
            f.Select(x => (x.Id, x.Problem)).OrderBy(x => x.Id).ThenBy(x => x.Problem, StringComparer.Ordinal));
    }

    [Fact]
    public void Csv_for_svensk_excel()
        => Assert.Equal("Rum;Längd\r\n\"a;\"\"b\"\"\";12,5\r\n", Csv.Build(["Rum", "Längd"], [["a;\"b\"", 12.5]]));

    [Fact]
    public void Tal_och_naturlig_sortering()
    {
        Assert.True(Numbers.TryParse("2,7", out var a) && Numbers.TryParse("2.7", out var b) && a == b);
        Assert.False(Numbers.TryParse("NaN", out _));
        Assert.Equal(["A2", "A10", "B1"], new[] { "B1", "A10", "A2" }.Order(NaturalComparer.Instance));
    }
}
