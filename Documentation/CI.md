# CI pipeline

Our pipeline is in [.github/workflows/ci.yml](../.github/workflows/ci.yml). It runs with GitHub Actions on every pull request and every push to `dev` and `main`.

## What it does

The pipeline has 3 jobs that check the code, and 1 job that deploys it:

| Job | What it does |
| --- | --- |
| **Build and xUnit tests** | Checks changed lines for whitespace errors, verifies formatting in changed C# files, builds the app, runs the dependency gate and all xUnit tests (unit, integration and API tests). Testcontainers starts its own MySQL. |
| **API, Postman and Python UI tests** | Starts MySQL and the API, runs the Python prototype regression tests, then runs the main API collection and security folders with Newman. Runs after the first job is green. |
| **Static analysis (CodeQL)** | GitHub's CodeQL checks the C# code for bugs and security problems. |
| **Deploy** | Deploys the API to Render. Only runs on a push to `main`, after the other 3 jobs are green. On pull requests and `dev` it is skipped. |

For documentation-only pull requests, the Postman job is skipped; build, xUnit tests and CodeQL still run. Pushes to `dev` and `main` run all 3 check jobs.

If one job fails, the PR gets a red cross and should not be merged.

## When each job runs

Our flow is feature branch → PR to `dev` → `dev` → PR to `main` → `main`. This table shows which jobs run at each step.

| Job | PR to `dev` | Push to `dev` (after merge) | PR `dev` → `main` | Push to `main` (after merge) |
| --- | --- | --- | --- | --- |
| Whitespace and C# formatting | ✓ | ✓ | ✓ | ✓ |
| Build and xUnit tests (unit, integration, API) | ✓ | ✓ | ✓ | ✓ |
| Dependency gate | ✓ | ✓ | ✓ | ✓ |
| Postman tests against a test database | ✓ (skipped for docs-only) | ✓ | ✓ (skipped for docs-only) | ✓ |
| CodeQL | ✓ | ✓ | ✓ | ✓ |
| Deploy to Render (production) | — | — | — | ✓ |
| Smoke test (`/health` and the website under `/app`) | — | — | — | ✓ after deploy |

What we want to know at each step:

- **PR to `dev`:** can the change be merged? GitHub runs a pull request on a test merge with `dev`, so we test the result of the merge, not only the branch.
- **Push to `dev`:** do all merged changes work together on `dev`?
- **PR `dev` → `main`:** is this version ready to release?
- **Push to `main`:** is the published API reachable and does it answer?

We run all checks on every step, not only where they are needed. The project is small and a full run takes a few minutes, so the extra safety is worth it.

We do not have a separate test environment. We deploy straight to production from `main`. Render builds the release from the [Dockerfile](../Dockerfile) for the commit on `main`. The deploy job then runs the smoke test: `/health` must return `200`, and the website at `/app` and its files must load.

## Dependency gate

Rule: **the pipeline stops if any package (direct or transitive) has a known vulnerability with severity High or Critical.**

It uses `dotnet list package --vulnerable --include-transitive`. Low and Moderate are shown in the log but do not stop the pipeline.

## Test results

Test results are saved as artifacts on every run:

- `xunit-test-results`: the `.trx` file from `dotnet test`
- `postman-test-results`: the JUnit reports from Newman, API log, Python prototype log and Python test output

You find them under **Actions → the run → Artifacts**. CodeQL findings are under **Security and quality → Code scanning**.

## Run the workflow locally

From Git Bash, macOS or Linux, install .NET 10, Docker, Node.js, Python 3, Newman (`npm install -g newman`), OpenSSL and curl. Start Docker, then run:

```bash
bash scripts/local-workflow.sh
```

The optional argument selects the Git base ref for the whitespace and changed-file formatting checks; it defaults to `origin/dev`. For example, use `bash scripts/local-workflow.sh origin/main` when reviewing changes against `main`. Fetch the base ref first if needed.

The script builds, checks dependencies, runs xUnit with coverage, publishes the API locally and runs the main and security Newman collections and the Python prototype tests. GitHub Actions runs the Python prototype tests in the API/Postman job against the same temporary MySQL and API. It uses a temporary MySQL container and dynamically allocated local API and prototype ports, then stops the processes and container even if a check fails. Results, the raw coverage XML and the API and prototype logs are saved under `TestResults/`. If ReportGenerator is installed, an HTML coverage report is also generated there.

To reuse already restored .NET dependencies, run `LOCAL_WORKFLOW_NO_RESTORE=1 bash scripts/local-workflow.sh`.

The security collections include the same 61-second rate-limit pauses as CI. Coverage measures the .NET tests, not the Python prototype. Browser exploration remains manual. The script does **not** run GitHub's CodeQL job or deploy to Render; GitHub Actions remains the authoritative full pipeline.

## Secrets

The 3 check jobs do not need any secrets. The deploy job needs the secrets `RENDER_DEPLOY_HOOK_URL` and `RENDER_API_KEY`, and the variables `RENDER_SERVICE_ID` and `API_HEALTH_URL`, in the GitHub settings. The MySQL databases in CI only live while the job runs, and they use throwaway test passwords. Real passwords must never be in the code. Locally we use `dotnet user-secrets`.

## How to check a PR

1. Open the PR and click the **Checks** tab.
2. All applicable jobs should have a green check. The Postman job is skipped for documentation-only PRs.
3. If something is red, click the job to read the log, or download the artifacts.

The root `.editorconfig` sets shared indentation and whitespace conventions for editors. CI runs `git diff --check` and verifies `dotnet format` whitespace for C# files changed in the PR or push. It skips the formatter check when no C# files changed. To check locally, run `git diff --check` before staging changes or `git diff --cached --check` after staging. To verify a changed C# file's formatting, run `dotnet format whitespace SimpleAuctions.slnx --verify-no-changes --no-restore --include <path-to-file.cs>`. The formatter also checks line endings, so Windows checkouts configured to convert LF to CRLF may report differences that do not occur on the Linux CI runner.

## Deployment

The API runs on Render: <https://auction-app-wdol.onrender.com>. Render builds it from the [Dockerfile](../Dockerfile).

The deploy job uses [deploy.yml](../.github/workflows/deploy.yml). It tells Render to deploy the commit, waits until the new version is live and then checks that the health endpoint returns `200`.
