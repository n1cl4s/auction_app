namespace SimpleAuctions.Rules;

public static class BidRules
{
    // Largest whole-kronor amount representable by the DECIMAL(12,2) bids column.
    private const decimal MaximumBidAmount = 9_999_999_999m;

    public static string? Validate(decimal amount, DateTimeOffset endTime, DateTimeOffset now, int sellerId, int buyerId, decimal? highestBid = null, decimal startPrice = 0)
    {
        if (highestBid is null && amount < startPrice)
        return "First bid must be at least the start price.";

        if (sellerId == buyerId)
        return "You cannot bid on your own auction.";

        if (now >= endTime)
        return "Auction has ended";

        string? amountError = ValidateAmount(amount);
        if (amountError is not null)
            return amountError;

        if (amount < (highestBid ?? 0) + 1000)
            return "Bid must be at least 1000 kr higher than the highest bid.";
            
        return null;
    }

    
    // Rules for the amount itself, no matter what others have bid
    private static string? ValidateAmount(decimal amount)
    {
        if (decimal.Truncate(amount) != amount)
            return "Amount must be in whole kronor";

        if (amount <= 0)
            return "Amount must be greater than zero.";

        if (amount > MaximumBidAmount)
            return "Bid amount cannot exceed 9999999999 kronor.";

        return null;
    }
}
