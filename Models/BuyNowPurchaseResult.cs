namespace SimpleAuctions.Models;

public enum BuyNowPurchaseFailure
{
    AuctionNotFound,
    OwnAuction,
    MissingBuyNowPrice,
    AuctionNotStarted,
    AuctionEnded,
    BidAtOrAboveBuyNowPrice,
    AlreadySold
}

public sealed record BuyNowPurchaseResult(
    BuyNowPurchase? Purchase,
    BuyNowPurchaseFailure? Failure);
