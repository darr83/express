using System;
using System.Collections.Generic;
using SupermarketTycoon.Core.Products;

namespace SupermarketTycoon.Core.Customers;

public enum CustomerType
{
    BargainHunter,
    WeeklyShopper,
    Convenience,
    Premium,
    BrandLoyal,
    BudgetFamily,
    Impulse,
    Elderly,
    Student,
}

/// <summary>How one kind of customer shops. All money is in pence, time in game minutes.</summary>
public sealed record CustomerProfile
{
    public required CustomerType Type { get; init; }
    public required string Name { get; init; }

    /// <summary>Share of all visitors, relative to the other types.</summary>
    public required double Share { get; init; }

    public required int MinItems { get; init; }
    public required int MaxItems { get; init; }
    public required int MinBudgetPence { get; init; }
    public required int MaxBudgetPence { get; init; }

    /// <summary>How strongly a price above the recommended price puts them off (0 = not at all).</summary>
    public required double PriceSensitivity { get; init; }

    /// <summary>The most they will pay over the recommended price, as a fraction (0.15 = 15% over).</summary>
    public required double MaxOverRrp { get; init; }

    /// <summary>How much product quality matters to them, 0 to 1.</summary>
    public required double QualityPreference { get; init; }

    /// <summary>Liking for each <see cref="BrandTier"/>: budget, standard, premium, branded.</summary>
    public required double[] TierWeights { get; init; }

    /// <summary>Chance of picking up something unplanned at each stop.</summary>
    public required double ImpulseChance { get; init; }

    /// <summary>Walking speed in metres per game minute.</summary>
    public required double Speed { get; init; }

    /// <summary>Game minutes they will stand in a queue before giving up.</summary>
    public required double Patience { get; init; }

    /// <summary>Most units of one product they take.</summary>
    public required int MaxQuantity { get; init; }

    /// <summary>The nine kinds of customer in the specification.</summary>
    public static readonly IReadOnlyList<CustomerProfile> All = new[]
    {
        new CustomerProfile
        {
            Type = CustomerType.BargainHunter, Name = "Bargain hunter", Share = 1.2, MinItems = 4, MaxItems = 12,
            MinBudgetPence = 800, MaxBudgetPence = 2500, PriceSensitivity = 1.0, MaxOverRrp = 0.02, QualityPreference = 0.2,
            TierWeights = new[] { 2.2, 0.9, 0.1, 0.5 }, ImpulseChance = 0.05, Speed = 1.35, Patience = 14, MaxQuantity = 3,
        },
        new CustomerProfile
        {
            Type = CustomerType.WeeklyShopper, Name = "Weekly shopper", Share = 1.6, MinItems = 14, MaxItems = 30,
            MinBudgetPence = 4500, MaxBudgetPence = 11000, PriceSensitivity = 0.5, MaxOverRrp = 0.12, QualityPreference = 0.5,
            TierWeights = new[] { 0.8, 1.4, 0.6, 1.2 }, ImpulseChance = 0.10, Speed = 1.2, Patience = 18, MaxQuantity = 4,
        },
        new CustomerProfile
        {
            Type = CustomerType.Convenience, Name = "Convenience shopper", Share = 2.0, MinItems = 1, MaxItems = 5,
            MinBudgetPence = 500, MaxBudgetPence = 2000, PriceSensitivity = 0.25, MaxOverRrp = 0.25, QualityPreference = 0.4,
            TierWeights = new[] { 0.7, 1.2, 0.7, 1.4 }, ImpulseChance = 0.12, Speed = 1.5, Patience = 8, MaxQuantity = 2,
        },
        new CustomerProfile
        {
            Type = CustomerType.Premium, Name = "Premium shopper", Share = 0.7, MinItems = 5, MaxItems = 16,
            MinBudgetPence = 4000, MaxBudgetPence = 14000, PriceSensitivity = 0.1, MaxOverRrp = 0.35, QualityPreference = 1.0,
            TierWeights = new[] { 0.05, 0.6, 2.4, 1.3 }, ImpulseChance = 0.15, Speed = 1.2, Patience = 10, MaxQuantity = 2,
        },
        new CustomerProfile
        {
            Type = CustomerType.BrandLoyal, Name = "Brand-loyal shopper", Share = 0.9, MinItems = 5, MaxItems = 15,
            MinBudgetPence = 2500, MaxBudgetPence = 7000, PriceSensitivity = 0.3, MaxOverRrp = 0.2, QualityPreference = 0.6,
            TierWeights = new[] { 0.1, 0.4, 0.5, 3.0 }, ImpulseChance = 0.06, Speed = 1.25, Patience = 14, MaxQuantity = 3,
        },
        new CustomerProfile
        {
            Type = CustomerType.BudgetFamily, Name = "Budget family", Share = 1.1, MinItems = 12, MaxItems = 26,
            MinBudgetPence = 3000, MaxBudgetPence = 6500, PriceSensitivity = 0.9, MaxOverRrp = 0.04, QualityPreference = 0.3,
            TierWeights = new[] { 2.0, 1.1, 0.1, 0.6 }, ImpulseChance = 0.08, Speed = 1.1, Patience = 16, MaxQuantity = 5,
        },
        new CustomerProfile
        {
            Type = CustomerType.Impulse, Name = "Impulse buyer", Share = 0.8, MinItems = 2, MaxItems = 8,
            MinBudgetPence = 1500, MaxBudgetPence = 5000, PriceSensitivity = 0.2, MaxOverRrp = 0.3, QualityPreference = 0.5,
            TierWeights = new[] { 0.6, 1.0, 1.0, 1.6 }, ImpulseChance = 0.45, Speed = 1.3, Patience = 9, MaxQuantity = 2,
        },
        new CustomerProfile
        {
            Type = CustomerType.Elderly, Name = "Elderly shopper", Share = 1.0, MinItems = 4, MaxItems = 12,
            MinBudgetPence = 1200, MaxBudgetPence = 4000, PriceSensitivity = 0.6, MaxOverRrp = 0.1, QualityPreference = 0.6,
            TierWeights = new[] { 0.9, 1.4, 0.6, 1.3 }, ImpulseChance = 0.04, Speed = 0.8, Patience = 22, MaxQuantity = 2,
        },
        new CustomerProfile
        {
            Type = CustomerType.Student, Name = "Student", Share = 0.9, MinItems = 2, MaxItems = 9,
            MinBudgetPence = 500, MaxBudgetPence = 1800, PriceSensitivity = 0.85, MaxOverRrp = 0.05, QualityPreference = 0.25,
            TierWeights = new[] { 1.9, 1.0, 0.15, 0.9 }, ImpulseChance = 0.14, Speed = 1.45, Patience = 10, MaxQuantity = 2,
        },
    };

    public static CustomerProfile Pick(Random rng)
    {
        double total = 0;
        foreach (CustomerProfile p in All) total += p.Share;
        double roll = rng.NextDouble() * total;
        foreach (CustomerProfile p in All)
        {
            roll -= p.Share;
            if (roll <= 0) return p;
        }

        return All[^1];
    }
}

/// <summary>Invented names for customers (and later staff). Any likeness to a real person is chance.</summary>
public static class PersonNames
{
    private static readonly string[] First =
    {
        "Aisha", "Alfie", "Amelia", "Arjun", "Ava", "Ben", "Bethan", "Callum", "Chloe", "Connor", "Daisy", "Daniel", "Dylan", "Eilidh",
        "Elsie", "Emma", "Ethan", "Fatima", "Finn", "Freya", "George", "Grace", "Hamza", "Hannah", "Harry", "Imogen", "Isla", "Jack",
        "Jade", "James", "Jasmine", "Joe", "Kiran", "Lauren", "Leah", "Lewis", "Liam", "Lily", "Maya", "Megan", "Mohammed", "Niamh",
        "Noah", "Olivia", "Oscar", "Owen", "Poppy", "Priya", "Rhys", "Rosie", "Ruby", "Ryan", "Sam", "Sana", "Sophie", "Tariq",
        "Thomas", "Tia", "William", "Zara", "Margaret", "Derek", "Brenda", "Keith", "Doreen", "Trevor", "Sheila", "Nigel",
    };

    private static readonly string[] Last =
    {
        "Ahmed", "Allen", "Bailey", "Baker", "Begum", "Bell", "Bennett", "Brown", "Campbell", "Carter", "Clarke", "Collins", "Cooper",
        "Davies", "Dixon", "Edwards", "Ellis", "Evans", "Fletcher", "Foster", "Gill", "Graham", "Green", "Griffiths", "Hall", "Harris",
        "Hughes", "Hussain", "Jackson", "James", "Jenkins", "Johnson", "Jones", "Kaur", "Kelly", "Khan", "King", "Lewis", "Lloyd",
        "Marshall", "Mason", "McDonald", "Mitchell", "Moore", "Morgan", "Murray", "Owen", "Palmer", "Patel", "Phillips", "Powell",
        "Price", "Reid", "Roberts", "Robinson", "Shah", "Singh", "Smith", "Stewart", "Taylor", "Thomas", "Walker", "Ward", "Watson",
        "White", "Williams", "Wilson", "Wood", "Wright", "Young",
    };

    public static string Random(Random rng) => $"{First[rng.Next(First.Length)]} {Last[rng.Next(Last.Length)]}";
}
