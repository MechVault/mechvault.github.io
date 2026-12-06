using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using MechVault.Core;
using static MechVault.App.Ui;

namespace MechVault.App.Views;

public partial class MainWindow
{
    static readonly Dictionary<string, string> TierColor = new() { ["S"] = "#FFD60A", ["A"] = "#30D158", ["B"] = "#64D2FF", ["C"] = "#FF9F0A", ["D"] = "#FF453A" };

    static string TierFg(string tier) => TierColor.TryGetValue(tier, out var c) ? c : "#B8FFFFFF";

    Toolkit Tk => S.Tools;

    void WireNewTools()
    {
        NavHangar.IsCheckedChanged += (_, _) => { if (NavHangar.IsChecked == true) ShowPage("PageHangar"); };
        NavMeta.IsCheckedChanged += (_, _) => { if (NavMeta.IsChecked == true) ShowPage("PageMeta"); };
        HgAdd.Click += (_, _) => AddHangar();
        HgName.KeyDown += (_, e) => { if (e.Key == Avalonia.Input.Key.Enter) AddHangar(); };
        BdMech.TextChanged += (_, _) => RenderBuilds();
        PlStar.TextChanged += (_, _) => RenderPlan();
        PlLvl.TextChanged += (_, _) => RenderPlan();
        CoEnemy.TextChanged += (_, _) => RenderCounters();
        RkName.TextChanged += (_, _) => RenderRiskOne();
        foreach (var tb in new[] { OfPrice, OfCred, OfAc, OfItems }) tb.TextChanged += (_, _) => RenderOffer();
        foreach (var r in OfPriceCur.Children.OfType<RadioButton>()) r.IsCheckedChanged += (_, _) => RenderOffer();
        SpAmount.TextChanged += (_, _) => RenderSpend();
        foreach (var r in SpCur.Children.OfType<RadioButton>()) r.IsCheckedChanged += (_, _) => RenderSpend();
        foreach (var tb in new[] { EvNeed, EvHave, EvRate, EvDays }) tb.TextChanged += (_, _) => RenderEvent();
        foreach (var r in EvCur.Children.OfType<RadioButton>()) r.IsCheckedChanged += (_, _) => RenderEvent();
        ClSave.Click += (_, _) => SaveCrateLog();
        BtnShareGoals.Click += async (_, _) => await ShareGoals();
    }

    void RenderNewTools()
    {
        RenderHangar();
        RenderMeta();
        RenderOffer();
        RenderSpend();
        RenderEvent();
        RenderDiary();
        RenderCrateLog();
    }

    static TextBlock Line(string text, string fg = "#B8FFFFFF", double size = 13) => Text(text, fg, size, true);

    static Border Row(Control left, Control? right = null)
    {
        var d = new DockPanel();
        if (right is not null) { DockPanel.SetDock(right, Dock.Right); d.Children.Add(right); }
        d.Children.Add(left);
        return new Border { Child = d, Padding = new Thickness(12, 9), Margin = new Thickness(0, 0, 0, 6), CornerRadius = new CornerRadius(14), Background = B("#0AFFFFFF"), BorderBrush = B("#14FFFFFF"), BorderThickness = new Thickness(1) };
    }

    static StackPanel Two(string a, string b, string fa = "#F5F5F7", string fb = "#7AFFFFFF")
    {
        var sp = new StackPanel();
        sp.Children.Add(Text(a, fa, 14, true, FontWeight.SemiBold));
        if (b != "") sp.Children.Add(Text(b, fb, 12, true));
        return sp;
    }

    static TextBlock Badge(string tier, double score) => Text($"{tier} {score:0}", TierFg(tier), 14, false, FontWeight.Bold);

    void AddHangar()
    {
        var raw = (HgName.Text ?? "").Trim();
        if (raw == "") return;
        var star = Num.ParseIntIn(HgStar.Text, 1, 6);
        var lvl = Num.ParseIntIn(HgLvl.Text, 1, 7);
        var h = Tk.Resolve(raw, star, lvl);
        var dup = S.D.Hangar.FindIndex(x => string.Equals(x.Name, h.Name, StringComparison.OrdinalIgnoreCase) && x.Kind == h.Kind && x.Energy == h.Energy);
        if (dup >= 0) { h.Watch = S.D.Hangar[dup].Watch; S.D.Hangar[dup] = h; } else S.D.Hangar.Add(h);
        HgMsg.Text = h.Kind == "" ? T("{0}: non lo riconosco, l'ho aggiunto lo stesso.", h.Name) : T("Aggiunto: {0}.", h.Name);
        HgName.Text = ""; HgStar.Text = ""; HgLvl.Text = "";
        S.Save();
        RenderHangar(); RenderMeta(); UpdateCrate();
    }

    void RenderHangar()
    {
        if (HgList is null) return;
        HgList.Children.Clear();
        foreach (var h in S.D.Hangar.OrderBy(x => x.Kind == "mech" ? 0 : 1).ThenBy(x => x.Name, StringComparer.OrdinalIgnoreCase).ToList())
        {
            var use = S.Mechs.ItemUse(h.Name);
            var kind = h.Kind == "mech" ? T("Mech") : h.Kind == "weapon" ? T("Arma") : "?";
            var sub = string.Join(" · ", new[] { kind, Toolkit.RankText(h), h.Energy is { } en ? T("{0} energia", en) : "" }.Where(x => x != ""));
            var left = new StackPanel { Orientation = Orientation.Horizontal };
            var star = new Button { Classes = { "icon" }, Content = Text(h.Watch ? "★" : "☆", h.Watch ? "#FFD60A" : "#7AFFFFFF", 16), Padding = new Thickness(6, 2), Margin = new Thickness(0, 0, 8, 0) };
            ToolTip.SetTip(star, T("Osserva i nerf"));
            star.Click += (_, _) => { h.Watch = !h.Watch; S.Save(); RenderHangar(); RenderMeta(); };
            left.Children.Add(star);
            left.Children.Add(Two(h.Name + (h.Energy is { } e2 ? $" {e2}" : ""), sub));
            var right = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            if (use is not null) right.Children.Add(Badge(use.Tier, use.Score));
            var x = new Button { Classes = { "icon" }, Content = IconPath("IcClose", "#B8FFFFFF", 10), Margin = new Thickness(10, 0, 0, 0), Padding = new Thickness(8) };
            x.Click += (_, _) => { S.D.Hangar.Remove(h); S.Save(); RenderHangar(); RenderMeta(); UpdateCrate(); };
            right.Children.Add(x);
            HgList.Children.Add(Row(left, right));
        }
        if (S.D.Hangar.Count == 0) HgList.Children.Add(Line(T("Hangar vuoto: i consigli sotto usano tutti i mech e le armi del gioco."), "#7AFFFFFF", 12));

        LuList.Children.Clear();
        var lu = Tk.Lineup(S.D.Hangar);
        LuHint.Text = lu.Any(r => r.Owned) ? T("I tuoi 5 mech più forti al loro rango.") : T("I 5 mech più forti del gioco: aggiungi i tuoi per una squadra su misura.");
        var i = 1;
        foreach (var r in lu) LuList.Children.Add(Row(Two($"{i++}. {r.Name}", r.Rank), Badge(r.Tier, r.Score)));
        RenderBuilds();
        RenderPlan();
    }

    void RenderBuilds()
    {
        if (BdList is null) return;
        BdList.Children.Clear();
        var name = BdMech.Text ?? "";
        var mk = S.Mechs.Find(name);
        if (mk is null) { BdHint.Text = name.Trim() == "" ? T("Scrivi un mech per vedere le armi che gli stanno meglio.") : T("Mech non trovato."); return; }
        var m = S.Mechs.Mechs[mk];
        var hasW = S.D.Hangar.Any(h => h.Kind == "weapon");
        BdHint.Text = T("{0}: {1}, {2} energia per le armi. {3}", mk, S.Mechs.WW(m.Role), m.Energy is { } en ? E.Fmt(en) : "?",
            hasW ? T("Scelte tra le armi del tuo hangar.") : T("Scelte tra tutte le armi: aggiungi le tue all'hangar per vedere solo quelle."));
        foreach (var b in Tk.Builds(mk, S.D.Hangar))
            BdList.Children.Add(Row(Two(b.Weapon, $"{b.Type} · {b.Why}"), Badge(b.Tier, b.Score)));
    }

    void RenderPlan()
    {
        if (PlList is null) return;
        PlList.Children.Clear();
        var ts = Num.ParseIntIn(PlStar.Text, 1, 6) ?? 6; var tl = Num.ParseIntIn(PlLvl.Text, 1, 7) ?? 7;
        var rc = S.Stats.GetRate("credits").V; var ra = S.Stats.GetRate("acoins").V;
        var plan = Tk.Plan(S.D.Hangar, rc, ra, (ts, tl));
        var i = 1;
        foreach (var r in plan.Rows)
        {
            var cost = T("{0} crediti · {1} A-coin · {2} blueprint", E.Fmt(r.C), E.Fmt(r.A), E.Fmt(r.B));
            var sub = $"{r.From} → {r.To} · {cost}" + (r.Miss > 0 ? " · " + T("{0} costi mancanti", r.Miss) : "");
            var right = new StackPanel { HorizontalAlignment = HorizontalAlignment.Right };
            right.Children.Add(Text(T("+{0} punti", r.Gain.ToString("0.#", E.C)), "#8CF0A8", 13, false, FontWeight.SemiBold));
            right.Children.Add(Text(rc > 0 ? T("~{0} · pronto in ~{1}", E.EtaFine(r.Days), E.EtaFine(r.CumDays)) : "", "#7AFFFFFF", 11));
            PlList.Children.Add(Row(Two($"{i++}. {r.Name}", sub), right));
        }
        var notes = new List<string>(plan.Skipped);
        if (plan.Rows.Count == 0 && S.D.Hangar.Count == 0) notes.Add(T("Aggiungi mech e armi all'hangar con stella e livello per avere un piano."));
        else if (plan.Rows.Count > 0) notes.Add(T("Ordine: prima ciò che migliora di più per ogni giorno di grind. I blueprint non sono contati nei giorni."));
        if (rc <= 0) notes.Add(T("Ritmo sconosciuto: gioca qualche partita e calcolo i giorni."));
        PlNote.Text = string.Join("\n", notes);
    }

    void RenderMeta()
    {
        if (WatchList is null) return;
        WatchList.Children.Clear();
        var watched = S.D.Hangar.Where(h => h.Watch).ToList();
        foreach (var h in watched)
        {
            var rk = Tk.Risk(h.Name);
            var hits = Tk.PatchesFor(new[] { h.Name });
            var sub = T("Rischio nerf {0}: {1}", rk.Level, string.Join("; ", rk.Why));
            if (hits.Count > 0) sub += "\n" + string.Join("\n", hits.Select(x => $"{x.Patch.Date} · {DirLabel(x.Change.Dir)}: {x.Change.Text}"));
            WatchList.Children.Add(Row(Two(h.Name, sub), Text(rk.Level, RiskFg(rk.Points), 13, false, FontWeight.SemiBold)));
        }
        if (watched.Count == 0) WatchList.Children.Add(Line(T("Nessun oggetto osservato: premi ☆ accanto a un oggetto del tuo hangar."), "#7AFFFFFF", 12));

        RkTop.Children.Clear();
        var top = S.Mechs.Ratings(6).Keys.Concat(S.Mechs.Weapons.Keys).Select(k => (k, r: Tk.Risk(k)))
            .Where(x => x.r.Points >= 2).OrderByDescending(x => x.r.Points).ThenBy(x => x.k, StringComparer.Ordinal).Take(6);
        foreach (var (k, r) in top) RkTop.Children.Add(Row(Two(k, string.Join("; ", r.Why)), Text(r.Level, RiskFg(r.Points), 13, false, FontWeight.SemiBold)));
        RenderRiskOne();
        RenderCounters();

        PatchList.Children.Clear();
        foreach (var p in Tk.Patches)
        {
            var sp = new StackPanel { Margin = new Thickness(0, 0, 0, 12) };
            sp.Children.Add(Text($"{p.Date} · {p.Title}", "#F5F5F7", 15, true, FontWeight.SemiBold));
            foreach (var c in p.Changes)
            {
                var mine = S.D.Hangar.Any(h => string.Equals(h.Name, c.Name, StringComparison.OrdinalIgnoreCase));
                sp.Children.Add(Text($"{DirLabel(c.Dir)} · {c.Name}{(mine ? "  ·  " + T("nel tuo hangar") : "")}: {c.Text}", DirFg(c.Dir), 12, true));
            }
            PatchList.Children.Add(sp);
        }
        if (Tk.Patches.Count > 0 && S.D.SeenPatch != Tk.Patches[0].Id && NavMeta.IsChecked == true) { S.D.SeenPatch = Tk.Patches[0].Id; S.Save(); }
    }

    string DirLabel(string d) => d switch { "buff" => T("Buff"), "nerf" => T("Nerf"), "new" => T("Novità"), _ => T("Modifica") };
    static string DirFg(string d) => d switch { "buff" => "#8CF0A8", "nerf" => "#FFB4AB", "new" => "#64D2FF", _ => "#B8FFFFFF" };
    static string RiskFg(int pts) => pts >= 4 ? "#FF8A80" : pts >= 2 ? "#FFD60A" : "#8CF0A8";

    void RenderRiskOne()
    {
        if (RkResult is null) return;
        var n = RkName.Text ?? "";
        if (n.Trim() == "") { RkResult.Text = ""; RkResult.IsVisible = false; return; }
        RkResult.IsVisible = true;
        var use = S.Mechs.ItemUse(n);
        if (use is null) { RkResult.Text = T("Non lo conosco."); return; }
        var r = Tk.Risk(use.Name);
        RkResult.Text = T("{0}: rischio nerf {1}.", use.Name, r.Level) + "\n• " + string.Join("\n• ", r.Why);
        RkResult.Foreground = B(RiskFg(r.Points));
    }

    void RenderCounters()
    {
        if (CoList is null) return;
        CoList.Children.Clear();
        var n = CoEnemy.Text ?? "";
        var mk = S.Mechs.Find(n);
        if (mk is null) { CoHint.Text = n.Trim() == "" ? T("Scrivi il mech che ti dà più fastidio.") : T("Mech non trovato."); return; }
        var list = Tk.Counters(mk, S.D.Hangar);
        CoHint.Text = T("Contro {0}: prima i tuoi mech (se li hai nell'hangar), poi i migliori del gioco.", mk);
        foreach (var c in list) CoList.Children.Add(Row(Two(c.Name + (c.Owned ? "  ·  " + T("ce l'hai") : ""), c.Why), Badge(c.Tier, c.Score)));
    }

    void RenderOffer()
    {
        if (OfVerdict is null) return;
        var input = new Toolkit.OfferInput(Num.ParseAmount(OfPrice.Text) ?? 0, Checked(OfPriceCur) ?? "acoins",
            Num.ParseAmount(OfCred.Text) ?? 0, Num.ParseAmount(OfAc.Text) ?? 0, OfItems.Text ?? "");
        var res = Tk.Offer(input, S.Stats.GetRate("credits").V, S.Stats.GetRate("acoins").V, S.D.Hangar);
        OfVerdict.Text = res.Verdict;
        OfLines.Text = string.Join("\n", res.Lines.Select(l => "• " + l));
        (string fg, string bg, string bd) = res.Kind switch
        {
            1 => ("#8CF0A8", "#1A30D158", "#4D30D158"),
            3 => ("#FFB4AB", "#1FFF453A", "#4DFF453A"),
            2 => ("#FFD60A", "#1AFFD60A", "#4DFFD60A"),
            _ => ("#F5F5F7", "#0FFFFFFF", "#1AFFFFFF"),
        };
        OfVerdict.Foreground = B(fg); OfBox.Background = B(bg); OfBox.BorderBrush = B(bd);
    }

    void RenderSpend()
    {
        if (SpLines is null) return;
        var amt = Num.ParseAmount(SpAmount.Text);
        var cur = Checked(SpCur) ?? "acoins";
        if (amt is not > 0) { SpLines.Text = T("Scrivi quanto vorresti spendere."); return; }
        var rate = S.Stats.GetRate(cur).V;
        if (rate <= 0) { SpLines.Text = T("Ritmo sconosciuto: gioca qualche partita e lo calcolo."); return; }
        var rows = Tk.SpendImpact(S.Stats.GoalStats(), cur, amt.Value, rate);
        var lines = new List<string> { T("{0} {1} = ~{2} di grind buttati.", E.Fmt(amt.Value), E.CurName(cur), E.EtaFine(amt.Value / rate)) };
        foreach (var r in rows) lines.Add(T("{0}: da {1} a {2}.", r.Goal, E.EtaFine(r.Before), E.EtaFine(r.After)));
        if (rows.Count == 0) lines.Add(T("Nessun obiettivo in {0}: la spesa non sposta niente, ma resta una spesa.", E.CurName(cur)));
        SpLines.Text = string.Join("\n", lines.Select(l => "• " + l));
    }

    void RenderEvent()
    {
        if (EvResult is null) return;
        var cur = Checked(EvCur) ?? "credits";
        var need = Num.ParseAmount(EvNeed.Text); var have = Num.ParseAmount(EvHave.Text) ?? (cur is "credits" or "acoins" ? S.D.Balance(cur) : 0);
        var days = Num.ParseAmount(EvDays.Text);
        var rate = Num.ParseAmount(EvRate.Text) ?? (cur is "credits" or "acoins" ? S.Stats.GetRate(cur).V : 0);
        if (need is not > 0 || days is null) { EvResult.Text = T("Scrivi quanto ti serve e quanti giorni mancano."); EvResult.Foreground = B("#B8FFFFFF"); return; }
        var f = Tk.Forecast(need.Value, have, rate, days.Value);
        var unit = cur == "other" ? T("punti") : E.CurName(cur);
        var lines = new List<string> { T("A fine evento avrai ~{0} {1} su {2}.", E.Fmt(f.Final), unit, E.Fmt(need.Value)) };
        if (f.Ok) lines.Insert(0, T("Ce la fai, al ritmo di {0} {1} al giorno.", E.Fmt(rate), unit));
        else
        {
            lines.Insert(0, T("Non ce la fai: ti mancherebbero ~{0} {1}.", E.Fmt(need.Value - f.Final), unit));
            lines.Add(T("Servirebbero ~{0} {1} al giorno. Non comprarli per paura di perderli: gli eventi tornano.", E.Fmt(Math.Ceiling(f.PerDayNeeded)), unit));
        }
        EvResult.Text = string.Join("\n", lines);
        EvResult.Foreground = B(f.Ok ? "#8CF0A8" : "#FFD60A");
    }

    void RenderDiary()
    {
        if (DiaryPanel is null) return;
        DiaryPanel.Children.Clear();
        var head = new Grid { ColumnDefinitions = new ColumnDefinitions("*,*,*,*,*") };
        string[] hs = { T("Mese"), T("Crediti +"), T("Crediti −"), T("A-coin +"), T("A-coin −") };
        for (var c = 0; c < hs.Length; c++) { var t = Text(hs[c], "#7AFFFFFF", 11); Grid.SetColumn(t, c); head.Children.Add(t); }
        DiaryPanel.Children.Add(head);
        foreach (var m in Tk.Months(S.D))
        {
            var g = new Grid { ColumnDefinitions = new ColumnDefinitions("*,*,*,*,*"), Margin = new Thickness(0, 6, 0, 0) };
            var cells = new[] { (m.Month, "#F5F5F7"), (E.Fmt(m.GainC), "#64D2FF"), (E.Fmt(m.SpendC), "#FF8A80"), (E.Fmt(m.GainA), "#DA8FFF"), (E.Fmt(m.SpendA), "#FF8A80") };
            for (var c = 0; c < cells.Length; c++) { var t = Text(cells[c].Item1, cells[c].Item2, 13); Grid.SetColumn(t, c); g.Children.Add(t); }
            DiaryPanel.Children.Add(g);
        }
        DiaryStreak.Text = T("Serie attuale: {0} giorni senza spese vietate · record: {1}.", S.Stats.Streak(), Math.Max(S.D.BestStreak, S.Stats.Streak()));
    }

    void SaveCrateLog()
    {
        var spent = Num.ParseAmount(ClSpent.Text);
        if (spent is not > 0) { ClSummary.Text = T("Scrivi quanto hai speso."); return; }
        var res = new CrateAnalyzer(E, S.Stats, S.Costs, S.Mechs).Analyze(CrateInputFromUi());
        S.D.CrateLog.Add(new CrateLogEntry
        {
            T = Dates.Iso(DateTime.Now), Name = (CrName.Text ?? "").Trim(), Cur = CrCr.IsChecked == true ? "credits" : "acoins",
            Spent = spent.Value, Got = ClGot.IsChecked == true, Expected = res.Expected,
        });
        ClSpent.Text = ""; ClGot.IsChecked = false;
        S.Save();
        RenderCrateLog();
    }

    void RenderCrateLog()
    {
        if (ClList is null) return;
        ClList.Children.Clear();
        var log = S.D.CrateLog;
        ClSummary.Text = log.Count == 0 ? T("Ancora niente nello storico.") : string.Join("\n", Tk.CrateSummary(log));
        foreach (var e in log.AsEnumerable().Reverse().Take(8).ToList())
        {
            var sub = $"{E.Ago(e.T)} · {E.Fmt(e.Spent)} {E.CurName(e.Cur)}" + (e.Expected is > 0 ? " · " + T("media attesa {0}", E.Fmt(e.Expected.Value)) : "");
            var x = new Button { Classes = { "icon" }, Content = IconPath("IcClose", "#B8FFFFFF", 10), Padding = new Thickness(8) };
            x.Click += (_, _) => { S.D.CrateLog.Remove(e); S.Save(); RenderCrateLog(); };
            var right = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            right.Children.Add(Text(e.Got ? T("preso") : T("non preso"), e.Got ? "#8CF0A8" : "#FFB4AB", 12, false, FontWeight.SemiBold));
            right.Children.Add(x);
            ClList.Children.Add(Row(Two(e.Name == "" ? T("Crate Rush") : e.Name, sub), right));
        }
    }

    async Task ShareGoals()
    {
        try
        {
            var target = PageGoals.Content as Control ?? PageGoals;
            var size = new PixelSize(Math.Max(1, (int)target.Bounds.Width), Math.Max(1, (int)target.Bounds.Height));
            using var rtb = new RenderTargetBitmap(size);
            rtb.Render(target);
            var dir = Environment.GetFolderPath(Environment.SpecialFolder.MyPictures);
            if (string.IsNullOrEmpty(dir) || !Directory.Exists(dir)) dir = Environment.GetFolderPath(Environment.SpecialFolder.Desktop);
            var path = Path.Combine(dir, $"MechVault-{DateTime.Now:yyyyMMdd-HHmm}.png");
            rtb.Save(path);
            ShareMsg.Text = T("Immagine salvata: {0}", path);
            await Task.CompletedTask;
        }
        catch (Exception ex) { ShareMsg.Text = T("Non riesco a salvare l'immagine."); S.Log($"Condividi: {ex.Message}"); }
    }
}
