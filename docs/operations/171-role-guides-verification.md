# Role-guide verification

`UC-INF-view-role-guides`, #171, `docs/design/INF.md`; 2026-12-01.

Build: Built for the approved default. Verify: Partial (`OI-36`; real-browser checks below).

## Assertion mapping

Test files: server [endpoints](../../tests/ReFrog.Server.Tests/Info/RoleGuideEndpointTests.cs),
[persistence](../../tests/ReFrog.Server.Tests/Info/RoleGuidePersistenceTests.cs),
[loading](../../tests/ReFrog.Server.Tests/Info/RoleGuideLoadingTests.cs), client
[page/view](../../tests/ReFrog.Client.Tests/Info/RoleGuidesPageTests.cs), and
[navigation](../../tests/ReFrog.Client.Tests/Layout/SiteNavTests.cs).

| Flow / INF test-list row | Passing assertions |
|---|---|
| Main 1: entry point | `SiteNavTests.ASignedOutVisitorSeesPublicLinksAndSignInButNoAdministration` asserts the public `/participate` link; the page declares that route |
| Main 2–3: role choices / default | `DefaultDonorAndEveryRoleRenderStepsRulesAndFaqsWithoutNavigation` asserts three labelled radio choices, Donor first, and selected state; `DefaultsToDonorAndFiltersEveryRoleToTheActiveEvent` asserts omitted-role default and each role's persisted ACTIVE-event content |
| Main 4: steps, rules, FAQs | The same page and endpoint tests assert each section; `ReviewedLoadingScriptCreatesThreeGuidesAndPreservesExistingCopy` executes the reviewed source-content script, then reads all three guides through HTTP; `GuideTextIsEncoded` asserts no injected elements |
| Extension 4a / tab switch | The main page test changes each role, checks response content and request role, and asserts navigation URI unchanged |
| Empty | `EmptyResultsDistinguishOffSeasonFromMissingGuide` covers NONE, PLANNED, CLOSED, ARCHIVED and ACTIVE-with-no-guide; `DistinctEmptyMessagesLeaveAllRoleChoicesAvailable` checks both approved messages and continued role switching |
| Validation | `InvalidRolesReturnFieldErrorsBeforeTheStoreIsRead` covers empty, ALL, lowercase, unknown and repeated roles; asserts 400, shared envelope/category/code and `role` field with a store that would throw if reached |
| Failure | `StoreOrContentFailureReturnsSafeSharedUnexpectedError` checks safe shared 500 and safe correlated diagnostics for store / malformed-content failures; `FailedLoadAndRetryKeepTheSelectedRole` covers network, timeout, HTTP 500, invalid JSON, malformed envelope, missing response fields and malformed guide shape, then successful retry of the same role |
| Race | `LateSuccessOrFailureCannotReplaceLatestGuide` covers late success/failure and switch-away-and-back; `OlderReplyCannotClearTheCurrentLoadingState` checks pending state; `LoadingAndLateRepliesPreserveTheSelectedRoleOnTheRenderedPage` checks rendered loading and selection |
| Persistence | `DatabaseRejectsInvalidGuides`: duplicate event/role, unknown/lowercase/padded role, nonexistent event, non-array steps and invalid FAQ JSON. Loading-script test applies migrations, loads all roles, reruns without overwriting edited copy and checks HTTP deserialization |
| Public access | `AnonymousAccessOverridesFallbackAuthorization` includes a refused control route; `RestrictedAccountCanStillReadPublicGuides` signs in a synthetic restricted account and asserts 200 |
| Responsive / accessibility | Automated: labelled fieldset/legend, native radio selected state, loading/alert regions, encoded content, native FAQ disclosure markup. Actual keyboard, disclosure interaction, screen reader and 320px visual checks are not verified |

## Execution

- Full Release `dotnet test ReFrog.slnx`: **341 server + 241 client passed**, zero failed or skipped; disposable SQL Server 2022 and local Mailpit. Test hosts use Testing environment and disable the Windows EventLog provider for local execution.
- Targeted role-guide server: **23 passed**; targeted client/navigation: **30 passed**.
- `node --test tests/ReFrog.Client.Tests/Info/pwa-install.test.mjs`: **25 passed**.
- `dotnet format whitespace`, `style`, `analyzers`, each with `--verify-no-changes --no-restore`: passed.
- CSS stylelint: passed. New stylesheet passes default Prettier. Full default Prettier flags 17 unchanged CRLF files in this Windows checkout; full `--end-of-line auto` check passes. No unrelated CSS changes made.
- INF migrations also applied successfully to a separate disposable preview database. Browser automation returned “browser access host is unavailable”; no screenshot or real-browser visual/keyboard evidence is claimed.

## Crosscutting review and remaining evidence

Architecture §8.1: existing anonymous INF group; guidance grants no participation access.
§8.2.1/3/5: shared errors, server role validation, safe retry and separate empty states.
§8.2.2: no timestamps, schedules or clock-dependent behavior added.
§8.2.4: existing stack/test packages, formatter/linter; no application dependencies added.
§8.2.6/7: no credentials in source; guide failures log type, numeric code, application
method names and trace id, never exception messages or guide content.
§8.2.8: no request writes; INF store owns SQL access; loading is transactional.
§8.2.9: no audit subsystem or new admin operation.
§8.2.10: accepted/rejected inputs, SQL constraints and failures exercised with synthetic data.

`OI-36` still needs client-approved etiquette, check-in, detailed duties and operational
communication instructions. The source-content default does not complete those parts of
the main flow. Real-browser responsive/accessibility checks remain unverified. Existing
shared-handler diagnostic limitations are an observability follow-up, not changed here.
Request a fresh-context review naming `UC-INF-view-role-guides` and all nine role-guide
rows in INF.md before the teammate review; no independent agent review is claimed.
