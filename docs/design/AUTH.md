# Authentication Design

**Project:** ReFrog
**Team:** Team 3
**Area:** `AUTH`

> **Realizes:** `UC-AUTH-register-account`, `UC-AUTH-sign-in`, `UC-AUTH-recover-account`, `FR-AUTH-account-signup`, `FR-AUTH-password-policy`, `FR-AUTH-session-policy`, `FR-AUTH-password-recovery`, and the shared machinery required by `FR-AUTH-verification-code` and `FR-AUTH-verification-limits`
> **Depends on:** `BR-tcu-email-domain`, `FR-AUTH-enforce-permissions`, `FR-AUTH-verification-code`, `FR-AUTH-verification-limits`, `FR-AUTH-verification-ownership`, `FR-AUTH-volunteer-role`, `FR-AUTH-volunteer-lifecycle`, `FR-VAL-server-validation`, `FR-VAL-field-feedback`, `FR-VAL-preserve-input`, `FR-SAVE-confirmed-success`, `FR-SAVE-unknown-outcome`, `ROB-external-service-failure`, `SEC-audit-log`, `SEC-authentication-provider`, `SEC-session-expiration`, `SEC-transport-encryption`, `KD-own-accounts`, and `KD-tcu-it-stack`
> **See:** [Use cases](../requirements/use-cases.md#area-authentication-auth), [Specification](../requirements/software-requirements-specification.md), [Glossary](../requirements/project-glossary.md), and [Architecture of record](architectural-design.md) (§5.2, §8, §9.2)
> **Designed against:** `main` at `a00d249` plus the Authentication security decisions recorded in issue #79. Revised against `main` `ede1859`, 2026-11-19, for the contracts IDV relies on (issue #103): the TCU-verification reader, the shared challenge service's results, the volunteer-access provider, and the retired-key and cancellation behavior of the code already built. Where this revision and built code disagreed, the built code was kept.

---

## Overview

Authentication owns ReFrog account registration, sign-in, sign-out, password recovery, stable account identity, administrator recognition, trusted current-user state, shared email-verification challenges, and persisted TCU email verification. It is the `AUTH` area of the one ASP.NET Core Application and supplies pages to the hosted Blazor WebAssembly PWA (`KD-tcu-it-stack`, `KD-deployment-shape`). It uses ASP.NET Core Identity for password hashing, security stamps, roles, reset tokens, and cookie authentication; EF Core repositories isolate Microsoft SQL Server details behind application interfaces (`MNT-data-access-abstraction`). Authentication sends registration, affiliation-verification, and recovery messages only through the shared provider-neutral email adapter. IDV reads Authentication's persisted TCU verification and trusted access state, but continues to own shopping-eligibility decisions.

## Components and classes

```mermaid
classDiagram
    direction LR
    class RegisterPage {
        <<Blazor, new>>
        +submitRegistration()
        +submitCode()
        +resendCode()
    }
    class SignInPage {
        <<Blazor, new>>
        +signIn()
        +signOut()
    }
    class RecoverAccountPage {
        <<Blazor, new>>
        +requestRecovery()
        +resetPassword()
    }
    class AuthEndpoints {
        <<ASP.NET Core, new>>
    }
    class RegistrationService {
        +start(email, password, requestId)
        +verify(registrationId, code)
    }
    class SessionService {
        +signIn(email, password)
        +signOut()
    }
    class RecoveryService {
        +request(email)
        +reset(email, token, newPassword)
    }
    class VerificationChallengeService {
        +request(purpose, ownerId, email, requestId)
        +verify(purpose, ownerId, code)
    }
    class TcuVerificationReader {
        <<interface>>
        +forAccount(accountId)
    }
    class CurrentUser {
        +accountId()
        +isAdministrator()
        +currentVolunteerAccess()
    }
    class VolunteerAccessStateProvider {
        <<interface>>
        +currentState(accountId)
    }
    class AuthRepository {
        <<interface>>
    }
    class EmailSender {
        <<shared interface>>
        +send(message)
    }
    class TimeProvider {
        <<injected>>
    }

    RegisterPage --> AuthEndpoints
    SignInPage --> AuthEndpoints
    RecoverAccountPage --> AuthEndpoints
    AuthEndpoints --> RegistrationService
    AuthEndpoints --> SessionService
    AuthEndpoints --> RecoveryService
    RegistrationService --> VerificationChallengeService
    RegistrationService --> AuthRepository
    RecoveryService --> AuthRepository
    VerificationChallengeService --> AuthRepository
    VerificationChallengeService --> EmailSender
    RecoveryService --> EmailSender
    RegistrationService --> TimeProvider
    SessionService --> TimeProvider
    RecoveryService --> TimeProvider
    CurrentUser --> VolunteerAccessStateProvider
    CurrentUser --> AuthRepository
    TcuVerificationReader --> AuthRepository
```

- `src/Frontend/ReFrog.Client/Features/Authentication/RegisterPage.razor` (new): registration, code entry, resend timing (the resend button stays disabled until the server's `resendAvailableAt` and shows that time in `America/Chicago`; the client does not repeat the spacing rule), field feedback, and preserved valid input. Its state and server calls live in `RegistrationForm`.
- `src/Frontend/ReFrog.Client/Features/Authentication/SignInPage.razor` (new): sign-in, safe credential failure, unavailable retry, and return-path handling. Sign-out is exposed from the authenticated account navigation.
- `src/Frontend/ReFrog.Client/Features/Authentication/RecoverAccountPage.razor` and `ResetPasswordPage.razor` (new): recovery acknowledgement and reset-token completion without account enumeration.
- `src/Backend/ReFrog.Server/Features/Authentication/AuthEndpoints.cs` (new): maps the API contract below to services. It never accepts an account ID, role, verification status, or administrator flag from the browser.
- `RegistrationService` (new): validates registration, hashes the pending password, coordinates registration challenges, creates the Identity account only after successful code verification, and creates TCU verification for an exact `tcu.edu` registration email in the same transaction.
- `SessionService` (new): validates credentials through ASP.NET Core Identity, applies lockout, issues the correct cookie lifetime, signs out, and records administrator sign-in attempts.
- `RecoveryService` (new): returns the same acknowledgement for all recovery requests, applies recovery request limits, issues a 30-minute Identity reset token for existing accounts, resets the password, and rotates the security stamp.
- `VerificationChallengeService` (new, owned by AUTH): the only implementation of six-digit email-code generation, HMAC verification, key versions, expiry, resend invalidation, attempt limits, request limits, idempotent send actions, and delivery outcomes. It supports `ACCOUNT_REGISTRATION` and `TCU_AFFILIATION` purposes. Its contract is under "Shared challenge service contract" below.
- `ITcuVerificationReader` (new, owned by AUTH): the only way another area reads persisted TCU email verification. `forAccount(accountId)` returns whether the account is verified, its `verifiedAt`, and the `expiresAt` of the account's live `TCU_AFFILIATION` challenge (not consumed, not superseded, fewer than five failures, and before `expires_at`), or none. It never returns the verified email address for display. A failed read throws the shared unavailable exception; it never answers "not verified". Callers never read the tables directly (`MNT-data-access-abstraction`).
- `ICurrentUser` / `CurrentUser` (new): derives the stable account ID and administrator role only from the validated server principal and current database state. It asks `IVolunteerAccessStateProvider` for `ROLE_ACTIVE`, `NONE`, `RESTRICTED`, or unavailable; it never trusts browser claims for current authorization.
- `IVolunteerAccessStateProvider` and `IEventVolunteerAccessProvider`: AUTH reads live restriction and the event-scoped grant. The argument-free entry point resolves the current event for IDV. The event-specific entry points support a trusted event ID, a caller-owned lock, and historical evidence for the exact generation. The [legacy-role migration decision](#legacy-volunteer-roles-without-an-event-id) governs existing unscoped roles.
- `IAuthRepository` and EF Core implementation (new): own AUTH persistence and hide SQL Server/Identity storage details from services.
- `IAccountEmailDirectory` / `EfAccountEmailDirectory` (new, read-only, #134): returns the emails of the given account IDs, so ADM's administrator-only 6a1 preview (`UC-ADM-manage-shifts`) can name affected volunteers without reading AUTH's tables. An unknown ID is left out of the answer. It grants nothing and is not an authorization check.
- `IEmailSender` (shared interface, new if no earlier area creates it): provider-neutral; the production adapter remains unresolved under `OI-25`. Verification codes and reset links are email-only and are never placed in the in-app inbox.
- .NET `TimeProvider` (injected): the only source of current time for codes, rolling limits, reset expiry, cookie/session boundaries, and tests.

**Registration build note (issue #79).** The repository layout is `src/Frontend` and `src/Backend`. In the first registration increment, `RegistrationCode` owns code generation and versioned HMAC checks, while `EfAuthRepository` enforces challenge limits and completion inside SQL Server transactions. The separate shared `VerificationChallengeService` shown above is not yet present; IDV must reuse one AUTH-owned implementation when its flow is built. IDV's build (issue #103) extracts it from `RegistrationCode` and `EfAuthRepository` in a refactor commit with no registration behavior change, then adds `ITcuVerificationReader`, `ICurrentUser`, and `IVolunteerAccessStateProvider`, and moves VOL's role-name constants to AUTH. Local development uses the shared SMTP adapter with Mailpit, which captures messages for inspection and never delivers real email. The repository also contains `MicrosoftGraphEmailSender` as a candidate adapter; it is not approved or selected for production while `OI-25` is open. An unconfigured non-development deployment reports delivery unavailable. Registration issues the administrator session when bootstrap assigns that role, as clarified for `UC-AUTH-register-account` step 8. The registration client keeps one request ID per form fill and reuses it only when no server answer arrived.

**Shared service build note (issue #103).** Built as designed, with these details the design left open:

- `VerificationChallengeService` (`VerificationChallenges.cs`) owns delivery and the `TCU_AFFILIATION` request and verify; `EfVerificationChallengeStore` owns the owner-keyed limits, supersession, failure counting, and consumption for both purposes. `EfAuthRepository` keeps only registration's own steps. `VerificationCode` (formerly `RegistrationCode`) hashes `purpose:ownerId:challengeId:code`; registration's existing hashes still verify. The code values live once in `VerificationPolicy`.
- A serializable `TCU_AFFILIATION` request that loses a SQL Server deadlock (1205) or a unique-index race (2601, 2627) is retried up to three times, so the loser answers with the cooldown or the replay rather than "not recorded". Rejected: lock hints, which this design rejects.
- A failure before the operation's first write is **state unavailable**; after it, **not recorded**.
- For `TCU_AFFILIATION`, a provider acceptance whose outcome cannot be recorded is **send not confirmed** (IDV.md); registration still answers not recorded there, as built.
- For `TCU_AFFILIATION`, a code matching a superseded or consumed challenge of the same account is **expired** and counts no failure (IDV.md API contract). Registration keeps its built behavior, counting it as a wrong code; aligning the two is a candidate follow-up.
- Registration completion uses the shared `TcuEmailAddress.HasExactTcuDomain`, which requires exactly one `@`.
- The role-name constants stay in `VolunteerAuthorization` (developer decision), not moved to AUTH as the registration build note planned.
- `ICurrentUser.AccountId` comes from the cookie-validated principal; `isAdministrator()` was not added, because no use case built here needs it.

### Recovery implementation

For issue #126, `RecoveryTokenProvider` adapts Identity's `DataProtectorTokenProvider<AuthAccount>` payload to injected `TimeProvider`, retaining the framework's protected timestamp/account/purpose/security-stamp format. Validation rejects the exact expiry instant (`FR-AUTH-password-recovery`). Identity's default provider directly reads the system clock and accepts the expiry instant, so the recovery-specific provider replaces it only for password resets. `RecoveryTokenProviderTests` checks format compatibility in both directions as well as expiry and ownership.

`AuthCookieValidation` validates the security stamp and rebuilds current roles on every request, including when the injected clock has not advanced. It preserves the existing cookie expiry and lets the cookie handler apply its configured renewal policy. Failed state reads produce `503 AUTHENTICATION_UNAVAILABLE` without clearing the cookie (§8.2.1). `SessionFlowTests` covers immediate stamp invalidation, current roles, ordinary absolute expiry, and unavailable-state retry.

`IRecoveryRepository` is implemented by `EfRecoveryRepository`. Recovery requests hold a serializable transaction and obtain the matching account's write lock through a no-op EF conditional update before checking accepted-delivery history and invoking the delivery callback. Refused and unconfirmed sends roll back; accepted sends add a `RecoveryRequest`. Password resets use Identity's password validators and optimistic account concurrency inside one transaction, including its security-stamp rotation. Concurrent resets have one winner.

The developer's November 18, 2026 verification feedback adds confirmation to `UC-AUTH-recover-account` extension 5a and `FR-AUTH-password-recovery`. `ResetPasswordPage` displays `FR-AUTH-password-policy` beside the password input and collects `confirmPassword`. `RecoveryForm` provides immediate mismatch feedback; `RecoveryService` authoritatively checks confirmation before calling the repository and returns `422 VALIDATION_FAILED` with a `confirmPassword` field message. Identity remains responsible for password complexity. Both entered values survive validation/save failure and are cleared on completion.

### Shared challenge service contract

This is the contract IDV codes against (issue #103). It generalizes what registration already does; registration's behavior does not change.

- **One email-domain check.** The exact-domain rule (`BR-tcu-email-domain`) is one AUTH-owned check. Registration calls it to decide whether completion writes TCU verification, replacing the inline suffix test in `EfAuthRepository`. The challenge service calls it, with the lenient TCU-address shape check in [IDV.md](IDV.md) Key decisions, before a `TCU_AFFILIATION` request writes anything, and returns an invalid-email outcome. No caller repeats either check. Registration's own sign-in email shape check is unchanged.
- **Code values.** Code length, the ten-minute lifetime, and every limit are the service's single set of values from `FR-AUTH-verification-code` and `FR-AUTH-verification-limits`. Callers set none of them.
- **Purpose and owner.** `request(purpose, ownerId, email, requestId)` and `verify(purpose, ownerId, code)`. The owner is the pending registration for `ACCOUNT_REGISTRATION` and the account for `TCU_AFFILIATION`. The HMAC input is `purpose:ownerId:challengeId:code` with the actual purpose; registration's existing hashes already use the literal `ACCOUNT_REGISTRATION`, so they still verify.
- **Results, not HTTP.** The service returns outcomes and each area maps them to its own responses. The outcomes are registration's existing set (`RegistrationOutcome` in `IAuthRepository.cs`) applied per purpose: issued, replayed, request ID reused, limited (with `retryAt`), invalid code, expired code, and saved, plus **already verified** and **invalid email** for `TCU_AFFILIATION`. A request result carries `expiresAt`, `resendAvailableAt`, and the recorded `send_outcome`. Failures are three distinct results, never one: **state unavailable** (a read failed before anything was written), **not recorded** (the transaction did not commit, so nothing was saved; this includes a retired key version), and **send not confirmed** (the challenge committed and is live, but the send failed, timed out, or its outcome could not be recorded). IDV maps them to `ACCESS_UNAVAILABLE`, `NOT_RECORDED`, and `EMAIL_NOT_SENT`.
- **Message content.** The affiliation email uses registration's message: the code only, with no time or expiry in it. If a time is ever added, it is shown in `America/Chicago` on a 12-hour clock (§8.2.2).
- **Antiforgery.** There is no app-wide antiforgery filter. Every cookie-authenticated state-changing endpoint validates the token itself, as sign-out and `AdminShiftEndpoints` do, and answers `400 ANTIFORGERY_INVALID`. The browser gets the token from `GET /api/v1/auth/antiforgery`.
- **Affiliation verification writes the record.** For `TCU_AFFILIATION`, a matching code is consumed and `TCU_EMAIL_VERIFICATION` is written for the owning account in one transaction (§8.2.8); a failure rolls back both.
- **Already verified.** A `TCU_AFFILIATION` request for an account that already has `TCU_EMAIL_VERIFICATION` returns already verified and writes nothing. The check runs inside the serializable code-request transaction, so two concurrent requests cannot both pass it.
- **Limits by owner.** The cooldown, hourly request limit, per-code failures, and the rolling 15-minute failure budget count by owner, so a `TCU_AFFILIATION` account is limited as registration counts a pending registration (`FR-AUTH-verification-limits`). The per-destination-email hourly limit counts challenges of both purposes.
- **Retired key version.** A challenge whose key version is no longer configured returns not recorded (`503 NOT_RECORDED` at the endpoint) and counts no failure, as registration already does. The person recovers by requesting a new code.
- **Request cancellation.** The send and the outcome write use the request's cancellation token, as registration already does. If the browser disconnects during the send, the recorded outcome can stay empty: a same-`requestId` retry then returns `EMAIL_NOT_SENT` and sends nothing, and the code still occupies the live slot until the person resends after the cooldown.
- **Unavailable by stage.** If the cookie check cannot read account state, the app-wide handler answers `503 AUTHENTICATION_UNAVAILABLE` before any area code runs. A failure inside an area's own read of `ICurrentUser`, `IVolunteerAccessStateProvider`, or `ITcuVerificationReader` is that area's unavailable response; IDV and VOL use `503 ACCESS_UNAVAILABLE`.

Deployment configuration supplies `Authentication:PublicBaseUrl`, the trusted HTTPS application base URL used for recovery links. Request host headers never supply that origin. An absent or invalid value prevents dispatch and logs a safe operational failure while preserving the public acknowledgement. The `/reset-password` link carries email and token in its fragment, which is read into client memory and removed from browser history before submission. Tokens do not cross the HTTP URL/logging boundary. The public response is `RecoveryAcknowledgement(message)`; reset completion is `PasswordResetResponse(passwordChanged)` in the shared envelope. Signed-in callers receive `403 ALREADY_SIGNED_IN` on both recovery operations.

## Shared API envelope

AUTH establishes the architecture §8.2.3 envelope used by every area:

```text
ApiResponse<T> = {
  data: T | null,
  error: {
    category: VALIDATION | AUTHORIZATION | UNAVAILABLE | UNEXPECTED,
    code: stable machine-readable code,
    message: safe user-facing text,
    fields: { fieldName: message } | null,
    retryAt: ISO-8601 timestamp | null
  } | null
}
```

Exactly one of `data` or `error` is non-null. Timestamps are ISO-8601 instants; the Blazor client displays them in `America/Chicago`. Unexpected failures use a correlation identifier in server logs but return no stack trace, connection detail, credential, email, code, token, or personal data.

## API contract

| Operation | Caller/access | Request | Success | Errors |
|---|---|---|---|---|
| `POST /api/v1/auth/registrations` | Signed-out browser | `email`, `password`, client-generated `requestId` | `202`: opaque `registrationId`, `expiresAt`, `resendAvailableAt` after provider acceptance. Retrying the same request returns the stored outcome and never creates another pending registration or send | `422 VALIDATION_FAILED`; `409 EMAIL_ALREADY_REGISTERED`; reused request ID with changed input: `409 REQUEST_ID_REUSED`; `429 TOO_MANY_REQUESTS` with `retryAt`; `503 EMAIL_NOT_SENT`; `503 NOT_RECORDED`; already signed in: `403 ALREADY_SIGNED_IN` |
| `POST /api/v1/auth/registrations/{registrationId}/codes` | Signed-out browser continuing the same registration | client-generated `requestId` | `202`: original or new `expiresAt`, `resendAvailableAt` | `404 REGISTRATION_NOT_FOUND`; `409 REGISTRATION_COMPLETED`; `429 TOO_MANY_REQUESTS`; `503 EMAIL_NOT_SENT`; `503 NOT_RECORDED`; `403 ALREADY_SIGNED_IN` |
| `POST /api/v1/auth/registrations/{registrationId}/verification` | Signed-out browser | six-digit `code` | `200`: account summary and authenticated cookie; `tcuEmailVerified` reflects the exact-domain registration rule | `422 VALIDATION_FAILED`, `CODE_INVALID`, or `CODE_EXPIRED`; `429 TOO_MANY_REQUESTS`; `409 REGISTRATION_COMPLETED`; `503 NOT_RECORDED`; `403 ALREADY_SIGNED_IN` |
| `POST /api/v1/auth/session` | Signed-out browser | `email`, `password`, optional local `returnPath` | `200`: account summary and authenticated cookie | `401 INVALID_CREDENTIALS` for unknown email, wrong password, or lockout; `503 AUTHENTICATION_UNAVAILABLE` |
| `DELETE /api/v1/auth/session` | Signed-in account; antiforgery required | none | `200`: `{ signedOut: true }` in the shared envelope; current cookie invalidated | `401`; `400 ANTIFORGERY_INVALID`; `503 SIGN_OUT_UNAVAILABLE` |
| `GET /api/v1/me/session` | Signed-in account | none | `200`: account ID, display-safe email, `isAdministrator`; no password, role source, or secrets | `401`; `503 AUTHENTICATION_UNAVAILABLE` |
| `POST /api/v1/auth/recoveries` | Signed-out browser | `email` | Always `202` with the same acknowledgement. Existing accounts receive at most one accepted message per 60 seconds and five per rolling hour per destination email | Malformed request shape: `422`; unexpected server failure: safe `5xx`. Account existence and delivery outcome are never disclosed |
| `POST /api/v1/auth/password-resets` | Signed-out browser | `email`, opaque `token`, `newPassword`, `confirmPassword` | `200`: password changed and prior sessions invalidated | `422 VALIDATION_FAILED` or `RESET_TOKEN_INVALID`; `503 NOT_RECORDED` |

The `returnPath` is accepted only when it is a local application path; otherwise the client returns to the account view. Public credential and recovery failures do not distinguish registered from unregistered emails except registration extension 3a, which explicitly directs an already-registered person to sign in or recover.

## Sequences

### UC-AUTH-register-account

```mermaid
sequenceDiagram
    actor U as Person
    participant UI as RegisterPage
    participant API as AuthEndpoints
    participant RS as RegistrationService
    participant VS as VerificationChallengeService
    participant DB as SQL Server
    participant E as IEmailSender

    U->>UI: Enter email and password (steps 1-2)
    UI->>API: POST registrations (steps 2-4)
    API->>RS: start(email, password, requestId)
    RS->>DB: validate uniqueness; save pending registration and password hash
    RS->>VS: request(ACCOUNT_REGISTRATION, pendingId, email, requestId)
    VS->>DB: transaction: limits, supersede prior code, insert HMAC challenge
    VS->>E: send code after commit (step 4)
    API-->>UI: 202 registrationId, expiry, resend time
    U->>UI: Enter code (step 5)
    UI->>API: POST registration verification
    API->>RS: verify(registrationId, code)
    RS->>VS: verify challenge
    VS->>DB: atomic conditional consume
    RS->>DB: transaction: create Identity account; if exact tcu.edu create TCU verification; complete pending registration
    RS-->>API: account and affiliation state (steps 6-7)
    API-->>UI: 200 and authenticated cookie (step 8)
```

Registration completion uses a SQL Server transaction. A unique normalized-email index and a unique completed-account reference prevent concurrent completion from creating two accounts. A failed account or TCU-verification write rolls back the whole completion and creates no session.

### Manual volunteer approval claim

`UC-ADM-grant-volunteer-access` 4b adds an AUTH claim step after a successful credential check in `SessionService`. Use the stored, registration-verified sign-in email and stable account ID. Apply the approval only while its original event remains current and eligible and AUTH confirms the approval is unrevoked and the account unrestricted. Claim, role, applicable existing VOL pending-claim confirmations and grant audit use the shared transaction in [ADM.md](ADM.md#uc-adm-grant-volunteer-access-add-a-volunteer-by-email). A new grant is audited under the original approving administrator at claim time.

Successful authentication keeps HTTP `200`. Include an optional `volunteerApprovalClaim` outcome with `GRANTED`, `ALREADY_ACTIVE`, `NOT_RECORDED` for a known claim failure, or `OUTCOME_UNKNOWN` when commit may have succeeded. Omit the field when no eligible claim is found. Signal known failures separately from sign-in and offer another credential sign-in. An unknown outcome remains unconfirmed. Protected checks continue to read authoritative access.

A later successful credential sign-in is the retry path. Registration, session refresh, and profile reads do not initiate a claim. The claim matches the verified sign-in email stored at claim time. An already-granted role remains bound to the stable account and original event.

**As built (#182):** `VolunteerEmailApprovalService` owns the normalized-email and approval-key locks, approval disposition, exact-attempt receipts and credential-sign-in claim. The administrator prepares an opaque confirmation before the final POST; it binds the server-observed account generation and retained approval-key revision, including absent keys. Claim takes the INF selector, normalized Identity key, stable account and approval key before VOL's deterministic shift locks. It increments the approval-key revision when an outstanding approval becomes claimed. `SessionService` preserves HTTP `200` and returns the optional claim outcome separately. A grant audit joins the claim transaction through ADM's shared audit contract and retains the approving administrator as actor.

### UC-AUTH-sign-in and sign-out

```mermaid
sequenceDiagram
    actor U as Registered user
    participant UI as SignInPage
    participant API as AuthEndpoints
    participant SS as SessionService
    participant ID as ASP.NET Core Identity
    participant DB as SQL Server

    U->>UI: Enter email and password (steps 1-2)
    UI->>API: POST session
    API->>SS: signIn(email, password)
    SS->>ID: password check with lockout enabled
    ID->>DB: read account and current admin role
    alt accepted
        SS-->>API: ordinary 30-day absolute or admin 4-hour sliding cookie
        API-->>UI: 200 account summary (steps 4-5)
    else unknown, wrong, or locked
        API-->>UI: 401 INVALID_CREDENTIALS (3a)
    end
    U->>UI: Sign out (6a)
    UI->>API: DELETE session with antiforgery token
    API->>SS: signOut()
    SS-->>UI: 200 signedOut; cookie invalidated
```

Five failed sign-in attempts produce a five-minute ASP.NET Identity lockout. Unknown-email, wrong-password, and locked responses are indistinguishable. Successful sign-in resets the failed-attempt count. Successful and unsuccessful administrator sign-in attempts create the audit events required by `SEC-audit-log`; ordinary-user attempts do not create general-purpose audit records.

### UC-AUTH-recover-account

```mermaid
sequenceDiagram
    actor U as Person
    participant UI as RecoverAccountPage
    participant API as AuthEndpoints
    participant RS as RecoveryService
    participant ID as ASP.NET Core Identity
    participant DB as SQL Server
    participant E as IEmailSender

    U->>UI: Enter email (steps 1-2)
    UI->>API: POST recoveries
    API->>RS: request(email)
    RS->>DB: normalize; check rolling delivery limits; look up account
    opt account exists and limit permits
        RS->>ID: create reset token with 30-minute lifetime
        RS->>E: send reset link
        RS->>DB: record accepted recovery request without token
    end
    API-->>UI: identical 202 acknowledgement (step 3)
    U->>UI: Open link; enter new password (steps 4-5)
    UI->>API: POST password-resets
    API->>RS: reset(email, token, password)
    RS->>ID: validate one-time token and password policy
    RS->>DB: transaction: replace password hash; rotate security stamp
    API-->>UI: 200; direct to sign-in (steps 6-7)
```

Recovery requests use at least 60 seconds between accepted sends and at most five accepted sends per rolling hour per normalized destination email. Refused, unknown-account, and failed-delivery requests still receive the same public acknowledgement. Reset tokens are never stored or logged. Rotating the security stamp invalidates every earlier cookie at its next security-stamp validation.

## Key decisions

**ASP.NET Core Identity is behind AUTH interfaces.** Identity owns password hashing, role records, security stamps, lockout counters, cookies, and reset-token cryptography. Application and IDV code depend on AUTH contracts, not Identity classes or EF entities. Rejected: custom password hashing and token formats, because the requirements do not justify owning security primitives already supplied by the selected framework.

**No account exists until registration verification succeeds.** A pending registration has its own GUID, normalized email, password hash, and lifecycle state, but it is not an Identity account and cannot sign in. Completion consumes the code and creates the Identity account atomically. Rejected: creating a disabled Identity account before verification, because `FR-AUTH-account-signup` explicitly says no account exists yet.

**AUTH owns persisted TCU email verification.** Registration and the later IDV profile flow both prove control through AUTH's purpose-aware challenge service and write the same account-owned verification record. IDV reads this record and combines it with current volunteer state to decide shopping eligibility. Rejected: an AUTH↔IDV persistence cycle solely so registration can create a record.

**Administrator bootstrap is deployment configuration.** A normalized allowlist contains the approved administrator sign-in emails. After a matching email is code-verified at registration, AUTH assigns the administrator role in the account-creation transaction. Configuration contains no password, token, or other secret. Removing an address prevents new assignment but does not silently remove an existing role; role removal is an audited administrator/governance operation. Rejected: seeded passwords and unaudited manual database edits.

The allowlist is only a bootstrap source, never continuing authorization evidence. Existing administrator access is revoked through the authorized, audited role-removal workflow, and every protected operation reads current server-side role state. If that removal workflow is delivered after the first AUTH increment, administrator revocation remains an explicit dependency on the Administration implementation rather than a configuration side effect.

**One cookie scheme, policy selected per principal.** Ordinary accounts receive a non-sliding 30-day absolute cookie. Administrator accounts receive a four-hour cookie renewed only after validated activity, producing the required four-hour inactivity limit. Every protected request validates the principal's security stamp and current server-side role state so sign-out, password reset, removal, and restriction affect the next request rather than waiting for ASP.NET Identity's default validation interval. Rejected: a never-expiring cookie and trusting a stale role claim until cookie expiry.

**Shared verification challenges use purpose and a constrained owner.** `ACCOUNT_REGISTRATION` sets `pending_registration_id`; `TCU_AFFILIATION` sets `account_id`. A SQL check constraint requires exactly one owner and the matching purpose, and both owner columns have real foreign keys. The HMAC input includes purpose, owner ID, challenge ID, and code, so a code cannot cross purposes or accounts. Codes use six cryptographically random decimal digits, HMAC-SHA-256 with versioned deployment keys, and constant-time comparison.

**Registration start is idempotent without making pending registration an account.** `PendingRegistration.start_request_id` is unique. Repeating the same ID and input returns its first send outcome; changing email or password under the same ID returns `REQUEST_ID_REUSED`. Different request IDs may create competing pending registrations for one normalized email, subject to the shared destination-email limits. The unique account-email constraint decides the winner at completion, so abandoned pending records do not block a legitimate registration indefinitely.

**SQL Server concurrency uses conditional writes and constraints.** A filtered unique index permits one unconsumed, unsuperseded challenge per `(purpose, subject_id)`. `(purpose, subject_id, request_id)` is unique for idempotent sends. Verification uses atomic conditional updates at the default isolation level: consuming the code, counting a wrong code (increment, and supersede on the fifth), and completing the pending registration each succeed only while the row is still in the expected state, so exactly one concurrent submission wins and the others see no row changed. Code requests (start and resend) run in a serializable transaction so the rolling request limits are counted exactly. Unique normalized account email prevents duplicate completion. Rejected: PostgreSQL lock syntax, raw SQL, and SQL Server lock hints in the repository or services.

**Send after challenge commit.** A challenge is committed before the email adapter runs. Delivery acceptance is then recorded. Failure or timeout leaves the new challenge live and prior challenges superseded, returns the documented unavailable outcome where disclosure is permitted, and never claims success. Same-request retries return the recorded outcome and never dispatch twice.

**Built code wins over the earlier IDV assumptions.** IDV's design assumed a retired key version would answer `CODE_EXPIRED`, and that the send would finish after a browser disconnect. Registration was built answering unavailable for a retired key and honoring cancellation, so this design keeps the built behavior for both purposes. Rejected: changing registration to match, because neither change is needed for IDV to work and both would change tested behavior. `CODE_EXPIRED` for a retired key would let a person recover without a retry that keeps failing; it remains a reasonable later change.

**Original volunteer-access implementation (issue #103).** The first provider mapped both Identity roles. #150 replaces the global role check with the event-specific grant while continuing to read the account-wide restriction from Identity.

### Legacy volunteer roles without an event ID

**Team decision recorded by Alexa Mercado, 2026-12-01, for #150.** This migration policy aligns AUTH with the event-scoped access contracts in [VOL.md](VOL.md#components--classes) and [ADM.md](ADM.md), supporting `UC-VOL-request-access`, `UC-ADM-review-volunteer-request`, and `UC-ADM-grant-volunteer-access` (`BR-volunteer-role-approval`, `BR-volunteer-role-lifecycle`, `FR-AUTH-volunteer-lifecycle`).

- Backfill an event ID only when existing approval evidence establishes that event.
- Otherwise require administrator review before granting event-scoped access.
- Preserve any explicit restriction; missing event scope alone must not create `RESTRICTED`.
- If authorization state cannot be established, return unavailable with retry and preserve saved state (architecture §8.2.1).

**Migration mechanics clarified by Alexa Mercado, 2026-12-01.** Existing volunteer accounts and roles are test data; there are no real legacy approvals to preserve. The saved volunteer access request is the approval record administrators review and approve through `UC-ADM-review-volunteer-request`. Merely having a saved request does not establish approval: any evidence used for backfill must establish the administrator's approval and the associated event. AUTH obtains request evidence through VOL's contracts, not direct table access.

For an unscoped role with no approval evidence, preserve the account and any explicit restriction. Return `NONE` when the records establish that the account is unrestricted and lacks event-scoped approval; return `RESTRICTED` when an explicit restriction applies. Grant no volunteer access until an administrator approves it. If required records cannot be read or contradict each other so authorization cannot be established, block the operation as unavailable, preserve saved state, and show “Unable to verify access—try again.” Do not convert that failure into `NONE` or infer a new restriction.

An unscoped `Volunteer` role alone is not evidence of approval for the current event, including for test accounts. This decision does not implement a migration, authorize deleting test accounts or request history, or resolve the remaining annual-cutoff, lifecycle-evidence, transaction, and locking dependencies in #150. Physical schema and migration execution details remain part of that build context.

**Recovery does not reveal account or delivery state.** Recovery always returns the same acknowledgement. Limits are applied internally, reset links go only to registered accounts, and email failures remain server-side diagnostic events. Rejected: returning `404`, `429`, or provider status from the public recovery endpoint.

### Event-scoped volunteer access for UC-VOL-request-access

**#150 implementation.** Depends on `FR-AUTH-volunteer-role`, `FR-AUTH-volunteer-lifecycle`, `FR-AUTH-shopping-eligibility`, `BR-volunteer-role-lifecycle`, `OI-22`, and architecture §§8.1, 8.2.1, 8.2.2, and 8.2.8. The role-only descriptions document the seam originally shipped in #149. This section describes the replacement.

**Read contract.** AUTH resolves access from the trusted stable account, account-wide restriction, and the grant for a trusted event ID. A public request cannot supply its own account or event scope. An explicit restriction wins even when the grant is valid or verification is retained. An unrestricted account has `ROLE_ACTIVE` only for a supported grant for the requested event before the configured cutoff, using the injected clock. At the cutoff and afterward, the ended grant yields `NONE` without waiting for the separate expiry write. An absent or revoked grant also yields `NONE` when state was established. A failed required read yields unavailable. When a known grant exists but INF cannot establish its cutoff, the role path is unavailable. No browser or stored cookie role can substitute for the server read.

**VOL contract.** Provide an event-specific read and a locked variant using the design names in [VOL.md](VOL.md#uc-vol-request-access-requesting-volunteer-access). The locked read exposes the AUTH-owned generation for the account/event pair so VOL can stamp and compare its request under the same lock. Report authoritative removal or expiry evidence separately from access and generation. For a historical approval, tie that evidence to the specific grant or generation and event being evaluated. An unrelated earlier lifecycle change or mere absence of a role does not establish that an approval legitimately ended. Grant and removal writers will maintain that evidence through their own use cases. AUTH and VOL must agree on the provenance available to the request projection before #151 implementation.

**Transaction contract.** The coordinated caller opens `SqlUnitOfWork.BeginAsync` and holds the INF current-event selector through the operation. `VolunteerAccessAccountLock` binds the request's AUTH context to the shared connection and enlists it before reading the affected account. Acquire the AUTH account lock before reading role, restriction, and generation, then allow VOL to take the request lock. Use one stable account lock even if an event-scoped grant row does not exist. Every coordinated access writer follows the same AUTH account lock contract. A locking call without the open shared transaction fails explicitly. The caller commits or rolls back, and the lock lasts until transaction end. Standalone AUTH and database creation keep their original independently configured connection.

**IDV compatibility.** Preserve the argument-free `ICurrentUser.CurrentVolunteerAccessAsync()` boundary. AUTH resolves any required event context through INF. IDV never chooses an event or returns `NO_CURRENT_EVENT`. For a confirmed absence of a current event, a known restriction still yields `RESTRICTED`. Otherwise an unrestricted account has no current volunteer grant and can qualify through persisted TCU verification. Preserve the existing combined-read failure contract: if AUTH cannot establish the required access state, throw `AccessStateUnavailableException`. IDV responds with `503 ACCESS_UNAVAILABLE` and retains verified state. A failed event lookup is distinct from a known absence. A future split that establishes restriction independently and permits the verified-email path without a volunteer read would need an agreed contract under §8.2.1.

**State ownership.** AUTH stores one row per account, event and generation, with optional grant and revocation times. The highest stored generation is current. A pair with no rows reads as generation zero. Older rows retain evidence for the matching request generation. The event ID is an INF-owned logical reference. The migration adds storage and preserves existing accounts and role records. There is no authoritative approval source to backfill for the existing test data documented in #174. An unscoped volunteer role alone yields no event access. Tests seed event-bound grants directly because the grant and removal writers, historical request store and expiry write have separate build scope.

| Coordination | Implementation |
|---|---|
| INF cutoff and existing event data | AUTH uses the confirmed [exclusive end-of-day cutoff](INF.md#volunteer-access-cutoff-proposal-for-150) for the grant's event. |
| Existing Identity `Volunteer` roles | Apply the merged [legacy-role decision](#legacy-volunteer-roles-without-an-event-id). Known missing approval evidence yields `NONE` for an unrestricted account. Unreadable or contradictory evidence yields unavailable. |
| VOL consumers | `GetVolunteerAccessForUpdateAsync` returns current access and generation. `GetVolunteerAccessEndForUpdateAsync` looks up proof for the exact event and generation. #151 owns request handling. #176 owns moving sign-up access inside its transaction. |

**Verification for #150**

The test sources are [EventVolunteerAccessTests](../../tests/ReFrog.Server.Tests/Authentication/EventVolunteerAccessTests.cs), [VolunteerAccessAccountLockTests](../../tests/ReFrog.Server.Tests/Authentication/VolunteerAccessAccountLockTests.cs), [CurrentUserTests](../../tests/ReFrog.Server.Tests/Authentication/CurrentUserTests.cs) and [AffiliationFlowTests](../../tests/ReFrog.Server.Tests/IdentityVerification/AffiliationFlowTests.cs). `UC-VOL-request-access` itself remains #151.

| Scenario | Planned evidence |
|---|---|
| Event scope and exact cutoff | SQL Server with a fixed clock. A bound grant is active for its event before cutoff, inactive at and after it, and never activates another event. A missing cutoff for a known grant does not yield active access. |
| Removal, restriction and query failure | SQL Server. Read revoked-access evidence separately from `NONE`. A restriction wins against an active grant. A required read failure stays unavailable. |
| Legacy data | SQL Server fixtures with and without authoritative event evidence. An unbound role cannot authorize, including after rollover. Assert the owner-approved result for unresolved legacy records. |
| Account lock and enlistment | SQL Server with two connections. Check missing-grant and existing-grant cases. Hold the first transaction at the VOL request boundary and assert a competing account update waits. Verify it can proceed after commit and rollback in separate tests. A locking lookup without an open shared transaction fails explicitly. |
| IDV compatibility | Test restricted, current grant, expired or different-event grant, and no current event for restricted and verified-unrestricted accounts. Verify an unavailable combined read gives `503 ACCESS_UNAVAILABLE` even with saved TCU verification. Rerun AUTH registration, session and recovery and IDV affiliation suites after the connection change. |

## Data model

```mermaid
erDiagram
    ACCOUNT ||--o{ ACCOUNT_ROLE : has
    ROLE ||--o{ ACCOUNT_ROLE : grants
    ACCOUNT ||--o| TCU_EMAIL_VERIFICATION : owns
    PENDING_REGISTRATION ||--o{ VERIFICATION_CHALLENGE : requests
    ACCOUNT ||--o{ VERIFICATION_CHALLENGE : requests
    VERIFICATION_CHALLENGE ||--o{ VERIFICATION_FAILURE : records
    ACCOUNT ||--o{ RECOVERY_REQUEST : requests

    ACCOUNT {
        uniqueidentifier id PK
        string normalized_email UK
        bool email_confirmed
        string password_hash
        string security_stamp
    }
    ROLE {
        uniqueidentifier id PK
        string normalized_name UK
    }
    ACCOUNT_ROLE {
        uniqueidentifier account_id FK
        uniqueidentifier role_id FK
    }
    PENDING_REGISTRATION {
        uniqueidentifier id PK
        string email
        string normalized_email
        string password_hash
        uniqueidentifier start_request_id UK
        string state
        datetimeoffset created_at
        uniqueidentifier account_id FK
    }
    VERIFICATION_CHALLENGE {
        uniqueidentifier id PK
        string purpose
        uniqueidentifier pending_registration_id FK
        uniqueidentifier account_id FK
        string normalized_email
        binary code_hmac
        int key_version
        uniqueidentifier request_id
        string send_outcome
        datetimeoffset created_at
        datetimeoffset expires_at
        int failed_attempts
        datetimeoffset consumed_at
        datetimeoffset superseded_at
    }
    VERIFICATION_FAILURE {
        uniqueidentifier id PK
        uniqueidentifier challenge_id FK
        datetimeoffset failed_at
    }
    TCU_EMAIL_VERIFICATION {
        uniqueidentifier account_id PK,FK
        string normalized_email
        datetimeoffset verified_at
    }
    RECOVERY_REQUEST {
        uniqueidentifier id PK
        uniqueidentifier account_id FK
        string normalized_email
        datetimeoffset accepted_at
    }
```

- ASP.NET Core Identity supplies the physical account, role, account-role, password, lockout, and security-stamp columns; the diagram shows only fields relevant to these use cases.
- Pending registration keeps the email as the person typed it, used as the send destination and as the new account's email; the normalized email is used only for uniqueness, limits, and matching. It stores a password hash, never plaintext. `account_id` is populated only on successful completion. Competing pending registrations are allowed, but all challenges for their normalized destination email share the same email request limit and the account's normalized email remains unique.
- A verification challenge has either `pending_registration_id` or `account_id`, never both. Foreign keys and a purpose/owner check constraint prevent orphaned or cross-purpose ownership.
- Verification challenges contain no plaintext code. `send_outcome` is `ACCEPTED`, `FAILED`, or temporarily null while dispatch outcome is unknown.
- TCU email verification is separate from account email confirmation and volunteer/admin roles. The normalized TCU email is not unique across accounts because verification ownership is account-specific.
- Recovery request rows support delivery limits but never store reset tokens. Token validity comes from ASP.NET Core Identity's protected token and security stamp.
- All stored timestamps are `datetimeoffset` values representing instants and all comparisons use injected `TimeProvider`.
- Retention and pruning remain governed by `OI-6`; no cleanup job or retention duration is added by this design.

## Reuse and cross-cutting rules

- **Security (§8.1):** HTTPS, secure HttpOnly same-site cookies, current server-side identity/roles, antiforgery on cookie-authenticated state changes, and safe credential failures.
- **Error/API (§8.2.1, §8.2.3):** shared `ApiResponse<T>` envelope and stable codes from the contract above.
- **Time (§8.2.2):** injected `TimeProvider`; machine-readable instants; Chicago display only in the client.
- **Code (§8.2.4):** one .NET solution convention and shared contracts; package versions and formatter/test layout are fixed when the first implementation PR confirms dependencies.
- **Validation (§8.2.5):** authoritative server validation names invalid fields and Blazor preserves other valid input. Passwords and codes are never echoed back.
- **Secrets (§8.2.6):** HMAC keys, email credentials, SQL connection strings, and data-protection keys come from deployment configuration/secret storage and match `.claude/settings.json` deny paths.
- **Logging (§8.2.7):** structured outcomes and correlation IDs only; never email, password, hash, code, HMAC, reset token, cookie, data-protection key, or unnecessary personal data.
- **Persistence (§8.2.8):** smallest complete transactions, conditional writes, and no reported success before commit.
- **Auditing (§8.2.9):** successful/failed administrator sign-in attempts and administrator role changes only; no audit history for ordinary registration, sign-in, recovery, or TCU verification.
- **Testing (§8.2.10):** fixed time, fake email adapter, synthetic accounts, real SQL Server integration tests, and accepted/rejected request coverage.
- **PWA caching:** authentication, current-session, verification, and recovery APIs are network-only. The service worker caches no credential response, email, verification state, token, or authenticated page payload; sign-out clears client-held authenticated view state.

## Tests

| Use case or contract | Level | Asserts |
|---|---|---|
| Registration main, non-TCU email | SQL Server integration | Pending registration and one accepted email are created; correct code creates exactly one account and session; no TCU verification row exists |
| Registration main, exact `tcu.edu` | SQL Server integration | Correct code atomically creates the account and persisted TCU verification and returns `tcuEmailVerified: true` |
| Registration not completed | integration | Before successful code verification no Identity account exists and sign-in fails |
| Registration 3a duplicate | integration | Registered normalized email returns `409`, creates no pending registration/account/email, and preserves the existing account |
| Registration 3b validation | unit + Blazor component | Email/password policy errors name fields; valid input remains; no persistence or email occurs |
| Registration 4a limits | integration | 59 seconds is refused and 60 seconds accepted; sixth rolling-hour request per subject or destination is refused with latest retry time |
| Registration 4b delivery failure | integration | Failure/timeout returns `EMAIL_NOT_SENT`; challenge stays live; same request ID never dispatches again; no account exists |
| Registration start idempotency | integration | Same start request ID and input returns one pending registration/send; changed input under that ID is `REQUEST_ID_REUSED`; separate pending registrations for one email still obey the shared destination limit |
| Registration 5a code failures | integration | Malformed code does not consume attempts; wrong code does; fifth wrong invalidates; expired/superseded/used codes fail; no account is created |
| Registration 6a concurrency | SQL Server concurrency integration | Two correct concurrent completions create one account, one consumed challenge, and at most one TCU verification |
| Registration wrong-code concurrency | SQL Server concurrency integration | Concurrent wrong codes are each counted once; the fifth invalidates the code and no count is lost |
| Registration email as typed | integration | The code, any resend, and the returned account use the email as typed; uniqueness and limits use the normalized email |
| Registration resend timing | unit | The page keeps resend disabled until the server's `resendAvailableAt`, then allows it; no request is sent early |
| Registration 6b save failure | integration | Account/affiliation transaction failure creates no partial account, session, or completed registration |
| Shared code isolation | integration | A code cannot cross subject, purpose, email, registration, or account; replacement differs from the superseded code |
| Shared code idempotency | integration | Same request ID/email returns one outcome and sends once; same request ID with changed email is rejected |
| Sign-in main ordinary | integration | Correct verified credentials issue secure HttpOnly same-site cookie with 30-day absolute expiry and no sliding renewal |
| Sign-in main administrator | integration | Configured normalized admin email receives current admin role and a four-hour sliding inactivity cookie |
| Sign-in 3a and lockout | integration | Unknown email, wrong password, and locked account return identical `401`; fifth failure locks for five minutes; accepted at boundary after five minutes |
| Sign-in 3b unavailable | integration | Store failure returns unavailable, creates no cookie, and logs no credential/email |
| Sign-in 5a authorization | integration | Authentication remains valid while an unauthorized protected operation is denied without granting a role |
| Sign-out 6a | integration | Valid antiforgery sign-out invalidates the cookie; missing/invalid antiforgery is rejected; later protected request is `401` |
| Current user trust | integration | Request-supplied account/role values are ignored; ID and admin state come from validated principal plus current database/configuration |
| Existing volunteer state seam (#103 baseline) | unit | No volunteer role gives `NONE`; `Volunteer` gives `ROLE_ACTIVE`; `VolunteerRestricted` gives `RESTRICTED` even alongside `Volunteer`; a role read failure becomes unavailable, never `NONE`. This baseline does not verify the #150 migration policy below. |
| Legacy volunteer migration (#150, required before build verification) | SQL Server integration | Test-only unscoped roles grant no event access by themselves. Backfill requires saved administrator approval establishing the event; a pending request alone is insufficient. With readable, consistent records and no approval, preserve the account and return `NONE` if unrestricted or `RESTRICTED` for an explicit restriction. Unreadable or contradictory authorization evidence blocks the operation as unavailable, preserves saved state, and shows “Unable to verify access—try again.” No grant occurs before administrator approval. |
| Shared service refactor | SQL Server integration | After extracting `VerificationChallengeService`, every existing registration test passes unchanged, and a registration code issued before the refactor still verifies |
| TCU verification reader | SQL Server integration | Returns verified with `verifiedAt` for an account with `TCU_EMAIL_VERIFICATION`, not verified otherwise; returns the live `TCU_AFFILIATION` expiry and none for a consumed, superseded, five-failure, or expired code; a database failure throws unavailable |
| Retired key version | integration | A code under a key version no longer configured returns unavailable for both purposes and writes no failure row |
| Recovery main | integration | Known email gets one reset message and identical public `202`; correct token/password resets and invalidates prior sessions |
| Recovery 4a enumeration | integration | Unknown and known emails have the same status and response body; unknown sends nothing |
| Recovery limits | integration | Accepted messages are at least 60 seconds apart and no more than five/hour/email; refused requests still return identical `202` |
| Recovery 4b delivery failure | integration | Provider failure changes no password/session and returns the same public acknowledgement without logging email/token |
| Recovery 5a password | unit + Blazor component + integration | Every configured password boundary is enforced; the page shows policy guidance before submission; missing or mismatched confirmation names the field; correction reuses the valid reset token |
| Recovery 6a token | integration with fixed time | Token succeeds before 30 minutes; fails at 30 minutes; succeeds once only; invalid token changes nothing |
| Recovery 6b save failure | integration | Failed reset keeps old password and sessions valid and returns not recorded |
| Password storage | integration | Persistence contains ASP.NET Identity hash only; password never appears in response or logs |
| Administrator audit | integration | Successful and failed admin sign-in attempts are audited; ordinary attempts are not; audit contains no credential/email secret |
| Logging redaction | integration | Main and every failure path contain no email, password, hash, code, HMAC, token, cookie, or key |

## Changes to the architecture-of-record

- AUTH owns persisted TCU email verification and shared email-verification challenge machinery; IDV owns shopping eligibility and reads AUTH state.
- AUTH depends only on the shared email delivery channel; IDV depends on AUTH rather than owning a second code implementation.
- Architecture §8.2.3 adopts the shared `ApiResponse<T>` data/error envelope defined above.
- Administrator bootstrap comes from normalized deployment-configured emails and results in a current server-side administrator role after verified registration.

## Open questions and risks

| Item | Owner | Effect and resolution |
|---|---|---|
| Email provider (`OI-25`) | Team / EAS | The design and tests use `IEmailSender`; an EAS-approved production provider adapter and configuration are required before a live release. No provider is selected. |
| Data-protection key persistence | EAS / hosting owner | Cookies and reset tokens require shared durable ASP.NET Core data-protection keys across deployment restarts. Select the approved secret/key store with hosting; do not store keys in source or ordinary SQL tables. |
| `OI-6` retention | Client and TCU governance | Pending registrations, challenges, failures, recovery request history, account records, and TCU email verification have no approved retention durations. No deletion job is designed. |
| Volunteer lifecycle implementation (#150) | INF/VOL/ADM/AUTH/IDV owners | The event-scoped provider above enforces expiry at read time. The expiry write and administrator role writers remain separate. |
| Antiforgery on VOL's sign-up | VOL owner | `POST /api/v1/shifts/{shiftId}/assignments` does not validate antiforgery. It is a follow-up for VOL, outside issue #103. |
| Sign-in email change | AUTH owner | `FR-AUTH-verification-ownership` requires TCU verification to survive a sign-in email change, but no operation changes the sign-in email. Until one exists, IDV's ownership test runs only its first half. |
| Administrator allowlist ownership | EAS / ReFrog | Deployment documentation must name who may change the list. Configuration changes alone do not silently revoke existing administrator roles. |
| Identity dependency approval | Team / human reviewer | Before implementation adds or restores ASP.NET Core Identity or EF Core package references, a human must confirm the intended dependency and version under the project dependency rule. This gates package changes, not approval of this design. |

## Questions test status

Completed in a fresh session and reviewed with the team on 2026-11-04. It identified twelve implementation guesses. The team approved all resolutions: the TCU-domain rule and stale Google Sign-In statement were reconciled; sign-in lockout and recovery throttling were promoted into requirements; administrator bootstrap and revocation responsibilities were clarified; and package approval was recorded as an implementation prerequisite. The other findings were already fixed by the design or explicitly required: no pre-verification account, resend invalidation despite delivery failure, registration duplicate handling, current-role checks, atomic password reset, and safe administrator bootstrap. The pull request description must include the complete question-and-resolution list under **How it was verified**.
