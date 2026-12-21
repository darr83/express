using System;
using System.Collections.Generic;
using SupermarketTycoon.Core.Customers;
using SupermarketTycoon.Core.Time;

namespace SupermarketTycoon.Core.Economy;

/// <summary>A kind of advertising that can be bought.</summary>
public sealed record CampaignDef(string Id, string Name, string Blurb, long CostPence, int Days, double Footfall)
{
    public static readonly IReadOnlyList<CampaignDef> All = new[]
    {
        new CampaignDef("social", "Social media posts", "A week of posts and local offers. Cheap and modest.", 150_00, 7, 0.04),
        new CampaignDef("leaflets", "Leaflet drop", "Leaflets through every door nearby for a week.", 350_00, 7, 0.08),
        new CampaignDef("newspaper", "Local newspaper adverts", "A fortnight of adverts in the local paper.", 900_00, 14, 0.12),
        new CampaignDef("radio", "Local radio campaign", "Two weeks on local radio. The biggest reach.", 2_600_00, 14, 0.20),
    };
}

public sealed class ActiveCampaign
{
    public required CampaignDef Def { get; init; }

    /// <summary>The last day it runs.</summary>
    public required int EndDay { get; init; }
}

/// <summary>Advertising and the loyalty card scheme.</summary>
public sealed class MarketingSystem
{
    /// <summary>What card holders are given back in points, as a share of what they spend.</summary>
    public const double PointsRate = 0.01;

    /// <summary>The most of the store's customers who will ever carry the card.</summary>
    public const double MaxCardShare = 0.7;

    private readonly Finance _finance;
    private readonly GameClock _clock;
    private readonly CustomerSystem _customers;
    private readonly List<ActiveCampaign> _campaigns = new();

    public MarketingSystem(Finance finance, GameClock clock, CustomerSystem customers)
    {
        _finance = finance;
        _clock = clock;
        _customers = customers;
    }

    public IReadOnlyList<ActiveCampaign> Campaigns => _campaigns;

    /// <summary>True while the store runs a loyalty card scheme.</summary>
    public bool LoyaltyScheme { get; private set; }

    /// <summary>People who hold the card.</summary>
    public int Members { get; private set; }

    /// <summary>Extra share of card holders from research.</summary>
    public double LoyaltyBonus { get; set; }

    /// <summary>The share of arriving customers who hold the card.</summary>
    public double CardShare => LoyaltyScheme ? Math.Min(MaxCardShare, Members / (Members + 1500.0) * (1.0 + LoyaltyBonus)) : 0;

    public event Action? Changed;

    public bool IsRunning(string campaignId) => _campaigns.Exists(c => c.Def.Id == campaignId);

    /// <summary>Buys a campaign. One of each kind can run at a time.</summary>
    public bool Start(CampaignDef def)
    {
        if (IsRunning(def.Id) || !_finance.TrySpend(LedgerCategory.Marketing, def.CostPence)) return false;
        _campaigns.Add(new ActiveCampaign { Def = def, EndDay = _clock.Day + def.Days - 1 });
        Apply();
        return true;
    }

    public void SetLoyaltyScheme(bool on)
    {
        if (LoyaltyScheme == on) return;
        LoyaltyScheme = on;
        if (!on) Members = 0;   // the cards are worthless once the scheme ends
        Apply();
    }

    /// <summary>
    /// Footfall from advertising and from regulars with a card. Campaigns overlap with diminishing
    /// returns: each one adds its share of what the others have not already reached.
    /// </summary>
    public double DemandFactor
    {
        get
        {
            double missed = 1.0;
            foreach (ActiveCampaign c in _campaigns) missed *= 1.0 - c.Def.Footfall;
            return (1.0 + (1.0 - missed) * 1.25) * (1.0 + CardShare * 0.15);
        }
    }

    private void Apply()
    {
        _customers.CardShare = CardShare;
        Changed?.Invoke();
    }

    /// <summary>A customer has paid: some sign up for the card.</summary>
    internal void OnPaid(Customer c)
    {
        if (!LoyaltyScheme || c.HasCard) return;
        // Happy customers join; one in twelve at best.
        if (c.Satisfaction >= 55 && (c.Id * 7919 + _clock.Day) % 12 == 0) Members++;
    }

    /// <summary>Midnight: campaigns end, points are paid for, and the card share is brought up to date.</summary>
    internal void EndDay(CustomerStats today, int newDay)
    {
        if (LoyaltyScheme) _finance.Spend(LedgerCategory.Marketing, (long)Math.Round(today.CardSalesPence * PointsRate));
        _campaigns.RemoveAll(c => c.EndDay < newDay);
        Apply();
    }

    internal void Restore(bool scheme, int members, IEnumerable<(string Id, int EndDay)> campaigns)
    {
        LoyaltyScheme = scheme;
        Members = Math.Max(0, members);
        _campaigns.Clear();
        foreach ((string id, int end) in campaigns)
        {
            foreach (CampaignDef def in CampaignDef.All)
                if (def.Id == id) _campaigns.Add(new ActiveCampaign { Def = def, EndDay = end });
        }

        Apply();
    }
}

/// <summary>Something that can be researched once and then lasts.</summary>
public sealed record ResearchDef(string Id, string Name, string Blurb, long CostPence, int Days)
{
    public static readonly IReadOnlyList<ResearchDef> All = new[]
    {
        new ResearchDef("auto_order", "Automatic reordering", "Every morning at 05:00 the system orders what the shelves need from your chosen suppliers.", 4_000_00, 5),
        new ResearchDef("fast_checkouts", "Faster checkout software", "Every till scans and takes payment 15% faster.", 3_000_00, 4),
        new ResearchDef("efficient_cooling", "Energy-efficient refrigeration", "Chillers and freezers use 30% less electricity.", 5_000_00, 6),
        new ResearchDef("scan_as_you_shop", "Scan as you shop", "A quarter of customers scan with a handset as they go and only pay at the till.", 6_000_00, 7),
        new ResearchDef("loss_prevention", "Loss prevention", "Tags, mirrors and cameras: shoplifting falls by 40%.", 2_500_00, 4),
        new ResearchDef("preventive_maintenance", "Preventive maintenance", "Equipment breaks down half as often.", 2_500_00, 4),
        new ResearchDef("loyalty_analytics", "Loyalty analytics", "Offers tailored to card holders: a quarter more of your customers carry the card.", 3_500_00, 5),
    };

    public static ResearchDef? Find(string id)
    {
        foreach (ResearchDef d in All)
            if (d.Id == id) return d;
        return null;
    }
}

/// <summary>One project at a time, paid for up front, finished after a number of days.</summary>
public sealed class ResearchSystem
{
    private readonly Finance _finance;
    private readonly HashSet<string> _done = new();

    public ResearchSystem(Finance finance) => _finance = finance;

    public ResearchDef? Current { get; private set; }
    public int DaysLeft { get; private set; }
    public IReadOnlyCollection<string> Completed => _done;

    /// <summary>Raised when a project finishes.</summary>
    public event Action<ResearchDef>? Finished;

    public event Action? Changed;

    public bool Has(string id) => _done.Contains(id);

    public bool Start(ResearchDef def)
    {
        if (Current is not null || Has(def.Id) || !_finance.TrySpend(LedgerCategory.Research, def.CostPence)) return false;
        Current = def;
        DaysLeft = def.Days;
        Changed?.Invoke();
        return true;
    }

    internal void EndDay()
    {
        if (Current is null) return;
        if (--DaysLeft > 0)
        {
            Changed?.Invoke();
            return;
        }

        ResearchDef done = Current;
        _done.Add(done.Id);
        Current = null;
        Finished?.Invoke(done);
        Changed?.Invoke();
    }

    internal void Restore(IEnumerable<string> done, string? current, int daysLeft)
    {
        _done.Clear();
        foreach (string id in done)
            if (ResearchDef.Find(id) is not null) _done.Add(id);
        Current = current is null ? null : ResearchDef.Find(current);
        DaysLeft = Current is null ? 0 : Math.Max(1, daysLeft);
    }
}
