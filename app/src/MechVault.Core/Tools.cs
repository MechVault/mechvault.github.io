using System.Globalization;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace MechVault.Core;

public sealed record PatchChange(string Name, string Kind, string Dir, string Text);

public sealed record Patch(string Id, string Date, string Title, string? Url, List<PatchChange> Changes);

public sealed record LineupRow(string Name, string Tier, double Score, string Rank, bool Owned);

public sealed record BuildRow(string Weapon, string Type, string Tier, double Score, bool Owned, string Why);

public sealed record CounterRow(string Name, string Tier, double Score, string Why, bool Owned);

public sealed record NerfRisk(string Level, int Points, List<string> Why);

public sealed record PlanRow(string Name, string Kind, string From, string To, double C, double A, double B, double Days, double Gain, double CumDays, int Miss);

public sealed record PlanResult(List<PlanRow> Rows, List<string> Skipped);

public sealed record OfferResult(double ValueDays, double? CostDays, List<string> Lines, string Verdict, int Kind);

public sealed record SpendRow(string Goal, double Before, double After);

public sealed record MonthRow(string Month, double GainC, double SpendC, double GainA, double SpendA);

public sealed class Toolkit
{
    readonly Env _env;
    readonly MechDb _mechs;
    readonly CostTable _costs;
    public List<Patch> Patches { get; } = new();

    public Toolkit(Env env, MechDb mechs, CostTable costs) { _env = env; _mechs = mechs; _costs = costs; }

    string T(string k, params object?[] a) => _env.T(k, a);
    bool It => _env.L.Lang == "it";

    public Dictionary<string, List<string>> KnownBuilds { get; } = new(StringComparer.OrdinalIgnoreCase);

    public void Load(string calcDir)
    {
        LoadBuilds(calcDir);
        LoadPatches(calcDir);
    }

    void LoadBuilds(string calcDir)
    {
        KnownBuilds.Clear();
        var f = Path.Combine(calcDir, "builds.json");
        if (!File.Exists(f)) return;
        try
        {
            if (JsonNode.Parse(Json.ReadText(f))?["builds"] is not JsonObject o) return;
            foreach (var (k, v) in o)
                if (v is JsonArray a) KnownBuilds[k] = a.Select(x => x?.ToString() ?? "").Where(x => x != "").ToList();
        }
        catch { }
    }

    public Dictionary<string, string> Settled { get; } = new(StringComparer.OrdinalIgnoreCase);

    void LoadPatches(string calcDir)
    {
        Patches.Clear();
        Settled.Clear();
        var f = Path.Combine(calcDir, "patches.json");
        if (!File.Exists(f)) return;
        try
        {
            var root = JsonNode.Parse(Json.ReadText(f));
            if (root?["settled"] is JsonObject so)
                foreach (var (k, v) in so)
                    if (v is JsonObject vo) Settled[k] = (It ? vo["it"]?.ToString() : null) ?? vo["en"]?.ToString() ?? "";
            if (root?["patches"] is not JsonArray arr) return;
            foreach (var n in arr)
            {
                if (n is not JsonObject o) continue;
                var ch = new List<PatchChange>();
                if (o["changes"] is JsonArray ca)
                    foreach (var c in ca)
                        if (c is JsonObject co)
                            ch.Add(new PatchChange(co["name"]?.ToString() ?? "", co["kind"]?.ToString() ?? "", co["dir"]?.ToString() ?? "change",
                                (It ? co["it"]?.ToString() : null) ?? co["en"]?.ToString() ?? ""));
                Patches.Add(new Patch(o["id"]?.ToString() ?? "", o["date"]?.ToString() ?? "",
                    (It ? o["it"]?.ToString() : null) ?? o["en"]?.ToString() ?? "", o["url"]?.ToString(), ch));
            }
        }
        catch { }
    }

    public static (string Name, int? Energy) SplitName(string raw)
    {
        var s = (raw ?? "").Trim();
        var m = Regex.Match(s, @"^(.*?)\s+(\d{1,2})$");
        return m.Success ? (m.Groups[1].Value.Trim(), int.Parse(m.Groups[2].Value, CultureInfo.InvariantCulture)) : (s, null);
    }

    public HangarItem Resolve(string raw, int? star = null, int? lvl = null)
    {
        var (name, en) = SplitName(raw);
        var mk = _mechs.Find(name);
        if (mk is not null && _mechs.Find(raw) == mk) return new HangarItem { Name = mk, Kind = "mech", Star = star, Lvl = lvl };
        var wk = _mechs.FindWeapon(raw);
        if (wk is not null) return new HangarItem { Name = wk, Kind = "weapon", Star = star, Lvl = lvl, Energy = en };
        if (mk is not null) return new HangarItem { Name = mk, Kind = "mech", Star = star, Lvl = lvl };
        return new HangarItem { Name = name, Kind = "", Star = star, Lvl = lvl, Energy = en };
    }

    public static string RankText(HangarItem h) =>
        h.Star is { } s ? (h.Lvl is { } l ? $"★{s} lvl {l}" : $"★{s}") : "";

    public bool Owns(IEnumerable<HangarItem> hangar, string? name)
    {
        if (string.IsNullOrWhiteSpace(name)) return false;
        var mk = _mechs.Find(name);
        var wk = _mechs.FindWeapon(name);
        foreach (var h in hangar)
        {
            if (mk is not null && h.Kind == "mech" && string.Equals(h.Name, mk, StringComparison.OrdinalIgnoreCase)) return true;
            if (wk is not null && h.Kind == "weapon" && string.Equals(h.Name, wk, StringComparison.OrdinalIgnoreCase))
            {
                var (_, en) = SplitName(name);
                if (en is null || h.Energy is null || h.Energy == en) return true;
            }
        }
        return false;
    }

    Rating? RatingFor(HangarItem h)
    {
        if (h.Star is { } s) return _mechs.RatingAt(h.Name, s, h.Lvl ?? 1).R ?? (_mechs.Ratings(6).TryGetValue(h.Name, out var r6) ? r6 : null);
        return _mechs.Ratings(6).TryGetValue(h.Name, out var r) ? r : null;
    }

    public List<LineupRow> Lineup(List<HangarItem> hangar, int n = 5)
    {
        var mine = hangar.Where(h => h.Kind == "mech").ToList();
        if (mine.Count > 0)
            return mine.Select(h => (h, r: RatingFor(h))).Where(x => x.r is not null)
                .OrderByDescending(x => x.r!.Score).ThenBy(x => x.h.Name, StringComparer.Ordinal).Take(n)
                .Select(x => new LineupRow(x.h.Name, x.r!.Tier, x.r.Score, RankText(x.h), true)).ToList();
        return _mechs.Ratings(6).OrderByDescending(p => p.Value.Score).ThenBy(p => p.Key, StringComparer.Ordinal).Take(n)
            .Select(p => new LineupRow(p.Key, p.Value.Tier, p.Value.Score, "", false)).ToList();
    }

    static readonly Dictionary<string, string[]> RoleTypes = new(StringComparer.OrdinalIgnoreCase)
    {
        ["Tank"] = new[] { "Close Quarters", "Assault", "Heavy Duty", "Beam" },
        ["Scout"] = new[] { "Close Quarters", "Assault", "Beam" },
        ["Attacker"] = new[] { "Missile", "Sniper", "Heavy Duty", "Assault" },
        ["Support"] = new[] { "Assault", "Missile", "Guided", "Barrage" },
    };

    public List<BuildRow> Builds(string mech, List<HangarItem> hangar, int n = 4)
    {
        var mk = _mechs.Find(mech);
        if (mk is null) return new();
        var m = _mechs.Mechs[mk];
        var pref = RoleTypes.TryGetValue(m.Role ?? "", out var p) ? p : Array.Empty<string>();
        var owned = hangar.Where(h => h.Kind == "weapon").Select(h => h.Name).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var pool = owned.Count > 0 ? _mechs.Weapons.Values.Where(w => owned.Contains(w.Name)) : _mechs.Weapons.Values;
        var res = new List<BuildRow>();
        if (KnownBuilds.TryGetValue(mk, out var known))
            foreach (var kn in known)
            {
                var wk = _mechs.FindWeapon(kn);
                if (wk is null || !_mechs.Weapons.TryGetValue(wk, out var kw) || res.Any(r => r.Weapon == wk)) continue;
                res.Add(new BuildRow(kw.Name, kw.Type, MechDb.TierOf(kw.G), kw.G, owned.Contains(kw.Name), T("build provata dai giocatori")));
            }
        var rows = new List<(BuildRow Row, double Rank)>();
        foreach (var w in pool)
        {
            if (res.Any(r => r.Weapon == w.Name)) continue;
            double rank = w.G;
            var fit = Array.IndexOf(pref, w.Type);
            string why;
            if (fit >= 0) { rank += 12 - fit * 3; why = T("adatta a un {0}", _mechs.WW(m.Role)); }
            else why = T("buona in generale");
            rows.Add((new BuildRow(w.Name, w.Type, MechDb.TierOf(w.G), w.G, owned.Contains(w.Name), why), rank));
        }
        res.AddRange(rows.OrderByDescending(x => x.Rank).ThenBy(x => x.Row.Weapon, StringComparer.Ordinal).Take(Math.Max(0, n - res.Count)).Select(x => x.Row));
        return res;
    }

    double[] Axes(string k) => _mechs.Abilities.TryGetValue(k, out var a) ? a.Ax : new double[5];

    public List<CounterRow> Counters(string enemy, List<HangarItem> hangar, int n = 5)
    {
        var ek = _mechs.Find(enemy);
        if (ek is null) return new();
        var e = Axes(ek);
        var names = new[] { T("sopravvivenza"), T("danno"), T("controllo"), T("mobilità"), T("squadra") };
        var rules = new (int Enemy, int Mine, string Why)[]
        {
            (1, 0, T("regge il suo danno")),
            (3, 2, T("lo blocca anche se scappa")),
            (0, 2, T("lo disattiva prima che si salvi")),
            (0, 1, T("lo abbatte dopo lo scudo")),
            (2, 0, T("resiste ai suoi effetti")),
            (4, 1, T("punisce chi supporta la squadra")),
            (4, 3, T("arriva sui supporti alle spalle")),
        };
        var owned = hangar.Where(h => h.Kind == "mech").Select(h => h.Name).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var res = new List<(CounterRow Row, double S)>();
        foreach (var (k, r) in _mechs.Ratings(6))
        {
            if (string.Equals(k, ek, StringComparison.OrdinalIgnoreCase)) continue;
            var x = Axes(k);
            double best = 0, sum = 0; var why = "";
            foreach (var (ei, mi, w) in rules)
            {
                var v = e[ei] / 10.0 * x[mi] / 10.0;
                sum += v;
                if (v > best) { best = v; why = w; }
            }
            var s = sum * 60 + r.Score * 0.4 + (owned.Contains(k) ? 4 : 0);
            if (best <= 0.15) continue;
            res.Add((new CounterRow(k, r.Tier, r.Score, why, owned.Contains(k)), s));
        }
        return res.OrderByDescending(x => x.S).ThenBy(x => x.Row.Name, StringComparer.Ordinal).Take(n).Select(x => x.Row).ToList();
    }

    public NerfRisk Risk(string name)
    {
        var why = new List<string>(); var pts = 0;
        var use = _mechs.ItemUse(name);
        if (use is null) return new NerfRisk(T("sconosciuto"), 0, why);
        if (use.Score >= 90) { pts += 3; why.Add(T("tra i più forti del gioco ({0}/100)", use.Score)); }
        else if (use.Score >= 80) { pts += 2; why.Add(T("molto forte ({0}/100)", use.Score)); }
        else if (use.Score >= 72) pts += 1;
        var last = Patches.FirstOrDefault(p => p.Changes.Any(c => string.Equals(c.Name, use.Name, StringComparison.OrdinalIgnoreCase)));
        var ch = last?.Changes.First(c => string.Equals(c.Name, use.Name, StringComparison.OrdinalIgnoreCase));
        if (ch is not null)
        {
            if (ch.Dir == "nerf") { pts -= 3; why.Add(T("appena nerfato ({0})", last!.Date)); }
            else if (ch.Dir == "buff" && use.Score >= 70) { pts += 2; why.Add(T("appena buffato ({0}): i buff forti spesso vengono ritoccati", last!.Date)); }
            else if (ch.Dir == "new" && use.Score >= 80) { pts += 2; why.Add(T("appena uscito e già in cima: le novità forti spesso vengono ritoccate")); }
        }
        if (Settled.TryGetValue(use.Name, out var st)) { pts = Math.Min(pts, 1); why.Clear(); why.Add(st); }
        var lvl = pts >= 4 ? T("alto") : pts >= 2 ? T("medio") : T("basso");
        if (why.Count == 0) why.Add(T("niente fa pensare a un nerf"));
        return new NerfRisk(lvl, pts, why);
    }

    public List<(Patch Patch, PatchChange Change)> PatchesFor(IEnumerable<string> names)
    {
        var set = names.ToHashSet(StringComparer.OrdinalIgnoreCase);
        return Patches.SelectMany(p => p.Changes.Where(c => set.Contains(c.Name)).Select(c => (p, c))).ToList();
    }

    static string Grp(string kind, string rarity, int energy) => CostTable.Group(kind, rarity.ToLowerInvariant(), energy);

    public PlanResult Plan(List<HangarItem> hangar, double rc, double ra, (int S, int L) target)
    {
        var rows = new List<PlanRow>(); var skipped = new List<string>();
        foreach (var h in hangar)
        {
            if (h.Kind is not ("mech" or "weapon")) { skipped.Add(T("{0}: non lo riconosco", h.Name)); continue; }
            if (h.Star is not { } s) { skipped.Add(T("{0}: scrivi stella e livello per pianificarlo", h.Name)); continue; }
            var l = h.Lvl ?? 1;
            if (s > target.S || (s == target.S && l >= target.L)) continue;
            string grp; double gain;
            if (h.Kind == "mech")
            {
                var m = _mechs.Mechs[h.Name];
                if (string.IsNullOrEmpty(m.Rarity)) { skipped.Add(T("{0}: rarità sconosciuta", h.Name)); continue; }
                grp = Grp("mech", m.Rarity!, 0);
                var a = _mechs.RatingAt(h.Name, s, l).R; var b = _mechs.RatingAt(h.Name, target.S, target.L).R;
                gain = a is not null && b is not null ? Math.Max(0, b.Score - a.Score) : StepGain(h.Name, s, l, target);
            }
            else
            {
                var w = _mechs.Weapons[h.Name];
                if (h.Energy is not { } en) { skipped.Add(T("{0}: scrivi l'energia (es. {0} 12) per pianificarla", h.Name)); continue; }
                grp = Grp("weapon", w.Rarity, en);
                gain = StepGain(h.Name, s, l, target);
            }
            var (c, bp, ac, miss) = _costs.UpgSum(_env, grp, (s, l), target);
            var days = (rc > 0 ? c / rc : 0) + (ra > 0 ? ac / ra : 0);
            rows.Add(new PlanRow(h.Name, h.Kind, $"★{s} lvl {l}", $"★{target.S} lvl {target.L}", c, ac, bp, days, gain, 0, miss));
        }
        var ordered = rows.OrderByDescending(r => r.Days > 0 ? r.Gain / r.Days : r.Gain * 1000).ThenBy(r => r.Name, StringComparer.Ordinal).ToList();
        double cum = 0;
        for (var i = 0; i < ordered.Count; i++) { cum += ordered[i].Days; ordered[i] = ordered[i] with { CumDays = cum }; }
        return new PlanResult(ordered, skipped);
    }

    static int StepIndex(int s, int l) => (s - 1) * 7 + (l - 1);

    double StepGain(string name, int s, int l, (int S, int L) t)
    {
        var u = _mechs.ItemUse(name);
        var g = u?.Score ?? 50;
        var frac = (StepIndex(t.S, t.L) - StepIndex(s, l)) / (double)StepIndex(6, 7);
        return Math.Round(g * 0.3 * frac, 1);
    }

    public sealed record OfferInput(double Price, double Credits, double Acoins, string Items);

    public static (string Name, int? Star) SplitStar(string raw)
    {
        var s = (raw ?? "").Trim();
        var m = Regex.Match(s, @"(?:★\s*(\d)|(\d)\s*(?:★|\*|stelle|stella|stars?|estrellas?)(?=\s|$))", RegexOptions.IgnoreCase);
        if (!m.Success) return (s, null);
        var v = int.Parse(m.Groups[1].Success ? m.Groups[1].Value : m.Groups[2].Value, CultureInfo.InvariantCulture);
        var rest = (s[..m.Index] + " " + s[(m.Index + m.Length)..]).Trim();
        rest = Regex.Replace(rest, @"\s+", " ");
        return (rest, v is >= 1 and <= 6 ? v : null);
    }

    public OfferResult Offer(OfferInput i, double rc, double ra, List<HangarItem> hangar)
    {
        var lines = new List<string>();
        double days = 0;
        if (i.Credits > 0 && rc > 0) { days += i.Credits / rc; lines.Add(T("{0} crediti = ~{1} di grind.", _env.Fmt(i.Credits), _env.EtaFine(i.Credits / rc))); }
        if (i.Acoins > 0 && ra > 0) { days += i.Acoins / ra; lines.Add(T("{0} A-coin = ~{1} di grind.", _env.Fmt(i.Acoins), _env.EtaFine(i.Acoins / ra))); }
        foreach (var raw in (i.Items ?? "").Split(new[] { ',', ';', '\n' }, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            var (nm, star) = SplitStar(raw);
            var use = _mechs.ItemUse(nm);
            if (use is null) { lines.Add(T("{0}: non lo conosco, non è contato.", raw)); continue; }
            var (_, en) = SplitName(nm);
            var mine = hangar.FirstOrDefault(h => h.Kind == use.Kind && string.Equals(h.Name, use.Name, StringComparison.OrdinalIgnoreCase)
                && (use.Kind == "mech" || en is null || h.Energy is null || h.Energy == en));
            var s = star ?? 1;
            var note = star is null ? " " + T("(stelle non scritte: conto ★1)") : "";
            if (mine is not null && (mine.Star ?? 1) >= s) { lines.Add(T("{0}: ce l'hai già, doppione: vale 0.", use.Name)); continue; }
            double d = 0;
            var parts = new List<string>();
            var energy = en ?? mine?.Energy;
            var rarity = use.Kind == "mech" ? _mechs.Mechs[use.Name].Rarity : _mechs.Weapons[use.Name].Rarity;
            string? grp = null;
            if (!string.IsNullOrEmpty(rarity))
            {
                if (use.Kind == "mech") grp = Grp("mech", rarity!, 0);
                else if (energy is { } e) grp = Grp("weapon", rarity!, e);
            }
            if (use.Kind == "weapon" && energy is null) parts.Add(T("scrivi l'energia (es. {0} 12) per contare le stelle", use.Name));
            double UpDays((int, int) a, (int, int) b, out double c, out double ac)
            {
                c = 0; ac = 0;
                if (grp is null) return 0;
                (c, _, ac, _) = _costs.UpgSum(_env, grp, a, b);
                return (rc > 0 ? c / rc : 0) + (ra > 0 ? ac / ra : 0);
            }
            (int, int) from;
            if (mine is not null) from = (mine.Star ?? 1, mine.Lvl ?? 1);
            else
            {
                var hub = CostTable.Rarities.FirstOrDefault(r => string.Equals(r.K, rarity, StringComparison.OrdinalIgnoreCase))?.Min ?? 1;
                from = (hub, 1);
                if (use.Kind == "mech" && _mechs.Mechs[use.Name].GearHub is { Amount: { } am } gh && (gh.Currency == "acoins" ? ra : rc) > 0)
                {
                    var pd = am / (gh.Currency == "acoins" ? ra : rc);
                    if (s < hub)
                    {
                        var missing = UpDays((s, 1), (hub, 1), out _, out _);
                        pd = Math.Max(0, pd - missing);
                        parts.Add(T("{0} {1} nel Gear Hub a ★{2}, meno i potenziamenti che mancano", _env.Fmt(am), _env.CurName(gh.Currency), hub));
                        from = (s, 1);
                    }
                    else parts.Add(T("{0} {1} nel Gear Hub", _env.Fmt(am), _env.CurName(gh.Currency)));
                    d += pd;
                }
                else { lines.Add(T("{0}: fascia {1}, ma non conosco il prezzo nel Gear Hub: non è contato.", use.Name, use.Tier)); continue; }
            }
            if (s > from.Item1 && grp is not null)
            {
                d += UpDays(from, (s, 1), out var c, out var ac);
                parts.Add(T("da ★{0} a ★{1}: {2} crediti e {3} A-coin di potenziamenti", from.Item1, s, _env.Fmt(c), _env.Fmt(ac)));
            }
            d *= use.U;
            days += d;
            var head = mine is null ? T("{0} ★{1}, fascia {2}", use.Name, s, use.Tier) : T("{0}: potenziamento a ★{1}, fascia {2}", use.Name, s, use.Tier);
            lines.Add(head + note + " · " + string.Join(" · ", parts) + " · " + T("vale ~{0} di grind per te.", _env.EtaFine(d)));
        }
        string verdict; int kind;
        if (days <= 0) { verdict = T("Scrivi cosa contiene l'offerta."); kind = 0; }
        else if (i.Price > 0)
        {
            lines.Add(T("Ogni unità di valuta pagata ti risparmia ~{0} di grind.", _env.EtaFine(days / i.Price)));
            verdict = T("Vale ~{0} di grind. Decidi tu se il tuo tempo vale questo prezzo: i soldi spesi non tornano.", _env.EtaFine(days)); kind = 2;
        }
        else { verdict = T("Vale ~{0} di grind.", _env.EtaFine(days)); kind = 2; }
        return new OfferResult(days, null, lines, verdict, kind);
    }

    public List<SpendRow> SpendImpact(List<GoalStat> goals, string cur, double amount, double rate)
    {
        var res = new List<SpendRow>();
        if (rate <= 0) return res;
        var extra = amount / rate;
        foreach (var g in goals)
        {
            if (g.Goal.Done || g.Goal.Currency != cur) continue;
            res.Add(new SpendRow(g.Goal.Name, g.Days, g.Days + extra));
        }
        return res;
    }

    public List<MonthRow> Months(AccountData d, int n = 6)
    {
        var now = _env.Now();
        var res = new List<MonthRow>();
        for (var k = n - 1; k >= 0; k--)
        {
            var start = new DateTime(now.Year, now.Month, 1).AddMonths(-k);
            var end = start.AddMonths(1);
            double gc = 0, sc = 0, ga = 0, sa = 0;
            foreach (var e in d.Events)
            {
                if (e.Kind == "init") continue;
                var t = e.Time;
                if (t < start || t >= end) continue;
                if (e.Cur == "credits") { if (e.Delta > 0) gc += e.Delta; else sc -= e.Delta; }
                else { if (e.Delta > 0) ga += e.Delta; else sa -= e.Delta; }
            }
            res.Add(new MonthRow(start.ToString("MMM yyyy", _env.C), gc, sc, ga, sa));
        }
        return res;
    }

    public List<string> CrateSummary(List<CrateLogEntry> log)
    {
        var lines = new List<string>();
        foreach (var cur in new[] { "acoins", "credits" })
        {
            var l = log.Where(x => x.Cur == cur).ToList();
            if (l.Count == 0) continue;
            var spent = l.Sum(x => x.Spent);
            var got = l.Count(x => x.Got);
            lines.Add(T("{0} Crate Rush a {1}: spesi {2} {1}, premio preso {3} volte.", l.Count, _env.CurName(cur), _env.Fmt(spent), got));
            var withExp = l.Where(x => x.Got && x.Expected is > 0).ToList();
            if (withExp.Count > 0)
            {
                var ratio = withExp.Sum(x => x.Spent) / withExp.Sum(x => x.Expected!.Value);
                lines.Add(ratio <= 1
                    ? T("Fortuna: hai speso il {0} della media attesa.", _env.Pct(ratio))
                    : T("Sfortuna: hai speso {0} volte la media attesa.", ratio.ToString("0.##", _env.C)));
            }
        }
        return lines;
    }
}
