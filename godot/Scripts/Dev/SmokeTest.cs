using System;
using System.Linq;
using System.Collections.Generic;
using System.Threading.Tasks;
using Godot;
using SupermarketTycoon.Bridge;
using SupermarketTycoon.Build;
using SupermarketTycoon.Core;
using SupermarketTycoon.Core.Building;
using SupermarketTycoon.Core.Common;
using SupermarketTycoon.Core.Construction;
using SupermarketTycoon.Core.Definitions;
using SupermarketTycoon.Core.Persistence;
using SupermarketTycoon.Views;

namespace SupermarketTycoon.Dev;

/// <summary>
/// Automated end-to-end check of the running game, used during development and by CI. It is only active
/// when the game is started with the user argument "--smoke-test":
///
///     godot --path godot -- --smoke-test [--screenshots=some/folder]
///
/// It builds a small store through the real tools and commands, checks the result, saves and reloads
/// it, optionally writes screenshots, and exits with code 0 on success or 1 on failure.
/// </summary>
public partial class SmokeTest : Node
{
    private readonly List<string> _failures = new();
    private Main _main = null!;
    private string? _screenshotDir;

    public static bool Requested => Array.IndexOf(OS.GetCmdlineUserArgs(), "--smoke-test") >= 0;

    public override void _Ready()
    {
        _main = GetParent<Main>();
        foreach (string arg in OS.GetCmdlineUserArgs())
            if (arg.StartsWith("--screenshots=", StringComparison.Ordinal)) _screenshotDir = arg["--screenshots=".Length..];
        _ = RunAsync();
    }

    private async Task RunAsync()
    {
        try
        {
            await Frames(3);
            if (!MainOnly) await ReleaseChecks();
            if (!ReleaseOnly)
            {
                GameRoot.Instance.NewGame(new GameSettings());
                await Frames(3);
                await Run();
            }
        }
        catch (Exception e)
        {
            _failures.Add($"Exception: {e}");
        }

        foreach (string failure in _failures) GD.PrintErr($"[smoke] FAIL: {failure}");
        GD.Print(_failures.Count == 0 ? "[smoke] PASSED" : $"[smoke] FAILED ({_failures.Count})");
        GetTree().Quit(_failures.Count == 0 ? 0 : 1);
    }

    private async Task Run()
    {
        GameRoot game = GameRoot.Instance;
        BuildController build = _main.Build;
        var reg = game.Assets.Core;

        for (int i = 0; i < 900 && !_main.Thumbnails.Idle; i++) await Frames(1);
        Check(_main.Thumbnails.Idle && _main.Thumbnails.Get(game.Assets.Equipment(0).Scene) is not null, "build menu pictures were rendered");
        await RealInputChecks();
        BuildingModel b = game.Sim.Building;

        // --- floors, through the floor tool ---
        Drag(new FloorTool(reg.FloorMaterials.IndexOf("vinyl_light")), new Vector3(8.5f, 0, 6.5f), new Vector3(27.5f, 0, 19.5f));
        Drag(new FloorTool(reg.FloorMaterials.IndexOf("concrete")), new Vector3(28.5f, 0, 6.5f), new Vector3(35.5f, 0, 19.5f));
        Drag(new FloorTool(reg.FloorMaterials.IndexOf("paving")), new Vector3(8.5f, 0, 20.5f), new Vector3(35.5f, 0, 23.5f));
        Check(b.HasFloor(new TilePos(8, 6)) && b.HasFloor(new TilePos(35, 19)) && !b.HasFloor(new TilePos(7, 6)), "floors laid by the floor tool");

        // --- walls, through the wall tool (straight lines) and commands (room outline) ---
        int brick = reg.WallMaterials.IndexOf("brick_red");
        Execute(new BuildWallsCommand(ConstructionSystem.EdgesAroundRect(8, 6, 36, 20), brick));
        Drag(new WallTool(reg.WallMaterials.IndexOf("plaster_white")), new Vector3(28f, 0, 6f), new Vector3(28f, 0, 20f));
        Check(b.Walls.Count == 2 * 28 + 2 * 14 + 14, $"wall count was {b.Walls.Count}");

        // --- doors, through the door tool ---
        Click(new OpeningTool(reg.Openings.IndexOf("door_auto_entrance")), new Vector3(14.4f, 0, 20.05f));
        Click(new OpeningTool(reg.Openings.IndexOf("door_single")), new Vector3(28.05f, 0, 12.5f));
        Click(new OpeningTool(reg.Openings.IndexOf("door_double")), new Vector3(36.04f, 0, 10.2f));
        Check(b.Openings.Count == 3, $"door count was {b.Openings.Count}");

        // --- windows, through the same tool ---
        Click(new OpeningTool(reg.Openings.IndexOf("window_2000")), new Vector3(20.4f, 0, 20.05f));
        Click(new OpeningTool(reg.Openings.IndexOf("window_2000")), new Vector3(24.4f, 0, 20.05f));
        Click(new OpeningTool(reg.Openings.IndexOf("window_1000")), new Vector3(10.5f, 0, 20.05f));
        Click(new OpeningTool(reg.Openings.IndexOf("window_1000")), new Vector3(8.02f, 0, 18.5f));
        Check(b.Openings.Count == 7, $"door and window count was {b.Openings.Count}");
        Click(new OpeningTool(reg.Openings.IndexOf("window_1000")), new Vector3(20.5f, 0, 20.05f));
        Check(b.Openings.Count == 7, "a window cannot be put where there already is one");

        // --- equipment ---
        int single = reg.Equipment.IndexOf("gondola_single_1000");
        int dbl = reg.Equipment.IndexOf("gondola_double_1000");
        int end = reg.Equipment.IndexOf("gondola_end_1000");
        for (int i = 0; i < 8; i++) Place(single, new CellPos(36 + i * 4, 24), Rotation.R0);                 // along the back wall
        for (int aisle = 0; aisle < 3; aisle++)
        {
            int x = 44 + aisle * 20;
            for (int i = 0; i < 4; i++) Place(dbl, new CellPos(x, 40 + i * 4), Rotation.R90);
            Place(end, new CellPos(x, 56), Rotation.R0);
        }

        int chiller = reg.Equipment.IndexOf("chiller_multideck_1000");
        for (int i = 0; i < 5; i++) Place(chiller, new CellPos(32, 36 + i * 4), Rotation.R90);               // along the left wall
        Place(reg.Equipment.IndexOf("chiller_drinks_glassdoor_1000"), new CellPos(32, 56), Rotation.R90);
        Place(reg.Equipment.IndexOf("chiller_drinks_glassdoor_1000"), new CellPos(32, 60), Rotation.R90);
        int upright = reg.Equipment.IndexOf("freezer_upright_glassdoor_1000");
        for (int i = 0; i < 4; i++) Place(upright, new CellPos(108, 28 + i * 4), Rotation.R270);             // along the right wall
        Place(reg.Equipment.IndexOf("freezer_chest_island_2000"), new CellPos(96, 56), Rotation.R90);
        Place(reg.Equipment.IndexOf("checkout_belt_3000"), new CellPos(68, 66), Rotation.R90);
        Place(reg.Equipment.IndexOf("checkout_kiosk_2000"), new CellPos(84, 66), Rotation.R270);
        Place(reg.Equipment.IndexOf("self_checkout_1000"), new CellPos(96, 72), Rotation.R180);
        Place(reg.Equipment.IndexOf("self_checkout_1000"), new CellPos(102, 72), Rotation.R180);
        Check(b.Objects.Count == 8 + 15 + 5 + 2 + 4 + 1 + 4, $"equipment count was {b.Objects.Count}");

        // --- the wider Milestone 2 range: stock room, shop floor extras and the pavement outside ---
        int before = b.Objects.Count;
        (string Id, int X, int Z, Rotation R)[] extras =
        {
            ("pallet_racking_2000", 116, 24, Rotation.R0), ("pallet_racking_2000", 124, 24, Rotation.R0),
            ("industrial_shelving_1000", 132, 24, Rotation.R0), ("industrial_shelving_1000", 136, 24, Rotation.R0),
            ("pallet_1000", 118, 62, Rotation.R0), ("pallet_1000", 124, 62, Rotation.R0), ("roll_cage_1000", 132, 62, Rotation.R0),
            ("basket_stack_500", 40, 72, Rotation.R0), ("promo_stand_1000", 100, 46, Rotation.R0),
            ("trolley_bay_2000", 80, 84, Rotation.R0), ("bench_2000", 104, 82, Rotation.R0),
            ("plant_pot_500", 44, 82, Rotation.R0), ("plant_pot_500", 64, 82, Rotation.R0), ("litter_bin_500", 98, 82, Rotation.R0),
            ("bollard_500", 40, 98, Rotation.R0), ("bollard_500", 48, 98, Rotation.R0), ("bollard_500", 56, 98, Rotation.R0),
            ("bollard_500", 64, 98, Rotation.R0), ("cycle_rack_2000", 124, 98, Rotation.R0),
        };
        foreach ((string id, int x, int z, Rotation r) in extras) Place(reg.Equipment.IndexOf(id), new CellPos(x, z), r);
        int placed = b.Objects.Count;
        Check(placed == before + extras.Length, $"placed {placed - before} of {extras.Length} extra items");

        // --- object tool: ghost, rotation, a valid and an invalid placement ---
        var objectTool = new ObjectTool(single);
        build.SetTool(objectTool);
        objectTool.PointerMoved(new Vector3(31f, 0, 17f), Vector2.Zero);
        objectTool.Rotate();
        objectTool.PrimaryPressed(new Vector3(31f, 0, 17f), Vector2.Zero);
        Check(b.Objects.Count == placed + 1, "object tool placed a shelf in the stock room");
        objectTool.PrimaryPressed(new Vector3(31f, 0, 17f), Vector2.Zero);
        Check(b.Objects.Count == placed + 1, "object tool refused to place a shelf on top of another");

        // --- select tool: select, rotate, move by dragging, delete, undo ---
        var select = new SelectTool();
        build.SetTool(select);
        PlacedObject kiosk = FindObject(b, "checkout_kiosk_2000");
        Vector3 kioskCentre = CoordinateMapper.ObjectTransform(b.DefOf(kiosk), kiosk.Position, kiosk.Rotation).Origin;
        Vector2 kioskScreen = _main.CameraRig.Camera.UnprojectPosition(kioskCentre + new Vector3(0, 0.4f, 0));
        select.PointerMoved(_main.CameraRig.GroundPoint(kioskScreen), kioskScreen);
        select.PrimaryPressed(_main.CameraRig.GroundPoint(kioskScreen), kioskScreen);
        select.PrimaryReleased(_main.CameraRig.GroundPoint(kioskScreen), kioskScreen);
        select.Rotate();
        Check(b.Objects[kiosk.Id].Rotation == kiosk.Rotation.Next(), "select tool rotated the counter till");
        build.Undo();
        Check(b.Objects[kiosk.Id].Rotation == kiosk.Rotation, "undo restored the rotation");

        select.PrimaryPressed(_main.CameraRig.GroundPoint(kioskScreen), kioskScreen);
        Vector2 target = _main.CameraRig.Camera.UnprojectPosition(kioskCentre + new Vector3(0.5f, 0.4f, 0f));
        select.PointerMoved(_main.CameraRig.GroundPoint(target), target);
        await Frames(2);
        if (_screenshotDir is not null) await Screenshot("3_moving");
        select.PrimaryReleased(_main.CameraRig.GroundPoint(target), target);
        Check(b.Objects[kiosk.Id].Position != kiosk.Position, "select tool moved the counter till by dragging");

        select.Delete();
        Check(!b.Objects.ContainsKey(kiosk.Id), "select tool deleted the counter till");
        build.Undo();
        Check(b.Objects.ContainsKey(kiosk.Id), "undo restored the deleted counter till");
        build.SetTool(new SelectTool());

        await ZoneAndBlueprintChecks();
        b = game.Sim.Building;

        await ProductChecks();
        await StaffChecks();
        await CustomerChecks();
        await EconomyChecks();
        await PolishChecks();
        await AdvancedChecks();

        // --- views ---
        await Frames(4);
        if (_screenshotDir is not null) await Screenshot("1_cutaway");
        _main.CycleWallMode();
        await Frames(3);
        if (_screenshotDir is not null) await Screenshot("2_walls_up");
        _main.CycleWallMode();
        _main.CycleWallMode();
        _main.CameraRig.RotateView(1);
        _main.CameraRig.Zoom(0.45f);
        await Frames(60);
        if (_screenshotDir is not null) await Screenshot("4_rotated_zoomed");
        _main.CameraRig.RotateView(1);
        _main.CameraRig.Zoom(0.5f);
        await Frames(60);
        if (_screenshotDir is not null) await Screenshot("5_close");

        // --- a few days pass: dated food is thrown away ---
        Simulation live = game.Sim;
        int shelfBefore = ShelfTotal(live);
        live.AdvanceMinutes(Core.Time.GameClock.MinutesPerDay * 3);
        Check(live.Clock.Day == 3 && live.Finance.History.Count == 4, "three days passed and each has its own ledger");
        Core.Economy.DayLedger firstDay = live.Finance.History[0];
        Check(firstDay.Expense[(int)Core.Economy.LedgerCategory.Rent] > 0 && firstDay.Expense[(int)Core.Economy.LedgerCategory.Utilities] > 0 &&
              firstDay.Expense[(int)Core.Economy.LedgerCategory.LoanInterest] > 0,
            $"midnight brought the bills: rent, rates, utilities, insurance and loan interest; the first day's profit was {Core.Economy.Finance.Format(firstDay.NetProfit)}");
        Check(ShelfTotal(live) < shelfBefore && live.Stock.WastedUnits > 0, $"{live.Stock.WastedUnits} units went out of date and were thrown away");

        // --- a bigger plot, then save and load round trip through the real slot files ---
        long beforeLand = game.Sim.Finance.Balance;
        Check(game.ExpandPlot(0, 8, 0, 0) is null, "expanded the plot by 8 m");
        Check(game.Sim.Finance.Balance == beforeLand - 8 * 32 * Core.Economy.BuildingValue.LandPencePerTile, "the extra land was paid for");
        b = game.Sim.Building;
        int plotWidth = b.WidthTiles;
        int floors = CountFloors(b), walls = b.Walls.Count, doors = b.Openings.Count, objects = b.Objects.Count;
        Check(ShelfTotal(game.Sim) > 0 && game.Sim.Finance.Balance < game.Sim.Settings.StartingMoneyPence, "stock and money survived the plot expansion");
        game.Sim.Stock.SetRetailPrice(0, game.Sim.Stock.RetailPrice(0) + 7);
        int shelfTotal = ShelfTotal(game.Sim), day = game.Sim.Clock.Day;
        int team = game.Sim.Staff.Employees.Count, loans = game.Sim.Finance.Loans.Count, deliveries = game.Sim.Market.Deliveries.Count;
        int supplier0 = game.Sim.Market.PreferredSupplier(0);
        long balance = game.Sim.Finance.Balance, price0 = game.Sim.Stock.RetailPrice(0);
        int offers = game.Sim.Stock.PromotionCount, members = game.Sim.Marketing.Members, researched = game.Sim.Research.Completed.Count;
        int campaigns = game.Sim.Marketing.Campaigns.Count, brokenNow = game.Sim.Maintenance.Broken.Count;
        game.Sim.Shoplifting = false;
        game.Sim.ApplyModifiers();
        string slotPath = Persistence.SaveSlotService.PathOf(Persistence.SaveSlotService.SlotCount);
        byte[]? previous = System.IO.File.Exists(slotPath) ? System.IO.File.ReadAllBytes(slotPath) : null;
        try
        {
            Check(game.SaveToSlot(Persistence.SaveSlotService.SlotCount, "Smoke test store") is null, "saved to a slot");
            game.NewGame(new GameSettings());
            await Frames(2);
            Check(game.Sim.Building.Objects.Count == 0 && game.Sim.Building.Walls.Count == 0, "new game is empty");
            (string? error, IReadOnlyList<string> warnings) = game.LoadFromSlot(Persistence.SaveSlotService.SlotCount);
            Check(error is null, $"load error: {error}");
            Check(warnings.Count == 0, $"load warnings: {string.Join("; ", warnings)}");
            BuildingModel loaded = game.Sim.Building;
            Check(CountFloors(loaded) == floors && loaded.Walls.Count == walls && loaded.Openings.Count == doors && loaded.Objects.Count == objects,
                "loaded store matches what was saved");
            Check(loaded.WidthTiles == plotWidth, $"the enlarged plot was restored ({loaded.WidthTiles} m wide)");
            Check(game.StoreName == "Smoke test store", "store name restored");
            Check(ShelfTotal(game.Sim) == shelfTotal && shelfTotal > 0, $"the stock on the shelves was restored ({ShelfTotal(game.Sim)} of {shelfTotal} units)");
            Check(game.Sim.Finance.Balance == balance && game.Sim.Clock.Day == day, "money and the date were restored");
            Check(game.Sim.Stock.RetailPrice(0) == price0, "a changed price was restored");
            Check(game.Sim.Staff.Employees.Count == team && team > 0, $"the team of {team} was restored");
            Check(game.Sim.Finance.Loans.Count == loans && loans > 0 && game.Sim.Market.Deliveries.Count == deliveries && deliveries > 0 &&
                  !game.Sim.Market.InstantDeliveries && game.Sim.Market.PreferredSupplier(0) == supplier0,
                $"the loan, {deliveries} deliveries and the chosen suppliers were restored");
            Check(game.Sim.Stock.PromotionCount == offers && offers > 0 && game.Sim.Marketing.LoyaltyScheme && game.Sim.Marketing.Members == members &&
                  game.Sim.Marketing.Campaigns.Count == campaigns && game.Sim.Research.Completed.Count == researched && game.Sim.Maintenance.Broken.Count == brokenNow &&
                  !game.Sim.Shoplifting && game.Sim.HomeDelivery.Enabled && game.Sim.HomeDelivery.DeliveredEver >= 1,
                $"{offers} offers, {members} card holders, {campaigns} campaigns, {researched} finished research projects and the sandbox rules were restored");
            await Frames(3);
            Check(DrawnTotal(game.Sim) > 0, "the loaded stock is drawn on the shelves");
            await Frames(4);
            if (_screenshotDir is not null) await Screenshot("6_reloaded");
        }
        finally
        {
            if (previous is not null) System.IO.File.WriteAllBytes(slotPath, previous);
            else Persistence.SaveSlotService.Delete(Persistence.SaveSlotService.SlotCount);
        }
    }

    private static int ShelfTotal(Simulation sim)
    {
        int n = 0;
        for (int i = 0; i < sim.Stock.Catalog.Count; i++) n += sim.Stock.ShelfUnits(i);
        return n;
    }

    private int DrawnTotal(Simulation sim)
    {
        int n = 0;
        foreach (int id in sim.Stock.Fixtures.Keys) n += _main.Products.DrawnBoxes(id);
        return n;
    }

    /// <summary>Milestone 4: customers arrive, shop from the real shelves, queue, pay and leave.</summary>
    private async Task CustomerChecks()
    {
        Simulation sim = GameRoot.Instance.Sim;
        var customers = sim.Customers;
        Check(customers.Lanes.Count == 4, $"the store has {customers.Lanes.Count} checkouts");
        Check(sim.Clock.Hour < 7 && customers.Customers.Count == 0, $"before 07:00 the store is empty (it is {sim.Clock.TimeText})");
        sim.AdvanceMinutes(30);
        Check(customers.Status == Core.Customers.TradingStatus.Closed, "and it is closed");

        int unitsBefore = ShelfTotal(sim);
        long balanceBefore = sim.Finance.Balance;
        sim.AdvanceMinutes(150);   // to about 09:05
        Check(customers.Status == Core.Customers.TradingStatus.Open, $"the store is trading (status {customers.Status})");
        Check(customers.Today.Entered > 20 && customers.Customers.Count > 5, $"{customers.Today.Entered} customers have come in and {customers.Customers.Count} are in the store");
        Check(ShelfTotal(sim) < unitsBefore, "customers have taken products off the shelves");

        // Watch them move with the clock running at 4x.
        Core.Customers.Customer watched = customers.Customers[customers.Customers.Count / 2];
        var start = new Vector2(watched.X, watched.Z);
        await ClickButton("4×");
        await Frames(40);
        await ClickButton("Pause");
        bool moved = !customers.Customers.Contains(watched) || start.DistanceTo(new Vector2(watched.X, watched.Z)) > 0.2f || watched.State != Core.Customers.CustomerState.Shopping;
        Check(moved, "customers move while the clock runs");
        Check(customers.Today.Served > 0 && sim.Finance.Balance > balanceBefore, $"{customers.Today.Served} customers have paid; takings {Core.Economy.Finance.Format(sim.Finance.Today.Income[(int)Core.Economy.LedgerCategory.Sales])}");

        // Every customer stands somewhere a person can stand.
        int misplaced = 0;
        foreach (Core.Customers.Customer c in customers.Customers)
            if (c.State is Core.Customers.CustomerState.Shopping or Core.Customers.CustomerState.Leaving && !sim.Nav.IsWalkable(Core.Navigation.NavCell.At(c.X, c.Z))) misplaced++;
        Check(misplaced == 0, $"{misplaced} customers are standing inside something");

        // Click one of them: the card opens.
        _main.Build.SetTool(new SelectTool());
        Core.Customers.Customer? target = null;
        foreach (Core.Customers.Customer c in customers.Customers)
        {
            Vector2 at = ScreenOf(Views.CustomerView.PositionOf(c) + new Vector3(0, 0.8f, 0));
            if (at.X < 260 || at.X > 1150 || at.Y < 110 || at.Y > 840) continue;
            if (_main.Objects.Pick(_main.CameraRig.Camera.ProjectRayOrigin(at), _main.CameraRig.Camera.ProjectRayNormal(at)) is not null) continue;
            target = c;
            break;
        }

        Check(target is not null, "found a customer in clear view to click on");
        if (target is not null)
        {
            Vector2 at = ScreenOf(Views.CustomerView.PositionOf(target) + new Vector3(0, 0.8f, 0));
            await MouseMove(at);
            await Mouse(at, MouseButton.Left, true);
            await Mouse(at, MouseButton.Left, false);
            await Frames(2);
            Check(_main.UI.CustomerCard.Customer is not null, "clicking a customer opens their card");
        }

        // "--keep-save" leaves this busy store in the last slot, for the gallery mode (Dev/Gallery.cs).
        if (Array.IndexOf(OS.GetCmdlineUserArgs(), "--keep-save") >= 0) GameRoot.Instance.SaveToSlot(Gallery.Slot, "Gallery");
        _main.CameraRig.Zoom(0.5f);
        await Frames(50);
        if (_screenshotDir is not null) await Screenshot("9_customers");
        _main.CameraRig.Zoom(2f);
        await Frames(50);

        await ClickButton("Customers");
        await Frames(30);
        Check(_main.UI.Customers.Visible, "the Customers button opens the customers screen");
        if (_screenshotDir is not null) await Screenshot("9_customers_screen");
        await ClickButton("Close");
        _main.UI.CustomerCard.Close();

        // Staff at work, seen on the shop floor and on the staff screen.
        int drawn = 0, cashiersAtTills = 0;
        foreach (Core.Staff.Employee e in sim.Staff.Employees)
        {
            if (Views.StaffView.IsOnPremises(e)) drawn++;
            if (e.Role == Core.Staff.StaffRole.Cashier && e.AtPost) cashiersAtTills++;
        }

        int staffedOpen = 0;
        foreach (Core.Customers.CheckoutLane lane in customers.Lanes.Values)
            if (lane.Def.Checkout != CheckoutKind.SelfService && lane.IsOpen) staffedOpen++;
        Check(drawn >= 4 && _main.Staff.DrawnCount == drawn, $"{drawn} staff are in the store and {_main.Staff.DrawnCount} are drawn");
        Check(cashiersAtTills >= 1 && staffedOpen == cashiersAtTills, $"{cashiersAtTills} cashiers are at their tills and {staffedOpen} staffed tills are open");
        Check(sim.Staff.StackedUnitsToday > 0, $"shelf stackers have put {sim.Staff.StackedUnitsToday} units on the shelves this morning");
        long wages = sim.Finance.Today.Expense[(int)Core.Economy.LedgerCategory.Wages];
        Check(wages > 0, $"wages paid so far today: {Core.Economy.Finance.Format(wages)}");
        if (_screenshotDir is not null) await Screenshot("10_staff");
        await ClickButton("Staff");
        await Frames(30);
        if (_screenshotDir is not null) await Screenshot("10_staff_screen");
        await ClickButton("Close");

        // The rest of the morning, then the books must balance.
        sim.AdvanceMinutes(180);
        var ledger = sim.Finance.Today;
        Check(ledger.Transactions == customers.Today.Served && ledger.Transactions > 30, $"{ledger.Transactions} transactions by midday");
        Check(customers.Today.Entered == customers.Today.Departed + customers.Customers.Count, "everyone who came in has left or is still inside");
        Check(customers.Thoughts.Count > 0, "customers have had something to say");
        await Frames(3);
    }

    /// <summary>Milestone 6: suppliers, a real delivery by lorry, the market and finance screens, a loan.</summary>
    private async Task EconomyChecks()
    {
        GameRoot game = GameRoot.Instance;
        Simulation sim = game.Sim;
        var market = sim.Market;
        var catalog = sim.Registry.Products;

        // A goods-in point outside, and somebody to meet the lorry.
        int before = sim.Building.Objects.Count;
        long balance = sim.Finance.Balance;
        Place(game.Assets.Core.Equipment.IndexOf("goods_in_point_500"), new CellPos(172, 60), Rotation.R0);
        Check(sim.Building.Objects.Count == before + 1 && sim.Finance.Balance == balance - 250_00, "the goods-in point was placed and paid for");
        Check(sim.Staff.DeliveryPoint is not null && sim.Staff.DeliveryCell is not null, "deliveries will be left beside it");
        int hand = _main.UI.Staff.HireFirst(Core.Staff.StaffRole.WarehouseAssistant, "open");
        Check(hand != 0, "hired a warehouse assistant");

        // Real deliveries from here on. The same-day cash and carry supplies tins and packets.
        market.InstantDeliveries = false;
        bool foundTinned = catalog.TryGetDepartment("tinned_food", out int tinned), foundGrocery = catalog.TryGetDepartment("ambient_grocery", out int grocery);
        Check(foundTinned && foundGrocery, "found the departments");
        long costBefore = 0, costAfter = 0;
        int sample = -1;
        for (int i = 0; i < catalog.Count && sample < 0; i++)
            if (catalog[i].Department == tinned && sim.Stock.IsRanged(i)) sample = i;
        costBefore = sim.Stock.CostPrice(sample);
        Check(market.SetPreferredSupplier(tinned, 1) && market.SetPreferredSupplier(grocery, 1), "tinned food and groceries now come from the cash and carry");
        costAfter = sim.Stock.CostPrice(sample);
        Check(costAfter > costBefore, $"which is dearer ({Core.Economy.Finance.FormatPrice(costBefore)} to {Core.Economy.Finance.FormatPrice(costAfter)} a unit)");

        int warehouseBefore = 0;
        for (int i = 0; i < catalog.Count; i++) warehouseBefore += sim.Stock.WarehouseUnits(i);
        long charges = sim.Finance.Today.Expense[(int)Core.Economy.LedgerCategory.DeliveryCharges];
        (int cases, long cost, Core.Stock.StockError _) = sim.Stock.OrderToFill();
        Check(cases > 0 && market.Deliveries.Count >= 2 && sim.Stock.TotalOnOrderUnits > 0,
            $"ordered {cases} cases for {Core.Economy.Finance.Format(cost)} on {market.Deliveries.Count} deliveries");
        Check(sim.Finance.Today.Expense[(int)Core.Economy.LedgerCategory.DeliveryCharges] > charges, "delivery charges were paid");
        int nowInWarehouse = 0;
        for (int i = 0; i < catalog.Count; i++) nowInWarehouse += sim.Stock.WarehouseUnits(i);
        Check(nowInWarehouse <= warehouseBefore, "nothing has arrived yet");

        await ClickButton("Market");
        await Frames(4);
        Check(_main.UI.Market.Visible, "the Market button opens the market screen");
        if (_screenshotDir is not null) await Screenshot("11_market");
        await ClickButton("Close");

        // Three hours later the cash and carry's lorry is outside.
        sim.AdvanceMinutes(Core.Economy.SupplierDef.SameDayMinutes + 2);
        await Frames(4);
        Core.Economy.Delivery? arrived = null;
        foreach (Core.Economy.Delivery d in market.Deliveries)
            if (d.Supplier == 1) arrived = d;
        Check(arrived is not null && (arrived.Status == Core.Economy.DeliveryStatus.Arrived || arrived.Late), "the same-day delivery came (or was reported late)");
        if (arrived is { Status: Core.Economy.DeliveryStatus.Arrived })
        {
            Check(_main.Deliveries.LorryShown && market.LorryPresent, "the lorry is drawn beside the plot");
            Check(sim.Stock.TotalGoodsInUnits + sim.Staff.CarriedUnits > 0 && _main.UI.ToastText.Contains("delivery"), "its cases are at the delivery point and the news line says so");
            if (_screenshotDir is not null) await Screenshot("11_delivery");
            sim.AdvanceMinutes(120);
            await Frames(3);
            Check(sim.Staff.PutAwayUnitsToday > 0, $"{sim.Staff.PutAwayUnitsToday} units have been put away in the warehouse; {sim.Stock.TotalGoodsInUnits} still wait");
        }

        // The bank, and the finance screen.
        await ClickButton("Finance");
        await Frames(3);
        Check(_main.UI.Finance.Visible, "the Finance button opens the finance screen");
        balance = sim.Finance.Balance;
        Core.Economy.LoanOffer offer = Core.Economy.LoanOffer.All[1];
        Check(sim.Finance.TakeLoan(offer, sim.Clock.Day) is not null && sim.Finance.Balance == balance + offer.AmountPence, $"borrowed {Core.Economy.Finance.Format(offer.AmountPence)}");
        await Frames(40);
        if (_screenshotDir is not null) await Screenshot("11_finance");
        await ClickButton("Close");
        Check(market.Competitors.Count == 5 && market.MarketShare > 0.02 && market.MarketShare < 0.8, $"five competitors; the store has {market.MarketShare * 100:0}% of local shoppers");
        Check(market.StartEvent("dairy_shortage", sim.Clock.Day) && _main.UI.ToastText.Contains("Dairy"), "a dairy shortage is announced");
        await Frames(3);
    }

    /// <summary>Milestone 8: the new store settings, sound, staff-only zones and a home delivery from order to doorstep.</summary>
    private async Task PolishChecks()
    {
        GameRoot game = GameRoot.Instance;
        Simulation sim = game.Sim;

        Check(_main.Sound.Played > 0, $"{_main.Sound.Played} sounds have played so far");

        // The new store window, looked at and then closed without starting again.
        _main.UI.NewGame.Open();
        await Frames(3);
        Check(_main.UI.NewGame.Visible && !_main.Build.InputEnabled, "the new store window opens and blocks the tools");
        _main.UI.NewGame.Choose(money: 4, plot: 3, unlimited: false, freeBuild: true, instant: true);
        GameSettings chosen = _main.UI.NewGame.Chosen;
        Check(chosen is { StartingMoneyPence: 1_000_000_00, PlotWidthTiles: 104, PlotDepthTiles: 72, FreeConstruction: true, InstantDeliveries: true, UnlimitedMoney: false, Shoplifting: true },
            "its choices become the settings of the new game");
        await Frames(3);
        if (_screenshotDir is not null) await Screenshot("13_new_store");
        await ClickButton("Back to my store");
        Check(!_main.UI.NewGame.Visible && _main.Build.InputEnabled && game.Sim == sim, "and it can be closed without losing the store");

        // Nobody shops in the stock room.
        int trespassers = 0;
        foreach (Core.Customers.Customer c in sim.Customers.Customers)
        {
            ZoneType zone = sim.Building.GetZone(new TilePos((int)MathF.Floor(c.X), (int)MathF.Floor(c.Z)));
            if (zone is ZoneType.Warehouse or ZoneType.StaffOnly or ZoneType.Office) trespassers++;
        }

        Check(trespassers == 0, $"{trespassers} of {sim.Customers.Customers.Count} customers are in staff areas");

        // Home delivery: an order comes in, the driver picks it, takes it out and the money arrives.
        sim.HomeDelivery.Enabled = true;
        int driverId = _main.UI.Staff.HireFirst(Core.Staff.StaffRole.Driver, "open");
        Check(driverId != 0, "hired a delivery driver");
        sim.Staff.SetDaysOff(driverId, DayOfWeek.Saturday, DayOfWeek.Sunday);
        Core.Operations.OnlineOrder? order = sim.HomeDelivery.PlaceOrder();
        Check(order is not null, "an online order came in");
        if (order is null) return;
        await Frames(2);
        Check(_main.UI.ToastText.Contains("Online order"), "the news line announces it");
        long other = sim.Finance.Today.Income[(int)Core.Economy.LedgerCategory.Other];
        for (int i = 0; i < 150 && order.Status is Core.Operations.OnlineOrderStatus.Waiting or Core.Operations.OnlineOrderStatus.Picking; i++)
        {
            sim.AdvanceMinutes(1);
            if (i == 12 && order.Status == Core.Operations.OnlineOrderStatus.Picking && _screenshotDir is not null)
            {
                await Frames(2);
                await Screenshot("13_picking");
            }
        }

        Core.Staff.Employee? driver = sim.Staff.Find(driverId);
        Check(order.Status == Core.Operations.OnlineOrderStatus.OutForDelivery && order.UnitsPicked > 0 && driver is { Away: true },
            $"the driver picked {order.UnitsPicked} of {order.UnitsWanted} items and left on the round ({order.Status}, {driver?.Activity})");
        await Frames(3);
        int onPremises = 0;
        foreach (Core.Staff.Employee e in sim.Staff.Employees)
            if (Views.StaffView.IsOnPremises(e)) onPremises++;
        Check(_main.Staff.DrawnCount == onPremises, "the driver is not drawn in the store while away");
        await ClickButton("Manage");
        _main.UI.Manage.Open(5);
        await Frames(6);
        if (_screenshotDir is not null) await Screenshot("13_home_delivery");
        await ClickButton("Close");
        sim.AdvanceMinutes(Core.Operations.HomeDeliverySystem.RoundMinutes + 1);
        Check(order.Status == Core.Operations.OnlineOrderStatus.Delivered && sim.HomeDelivery.DeliveredToday == 1 &&
              sim.Finance.Today.Income[(int)Core.Economy.LedgerCategory.Other] == other + Core.Operations.HomeDeliverySystem.DeliveryFeePence,
            $"the order was delivered for {Core.Economy.Finance.Format(order.ValuePence)} plus the delivery charge");
    }

    /// <summary>Milestone 7: a staffed counter, baking, offers, marketing, research, a breakdown and the Manage screen.</summary>
    private async Task AdvancedChecks()
    {
        GameRoot game = GameRoot.Instance;
        Simulation sim = game.Sim;
        var catalog = sim.Registry.Products;
        var reg = game.Assets.Core;
        BuildingModel b = sim.Building;

        // A meat counter with room behind it for the butcher, an oven and a bakery display.
        int before = b.Objects.Count;
        // Each goes in the first open spot on the sales floor that leaves every other fixture reachable.
        foreach (string id in new[] { "counter_meat_2000", "bakery_oven_1000", "bakery_display_1000" })
        {
            bool done = false;
            for (int z = 28; z <= 60 && !done; z += 2)
                for (int x = 72; x <= 100 && !done; x += 2)
                    done = sim.Construction.Execute(new PlaceObjectCommand(reg.Equipment.IndexOf(id), new CellPos(x, z), Rotation.R0)).Ok;
        }

        Check(b.Objects.Count == before + 3, $"placed {b.Objects.Count - before} of 3 department fixtures");
        int counter = 0, display = 0, chiller = 0;
        foreach (PlacedObject o in b.Objects.Values)
        {
            string id = b.DefOf(o).Id;
            if (id == "counter_meat_2000") counter = o.Id;
            if (id == "bakery_display_1000") display = o.Id;
            if (id == "chiller_multideck_1000" && chiller == 0) chiller = o.Id;
        }

        bool meatFound = catalog.TryGetDepartment("fresh_meat", out int meat), bakeryFound = catalog.TryGetDepartment("biscuits_bakery", out int bakery);
        Check(meatFound && bakeryFound && counter != 0 && display != 0, "found the counter, the display and their departments");
        Check(sim.Stock.AutoFill(counter, meat) > 0, "the meat counter takes fresh meat");
        Check(sim.Stock.AutoFill(display, bakery) > 0, "the bakery display takes bakery goods");
        int counterProduct = -1, baked = 0;
        foreach (var shelf in sim.Stock.FixtureOf(counter)!.Shelves)
            foreach (var slot in shelf)
                if (counterProduct < 0) counterProduct = slot.Product;
        for (int i = 0; i < catalog.Count; i++)
            if (sim.Stock.IsRanged(i) && Core.Staff.StaffSystem.IsBakedInStore(catalog, catalog[i])) baked++;
        Check(baked > 0, $"{baked} of the bakery products on the shelves can be baked in the store");

        sim.AdvanceMinutes(1);
        Check(sim.Customers.UnstaffedCounters.Contains(counter), "with no butcher the counter is closed to customers");
        int butcher = _main.UI.Staff.HireFirst(Core.Staff.StaffRole.Butcher, "open");
        int baker = _main.UI.Staff.HireFirst(Core.Staff.StaffRole.Baker, "open");
        int guard = _main.UI.Staff.HireFirst(Core.Staff.StaffRole.Security, "open");
        int technician = _main.UI.Staff.HireFirst(Core.Staff.StaffRole.Maintenance, "open");
        Check(butcher != 0 && baker != 0 && guard != 0 && technician != 0, "hired a butcher, a baker, a security guard and a maintenance technician");
        foreach (int id in new[] { butcher, baker, guard, technician })
            sim.Staff.SetDaysOff(id, DayOfWeek.Saturday, DayOfWeek.Sunday);

        // The counter is stocked at once so the test does not wait a day for the meat lorry.
        sim.AdvanceMinutes(1);
        sim.Market.InstantDeliveries = true;
        sim.Stock.OrderToFill();
        sim.Stock.RestockAll();
        sim.Market.InstantDeliveries = false;

        // Offers.
        int offerProduct = -1;
        for (int i = 0; i < catalog.Count && offerProduct < 0; i++)
            if (sim.Stock.IsRanged(i) && sim.Stock.SoldToday(i) > 0) offerProduct = i;
        Check(offerProduct >= 0, "today's sales are recorded product by product");
        if (offerProduct >= 0)
        {
            long usual = sim.Stock.SellingPrice(offerProduct, false);
            sim.Stock.SetPromotion(offerProduct, Core.Stock.Promotion.QuarterOff);
            Check(sim.Stock.SellingPrice(offerProduct, false) < usual, $"{catalog[offerProduct].DisplayName} is 25% off");
            if (counterProduct >= 0) sim.Stock.SetPromotion(counterProduct, Core.Stock.Promotion.BuyOneGetOneFree);
        }

        // Advertising, the loyalty card and research.
        long marketing = sim.Finance.Today.Expense[(int)Core.Economy.LedgerCategory.Marketing];
        double footfall = sim.Customers.DemandFactor;
        Check(sim.Marketing.Start(Core.Economy.CampaignDef.All[1]) && sim.Finance.Today.Expense[(int)Core.Economy.LedgerCategory.Marketing] > marketing,
            $"paid for {Core.Economy.CampaignDef.All[1].Name.ToLowerInvariant()}");
        Check(sim.Customers.DemandFactor > footfall, $"footfall went from {footfall * 100:0}% to {sim.Customers.DemandFactor * 100:0}%");
        sim.Marketing.SetLoyaltyScheme(true);
        Check(sim.Research.Start(Core.Economy.ResearchDef.Find("fast_checkouts")!) && sim.Research.Current is not null, "research into faster checkouts has started");
        Check(sim.Customers.IsLargeStore, "this is a large store under the Sunday trading rules");
        Check(sim.Customers.SundayClosesAt - sim.Customers.SundayOpensAt <= 6 * 60, "so it opens for no more than six hours on Sunday");

        // An hour and a half on: the butcher serves, the baker bakes, the guard stands by.
        sim.AdvanceMinutes(90);
        await Frames(4);
        Core.Staff.Employee? atCounter = sim.Staff.Find(butcher);
        Check(atCounter is { AtPost: true } && !sim.Customers.UnstaffedCounters.Contains(counter), $"the butcher is behind the counter ({atCounter?.Activity})");
        Check(sim.Staff.BakedUnitsToday > 0, $"the baker has baked {sim.Staff.BakedUnitsToday} units ({sim.Staff.Find(baker)?.Activity})");
        Check(sim.Customers.GuardOnDuty, "a security guard is on duty");
        Check(sim.Marketing.Members >= 0 && sim.Marketing.LoyaltyScheme, $"the loyalty card has {sim.Marketing.Members} members");
        if (_screenshotDir is not null) await Screenshot("12_departments");

        // A chiller fails: marker, news line, alert. The technician mends it.
        sim.Staff.Dismiss(technician);
        Check(chiller != 0 && sim.Maintenance.Break(chiller), "a chiller breaks down");
        await Frames(40);
        Check(_main.Breakdowns.Shown == sim.Maintenance.Broken.Count && _main.Breakdowns.Shown >= 1, "it is marked out of order in the store");
        Check(_main.UI.ToastText.Contains("broken down"), "the news line reports it");
        Check(_main.UI.AlertsText != "No alerts", $"the alerts button shows \"{_main.UI.AlertsText}\"");
        if (_screenshotDir is not null) await Screenshot("12_breakdown");
        await ClickButton("Manage");
        await Frames(6);
        Check(_main.UI.Manage.Visible, "the Manage button opens the management screen");
        if (_screenshotDir is not null) await Screenshot("12_manage_attention");
        long fee = sim.Finance.Today.Expense[(int)Core.Economy.LedgerCategory.Maintenance];
        Check(sim.Maintenance.CallEngineer(chiller) && sim.Finance.Today.Expense[(int)Core.Economy.LedgerCategory.Maintenance] == fee + Core.Operations.MaintenanceSystem.EngineerFeePence,
            "an engineer was called and paid for");
        for (int tab = 1; tab <= 4; tab++)
        {
            _main.UI.Manage.Open(tab);
            await Frames(6);
            if (_screenshotDir is not null) await Screenshot($"12_manage_{new[] { "", "hours", "offers", "marketing", "research" }[tab]}");
        }

        await ClickButton("Close");
        Check(!_main.UI.Manage.Visible, "the management screen closes");
        sim.AdvanceMinutes(Core.Operations.MaintenanceSystem.EngineerMinutes + 5);
        await Frames(4);
        Check(!sim.Maintenance.IsBroken(chiller) && _main.Breakdowns.Shown == sim.Maintenance.Broken.Count, "two hours later the chiller is working again");
    }

    /// <summary>Milestone 5: hire a team; without cashiers the staffed tills stay shut.</summary>
    private async Task StaffChecks()
    {
        Simulation sim = GameRoot.Instance.Sim;
        var staff = sim.Staff;
        Check(staff.Employees.Count == 0 && staff.Applicants.Count >= 8, $"nobody works here yet and {staff.Applicants.Count} people have applied");
        foreach (Core.Customers.CheckoutLane lane in sim.Customers.Lanes.Values)
            if (lane.Def.Checkout != CheckoutKind.SelfService) Check(!lane.IsOpen, "a staffed till is shut with no cashier");

        await ClickButton("Staff");
        await Frames(3);
        Check(_main.UI.Staff.Visible, "the Staff button opens the staff screen");
        Core.Staff.Applicant? first = null;
        foreach (Core.Staff.Applicant a in staff.Applicants)
            if (a.Role == Core.Staff.StaffRole.Cashier) { first = a; break; }
        Check(first is not null, "a cashier has applied");
        if (first is not null)
        {
            _main.UI.Staff.SelectApplicant(first.Id);
            await Frames(2);
            await ClickButton("Hire");
            await Frames(2);
            Check(staff.Find(first.Id) is { Role: Core.Staff.StaffRole.Cashier }, "the Hire button took the cashier on");
            staff.SetShift(first.Id, "open");
        }

        Check(_main.UI.Staff.HireFirst(Core.Staff.StaffRole.Cashier, "open") != 0, "hired a second cashier");
        Check(_main.UI.Staff.HireFirst(Core.Staff.StaffRole.ShelfStacker, "open") != 0, "hired a shelf stacker");
        Check(_main.UI.Staff.HireFirst(Core.Staff.StaffRole.ShelfStacker, "early") != 0, "hired a second shelf stacker");
        Check(_main.UI.Staff.HireFirst(Core.Staff.StaffRole.Cleaner, "long") != 0, "hired a cleaner");
        Check(_main.UI.Staff.HireFirst(Core.Staff.StaffRole.Manager, "long") != 0, "hired a manager");
        Check(staff.Employees.Count == 6 && staff.DailyWageBill > 0, $"six people on the team; a day of wages is about {Core.Economy.Finance.Format(staff.DailyWageBill)}");
        await Frames(3);
        await ClickButton("Close");
        Check(!_main.UI.Staff.Visible, "the staff screen closes");
    }

    /// <summary>Milestone 3: the catalogue, planning shelves, ordering, restocking, prices and the clock.</summary>
    private async Task ProductChecks()
    {
        GameRoot game = GameRoot.Instance;
        Simulation sim = game.Sim;
        BuildingModel b = sim.Building;
        var reg = game.Assets.Core;
        var catalog = reg.Products;
        Check(catalog.Departments.Count == 20 && catalog.Count >= 700, $"the catalogue has {catalog.Count} products in {catalog.Departments.Count} departments");
        long built = sim.Finance.Today.Expense[(int)Core.Economy.LedgerCategory.Construction];
        Check(built > 0 && built == Core.Economy.BuildingValue.Of(b) && sim.Finance.Balance == sim.Settings.StartingMoneyPence - built,
            $"the store cost {Core.Economy.Finance.Format(built)} to build, which is its value and what has left the bank");
        // Stock arrives at once while the shelves are planned; real deliveries are tested afterwards.
        sim.Market.InstantDeliveries = true;

        Place(reg.Equipment.IndexOf("cold_store_2000"), new CellPos(116, 40), Rotation.R0);
        Place(reg.Equipment.IndexOf("freezer_store_2000"), new CellPos(128, 40), Rotation.R0);
        Place(reg.Equipment.IndexOf("produce_display_2000"), new CellPos(72, 24), Rotation.R0);
        Place(reg.Equipment.IndexOf("bakery_display_1000"), new CellPos(84, 24), Rotation.R0);
        Check(sim.Stock.StorageCapacityCases(TemperatureClass.Chilled) == 90 && sim.Stock.StorageCapacityCases(TemperatureClass.Frozen) == 90, "the stock room chiller and freezer add cold storage");

        // --- plan one gondola through the real interface ---
        PlacedObject gondola = FindObject(b, "gondola_single_1000");
        Vector2 at = ScreenOf(ObjectCentre(b, gondola.Id) + new Vector3(0, 0.9f, 0));
        _main.Build.SetTool(new SelectTool());
        await MouseMove(at);
        await Mouse(at, MouseButton.Left, true);
        await Mouse(at, MouseButton.Left, false);
        await Frames(2);
        int planned = _main.UI.Fixture.ObjectId;
        Check(planned != 0 && b.DefOf(b.Objects[planned]).IsStockable, "selecting a shelf unit opens the shelf planner");
        if (planned != 0)
        {
            Check(catalog.TryGetDepartment("tinned_food", out int tinned) && _main.UI.Fixture.ChooseFill(tinned), "the planner offers tinned food for a gondola");
            await ClickButton("Fill empty shelves");
            Check(sim.Stock.FixtureOf(planned) is { IsEmptyPlan: false }, "Fill empty shelves planned the gondola");
            long before = sim.Finance.Balance;
            await ClickButton("Order stock");
            Check(sim.Finance.Balance < before, "Order stock bought cases and took the money");
            sim.Stock.RestockAll();
            await Frames(2);
            int onShelf = 0;
            foreach (int p in sim.Stock.ProductsOn(planned)) onShelf += sim.Stock.ShelfUnits(p);
            Check(onShelf > 0 && _main.Products.DrawnBoxes(planned) > 0, $"{onShelf} units went on the gondola and they are drawn");
            if (_screenshotDir is not null) await Screenshot("8_shelf_planner");

            int productsBefore = 0, productsAfter = 0;
            foreach (int _ in sim.Stock.ProductsOn(planned)) productsBefore++;
            await ClickButton("×");
            await Frames(2);
            foreach (int _ in sim.Stock.ProductsOn(planned)) productsAfter++;
            Check(productsAfter == productsBefore - 1, "the remove button took a product off a shelf");
            await ClickButton("Fill empty shelves");
        }

        // --- a chiller refuses ambient-only rules correctly, a freezer refuses chilled food ---
        PlacedObject upright = FindObject(b, "freezer_upright_glassdoor_1000");
        int milk = -1, frozenPeas = -1;
        foreach (var p in catalog.Products)
        {
            if (milk < 0 && p.Storage == TemperatureClass.Chilled) milk = p.Index;
            if (frozenPeas < 0 && p.Storage == TemperatureClass.Frozen) frozenPeas = p.Index;
        }

        Check(sim.Stock.CanAllocate(upright.Id, 0, milk, 1).Error == Core.Stock.StockError.WrongTemperature, "a freezer refuses chilled food");
        Check(sim.Stock.CanAllocate(gondola.Id, 0, frozenPeas, 1).Error == Core.Stock.StockError.WrongTemperature, "an ordinary shelf refuses frozen food");

        // --- plan the rest of the store by department ---
        var plan = new Dictionary<string, string[]>
        {
            ["gondola_single_1000"] = new[] { "tinned_food", "ambient_grocery" },
            ["gondola_double_1000"] = new[] { "crisps_snacks", "confectionery", "household", "biscuits_bakery", "personal_care", "pet" },
            ["gondola_end_1000"] = new[] { "soft_drinks", "alcohol", "confectionery" },
            ["chiller_multideck_1000"] = new[] { "dairy_eggs", "chilled_meals", "fresh_meat", "food_to_go", "fresh_fish" },
            ["chiller_drinks_glassdoor_1000"] = new[] { "soft_drinks" },
            ["freezer_upright_glassdoor_1000"] = new[] { "frozen" },
            ["freezer_chest_island_2000"] = new[] { "frozen" },
            ["promo_stand_1000"] = new[] { "crisps_snacks" },
            ["produce_display_2000"] = new[] { "fruit_veg" },
            ["bakery_display_1000"] = new[] { "biscuits_bakery" },
        };
        var used = new Dictionary<string, int>();
        int fixtures = 0, filled = 0;
        var ids = new List<int>(b.Objects.Keys);
        ids.Sort();
        foreach (int id in ids)
        {
            EquipmentDef def = b.DefOf(b.Objects[id]);
            if (!def.IsStockable || !plan.TryGetValue(def.Id, out string[]? departments)) continue;
            fixtures++;
            used.TryGetValue(def.Id, out int n);
            used[def.Id] = n + 1;
            if (!catalog.TryGetDepartment(departments[n % departments.Length], out int department)) continue;
            if (sim.Stock.FixtureOf(id) is { IsEmptyPlan: false } || sim.Stock.AutoFill(id, department) > 0) filled++;
        }

        Check(fixtures > 30 && filled == fixtures, $"planned {filled} of {fixtures} shelf units, chillers and freezers");

        // --- stock them: order, restock, and again while the small warehouse limits each delivery ---
        for (int round = 0; round < 40; round++)
        {
            (int cases, long _, Core.Stock.StockError _) = sim.Stock.OrderToFill();
            int moved = sim.Stock.RestockAll();
            if (cases == 0 && moved == 0) break;
        }

        int ranged = 0, full = 0;
        for (int i = 0; i < catalog.Count; i++)
        {
            if (!sim.Stock.IsRanged(i)) continue;
            ranged++;
            if (sim.Stock.ShelfUnits(i) == sim.Stock.ShelfCapacity(i)) full++;
        }

        Check(ranged > 150 && full == ranged, $"{full} of {ranged} ranged products are fully stocked");
        long spent = sim.Finance.Today.Expense[(int)Core.Economy.LedgerCategory.StockPurchases];
        Check(spent > 0 && sim.Finance.Balance == sim.Settings.StartingMoneyPence - sim.Finance.Today.TotalExpense,
            $"the stock cost {Core.Economy.Finance.Format(spent)} and the bank balance agrees with the ledger");
        await Frames(3);
        Check(DrawnTotal(sim) > 2000, $"{DrawnTotal(sim)} packs are drawn on the shelves");

        // --- the products screen, with real clicks ---
        await ClickButton("Products");
        await Frames(2);
        Check(_main.UI.Products.Visible, "the Products button opens the products screen");
        int some = -1;
        for (int i = 0; i < catalog.Count && some < 0; i++)
            if (sim.Stock.IsRanged(i) && catalog[i].Storage == TemperatureClass.Ambient) some = i;
        _main.UI.Products.Show(some);
        await Frames(2);
        int warehouseBefore = sim.Stock.WarehouseUnits(some);
        await ClickButton("1 case");
        Check(sim.Stock.WarehouseUnits(some) == warehouseBefore + catalog[some].CaseSize, "ordering one case from the products screen added it to the warehouse");
        await Frames(2);
        if (_screenshotDir is not null) await Screenshot("8_products_screen");
        await ClickButton("Close");
        Check(!_main.UI.Products.Visible, "the products screen closes");

        // --- the clock ---
        Check(sim.Clock.Speed == 0, "a new game starts paused");
        double minutes = sim.Clock.TotalMinutes;
        await ClickButton("8×");
        await Frames(30);
        Check(sim.Clock.Speed == 8 && sim.Clock.TotalMinutes > minutes, "the 8× button runs the clock");
        await ClickButton("Pause");
        minutes = sim.Clock.TotalMinutes;
        await Frames(5);
        Check(sim.Clock.TotalMinutes == minutes, "Pause stops the clock");

        _main.Build.SetTool(new SelectTool());
        await Frames(3);
    }

    /// <summary>
    /// Drives the game with genuine mouse and keyboard events, so the whole chain is covered:
    /// interface buttons, unhandled input reaching the tools, and dialogs blocking the world.
    /// </summary>
    private async Task RealInputChecks()
    {
        GameRoot game = GameRoot.Instance;
        BuildingModel b = game.Sim.Building;

        await ClickButton("Floors");
        await ClickButton("Grey vinyl");
        Check(_main.Build.Tool is FloorTool, "build menu selected the floor tool");

        Vector2 from = ScreenOf(new Vector3(2.5f, 0, 2.5f)), to = ScreenOf(new Vector3(9.5f, 0, 7.5f));
        await Mouse(from, MouseButton.Left, true);
        await MouseMove(to);
        await Mouse(to, MouseButton.Left, false);
        Check(b.HasFloor(new TilePos(2, 2)) && b.HasFloor(new TilePos(9, 7)) && !b.HasFloor(new TilePos(10, 7)), "dragging with the mouse laid an 8 x 6 m floor");

        await ClickButton("Shelving");
        if (_screenshotDir is not null) await Screenshot("0_build_menu");
        await ClickButton("Single-sided gondola 1 m");
        Vector2 spot = ScreenOf(new Vector3(4f, 0, 3f));
        await MouseMove(spot);
        await Key(Godot.Key.R);
        await Mouse(spot, MouseButton.Left, true);
        await Mouse(spot, MouseButton.Left, false);
        Check(b.Objects.Count == 1, "clicking with the mouse placed a shelf");
        foreach (PlacedObject o in b.Objects.Values)
        {
            Check(o.Rotation == Rotation.R90, "the R key rotated the shelf before placing");
            Check(o.Position.X % GridConstants.PlacementSnapCells == 0 && o.Position.Z % GridConstants.PlacementSnapCells == 0, "the shelf snapped to the half-metre grid");
        }

        await Mouse(spot, MouseButton.Right, true);
        Check(_main.Build.Tool is SelectTool, "right-click returned to the select tool");

        await Key(Godot.Key.Z, ctrl: true);
        Check(b.Objects.Count == 0, "Ctrl+Z removed the shelf");
        await Key(Godot.Key.Y, ctrl: true);
        Check(b.Objects.Count == 1, "Ctrl+Y put it back");

        // While the save window is open, clicks and keys must not reach the world.
        await ClickButton("Save");
        if (_screenshotDir is not null) await Screenshot("0_save_dialog");
        Check(!_main.Build.InputEnabled, "tools are disabled while the save window is open");
        await Mouse(spot, MouseButton.Left, true);
        await Mouse(spot, MouseButton.Left, false);
        await Key(Godot.Key.Z, ctrl: true);
        Check(b.Objects.Count == 1, "input did not leak through the save window");
        await Key(Godot.Key.Escape);
        Check(_main.Build.InputEnabled, "Esc closed the save window");

        await GroupChecks();
        await ExpandChecks();

        // Start the scripted build from a clean plot.
        game.NewGame(new GameSettings());
        await Frames(2);
    }

    /// <summary>Zones and rooms, painting one side of a wall, and saving and placing a blueprint.</summary>
    private async Task ZoneAndBlueprintChecks()
    {
        GameRoot game = GameRoot.Instance;
        BuildingModel b = game.Sim.Building;
        var reg = game.Assets.Core;

        Drag(new ZoneTool(ZoneType.SalesFloor), new Vector3(8.5f, 0, 6.5f), new Vector3(27.5f, 0, 19.5f));
        Drag(new ZoneTool(ZoneType.Warehouse), new Vector3(28.5f, 0, 6.5f), new Vector3(35.5f, 0, 19.5f));
        Drag(new ZoneTool(ZoneType.CarPark), new Vector3(8.5f, 0, 20.5f), new Vector3(35.5f, 0, 23.5f));
        Check(b.GetZone(new TilePos(10, 10)) == ZoneType.SalesFloor && b.GetZone(new TilePos(30, 10)) == ZoneType.Warehouse, "zones were painted");
        _main.Build.SetTool(new SelectTool());
        await Frames(3);
        var rooms = _main.Zones.Rooms;
        bool sales = false, warehouse = false;
        foreach (Room room in rooms)
        {
            sales |= room.Name == "Sales floor" && room.AreaM2 == 20 * 14;
            warehouse |= room.Name == "Warehouse" && room.AreaM2 == 8 * 14;
        }

        Check(rooms.Count == 2 && sales && warehouse, $"two rooms were found and named ({rooms.Count})");

        // Paint the inside of the back wall of the shop white; the outside stays brick.
        int brick = reg.WallMaterials.IndexOf("brick_red"), white = reg.WallMaterials.IndexOf("plaster_white");
        Drag(new WallPaintTool(white), new Vector3(8f, 0, 6f), new Vector3(28f, 0, 6f));
        Drag(new WallPaintTool(white), new Vector3(8f, 0, 6f), new Vector3(8f, 0, 20f));
        Check(b.TryGetWall(new EdgePos(12, 6, EdgeAxis.X), out WallSegment back) && back.PositiveFace == white && back.NegativeFace == brick,
            "the wall paint tool refinished only the inside face");

        // Save the stock room as a blueprint through the menu and the name prompt, then build a copy.
        const string name = "Smoke test stock room";
        Persistence.BlueprintService.Delete(name);
        try
        {
            await ClickButton("Blueprints");
            await ClickButton("Save an area as a blueprint");
            Check(_main.Build.Tool is BlueprintCaptureTool, "the blueprint capture tool was selected");
            BuildTool capture = _main.Build.Tool;
            capture.PointerMoved(new Vector3(28.5f, 0, 5.5f), Vector2.Zero);
            capture.PrimaryPressed(new Vector3(28.5f, 0, 5.5f), Vector2.Zero);
            capture.PointerMoved(new Vector3(36.5f, 0, 20.5f), Vector2.Zero);
            capture.PrimaryReleased(new Vector3(36.5f, 0, 20.5f), Vector2.Zero);
            await Frames(3);
            (ConfirmationDialog dialog, LineEdit edit) = _main.UI.Prompt;
            Check(dialog.Visible && !_main.Build.InputEnabled, "the name prompt opened and blocked the tools");
            edit.Text = name;
            dialog.GetOkButton().EmitSignal(BaseButton.SignalName.Pressed);
            await Frames(3);
            Check(Persistence.BlueprintService.Exists(name), "the blueprint file was written");

            int walls = b.Walls.Count, objects = b.Objects.Count, openings = b.Openings.Count;
            await ClickButton(name);
            Check(_main.Build.Tool is BlueprintTool, "choosing the blueprint selected the blueprint tool");
            BuildTool place = _main.Build.Tool;
            place.PointerMoved(new Vector3(42.4f, 0, 14.2f), Vector2.Zero);
            await Frames(2);
            if (_screenshotDir is not null) await Screenshot("7_blueprint_preview");
            place.PrimaryPressed(new Vector3(42.4f, 0, 14.2f), Vector2.Zero);
            Check(b.Objects.Count == objects + 8, $"the blueprint added the stock room equipment ({b.Objects.Count - objects} items)");
            Check(b.Openings.Count == openings + 2 && b.Walls.Count > walls + 40, "the blueprint added walls and both doors");
            Check(b.GetZone(new TilePos(40, 10)) == ZoneType.Warehouse, "the blueprint carried its zone");
            _main.Build.Undo();
            Check(b.Objects.Count == objects && b.Walls.Count == walls && b.Openings.Count == openings, "one undo removed the whole blueprint");
            _main.Build.Redo();
        }
        finally
        {
            Persistence.BlueprintService.Delete(name);
        }

        _main.Build.SetTool(new SelectTool());
        _main.SetZonesVisible(true);
        await Frames(4);
        if (_screenshotDir is not null) await Screenshot("7_zones");
        _main.SetZonesVisible(false);
    }

    /// <summary>Box select, Shift-click, group move and rotate, copy and paste, group delete.</summary>
    private async Task GroupChecks()
    {
        GameRoot game = GameRoot.Instance;
        BuildingModel b = game.Sim.Building;
        int shelf = game.Assets.Core.Equipment.IndexOf("gondola_single_1000");
        PlacedObject a = FindObject(b, "gondola_single_1000");
        var placeB = new PlaceObjectCommand(shelf, new CellPos(24, 12), Rotation.R90);
        Execute(placeB);
        int idA = a.Id, idB = placeB.ObjectId;
        if (_main.Build.Tool is not SelectTool) _main.Build.SetTool(new SelectTool());
        var select = (SelectTool)_main.Build.Tool;

        // Drag a box round both shelves, starting on empty ground.
        Vector2 boxFrom = ScreenOf(new Vector3(2.2f, 0, 7.6f)), boxTo = ScreenOf(new Vector3(8.5f, 0, 2.2f));
        await Mouse(boxFrom, MouseButton.Left, true);
        await MouseMove(boxTo);
        if (_screenshotDir is not null) await Screenshot("0_box_select");
        await Mouse(boxTo, MouseButton.Left, false);
        Check(select.Selection.Count == 2, $"box select picked both shelves (selected {select.Selection.Count})");

        // Drag one of them: the pair moves 1 m together.
        CellPos a0 = b.Objects[idA].Position, b0 = b.Objects[idB].Position;
        Vector3 grab = ObjectCentre(b, idA) + new Vector3(0, 0.4f, 0);
        await Mouse(ScreenOf(grab), MouseButton.Left, true);
        await MouseMove(ScreenOf(grab + new Vector3(1f, 0, 1.5f)));
        await Mouse(ScreenOf(grab + new Vector3(1f, 0, 1.5f)), MouseButton.Left, false);
        Check(b.Objects[idA].Position == new CellPos(a0.X + 4, a0.Z + 6) && b.Objects[idB].Position == new CellPos(b0.X + 4, b0.Z + 6),
            "dragging one selected shelf moved both by 1 m and 1.5 m");
        Check(select.Selection.Count == 2, "the group stayed selected after the move");
        Check(_main.Objects.IsObjectVisible(idA) && _main.Objects.IsObjectVisible(idB), "the moved shelves are shown again after the drag");

        // R turns the pair as one; four turns bring it back exactly.
        CellPos a1 = b.Objects[idA].Position, b1 = b.Objects[idB].Position;
        await Key(Godot.Key.R);
        Check(b.Objects[idA].Rotation == Rotation.R180 && b.Objects[idB].Rotation == Rotation.R180, "R rotated the group");
        Check(b.Objects[idA].Position != a1 || b.Objects[idB].Position != b1, "rotating the group moved its members round the middle");
        await Key(Godot.Key.R);
        await Key(Godot.Key.R);
        await Key(Godot.Key.R);
        Check(b.Objects[idA].Position == a1 && b.Objects[idB].Position == b1 && b.Objects[idA].Rotation == Rotation.R90,
            "four quarter turns put the group back where it started");

        // Copy, paste elsewhere.
        await Key(Godot.Key.C, ctrl: true);
        await Key(Godot.Key.V, ctrl: true);
        Check(_main.Build.Tool is PasteTool, "Ctrl+V started the paste tool");
        Vector2 pasteAt = ScreenOf(new Vector3(4.5f, 0, 2.9f));
        await MouseMove(pasteAt);
        if (_screenshotDir is not null) await Screenshot("0_paste");
        await Mouse(pasteAt, MouseButton.Left, true);
        await Mouse(pasteAt, MouseButton.Left, false);
        Check(b.Objects.Count == 4, $"pasting added two more shelves (now {b.Objects.Count})");
        await Mouse(pasteAt, MouseButton.Left, true);
        await Mouse(pasteAt, MouseButton.Left, false);
        Check(b.Objects.Count == 4, "pasting on top of the copy was refused");
        await Key(Godot.Key.Z, ctrl: true);
        Check(b.Objects.Count == 2, "one undo removed the whole pasted group");
        await Key(Godot.Key.Y, ctrl: true);
        await Mouse(pasteAt, MouseButton.Right, true);
        Check(_main.Build.Tool is SelectTool, "right-click left the paste tool");
        select = (SelectTool)_main.Build.Tool;

        // Click one, Shift-click another, delete both, undo.
        Vector2 onA = ScreenOf(ObjectCentre(b, idA) + new Vector3(0, 0.4f, 0)), onB = ScreenOf(ObjectCentre(b, idB) + new Vector3(0, 0.4f, 0));
        await Mouse(onA, MouseButton.Left, true);
        await Mouse(onA, MouseButton.Left, false);
        Check(select.Selection.Count == 1, "a plain click selected one shelf");
        await Mouse(onB, MouseButton.Left, true, shift: true);
        await Mouse(onB, MouseButton.Left, false, shift: true);
        Check(select.Selection.Count == 2, "Shift-click added a second shelf to the selection");
        await Key(Godot.Key.Delete);
        Check(b.Objects.Count == 2 && !b.Objects.ContainsKey(idA) && !b.Objects.ContainsKey(idB), "Delete removed the selected pair");
        await Key(Godot.Key.Z, ctrl: true);
        Check(b.Objects.Count == 4, "one undo restored the pair");
    }

    /// <summary>The Expand plot button and tool: the plot grows and the store keeps its place on the land.</summary>
    private async Task ExpandChecks()
    {
        GameRoot game = GameRoot.Instance;
        BuildingModel before = game.Sim.Building;
        int width = before.WidthTiles, depth = before.DepthTiles, objects = before.Objects.Count;
        PlacedObject sample = FindObject(before, "gondola_single_1000");

        await ClickButton("Expand plot");
        Check(_main.Build.Tool is ExpandPlotTool, "the Expand plot button selected its tool");
        Vector2 beyond = ScreenOf(new Vector3(-2f, 0, depth * 0.5f));
        Check(GetViewport().GetVisibleRect().HasPoint(beyond), "the land beside the plot is on screen");
        await MouseMove(beyond);
        if (_screenshotDir is not null) await Screenshot("0_expand_plot");
        await Mouse(beyond, MouseButton.Left, true);
        await Mouse(beyond, MouseButton.Left, false);

        BuildingModel after = game.Sim.Building;
        int step = ExpandPlotTool.StepTiles;
        Check(after.WidthTiles == width + step && after.DepthTiles == depth, $"the plot grew to {after.WidthTiles} x {after.DepthTiles} m");
        Check(after.Objects.Count == objects, "the equipment survived the expansion");
        Check(after.Objects.TryGetValue(sample.Id, out PlacedObject? moved) &&
              moved.Position == new CellPos(sample.Position.X + step * GridConstants.CellsPerTile, sample.Position.Z),
            "the store kept its place on the land");
        Check(after.HasFloor(new TilePos(2 + step, 2)) && !after.HasFloor(new TilePos(2, 2)), "the floor moved with it");
        Check(_main.Build.Tool is SelectTool, "the game went back to the select tool");
        Check(game.HasUnsavedChanges, "expanding counts as an unsaved change");
        await Frames(2);
    }

    private static Vector3 ObjectCentre(BuildingModel b, int id)
    {
        PlacedObject o = b.Objects[id];
        return CoordinateMapper.ObjectTransform(b.DefOf(o), o.Position, o.Rotation).Origin;
    }

    private Vector2 ScreenOf(Vector3 world) => _main.CameraRig.Camera.UnprojectPosition(world);

    private async Task ClickButton(string text)
    {
        Button? button = FindButton(_main.UI, text);
        if (button is null)
        {
            _failures.Add($"no button '{text}'");
            return;
        }

        Vector2 centre = button.GetGlobalRect().GetCenter();
        await MouseMove(centre);
        Control? under = button.GetViewport().GuiGetHoveredControl();
        if (under != button) _failures.Add($"'{text}' at {centre} cannot be clicked: {(under is null ? "nothing" : under.GetPath())} is under the mouse, not {button.GetPath()}");
        await Mouse(centre, MouseButton.Left, true);
        await Mouse(centre, MouseButton.Left, false);
    }

    private static Button? FindButton(Node node, string text)
    {
        if (node is Button { Visible: true } button && button.IsVisibleInTree())
        {
            if (button.Text == text) return button;
            foreach (Node inner in button.FindChildren("*", "Label", true, false))
                if (inner is Label label && label.Text == text) return button;
        }

        foreach (Node child in node.GetChildren())
        {
            Button? found = FindButton(child, text);
            if (found is not null) return found;
        }

        return null;
    }

    private async Task Mouse(Vector2 position, MouseButton button, bool pressed, bool shift = false)
    {
        Input.ParseInputEvent(new InputEventMouseButton { Position = position, GlobalPosition = position, ButtonIndex = button, Pressed = pressed, ShiftPressed = shift });
        await Frames(2);
    }

    private async Task MouseMove(Vector2 position)
    {
        Input.ParseInputEvent(new InputEventMouseMotion { Position = position, GlobalPosition = position });
        await Frames(2);
    }

    private async Task Key(Key key, bool ctrl = false)
    {
        Input.ParseInputEvent(new InputEventKey { Keycode = key, PhysicalKeycode = key, CtrlPressed = ctrl, Pressed = true });
        await Frames(2);
        Input.ParseInputEvent(new InputEventKey { Keycode = key, PhysicalKeycode = key, CtrlPressed = ctrl, Pressed = false });
        await Frames(1);
    }

    // ---- helpers ----

    private void Check(bool condition, string what)
    {
        if (condition) GD.Print($"[smoke] ok: {what}");
        else _failures.Add(what);
    }

    private void Execute(IBuildCommand command)
    {
        PlacementResult r = GameRoot.Instance.Sim.Construction.Execute(command);
        if (!r.Ok) _failures.Add($"{command.Description} failed: {r.Message}");
    }

    private void Place(int defIndex, CellPos position, Rotation rotation)
    {
        PlacementResult r = GameRoot.Instance.Sim.Construction.Execute(new PlaceObjectCommand(defIndex, position, rotation));
        if (!r.Ok) _failures.Add($"placing {GameRoot.Instance.Assets.Core.Equipment[defIndex].Id} at {position} failed: {r.Message}");
    }

    private void Drag(BuildTool tool, Vector3 from, Vector3 to)
    {
        _main.Build.SetTool(tool);
        tool.PointerMoved(from, Vector2.Zero);
        tool.PrimaryPressed(from, Vector2.Zero);
        tool.PointerMoved(to, Vector2.Zero);
        tool.PrimaryReleased(to, Vector2.Zero);
    }

    private void Click(BuildTool tool, Vector3 at)
    {
        _main.Build.SetTool(tool);
        tool.PointerMoved(at, Vector2.Zero);
        tool.PrimaryPressed(at, Vector2.Zero);
        tool.PrimaryReleased(at, Vector2.Zero);
    }

    private static PlacedObject FindObject(BuildingModel b, string defId)
    {
        foreach (PlacedObject o in b.Objects.Values)
            if (b.DefOf(o).Id == defId) return o;
        throw new InvalidOperationException($"No {defId} in the store.");
    }

    private static int CountFloors(BuildingModel b)
    {
        int n = 0;
        for (int z = 0; z < b.DepthTiles; z++)
            for (int x = 0; x < b.WidthTiles; x++)
                if (b.HasFloor(new TilePos(x, z))) n++;
        return n;
    }

    private async Task Frames(int count)
    {
        for (int i = 0; i < count; i++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
    }

    private async Task Screenshot(string name)
    {
        await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
        Image image = GetViewport().GetTexture().GetImage();
        System.IO.Directory.CreateDirectory(_screenshotDir!);
        string path = System.IO.Path.Combine(_screenshotDir!, name + ".png");
        Error error = image.SavePng(path);
        if (error != Error.Ok) _failures.Add($"could not write {path}: {error}");
    }
}
