using Godot;
using SupermarketTycoon.Bridge;
using SupermarketTycoon.Core;
using SupermarketTycoon.Core.Building;
using SupermarketTycoon.Core.Common;
using SupermarketTycoon.Core.Definitions;
using SupermarketTycoon.Views;

namespace SupermarketTycoon.UI;

/// <summary>
/// The whole 2D interface: top bar, build menu, hint bar and dialogs. It only reads the simulation and
/// asks the build controller or <see cref="GameRoot"/> to do things.
/// </summary>
public partial class UIRoot : CanvasLayer
{
    private Main _main = null!;
    private Simulation _sim = null!;
    private Control _root = null!;
    private Label _storeName = null!;
    private Label _stats = null!;
    private Button _undo = null!;
    private Button _redo = null!;
    private Button _walls = null!;
    private Button _grid = null!;
    private Button _zones = null!;
    private ConfirmationDialog _prompt = null!;
    private LineEdit _promptEdit = null!;
    private System.Action<string>? _onPrompt;
    private Label _toolTitle = null!;
    private Label _toolHint = null!;
    private Label _message = null!;
    private BuildMenu _buildMenu = null!;
    private SaveLoadDialog _saveLoad = null!;
    private ConfirmationDialog _confirm = null!;
    private AcceptDialog _notice = null!;
    private System.Action? _onConfirm;
    private bool _statsDirty = true;
    private bool _shownInDebt;
    private bool _hudColoured;
    private Label _clock = null!;
    private Label _money = null!;
    private Label _today = null!;
    private readonly Button[] _speedButtons = new Button[Core.Time.GameClock.Speeds.Length];
    private ProductsWindow _products = null!;
    private FixturePanel _fixture = null!;
    private CustomersWindow _customers = null!;
    private CustomerCard _customerCard = null!;
    private Label _trade = null!;
    private StaffWindow _staff = null!;

    public StaffWindow Staff => _staff;
    private MarketWindow _market = null!;
    private FinanceWindow _finance = null!;
    private PanelContainer _toast = null!;
    private Label _toastText = null!;
    private double _toastLeft;
    private ConfirmationDialog _bankrupt = null!;
    private ManageWindow _manage = null!;
    private NewGameDialog _newGame = null!;
    private Button _sound = null!;

    public NewGameDialog NewGame => _newGame;
    private Button _alerts = null!;
    private double _alertsIn;

    public ManageWindow Manage => _manage;

    /// <summary>The text on the alerts button (for automated tests).</summary>
    public string AlertsText => _alerts.Text;

    public MarketWindow Market => _market;
    public FinanceWindow Finance => _finance;

    public CustomersWindow Customers => _customers;
    public CustomerCard CustomerCard => _customerCard;

    public ProductsWindow Products => _products;
    public FixturePanel Fixture => _fixture;

    public void Setup(Main main)
    {
        _main = main;

        _root = new Control { Name = "Root", MouseFilter = Control.MouseFilterEnum.Ignore };
        _root.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
        AddChild(_root);

        BuildTopBar();
        BuildHintBar();

        _buildMenu = new BuildMenu { Name = "BuildMenu" };
        _root.AddChild(_buildMenu);
        _buildMenu.Setup(main.Build, GameRoot.Instance.Assets, main.Thumbnails, this);

        _fixture = new FixturePanel { Name = "FixturePanel" };
        _root.AddChild(_fixture);
        _fixture.Setup(GameRoot.Instance.Assets);

        _products = new ProductsWindow { Name = "ProductsWindow" };
        _root.AddChild(_products);
        _products.Setup();

        _customers = new CustomersWindow { Name = "CustomersWindow" };
        _root.AddChild(_customers);
        _customers.Setup();

        _staff = new StaffWindow { Name = "StaffWindow" };
        _root.AddChild(_staff);
        _staff.Setup(this);

        _market = new MarketWindow { Name = "MarketWindow" };
        _root.AddChild(_market);
        _market.Setup();

        _finance = new FinanceWindow { Name = "FinanceWindow" };
        _root.AddChild(_finance);
        _finance.Setup();

        _manage = new ManageWindow { Name = "ManageWindow" };
        _root.AddChild(_manage);
        _manage.Setup();

        // News and alerts appear briefly above the hint bar.
        _toast = new PanelContainer { Name = "Toast", Visible = false, MouseFilter = Control.MouseFilterEnum.Ignore };
        _toast.AnchorLeft = _toast.AnchorRight = 0.5f;
        _toast.AnchorTop = _toast.AnchorBottom = 1f;
        _toast.OffsetBottom = -44;
        _toast.GrowHorizontal = Control.GrowDirection.Both;
        _toast.GrowVertical = Control.GrowDirection.Begin;
        _toast.AddThemeStyleboxOverride("panel", SolidPanel());
        MarginContainer toastMargin = Margin(14, 6);
        toastMargin.MouseFilter = Control.MouseFilterEnum.Ignore;
        _toast.AddChild(toastMargin);
        _toastText = new Label { MouseFilter = Control.MouseFilterEnum.Ignore };
        toastMargin.AddChild(_toastText);
        _root.AddChild(_toast);

        _bankrupt = new ConfirmationDialog
        {
            Name = "Bankrupt", Title = "Bankrupt", OkButtonText = "Start a new store", CancelButtonText = "Carry on in sandbox mode",
            DialogText = "The bank has called in its debts: the store has been beyond its overdraft for a week.\n\n" +
                         "You can carry on with the debts written off and money no longer a limit, or start again.",
        };
        _bankrupt.Confirmed += () => _newGame.Open();
        _bankrupt.Canceled += () => _sim.Finance.ContinueAsSandbox();
        _bankrupt.VisibilityChanged += UpdateInputEnabled;
        AddChild(_bankrupt);

        _customerCard = new CustomerCard { Name = "CustomerCard" };
        _root.AddChild(_customerCard);
        _customerCard.Setup(main.Customers);
        main.Build.EmptyClick += screen =>
        {
            Core.Customers.Customer? hit = main.Customers.Pick(main.CameraRig.Camera, screen);
            if (hit is not null) _customerCard.Show(hit);
            else _customerCard.Close();
        };

        _saveLoad = new SaveLoadDialog { Name = "SaveLoadDialog" };
        _root.AddChild(_saveLoad);
        _saveLoad.Setup(this);
        _saveLoad.VisibilityChanged += UpdateInputEnabled;

        _newGame = new NewGameDialog { Name = "NewGameDialog" };
        _root.AddChild(_newGame);
        _newGame.Setup();
        _newGame.VisibilityChanged += UpdateInputEnabled;

        _confirm = new ConfirmationDialog { Name = "Confirm", Title = "Please confirm" };
        _confirm.Confirmed += () => _onConfirm?.Invoke();
        _confirm.VisibilityChanged += UpdateInputEnabled;
        AddChild(_confirm);

        _notice = new AcceptDialog { Name = "Notice", Title = "Supermarket Tycoon" };
        _notice.VisibilityChanged += UpdateInputEnabled;
        AddChild(_notice);

        _prompt = new ConfirmationDialog { Name = "Prompt", Title = "Supermarket Tycoon", MinSize = new Vector2I(360, 0) };
        _promptEdit = new LineEdit { MaxLength = 40, CustomMinimumSize = new Vector2(320, 0) };
        _prompt.AddChild(_promptEdit);
        _prompt.RegisterTextEnter(_promptEdit);
        _prompt.Confirmed += () =>
        {
            string text = _promptEdit.Text.Trim();
            if (text.Length > 0) _onPrompt?.Invoke(text);
        };
        _prompt.VisibilityChanged += UpdateInputEnabled;
        AddChild(_prompt);

        main.Build.ToolChanged += RefreshTool;
        main.Build.MessageChanged += OnMessage;
    }

    public void BindSimulation(Simulation sim)
    {
        if (_sim is not null) UnsubscribeSim();
        _sim = sim;
        _sim.Construction.HistoryChanged += OnHistoryChanged;
        _storeName.Text = GameRoot.Instance.StoreName;
        _products.Bind(sim);
        _fixture.Bind(sim);
        _customers.Bind(sim);
        _staff.Bind(sim);
        _market.Bind(sim);
        _finance.Bind(sim);
        _manage.Bind(sim);
        _alertsIn = 0;
        _sim.Maintenance.BrokeDown += OnBrokeDown;
        _sim.Maintenance.Repaired += OnRepaired;
        _sim.Maintenance.StockSpoiled += OnSpoiled;
        _sim.Staff.HolidayBooked += OnHoliday;
        _sim.Research.Finished += OnResearch;
        _sim.AutoOrdered += OnAutoOrdered;
        _sim.HomeDelivery.OrderChanged += OnOnlineOrder;
        _sound.Text = Audio.AudioDirector.Instance is { Enabled: false } ? "Sound: Off" : "Sound: On";
        _sim.Market.NewsAdded += OnNews;
        _sim.Market.DeliveryArrived += OnDelivery;
        _sim.Finance.WentBankrupt += OnBankrupt;
        _customerCard.Bind(sim);
        OnHistoryChanged();
        RefreshViewButtons();
        RefreshTool();
    }

    public override void _ExitTree()
    {
        if (_sim is not null) UnsubscribeSim();
    }

    private void UnsubscribeSim()
    {
        _sim.Construction.HistoryChanged -= OnHistoryChanged;
        _sim.Market.NewsAdded -= OnNews;
        _sim.Market.DeliveryArrived -= OnDelivery;
        _sim.Finance.WentBankrupt -= OnBankrupt;
        _sim.Maintenance.BrokeDown -= OnBrokeDown;
        _sim.Maintenance.Repaired -= OnRepaired;
        _sim.Maintenance.StockSpoiled -= OnSpoiled;
        _sim.Staff.HolidayBooked -= OnHoliday;
        _sim.Research.Finished -= OnResearch;
        _sim.AutoOrdered -= OnAutoOrdered;
        _sim.HomeDelivery.OrderChanged -= OnOnlineOrder;
    }

    private void OnOnlineOrder(Core.Operations.OnlineOrder order)
    {
        if (order.Status == Core.Operations.OnlineOrderStatus.Missed) Toast($"Online order {order.Id} was not delivered. The customer is not pleased.", true);
        else if (order.Status == Core.Operations.OnlineOrderStatus.Waiting && _sim.HomeDelivery.WaitingCount == 1) Toast($"Online order {order.Id} has come in: {order.UnitsWanted} items for home delivery.", false);
    }

    private string NameOf(int objectId) =>
        _sim.Building.Objects.TryGetValue(objectId, out PlacedObject? o) ? _sim.Building.DefOf(o).DisplayName : "Some equipment";

    private void OnBrokeDown(int id) => Toast($"{NameOf(id)} has broken down. Open Manage to call an engineer, or leave it to your technician.", true);

    private void OnRepaired(int id) => Toast($"{NameOf(id)} is working again.", false);

    private void OnSpoiled(int id, int units) => Toast($"{units} units have spoiled in the broken {NameOf(id).ToLowerInvariant()} and been thrown away.", true);

    private void OnHoliday(Core.Staff.Employee e) =>
        Toast($"{e.Name} has booked a holiday from {Core.Time.GameClock.StartDate.AddDays(e.HolidayFromDay).ToString("ddd d MMM", System.Globalization.CultureInfo.InvariantCulture)} " +
              $"to {Core.Time.GameClock.StartDate.AddDays(e.HolidayUntilDay).ToString("ddd d MMM", System.Globalization.CultureInfo.InvariantCulture)}.", false);

    private void OnResearch(Core.Economy.ResearchDef def) => Toast($"Research finished: {def.Name}.", false);

    private void OnAutoOrdered(int cases, long cost) => Toast($"Automatic reordering has ordered {cases} cases for {Core.Economy.Finance.Format(cost)}.", false);

    private void OnNews(Core.Economy.NewsItem item) => Toast(item.Text, item.Bad);

    private void OnDelivery(Core.Economy.Delivery d) =>
        Toast($"A delivery from {Core.Economy.SupplierDef.All[d.Supplier].Name} has arrived: {d.Cases} cases are at the delivery point.", false);

    private void OnBankrupt()
    {
        _sim.Clock.SetSpeed(0);
        _bankrupt.PopupCentered();
    }

    /// <summary>Shows a line of news above the hint bar for a few seconds.</summary>
    public void Toast(string text, bool bad)
    {
        _toastText.Text = text;
        Audio.AudioDirector.Instance?.Play(bad ? "alert" : "chime", 1.0);
        _toastText.AddThemeColorOverride("font_color", bad ? new Color("#ffb4a8") : new Color("#e8f4e8"));
        _toast.Visible = true;
        _toast.ResetSize();
        _toastLeft = 9;
    }

    /// <summary>The news line showing now, or an empty string (for automated tests).</summary>
    public string ToastText => _toast.Visible ? _toastText.Text : "";

    // ---- top bar ----

    private void BuildTopBar()
    {
        var bar = new PanelContainer { Name = "TopBar" };
        bar.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.TopWide);
        _root.AddChild(bar);

        var margin = Margin(10, 6);
        bar.AddChild(margin);
        var rows = new VBoxContainer();
        rows.AddThemeConstantOverride("separation", 4);
        margin.AddChild(rows);

        // First row: the store, the clock and the money.
        var hud = new HBoxContainer();
        hud.AddThemeConstantOverride("separation", 8);
        rows.AddChild(hud);
        _storeName = new Label { Text = "My Supermarket" };
        _storeName.AddThemeFontSizeOverride("font_size", 20);
        hud.AddChild(_storeName);
        hud.AddChild(new VSeparator());
        _clock = new Label { CustomMinimumSize = new Vector2(196, 0) };
        _clock.AddThemeFontSizeOverride("font_size", 18);
        hud.AddChild(_clock);
        string[] speedNames = { "Pause", "1×", "2×", "4×", "8×" };
        string[] speedTips = { "Stop the clock (Space)", "Normal speed (1)", "Double speed (2)", "Four times speed (3)", "Eight times speed (4)" };
        for (int i = 0; i < _speedButtons.Length; i++)
        {
            int speed = Core.Time.GameClock.Speeds[i];
            _speedButtons[i] = MakeButton(speedNames[i], speedTips[i], () => _sim.Clock.SetSpeed(speed));
            _speedButtons[i].ToggleMode = true;
            hud.AddChild(_speedButtons[i]);
        }

        hud.AddChild(new VSeparator());
        _money = new Label { TooltipText = "Money in the bank", MouseFilter = Control.MouseFilterEnum.Stop };
        _money.AddThemeFontSizeOverride("font_size", 18);
        hud.AddChild(_money);
        _today = new Label { Modulate = new Color(1, 1, 1, 0.8f), MouseFilter = Control.MouseFilterEnum.Stop };
        hud.AddChild(_today);
        hud.AddChild(new Control { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill, MouseFilter = Control.MouseFilterEnum.Ignore });
        _trade = new Label { MouseFilter = Control.MouseFilterEnum.Ignore };
        hud.AddChild(_trade);
        _alerts = MakeButton("No alerts", "What needs your attention", () => _manage.Open(0));
        hud.AddChild(_alerts);
        // Second row: file, editing and view controls.
        var row = new HBoxContainer();
        row.AddThemeConstantOverride("separation", 8);
        rows.AddChild(row);

        row.AddChild(MakeButton("New", "Start a new store and choose its sandbox settings", () => ConfirmDiscard("Start a new store?", () => _newGame.Open())));
        row.AddChild(MakeButton("Save", "Save this store to a slot", () => _saveLoad.Open(SaveLoadDialog.Mode.Save)));
        row.AddChild(MakeButton("Load", "Load a saved store", () => _saveLoad.Open(SaveLoadDialog.Mode.Load)));
        row.AddChild(new VSeparator());

        _undo = MakeButton("Undo", "Undo (Ctrl+Z)", () => _main.Build.Undo());
        _redo = MakeButton("Redo", "Redo (Ctrl+Y)", () => _main.Build.Redo());
        row.AddChild(_undo);
        row.AddChild(_redo);
        row.AddChild(new VSeparator());
        row.AddChild(MakeButton("Expand plot", "Add more land to one side of the plot", () => _main.Build.SetTool(new Build.ExpandPlotTool())));
        row.AddChild(new VSeparator());

        _walls = MakeButton("Walls", "Change how walls are shown (Tab)", () => _main.CycleWallMode());
        _grid = MakeButton("Grid", "Show or hide the grid (G)", () => _main.SetGridVisible(!_main.GridVisible));
        _zones = MakeButton("Zones", "Show or hide zones and room names", () => _main.SetZonesVisible(!_main.Zones.Shown));
        row.AddChild(_walls);
        row.AddChild(_grid);
        row.AddChild(_zones);
        row.AddChild(MakeButton("⟲", "Rotate the view left (Q)", () => _main.CameraRig.RotateView(-1)));
        row.AddChild(MakeButton("⟳", "Rotate the view right (E)", () => _main.CameraRig.RotateView(1)));

        row.AddChild(new Control { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill, MouseFilter = Control.MouseFilterEnum.Ignore });
        _stats = new Label { Modulate = new Color(1, 1, 1, 0.8f) };
        row.AddChild(_stats);
        row.AddChild(new VSeparator());
        row.AddChild(MakeButton("Customers", "Today's customers, lost sales and what people are saying", () =>
        {
            if (_customers.Visible) _customers.Visible = false;
            else _customers.Open();
        }));
        row.AddChild(MakeButton("Products", "Prices, stock and ordering for every product", () =>
        {
            if (_products.Visible) _products.Visible = false;
            else _products.Open();
        }));
        row.AddChild(MakeButton("Staff", "Your team, their shifts and pay, and today's applicants", () =>
        {
            if (_staff.Visible) _staff.Visible = false;
            else _staff.Open();
        }));

        row.AddChild(MakeButton("Market", "Suppliers, deliveries, events in the trade and your competitors", () =>
        {
            if (_market.Visible) _market.Visible = false;
            else _market.Open();
        }));
        row.AddChild(MakeButton("Finance", "Profit and loss, the balance sheet, the daily bills and bank loans", () =>
        {
            if (_finance.Visible) _finance.Visible = false;
            else _finance.Open();
        }));
        row.AddChild(MakeButton("Manage", "Alerts and repairs, opening hours, offers and sales, marketing, the loyalty card, research and home delivery", () =>
        {
            if (_manage.Visible) _manage.Visible = false;
            else _manage.Open();
        }));
    }

    public void RefreshViewButtons()
    {
        _walls.Text = _main.Walls.Mode switch
        {
            WallViewMode.Cutaway => "Walls: Cutaway",
            WallViewMode.Up => "Walls: Up",
            _ => "Walls: Down",
        };
        _grid.Text = _main.GridVisible ? "Grid: On" : "Grid: Off";
        _zones.Text = _main.Zones.Shown ? "Zones: On" : "Zones: Off";
    }

    private void OnHistoryChanged()
    {
        _undo.Disabled = !_sim.Construction.CanUndo;
        _redo.Disabled = !_sim.Construction.CanRedo;
        _undo.TooltipText = _sim.Construction.UndoDescription is { } u ? $"Undo: {u} (Ctrl+Z)" : "Nothing to undo";
        _redo.TooltipText = _sim.Construction.RedoDescription is { } r ? $"Redo: {r} (Ctrl+Y)" : "Nothing to redo";
        _statsDirty = true;
    }

    public override void _Process(double delta)
    {
        if (_sim is null) return;
        if (_toast.Visible)
        {
            _toastLeft -= delta;
            if (_toastLeft <= 0) _toast.Visible = false;
        }

        RefreshHud();
        _alertsIn -= delta;
        if (_alertsIn <= 0)
        {
            _alertsIn = 1.0;
            System.Collections.Generic.List<string> alerts = _sim.Alerts();
            _alerts.Text = alerts.Count == 0 ? "No alerts" : alerts.Count == 1 ? "1 alert" : $"{alerts.Count} alerts";
            _alerts.TooltipText = alerts.Count == 0 ? "Nothing needs your attention" : string.Join("\n", alerts);
            _alerts.AddThemeColorOverride("font_color", alerts.Count == 0 ? new Color(1, 1, 1, 0.7f) : new Color("#ffd866"));
        }

        _fixture.ShowFor(_main.Build.Tool is Build.SelectTool { Selection.Count: 1 } select ? select.Selection[0] : 0);
        if (!_statsDirty) return;
        _statsDirty = false;
        BuildingModel b = _sim.Building;
        int floor = 0;
        for (int z = 0; z < b.DepthTiles; z++)
            for (int x = 0; x < b.WidthTiles; x++)
                if (b.HasFloor(new TilePos(x, z))) floor++;
        int windows = 0;
        foreach (PlacedOpening o in b.Openings.Values)
            if (b.DefOf(o).Kind == OpeningKind.Window) windows++;
        _stats.Text = $"Plot {b.WidthTiles} × {b.DepthTiles} m   Floor {floor} m²";
        _stats.TooltipText = $"{b.Objects.Count} items, {b.Openings.Count - windows} doors, {windows} windows. Building and equipment cost {Core.Economy.Finance.Format(Core.Economy.BuildingValue.Of(b))}.";
        _stats.MouseFilter = Control.MouseFilterEnum.Stop;
    }

    private void RefreshHud()
    {
        Core.Time.GameClock clock = _sim.Clock;
        _clock.Text = $"{clock.DateText}   {clock.TimeText}";
        Core.Time.CalendarDay occasion = Core.Time.Calendar.For(clock.Date);
        _clock.TooltipText = occasion.IsSpecial ? $"{occasion.Name}. {clock.Season}." : $"{clock.Season}. Open Manage for the calendar.";
        _clock.MouseFilter = Control.MouseFilterEnum.Stop;
        for (int i = 0; i < _speedButtons.Length; i++) _speedButtons[i].SetPressedNoSignal(Core.Time.GameClock.Speeds[i] == clock.Speed);
        Core.Economy.Finance finance = _sim.Finance;
        _money.Text = Core.Economy.Finance.Format(finance.Balance);
        bool inDebt = finance.Balance < 0;
        if (inDebt != _shownInDebt || !_hudColoured)
        {
            _shownInDebt = inDebt;
            _hudColoured = true;
            _money.AddThemeColorOverride("font_color", inDebt ? new Color("#ff7b6b") : new Color("#c8f0c8"));
        }
        _trade.Text = _sim.Customers.Status == Core.Customers.TradingStatus.Open
            ? $"Open   {_sim.Customers.Customers.Count} in store   Reputation {_sim.Customers.Reputation:0}   Staff {_sim.Staff.OnDuty}"
            : TradingText(_sim.Customers, _sim);
        long profit = finance.Today.NetProfit;
        _today.Text = $"Today: sales {Core.Economy.Finance.Format(finance.Today.Income[(int)Core.Economy.LedgerCategory.Sales])}, profit {Core.Economy.Finance.Format(profit)}";
        _today.TooltipText = $"Money in so far today {Core.Economy.Finance.Format(finance.Today.TotalIncome)}, money out {Core.Economy.Finance.Format(finance.Today.TotalExpense)}. Profit is sales less what the goods cost and the day's running costs.";
    }

    /// <summary>Whether the store is trading, and if not, why not.</summary>
    public static string TradingText(Core.Customers.CustomerSystem customers, Simulation sim)
    {
        bool sunday = sim.Clock.DayOfWeek == System.DayOfWeek.Sunday;
        return customers.Status switch
        {
            Core.Customers.TradingStatus.Open => "Open",
            Core.Customers.TradingStatus.NoCheckout => customers.Lanes.Count == 0 ? "No customers: build a checkout" : "No customers: no checkout is open (staffed tills need a cashier)",
            Core.Customers.TradingStatus.NoWayIn => "No customers: no way in from the edge of the plot",
            Core.Customers.TradingStatus.NothingOnShelves => "No customers: the shelves are empty",
            _ => customers.Customers.Count > 0 ? "Closed (last customers leaving)" : $"Closed until {CustomersWindow.Clock(sunday ? customers.SundayOpensAt : customers.OpensAt)}",
        };
    }

    // ---- hint bar ----

    private void BuildHintBar()
    {
        var bar = new PanelContainer { Name = "HintBar" };
        bar.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.BottomWide);
        bar.GrowVertical = Control.GrowDirection.Begin;
        _root.AddChild(bar);

        var margin = Margin(10, 5);
        bar.AddChild(margin);
        var row = new HBoxContainer();
        row.AddThemeConstantOverride("separation", 14);
        margin.AddChild(row);

        _toolTitle = new Label();
        _toolTitle.AddThemeColorOverride("font_color", new Color("#ffd866"));
        row.AddChild(_toolTitle);
        _toolHint = new Label { Modulate = new Color(1, 1, 1, 0.8f) };
        row.AddChild(_toolHint);
        row.AddChild(new Control { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill, MouseFilter = Control.MouseFilterEnum.Ignore });
        _message = new Label();
        row.AddChild(_message);
        row.AddChild(new VSeparator());
        row.AddChild(new Label
        {
            Text = "Move: WASD or middle-drag    Zoom: wheel    Rotate: Q / E",
            Modulate = new Color(1, 1, 1, 0.6f),
        });
        _sound = MakeButton("Sound: On", "Turn the game's sound on or off", () =>
        {
            if (Audio.AudioDirector.Instance is not { } audio) return;
            audio.Enabled = !audio.Enabled;
            _sound.Text = audio.Enabled ? "Sound: On" : "Sound: Off";
        });
        row.AddChild(_sound);
    }

    private void RefreshTool()
    {
        _toolTitle.Text = _main.Build.Tool.Title;
        _toolHint.Text = _main.Build.Tool.Hint;
        _buildMenu.SyncWithTool();
    }

    private void OnMessage(string text, bool isError)
    {
        if (isError && text.Length > 0) Audio.AudioDirector.Instance?.Play("error", 0.4);
        _message.Text = text;
        _message.AddThemeColorOverride("font_color", isError ? new Color("#ff7b6b") : new Color("#c8f0c8"));
    }

    // ---- dialogs ----

    /// <summary>Runs <paramref name="action"/> straight away, or after confirmation if work would be lost.</summary>
    public void ConfirmDiscard(string question, System.Action action)
    {
        if (!GameRoot.Instance.HasUnsavedChanges)
        {
            action();
            return;
        }

        Confirm($"{question}\nChanges since your last save will be lost.", action);
    }

    public void Confirm(string text, System.Action action)
    {
        _onConfirm = action;
        _confirm.DialogText = text;
        _confirm.PopupCentered();
    }

    /// <summary>Asks the player for a short piece of text, such as a name. Nothing happens if they cancel or leave it empty.</summary>
    public void PromptText(string title, string initial, System.Action<string> onAccepted)
    {
        _onPrompt = onAccepted;
        _prompt.Title = title;
        _promptEdit.Text = initial;
        _prompt.PopupCentered();
        _promptEdit.GrabFocus();
        _promptEdit.SelectAll();
    }

    /// <summary>The text prompt window and its text box, for automated tests.</summary>
    public (ConfirmationDialog Dialog, LineEdit Edit) Prompt => (_prompt, _promptEdit);

    public void Notify(string text)
    {
        _notice.DialogText = text;
        _notice.PopupCentered();
    }

    public void ShowStatus(string text, bool isError = false) => OnMessage(text, isError);

    private void UpdateInputEnabled() =>
        _main.Build.InputEnabled = !_saveLoad.Visible && !_newGame.Visible && !_confirm.Visible && !_notice.Visible && !_prompt.Visible && !_bankrupt.Visible;

    // ---- helpers ----

    /// <summary>An opaque background for windows that sit over the world.</summary>
    public static StyleBoxFlat SolidPanel() => new()
    {
        BgColor = new Color("#262b33"),
        BorderColor = new Color("#4a525e"),
        BorderWidthLeft = 1, BorderWidthRight = 1, BorderWidthTop = 1, BorderWidthBottom = 1,
        CornerRadiusTopLeft = 4, CornerRadiusTopRight = 4, CornerRadiusBottomLeft = 4, CornerRadiusBottomRight = 4,
    };

    public static MarginContainer Margin(int horizontal, int vertical)
    {
        var margin = new MarginContainer();
        margin.AddThemeConstantOverride("margin_left", horizontal);
        margin.AddThemeConstantOverride("margin_right", horizontal);
        margin.AddThemeConstantOverride("margin_top", vertical);
        margin.AddThemeConstantOverride("margin_bottom", vertical);
        return margin;
    }

    public static Button MakeButton(string text, string tooltip, System.Action onPressed)
    {
        var button = new Button { Text = text, TooltipText = tooltip, FocusMode = Control.FocusModeEnum.None };
        button.Pressed += () => Audio.AudioDirector.Instance?.Play("click");
        button.Pressed += onPressed;
        return button;
    }
}
