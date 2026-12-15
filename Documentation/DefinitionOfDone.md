# Definition of Done

The Definition of Done (DoD) establishes a shared quality standard
for the MalmoCodeLab Auction API.

A task is considered done when all applicable criteria are fulfilled.
Criteria that do not apply should be identified and justified when
necessary.

## 1. Requirements and functionality

- [ ] All acceptance criteria are fulfilled.
- [ ] Relevant requirements and auction rules are documented
      before implementation.
- [ ] Expected behavior, boundary values and edge cases are defined.
- [ ] The implementation meets the documented requirements.
- [ ] Existing functionality is not negatively affected.

## 2. Test-driven development (TDD)

- [ ] New functionality is developed using Red, Green, Refactor.
- [ ] Relevant tests are written before implementation.
- [ ] Tests are verified to fail for the expected reason.
- [ ] Implementation makes the tests pass.
- [ ] Code and tests are refactored where necessary.
- [ ] Existing tests remain green after refactoring.

## 3. Automated testing

- [ ] Unit tests cover relevant business rules and validation.
- [ ] Test doubles are used where appropriate to isolate dependencies.
- [ ] Integration tests verify interactions between system components.
- [ ] Database tests use isolated and resettable test data.
- [ ] API tests verify responses, status codes and data effects.
- [ ] Valid and invalid scenarios are tested.
- [ ] Relevant boundary values and equivalence classes are covered.
- [ ] Regression tests are added when fixing defects.
- [ ] Failed tests are investigated and their causes identified.

## 4. Manual and exploratory testing

- [ ] Relevant manual and exploratory testing is performed.
- [ ] Significant observations and deviations are documented.
- [ ] Test cases include prerequisites, test data, steps,
      expected results and actual results.
- [ ] Suitable manual test cases are identified for automation.
- [ ] Relevant test results are documented.

## 5. Code quality

- [ ] Code follows the team's coding and formatting conventions.
- [ ] Code follows the existing application architecture.
- [ ] Code is readable and maintainable.
- [ ] Unnecessary code and debug statements are removed.
- [ ] No unrelated changes are included.

## 6. Security

- [ ] Input validation and error handling are verified.
- [ ] Authentication and authorization are verified where applicable.
- [ ] CSRF and session protection are verified where applicable.
- [ ] Allowed and denied access scenarios are tested.
- [ ] Database queries use parameterized SQL.
- [ ] Secrets and sensitive information are not committed or exposed.
- [ ] Database migrations preserve existing data where applicable.
- [ ] Relevant security risks are documented.

## 7. Parity testing and AI-assisted development

- [ ] Requirements, source code, tests and documentation are consistent.
- [ ] Changes are reflected in all affected sources.
- [ ] Identified inconsistencies are investigated against requirements.
- [ ] AI-generated code and tests are reviewed and verified.
- [ ] Contributors understand and can explain their changes.
- [ ] Passing tests are not treated as the only evidence of correctness.

## 8. Continuous integration

- [ ] The application builds successfully.
- [ ] All applicable xUnit tests pass.
- [ ] All applicable Postman API tests pass through Newman.
- [ ] Static analysis (CodeQL) passes.
- [ ] The dependency gate passes according to the project's
      High and Critical vulnerability policy.
- [ ] Test results are available for review.
- [ ] All applicable CI checks pass before merging.

Postman tests are skipped for documentation-only pull requests.
Deployment is only triggered by pushes to main after successful checks.

See [CI pipeline](CI.md) for further details.

## 9. Documentation

- [ ] Relevant requirements and auction rules are updated.
- [ ] The test plan is updated where applicable.
- [ ] Manual test scripts and test results are documented.
- [ ] API documentation and Postman collections reflect API changes.
- [ ] Known limitations, deviations and remaining risks are documented.
- [ ] Documentation accurately reflects the implementation.

## 10. Code review and integration

- [ ] Changes are committed with clear commit messages.
- [ ] Individual contributions are traceable in Git.
- [ ] The branch includes the latest changes from dev.
- [ ] A pull request is created and reviewed.
- [ ] Required approvals are received.
- [ ] Required review changes are resolved.
- [ ] The changes are merged into dev.

## 11. Task completion

- [ ] All applicable Definition of Done criteria are fulfilled.
- [ ] The Trello task is updated and moved to Done.

## Project release criteria

In addition to the task-level criteria, the following requirements
must be fulfilled before the project is considered ready for delivery.

- [ ] All required API functionality is verified.
- [ ] Auction rules and relevant edge cases are documented.
- [ ] At least one deliberate defect demonstrates that a relevant
      automated test detects incorrect behavior.
- [ ] A concrete example of parity testing is documented.
- [ ] Verification of AI-generated code or tests is demonstrated.
- [ ] At least one security risk or finding and a proposed mitigation
      are documented.
- [ ] The complete CI/CD pipeline passes.
- [ ] The API is successfully deployed to Render.
- [ ] The deployed API is verified.
- [ ] The README contains setup and testing instructions,
      including test database preparation and the deployed API URL.
- [ ] Work distribution and individual contributions are documented.
- [ ] Known limitations and remaining risks are documented.
- [ ] A specific repository version is identified for submission.

## Related documentation

- [Project README](../README.md)
- [CI pipeline](CI.md)
- [System design](Design.md)
- [Test plan](TestPlan.md)
- [Manual testing](ManualTesting.md)
- [Automated tests](Test.md)
- [Database testing](DatabaseTest.md)
- [Security documentation](Security.md)
- [Postman tests](../postman/README.md)
