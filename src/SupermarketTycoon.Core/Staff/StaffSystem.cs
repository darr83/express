using System;
using System.Collections.Generic;
using SupermarketTycoon.Core.Building;
using SupermarketTycoon.Core.Common;
using SupermarketTycoon.Core.Customers;
using SupermarketTycoon.Core.Definitions;
using SupermarketTycoon.Core.Economy;
using SupermarketTycoon.Core.Navigation;
using SupermarketTycoon.Core.Products;
using SupermarketTycoon.Core.Stock;
using SupermarketTycoon.Core.Time;

namespace SupermarketTycoon.Core.Staff;

/// <summary>The twelve jobs in the specification. Each becomes hireable in the milestone that gives it work to do.</summary>
public enum StaffRole
{
    Cashier,
    ShelfStacker,
    Cleaner,
    Manager,
    WarehouseAssistant,
    Baker,
    Butcher,
    Fishmonger,
    DeliAssistant,
    Security,
    Maintenance,
    Driver,
}

public enum StaffState
{
    OffDuty,
    Arriving,
    Working,
    OnBreak,
    Leaving,
    OffSick,
    Training,
    OnHoliday,
}

/// <summary>What a job is called, what it pays and whether there is work for it yet.</summary>
public sealed record RoleInfo(StaffRole Role, string Name, string Does, int MarketWagePence, bool Hireable)
{
    public static readonly IReadOnlyList<RoleInfo> All = new[]
    {
        new RoleInfo(StaffRole.Cashier, "Cashier", "Works a belted checkout or counter till. A staffed till is shut without one.", 1220, true),
        new RoleInfo(StaffRole.ShelfStacker, "Shelf stacker", "Carries stock from the warehouse and fills the shelves.", 1210, true),
        new RoleInfo(StaffRole.Cleaner, "Cleaner", "Keeps the store clean. A dirty store loses customers' goodwill.", 1200, true),
        new RoleInfo(StaffRole.Manager, "Manager", "Everyone on shift works faster and is happier with a manager in.", 1850, true),
        new RoleInfo(StaffRole.WarehouseAssistant, "Warehouse assistant", "Takes deliveries off the lorry and puts them away in the warehouse.", 1230, true),
        new RoleInfo(StaffRole.Baker, "Baker", "Works a bakery oven, baking the fresh bread and pastries you sell for a third of what they cost to buy in.", 1320, true),
        new RoleInfo(StaffRole.Butcher, "Butcher", "Serves at a fresh meat counter. The counter only sells with a butcher behind it.", 1380, true),
        new RoleInfo(StaffRole.Fishmonger, "Fishmonger", "Serves at a fresh fish counter. The counter only sells with a fishmonger behind it.", 1380, true),
        new RoleInfo(StaffRole.DeliAssistant, "Deli assistant", "Serves at a deli counter. The counter only sells with an assistant behind it.", 1240, true),
        new RoleInfo(StaffRole.Security, "Security guard", "Stops three shoplifters in four at the door.", 1300, true),
        new RoleInfo(StaffRole.Maintenance, "Maintenance technician", "Mends broken chillers, freezers, tills and ovens, and keeps them from failing so often.", 1500, true),
        new RoleInfo(StaffRole.Driver, "Delivery driver", "Picks online orders from the shelves and takes them out on a delivery round. Switch home delivery on in Manage.", 1350, true),
    };

    public static RoleInfo Of(StaffRole role) => All[(int)role];
}

/// <summary>A named pattern of working hours.</summary>
public sealed record ShiftPattern(string Id, string Name, int StartMinute, int EndMinute)
{
    public static readonly IReadOnlyList<ShiftPattern> All = new[]
    {
        new ShiftPattern("early", "Early 06:00 to 14:00", 6 * 60, 14 * 60),
        new ShiftPattern("day", "Day 09:00 to 17:00", 9 * 60, 17 * 60),
        new ShiftPattern("late", "Late 14:00 to 22:00", 14 * 60, 22 * 60),
        new ShiftPattern("long", "Long day 07:00 to 19:00", 7 * 60, 19 * 60),
        new ShiftPattern("open", "Open to close 06:30 to 22:30", 6 * 60 + 30, 22 * 60 + 30),
    };

    public static ShiftPattern Find(string id)
    {
        foreach (ShiftPattern p in All)
            if (p.Id == id) return p;
        return All[0];
    }

    public double Hours => (EndMinute - StartMinute) / 60.0;
}

/// <summary>Someone looking for a job at the store.</summary>
public sealed record Applicant(int Id, string Name, StaffRole Role, double Skill, double Reliability, int AskingWagePence);

/// <summary>One member of staff.</summary>
public sealed class Employee
{
    internal FlowField? Field;
    internal int FieldVersion = -1;
    internal NavCell Target;
    internal bool HasTarget;
    internal double Timer;
    internal double WorkedSinceBreak;
    internal StackerJob? Job;
    internal HaulJob? Haul;
    internal double BakeTimer;
    internal double RepairTimer = -1;
    internal Operations.OnlineOrder? Order;
    internal int PickLine;
    internal double AwayTimer = -1;
    internal int RepairId;
    internal double IdleTime;
    internal int SickRollDay = -1;

    public required int Id { get; init; }
    public required string Name { get; init; }
    public required StaffRole Role { get; init; }

    /// <summary>0 to 1. Decides how fast they work.</summary>
    public double Skill { get; internal set; }

    /// <summary>0 to 1. The higher, the less often they are off sick.</summary>
    public double Reliability { get; init; }

    /// <summary>0 to 100.</summary>
    public double Morale { get; internal set; } = 60;

    /// <summary>Pence per hour.</summary>
    public int WagePence { get; internal set; }

    public ShiftPattern Shift { get; internal set; } = ShiftPattern.All[0];

    /// <summary>The two days of the week they do not work.</summary>
    public DayOfWeek DayOff1 { get; internal set; }
    public DayOfWeek DayOff2 { get; internal set; }

    public StaffState State { get; internal set; } = StaffState.OffDuty;
    public float X { get; internal set; }
    public float Z { get; internal set; }
    public float DirX { get; internal set; }
    public float DirZ { get; internal set; } = 1f;

    /// <summary>The checkout a cashier is working, or 0.</summary>
    public int LaneId { get; internal set; }

    /// <summary>True once a cashier is standing at their till.</summary>
    public bool AtPost { get; internal set; }

    public double HoursWorked { get; internal set; }
    public long WagesPaidPence { get; internal set; }
    public int HiredOnDay { get; init; }

    /// <summary>Last day (inclusive) of a training course, or -1.</summary>
    public int TrainingUntilDay { get; internal set; } = -1;

    /// <summary>Units being carried to a shelf.</summary>
    /// <summary>The counter or oven this person works at, or 0.</summary>
    public int PostId { get; internal set; }

    /// <summary>True once promoted to the senior grade.</summary>
    public bool Senior { get; internal set; }

    /// <summary>First and last day of booked holiday, or -1.</summary>
    public int HolidayFromDay { get; internal set; } = -1;
    public int HolidayUntilDay { get; internal set; } = -1;

    /// <summary>The job title, with the grade.</summary>
    public string Title => Senior ? "Senior " + RoleInfo.Of(Role).Name.ToLowerInvariant() : RoleInfo.Of(Role).Name;

    public int CarriedUnits => (Job?.Units ?? 0) + (Haul?.Units ?? 0) + (Order is { Status: Operations.OnlineOrderStatus.Picking } ? Order.UnitsPicked : 0);

    /// <summary>True while a driver is out on a round and so not in the store.</summary>
    public bool Away => AwayTimer >= 0;

    /// <summary>What they are doing, in plain words.</summary>
    public string Activity { get; internal set; } = "Off duty";

    public bool WorksOn(DayOfWeek day) => day != DayOff1 && day != DayOff2;
}

/// <summary>One trip from the delivery point to warehouse storage.</summary>
internal sealed class HaulJob
{
    public bool Loaded;
    public NavCell Store;
    public double Timer = -1;
    public List<(int Product, LotList Lots)> Load = new();

    public int Units
    {
        get
        {
            int n = 0;
            foreach ((int _, LotList lots) in Load) n += lots.Total;
            return n;
        }
    }
}

internal sealed class StackerJob
{
    public int ObjectId;
    public bool Back;
    public bool Loaded;
    public NavCell ShelfCell;
    public readonly List<(int Shelf, int Product, LotList Lots)> Load = new();

    public int Units
    {
        get
        {
            int n = 0;
            foreach ((int _, int _, LotList lots) in Load) n += lots.Total;
            return n;
        }
    }
}

/// <summary>
/// Everyone who works at the store: hiring and dismissal, shifts, breaks, sickness, training, pay and
/// morale, and the work itself. Cashiers open staffed tills, shelf stackers carry real stock from the
/// warehouse to the shelves, cleaners keep the store clean and a manager lifts everyone on shift.
/// </summary>
public sealed class StaffSystem
{
    public const int CarryUnits = 240;
    public const double StackUnitsPerMinute = 30;
    /// <summary>Units a roll cage holds on one trip from the delivery point.</summary>
    public const int HaulUnits = 360;
    public const double PutAwayUnitsPerMinute = 90;
    public const double BreakAfterHours = 4;
    public const double BreakMinutes = 30;
    public const double WalkSpeed = 2.2;
    public const int TrainingCostPence = 150_00;

    /// <summary>Units a baker turns out in one batch, how long a batch takes, and what the ingredients cost against buying the same thing in.</summary>
    public const int BatchUnits = 24;
    public const double BatchMinutes = 30;
    public const double IngredientShare = 0.35;

    /// <summary>What promotion to the senior grade adds to pay.</summary>
    public const double PromotionRaise = 0.12;
    public const int ApplicantsPerRole = 3;

    private readonly BuildingModel _building;
    private readonly NavGrid _nav;
    private readonly StoreStock _stock;
    private readonly Finance _finance;
    private readonly GameClock _clock;
    private readonly CustomerSystem _customers;
    private readonly Random _rng;
    private readonly List<Employee> _employees = new();
    private readonly List<Applicant> _applicants = new();
    private readonly HashSet<(int ObjectId, bool Back)> _claimed = new();
    private double _wageDebt;
    private int _nextId = 1;
    private int _applicantsDay = -1;

    public StaffSystem(BuildingModel building, NavGrid nav, StoreStock stock, Finance finance, GameClock clock, CustomerSystem customers, int seed)
    {
        _building = building;
        _nav = nav;
        _stock = stock;
        _finance = finance;
        _clock = clock;
        _customers = customers;
        _rng = new Random(seed ^ 0x5741);
        RefreshApplicants();
    }

    public IReadOnlyList<Employee> Employees => _employees;
    public IReadOnlyList<Applicant> Applicants => _applicants;

    /// <summary>True while a manager is at work: staff are a little faster and happier.</summary>
    public bool ManagerOnDuty { get; private set; }

    public int OnDuty
    {
        get
        {
            int n = 0;
            foreach (Employee e in _employees)
                if (e.State is StaffState.Working or StaffState.OnBreak or StaffState.Arriving) n++;
            return n;
        }
    }

    /// <summary>Breakdowns, for the maintenance technician. Set by the simulation.</summary>
    public Operations.MaintenanceSystem? Maintenance { get; set; }

    /// <summary>Units baked in the store since the day began.</summary>
    public int BakedUnitsToday { get; private set; }

    /// <summary>Raised when someone books a holiday.</summary>
    public event Action<Employee>? HolidayBooked;

    /// <summary>The market, for the delivery lorry. Set by the simulation.</summary>
    public MarketSystem? Market { get; set; }

    /// <summary>Units put away from deliveries since the day began.</summary>
    public int PutAwayUnitsToday { get; private set; }

    /// <summary>Units the shelf stackers have put on the shelves since the day began.</summary>
    public int StackedUnitsToday { get; private set; }

    /// <summary>Units of stock in the hands of shelf stackers right now.</summary>
    public int CarriedUnits
    {
        get
        {
            int n = 0;
            foreach (Employee e in _employees) n += e.CarriedUnits;
            return n;
        }
    }

    /// <summary>What a full day of everyone's shifts costs, in pence.</summary>
    public long DailyWageBill
    {
        get
        {
            double total = 0;
            foreach (Employee e in _employees) total += e.WagePence * e.Shift.Hours * 5.0 / 7.0;
            return (long)total;
        }
    }

    public event Action? TeamChanged;

    // ------------------------------------------------------------------------------------------------
    // Recruitment and management
    // ------------------------------------------------------------------------------------------------

    internal void StartDay()
    {
        StackedUnitsToday = 0;
        PutAwayUnitsToday = 0;
        BakedUnitsToday = 0;
        RefreshApplicants();
        foreach (Employee e in _employees)
        {
            UpdateHoliday(e);
            if (e.State == StaffState.OffSick) SetOffDuty(e);
            if (e.State == StaffState.Training && _clock.Day > e.TrainingUntilDay)
            {
                e.Skill = Math.Min(1.0, e.Skill + 0.12);
                e.Morale = Math.Min(100, e.Morale + 6);
                e.TrainingUntilDay = -1;
                SetOffDuty(e);
            }

            // Morale drifts towards what their pay and conditions deserve.
            double target = MoraleTarget(e);
            e.Morale += (target - e.Morale) * 0.25;
        }

        // Very unhappy people hand in their notice.
        for (int i = _employees.Count - 1; i >= 0; i--)
        {
            Employee e = _employees[i];
            if (e.Morale >= 15 || _rng.NextDouble() > 0.25) continue;
            Resigned?.Invoke(e);
            Remove(e);
        }
    }

    /// <summary>Raised when someone leaves of their own accord.</summary>
    public event Action<Employee>? Resigned;

    private double MoraleTarget(Employee e)
    {
        double pay = (double)e.WagePence / RoleInfo.Of(e.Role).MarketWagePence - 1.0;
        double target = 55 + pay * 150 + (HasRestArea() ? 8 : -8) + (HasManager() ? 6 : 0);
        return Math.Clamp(target, 0, 100);
    }

    private bool HasManager()
    {
        foreach (Employee e in _employees)
            if (e.Role == StaffRole.Manager) return true;
        return false;
    }

    private bool HasRestArea()
    {
        foreach (PlacedObject o in _building.Objects.Values)
            if (_building.DefOf(o).StaffRest) return true;
        return false;
    }

    /// <summary>Replaces today's applicants with new ones, for setting up a ready-built store.</summary>
    internal void InviteMoreApplicants()
    {
        _applicantsDay = -1;
        RefreshApplicants();
    }

    private void RefreshApplicants()
    {
        if (_applicantsDay == _clock.Day) return;
        _applicantsDay = _clock.Day;
        _applicants.Clear();
        foreach (RoleInfo role in RoleInfo.All)
        {
            if (!role.Hireable) continue;
            for (int i = 0; i < ApplicantsPerRole; i++)
            {
                double skill = Math.Clamp(0.2 + _rng.NextDouble() * 0.7, 0, 1);
                double reliability = Math.Clamp(0.4 + _rng.NextDouble() * 0.6, 0, 1);
                // Better people ask for more.
                int wage = (int)Math.Round(role.MarketWagePence * (0.92 + skill * 0.22 + _rng.NextDouble() * 0.05) / 5.0) * 5;
                _applicants.Add(new Applicant(_nextId++, PersonNames.Random(_rng), role.Role, skill, reliability, wage));
            }
        }

        TeamChanged?.Invoke();
    }

    /// <summary>Takes an applicant on at the wage they asked for. They start their first shift at once if it has begun.</summary>
    public Employee? Hire(int applicantId, string? shiftId = null)
    {
        int index = _applicants.FindIndex(a => a.Id == applicantId);
        if (index < 0) return null;
        Applicant a = _applicants[index];
        _applicants.RemoveAt(index);
        // Spread days off through the week so cover is even.
        int n = _employees.Count;
        var e = new Employee
        {
            Id = a.Id,
            Name = a.Name,
            Role = a.Role,
            Skill = a.Skill,
            Reliability = a.Reliability,
            WagePence = a.AskingWagePence,
            HiredOnDay = _clock.Day,
            Shift = shiftId is null ? DefaultShift(a.Role) : ShiftPattern.Find(shiftId),
            DayOff1 = (DayOfWeek)((n * 2 + 2) % 7),
            DayOff2 = (DayOfWeek)((n * 2 + 3) % 7),
        };
        // Nobody's first day is a day off: move it on if it is today.
        while (!e.WorksOn(_clock.DayOfWeek))
        {
            e.DayOff1 = (DayOfWeek)(((int)e.DayOff1 + 2) % 7);
            e.DayOff2 = (DayOfWeek)(((int)e.DayOff2 + 2) % 7);
        }

        _employees.Add(e);
        TeamChanged?.Invoke();
        return e;
    }

    private ShiftPattern DefaultShift(StaffRole role)
    {
        // Alternate earlies and lates within a role so the whole day is covered.
        int same = 0;
        foreach (Employee e in _employees)
            if (e.Role == role) same++;
        if (role == StaffRole.Manager) return ShiftPattern.Find("day");
        return ShiftPattern.Find(same % 2 == 0 ? "early" : "late");
    }

    public bool Dismiss(int employeeId)
    {
        Employee? e = Find(employeeId);
        if (e is null) return false;
        Remove(e);
        return true;
    }

    private void Remove(Employee e)
    {
        ReleaseWork(e);
        _employees.Remove(e);
        TeamChanged?.Invoke();
    }

    public Employee? Find(int employeeId) => _employees.Find(e => e.Id == employeeId);

    public void SetShift(int employeeId, string shiftId)
    {
        Employee? e = Find(employeeId);
        if (e is null) return;
        e.Shift = ShiftPattern.Find(shiftId);
        TeamChanged?.Invoke();
    }

    public void SetDaysOff(int employeeId, DayOfWeek first, DayOfWeek second)
    {
        Employee? e = Find(employeeId);
        if (e is null) return;
        e.DayOff1 = first;
        e.DayOff2 = second;
        TeamChanged?.Invoke();
    }

    /// <summary>A pay rise of the given percentage. Morale responds over the following days, with a small lift at once.</summary>
    public void GiveRaise(int employeeId, double percent)
    {
        Employee? e = Find(employeeId);
        if (e is null || percent <= 0) return;
        e.WagePence = (int)Math.Round(e.WagePence * (1 + percent / 100.0));
        e.Morale = Math.Min(100, e.Morale + percent);
        TeamChanged?.Invoke();
    }

    /// <summary>
    /// Sends someone on a course: it costs money, they are away for the rest of today and tomorrow, and
    /// they come back more skilled. False if there is not enough money or they are already fully skilled.
    /// </summary>
    /// <summary>True if the person can be promoted: a week's service, reasonable skill and not senior already.</summary>
    public bool CanPromote(Employee e) => !e.Senior && e.Skill >= 0.5 && _clock.Day - e.HiredOnDay >= 7;

    /// <summary>Promotes someone to the senior grade: more pay, more skill and a lift in morale.</summary>
    public bool Promote(int employeeId)
    {
        Employee? e = Find(employeeId);
        if (e is null || !CanPromote(e)) return false;
        e.Senior = true;
        e.WagePence = (int)Math.Round(e.WagePence * (1.0 + PromotionRaise));
        e.Skill = Math.Min(1.0, e.Skill + 0.08);
        e.Morale = Math.Min(100, e.Morale + 15);
        TeamChanged?.Invoke();
        return true;
    }

    /// <summary>
    /// Holidays: now and then someone books a few days off, starting the day after tomorrow so cover can
    /// be arranged. Holiday is paid at the usual hours.
    /// </summary>
    private void UpdateHoliday(Employee e)
    {
        int today = _clock.Day;
        if (e.State == StaffState.OnHoliday && today > e.HolidayUntilDay)
        {
            e.HolidayFromDay = e.HolidayUntilDay = -1;
            e.Morale = Math.Min(100, e.Morale + 8);
            SetOffDuty(e);
        }

        if (e.HolidayFromDay >= 0 && today >= e.HolidayFromDay && today <= e.HolidayUntilDay)
        {
            if (e.State != StaffState.OnHoliday && e.State != StaffState.Training)
            {
                ReleaseWork(e);
                e.State = StaffState.OnHoliday;
                e.Activity = "On holiday";
            }

            if (e.State == StaffState.OnHoliday && e.WorksOn(_clock.DayOfWeek))
            {
                long pay = (long)Math.Round(e.WagePence * e.Shift.Hours);
                _finance.Spend(LedgerCategory.Wages, pay);
                e.WagesPaidPence += pay;
            }

            return;
        }

        if (e.HolidayFromDay >= 0 || today - e.HiredOnDay < 14 || _rng.NextDouble() >= 1.0 / 40.0) return;
        e.HolidayFromDay = today + 2;
        e.HolidayUntilDay = today + 2 + _rng.Next(2, 5);
        HolidayBooked?.Invoke(e);
        TeamChanged?.Invoke();
    }

    /// <summary>Books a holiday for someone (the same thing they do for themselves from time to time).</summary>
    public bool BookHoliday(int employeeId, int fromDay, int days)
    {
        Employee? e = Find(employeeId);
        if (e is null || e.HolidayFromDay >= 0 || days <= 0 || fromDay <= _clock.Day) return false;
        e.HolidayFromDay = fromDay;
        e.HolidayUntilDay = fromDay + days - 1;
        HolidayBooked?.Invoke(e);
        TeamChanged?.Invoke();
        return true;
    }

    public bool Train(int employeeId)
    {
        Employee? e = Find(employeeId);
        if (e is null || e.Skill >= 1.0 || e.State == StaffState.Training) return false;
        if (!_finance.TrySpend(LedgerCategory.Wages, TrainingCostPence)) return false;
        ReleaseWork(e);
        e.State = StaffState.Training;
        e.Activity = "On a training course";
        e.TrainingUntilDay = _clock.Day + 1;
        TeamChanged?.Invoke();
        return true;
    }

    // ------------------------------------------------------------------------------------------------
    // The step
    // ------------------------------------------------------------------------------------------------

    public void Update(double minutes)
    {
        if (minutes <= 0) return;
        ManagerOnDuty = false;
        foreach (Employee e in _employees)
            if (e.Role == StaffRole.Manager && e.State == StaffState.Working) ManagerOnDuty = true;

        double paid = 0;
        foreach (Employee e in _employees)
        {
            Step(e, minutes);
            if (e.State is not (StaffState.Working or StaffState.Arriving)) continue;
            double wage = e.WagePence * minutes / 60.0;
            paid += wage;
            e.HoursWorked += minutes / 60.0;
            e.WagesPaidPence += (long)Math.Round(wage);
        }

        // Wages leave the bank as they are earned, in whole pounds.
        _wageDebt += paid;
        if (_wageDebt >= 100)
        {
            long pence = (long)_wageDebt;
            _wageDebt -= pence;
            _finance.Spend(LedgerCategory.Wages, pence);
        }

        UpdateLanes();
        UpdateFloor();
    }

    /// <summary>Tells the customer side who is about: staff for age checks, a guard at the door, and which counters have nobody.</summary>
    private void UpdateFloor()
    {
        int onFloor = 0;
        bool guard = false, baker = false, oven = false;
        foreach (Employee e in _employees)
        {
            if (e.Role == StaffRole.Baker) baker = true;
            if (e.State != StaffState.Working) continue;
            onFloor++;
            if (e.Role == StaffRole.Security) guard = true;
        }

        _customers.StaffOnFloor = onFloor;
        _customers.GuardOnDuty = guard;
        _customers.UnstaffedCounters.Clear();
        foreach (PlacedObject o in _building.Objects.Values)
        {
            EquipmentDef def = _building.DefOf(o);
            if (def.ServedBy == nameof(StaffRole.Baker)) oven = true;
            if (def.ServedBy.Length == 0 || !def.IsStockable) continue;
            bool staffed = false;
            foreach (Employee e in _employees)
                if (e.PostId == o.Id && e.AtPost && e.State == StaffState.Working) staffed = true;
            if (!staffed) _customers.UnstaffedCounters.Add(o.Id);
        }

        BakeryRunning = baker && oven;
    }

    /// <summary>True while the store employs a baker and has an oven: fresh bakery lines are then baked, not ordered.</summary>
    public bool BakeryRunning { get; private set; }

    // ------------------------------------------------------------------------------------------------
    // Counters, the bakery and repairs
    // ------------------------------------------------------------------------------------------------

    /// <summary>Counter staff and bakers stand at a counter or oven of their own.</summary>
    private void WorkPost(Employee e, double minutes)
    {
        string role = e.Role.ToString();
        if (e.PostId != 0 && (!_building.Objects.TryGetValue(e.PostId, out PlacedObject? still) || _building.DefOf(still).ServedBy != role))
        {
            e.PostId = 0;
            e.AtPost = false;
        }

        if (e.PostId == 0)
        {
            PlacedObject? best = null;
            float bestDistance = float.MaxValue;
            foreach (PlacedObject o in _building.Objects.Values)
            {
                if (_building.DefOf(o).ServedBy != role || PostCell(o, e) is null) continue;
                bool taken = false;
                foreach (Employee other in _employees)
                    if (other != e && other.PostId == o.Id) taken = true;
                if (taken) continue;
                CellRect r = _building.FootprintOf(o);
                float d = MathF.Abs(r.X * GridConstants.CellSize - e.X) + MathF.Abs(r.Z * GridConstants.CellSize - e.Z);
                if (d >= bestDistance) continue;
                bestDistance = d;
                best = o;
            }

            if (best is null)
            {
                e.Activity = e.Role == StaffRole.Baker ? "There is no free oven to work at" : "There is no free counter to work at";
                Wander(e, minutes);
                return;
            }

            e.PostId = best.Id;
            e.AtPost = false;
            e.BakeTimer = BatchMinutes;
        }

        PlacedObject post = _building.Objects[e.PostId];
        EquipmentDef def = _building.DefOf(post);
        if (!e.AtPost)
        {
            NavCell? cell = PostCell(post, e);
            e.Activity = $"Walking to the {def.DisplayName.ToLowerInvariant()}";
            if (cell is null || Walk(e, cell.Value, minutes) == WalkResult.Stuck)
            {
                e.PostId = 0;
                return;
            }

            if (NavCell.At(e.X, e.Z) != cell.Value) return;
            e.AtPost = true;
            FaceObject(e, post.Id);
        }

        if (e.Role != StaffRole.Baker)
        {
            e.Activity = $"Serving at the {def.DisplayName.ToLowerInvariant()}";
            return;
        }

        if (Maintenance is not null && Maintenance.IsBroken(post.Id))
        {
            e.Activity = "The oven has broken down";
            return;
        }

        e.Activity = "Baking";
        e.BakeTimer -= minutes * SpeedFactor(e);
        if (e.BakeTimer > 0) return;
        e.BakeTimer = BatchMinutes;
        Bake();
    }

    /// <summary>
    /// Where its member of staff stands: behind a counter, and for anything else in front, behind or
    /// beside it, whichever they can walk to from where they are.
    /// </summary>
    private NavCell? PostCell(PlacedObject o, Employee e)
    {
        var here = NavCell.At(e.X, e.Z);
        NavCell? back = _customers.AccessCell(o.Id, back: true);
        if (_building.DefOf(o).IsStockable) return CanWalk(here, back) ? back : null;
        NavCell? front = _customers.AccessCell(o.Id, back: false);
        if (CanWalk(here, front)) return front;
        if (CanWalk(here, back)) return back;
        NavCell? beside = AnyNeighbour(o);
        return CanWalk(here, beside) ? beside : null;
    }

    private bool CanWalk(NavCell from, NavCell? to) => to is not null && _nav.FieldTo(to.Value) is { } field && field.Reaches(from);

    /// <summary>
    /// One batch from the oven: the fresh bakery line the shelves are shortest of. The ingredients cost a
    /// third of buying it in, and it is at its best for two days.
    /// </summary>
    private void Bake()
    {
        ProductCatalog catalog = _stock.Catalog;
        int best = -1, bestShort = 0;
        for (int i = 0; i < catalog.Count; i++)
        {
            ProductDef p = catalog[i];
            if (!IsBakedInStore(catalog, p) || !_stock.IsRanged(i)) continue;
            int missing = _stock.ShelfCapacity(i) - _stock.ShelfUnits(i) - _stock.WarehouseUnits(i) - _stock.OnOrderUnits(i) - _stock.GoodsInUnits(i);
            if (missing <= bestShort) continue;
            bestShort = missing;
            best = i;
        }

        if (best < 0) return;
        int units = Math.Min(BatchUnits, bestShort);
        long bought = units * _stock.CostPrice(best);
        long ingredients = (long)Math.Round(bought * IngredientShare);
        if (!_finance.TrySpend(LedgerCategory.StockPurchases, ingredients)) return;
        // The saving against buying it in is profit, taken as the batch comes out of the oven.
        _finance.Today.CostOfSales -= bought - ingredients;
        _stock.Receive(best, units, _clock.Day + 2);
        BakedUnitsToday += units;
    }

    /// <summary>Bread, rolls and pastries can be baked in the store; biscuits and wrapped cakes cannot.</summary>
    public static bool IsBakedInStore(ProductCatalog catalog, ProductDef p) =>
        catalog.Departments[p.Department].Id == "biscuits_bakery" && p.ShelfLifeDays <= 7;

    /// <summary>Home delivery, when the store offers it.</summary>
    public Operations.HomeDeliverySystem? HomeDelivery { get; set; }

    /// <summary>
    /// A driver takes the oldest online order, walks the shop picking it from the shelves, carries it out
    /// to the van at the edge of the plot and is away on the round until it is delivered.
    /// </summary>
    private void WorkDeliveries(Employee e, double minutes)
    {
        Operations.HomeDeliverySystem? home = HomeDelivery;
        if (e.Away)
        {
            e.Activity = $"Out delivering order {e.Order!.Id}";
            e.AwayTimer -= minutes;
            if (e.AwayTimer > 0) return;
            home?.Complete(e.Order);
            e.Order = null;
            e.AwayTimer = -1;
            return;
        }

        if (home is null || !home.Enabled)
        {
            e.Activity = "Home delivery is switched off";
            Wander(e, minutes);
            return;
        }

        if (e.Order is null)
        {
            e.Order = home.TakeNext(e.Id);
            e.PickLine = 0;
            if (e.Order is null)
            {
                e.Activity = "Waiting for online orders";
                Wander(e, minutes);
                return;
            }
        }

        Operations.OnlineOrder order = e.Order;
        if (e.PickLine < order.Lines.Count)
        {
            (int product, int qty) = order.Lines[e.PickLine];
            (int objectId, int shelf, NavCell cell)? at = FindOnShelf(e, product);
            if (at is null)
            {
                e.PickLine++;
                return;
            }

            e.Activity = $"Picking order {order.Id}: {_stock.Catalog[product].DisplayName}";
            WalkResult r = Walk(e, at.Value.cell, minutes);
            if (r == WalkResult.Walking) return;
            if (r == WalkResult.Arrived)
            {
                FaceObject(e, at.Value.objectId);
                home.AddPicked(order, product, _stock.TakeFromShelf(at.Value.objectId, at.Value.shelf, product, qty));
            }

            e.PickLine++;
            return;
        }

        if (order.Picked.Count == 0)
        {
            home.Dispatch(order);   // nothing on it was in stock: the order is missed
            e.Order = null;
            return;
        }

        e.Activity = $"Taking order {order.Id} out to the van";
        NavCell? street = _customers.StreetCell;
        if (street is not null && Walk(e, street.Value, minutes) == WalkResult.Walking) return;
        home.Dispatch(order);
        e.AwayTimer = Operations.HomeDeliverySystem.RoundMinutes;
    }

    /// <summary>A shelf holding the product that the employee can walk to.</summary>
    private (int ObjectId, int Shelf, NavCell Cell)? FindOnShelf(Employee e, int product)
    {
        var here = NavCell.At(e.X, e.Z);
        foreach (FixtureStock fixture in _stock.Fixtures.Values)
        {
            if (!_building.Objects.TryGetValue(fixture.ObjectId, out PlacedObject? o)) continue;
            EquipmentDef def = _building.DefOf(o);
            for (int shelf = 0; shelf < fixture.Shelves.Length; shelf++)
            {
                ShelfFacing? facing = fixture.Shelves[shelf].Find(f => f.Product == product);
                if (facing is null || facing.Stock.Total == 0) continue;
                (ShelfLevelDef _, bool back) = StoreStock.ShelfOf(def, shelf);
                NavCell? cell = _customers.AccessCell(fixture.ObjectId, back);
                if (CanWalk(here, cell)) return (fixture.ObjectId, shelf, cell!.Value);
            }
        }

        return null;
    }

    /// <summary>The technician goes to whatever has been broken longest and mends it.</summary>
    private void WorkRepairs(Employee e, double minutes)
    {
        if (Maintenance is null)
        {
            Wander(e, minutes);
            return;
        }

        if (e.RepairId != 0 && !Maintenance.IsBroken(e.RepairId))
        {
            e.RepairId = 0;
            e.RepairTimer = -1;
        }

        if (e.RepairId == 0)
        {
            Operations.Breakdown? oldest = null;
            foreach (Operations.Breakdown b in Maintenance.Broken.Values)
                if (b.TechnicianId == 0 && (oldest is null || b.Since < oldest.Since)) oldest = b;
            if (oldest is null)
            {
                e.Activity = "Checking the equipment";
                Wander(e, minutes, pause: 5);
                return;
            }

            oldest.TechnicianId = e.Id;
            e.RepairId = oldest.ObjectId;
            e.RepairTimer = -1;
            e.HasTarget = false;
        }

        PlacedObject target = _building.Objects[e.RepairId];
        string name = _building.DefOf(target).DisplayName.ToLowerInvariant();
        if (e.RepairTimer < 0)
        {
            NavCell? cell = _customers.AccessCell(target.Id, back: false) ?? AnyNeighbour(target);
            e.Activity = $"Going to mend the {name}";
            if (cell is null || Walk(e, cell.Value, minutes) == WalkResult.Stuck)
            {
                e.Activity = $"Cannot reach the broken {name}";
                Maintenance.Broken[e.RepairId].TechnicianId = 0;
                e.RepairId = 0;
                return;
            }

            if (NavCell.At(e.X, e.Z) != cell.Value) return;
            e.RepairTimer = Operations.MaintenanceSystem.TechnicianMinutes / SpeedFactor(e);
            FaceObject(e, target.Id);
            return;
        }

        e.Activity = $"Mending the {name}";
        e.RepairTimer -= minutes;
        if (e.RepairTimer > 0) return;
        int mended = e.RepairId;
        e.RepairId = 0;
        e.RepairTimer = -1;
        Maintenance.Repair(mended);
    }

    private bool ShouldBeAtWork(Employee e)
    {
        if (!e.WorksOn(_clock.DayOfWeek)) return false;
        double m = _clock.MinuteOfDay;
        return m >= e.Shift.StartMinute && m < e.Shift.EndMinute;
    }

    private void Step(Employee e, double minutes)
    {
        switch (e.State)
        {
            case StaffState.Training:
            case StaffState.OffSick:
            case StaffState.OnHoliday:
                return;

            case StaffState.OffDuty:
                if (!ShouldBeAtWork(e)) return;
                // Sickness is decided once, as the day's shift begins.
                bool rolled = e.SickRollDay == _clock.Day;
                e.SickRollDay = _clock.Day;
                if (!rolled && _rng.NextDouble() < (1.0 - e.Reliability) * 0.06)
                {
                    e.State = StaffState.OffSick;
                    e.Activity = "Off sick today";
                    return;
                }

                NavCell? street = _customers.StreetCell;
                if (street is null)
                {
                    e.Activity = "Cannot get into the store";
                    return;
                }

                (e.X, e.Z) = street.Value.Centre;
                e.State = StaffState.Arriving;
                e.Activity = "Arriving for work";
                e.WorkedSinceBreak = 0;
                e.HasTarget = false;
                return;

            case StaffState.Arriving:
                // On the premises: straight to work.
                e.State = StaffState.Working;
                return;

            case StaffState.Leaving:
            {
                NavCell? exit = _customers.StreetCell;
                if (exit is null || Walk(e, exit.Value, minutes) != WalkResult.Walking) SetOffDuty(e);
                return;
            }

            case StaffState.OnBreak:
                e.Timer -= minutes;
                if (e.HasTarget && Walk(e, e.Target, minutes) != WalkResult.Walking) e.HasTarget = false;
                if (e.Timer > 0) return;
                e.State = StaffState.Working;
                e.WorkedSinceBreak = 0;
                e.HasTarget = false;
                return;
        }

        // Working.
        if (!ShouldBeAtWork(e))
        {
            // A cashier with people waiting sees them through first.
            if (e.Role == StaffRole.Cashier && e.LaneId != 0 && _customers.Lanes.TryGetValue(e.LaneId, out CheckoutLane? busy) && busy.Queue.Count > 0)
            {
                busy.Closing = true;
            }
            else
            {
                ReleaseWork(e);
                e.State = StaffState.Leaving;
                e.Activity = "Going home";
                return;
            }
        }

        e.WorkedSinceBreak += minutes;
        if (e.WorkedSinceBreak >= BreakAfterHours * 60 && CanBreakNow(e))
        {
            ReleaseWork(e);
            e.State = StaffState.OnBreak;
            e.Timer = BreakMinutes;
            e.Activity = "On a break";
            NavCell? rest = RestCell(e);
            e.HasTarget = rest is not null;
            if (rest is not null) e.Target = rest.Value;
            else e.Morale = Math.Max(0, e.Morale - 1.5);   // nowhere to sit down
            return;
        }

        switch (e.Role)
        {
            case StaffRole.Cashier:
                WorkTill(e, minutes);
                break;
            case StaffRole.ShelfStacker:
                if (e.Haul is not null) WorkGoodsIn(e, minutes);
                else WorkShelves(e, minutes);
                break;
            case StaffRole.Baker:
            case StaffRole.Butcher:
            case StaffRole.Fishmonger:
            case StaffRole.DeliAssistant:
                WorkPost(e, minutes);
                break;
            case StaffRole.Security:
                e.Activity = "Watching for shoplifters";
                Wander(e, minutes, pause: 2);
                break;
            case StaffRole.Maintenance:
                WorkRepairs(e, minutes);
                break;
            case StaffRole.Driver:
                WorkDeliveries(e, minutes);
                break;
            case StaffRole.WarehouseAssistant:
                if (!WorkGoodsIn(e, minutes))
                {
                    e.Activity = "Waiting for the next delivery";
                    Wander(e, minutes);
                }

                break;
            case StaffRole.Cleaner:
                WorkCleaning(e, minutes);
                break;
            default:
                WorkManaging(e, minutes);
                break;
        }
    }

    private bool CanBreakNow(Employee e)
    {
        if (e.Role == StaffRole.Cashier && e.LaneId != 0 && _customers.Lanes.TryGetValue(e.LaneId, out CheckoutLane? lane) && lane.Queue.Count > 0)
        {
            lane.Closing = true;
            return false;
        }

        return (e.Job is null || !e.Job.Loaded) && (e.Haul is null || !e.Haul.Loaded);
    }

    private void SetOffDuty(Employee e)
    {
        ReleaseWork(e);
        e.State = StaffState.OffDuty;
        e.Activity = "Off duty";
        e.HasTarget = false;
    }

    /// <summary>Hands back whatever the person was in the middle of: their till, their shelf, the stock in their hands.</summary>
    private void ReleaseWork(Employee e)
    {
        if (e.LaneId != 0 && _customers.Lanes.TryGetValue(e.LaneId, out CheckoutLane? lane) && lane.CashierId == e.Id)
        {
            lane.CashierId = 0;
            lane.Closing = false;
        }

        e.LaneId = 0;
        e.AtPost = false;
        e.PostId = 0;
        if (e.RepairId != 0 && Maintenance is not null && Maintenance.Broken.TryGetValue(e.RepairId, out Operations.Breakdown? mine) && mine.TechnicianId == e.Id)
            mine.TechnicianId = 0;
        e.RepairId = 0;
        e.RepairTimer = -1;
        if (e.Order is not null)
        {
            // A round already under way is finished; an order still being picked goes back on the shelf.
            if (e.Away) HomeDelivery?.Complete(e.Order);
            else HomeDelivery?.PutBack(e.Order);
            e.Order = null;
            e.AwayTimer = -1;
        }

        if (e.Job is not null)
        {
            foreach ((int _, int product, LotList lots) in e.Job.Load)
            {
                if (lots.Total == 0) continue;
                foreach (StockLot lot in lots.Lots) _stock.Receive(product, lot.Qty, lot.ExpiryDay);
            }

            _claimed.Remove((e.Job.ObjectId, e.Job.Back));
            e.Job = null;
        }

        if (e.Haul is not null)
        {
            foreach ((int product, LotList lots) in e.Haul.Load)
                if (lots.Total > 0) _stock.ReturnGoodsIn(product, lots);
            e.Haul = null;
        }
    }

    private double SpeedFactor(Employee e) => (0.7 + 0.6 * e.Skill) * (ManagerOnDuty && e.Role != StaffRole.Manager ? 1.1 : 1.0) * (0.85 + 0.3 * e.Morale / 100.0);

    private WalkResult Walk(Employee e, NavCell target, double minutes)
    {
        if (!e.HasTarget || e.Target != target)
        {
            e.Target = target;
            e.HasTarget = true;
            e.Field = null;
        }

        float x = e.X, z = e.Z, dx = e.DirX, dz = e.DirZ;
        WalkResult r = NavWalk.Step(_nav, ref x, ref z, ref dx, ref dz, ref e.Field, ref e.FieldVersion, target, WalkSpeed * minutes);
        e.X = x;
        e.Z = z;
        e.DirX = dx;
        e.DirZ = dz;
        return r;
    }

    // ------------------------------------------------------------------------------------------------
    // Cashiers
    // ------------------------------------------------------------------------------------------------

    private void WorkTill(Employee e, double minutes)
    {
        if (e.LaneId != 0 && (!_customers.Lanes.TryGetValue(e.LaneId, out CheckoutLane? lane) || lane.CashierId != e.Id))
        {
            e.LaneId = 0;
            e.AtPost = false;
        }

        if (e.LaneId == 0)
        {
            // Take the nearest staffed till that has nobody on it.
            CheckoutLane? best = null;
            float bestDistance = float.MaxValue;
            foreach (CheckoutLane candidate in _customers.Lanes.Values)
            {
                if (candidate.Def.Checkout != CheckoutKind.Staffed || candidate.CashierId != 0) continue;
                NavCell? post = CashierCell(candidate);
                if (post is null) continue;
                (float px, float pz) = post.Value.Centre;
                float d = MathF.Abs(px - e.X) + MathF.Abs(pz - e.Z);
                if (d >= bestDistance) continue;
                bestDistance = d;
                best = candidate;
            }

            if (best is null)
            {
                e.Activity = "Waiting for a free till";
                Wander(e, minutes);
                return;
            }

            best.CashierId = e.Id;
            best.Closing = false;
            e.LaneId = best.ObjectId;
            e.AtPost = false;
        }

        CheckoutLane mine = _customers.Lanes[e.LaneId];
        mine.SpeedFactor = SpeedFactor(e);
        if (e.AtPost)
        {
            e.Activity = mine.Queue.Count > 0 ? $"Serving at the {mine.Def.DisplayName.ToLowerInvariant()}" : $"At the {mine.Def.DisplayName.ToLowerInvariant()}";
            return;
        }

        NavCell? cell = CashierCell(mine);
        if (cell is null)
        {
            mine.CashierId = 0;
            e.LaneId = 0;
            return;
        }

        e.Activity = "Walking to a till";
        WalkResult r = Walk(e, cell.Value, minutes);
        if (r == WalkResult.Arrived)
        {
            e.AtPost = true;
            e.DirX = -mine.NormalX;
            e.DirZ = -mine.NormalZ;
            FaceLane(e, mine);
        }
        else if (r == WalkResult.Stuck)
        {
            mine.CashierId = 0;
            e.LaneId = 0;
        }
    }

    private void FaceLane(Employee e, CheckoutLane lane)
    {
        if (!_building.Objects.TryGetValue(lane.ObjectId, out PlacedObject? o)) return;
        CellRect r = _building.FootprintOf(o);
        float dx = (r.X + r.W * 0.5f) * GridConstants.CellSize - e.X, dz = (r.Z + r.D * 0.5f) * GridConstants.CellSize - e.Z;
        float d = MathF.Sqrt(dx * dx + dz * dz);
        if (d < 1e-3f) return;
        e.DirX = dx / d;
        e.DirZ = dz / d;
    }

    /// <summary>Where the cashier stands: behind the till if there is room, otherwise at either end.</summary>
    private NavCell? CashierCell(CheckoutLane lane)
    {
        NavCell? back = _customers.AccessCell(lane.ObjectId, back: true);
        if (back is not null) return back;
        if (!_building.Objects.TryGetValue(lane.ObjectId, out PlacedObject? o)) return null;
        CellRect r = _building.FootprintOf(o);
        const float cell = GridConstants.CellSize;
        float cx = (r.X + r.W * 0.5f) * cell, cz = (r.Z + r.D * 0.5f) * cell;
        // Either end of the till, along the axis the customers do not use.
        (float X, float Z)[] ends = lane.NormalX != 0
            ? new[] { (cx - 0.01f, r.Z * cell - 0.25f), (cx - 0.01f, r.MaxZ * cell + 0.25f) }
            : new[] { (r.X * cell - 0.25f, cz - 0.01f), (r.MaxX * cell + 0.25f, cz - 0.01f) };
        foreach ((float x, float z) in ends)
        {
            var c = NavCell.At(x, z);
            if (_nav.IsWalkable(c)) return c;
        }

        return null;
    }

    /// <summary>Staffed tills are open only with a cashier standing at them; self-service is always open.</summary>
    private void UpdateLanes()
    {
        foreach (CheckoutLane lane in _customers.Lanes.Values)
        {
            if (lane.Def.Checkout != CheckoutKind.Staffed)
            {
                lane.IsOpen = !_customers.OutOfOrder.Contains(lane.ObjectId);
                lane.SpeedFactor = 1.0;
                continue;
            }

            if (_customers.OutOfOrder.Contains(lane.ObjectId))
            {
                lane.IsOpen = false;
                continue;
            }

            Employee? cashier = lane.CashierId == 0 ? null : Find(lane.CashierId);
            if (cashier is null || cashier.LaneId != lane.ObjectId || cashier.State != StaffState.Working)
            {
                lane.CashierId = 0;
                lane.IsOpen = false;
                continue;
            }

            lane.IsOpen = cashier.AtPost;
        }
    }

    // ------------------------------------------------------------------------------------------------
    // Shelf stackers
    // ------------------------------------------------------------------------------------------------

    private void WorkShelves(Employee e, double minutes)
    {
        if (e.Job is null)
        {
            e.Timer -= minutes;
            if (e.Timer > 0)
            {
                Wander(e, minutes);
                return;
            }

            e.Job = FindJob(e);
            if (e.Job is null && _stock.TotalGoodsInUnits > 0 && !WarehouseStaffWorking())
            {
                // With no warehouse assistant in, a stacker with nothing to fill fetches the delivery.
                e.Haul = new HaulJob();
                e.HasTarget = false;
                return;
            }

            if (e.Job is null)
            {
                e.Activity = "Nothing to restock";
                e.Timer = 2;   // look again in a couple of minutes
                return;
            }

            _claimed.Add((e.Job.ObjectId, e.Job.Back));
            e.HasTarget = false;
        }

        StackerJob job = e.Job;
        if (!_building.Objects.ContainsKey(job.ObjectId))
        {
            ReleaseWork(e);
            return;
        }

        if (!job.Loaded)
        {
            NavCell? store = StorageCell(e, job);
            e.Activity = "Fetching stock from the warehouse";
            if (store is null)
            {
                e.Activity = "There is no warehouse storage to fetch from";
                ReleaseWork(e);
                e.Timer = 2;
                return;
            }

            if (Walk(e, store.Value, minutes) == WalkResult.Stuck)
            {
                e.Activity = "Cannot reach the warehouse storage";
                ReleaseWork(e);
                e.Timer = 2;
                return;
            }

            if (NavCell.At(e.X, e.Z) != store.Value) return;
            LoadUp(job);
            if (job.Units == 0)
            {
                ReleaseWork(e);
                e.Timer = 1;
                return;
            }

            job.Loaded = true;
            e.Timer = -1;
            return;
        }

        if (e.Timer < 0)
        {
            e.Activity = $"Carrying {job.Units} units to the shelves";
            WalkResult r = Walk(e, job.ShelfCell, minutes);
            if (r == WalkResult.Stuck)
            {
                ReleaseWork(e);
                e.Timer = 2;
                return;
            }

            if (r != WalkResult.Arrived) return;
            e.Timer = job.Units / (StackUnitsPerMinute * SpeedFactor(e));
            FaceObject(e, job.ObjectId);
            return;
        }

        e.Activity = "Filling shelves";
        e.Timer -= minutes;
        if (e.Timer > 0) return;
        StackedUnitsToday += job.Units;
        foreach ((int shelf, int product, LotList lots) in job.Load) _stock.PutOnShelf(job.ObjectId, shelf, product, lots);
        _claimed.Remove((job.ObjectId, job.Back));
        e.Job = null;
        e.Timer = 0;
    }

    // ------------------------------------------------------------------------------------------------
    // Deliveries
    // ------------------------------------------------------------------------------------------------

    private bool WarehouseStaffWorking()
    {
        foreach (Employee e in _employees)
            if (e.Role == StaffRole.WarehouseAssistant && e.State == StaffState.Working) return true;
        return false;
    }

    /// <summary>The goods-in point, if one has been placed.</summary>
    public PlacedObject? DeliveryPoint
    {
        get
        {
            PlacedObject? best = null;
            foreach (PlacedObject o in _building.Objects.Values)
                if (_building.DefOf(o).DeliveryPoint && (best is null || o.Id < best.Id)) best = o;
            return best;
        }
    }

    /// <summary>Where deliveries are left: beside the goods-in point, or at the kerb if there is none.</summary>
    public NavCell? DeliveryCell
    {
        get
        {
            PlacedObject? point = DeliveryPoint;
            if (point is not null && AnyNeighbour(point) is { } beside) return beside;
            return _customers.StreetCell;
        }
    }

    /// <summary>Fetches a cage of goods from the delivery point and puts it away. False when there is nothing to do.</summary>
    private bool WorkGoodsIn(Employee e, double minutes)
    {
        if (e.Haul is null)
        {
            if (_stock.TotalGoodsInUnits == 0) return false;
            e.Haul = new HaulJob();
            e.HasTarget = false;
        }

        HaulJob haul = e.Haul;
        if (!haul.Loaded)
        {
            NavCell? point = DeliveryCell;
            if (point is null || _stock.TotalGoodsInUnits == 0)
            {
                e.Haul = null;
                return false;
            }

            e.Activity = "Going to meet the delivery";
            WalkResult r = Walk(e, point.Value, minutes);
            if (r == WalkResult.Stuck)
            {
                e.Activity = "Cannot reach the delivery point";
                e.Haul = null;
                e.Timer = 2;
                return true;
            }

            if (r != WalkResult.Arrived) return true;
            TemperatureClass? kind = _stock.NextGoodsInClass();
            NavCell? store = kind is null ? null : StorageCellFor(e, kind.Value);
            if (store is null)
            {
                e.Activity = "There is nowhere to put the delivery";
                e.Haul = null;
                e.Timer = 2;
                return true;
            }

            haul.Load = _stock.TakeGoodsIn(HaulUnits, kind);
            haul.Store = store.Value;
            haul.Loaded = true;
            return true;
        }

        if (haul.Timer < 0)
        {
            e.Activity = $"Taking {haul.Units} units to the warehouse";
            WalkResult r = Walk(e, haul.Store, minutes);
            if (r == WalkResult.Stuck)
            {
                ReleaseWork(e);
                e.Timer = 2;
                return true;
            }

            if (r == WalkResult.Arrived) haul.Timer = haul.Units / (PutAwayUnitsPerMinute * SpeedFactor(e));
            return true;
        }

        e.Activity = "Putting a delivery away";
        haul.Timer -= minutes;
        if (haul.Timer > 0) return true;
        PutAwayUnitsToday += haul.Units;
        foreach ((int product, LotList lots) in haul.Load) _stock.PutAway(product, lots);
        e.Haul = null;
        return true;
    }

    private NavCell? StorageCellFor(Employee e, TemperatureClass wanted)
    {
        NavCell? best = null;
        float bestDistance = float.MaxValue;
        foreach (PlacedObject o in _building.Objects.Values)
        {
            EquipmentDef def = _building.DefOf(o);
            if (def.StorageCases <= 0 || def.Temperature != wanted) continue;
            NavCell? cell = _customers.AccessCell(o.Id, back: false) ?? AnyNeighbour(o);
            if (cell is null) continue;
            FlowField? field = _nav.FieldTo(cell.Value);
            if (field is null || !field.Reaches(NavCell.At(e.X, e.Z))) continue;
            (float cx, float cz) = cell.Value.Centre;
            float d = MathF.Abs(cx - e.X) + MathF.Abs(cz - e.Z);
            if (d >= bestDistance) continue;
            bestDistance = d;
            best = cell;
        }

        return best;
    }

    private void FaceObject(Employee e, int objectId)
    {
        if (!_building.Objects.TryGetValue(objectId, out PlacedObject? o)) return;
        CellRect r = _building.FootprintOf(o);
        float dx = (r.X + r.W * 0.5f) * GridConstants.CellSize - e.X, dz = (r.Z + r.D * 0.5f) * GridConstants.CellSize - e.Z;
        float d = MathF.Sqrt(dx * dx + dz * dz);
        if (d < 1e-3f) return;
        e.DirX = dx / d;
        e.DirZ = dz / d;
    }

    /// <summary>The side of a unit most in need of stock that the warehouse can supply and nobody else is doing.</summary>
    private StackerJob? FindJob(Employee e)
    {
        StackerJob? best = null;
        double bestScore = 0;
        foreach (FixtureStock fixture in _stock.Fixtures.Values)
        {
            if (!_building.Objects.TryGetValue(fixture.ObjectId, out PlacedObject? obj)) continue;
            EquipmentDef def = _building.DefOf(obj);
            int levels = def.Shelves.Count;
            for (int side = 0; side < (def.DoubleSided ? 2 : 1); side++)
            {
                bool back = side == 1;
                if (_claimed.Contains((fixture.ObjectId, back))) continue;
                double score = 0;
                for (int shelf = side * levels; shelf < (side + 1) * levels && shelf < fixture.Shelves.Length; shelf++)
                {
                    foreach (ShelfFacing f in fixture.Shelves[shelf])
                    {
                        int can = Math.Min(f.Capacity - f.Stock.Total, _stock.WarehouseUnits(f.Product));
                        if (can <= 0) continue;
                        // An empty facing is a lost sale now; a part-empty one can wait.
                        score += can + (f.Stock.Total == 0 ? 60 : 0);
                    }
                }

                if (score <= bestScore) continue;
                NavCell? cell = _customers.AccessCell(fixture.ObjectId, back);
                if (cell is null) continue;
                bestScore = score;
                best = new StackerJob { ObjectId = fixture.ObjectId, Back = back, ShelfCell = cell.Value };
            }
        }

        return best;
    }

    private void LoadUp(StackerJob job)
    {
        FixtureStock? fixture = _stock.FixtureOf(job.ObjectId);
        if (fixture is null || !_building.Objects.TryGetValue(job.ObjectId, out PlacedObject? obj)) return;
        int levels = _building.DefOf(obj).Shelves.Count;
        int room = CarryUnits;
        // Empty facings first, then the rest.
        for (int pass = 0; pass < 2 && room > 0; pass++)
        {
            for (int shelf = job.Back ? levels : 0; shelf < (job.Back ? levels * 2 : levels) && shelf < fixture.Shelves.Length && room > 0; shelf++)
            {
                foreach (ShelfFacing f in fixture.Shelves[shelf])
                {
                    if ((f.Stock.Total == 0) != (pass == 0)) continue;
                    int already = 0;
                    foreach ((int s, int p, LotList l) in job.Load)
                        if (s == shelf && p == f.Product) already += l.Total;
                    int take = Math.Min(room, f.Capacity - f.Stock.Total - already);
                    if (take <= 0) continue;
                    LotList lots = _stock.TakeFromWarehouse(f.Product, take);
                    if (lots.Total == 0) continue;
                    job.Load.Add((shelf, f.Product, lots));
                    room -= lots.Total;
                    if (room <= 0) break;
                }
            }
        }
    }

    /// <summary>The nearest piece of warehouse storage of the kind the job's first product needs.</summary>
    private NavCell? StorageCell(Employee e, StackerJob job)
    {
        TemperatureClass wanted = TemperatureClass.Ambient;
        FixtureStock? fixture = _stock.FixtureOf(job.ObjectId);
        if (fixture is not null)
        {
            bool found = false;
            foreach (List<ShelfFacing> shelf in fixture.Shelves)
            {
                foreach (ShelfFacing f in shelf)
                {
                    if (f.Capacity - f.Stock.Total <= 0 || _stock.WarehouseUnits(f.Product) == 0) continue;
                    wanted = _stock.Catalog[f.Product].Storage;
                    found = true;
                    break;
                }

                if (found) break;
            }
        }

        NavCell? best = null;
        float bestDistance = float.MaxValue;
        foreach (PlacedObject o in _building.Objects.Values)
        {
            EquipmentDef def = _building.DefOf(o);
            if (def.StorageCases <= 0 || def.Temperature != wanted) continue;
            NavCell? cell = _customers.AccessCell(o.Id, back: false) ?? AnyNeighbour(o);
            if (cell is null) continue;
            (float cx, float cz) = cell.Value.Centre;
            float d = MathF.Abs(cx - e.X) + MathF.Abs(cz - e.Z);
            if (d >= bestDistance) continue;
            bestDistance = d;
            best = cell;
        }

        return best;
    }

    /// <summary>Any walkable square touching an object, for things like pallets that can be reached from all round.</summary>
    private NavCell? AnyNeighbour(PlacedObject o)
    {
        CellRect r = _building.FootprintOf(o);
        int x0 = r.X / NavCell.FineCells - 1, x1 = (r.MaxX - 1) / NavCell.FineCells + 1;
        int z0 = r.Z / NavCell.FineCells - 1, z1 = (r.MaxZ - 1) / NavCell.FineCells + 1;
        for (int z = z0; z <= z1; z++)
            for (int x = x0; x <= x1; x++)
            {
                bool edge = x == x0 || x == x1 || z == z0 || z == z1;
                bool corner = (x == x0 || x == x1) && (z == z0 || z == z1);
                if (!edge || corner) continue;
                var c = new NavCell(x, z);
                if (_nav.IsWalkable(c)) return c;
            }

        return null;
    }

    // ------------------------------------------------------------------------------------------------
    // Cleaners and managers
    // ------------------------------------------------------------------------------------------------

    private void WorkCleaning(Employee e, double minutes)
    {
        e.Activity = _customers.Cleanliness < 99.5 ? "Cleaning" : "Keeping an eye out for mess";
        _customers.Clean(0.5 * SpeedFactor(e) * minutes);
        Wander(e, minutes, pause: 1.5);
    }

    private void WorkManaging(Employee e, double minutes)
    {
        e.Activity = "Running the shift";
        Wander(e, minutes, pause: 4);
    }

    /// <summary>Walks to somewhere on the shop floor, waits a little and picks somewhere else.</summary>
    private void Wander(Employee e, double minutes, double pause = 3)
    {
        if (e.HasTarget)
        {
            WalkResult r = Walk(e, e.Target, minutes);
            if (r == WalkResult.Walking) return;
            e.HasTarget = false;
            e.IdleTime = pause;
            return;
        }

        e.IdleTime -= minutes;
        if (e.IdleTime > 0) return;
        // A random indoor square, tried a few times.
        for (int attempt = 0; attempt < 8; attempt++)
        {
            int tx = _rng.Next(_building.WidthTiles), tz = _rng.Next(_building.DepthTiles);
            if (!_building.HasIndoorFloor(new TilePos(tx, tz))) continue;
            var cell = new NavCell(tx * 2 + _rng.Next(2), tz * 2 + _rng.Next(2));
            if (!_nav.IsWalkable(cell)) continue;
            FlowField? field = _nav.FieldTo(cell);
            if (field is null || !field.Reaches(NavCell.At(e.X, e.Z))) continue;
            e.Target = cell;
            e.HasTarget = true;
            e.Field = null;
            return;
        }

        e.IdleTime = 2;
    }

    private NavCell? RestCell(Employee e)
    {
        NavCell? best = null;
        float bestDistance = float.MaxValue;
        foreach (PlacedObject o in _building.Objects.Values)
        {
            if (!_building.DefOf(o).StaffRest) continue;
            NavCell? cell = _customers.AccessCell(o.Id, false) ?? AnyNeighbour(o);
            if (cell is null) continue;
            (float cx, float cz) = cell.Value.Centre;
            float d = MathF.Abs(cx - e.X) + MathF.Abs(cz - e.Z);
            if (d >= bestDistance) continue;
            bestDistance = d;
            best = cell;
        }

        return best;
    }

    // ------------------------------------------------------------------------------------------------
    // Saving and carrying over
    // ------------------------------------------------------------------------------------------------

    /// <summary>Puts a saved employee back on the books, off duty.</summary>
    internal Employee Restore(int id, string name, StaffRole role, double skill, double reliability, double morale, int wage, string shiftId,
        DayOfWeek off1, DayOfWeek off2, double hoursWorked, long wagesPaid, int hiredOnDay, int trainingUntilDay,
        bool senior = false, int holidayFrom = -1, int holidayUntil = -1)
    {
        var e = new Employee
        {
            Id = id, Name = name, Role = role, Skill = skill, Reliability = reliability, Morale = morale, WagePence = wage,
            Shift = ShiftPattern.Find(shiftId), DayOff1 = off1, DayOff2 = off2, HoursWorked = hoursWorked, WagesPaidPence = wagesPaid,
            HiredOnDay = hiredOnDay, TrainingUntilDay = trainingUntilDay, Senior = senior, HolidayFromDay = holidayFrom, HolidayUntilDay = holidayUntil,
        };
        if (holidayFrom >= 0 && _clock.Day >= holidayFrom && _clock.Day <= holidayUntil)
        {
            e.State = StaffState.OnHoliday;
            e.Activity = "On holiday";
        }

        if (trainingUntilDay >= 0)
        {
            e.State = StaffState.Training;
            e.Activity = "On a training course";
        }

        _employees.Add(e);
        _nextId = Math.Max(_nextId, id + 1);
        return e;
    }

    /// <summary>Sends everyone off the floor, returning carried stock to the warehouse. They walk back in if their shift is still on.</summary>
    internal void ClearFloor()
    {
        foreach (Employee e in _employees)
        {
            if (e.State is StaffState.Training or StaffState.OffSick) continue;
            SetOffDuty(e);
        }
    }

    /// <summary>Takes over the team of the same store on its previous plot.</summary>
    internal void AdoptTeam(StaffSystem previous)
    {
        previous.ClearFloor();
        _employees.AddRange(previous._employees);
        _applicants.Clear();
        _applicants.AddRange(previous._applicants);
        _applicantsDay = previous._applicantsDay;
        _nextId = previous._nextId;
        _wageDebt = previous._wageDebt;
    }
}
