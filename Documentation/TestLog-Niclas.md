# Test log - Niclas

Test log by Niclas Carlzon for bids, buy now and auctions. The group's test plan is in [TestPlan.md](TestPlan.md).

## 1. Bugs found

"Type" says where the error was: code, test, data or environment.

| Bug | How it was found | Type | Cause and fix | Test |
| --- | --- | --- | --- | --- |
| Bid on your own auction gave `400` instead of `403` | Exploring the API | Code | All rule errors gave the same status code. The endpoint now gives `403` | `OwnBidForbiddenTest` |
| The starting price could not be set through the API | Exploring the API | Code | The field was missing. It is now required, at least 1000 kr and whole kronor | `MissingStartPriceTest`, `LowStartPriceTest`, `DecimalStartPriceTest` |
| Buying the same car twice gave `500` | Manual test in Postman | Code | The endpoint did not check if the auction was sold. It now gives `409` | `AlreadyBoughtTest` |
| More buy now errors gave `500` or were allowed, for example not logged in or after the end time | Review by a group member | Code | Checks were missing. Every case now has its own status code | `BuyNowLoginTest`, `MissingAuctionBuyNowTest`, `NoBuyNowPriceTest`, `EndedAuctionBuyNowTest` |
| A merge gave 17 build errors and 4 failed tests | Build and tests after merging `dev` | Code and test data | The conflict was solved by mixing old and new code. Lesson: run all tests right after a merge | All tests |
| The whole kronor test did not test its rule | Review of the test plan | Test | The bid was also below the starting price, so it was rejected anyway. The bid was changed to 1000.50 | `BidRequiresLoginAndWholeKronor` |
| All 11 buy now tests failed on `dev` | CI after a merge | Code | Buy now read the logged in user in the old way. Both branches were green on their own. Fixed by hadi in PR #23 | `BuyNowApiTests` |
| Four equal bids at the same time were all accepted | Test of a risk in the test plan | Code | The highest bid was read and the new bid saved without a lock. Fixed with a transaction and `SELECT ... FOR UPDATE` | `ConcurrentBidsTest` |
| An auction without a starting price accepted bids | Code coverage | Code and data | A missing price was read as 0 kr. The bid is now rejected | `BidWithoutStartPriceTest` |
| Wrong status in the filter was ignored | Code coverage | Code | Validation was missing. It now gives `400` | `InvalidStatusFilterTest` |
| Login did not work on Render, the CSRF endpoint gave `500` | Code coverage, then a request to Render | Environment | Probably HTTPS behind a proxy, the Render log was not checked. Fixed with `ASPNETCORE_FORWARDEDHEADERS_ENABLED=true` | `CsrfCookie_IsOnlySecureInProduction` tests the cookie, but not the setting in Render. Registration, login and logout were run by hand on Render afterwards and worked |
| A buy now price with decimals was accepted | Comparing the code with our rules | Code | The rule was missing. It now gives `400` | `BuyNowPriceMustBeWholeKronorTest` |
| `startTime` was `null` in the response when an auction was created | Found by Sofia | Code | The response did not include the saved time. Fixed by Sofia in PR #53 | `StartTimeIsInResponseTest` |
| The test for two buyers at the same time could be green by luck | Working through the test log, then code review of PR #54 | Test | The requests did not always collide. The test now holds both purchases until they are ready to be saved | `ConcurrentBuyNowTest` |
| Bought auctions were listed as active | Found by a group member | Code | The list only checked the end time. Bought auctions are now listed as closed | `BoughtAuctionIsClosedTest` |
| Four bid rule tests were green for the wrong reason | Going through all my tests | Test | They bid 0, 100 or 100.50 kr, which the 1000 kr rule always rejects. Bids changed to 1000 and 1000.50 kr, and `ZeroBidTest` checks the error message | `LateBidTest`, `OwnAuctionBidTest`, `OnlyIntBidTest`, `ZeroBidTest` |
| 135 tests failed at once | Running all tests | Environment | Docker did not respond, and the tests run their database in Docker. Docker was restarted | No test needed |

## 2. Intentional errors

A green test does not prove that the test works. So the code was changed on purpose, the test should turn red, and then the code was changed back.

| What was changed | Test that turned red |
| --- | --- |
| Moved the end time by one minute | `BidBeforeEndTimeTest` |
| A raise of exactly 1000 kr was rejected | `MinRaiseOkTest` |
| Ignored the highest bid | `LowRaiseApiTest` |
| A first bid equal to the starting price was rejected | `StartPriceOkTest` |
| A starting price of exactly 1000 kr was rejected | `StartPriceOkApiTest` |
| Removed the whole kronor rule | `BidRequiresLoginAndWholeKronor` |
| Hid ended auctions in my bids | `MyBidsEndedTest` |
| Listed an auction once per bid | `MyBidsOnlyOnceTest` |
| Removed the login check in my bids | `MyBidsLoginTest` |
| The lowest bid wins | `HighestBidderWinsTest` |
| The seller wins if there are no bids | `NoBidsNoWinnerTest` |
| Reversed the bid history | `BidHistoryOrderTest` |
| A single bid does not win | `OneBidWinsTest` |
| Removed the check for a missing auction | `BidHistoryMissingAuctionTest` |
| Sorted on id instead of end time | `AuctionListCanBeSortedByEndTime` |
| Removed the fuel filter | `AuctionListCanBeFilteredByFuelType` |
| Let users see other profiles | `ProfileOnlyForOwnUserTest` |
| Wrong status code for a duplicate email | `RegistrationRejectedTest` |
| Sorted on model year instead of mileage | `AuctionListCanBeSortedByCarDetails` |
| Wrong status code for an unknown user | `LoginRejectedTest` |
| Removed the check for a blocked user | `AdminBlockErrorsTest`, see below |
| Removed the end time rule | `LateBidTest` (before the fix above, this test stayed green) |

In the last case the test first stayed **green**. The SQL query also stopped the second block, so the status code was the same. The test now checks the error message too.

## 3. Test cases

### Run by hand in Postman

Buy the same car twice. Precondition: a seller and a buyer are registered, and there is an auction with starting price 5000 and buy now price 8000.

| Step | Expected | Actual before the fix |
| --- | --- | --- |
| Log in as the buyer | `200` | `200` |
| Buy the car | `201` | `201` |
| Buy the car again | `409` | `500` |

The automatic test `AlreadyBoughtTest` now checks that the last step gives `409`.

### Run by hand with a script against the running API

Two auctions with a buy now price are created, and one of them is bought.

| Auction | `?status=active` | `?status=closed` | Result |
| --- | --- | --- | --- |
| Bought | Not listed | Listed | As expected |
| Not bought | Listed | Not listed | As expected |

### Boundary values, run as automatic tests

| Case | Value | Expected and actual |
| --- | --- | --- |
| Raise the bid | 999 kr | `400` |
| Raise the bid | 1000 kr | `201` |
| Starting price | 999 kr | `400` |
| Starting price | 1000 kr | `201` |
| Starting price | 1000.50 kr | `400` |
| Buy now price | 8000 kr | `201` |
| Buy now price | 8000.50 kr | `400` |
| First bid, starting price 5000 | 4999 kr | `400` |
