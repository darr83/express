using System;
using Godot;
using SupermarketTycoon.Core;
using SupermarketTycoon.Core.Economy;
using SupermarketTycoon.Core.Staff;

namespace SupermarketTycoon.UI;

/// <summary>
/// The staff screen: the team with what each person is doing, their shift, pay, skill and morale, the
/// controls to manage them, and today's applicants to hire from.
/// </summary>
public partial class StaffWindow : PanelContainer
{
    private const int TeamName = 0, TeamRole = 1, TeamDoing = 2, TeamShift = 3, TeamOff = 4, TeamWage = 5, TeamSkill = 6, TeamMorale = 7;
    private const int AppName = 0, AppRole = 1, AppSkill = 2, AppReliability = 3, AppWage = 4;

    private static readonly string[] DayNames = { "Sun", "Mon", "Tue", "Wed", "Thu", "Fri", "Sat" };

    private Simulation _sim = null!;
    private UIRoot _ui = null!;
    private Tree _team = null!;
    private Tree _applicants = null!;
    private Label _summary = null!;
    private Label _selected = null!;
    private Label _message = null!;
    private OptionButton _shift = null!;
    private OptionButton _daysOff = null!;
    private Label _roleHelp = null!;
    private bool _dirty = true;
    private double _refresh;
    private int _employee;
    private int _applicant;

    public void Setup(UIRoot ui)
    {
        _ui = ui;
        Visible = false;
        AnchorLeft = AnchorRight = AnchorTop = AnchorBottom = 0.5f;
        OffsetLeft = -610;
        OffsetRight = 610;
        OffsetTop = -340;
        OffsetBottom = 340;
        AddThemeStyleboxOverride("panel", UIRoot.SolidPanel());

        MarginContainer margin = UIRoot.Margin(14, 10);
        AddChild(margin);
        var column = new VBoxContainer();
        column.AddThemeConstantOverride("separation", 6);
        margin.AddChild(column);

        var header = new HBoxContainer();
        header.AddThemeConstantOverride("separation", 16);
        column.AddChild(header);
        var title = new Label { Text = "Staff" };
        title.AddThemeFontSizeOverride("font_size", 20);
        header.AddChild(title);
        _summary = new Label { SizeFlagsHorizontal = SizeFlags.ExpandFill, Modulate = new Color(1, 1, 1, 0.8f) };
        header.AddChild(_summary);
        header.AddChild(UIRoot.MakeButton("Close", "Close the staff screen", () => Visible = false));

        column.AddChild(Heading("Your team"));
        _team = MakeTree(new[] { "Name", "Job", "Doing now", "Shift", "Days off", "Pay an hour", "Skill", "Morale" }, new[] { 170, 120, 0, 190, 80, 90, 60, 70 }, TeamDoing);
        _team.CustomMinimumSize = new Vector2(0, 230);
        _team.ItemSelected += () =>
        {
            _employee = _team.GetSelected()?.GetMetadata(0).AsInt32() ?? 0;
            RefreshSelection();
        };
        column.AddChild(_team);

        var manage = new HBoxContainer();
        manage.AddThemeConstantOverride("separation", 8);
        column.AddChild(manage);
        _selected = new Label { Text = "Select someone", CustomMinimumSize = new Vector2(190, 0), ClipText = true };
        manage.AddChild(_selected);
        _shift = new OptionButton { FocusMode = FocusModeEnum.None, TooltipText = "The hours they work" };
        foreach (ShiftPattern p in ShiftPattern.All) _shift.AddItem(p.Name);
        _shift.ItemSelected += index =>
        {
            if (_employee != 0) _sim.Staff.SetShift(_employee, ShiftPattern.All[(int)index].Id);
        };
        manage.AddChild(_shift);
        _daysOff = new OptionButton { FocusMode = FocusModeEnum.None, TooltipText = "Their two days off each week" };
        for (int d = 0; d < 7; d++) _daysOff.AddItem($"Off {DayNames[d]} and {DayNames[(d + 1) % 7]}");
        _daysOff.ItemSelected += index =>
        {
            if (_employee != 0) _sim.Staff.SetDaysOff(_employee, (DayOfWeek)(int)index, (DayOfWeek)(((int)index + 1) % 7));
        };
        manage.AddChild(_daysOff);
        manage.AddChild(UIRoot.MakeButton("Pay rise 5%", "Raise their hourly pay by 5%. Better pay means better morale.", () =>
        {
            if (_employee == 0) return;
            _sim.Staff.GiveRaise(_employee, 5);
            Say("Pay rise given", false);
        }));
        manage.AddChild(UIRoot.MakeButton($"Train ({Finance.Format(StaffSystem.TrainingCostPence)})", "Send them on a course. They are away until the day after tomorrow and come back more skilled.", () =>
        {
            if (_employee == 0) return;
            bool ok = _sim.Staff.Train(_employee);
            Say(ok ? "They have gone on a training course" : "They cannot be trained right now (already on a course, fully skilled, or not enough money)", !ok);
        }));
        manage.AddChild(UIRoot.MakeButton("Promote", $"Make them a senior: {StaffSystem.PromotionRaise * 100:0}% more pay, more skill and a lift in morale. They need a week's service and to be good at the job.", () =>
        {
            Employee? e = _employee == 0 ? null : _sim.Staff.Find(_employee);
            if (e is null) return;
            bool ok = _sim.Staff.Promote(e.Id);
            Say(ok ? $"{e.Name} is now a {e.Title.ToLowerInvariant()}" : e.Senior ? "They are already a senior" : "Not yet: they need a week with you and at least two and a half stars of skill", !ok);
        }));
        manage.AddChild(new Control { SizeFlagsHorizontal = SizeFlags.ExpandFill });
        manage.AddChild(UIRoot.MakeButton("Dismiss", "End their employment", () =>
        {
            Employee? e = _employee == 0 ? null : _sim.Staff.Find(_employee);
            if (e is null) return;
            _ui.Confirm($"Dismiss {e.Name}?", () =>
            {
                _sim.Staff.Dismiss(e.Id);
                _employee = 0;
                Say($"{e.Name} has left the company", false);
            });
        }));

        column.AddChild(new HSeparator());
        column.AddChild(Heading("Today's applicants"));
        _applicants = MakeTree(new[] { "Name", "Job", "Skill", "Reliability", "Asks for an hour" }, new[] { 200, 150, 90, 100, 0 }, AppWage);
        _applicants.SizeFlagsVertical = SizeFlags.ExpandFill;
        _applicants.ItemSelected += () =>
        {
            _applicant = _applicants.GetSelected()?.GetMetadata(0).AsInt32() ?? 0;
            RefreshSelection();
        };
        column.AddChild(_applicants);

        var hire = new HBoxContainer();
        hire.AddThemeConstantOverride("separation", 10);
        column.AddChild(hire);
        hire.AddChild(UIRoot.MakeButton("Hire", "Take the selected applicant on at the pay they ask for. They start at once if their shift has begun.", HireSelected));
        _roleHelp = new Label { SizeFlagsHorizontal = SizeFlags.ExpandFill, Modulate = new Color(1, 1, 1, 0.8f), ClipText = true };
        hire.AddChild(_roleHelp);
        _message = new Label();
        column.AddChild(_message);
    }

    internal static Label Heading(string text)
    {
        var label = new Label { Text = text };
        label.AddThemeColorOverride("font_color", new Color("#ffd866"));
        return label;
    }

    internal static Tree MakeTree(string[] titles, int[] widths, int expandColumn)
    {
        var tree = new Tree { Columns = titles.Length, ColumnTitlesVisible = true, HideRoot = true, SelectMode = Tree.SelectModeEnum.Row, FocusMode = FocusModeEnum.None };
        for (int i = 0; i < titles.Length; i++)
        {
            tree.SetColumnTitle(i, titles[i]);
            tree.SetColumnTitleAlignment(i, HorizontalAlignment.Left);
            tree.SetColumnExpand(i, i == expandColumn);
            if (widths[i] > 0) tree.SetColumnCustomMinimumWidth(i, widths[i]);
        }

        return tree;
    }

    public void Bind(Simulation sim)
    {
        if (_sim is not null) _sim.Staff.TeamChanged -= MarkDirty;
        _sim = sim;
        _sim.Staff.TeamChanged += MarkDirty;
        _employee = 0;
        _applicant = 0;
        _dirty = true;
    }

    public override void _ExitTree()
    {
        if (_sim is not null) _sim.Staff.TeamChanged -= MarkDirty;
    }

    private void MarkDirty() => _dirty = true;

    public void Open()
    {
        Visible = true;
        _dirty = true;
        Say("", false);
    }

    /// <summary>Hires the first applicant for a job (used by tests and shortcuts). Returns the new employee's id, or 0.</summary>
    public int HireFirst(StaffRole role, string? shiftId = null)
    {
        foreach (Applicant a in _sim.Staff.Applicants)
            if (a.Role == role) return _sim.Staff.Hire(a.Id, shiftId)?.Id ?? 0;
        return 0;
    }

    /// <summary>Selects an applicant by position in the list (for tests).</summary>
    public void SelectApplicant(int applicantId)
    {
        _applicant = applicantId;
        _dirty = true;
    }

    private void HireSelected()
    {
        if (_applicant == 0)
        {
            Say("Select an applicant first", true);
            return;
        }

        Employee? e = _sim.Staff.Hire(_applicant);
        _applicant = 0;
        Say(e is null ? "They have already gone" : $"{e.Name} hired as a {RoleInfo.Of(e.Role).Name.ToLowerInvariant()} on the {e.Shift.Name.ToLowerInvariant()} shift", e is null);
    }

    public override void _Process(double delta)
    {
        if (!Visible || _sim is null) return;
        _refresh -= delta;
        if (_dirty)
        {
            _dirty = false;
            Rebuild();
        }
        else if (_refresh <= 0)
        {
            _refresh = 0.5;
            RefreshLive();
        }
    }

    private void Rebuild()
    {
        _team.Clear();
        TreeItem root = _team.CreateItem();
        foreach (Employee e in _sim.Staff.Employees)
        {
            TreeItem row = _team.CreateItem(root);
            row.SetMetadata(0, e.Id);
            Fill(row, e);
            if (e.Id == _employee) row.Select(0);
        }

        _applicants.Clear();
        TreeItem applicants = _applicants.CreateItem();
        foreach (Applicant a in _sim.Staff.Applicants)
        {
            TreeItem row = _applicants.CreateItem(applicants);
            row.SetMetadata(0, a.Id);
            row.SetText(AppName, a.Name);
            row.SetText(AppRole, RoleInfo.Of(a.Role).Name);
            row.SetText(AppSkill, Stars(a.Skill));
            row.SetText(AppReliability, Stars(a.Reliability));
            row.SetText(AppWage, $"{Finance.FormatPrice(a.AskingWagePence)}   (usual rate {Finance.FormatPrice(RoleInfo.Of(a.Role).MarketWagePence)})");
            if (a.Id == _applicant) row.Select(0);
        }

        if (_sim.Staff.Find(_employee) is null) _employee = 0;
        RefreshSelection();
        RefreshLive();
    }

    private void RefreshLive()
    {
        StaffSystem staff = _sim.Staff;
        _summary.Text = $"{staff.Employees.Count} on the books, {staff.OnDuty} at work now" +
                        $"   Wages today {Finance.Format(_sim.Finance.Today.Expense[(int)LedgerCategory.Wages])}" +
                        $"   A typical day costs about {Finance.Format(staff.DailyWageBill)}" +
                        $"   Store cleanliness {_sim.Customers.Cleanliness:0}%";
        TreeItem? row = _team.GetRoot()?.GetFirstChild();
        while (row is not null)
        {
            Employee? e = staff.Find(row.GetMetadata(0).AsInt32());
            if (e is not null) Fill(row, e);
            row = row.GetNext();
        }
    }

    private static void Fill(TreeItem row, Employee e)
    {
        row.SetText(TeamName, e.Name);
        row.SetText(TeamRole, e.Title);
        row.SetText(TeamDoing, e.Activity);
        row.SetText(TeamShift, e.Shift.Name);
        row.SetText(TeamOff, $"{DayNames[(int)e.DayOff1]}, {DayNames[(int)e.DayOff2]}");
        row.SetText(TeamWage, Finance.FormatPrice(e.WagePence));
        row.SetText(TeamSkill, Stars(e.Skill));
        row.SetText(TeamMorale, $"{e.Morale:0}%");
        row.SetCustomColor(TeamMorale, e.Morale < 30 ? new Color("#ff7b6b") : e.Morale < 50 ? new Color("#ffd866") : new Color("#c8f0c8"));
        row.SetCustomColor(TeamDoing, e.State is StaffState.Working ? new Color(1, 1, 1, 0.95f) : new Color(1, 1, 1, 0.6f));
    }

    private static string Stars(double value)
    {
        int n = Math.Clamp((int)Math.Round(value * 5), 1, 5);
        return new string('★', n) + new string('☆', 5 - n);
    }

    private void RefreshSelection()
    {
        Employee? e = _employee == 0 ? null : _sim.Staff.Find(_employee);
        _selected.Text = e?.Name ?? "Select someone";
        if (e is not null)
        {
            for (int i = 0; i < ShiftPattern.All.Count; i++)
                if (ShiftPattern.All[i].Id == e.Shift.Id) _shift.Select(i);
            _daysOff.Select((int)e.DayOff2 == ((int)e.DayOff1 + 1) % 7 ? (int)e.DayOff1 : (int)e.DayOff1);
        }

        Applicant? chosen = null;
        foreach (Applicant a in _sim.Staff.Applicants)
            if (a.Id == _applicant) chosen = a;
        _roleHelp.Text = chosen is null ? "New people apply every morning. Counters and ovens need their own staff; a guard stops shoplifters and a technician mends breakdowns." : RoleInfo.Of(chosen.Role).Does;
    }

    private void Say(string text, bool isError)
    {
        _message.Text = text;
        _message.AddThemeColorOverride("font_color", isError ? new Color("#ff7b6b") : new Color("#c8f0c8"));
    }
}
