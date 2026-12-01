# Identity Verification Design

**Project:** ReFrog
**Team:** Team 3
**Area:** `IDV`

> **Realizes:** `UC-IDV-verify-affiliation`, `FR-AUTH-affiliation-from-signin`, `FR-AUTH-verification-code`, `FR-AUTH-verification-limits`, `FR-AUTH-verification-ownership`, IDV's part of `FR-AUTH-shopping-eligibility` (the eligibility check Shopping calls)
> **Depends on:** [Authentication](AUTH.md), `BR-shopper-tcu-affiliation`, `BR-shopper-verification`, `BR-tcu-email-domain`, `BR-volunteer-role-approval`, `BR-volunteer-role-lifecycle`, `FR-AUTH-enforce-permissions`, `FR-AUTH-volunteer-lifecycle`, `FR-VAL-server-validation`, `FR-VAL-field-feedback`, `FR-VAL-preserve-input`, `FR-SAVE-confirmed-success`, `FR-SAVE-unknown-outcome`, `ROB-external-service-failure`, `SEC-affiliation-data`, `SEC-authentication-provider`, `SEC-transport-encryption`, `UI-account-profile`, `KD-tcu-it-stack`
> **See:** [Use cases](../requirements/use-cases.md#area-identity-verification-idv), [Business rules](../requirements/business-rules.md), [Specification](../requirements/software-requirements-specification.md), [Architecture of record](architectural-design.md) (§5.2 components, §8 crosscutting concepts, §9.2 `KD-tcu-it-stack`)
> **Designed against:** `d8893c1` (first draft); revised for `UC-IDV-verify-affiliation` against `main` `f781bf3`, 2026-10-30; aligned with [AUTH.md](AUTH.md) against `main` `6b0c36b`, 2026-11-16; access mapping revised for the `OI-22` team decision, 2026-11-18. AUTH.md is authoritative for every contract IDV reuses. `VOLUNTEER_ACCESS_INACTIVE` and `ACCESS_UNAVAILABLE` come from the VOL design merged in #66. Authentication code exists under `src/Backend/ReFrog.Server/Features/Authentication`; no IDV code exists yet, so every IDV class below is new. Revised against `main` `ede1859`, 2026-11-19 (issue #103), to adopt the AUTH contracts AUTH.md now names: `ITcuVerificationReader`, the shared challenge service's results, and the volunteer-access provider. Where IDV had assumed behavior that differs from built Authentication code (a retired key version, a disconnect during send), it now follows the code.

---

_**How to use this template.** Copy it to `docs/design/<area>.md`, named for the lowercase area code (`ord.md` for `UC-ORD-*`). Instructions appear in italic square brackets; leave them in place until the document is stable, because the agent reads them on every later pass. The full worked example is Project Pulse's [`not.md`](https://github.com/Washingtonwei/project-pulse/blob/main/docs/design/not.md); read it for the shape, not for the answers._

_**What this document is.** The **design-of-record** for one use case area: how the code will realize its use cases, written **before** the code and approved before anyone builds from it. It is the last document your agent reads before it writes code, so anything it leaves out, the agent invents. Your [architecture-of-record](architectural-design.md) is the map of the whole system and stops at each component's responsibility; this document goes one level down, inside one area, against real code._

_**What it is not.** A copy of your use cases. It **cites** `UC-*`, `FR-*`, and `BR-*` by identifier and never restates what the system shall do; it says only how. It is also not a transcript of the code. Once code exists, link to the files rather than describing every class, column, or getter._

_**One document per area, not per use case.** Your area gains use cases over the term. The overview, the class diagram, and the data model are **revised in place** when it does. The sequence diagrams, the API contract rows, and the test rows are **appended**, one set per use case. Never add a `## UC-…` section that repeats the whole skeleton._

_**How much to write.** Pin down what a wrong guess would break: a requirement, a business rule, a quality attribute, or the contract between two parts of your team. Leave the rest for the agent to derive while it builds: variable names, field types, exact JSON, column lengths. When you are unsure, ask which side of that line a detail falls on, not whether it is interesting._

---

## Overview

_[One paragraph: what this area does, which components of your [architecture-of-record](architectural-design.md) it lives in, and what it reads from or calls in other areas. Link the container diagram rather than redrawing it. If this design changes the architecture-of-record, say so here and list the change under "Changes to the architecture-of-record" below.]_

Identity Verification decides whether a signed-in account may shop from the persisted TCU verification and trusted current access state owned by [Authentication](AUTH.md) (`UC-IDV-verify-affiliation`, `FR-AUTH-shopping-eligibility`). Authentication owns the single purpose-aware email-code service and persisted TCU verification used by both registration and later profile verification. IDV owns the shopping-eligibility orchestration, its endpoints, and its presentation; it does not own verification-code persistence or cryptography.

## Components & classes

_[One class diagram for the whole area, and one line per class or file saying what it does and whether it is **new** or **reused**. Show only what a reader needs to see how the parts relate: classes, their key methods, their dependencies. Fields and getters belong to the code._

_**If your repository has no code for this area yet**, which is the normal case for your proving slice, list the files you expect the agent to create, with the paths your architecture-of-record's conventions give them, and mark them all new. The agent then builds into the structure you chose rather than one it improvised.]_

Every IDV file is new. Paths follow the repository layout Authentication established: `src/Backend/ReFrog.Server/Features/<Area>/` for the ASP.NET Core Application and `src/Frontend/ReFrog.Client/Features/<Area>/` for the Blazor WebAssembly front end. The `IdentityVerification` folder name follows the `Authentication` precedent.

```mermaid
classDiagram
    direction LR
    class AffiliationSection {
        <<new, Blazor component>>
        +LoadStatusAsync()
        +RequestCodeAsync(email)
        +SubmitCodeAsync(code)
    }
    class AffiliationEndpoints {
        <<new, ASP.NET Core>>
        +GetEligibility()
        +RequestCode(email, requestId)
        +VerifyCode(code)
    }
    class AffiliationService {
        <<new>>
        +StatusAsync(account, access) EligibilityStatus
        +RequestCodeAsync(account, access, email, requestId)
        +VerifyCodeAsync(account, access, code)
        +CheckShoppingEligibilityAsync() ShoppingEligibility
    }
    class ITcuVerificationReader {
        <<reused, Authentication>>
        +forAccount(accountId)
    }
    class VerificationChallengeService {
        <<reused, Authentication>>
        +request(TCU_AFFILIATION, accountId, email, requestId)
        +verify(TCU_AFFILIATION, accountId, code)
    }
    class ICurrentUser {
        <<reused, Authentication>>
        +accountId()
        +currentVolunteerAccess() ROLE_ACTIVE|NONE|RESTRICTED
    }
    class TimeProvider {
        <<reused, .NET, §8.2.2>>
    }
    AffiliationSection --> AffiliationEndpoints : JSON/HTTPS
    AffiliationEndpoints --> ICurrentUser
    AffiliationEndpoints --> AffiliationService
    AffiliationService --> ICurrentUser : for CheckShoppingEligibilityAsync
    AffiliationService --> ITcuVerificationReader
    AffiliationService --> VerificationChallengeService
    AffiliationService --> TimeProvider
```

- `src/Frontend/ReFrog.Client/Features/IdentityVerification/AffiliationSection.razor` (new): the identity section of `UI-account-profile`. It renders the status from `GET /api/v1/me/shopping-eligibility`. It shows "TCU email verified" and the "Volunteer" role as separate facts (2b1). It shows "Volunteer access inactive—administrator review required" for `RESTRICTED` (2c1), and in that state never shows "TCU email verified", so the screen a volunteer sees at step 8 cannot read as a pass (`BR-volunteer-role-lifecycle`). It shows "Unable to verify access—try again" with a retry for `503 ACCESS_UNAVAILABLE` or `503 AUTHENTICATION_UNAVAILABLE` (2d1), and the same for a network failure or any other `5xx` on the `GET`; it never shows a last-known status (§8.2.1). It never displays the verified TCU email address; the `GET` does not return it. It offers the email form and code form only when the account is not eligible and not restricted. The explanation of both qualifying paths sits beside the email form, so a shopper with neither sees why they cannot shop (5b1). Beside the email field it displays: "Please use a tcu.edu email if you are a TCU affiliate." This is guidance, not a client-side authorization check; the server remains authoritative. On `422` it names the bad field and keeps the typed email (§8.2.5). It offers resend after a rejected code (5a1), and disables resend until `resendAvailableAt`. It generates a new `requestId` (a GUID) for each explicit send and reuses it when it retries that same send after a dropped response.
- `src/Backend/ReFrog.Server/Features/IdentityVerification/AffiliationEndpoints.cs` (new): maps three endpoints, in the same style as `AuthEndpoints`. No application-wide "signed in" policy exists, and the cookie challenge would redirect, so each endpoint answers `401 AUTHENTICATION_REQUIRED` in the shared envelope when `ICurrentUser` has no account, as VOL and ADM do. Tests sign in through the real sign-in endpoint with synthetic accounts. Both `POST`s validate the antiforgery token themselves, as sign-out and `AdminShiftEndpoints` do; there is no app-wide filter ([AUTH.md](AUTH.md) "Shared challenge service contract"). The component gets the token from `GET /api/v1/auth/antiforgery`. It takes the account only from `ICurrentUser` and validates request shape, nothing else.
- `src/Backend/ReFrog.Server/Features/IdentityVerification/AffiliationService.cs` (new): applies the IDV ordering rules: current restriction first, then active volunteer access, then persisted TCU email verification. It delegates code requests and submissions to Authentication's `VerificationChallengeService` with purpose `TCU_AFFILIATION`; it does not duplicate the email-domain check, normalization, rate-limit, lifetime, attempt, or supersession rules. It maps the service's three failure results one-to-one: state unavailable to `503 ACCESS_UNAVAILABLE`, not recorded to `503 NOT_RECORDED`, and send not confirmed to `503 EMAIL_NOT_SENT`. `CheckShoppingEligibilityAsync()` is the only thing Shopping calls.
- `VerificationChallengeService` (reused, owned by Authentication): the single purpose-aware code workflow defined in [AUTH.md](AUTH.md). Authentication owns its Entity Framework Core mappings, SQL Server transactions, HMAC verification, and the shared email adapter call. IDV adds no code tables, store implementations, verifier, migration, or email-provider integration.
- `ITcuVerificationReader` (reused contract, owned by Authentication; defined in [AUTH.md](AUTH.md) Components and classes): gives the account's verified state, `verifiedAt`, and the live `TCU_AFFILIATION` challenge's `expiresAt` (IDV's `pendingCodeExpiresAt`). A failed read throws the shared unavailable exception, which IDV answers as `503 ACCESS_UNAVAILABLE`. IDV never reads the tables directly.
- `ICurrentUser` (reused contract, owned by Authentication): `accountId()` and `currentVolunteerAccess()` as defined in [AUTH.md](AUTH.md). [VOL.md](VOL.md) fixed event-scoped access for a shift. IDV has no shift and so no event, so it uses **`currentVolunteerAccess()`**, which takes no event (see Key decisions). It reads current state from the database on every call, never from role claims carried in the sign-in cookie, because `FR-AUTH-shopping-eligibility` forbids old session role claims from authorizing. It fails as unavailable rather than defaulting. Authentication's `IVolunteerAccessStateProvider` supplies it from the `Volunteer` and `VolunteerRestricted` Identity roles VOL already enforces ([AUTH.md](AUTH.md) Components and classes), giving this mapping:
  - `ROLE_ACTIVE`: the account holds the `Volunteer` role and not `VolunteerRestricted`. Annual expiry is meant to remove that role at the event's end; until Authentication builds the expiry write, an expired volunteer still reads `ROLE_ACTIVE` (Open questions).
  - `RESTRICTED`: the account holds `VolunteerRestricted`, meaning an administrator removed the role and chose to restrict the account, and has not lifted the restriction (`BR-volunteer-role-lifecycle`, `UC-ADM-remove-volunteer-access`, `UC-ADM-lift-account-restriction`). This holds between events too.
  - `NONE`: the account never held the role, its role expired at an event's end, an administrator removed the role without restricting the account or lifted a restriction, or it has only a pending or declined request (`BR-volunteer-role-approval`: a request conveys no permissions, and a decline imposes no restriction).

  IDV's own classes contain no Authentication logic: no sign-in, account table, cookie setup, or role resolution. They code against `ICurrentUser` only and stub it in tests; `IVolunteerAccessStateProvider` sits behind `ICurrentUser` inside Authentication. The Authentication pieces IDV needs but that do not exist yet (`ICurrentUser`, the provider, `ITcuVerificationReader`, and the shared challenge service) are built under issue #103 as AUTH-owned commits, as AUTH.md's registration build note states, and reviewed by the AUTH owner.
- `IEmailSender` (reused, shared delivery adapter, architecture §3 and §5.1; exists in `src/Backend/ReFrog.Server/Features/Authentication/IEmailSender.cs`): Authentication's `VerificationChallengeService` sends the code through it. IDV never calls it. Verification codes go by email only, never to the in-app inbox (SRS §5.2 notifications).
- `TimeProvider` and the shared error handler (reused, §8.2.1, §8.2.2): the same injected .NET `TimeProvider` and `ApiResponse<T>` handling Authentication uses.

**Build note (issue #103).** Built as designed in `Features/IdentityVerification` (server) and `ReFrog.Client/Features/IdentityVerification` (client), with these details:

- `AffiliationForm.cs` holds the section's state and calls, following `RegistrationForm`; `AffiliationSection.razor` renders it inside the account page. Front-end rows use bUnit 2.15.2 with MSTest (confirmed by the developer).
- A code request reads `ITcuVerificationReader` first and answers `409 ALREADY_VERIFIED` for any address; the authoritative check stays inside AUTH's serializable transaction.
- The verification `200` is built from the committed result, not a re-read, so a failed read after the commit cannot report a saved verification as an error.
- The verification `POST` does not read persisted TCU verification. Its 2d case is a failure of the access read or of AUTH's own challenge reads, both `503 ACCESS_UNAVAILABLE`.
- `/api/v1/me/*` responses are `no-store`.
- A code submitted by an account that is already verified (for example from a second tab) answers `200` with the saved verification and its stored `verifiedAt`, writing nothing and counting no failure; the contract had no case for it (code review of PR #149, finding 8).
- The email field stays visible after a code is sent and its send button is the resend (5a1), so a mistyped address can be corrected; the code field shows only while a code is live (code review of PR #149, findings 1 and 2).
- AUTH-side details (conflict retry, superseded code as `CODE_EXPIRED`, failure classification) are in [AUTH.md](AUTH.md) "Shared service build note".

## Sequence

_[One sequence diagram per use case for its main success scenario, plus one for each extension that does not just return an error. **Label each interaction with the use case step it implements**, so a reviewer can check that every step is realized and nothing extra was invented. Use `alt` blocks for extensions that branch off the main flow. Give each use case its own `###` heading; that heading is the anchor your traceability matrix cites.]_

### UC-IDV-verify-affiliation: verifying shopping eligibility

#### Main success scenario, with 3a and 5a

```mermaid
sequenceDiagram
    actor S as Shopper
    participant UI as AffiliationSection
    participant C as AffiliationEndpoints
    participant CU as ICurrentUser
    participant SV as AffiliationService
    participant A as AUTH (reader and VerificationChallengeService)
    actor V as Volunteer
    S->>UI: Wants to shop (step 1)
    UI->>C: GET /api/v1/me/shopping-eligibility (step 2)
    C->>CU: accountId(), currentVolunteerAccess() (step 2, restriction first)
    C->>SV: StatusAsync(account, access) (step 2)
    SV->>A: read persisted TCU verification (step 2)
    SV-->>UI: 200, not eligible (step 2)
    UI-->>S: TCU email form, with both paths explained (step 3, 5b1)
    S->>UI: Enter TCU email (step 3)
    UI->>C: POST /api/v1/me/tcu-email/codes {email, requestId} (steps 3-4)
    C->>SV: RequestCodeAsync(...)
    alt not an exact tcu.edu address (3a)
        SV-->>UI: 422 VALIDATION_FAILED, field email (3a1)
        UI-->>S: Ask for a TCU email, keep the entry (3a2)
    else valid
        SV->>A: request(account, TCU_AFFILIATION, email, requestId): AUTH commits the challenge, then sends and records the outcome (step 4)
        SV-->>UI: 202 expiresAt, resendAvailableAt (step 4)
    end
    S->>UI: Enter code (step 5)
    UI->>C: POST /api/v1/me/tcu-email/verification {code} (steps 5-6)
    C->>SV: VerifyCodeAsync(...)
    SV->>A: verify(account, TCU_AFFILIATION, code) (step 6)
    alt incorrect or expired (5a)
        A-->>SV: failure counted by AUTH (5a1)
        SV-->>UI: 422 CODE_INVALID or CODE_EXPIRED (5a1)
        UI-->>S: Retry or resend (5a2, back to step 4 or 5)
    else matches
        A-->>SV: code consumed and TCU verification written in one AUTH transaction (step 6)
        SV-->>UI: 200, tcuEmailVerified (step 6)
        UI-->>S: "TCU email verified" (step 7)
    end
    S->>V: Show the confirmation (step 8)
```

#### Step 2 outcomes: 2a, 2b, 2c, 2d

```mermaid
sequenceDiagram
    actor S as Shopper
    participant UI as AffiliationSection
    participant C as AffiliationEndpoints
    participant CU as ICurrentUser
    participant SV as AffiliationService
    participant DB as AUTH persisted TCU verification
    actor V as Volunteer
    S->>UI: Wants to shop (step 1)
    UI->>C: GET /api/v1/me/shopping-eligibility (step 2)
    C->>CU: currentVolunteerAccess() (step 2)
    alt access state unavailable (2d)
        CU-->>C: unavailable
        C-->>UI: 503 ACCESS_UNAVAILABLE (2d1)
        UI-->>S: "Unable to verify access—try again", retry (2d1, 2d2)
    else RESTRICTED (2c)
        C->>SV: StatusAsync(account, RESTRICTED)
        SV->>DB: read TCU_EMAIL_VERIFICATION (2c1)
        SV-->>UI: 200, eligible false, RESTRICTED (2c1)
        UI-->>S: "Volunteer access inactive—administrator review required" (2c1, 2c2)
    else ROLE_ACTIVE or NONE
        C->>SV: StatusAsync(account, access)
        SV->>DB: read TCU_EMAIL_VERIFICATION (step 2)
        alt ROLE_ACTIVE (2b)
            SV-->>UI: 200, eligible, basis VOLUNTEER_ROLE, tcuEmailVerified as stored (2b1)
            UI-->>S: "Volunteer", plus "TCU email verified" if also true (2b1)
        else NONE and verified (2a)
            SV-->>UI: 200, eligible, basis TCU_EMAIL (2a1)
            UI-->>S: "TCU email verified" (2a1)
        else NONE and not verified
            SV-->>UI: 200, not eligible: main scenario step 3
        end
        S->>V: Show the confirmation (2a2, 2b2, step 8)
    end
```

If either read fails in any branch, the access read or the read of Authentication's persisted TCU verification, the result is the same `503 ACCESS_UNAVAILABLE` as 2d (§8.2.1). If account state cannot be read earlier, in Authentication's cookie check, the app-wide handler answers `503 AUTHENTICATION_UNAVAILABLE` before IDV runs ([AUTH.md](AUTH.md) "Shared challenge service contract"). Both are 2d to the shopper.

**5b** has no server interaction. The not-eligible screen always explains that verified TCU email or a current approved volunteer role is required. No endpoint grants access any other way, and there is no visual-ID path (`OI-19`).

**Shopping (`UC-SHP-log-item-taken` PRE-1).** On each protected submission, Shopping calls `CheckShoppingEligibilityAsync()`, which follows the same step 2 order: `ICurrentUser.currentVolunteerAccess()`, then Authentication's persisted TCU verification. It returns `RESTRICTED`, `ELIGIBLE(VOLUNTEER_ROLE)`, `ELIGIBLE(TCU_EMAIL)`, or `NOT_ELIGIBLE`, or it throws the shared unavailable exception.

## API contract

_[One row per endpoint, scheduled job, or message this area adds or changes, appended per use case. **This section is never dropped**: before the code exists it is the only thing the person (or agent session) building the front end and the one building the back end both read. Name the caller and who may call it, the request fields, the success response, and the error each extension returns. Leave field types and exact JSON to the agent unless a wrong guess would break something, such as a format another system depends on. Use the error shape your architecture-of-record's section 8.2 fixes; do not invent one here.]_

The endpoints use the shared `ApiResponse<T>` envelope defined in [AUTH.md](AUTH.md) (architecture §8.2.3) and its documented status-code mapping. `VOLUNTEER_ACCESS_INACTIVE` and `ACCESS_UNAVAILABLE` are the same codes VOL uses. "Access unavailable" reaches the shared handler as its own exception mapped to `503`, never the generic `500`. Times are ISO-8601 with their UTC offset. Enum values (`basis`, `volunteerAccess`) and error codes travel as strings. Every retry time is in the response body. No endpoint accepts an account id or role from the browser. AUTH-owned verification write failures roll back and are never reported as saved (§8.2.1, §8.2.8).

| Endpoint or operation | Caller (who may) | Request | Success | Errors, by extension |
|---|---|---|---|---|
| `GET /api/v1/me/shopping-eligibility` | Any signed-in account, for itself only | None | `200`: `eligible`, `basis` (`TCU_EMAIL`, `VOLUNTEER_ROLE`, or none), `tcuEmailVerified`, `volunteerAccess` (`ROLE_ACTIVE`, `NONE`, or `RESTRICTED`), and `pendingCodeExpiresAt` only for a code that is not consumed or superseded, has fewer than five failures, and has not reached `expires_at`. Never the code, and not the verified email address. | 2a: `200`, eligible, `TCU_EMAIL`. 2b: `200`, eligible, `VOLUNTEER_ROLE`, `tcuEmailVerified` as stored. 2c: `200`, not eligible, `RESTRICTED`. 2d (access or database state unavailable): `503 ACCESS_UNAVAILABLE`, or `503 AUTHENTICATION_UNAVAILABLE` if the cookie check fails first. Not signed in: `401`. |
| `POST /api/v1/me/tcu-email/codes`: first send and resend | Any signed-in account that is not `RESTRICTED`, for itself only | `email`; `requestId` (client-generated GUID, new for each explicit send, reused only to retry that same send) | `202`: `expiresAt`, `resendAvailableAt`. It means the provider accepted the send, never that the email arrived. A repeat of the same `requestId` and email returns the original `202` only if that send was accepted, and sends nothing. | 3a: `422 VALIDATION_FAILED` naming `email`. 2c: `403 VOLUNTEER_ACCESS_INACTIVE`. 2d: `503 ACCESS_UNAVAILABLE`. Cooldown or hourly limit: `429 TOO_MANY_REQUESTS` with the retry time. The account is already verified: `409 ALREADY_VERIFIED`. Same `requestId` with a different email: `409 REQUEST_ID_REUSED`. Provider failure or timeout, or a retry whose send has no recorded outcome yet: `503 EMAIL_NOT_SENT`; the new code stays committed and the previous one stays superseded. Save failure: `503 NOT_RECORDED`, nothing saved or sent, and a retry with the same `requestId` is safe. Missing or invalid antiforgery token: `400 ANTIFORGERY_INVALID`. Not signed in: `401`. Nothing is written for any error except `EMAIL_NOT_SENT`. |
| `POST /api/v1/me/tcu-email/verification` | Any signed-in account that is not `RESTRICTED`, for itself only | `code` (exactly six ASCII digits `0`–`9` after trimming surrounding whitespace; other Unicode digits are malformed; bound as a string so leading zeros are kept) | `200`: `tcuEmailVerified: true`, `verifiedAt`, and the same status fields as the `GET`. Sent only after the commit (`FR-SAVE-confirmed-success`). | 5a, wrong code with attempts left on it: `422 CODE_INVALID`. 5a, expired, superseded, already consumed, invalidated by its fifth failure, or no live code: `422 CODE_EXPIRED`. Both offer resend. Not exactly six digits after trimming: `422 VALIDATION_FAILED` naming `code`. Account failure budget exceeded: `429 TOO_MANY_REQUESTS` with the retry time. 2c: `403 VOLUNTEER_ACCESS_INACTIVE`. 2d: `503 ACCESS_UNAVAILABLE`. Save failure, or a code made with a key version no longer configured (no failure counted): `503 NOT_RECORDED`, nothing saved; on that, on any `5xx` without one of these codes, or a dropped response, the client re-reads the `GET` (`FR-SAVE-unknown-outcome`). Missing or invalid antiforgery token: `400 ANTIFORGERY_INVALID`. Not signed in: `401`. |
| `AffiliationService.CheckShoppingEligibilityAsync()` (in-process; Shopping) | Shopping's server code, on every protected submission; the account comes from `ICurrentUser` | None | `ELIGIBLE` with its basis, `NOT_ELIGIBLE`, or `RESTRICTED` | State unavailable: throws the shared unavailable exception (`503 ACCESS_UNAVAILABLE` at Shopping's HTTP boundary). Never returns `NOT_ELIGIBLE` for an unavailable lookup. |

There is no visual-ID override endpoint (5b, resolved `OI-19`). Volunteer requests, grants, removals, and renewals are not IDV endpoints; ADM and Authentication own them.

## Key decisions

_[Only the decisions a reader could not recover from the code: an invariant, who may do this and how it is enforced, a trade-off you chose, a reason you reused something rather than writing it. **Each one names what you chose, what you rejected, and why.** If you cannot name an alternative you considered, it probably was not a decision; leave it out._

_A decision that affects the whole system rather than this area is an architecture decision. It belongs in your architecture-of-record as a `KD-*` entry, not here.]_

**Legacy volunteer migration (#150, team decision 2026-12-01).** The role mappings above and the no-event provider implementation below describe the #103 baseline. They do not authorize treating an unscoped legacy role as current event approval. The [AUTH migration decision](AUTH.md#legacy-volunteer-roles-without-an-event-id) governs that transition. IDV continues to consume AUTH's failure-aware current-access result, without implementing its own backfill or role resolution. Reconcile the current-access provider as part of #150; unavailable authorization must not fall through to another eligibility path.

**Restriction first, then either qualifying path.** `currentVolunteerAccess()` is read before anything else. `RESTRICTED` ends the check whatever `TCU_EMAIL_VERIFICATION` holds (2c, `FR-AUTH-volunteer-lifecycle`). `ROLE_ACTIVE` qualifies without email verification and never writes it (2b). `NONE` falls to the saved email verification. `RESTRICTED` is the only account restriction any requirement defines (`FR-AUTH-volunteer-lifecycle`); shopping-abuse review takes no automatic action (`BR-shopping-abuse-review`), so IDV checks no other. Rejected: one shared "verified" flag set by either path, because it would mark volunteers as email-verified and would survive role removal (`FR-AUTH-shopping-eligibility`).

**IDV asks Authentication for current access, with no event id.** IDV has no shift and so no event. `currentVolunteerAccess()` lets Authentication, which §5.2 makes owner of access state, answer from the `Volunteer` and `VolunteerRestricted` roles VOL already enforces. The event scope lives in the role's lifecycle (annual expiry removes the role), not in IDV's call. Rejected: IDV asking ADM for the current event and passing it in, because that adds an IDV→ADM dependency §5.2 does not list, and Shopping would have to repeat it. [AUTH.md](AUTH.md) adopts this contract on `CurrentUser`.

**Access comes from the database on every request, never from the cookie.** ASP.NET Core's cookie sign-in usually carries roles as claims, and `User.IsInRole` would read them. IDV never does: it asks `ICurrentUser`, which reads current state. Rejected: role claims, because a role removed or expired after sign-in would keep authorizing until the cookie expired, which `FR-AUTH-shopping-eligibility` and `FR-AUTH-volunteer-lifecycle` forbid.

**Any failure in either read is 2d.** Access state and persisted TCU email verification both come from Authentication, through separate reads. If either read fails, the answer is `503 ACCESS_UNAVAILABLE`. Rejected: reporting eligibility when one source answered and the other failed. `FR-AUTH-shopping-eligibility` permits skipping the second source, but the partial case adds branches and tests for nothing. Restriction state is still required on every path (§8.2.1). The two reads need no shared transaction; IDV writes nothing on this path.

**Send after the challenge commits, as AUTH defines.** Authentication's "Send after challenge commit" decision governs the code request: the challenge commits first, `IEmailSender` runs after, and the delivery outcome is recorded afterwards. IDV maps the results to its responses. Consequence, approved 2026-10-16: if sending fails, the new code remains the live one and the old code stays superseded (`503 EMAIL_NOT_SENT`, retry within the limits). If the commit fails, nothing is sent and the previous code is untouched. If the provider accepts but recording that outcome fails, the response is `503 EMAIL_NOT_SENT` and the failure is logged; the code stays live, so if the email does arrive it still verifies.

**Concurrency is Authentication's, not IDV's.** Code requests and verifications for `TCU_AFFILIATION` use Authentication's "SQL Server concurrency uses conditional writes and constraints" decision. That means atomic conditional updates for consuming a code and counting a wrong one, a serializable transaction for code requests so the rolling limits count exactly, the filtered unique index of one live challenge per `(purpose, subject_id)`, and the unique `(purpose, subject_id, request_id)` index for idempotent sends. Consumption and the `TCU_EMAIL_VERIFICATION` write commit or roll back together (§8.2.8). IDV adds no locks, lock hints, isolation levels, or indexes of its own. Rejected: IDV-specific `UPDLOCK, HOLDLOCK` key-range locks, which the earlier draft carried and which AUTH.md rejects.

**Authentication's contracts are IDV's persistence boundary.** `AffiliationService` depends on Authentication's `VerificationChallengeService` and its TCU-verification read contract. It does not use a database context, raw SQL, or verification tables directly (architecture §8.2.8, `MNT-data-access-abstraction`).

**AUTH stores codes as keyed HMAC values with versioned keys.** The AUTH-owned challenge service implements secure six-digit generation, HMAC-SHA-256 with versioned deployment keys, and constant-time comparison as defined in [AUTH.md](AUTH.md). IDV supplies no cryptography or key configuration (§8.2.6). A code whose key version is no longer configured gets `503 NOT_RECORDED` and counts no failure, as registration already does ([AUTH.md](AUTH.md) "Shared challenge service contract"). Rejected: IDV's earlier `CODE_EXPIRED`, because the built code answers otherwise and the team rule is that built Authentication code wins.

**One AUTH-owned challenge service, not an IDV token system.** Authentication's purpose-aware service enforces "only the latest code", "accepted at most once", and the approved failure limits for both registration and `TCU_AFFILIATION` (`FR-AUTH-verification-code`, `FR-AUTH-verification-limits`). IDV neither selects an ASP.NET Core Identity token provider nor implements a parallel verifier.

**Limits are counted from database rows, not ASP.NET Core's rate-limiting middleware.** The middleware counts in memory, per server instance, and forgets on restart. `FR-AUTH-verification-limits` requires limits that hold across sessions on the server, so every limit is counted by Authentication from `VERIFICATION_CHALLENGE` and `VERIFICATION_FAILURE` rows. Rejected: the middleware, for those reasons.

**One shared email adapter.** Authentication's challenge service sends through the shared `IEmailSender` (charter; architecture §3, §5.1). IDV calls the challenge service and never calls an email provider directly. Provider acceptance means "requested", never "received" or "verified"; a timeout is `503 EMAIL_NOT_SENT` with no automatic background resend.

**Exact `tcu.edu` only, with a lenient shape check, checked only on the server.** The domain rule is `BR-tcu-email-domain`. Trim the address. It is well formed if it has exactly one `@`, a non-empty local part with no whitespace or control characters, and at most 254 characters. The local part's characters are otherwise not restricted, so a real TCU address is never rejected for its spelling (`BR-shopper-tcu-affiliation`). Then accept it only if the part after the `@` equals `tcu.edu`, compared case-insensitively and independent of the server's culture (approved 2026-10-16; source `OI-10`). Control of the inbox, proven by the code, is the real check. Subdomains such as `frog.tcu.edu` and lookalikes such as `tcu.edu.co` are rejected. This check is implemented once, in Authentication's shared email-domain check, which registration also uses ([AUTH.md](AUTH.md) "Shared challenge service contract"); IDV does not repeat it. Normalization belongs to Authentication: AUTH's normalized email (`normalized_email`, from the ASP.NET Core Identity normalizer) is what `TCU_EMAIL_VERIFICATION` stores and what per-email limits count, the same as at registration.
Rejected:
- Any domain ending in `tcu.edu`, because the approved boundary is the exact domain.
- A duplicate domain check in the Blazor component, because §8.2.4 forbids duplicating business rules between client and server.
- Sharing the validator with the client through a shared assembly, which is a repository-structure choice for §8.2.4, not for IDV. One round trip for one field costs the shopper nothing noticeable.

**Duplicate send actions are absorbed by `requestId`.** A retry of the same send, for example after a dropped response, returns the first outcome without a new code or email. Authentication's unique `(purpose, subject_id, request_id)` index means a retry finds the first attempt's challenge and returns its recorded outcome, never a second send. A retry after `503 EMAIL_NOT_SENT` returns `503 EMAIL_NOT_SENT` again; it never re-dispatches an uncertain send. A retry that finds the row with no `send_outcome` yet gets the same response: the first send is still in flight, or the server stopped after the commit. Only a recorded acceptance ever produces `202` (`ROB-external-service-failure`, `ROB-submission-status`). If the outcome stays empty because the server stopped, the code still occupies the live slot and counts toward the limits, and the shopper recovers with an explicit resend after the cooldown. An explicit resend uses a new `requestId` and is subject to the cooldown (approved 2026-10-16). Rejected: relying on the cooldown alone, because then the client cannot tell a retry of its own send from a refused second send.

**A verified account cannot request another code.** Once verified, the profile shows the saved confirmation (2a) and offers no email form; a code request returns `409 ALREADY_VERIFIED` and changes nothing. Rejected: replacing the verified address, because no requirement asks for it (decided 2026-10-30, no added scope).

**Verification belongs to the account, not the email address** (`FR-AUTH-verification-ownership`). A code verifies only the account and address it was issued for. Verification never moves to another account because the email matches. It survives sign-in email changes on the same account, because Authentication's `TCU_EMAIL_VERIFICATION` is keyed by `account_id`. A second account may verify the same TCU address with its own code, because the FR says another account using the same email "shall complete its own verification". So `TCU_EMAIL_VERIFICATION.normalized_email` is not unique, as AUTH.md states. Rejected: keying by email address, which would let a second account inherit someone's verification.

**Successful verifications are not audited.** `verified_at` on the current row is the only record. Rejected: the per-verification audit history the earlier draft carried, because architecture §8.2.9 limits auditing to administrator sign-in and administrator changes, and SRS §7.4.5 requires client approval for additional personal data. Developer decision, 2026-10-30.

### Code and rate-limit policy

The values are `FR-AUTH-verification-code` (format, lifetime, latest code only) and `FR-AUTH-verification-limits` (attempt and request limits). They live once in Authentication's challenge service; IDV sets none of them. The code email carries the code only, no time (AUTH.md "Shared challenge service contract"). All counts are enforced on the server from database rows, so they hold across sessions and concurrent requests. A refused request returns `429 TOO_MANY_REQUESTS` with the retry time; a resend supersedes the previous code without resetting the account-wide failure count.

Only a `CODE_INVALID` result counts as a failure: it increments that challenge's `failed_attempts` and writes one `VERIFICATION_FAILURE` row. A submission against an expired, superseded, consumed, or missing code (`CODE_EXPIRED`), a malformed code (`VALIDATION_FAILED`), or one refused with `429` counts toward neither limit. A code request that ends in `503 EMAIL_NOT_SENT` still wrote its row, so it counts toward the cooldown and the hourly limits. When several limits apply, the retry time is the latest of them. The failure budget refuses only code submissions, never code requests. No network or IP-address limit is approved.

## Data model

_[The **change** this area makes to the data: new tables or entities, new columns, the migration that adds them. Draw an ER diagram when there is more than one new table. Do not redraw the domain model; your [specification](../requirements/software-requirements-specification.md) owns it, so link it and show only the change. If the area changes nothing, say "No change" and give the reason in one line; that is a design decision too.]_

No IDV-owned tables or migration. Authentication owns the verification challenge, failure, and persisted TCU-verification tables defined in [AUTH.md](AUTH.md). IDV reads the persisted result and invokes the AUTH-owned challenge service through contracts; it never reads or writes those tables directly.

The IDV module stores no role, restriction, event, verification code, HMAC key, or raw TCU ID. Retention for the AUTH-owned verification data remains governed by `OI-6`.

## Reuse & cross-cutting

_[Which existing services, components, and conventions this area uses rather than rebuilding: authentication, the error handler, email, the clock, another area's service. Cite your architecture-of-record's section 8.2 for each convention by name rather than restating it.]_

- **Authentication** (§8.1): `ICurrentUser`, `VerificationChallengeService`, and the persisted TCU verification, all defined in [AUTH.md](AUTH.md). Session and cookie handling come from the application-wide ASP.NET Core configuration Authentication owns. Antiforgery is registered app-wide but validated per endpoint, so IDV's two `POST`s validate it themselves (§8.1).
- **Email:** only through Authentication's challenge service, which uses the shared `IEmailSender` adapter (§3, §5.1). The production provider is not chosen (`OI-25`), and no provider name appears in IDV code.
- **Error handling and API** (§8.2.1, §8.2.3): AUTH's `ApiResponse<T>` envelope, the shared handler, the codes above, and `/api/v1/me/...` naming consistent with AUTH and VOL.
- **Time** (§8.2.2): the injected `TimeProvider` for expiry, cooldown, and rolling windows. `expiresAt` is displayed in `America/Chicago` on a 12-hour clock.
- **Validation** (§8.2.5): the server check is the one that counts. The client displays the approved `tcu.edu` guidance but does not duplicate the domain rule or authorize access.
- **Configuration and secrets** (§8.2.6): HMAC keys and their versions, and provider credentials, come from deployment secrets.
- **Logging** (§8.2.7): log outcomes such as code requested, delivery failed, or limit hit, with the account id only. Never log the code, the HMAC, a key, or the email address.
- **Persistence** (§8.2.8): one Authentication transaction for each code request and each verification, as described in Key decisions; IDV itself persists nothing.
- **Auditing** (§8.2.9): none. IDV changes are not administrator changes.
- **Testing** (§8.2.10): synthetic accounts, a fake `IEmailSender`, a fixed `TimeProvider`, and a stubbed `ICurrentUser`. Integration tests run against a real SQL Server, never an in-memory provider or SQLite, because those support neither the filtered unique indexes nor the serializable transactions the concurrency rows test (AUTH.md Tests: "real SQL Server integration tests").
- **Service worker:** `/api/v1/me/shopping-eligibility` is network-only like every other `/api/v1/*` call; the Blazor PWA's service worker caches only the app's own static files, nothing is cached for an offline display (decided 2026-10-30), and no `POST` is queued, the same as VOL.

## Tests

_[One row per flow: the main success scenario and **every** extension of every use case this document realizes, appended per use case. Name the level (unit or integration) and what the test asserts. No code. This list is the definition of done that the reviewer approves; the agent writes these tests when it builds, and a reviewer can see at a glance whether an extension has no test.]_

"Unit (front end)" rows are Blazor component tests. "Integration" rows call the endpoints in-process against a real SQL Server (see Reuse & cross-cutting). Front-end rows use bUnit (architecture §8.2.4); integration rows use the existing real SQL Server test setup.

| Use case, flow | Level | Asserts |
|---|---|---|
| UC-IDV-verify-affiliation main | integration | `NONE` account, valid `tcu.edu` email: `202`, the fake `IEmailSender` gets one code. Submitting it gives `200`, one `TCU_EMAIL_VERIFICATION` row, and the challenge consumed. The `GET` then returns eligible with `TCU_EMAIL` |
| main, persists across sessions | integration | After verification, a new session's `GET` returns eligible with no code step (`FR-AUTH-affiliation-from-signin`) |
| main, wire format | integration | The `GET`'s `basis` and `volunteerAccess`, and every error code, are the strings in the API contract, not numbers |
| 2a | integration | Verified `NONE` account: `GET` gives `200`, eligible, `TCU_EMAIL`. No code is created |
| 2b, role only | integration | `ROLE_ACTIVE` account with no verification: `200`, eligible, `VOLUNTEER_ROLE`, `tcuEmailVerified: false`, and no row written |
| 2b, role and email | integration | `ROLE_ACTIVE` and verified: `200`, eligible, `tcuEmailVerified: true` reported separately |
| 2b and 2c, front end | unit (front end) | Shows "Volunteer" and "TCU email verified" as separate facts. A role-only account never shows "TCU email verified". `RESTRICTED` shows the inactive message, no email form, and never "TCU email verified", even when `tcuEmailVerified` is true |
| 2c, status | integration | `RESTRICTED` and verified: `GET` gives `200`, not eligible, `RESTRICTED`, `tcuEmailVerified: true` |
| 2c, writes | integration | `RESTRICTED`: both `POST`s give `403 VOLUNTEER_ACCESS_INACTIVE`, and nothing is written or sent |
| 2d | integration | `currentVolunteerAccess()` unavailable, or the persisted TCU verification read failing: the `GET` and both `POST`s give `503 ACCESS_UNAVAILABLE`. The existing `TCU_EMAIL_VERIFICATION` row is unchanged. A retry after recovery succeeds |
| 2d, cookie stage | integration | Account state unreadable in Authentication's cookie check: the `GET` gives `503 AUTHENTICATION_UNAVAILABLE`, IDV code is not reached, and nothing is written |
| 2d, front end | unit (front end) | `503 ACCESS_UNAVAILABLE`, `503 AUTHENTICATION_UNAVAILABLE`, a network failure, and any other `5xx` on the `GET` each show "Unable to verify access—try again" with retry, and no earlier status |
| 3a | unit | `a@tcu.edu` and `A@TCU.EDU` accepted and stored as the same AUTH normalized email. `a@frog.tcu.edu`, `a@tcu.edu.co`, `a@xtcu.edu`, malformed addresses, and blank fail with `422 VALIDATION_FAILED` naming `email`, with no row and no email |
| 3a, shape | unit | `first.last+x@tcu.edu` and `o'neil@tcu.edu` are accepted. `a@b@tcu.edu`, `@tcu.edu`, an address containing a space, and a 255-character address are refused with `422` naming `email` |
| 3a, culture | unit | With the current culture set to `tr-TR`, `KIM@TCU.EDU` is accepted and normalizes to the same AUTH normalized email as `kim@tcu.edu` |
| 3a, front end | unit (front end) | The email field displays "Please use a tcu.edu email if you are a TCU affiliate." On `422` the typed email stays in the field and the field is named; the component sends a non-`tcu.edu` address to the server rather than rejecting it itself |
| 5a, wrong code | integration | Wrong code: `422 CODE_INVALID`, `failed_attempts` incremented, one failure row, no verification |
| 5a, fifth failure | integration | The fifth wrong code invalidates the code: even the correct code then gets `422 CODE_EXPIRED` |
| 5a, expiry boundary | unit | With a fixed `TimeProvider`, the correct code one second before `expires_at` is accepted, and at `expires_at` gets `CODE_EXPIRED` |
| 5a, resend | integration | After the cooldown, a resend with a new `requestId` supersedes the old code. The old code gets `CODE_EXPIRED` and the new one verifies |
| 5a, failure budget survives resend | integration | Ten failures across two codes inside 15 minutes: the eleventh submission gets `429` with a retry time, even with the correct code. It succeeds after the window passes |
| 5a, what counts as a failure | integration | `CODE_EXPIRED`, `VALIDATION_FAILED` (for example `12a456`, or six non-ASCII Unicode digits), and `429` submissions write no failure row and leave `failed_attempts` unchanged. Each `CODE_INVALID` writes exactly one |
| 5b | unit (front end) | The not-eligible screen explains both qualifying paths. No control or endpoint grants access without verified email or the role |
| Shopping check | integration | `CheckShoppingEligibilityAsync()` returns `RESTRICTED` for a restricted verified account, `ELIGIBLE(VOLUNTEER_ROLE)`, `ELIGIBLE(TCU_EMAIL)`, and `NOT_ELIGIBLE` for neither. It throws the unavailable exception, never `NOT_ELIGIBLE`, when access state fails |
| Access mapping assumed from Authentication | integration | With `ICurrentUser` stubbed to the contract's mapping: an administrator-restricted account (`RESTRICTED`) with verified email is not eligible; an expired role, a role-only removal, and a declined request (all `NONE`) with verified email are eligible with `TCU_EMAIL` |
| Revocation, existing session | integration | Role removed with restriction mid-session (stub changes to `RESTRICTED`): the next `CheckShoppingEligibilityAsync()` returns `RESTRICTED` |
| Cross-account | integration | A code issued to account A, submitted by account B, does not verify B (B has no live code: `CODE_EXPIRED`), and A's code is untouched |
| Concurrent verification | integration | Two concurrent submissions of the correct code: exactly one `200`, one consumption, one verification row |
| Concurrent requests | integration | Two concurrent requests from one account with different `requestId`s: one `202` and one `429`, one live code, and one email sent |
| Concurrent requests to one email | integration | With four requests to `x@tcu.edu` already in the hour, two different accounts request a code to it at the same moment: exactly one `202` and one `429` |
| Duplicate send action | integration | The same `requestId` twice: one code, one email, both `202` with the same `expiresAt`. The same `requestId` with a different email: `409 REQUEST_ID_REUSED` |
| Delivery failure | integration | `IEmailSender` throws or times out: `503 EMAIL_NOT_SENT`. The new code row is live, the previous code is superseded, and a retry with the same `requestId` returns `503 EMAIL_NOT_SENT` without sending |
| Retry while the send is in flight | integration | A same-`requestId` retry while the first request's `send_outcome` is still empty (`IEmailSender` blocked) returns `503 EMAIL_NOT_SENT`, never `202`, and sends nothing. A row left with an empty outcome blocks a new `requestId` only until the cooldown passes |
| Dropped connection during send | integration | The client aborts the request while the fake `IEmailSender` is blocked. A same-`requestId` retry returns `503 EMAIL_NOT_SENT` and sends nothing. A new `requestId` gets `429` until the 60-second cooldown passes, then `202` |
| Save failure | integration | Failing the verification commit: `503 NOT_RECORDED`, the code is not consumed, and there is no verification row. Failing a code request's commit: `503 NOT_RECORDED`, no new code row, no email, and the previous code still live. A database failure before the first write: `503 ACCESS_UNAVAILABLE` |
| Outcome not recorded | integration | The fake `IEmailSender` accepts, and the outcome write fails: `503 EMAIL_NOT_SENT`, the code is live and verifies |
| Request limits | integration | A second request within 60 seconds gets `429`, and is allowed at 60 seconds. The sixth request in a rolling hour gets `429` per account, and separately per destination email from two accounts. Boundaries use the fixed `TimeProvider` |
| Already verified | integration | A verified account's code request, for any address, gets `409 ALREADY_VERIFIED`; no code row, no email, and the saved verification is unchanged |
| Ownership | integration | Account A verified `x@tcu.edu`. Account B entering `x@tcu.edu` is not verified until B completes its own code, after which both are verified. A sign-in email change on A keeps A's verification with no new code, and the new sign-in email is not TCU-verified (`FR-AUTH-verification-ownership`); this half waits for the sign-in-email-change open question |
| Key rotation | integration | A code hashed under key version 1 still verifies after version 2 becomes current. A code whose key version is no longer configured gets `503 NOT_RECORDED`, writes no failure row, and leaves `failed_attempts` unchanged |
| Code generation | unit | Codes are six digits with leading zeros kept. A replacement never equals the code it supersedes |
| Logging | integration | Application and database-command logs from the main flow, 5a, and delivery failure contain no code, HMAC, key, or email address, including when the fake `IEmailSender` throws with the recipient in its message. Delivery failure is logged at error level |
| Signed out | integration | All three endpoints give `401` |
| Antiforgery | integration | Each `POST` without a token, or with one from another session, gives `400 ANTIFORGERY_INVALID` and writes and sends nothing. The `GET` needs no token |
| One domain check | unit | Registration completion and the `TCU_AFFILIATION` request use the same AUTH check: `a@b@tcu.edu`, `a@frog.tcu.edu`, and `a@tcu.edu.co` are not TCU-verified by either path, and `A@TCU.EDU` is by both |
| Failure mapping | integration | A read failure before any write gives `503 ACCESS_UNAVAILABLE`; a failed commit gives `503 NOT_RECORDED` with no new code; a failed send after commit gives `503 EMAIL_NOT_SENT` with the new code live |
| Verified address not exposed | integration + unit (front end) | The `GET` body and the profile section never contain the verified email address, for both verification paths |

## Changes to the architecture-of-record

_[Designing an area against real code is when the architecture's guesses meet reality. If this design needs a component the map does not have, moves a responsibility, or adds a dependency, **change [the architecture-of-record](architectural-design.md) in the same pull request** and list each change here in one line. If nothing changed, write "None". A design that silently disagrees with the architecture leaves two maps, and the agent will follow whichever it reads last.]_

In the 2026-11-04 stack revision (architecture version 0.6):

- §5.1: the Web Front End is a Blazor **WebAssembly** PWA served by the Application and calling it only through its JSON/HTTPS API; Blazor Server is not used for participant screens.
- §8.2.8: the persistence library is Entity Framework Core with its SQL Server provider and migrations, behind per-area store interfaces; only those implementations use Entity Framework Core or SQL Server-specific SQL and lock hints. The packages are added when a person confirms them.

§5.2 matches [AUTH.md](AUTH.md)'s "Changes to the architecture-of-record": IDV depends on Authentication only, and reaches the email delivery channel through Authentication's challenge service rather than directly. `currentVolunteerAccess()` is a method on the existing Authentication component, not a new dependency.

## Open questions & risks

_[What this design could not settle and who can, and what could go wrong that you are accepting. A question for the client also goes in [`OPEN-ISSUES.md`](../requirements/OPEN-ISSUES.md).]_

| Item | Owner | Effect and what resolves it |
|---|---|---|
| `CurrentUser.currentVolunteerAccess()` | Authentication | Resolved 2026-11-19 (issue #103): [AUTH.md](AUTH.md) defines it on `CurrentUser`, and its provider maps the `Volunteer` and `VolunteerRestricted` roles VOL already enforces. If a later role-lifecycle design scopes roles to an event, only the provider changes. |
| Shopping's contract | SHP owner | [SHP.md](SHP.md) calls `AffiliationService.isVerified` and refuses with `AFFILIATION_NOT_VERIFIED`, which leaves out the volunteer path and the restriction that `FR-AUTH-shopping-eligibility` requires. SHP should call `checkShoppingEligibility()` and map `RESTRICTED`, `NOT_ELIGIBLE`, and unavailable. This design does not edit SHP.md. |
| `OI-22`: expiry and removal | Team (resolved 2026-11-18) | Resolved by team decision: annual expiry and a role-only removal leave `NONE`, so a past volunteer with verified email shops through `TCU_EMAIL`; only an administrator restriction gives `RESTRICTED` (`BR-volunteer-role-lifecycle`). IDV's check and endpoints are unchanged. Not a recorded client approval. |
| `OI-6` retention | Client and TCU data governance | Retention and pruning of verified emails and of code and failure rows. |
| Response envelope | Team | Resolved by [AUTH.md](AUTH.md)'s `ApiResponse<T>` (architecture §8.2.3). |
| Code machinery shared with registration | Authentication owner | Resolved in [AUTH.md](AUTH.md): AUTH owns one purpose-aware challenge service and persisted TCU verification for registration and later IDV verification. The IDV revision removes its duplicate code tables and verifier. |
| Build order | Team (issue #103) | Registration, sign-in, and recovery exist. The shared `VerificationChallengeService`, `ITcuVerificationReader`, `ICurrentUser`, and the volunteer-access provider do not; IDV's build adds them first as AUTH-owned commits (a refactor out of `RegistrationCode` and `EfAuthRepository`, then the shared code), reviewed by the AUTH owner, before the IDV commits. |
| Annual expiry and legacy event scope (#150) | AUTH, INF and ADM owners | Existing code does not enforce `BR-volunteer-role-lifecycle` annual expiry and can report an expired global role as `ROLE_ACTIVE`. The [AUTH legacy-role migration decision and mechanics](AUTH.md#legacy-volunteer-roles-without-an-event-id) are recorded, not implemented. IDV consumes the resulting `NONE`, `RESTRICTED`, or unavailable outcome; it does not infer approval from a legacy role. Reconcile its AUTH provider with the event-scoped lifecycle before claiming verification; annual cutoff and physical migration execution remain open. |
| Retired key: `CODE_EXPIRED` instead | AUTH owner (optional) | Resolved to the built behavior, `503 NOT_RECORDED`. `CODE_EXPIRED` would let a person recover without a failing retry; changing it later changes both purposes and their tests. |
| Sign-in email change | Authentication owner | `FR-AUTH-verification-ownership` requires verification to survive a sign-in email change, but AUTH.md has no operation for changing the sign-in email. The second half of IDV's Ownership test cannot run until one exists. |
| Email provider | Team / EAS | The `202` means provider acceptance only. A slow provider shows up as `503 EMAIL_NOT_SENT` with retry; no background resend is designed. |

---

## Working this document with your agent

_[Delegate: drafting the diagrams from your sketch and the use case; listing the existing files a class should extend; filling the contract rows' request and response fields; proposing the test row for each extension; drafting the rejected alternative for a decision you have already made; checking that every identifier this document cites exists in the document that owns it._

_Keep human: which side of the "would a wrong guess break something" line each detail falls on; every key decision; and the approval, which is a teammate's review of the pull request, not the drafter's own reading._

_**The specific failure to watch for: scope that nobody asked for.** An agent drafting a design adds what designs it has read usually have: an admin override, a retry queue, a status field, a notification "while we are here". Each looks reasonable and none is in your use case, and once it is in the design the agent will build it, test it, and you will maintain it. Read the sequence labels: every interaction should name the use case step it implements. An interaction with no step is either a missing requirement, which goes to your specification and your client, or scope creep, which comes out.]_

---

## The questions test (before you open the pull request)

_[Start a **fresh** agent session in plan mode, so it carries nothing from the session that drafted this document. Give it only the use case, the business rules it cites, your architecture-of-record's section 8, and this document, and ask:_

> _List every point you would still have to guess to implement `<UC-ID>`. For each, say what you would guess and whether a wrong guess could violate a requirement. Do not write code._

_For each item on its list, either fix this document or keep the guess and write one line saying why a wrong guess breaks no requirement. Paste the list, with your answer to each item, into the pull request description under How it was verified, inside a collapsed `<details><summary>Questions test</summary> … </details>` block so the description stays short. The design is ready when nothing on the list could break a requirement.]_

**Status for the 2026-11-04 stack revision:** run on 2026-11-04 against this revision, in a fresh read-only session given only the use case, its five business rules, architecture §8, and this document. It found 39 guesses and three points this document reserves for the team. Of the 20 that could break a requirement, 16 are fixed in this document and 4 are settled by a cited requirement or an open question already here. The list, with an answer to each item, is in the pull request description. The 2026-10-30 run answered the Spring Boot draft.
