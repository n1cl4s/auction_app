# Test log - Hadi

This is my test log. I mostly worked with CI/CD, the test plan and Postman tests. The group's test plan is in [TestPlan.md](TestPlan.md).

## 1. Bugs I found

| Problem | How I found it | What I did | Result |
| --- | --- | --- | --- |
| CI failed with "Lost connection to MySQL" before the tests started | CI log on PR #19 | MySQL said it was ready too early. I added a step that waits for MySQL | CI green |
| Buy now always gave `500` on `dev` | My new Postman tests (folder 07) | Buy now used old login code that another PR had removed. I fixed one line in `BuyNowEndpoints.cs` (PR #23) | 86 passed and 10 failed before the fix, 96/96 after |
| The API did not start on my old local database | Manual test after `git pull` | The `start_time` column was missing. Now the API adds it on startup (PR #39) | New test passes |
| CI checked the wrong files when it looked for docs-only PRs | Review of my PR #36 | It also counted changes on `dev`. Now it only looks at the PR (PR #41) | Docs-only PRs skip Postman |
| The release PR to `main` (#62) failed | CI log on PR #62 | Three files had an extra empty line at the end. I removed them (PR #63) | #62 green |

**What I learned:** Two PRs can be green on their own but break when both are merged. Update your branch with `dev` and run all tests before you merge.

## 2. Tests I added

### Postman

| Folder | What it tests | PR |
| --- | --- | --- |
| 07 Buy now | Buy now works, you must be logged in and you cannot buy twice | #23 |
| 08 New features | Start time, status filter and My bids | #37 |
| 08 New features | A closed auction shows in the "closed" filter (the test waits 5 seconds for the auction to end) | #37 |
| Security tests in CI | CSRF, login limits and admin access | #22 |

### xUnit

| Test | What it tests |
| --- | --- |
| `ExistingAuctionsTable_ShouldGetStartTime` | An old database without `start_time` gets the column when the API starts |

## 3. CI/CD

I made the first CI pipeline (PR #14). It builds the code and runs xUnit tests, Postman tests, CodeQL and a dependency check. Later I:

- Updated old GitHub Actions (4 warnings to 0).
- Used a random admin password in CI instead of a fixed one (PR #22).
- Made CI skip Postman when a PR only changes docs (PR #36 and #41).
- Added a table in [CI.md](CI.md) that shows what runs on PR, `dev` and `main` (PR #58).

## 4. Test plan

I wrote the test plan (PR #19) and updated it after new PRs and test runs (PR #35).

## 5. Breaking the code on purpose (15 December)

I wanted to see if my test really catches the `start_time` bug. I turned off the `start_time` line in `Database/DatabaseMigrator.cs` and ran the test again. I did not change the test.

| Run | Code | Result |
| --- | --- | --- |
| 1 | Normal code | Passed |
| 2 | `start_time` line turned off | Failed: `Unknown column 'start_time'` |
| 3 | Normal code again | Passed |

The test failed for the right reason, so it will catch the bug if it comes back.

## 6. Left to do

- Merge the release PR (#62) to `main`. Then CI deploys to Render and checks `/health` and `/app`.
- Check that this works and write the result in the test plan.
