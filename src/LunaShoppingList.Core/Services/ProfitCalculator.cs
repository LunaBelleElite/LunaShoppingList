namespace LunaShoppingList.Core;

/// <summary>One finished item's sale. Money fields are 0 when <see cref="NoListings"/>.</summary>
/// <param name="ItemId">Item row id.</param>
/// <param name="Quantity">Units sold (merged over duplicate finals).</param>
/// <param name="Hq">Quality that was priced: true only if HQ was asked for and the item can be made HQ.</param>
/// <param name="NoListings">True when no listing of the needed quality exists.</param>
/// <param name="UnitPrice">Lowest listing price minus 1 gil, never below 0.</param>
/// <param name="Revenue">Quantity times unit price.</param>
/// <param name="Tax">Market tax on the revenue, rounded up.</param>
/// <param name="RevenueAfterTax">Revenue minus tax.</param>
public record ProfitRow(uint ItemId, int Quantity, bool Hq, bool NoListings, long UnitPrice, long Revenue, long Tax, long RevenueAfterTax);

/// <summary>Profit of the finished items. Totals are null when any item has no listings.</summary>
/// <param name="Rows">One row per distinct finished item, ordered by item id.</param>
/// <param name="Unpriced">Item ids with no listing of the needed quality, ascending.</param>
/// <param name="Revenue">Sum of row revenue, or null when unavailable.</param>
/// <param name="RevenueAfterTax">Sum of row after-tax revenue, or null when unavailable.</param>
/// <param name="ProfitBeforeTax">Revenue minus the plan cost plus the buyer's 5% purchase tax, or null when unavailable. Before the seller's tax only. May be negative.</param>
/// <param name="ProfitAfterTax">After-tax revenue minus the plan cost plus the buyer's 5% purchase tax, or null when unavailable. May be negative.</param>
public record ProfitResult(IReadOnlyList<ProfitRow> Rows, IReadOnlyList<uint> Unpriced, long? Revenue, long? RevenueAfterTax, long? ProfitBeforeTax, long? ProfitAfterTax)
{
    /// <summary>True when every finished item was priced.</summary>
    public bool TotalsAvailable => Unpriced.Count == 0;
}

/// <summary>Profit from selling the finished items of a crafting list on one world.</summary>
public static class ProfitCalculator
{
    /// <summary>
    /// Prices each finished item as quantity times (lowest listing price of the needed quality minus 1 gil, never below 0). All units
    /// are assumed sold; stack depth is not walked. <paramref name="listings"/> must already be the selling world's listings.
    /// Quality: only listings whose Hq equals the needed quality count, with no fallback to the other quality. The needed quality is
    /// <paramref name="hq"/>, except an item for which <paramref name="canBeHq"/> is false, which always uses NQ listings.
    /// Tax rule: 5% market tax, tax = ceil(revenue * 5 / 100) in integer math, rounded up so profit is never overstated; after-tax
    /// revenue is revenue minus tax, per item row. Finals with the same item id are merged (quantities summed); quantities of 0 or
    /// less are ignored. If any item has no listing of the needed quality the totals are null (not partial) and
    /// <see cref="ProfitResult.Unpriced"/> names those items. Both profit figures subtract <paramref name="planCost"/> plus the buyer's
    /// 5% purchase tax on it, purchaseTax = (planCost * 5 + 99) / 100 in integer math, rounded up so profit is never overstated, and
    /// may be negative. "Before tax" means before the seller's tax only.
    /// </summary>
    public static ProfitResult Compute(IReadOnlyList<Requirement> finals, IReadOnlyList<ItemListings> listings, bool hq, Func<uint, bool> canBeHq, long planCost)
    {
        ArgumentNullException.ThrowIfNull(finals);
        ArgumentNullException.ThrowIfNull(listings);
        ArgumentNullException.ThrowIfNull(canBeHq);

        var quantities = new SortedDictionary<uint, long>();
        foreach (var f in finals)
        {
            if (f.Quantity <= 0) continue;
            quantities[f.ItemId] = quantities.GetValueOrDefault(f.ItemId) + f.Quantity;
        }

        var rows = new List<ProfitRow>();
        var unpriced = new List<uint>();
        long revenue = 0, afterTax = 0;
        foreach (var (itemId, qty) in quantities)
        {
            var wantHq = hq && canBeHq(itemId);
            int? lowest = null;
            foreach (var entry in listings)
            {
                if (entry.ItemId != itemId) continue;
                foreach (var l in entry.Listings)
                    if (l.Hq == wantHq && (lowest is null || l.PricePerUnit < lowest)) lowest = l.PricePerUnit;
            }

            if (lowest is null)
            {
                unpriced.Add(itemId);
                rows.Add(new ProfitRow(itemId, checked((int)qty), wantHq, true, 0, 0, 0, 0));
                continue;
            }

            long unit = Math.Max(0, (long)lowest.Value - 1);
            long rowRevenue = qty * unit;
            long tax = (rowRevenue * 5 + 99) / 100;
            rows.Add(new ProfitRow(itemId, checked((int)qty), wantHq, false, unit, rowRevenue, tax, rowRevenue - tax));
            revenue += rowRevenue;
            afterTax += rowRevenue - tax;
        }

        if (unpriced.Count > 0) return new ProfitResult(rows, unpriced, null, null, null, null);
        long purchaseTax = (planCost * 5 + 99) / 100;
        long totalCost = planCost + purchaseTax;
        return new ProfitResult(rows, unpriced, revenue, afterTax, revenue - totalCost, afterTax - totalCost);
    }
}
