using MechVault.Core;

namespace MechVault.Tests;

public class ToolsTests
{
    readonly Env _env = Fixture.Env();

    MechDb Mechs()
    {
        var m = new MechDb(_env);
        m.Load(Fixture.CalcDir, null, null);
        return m;
    }

    CostTable Costs()
    {
        var c = new CostTable();
        c.Load(Fixture.CalcDir, null);
        return c;
    }

    Toolkit Tk()
    {
        var t = new Toolkit(_env, Mechs(), Costs());
        t.LoadPatches(Fixture.CalcDir);
        return t;
    }

    [Fact]
    public void SplitAndResolve()
    {
        Assert.Equal(("Skycracker", (int?)12), Toolkit.SplitName(" Skycracker 12 "));
        Assert.Equal(("Redox", (int?)null), Toolkit.SplitName("Redox"));
        var tk = Tk();
        var w = tk.Resolve("skycracker 12", 3, 2);
        Assert.Equal(("Skycracker", "weapon", 12, 3, 2), (w.Name, w.Kind, w.Energy, w.Star, w.Lvl));
        var m = tk.Resolve("redox");
        Assert.Equal(("Redox", "mech"), (m.Name, m.Kind));
        Assert.Equal("Stasis Beam", tk.Resolve("Statis Beam").Name);
        Assert.Equal("", tk.Resolve("Nonexistent Thing").Kind);
        Assert.Equal("★4 lvl 3", Toolkit.RankText(new HangarItem { Star = 4, Lvl = 3 }));
        Assert.Equal("", Toolkit.RankText(new HangarItem()));
    }

    [Fact]
    public void OwnsMatchesEnergyOnlyWhenGiven()
    {
        var tk = Tk();
        var h = new List<HangarItem> { tk.Resolve("Skycracker 12"), tk.Resolve("Redox") };
        Assert.True(tk.Owns(h, "Redox"));
        Assert.True(tk.Owns(h, "Skycracker"));
        Assert.True(tk.Owns(h, "Skycracker 12"));
        Assert.False(tk.Owns(h, "Skycracker 10"));
        Assert.False(tk.Owns(h, "Fortshell"));
        Assert.False(tk.Owns(h, ""));
    }

    [Fact]
    public void LineupUsesHangarWhenPresent()
    {
        var tk = Tk();
        var all = tk.Lineup(new());
        Assert.Equal(5, all.Count);
        Assert.Equal("Redox", all[0].Name);
        Assert.All(all, r => Assert.False(r.Owned));
        Assert.True(all.Zip(all.Skip(1)).All(p => p.First.Score >= p.Second.Score));
        var mine = tk.Lineup(new() { tk.Resolve("Fortshell"), tk.Resolve("Onyx"), tk.Resolve("Skycracker 12") });
        Assert.Equal(new[] { "Fortshell", "Onyx" }, mine.Select(r => r.Name).ToArray());
        Assert.All(mine, r => Assert.True(r.Owned));
    }

    [Fact]
    public void BuildsRestrictToOwnedWeapons()
    {
        var tk = Tk();
        Assert.Empty(tk.Builds("Nonexistent Thing", new()));
        var all = tk.Builds("Orion", new());
        Assert.Equal(4, all.Count);
        Assert.Contains(all, b => b.Weapon == "Skycracker");
        var mine = tk.Builds("Orion", new() { tk.Resolve("Skycracker 12"), tk.Resolve("Railgun 16") });
        Assert.Equal(new[] { "Railgun", "Skycracker" }.OrderBy(x => x), mine.Select(b => b.Weapon).OrderBy(x => x));
        Assert.All(mine, b => Assert.True(b.Owned));
    }

    [Fact]
    public void CountersExcludeEnemyAndPreferOwned()
    {
        var tk = Tk();
        Assert.Empty(tk.Counters("Nonexistent Thing", new()));
        var c = tk.Counters("Voidghost", new());
        Assert.NotEmpty(c);
        Assert.DoesNotContain(c, r => r.Name == "Voidghost");
        Assert.All(c, r => Assert.False(string.IsNullOrEmpty(r.Why)));
    }

    [Fact]
    public void RiskReflectsPatches()
    {
        var tk = Tk();
        Assert.NotEmpty(tk.Patches);
        var fort = tk.Risk("Fortshell");
        var outlaw = tk.Risk("Outlaw");
        Assert.True(fort.Points >= 4);
        Assert.Equal("high", fort.Level);
        Assert.True(outlaw.Points < fort.Points);
        Assert.Contains(outlaw.Why, w => w.StartsWith("just nerfed"));
        Assert.Equal(0, tk.Risk("Nonexistent Thing").Points);
        Assert.Contains(tk.PatchesFor(new[] { "Outlaw", "Gemini" }), x => x.Change.Name == "Gemini" && x.Change.Dir == "nerf");
    }

    [Fact]
    public void PlanOrdersAndSkips()
    {
        var tk = Tk();
        var h = new List<HangarItem>
        {
            tk.Resolve("Redox", 3, 1),
            tk.Resolve("Fortshell", 6, 7),
            tk.Resolve("Skycracker"),
            tk.Resolve("Skycracker 12", 3, 1),
            tk.Resolve("Onyx"),
            tk.Resolve("Nonexistent Thing", 1, 1),
        };
        h[2].Star = 2;
        var p = tk.Plan(h, 200000, 100, (6, 7));
        Assert.Equal(3, p.Skipped.Count);
        Assert.Equal(new[] { "Redox", "Skycracker" }.OrderBy(x => x), p.Rows.Select(r => r.Name).OrderBy(x => x));
        Assert.All(p.Rows, r => Assert.True(r.Days > 0 && r.Gain > 0));
        Assert.Equal(p.Rows.Sum(r => r.Days), p.Rows[^1].CumDays, 6);
        Assert.True(p.Rows[0].Gain / p.Rows[0].Days >= p.Rows[1].Gain / p.Rows[1].Days);
    }

    [Fact]
    public void OfferCountsOnlyUsefulItems()
    {
        var tk = Tk();
        var good = tk.Offer(new Toolkit.OfferInput(100, "acoins", 1000000, 0, ""), 100000, 100, new());
        Assert.Equal(10, good.ValueDays, 6);
        Assert.Equal(1, good.CostDays!.Value, 6);
        Assert.Equal(1, good.Kind);
        var bad = tk.Offer(new Toolkit.OfferInput(1000, "acoins", 100000, 0, ""), 100000, 100, new());
        Assert.Equal(3, bad.Kind);
        var empty = tk.Offer(new Toolkit.OfferInput(10, "money", 0, 0, ""), 100000, 100, new());
        Assert.Equal(0, empty.Kind);
        var owned = new List<HangarItem> { tk.Resolve("Redox") };
        var dup = tk.Offer(new Toolkit.OfferInput(10, "money", 100000, 0, "Redox, Nonexistent Thing"), 100000, 100, owned);
        Assert.Equal(1, dup.ValueDays, 6);
        Assert.Contains(dup.Lines, l => l.StartsWith("Redox:"));
        Assert.Contains(dup.Lines, l => l.StartsWith("Nonexistent Thing:"));
    }

    [Fact]
    public void ForecastMath()
    {
        var tk = Tk();
        var (ok, need, per, final) = tk.Forecast(1000, 400, 50, 10);
        Assert.False(ok);
        Assert.Equal(600, need);
        Assert.Equal(60, per);
        Assert.Equal(900, final);
        Assert.True(tk.Forecast(1000, 400, 60, 10).Ok);
        Assert.Equal(0, tk.Forecast(100, 400, 0, 0).Need);
    }

    [Fact]
    public void MonthsCoverRequestedRange()
    {
        var tk = Tk();
        var m = tk.Months(Fixture.MainAccount(), 6);
        Assert.Equal(6, m.Count);
        Assert.All(m, r => Assert.True(r.GainC >= 0 && r.SpendC >= 0 && r.GainA >= 0 && r.SpendA >= 0));
        Assert.Equal(Fixture.Now.ToString("MMM yyyy", _env.C), m[^1].Month);
    }

    [Fact]
    public void CrateMainPrizeInHangarIsWorthless()
    {
        var mechs = Mechs();
        var d = Fixture.MainAccount();
        var an = new CrateAnalyzer(_env, new Stats(_env, d), Costs(), mechs);
        CrateInput Input() => new()
        {
            Name = "Mimicker", SpinInCredits = false, DirectInAcoins = false, Spin = _env.Fmt(1000), Direct = _env.Fmt(937500),
            Pity = _env.Fmt(7000), P = "1", CountUpgrades = false,
        };
        var free = an.Analyze(Input());
        var i = Input();
        i.Hangar = new() { new HangarItem { Name = "Mimicker", Kind = "mech" } };
        var dup = an.Analyze(i);
        Assert.DoesNotContain(free.Lines, l => l.Contains("duplicate"));
        Assert.Contains(dup.Lines, l => l.Contains("duplicate"));
    }
}
