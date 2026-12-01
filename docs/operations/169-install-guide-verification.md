# Installation guide verification

`UC-INF-view-install-guide`, issue #169, PR #170. Evidence collected December 1, 2026, against `c8649c9` plus the review fixes in this PR. Source hashes and retained test-result counters are in [test-summary.json](evidence/169-install-guide/test-summary.json).

## Automated results

| Suite | Passed | Failed | Skipped |
|---|---:|---:|---:|
| Client, including 20 installation-guide rendered cases | 199 | 0 | 0 |
| Server, including SQL and Mailpit integration | 318 | 0 | 0 |
| Browser installation adapter | 25 | 0 | 0 |

The full .NET run used a fresh source snapshot in the existing Linux .NET SDK 10 image, a separate disposable SQL Server 2022 container, and the existing local Mailpit v1.33.1 service. `REFROG_TEST_SQL`, `MAILPIT_SMTP_HOST`, and `MAILPIT_SMTP_PORT` were supplied only to the test process. No production database or real email delivery was used. The generated test databases belong to the fixtures; the disposable SQL container was stopped afterward. The Windows test loader was blocked by Application Control, so the documented container testing approach was used without changing Windows security settings.

The .NET command inside the runner was:

```text
dotnet test ReFrog.slnx --configuration Release --verbosity quiet --logger "trx;LogFilePrefix=sql-mailpit" --results-directory /evidence -- MSTest.Parallelize.Workers=2
```

The retained server TRX explicitly reports `SendsMessageToMailpitWhenConfigured` passed. That test asserts SMTP acceptance by local Mailpit; it does not claim delivery to an external mailbox. The previously skipped 246 SQL cases and one Mailpit case executed in this run.

The browser-adapter command was:

```text
node --test tests/ReFrog.Client.Tests/Info/pwa-install.test.mjs
```

## Observed Windows browser checks

The local Release client ran at `http://localhost:5179/get-app` in Microsoft Edge on Windows. These observations establish local browser behavior, not a production deployment or iOS behavior.

| Check | Observed result |
|---|---|
| Initial public page | Guide rendered without sign-in; Windows was selected and the native action was available. |
| Platform selection | Selecting iOS changed the numbered steps to Safari/Share/Add to Home Screen and removed the current-device native action; switching back restored Windows guidance. |
| Native prompt cancellation | Install App opened Edge's actual install dialog. Not now produced cancellation feedback without claiming installation. A fresh prompt remained available. |
| Native prompt acceptance / standalone | With the user's explicit approval, installation completed and opened a separate ReFrog app window. The guide displayed the installed notice and management tips with no install action. |
| Keyboard platform controls | Tab moved focus between selectors; Space and Enter changed the selected guidance. A visible focus ring was observed. |
| Keyboard FAQ controls | Click, Space, and Enter expanded/collapsed an answer; Tab moved to the next question with a visible focus ring. FAQ remained usable in the installed window. |
| 320 CSS pixels | Edge responsive mode was set to 320 × 740. Header links, selector buttons, instructions, and FAQ wrapped without visible clipping in the full-page capture. |
| Desktop | Edge responsive mode was set to 1440 × 900; the full-page capture showed the centered guide and FAQ without visible clipping. |

Screenshots were downloaded using Edge DevTools' full-page capture and inspected. They use a device pixel ratio of 2: image width is 640 pixels for the 320 CSS-pixel viewport, and 2880 for the 1440 CSS-pixel viewport. They contain only the page, excluding personal browser chrome. [320px capture](evidence/169-install-guide/guide-320px.png) · [1440px capture](evidence/169-install-guide/guide-1440px.png).

## Fresh-context review and corrections

A separate read-only reviewer checked the main flow, every extension, and the full installation test list in `INF.md`. It found an older prompt result could overwrite a newer browser snapshot, and that the traceability row's columns were shifted. The component now reads the current browser snapshot after a nonaccepted prompt completes. `FinishingAnEarlierPromptPreservesANewerAvailablePrompt` covers dismissal and failure; both cases passed in the full client run. The table alignment is corrected. Re-review found no further actionable code defects; the reviewer did not independently execute the live browser steps or the .NET suite.

The shared CI job name is restored to `Web Assets (CSS)`, preserving the existing required-check contract while retaining the adapter test step. Its previous renamed job completed successfully but left the required original name waiting on GitHub.

## Still pending

- Real iPhone/iPad Safari installation and standalone launch. The user has a device available but no reachable HTTPS test URL for this branch yet. Device emulation and selecting the iOS instructions do not establish this behavior.
- Screen-reader announcements, including selector pressed state, updated guidance, FAQ expanded/collapsed state, and cancellation/installed feedback. Accessible markup and keyboard operation alone do not establish spoken output or complete WCAG conformance.
- Approved ReFrog app icons. The user confirmed none are available; existing template artwork remains a release limitation under `UI-branding`.
- Deployment-specific installation behavior on the team's eventual HTTPS host. Localhost installation does not establish hosting or production readiness.

Traceability remains **Built / Partial**.

For the remaining device check, open the branch's HTTPS test URL in Safari, follow its iOS instructions, add it to the home screen, launch the icon, and confirm the installed notice and usable FAQ. Record the device, OS/browser version, URL/revision, and observed result. With VoiceOver or the team's usual screen reader, check the announced selector state, instruction updates, FAQ state, and feedback. Have the branding owner supply and approve the icon files before replacing the placeholders.
