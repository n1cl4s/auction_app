# Auction rules

The rules are in the code in [AuctionEndpoints.cs](../Endpoints/AuctionEndpoints.cs), [BidRules.cs](../Rules/BidRules.cs) and [BuyNowEndpoints.cs](../Endpoints/BuyNowEndpoints.cs).

## Create an auction

- You must be logged in, and you become the seller.
- The auction must have a name (1–200 characters) and an end time in the future.
- The starting price must be at least 1000 kr and in whole kronor.
- The buy now price is not needed, but if there is one it must be higher than the starting price and in whole kronor.
- The start time (`startTime`) is optional. It must be before the end time. If you leave it out, the auction starts right away.
- An auction with a start time in the future is `upcoming`. Nobody can bid on it or buy it until it has started.

## Place a bid

- You must be logged in.
- You cannot bid on your own auction.
- You cannot bid when the auction has ended.
- You cannot bid on an auction that has not started. You get `400`.
- A bid placed exactly at the end time is too late.
- Two bids of the same amount are not allowed, because a new bid must be 1000 kr higher. The first one saved wins.
- If several people bid at the same time, the bids are checked one at a time. Only one of the same amount is accepted, the others get `400`.
- The bid must be in whole kronor and more than 0.
- The maximum bid is 9,999,999,999 kr, the largest whole-kronor value that fits the bid database column.
- The first bid must be at least as big as the starting price.
- Every new bid must be at least 1000 kr higher than the highest bid.
- You cannot bid when the auction has been bought with buy now.

## Buy now

- You must be logged in.
- You cannot buy your own auction.
- The auction must have a buy now price.
- You cannot buy an auction that has not started. You get `400`.
- You cannot buy when the auction has ended.
- Buy now closes when the highest bid is the same as or higher than the buy now price.
- An auction can only be bought once. If two people buy at the same time, one gets the car and the other gets `409 Conflict`.

## Result

- An auction is ongoing until its end time, or until someone buys it with buy now.
- The highest bid is the current price. When the auction has ended, the highest bidder wins.
- If the auction was bought with buy now, the buyer wins.
- If nobody has bid, there is no winner.
- If there is only one bid, that bidder wins.

All times are saved in UTC. Send `endTime` like this: `2030-01-01T12:00:00Z`.
