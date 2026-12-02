# Administration Design

**Project:** ReFrog  
**Team:** Team 03  
**Area:** `UC-ADM`  

> **Realizes:** `UC-ADM-view-dashboard`, `UC-ADM-manage-shifts`, `UC-ADM-notify-volunteers`, `UC-ADM-review-volunteer`, `UC-ADM-review-volunteer-request`, `UC-ADM-grant-volunteer-access`, `UC-ADM-remove-volunteer-access`<br>
> **Depends on:** `BR-location-staffing`, `BR-event-schedule`, `BR-volunteer-assignment`; `FR-AUTH-enforce-permissions`, `FR-VAL-server-validation`, `FR-VAL-field-feedback`, `FR-SAVE-confirmed-success`, `FR-NOTIFY-preserve-business-state`; `SEC-role-based-access`, `SEC-audit-log`, `ROB-duplicate-submission`, plus the applicable requirements in the [specification](../requirements/software-requirements-specification.md).  
> **See:** [Use cases](../requirements/use-cases.md), [Software Requirements Specification](../requirements/software-requirements-specification.md), [Business Rules](../requirements/business-rules.md), [Architecture of record](architectural-design.md).  
> **Designed against:** `1bf931e`, which includes `UC-AUTH-sign-in` (#109) (`UC-ADM-manage-shifts` revision, issue #108). The other ADM sections were drafted before code existed and keep their earlier text apart from the `/api/v1` routes.

> **Volunteer access request review designed against:** `cd7846f` (#149). **Additional dependencies:** `BR-volunteer-role-approval`, `BR-volunteer-role-lifecycle`, `BR-shopper-verification`, `FR-AUTH-volunteer-role`, `FR-AUTH-volunteer-lifecycle`, `FR-AUTH-shopping-eligibility`, `FR-SAVE-unknown-outcome`, and the request model in [VOL.md](VOL.md#uc-vol-request-access-requesting-volunteer-access).

---

## Overview

The Administration (`ADM`) area lets authorized ReFrog organizers view a consolidated dashboard of volunteer coverage, donations and shopping across locations; configure shifts for the event; deliberately send volunteers a message about open shifts, and review new volunteers’ pending shift claims. It lives inside the Application container defined by [architecture section 5.1](architectural-design.md#51-containers) and implements the Administration component in [section 5.2](architectural-design.md#52-use-case-areas-and-components). It relies on cross-cutting Authentication for administrator identity and authorization, reads Volunteer Scheduling assignments and Donation and Shopping event records, reads the current event, its locations, and their operating hours through INF's `EventConfigService` ([INF.md](INF.md)), and calls the shared Notifications component for administrator-triggered delivery. **ADM owns shift definitions, each location's default volunteer count for an event, and review decisions. INF owns events, locations, and operating hours; VOL owns the `shift_assignment` records and controls all assignment status changes; Authentication owns accounts and roles. ADM never writes INF or VOL tables, and it does not own volunteer sign-ups, donation/shopping entry, authentication, or the email provider.** Edits to an existing assigned shift require an explicit safeguard: impacted volunteers must be shown before changes are confirmed; the client has not yet decided the notification policy for those edits.

## Components & classes

| Manual grant boundary | Status | Responsibility |
|---|---|---|
| Administrator grant page and `AdminVolunteerEmailApprovalEndpoints` | New, ADM | Present the current event, collect the email and confirmation, and reconcile an uncertain save. Reuse live administrator authorization and antiforgery. |
| `VolunteerEmailApprovalService` | New, AUTH-owned | Resolve the verified sign-in identity, manage approval storage, and coordinate immediate grant and sign-in claim through the shared access and transaction contracts. |
| `SessionService`, `EventConfigService`, `AssignmentService`, administrator audit | Reused boundaries | AUTH provides the sign-in hook, INF locks the selector, VOL confirms existing claims, and ADM supplies the administrator audit contract. |

| Removal component | Status | Responsibility |
|---|---|---|
| Administrator removal view and endpoints | New, ADM | Load an opaque target and its current state, confirm an available choice, and reconcile by original attempt ID. Reuse live admin authorization and antiforgery. |
| Removal coordinator | New, ADM | Orchestrate the operation through AUTH, VOL, INF and the existing ADM audit store in `SqlUnitOfWork`. |
| AUTH account/access and approval services | Extended contracts | Read and lock target identity and eligibility, own access generation and restriction, and revoke outstanding approvals. |
| VOL request and assignment services | Extended contracts | Enforce request generation and release held assignment capacity through the existing shift-lock contract. |

`UC-ADM-review-volunteer-request` adds a separate administrator view over VOL's access-request records. ADM authorizes and coordinates decisions through VOL and AUTH services and stages the audit entry. VOL remains the owner of request and assignment persistence, and AUTH remains the owner of role and restriction state.

| Request-review component | Status | Responsibility |
|---|---|---|
| `AdminVolunteerRequestEndpoints` and an administrator-only Blazor page | New, ADM | List, inspect, and explicitly submit an approval or decline. Reuse the admin route, authorization, antiforgery, and envelope conventions. |
| `VolunteerRequestReviewService` | New, ADM | Coordinate request review, AUTH, VOL, and the existing `IAdminAuditLog` in the shared `SqlUnitOfWork`. |
| `VolunteerAccessRequestService` and `AssignmentService` | Planned, VOL-owned | Supply pending-list and request-detail projections, lock and update the selected request, and confirm existing pending assignments for the relevant event on a role grant. |
| AUTH account/access contracts and `IAccountEmailDirectory` | Shared AUTH access work pending; email directory reused | Read permitted account details, lock the target account/access state and apply event-scoped grants. Request identifiers and event scope come from VOL and INF. |

```mermaid
classDiagram
    AdminVolunteerRequestPage --> AdminVolunteerRequestEndpoints
    AdminVolunteerRequestEndpoints --> AdminAuthorization
    AdminVolunteerRequestEndpoints --> VolunteerRequestReviewService
    VolunteerRequestReviewService --> EventConfigService
    VolunteerRequestReviewService --> VolunteerAccessRequestService
    VolunteerRequestReviewService --> AssignmentService
    VolunteerRequestReviewService --> AuthenticationAccess
    VolunteerRequestReviewService --> IAccountEmailDirectory
    VolunteerRequestReviewService --> IAdminAuditLog
    VolunteerRequestReviewService --> SqlUnitOfWork
```

These are **planned application boundaries**, not claims that the files already exist. They use the approved C# / ASP.NET Core, Blazor PWA, Entity Framework Core, and Microsoft SQL Server stack (`KD-tcu-it-stack`). Logical paths must follow the existing `src/Backend` and `src/Frontend` solution conventions. The email provider remains unresolved under `OI-25`.

```mermaid
classDiagram
    direction LR
    class AdminController {
        <<new>>
        +getDashboard()
        +sendOpenShiftNotice(audience)
        +listPendingVolunteers()
        +approveVolunteer(volunteerId)
        +denyVolunteerSignup(volunteerId, shiftId)
    }
    class AdminService {
        <<new>>
        +dashboardSummary()
    }
    class AdminShiftEndpoints {
        <<new>>
        +getShiftOptions()
        +setLocationStaffing(eventId, locationId, request)
        +createShift(request)
        +listShifts()
        +previewShiftChange(shiftId, request)
        +changeShift(shiftId, request)
        +removeShift(shiftId, expectedVersion)
    }
    class ShiftAdminService {
        <<new>>
        +GetOptionsAsync()
        +SetLocationDefaultAsync(eventId, locationId, count)
        +CreateAsync(request, actorId)
        +ListShiftsAsync()
        +AssessChangeAsync(shiftId, request)
        +ApplyConfirmedChangeAsync(shiftId, request, actorId)
        +RemoveAsync(shiftId, expectedVersion, actorId)
    }
    class EventConfigService {
        <<reused, INF>>
        +GetCurrentEventAsync() Event
        +GetCurrentEventForUpdateAsync() Event
        +GetLocationsForEventAsync(eventId) List~Location~
    }
    class AdminAuthorization {
        <<new seam, delegates to AUTH ICurrentUser>>
        +RequireAdministratorAsync() actorId
    }
    class AdminAuditLog {
        <<new, ADM-owned>>
        +RecordAsync(actorId, action, target)
    }
    class VolunteerReviewService {
        <<new, administration>>
        +listPending() List~PendingVolunteer~
        +approve(volunteerId)
        +deny(volunteerId, shiftId)
    }
    class ShiftService {
        <<new, administration / contract with VOL>>
        +FindSignupCandidatesAsync(now) List~Shift~
        +FindByIdAsync(shiftId) Shift
        +LockForAssignmentAsync(shiftId) Shift
    }
    class AssignmentService {
        <<reused, volunteer>>
        +ConfirmPendingAsync(volunteerId, eventId)
        +DenyPendingAsync(volunteerId, shiftId)
    }
    class AssignmentQueryService {
        <<reused, volunteer / read-only>>
        +isActive(shiftId, volunteerId) bool
        +CountsByShiftAsync(shiftIds) Map
        +CountsHeldByShiftsAsync(shiftIds) Map
        +ListHeldAsync(shiftId) List~HeldAssignment~
        +HasAnyAssignmentAsync(shiftId) bool
    }
    class AccountEmailDirectory {
        <<new, authentication / read-only>>
        +GetEmailsAsync(accountIds) Map
    }
    class AuthenticationAccount {
        <<reused, authentication>>
        +GetVolunteerAccessAsync(eventId) ROLE_ACTIVE|NONE|RESTRICTED
    }
    class AdminNotificationService {
        <<new>>
        +notifyOpenShifts(audience)
    }
    class AdminRepository {
        <<new, adm schema>>
        +readShiftDefinitions()
        +saveShift()
        +readLocationDefaults(eventId)
        +saveLocationDefault()
        +readActivityAggregates()
    }
    class VolunteerScheduling {
        <<reused / VOL>>
        +getAssignmentsAndCoverage()
        +listVolunteerRecipients(audience)
    }
    class DonationData {
        <<reused / DON>>
        +getCountsByLocation()
    }
    class ShoppingData {
        <<reused / SHP>>
        +getCountsByLocation()
    }
    class Notifications {
        <<reused / cross-cutting>>
        +send(recipientBatch, message)
    }
    AdminController --> AdminAuthorization
    AdminController --> AdminService
    AdminController --> AdminNotificationService
    AdminController --> VolunteerReviewService
    AdminShiftEndpoints --> AdminAuthorization
    AdminShiftEndpoints --> ShiftAdminService
    ShiftAdminService --> EventConfigService
    ShiftAdminService --> AdminRepository
    ShiftAdminService --> ShiftService
    ShiftAdminService --> AssignmentQueryService
    ShiftAdminService --> AccountEmailDirectory
    ShiftAdminService --> AdminAuditLog
    AdminService --> EventConfigService
    AdminService --> AssignmentQueryService
    VolunteerReviewService --> AssignmentService
    VolunteerReviewService --> AuthenticationAccount
    VolunteerReviewService --> Notifications
    AdminService --> AdminRepository
    AdminService --> VolunteerScheduling
    AdminService --> DonationData
    AdminService --> ShoppingData
    AdminNotificationService --> VolunteerScheduling
    AdminNotificationService --> AdminRepository
    AdminNotificationService --> Notifications
    AdminNotificationService --> AdminAuditLog
```

| Planned file / boundary | New or reused | Responsibility |
|---|---|---|
| `administration/AdminController` | New | Admin-only HTTP entry points for the dashboard, notifications, and volunteer review; delegates business decisions. *As built (#136):* the dashboard route is `src/Backend/ReFrog.Server/Features/Administration/AdminDashboardEndpoints`, a minimal-API route like `AdminShiftEndpoints` |
| `administration/AdminService` | New | Dashboard aggregation. *As built (#136):* `src/Backend/ReFrog.Server/Features/Administration/DashboardService` (`GetSummaryAsync`), reading INF's `EventConfigService`, ADM's `IShiftStore`, and VOL's `IAssignmentQueryService.CountsByShiftsAsync` |
| Admin dashboard page (Blazor, `src/Frontend/ReFrog.Client/Features/Administration/`) | New (#136) | `/admin/dashboard` (`AdminDashboardPage`, `DashboardView`): each location's coverage and shifts, unfilled ones flagged, no-activity locations labelled; a failed load says unavailable and offers a retry. The Account page links administrators to it |
| `src/Backend/ReFrog.Server/Features/Administration/AdminShiftEndpoints` | New | `/api/v1/admin` shift and location-staffing routes; checks request shape only and returns the shared envelope |
| `src/Backend/ReFrog.Server/Features/Administration/ShiftAdminService` | New | `UC-ADM-manage-shifts`: shift options, location default counts, create-shift validation against INF's event window and operating hours, idempotent create, and (PR 2) change preview and guarded edits |
| `src/Backend/ReFrog.Server/Features/Administration/ShiftService` | New (ADM-owned) | `FindSignupCandidatesAsync(now)`, `FindByIdAsync(id)`, `LockForAssignmentAsync(id)`; supplies stable shift IDs and UTC instants. The lock method uses parameterized SQL Server `UPDLOCK, HOLDLOCK` behind the persistence abstraction and joins VOL's EF Core transaction. *As built (#111):* returns `ScheduledShift` (shift id, event id and status, location id, UTC start and end, required count) through `IShiftStore` / `EfShiftStore`; the lock joins the transaction through `SqlUnitOfWork` (next row) and throws if none is open. |
| `src/Backend/ReFrog.Server/Persistence/SqlUnitOfWork` | New, shared (#111) | One SQL Server connection per request scope. A store opens the operation's transaction with `BeginAsync`; every area context that takes part is configured on `SqlUnitOfWork.Connection` and calls `EnlistAsync` before it reads or writes, so ADM's shift lock lasts until VOL commits. `AdmDbContext` uses it; VOL's context must too, and so must `AuthDbContext` and `InfoDbContext` before VOL's account and event locks can commit with the shift lock (VOL's sign-up build). ADM's reads join an open transaction; a transaction a caller leaves open is rolled back when the scope ends. ADM's own writes (shift and its audit entry, default and its audit entry) each run in one such transaction |
| `src/Backend/ReFrog.Server/Features/Administration/Persistence/AdmDbContext` | New | ADM's store in the `adm` schema with its own migration history, the same pattern as `InfoDbContext` (`src/Backend/ReFrog.Server/Features/Info/Persistence/InfoDbContext.cs`) |
| `src/Backend/ReFrog.Server/Features/Administration/AdminAuthorization` | New seam | `RequireAdministratorAsync` returns the acting account ID from the validated cookie plus a live role lookup (`UserManager.IsInRoleAsync`), the same check `SessionService.CurrentAsync` makes, never the cookie's role claim alone ([AUTH.md](AUTH.md), "Current user trust"). Signed out: `401 AUTHENTICATION_REQUIRED`; not an administrator: `403 ADMINISTRATOR_REQUIRED`; role state unreadable: `503 AUTHENTICATION_UNAVAILABLE`, never a guess (§8.2.1). If AUTH later provides a shared `ICurrentUser`, only this class changes |
| `src/Backend/ReFrog.Server/Features/Administration/AdminAuditLog` (`IAdminAuditLog`) | New, ADM-owned | Records an administrator change to shifts and location defaults in the same transaction as the change (§8.2.9). *As built (#111):* `Record` stages the entry on `AdmDbContext`, and the store's single `SaveChanges` commits it with the change (`SHIFT_CREATED`, `LOCATION_DEFAULT_SET`, and for 6a `SHIFT_CHANGED`, `SHIFT_REMOVED`). Administrator sign-in attempts stay in AUTH's own `IAdministratorSignInAudit` (#109); the two record different events and are not merged |
| `src/Backend/ReFrog.Server/Features/Info/EventConfigService` | Reused, INF-owned | The current event, its locations, and their weekly operating hours ([INF.md](INF.md)). ADM never reads `info` tables directly |
| Admin shift page (Blazor, `src/Frontend/ReFrog.Client/Features/Administration/`) | New | `/admin/shifts`: each location's hours and default volunteer count, saved per location (developer decision, #111: the use case's Associated Information has the administrator set it), and the create-shift form showing field errors with valid input kept; confirms only after `201` (`FR-SAVE-confirmed-success`). The Account page links administrators to it. *Added for 6a (#134):* the event's shifts with held counts, and an edit or removal that shows the affected volunteers before it can be confirmed. Changing any detail after a review asks for a new one, so what is confirmed is what was previewed (`ShiftChangeForm`) |
| `administration/VolunteerReviewService` | New (ADM-owned) | Reviews pending volunteers; approves the account and confirms all its pending claims in one transaction, or denies one claim; dispatches outcome message after commit |
| `src/Backend/Volunteer/AssignmentService` / `AssignmentQueryService` | Reused, VOL-owned | `ConfirmPendingAsync`, `DenyPendingAsync`, `CountsByShiftAsync`, and `IsActiveAsync`; ADM never edits VOL records directly |
| `src/Backend/ReFrog.Server/Features/Authentication/AccountEmailDirectory` (`IAccountEmailDirectory`) | New, Authentication-owned, read-only (#134) | Returns the account emails for a set of account IDs, so the 6a1 preview can name affected volunteers without ADM reading AUTH's tables. Only the administrator-only impact preview calls it |
| Authentication user account | Reused, Authentication-owned | Event-scoped `ROLE_ACTIVE`, `NONE`, or `RESTRICTED` access under `BR-volunteer-role-lifecycle`; approved role-grant paths are defined by `BR-volunteer-role-approval` |
| `administration/AdminNotificationService` | New | Explicit send action, audience selection, available-shift context, delivery result and retry behavior |
| `administration/AdminRepository` | New | Persistence for shift definitions, location default counts, and dashboard aggregates in the `adm` schema |
| Authentication/authorization | Reused, cross-cutting | Every ADM endpoint calls `AdminAuthorization` server-side |
| Volunteer Scheduling service | Reused, `VOL` | Own sign-ups, cancellations, assignments, assignment records and derived coverage (ACTIVE and PENDING counted separately) |
| Donation and Shopping services/read models | Reused, `DON`/`SHP` | Source-of-truth item activity used in dashboard totals |
| Notification delivery adapter | Reused, cross-cutting | Selected external delivery provider and its failure handling |

**Integration boundary fixed by VOL:** ADM uses `AssignmentQueryService.CountsByShiftAsync(shiftIds)` for active/pending counts, and VOL uses `ShiftService.FindSignupCandidatesAsync(now)`, `FindByIdAsync(id)`, and `LockForAssignmentAsync(id)`. `ShiftService` returns UTC instants; user-facing time is `America/Chicago`. One location-level `required_count` default is configured per event; a shift copies it at creation and may be overridden by an administrator. `ACTIVE + PENDING <= shift.required_count` must hold after every successful change. Assignment approval/denial goes through VOL's `AssignmentService`, never direct writes to `shift_assignment`.

## Sequence

### UC-ADM-grant-volunteer-access: Add a volunteer by email

**Designed against:** `cd7846f` (#149). **Realizes:** `UC-ADM-grant-volunteer-access`. **Depends on:** `BR-volunteer-role-approval`, `BR-volunteer-role-lifecycle`, `FR-AUTH-account-signup`, `FR-AUTH-volunteer-role`, `FR-AUTH-volunteer-lifecycle`, `FR-SAVE-confirmed-success`, `FR-SAVE-unknown-outcome`, `SEC-audit-log`, and architecture §8.

```mermaid
sequenceDiagram
    actor A as Administrator
    participant UI as Admin grant page
    participant ADM as ADM grant endpoints
    participant INF as INF EventConfigService
    participant AUTH as AUTH grant service
    participant VOL as VOL AssignmentService
    participant AUD as Administrator audit
    A->>UI: Open Add volunteer by email (1)
    UI->>ADM: Load authorized grant context (2)
    ADM->>INF: Resolve current event after admin authorization (2)
    ADM-->>UI: Event context and email form (2)
    A->>UI: Enter email and confirm (3)
    UI->>ADM: POST email and confirmation context (3)
    ADM->>ADM: Reauthorize, check antiforgery and validate email (4)
    ADM->>INF: Lock current event in shared transaction (4)
    ADM->>AUTH: Resolve verified sign-in account and lock approval key (4)
    alt One verified match eligible for grant (5)
        AUTH->>AUTH: Stage event-scoped role and approval (5)
        AUTH->>VOL: Confirm existing same-event pending claims (5)
        ADM->>AUD: Stage administrator grant audit (5)
        ADM->>ADM: Commit together (5)
        ADM-->>UI: Confirm granted access (6)
    else No eligible match (4b)
        AUTH->>AUTH: Stage outstanding event/email approval (4b)
        ADM->>AUD: Stage administrator approval audit (4b)
        ADM->>ADM: Commit together (4b)
        ADM-->>UI: Confirm approval awaits verified sign-in (4b)
    end
```

On a later successful credential check (4b), AUTH invokes the shared claim operation before issuing the session response. In one transaction, use the same INF selector lock, lock and re-read the authenticated account and approval, and check verified email, event, restriction, and revocation. For a claim that creates access, stage the role, claimed approval, same-event assignment confirmations and grant audit, then commit. If the role already exists for the same event, resolve an otherwise valid approval as claimed without replaying the grant or recording a duplicate grant audit. AUTH reports the claim separately from sign-in. See [AUTH sign-in integration](AUTH.md#manual-volunteer-approval-claim).

### UC-ADM-view-dashboard: View the event dashboard

```mermaid
sequenceDiagram
    actor A as Administrator
    participant UI as Admin web interface
    participant API as AdminController
    participant AUTH as Authorization
    participant ADM as AdminService
    participant LOC as EventConfigService (INF)
    participant VOL as Volunteer Scheduling
    participant DON as Donation records
    participant SHP as Shopping records
    A->>UI: Open dashboard (step 1)
    UI->>API: GET /api/v1/admin/dashboard
    API->>AUTH: requireAdministrator (step 2)
    alt Not an administrator (extension 2a)
        AUTH-->>API: Denied
        API-->>UI: 403 Forbidden (or 401 if not signed in)
        UI-->>A: Access denied
    else Authorized
        API->>ADM: dashboardSummary (step 3)
        ADM->>LOC: List configured locations
        ADM->>VOL: AssignmentQueryService.countsByShift(shiftIds) (ACTIVE and PENDING separately)
        ADM->>DON: Count donated items by location
        ADM->>SHP: Count shopped items by location
        alt Location has no recorded activity (extension 3a)
            ADM->>ADM: Keep location; set recorded counts to zero and label no activity
        end
        ADM->>ADM: held=ACTIVE+PENDING; open=max(required-held,0); mark shortage and pending approval separately (step 4)
        ADM-->>API: Per-location summary
        API-->>UI: 200 Dashboard data
        UI-->>A: Show counts and unfilled shifts
    end
```

The dashboard includes **every configured relevant location even when no donation or shopping records exist**. Counts represent stored records, not estimated physical inventory; the client said donated goods are not individually tagged. The exact definition of the event/date filter must use the approved event configuration, not an invented calendar window.

**As built (#136), volunteer coverage only.** `UC-DON-log-donation` and `UC-SHP-log-item-taken` are not built (release Spring) while this use case is release v1.0.0, so the developer decided to ship volunteer coverage first (issue #136). Donation and shopping counts are left out of the response and the page, not shown as zero (key decision 1, `FR-DISPLAY-unavailable-data`); the page says they are not recorded yet. They are added, with the DON and SHP calls in the sequence above, when those use cases are built. Where this document was silent, the build took these defaults:
- **Event:** the current event (planned or active) only, with no filter, since "approved event filter" is not defined. With no current event the route answers `409 NO_CURRENT_EVENT`, as `GET /shifts` does.
- **Coverage:** per shift, held is `ACTIVE` + `PENDING` and open is max(required − held, 0); a location's totals are its shifts' sums, so one shift's spare capacity never hides another's gap. A shift with an open slot is unfilled, and a location with an unfilled shift is highlighted (step 4). Pending sign-ups are shown as "awaiting approval" beside approved ones.
- **No activity (3a):** a location with no held sign-up, including one with no shifts, stays listed and is labelled "No activity yet". Every location of the event is listed, closed ones included and marked closed.
- **Sources:** any failure reading INF, ADM, or VOL makes the whole answer `503 UNAVAILABLE`; the page then says the data is unavailable and drops any earlier answer.
- **Privacy:** counts only; no volunteer id, name, or email.

**Presentation from the same answer (#186).** Without any new field, request, or server change, the page adds: a "Needs attention" card listing every unfilled shift soonest first (no time window, so no threshold is invented), marked with an icon and label as well as color, with a short entrance animation that runs once (well under five seconds, WCAG 2.2.2) and not under reduced motion; coverage by location and America/Chicago day as a heatmap of held ÷ required in five steps (under 25%, 25–49%, 50–74%, 75–99%, 100%), each cell also printing its share and counts; and tiles for sign-ups awaiting approval and approved volunteer hours (shift length × approved sign-ups). Location cards are the same size in an even grid, in the server's order, each showing its flag and a one-line summary (held of required, open); a "View insights" button opens that location's figures and shift list in a native modal `<dialog>` (focus stays inside it, Escape and Close both close it, focus returns to the button), so a location with many shifts no longer stretches its row. All figures are sums or orderings of the server's figures (`DashboardInsights`), and the server still decides which shift is unfilled (§8.2.4). Assumption until `OI-37`: which figures the client wants, and that volunteer hours count scheduled shift length, not attendance. Chart colors pass the team's palette validator (approved `#3f8f57`, awaiting `#8a63c7`; the earlier awaiting color read as gray at 2.4:1).

### UC-ADM-manage-shifts: Create and configure volunteer shifts

```mermaid
sequenceDiagram
    actor A as Administrator
    participant UI as Admin shift page
    participant API as AdminShiftEndpoints
    participant AZ as AdminAuthorization
    participant SVC as ShiftAdminService
    participant EVT as EventConfigService (INF)
    participant DB as ADM store (adm schema)
    participant AUD as AdminAuditLog
    A->>UI: Choose create shift (step 1)
    UI->>API: GET /api/v1/admin/shift-options (step 2)
    API->>AZ: RequireAdministratorAsync
    alt Not signed in or not an administrator (2a)
        AZ-->>API: Denied
        API-->>UI: 401, or 403 ADMINISTRATOR_REQUIRED
        UI-->>A: Access denied (2a1)
    else Administrator
        API->>SVC: GetOptionsAsync
        SVC->>EVT: GetCurrentEventAsync, GetLocationsForEventAsync
        SVC->>DB: Location default counts for that event
        API-->>UI: Event window, locations, weekly operating hours, default counts (step 2)
        A->>UI: Enter location, date, start, end, optional count; confirm (step 3)
        UI->>API: POST /api/v1/admin/shifts with requestId (step 3)
        API->>AZ: RequireAdministratorAsync (actor from the session)
        API->>SVC: CreateAsync (step 4)
        SVC->>EVT: Current event and the location's operating hours
        alt Invalid details (4a)
            SVC-->>API: Field errors
            API-->>UI: 422 VALIDATION_FAILED naming each field
            UI-->>A: Keep valid input; ask for corrections (4a1, back to step 3)
        else Valid details
            SVC->>DB: Begin transaction; insert shift (step 4)
            SVC->>AUD: Record shift creation in the same transaction
            alt Save failed (4b)
                DB-->>SVC: Rollback, nothing stored
                API-->>UI: 503 NOT_RECORDED
                UI-->>A: Shift not created; retry keeps the same requestId (4b1, 4b2)
            else Committed
                API-->>UI: 201 shift with UTC start and end
                UI-->>A: Shift is open for sign-up (step 5)
            end
        end
    end
```

**Location default count.** The use case's Associated Information has the administrator set each location's required volunteer count once per event; every new shift there starts with it.

```mermaid
sequenceDiagram
    actor A as Administrator
    participant API as AdminShiftEndpoints
    participant AZ as AdminAuthorization
    participant SVC as ShiftAdminService
    participant EVT as EventConfigService (INF)
    participant DB as ADM store (adm schema)
    participant AUD as AdminAuditLog
    A->>API: PUT /api/v1/admin/events/{eventId}/locations/{locationId}/staffing (Associated Information: required volunteer count)
    API->>AZ: RequireAdministratorAsync
    alt Not an administrator (2a)
        API-->>A: 401 or 403 ADMINISTRATOR_REQUIRED
    else Administrator
        API->>SVC: SetLocationDefaultAsync
        SVC->>EVT: Event and location exist
        alt Unknown event or location
            API-->>A: 404
        else Count not a positive integer (4a)
            API-->>A: 422 VALIDATION_FAILED (defaultRequiredCount)
        else Valid
            SVC->>DB: Upsert default in one transaction; existing shifts unchanged
            SVC->>AUD: Record the change in the same transaction
            API-->>A: 200, or 503 NOT_RECORDED on rollback (4b)
        end
    end
```

**Extension 6a: edit or remove a shift that has volunteers (built in the second pull request).**

```mermaid
sequenceDiagram
    actor A as Administrator
    participant UI as Admin shift page
    participant API as AdminShiftEndpoints
    participant AZ as AdminAuthorization
    participant SVC as ShiftAdminService
    participant VOL as AssignmentQueryService (VOL)
    participant AUTH as AccountEmailDirectory (AUTH)
    participant DB as ADM store (adm schema)
    participant AUD as AdminAuditLog
    A->>UI: Request change to an existing shift (6a)
    UI->>API: GET /api/v1/admin/shifts/{shiftId}/impact
    API->>AZ: RequireAdministratorAsync
    API->>SVC: AssessChangeAsync
    SVC->>VOL: ListHeldAsync, HasAnyAssignmentAsync
    SVC->>AUTH: GetEmailsAsync for the held volunteers
    API-->>UI: Affected volunteers; whether the change is permitted
    UI-->>A: Show affected volunteers before any confirmation (6a1)
    A->>UI: Confirm the change
    UI->>API: PATCH or DELETE /api/v1/admin/shifts/{shiftId} with expected version
    API->>AZ: RequireAdministratorAsync (actor from the session)
    API->>SVC: ApplyConfirmedChangeAsync or RemoveAsync
    SVC->>DB: Begin transaction; lock the shift row (the lock VOL takes)
    alt Version differs from the one previewed
        API-->>UI: 409 SHIFT_VERSION_STALE, nothing changed
    else Held volunteers and a count below held
        API-->>UI: 409 CAPACITY_BELOW_HELD, nothing changed
    else Held volunteers and a new location, date, or time, or a removal
        API-->>UI: 409 ASSIGNED_SHIFT_CHANGE_UNRESOLVED, nothing changed
    else Removal with CANCELLED or DENIED assignments on record
        API-->>UI: 409 ASSIGNED_SHIFT_CHANGE_UNRESOLVED, nothing changed
    else Permitted
        SVC->>DB: Update or delete the shift
        SVC->>AUD: Record the change in the same transaction
        API-->>UI: 200, or 503 NOT_RECORDED on rollback
    end
```

**What a change may do (developer decision, #134).** The use case leaves the outcome of 6a open (6a2, `OI-34`), so nothing here tells, moves, or cancels a volunteer:

| Shift state | Count at or above held | Count below held | New location, date, or time | Removal |
|---|---|---|---|---|
| Has held volunteers (`ACTIVE` or `PENDING`) | Saved | `409 CAPACITY_BELOW_HELD` | `409 ASSIGNED_SHIFT_CHANGE_UNRESOLVED` | `409 ASSIGNED_SHIFT_CHANGE_UNRESOLVED` |
| No held volunteers, `CANCELLED` or `DENIED` assignments on record | Saved | Saved (held is zero) | Saved, after the same checks as create (4a) | `409 ASSIGNED_SHIFT_CHANGE_UNRESOLVED`, so that history is not orphaned |
| No assignments at all | Saved | Saved (held is zero) | Saved, after the same checks as create (4a) | Deleted |

**Capacity and concurrency contract:** When configuring an event, an administrator sets a positive default maximum volunteer count for each location. Each new shift copies that location-event default into its `required_count`; admins may override individual shifts. The shift row is the lock VOL uses to serialize sign-ups and cancellations (`lockForAssignment`). Editing capacity to a number below the current **held** count (`ACTIVE + PENDING`) or deleting a shift with held assignments must be **rejected with `409 CAPACITY_BELOW_HELD` / `409 ASSIGNED_SHIFT_CHANGE_UNRESOLVED`**, with no partial write. Changing the location default affects only shifts created afterwards unless the team expressly defines another rule; existing shift capacities are not silently rewritten.

**Scope note:** The use case's main success flow only specifies *creation*. The extension mentions editing/removing already-assigned shifts but does not settle what notification, reassignment, or cancellation is allowed (`OI-34`). This design specifies the mandatory impact preview and **does not claim** approval for a destructive edit workflow. Until resolved, a change that would move or remove a shift with held volunteers is blocked after preview rather than silently applied; only its count may change, as the table above sets out. The build is split in two pull requests: the first delivers shift options, location default counts, and creation (main flow, 2a, 4a, 4b); the second delivers the shift list, impact preview, and guarded edit/remove (6a), because 6a needs VOL's assignment counts.

### UC-ADM-notify-volunteers: Notify volunteers of open shifts

```mermaid
sequenceDiagram
    actor A as Administrator
    participant UI as Admin web interface
    participant API as AdminController
    participant AUTH as Authorization
    participant SVC as AdminNotificationService
    participant VOL as Volunteer Scheduling
    participant MSG as Shared Notifications
    A->>UI: Choose notify about open shifts (step 1)
    UI-->>A: Select everyone or no sign-ups (step 2)
    A->>UI: Choose audience and confirm (step 3)
    UI->>API: POST /api/v1/admin/notifications/open-shifts
    API->>AUTH: requireAdministrator
    alt Not an administrator
        AUTH-->>API: Denied
        API-->>UI: 401/403
    else Authorized
        API->>SVC: notifyOpenShifts(audience) (step 4)
        SVC->>VOL: Resolve audience and open shift summary
        SVC->>MSG: Send using configured delivery channel
        alt Delivery unavailable / not accepted (extension 4a)
            MSG-->>SVC: Failure
            SVC-->>API: Send not confirmed
            API-->>UI: 503 NOTIFICATION_NOT_SENT
            UI-->>A: Not sent; retry after checking
        else Provider accepts delivery
            MSG-->>SVC: Accepted / provider reference
            SVC-->>API: Send accepted
            API-->>UI: 200 Accepted for delivery (step 5)
            UI-->>A: Notification submitted
        end
    end
```

**Delivery semantics:** A provider accepting a message does **not** prove that it reached every volunteer. Report provider acceptance accurately and log failures, avoiding a false statement that every message arrived. An administrator must trigger this operation; **cancelling a shift never automatically broadcasts a notice**. Provider, recipient contact preferences, and precise bulk-send partial-failure behavior require integration decisions; see open questions below.

### UC-ADM-review-volunteer: Approve volunteer or deny a pending shift claim

Administration reviews volunteer participation requests. A new volunteer may have pending shift sign-ups. An administrator either approves the volunteer or denies an individual request. The implementation uses the assignment service to apply each decision, rather than editing volunteer assignments directly. Confirm the final step numbers in `use-cases.md` before merging.

```mermaid
sequenceDiagram
    actor A as Administrator
    participant UI as Admin web interface
    participant C as AdminController
    participant VR as VolunteerReviewService (ADM)
    participant AUTH as Authentication account/role store
    participant VOL as AssignmentService (VOL)
    participant N as Notifications component
    A->>UI: Open pending volunteer review list
    UI->>C: GET /api/v1/admin/volunteer-reviews
    C->>VR: listPending() (admin-only)
    VR-->>UI: Accounts with pending claims and shift details
    alt Approve person (step 4)
        A->>UI: Approve volunteer
        UI->>C: POST /api/v1/admin/volunteers/{volunteerId}/approve
        C->>VR: approve(volunteerId)
        Note over VR,VOL: One database transaction
        VR->>AUTH: Grant volunteer role for the assignment's event
        VR->>VOL: confirmPending(volunteerId)
        VOL-->>VR: All PENDING claims become ACTIVE; held counts unchanged
    else Deny this pending claim (3a1)
        A->>UI: Deny volunteer's one shift claim
        UI->>C: POST /api/v1/admin/volunteers/{volunteerId}/shifts/{shiftId}/deny
        C->>VR: deny(volunteerId, shiftId)
        Note over VR,VOL: One database transaction
        VR->>VOL: denyPending(volunteerId, shiftId)
        VOL-->>VR: Only selected claim becomes DENIED; slot released; account unchanged
    end
    alt Database write or commit fails (4a)
        VR-->>C: Error; account and claims unchanged
        C-->>UI: 5xx; review not saved
    else Already decided (4b)
        VR-->>C: No change (idempotent)
        C-->>UI: 200 already decided; no duplicate notification
    else Transaction committed
        VR->>N: Notify person of approval/denial (step 5 or 3a2), after commit
        alt Notification delivery fails
            N-->>VR: Failure; record/report to admin; decision remains committed
        else Provider accepts
            N-->>VR: Acceptance receipt, not guaranteed delivery
        end
        C-->>UI: 200 decision saved with notification outcome
    end
```

**Concurrency and ownership:** Approval stages the AUTH grant for the event and calls VOL’s `confirmPending` in the **same transaction**. Denial calls `denyPending(volunteerId, shiftId)` and leaves the user not approved and all other assignments unchanged. `DENIED` is terminal for that one shift/person pair, so subsequent sign-ups for the same shift are rejected by VOL. The operation never increases held counts, because `PENDING → ACTIVE` is one-for-one and `PENDING → DENIED` releases a slot. Send the decision message only after a successful commit; message failure never reverses the approval/denial. The account and VOL database must support a shared transaction; if not, this is an architecture decision to resolve **before implementation**, not a silent eventual-consistency assumption.

### UC-ADM-review-volunteer-request: Approve or decline volunteer access

```mermaid
sequenceDiagram
    actor A as Administrator
    participant UI as Admin request review
    participant ADM as ADM endpoints and review service
    participant INF as EventConfigService
    participant AUTH as Authentication
    participant VOL as Volunteer Scheduling
    participant AUD as IAdminAuditLog
    A->>UI: Open pending requests (1)
    UI->>ADM: GET pending requests (1–2)
    ADM->>AUTH: Require live administrator access (2)
    ADM->>INF: Resolve current event (2)
    ADM->>VOL: List pending requests for event (2)
    ADM-->>UI: List or empty result (2, 2b)
    A->>UI: Select request (3)
    UI->>ADM: GET request detail (3–4)
    ADM->>AUTH: Reauthorize administrator (4)
    ADM->>VOL: Read request and target ID in server-selected scope (4)
    ADM->>AUTH: Read permitted target-account projection (4)
    ADM-->>UI: Current detail or not found (4, 4a)
    alt Administrator cancels (5a)
        A->>UI: Dismiss dialog locally (5a)
    else Administrator confirms (5)
        A->>UI: Confirm approval or decline (5)
        UI->>ADM: POST decision for request ID (5)
        ADM->>AUTH: Reauthorize actor (6)
        ADM->>ADM: Validate antiforgery proof and decision choice (6)
        Note over ADM,VOL: Begin one shared SQL Server transaction (6)
        ADM->>INF: GetCurrentEventForUpdateAsync and hold selector through commit (6)
        ADM->>VOL: Resolve immutable target ID without taking request lock (6)
        ADM->>AUTH: Lock target account/access (6)
        ADM->>VOL: Lock and re-read selected request (6)
        alt Already decided (6b)
            ADM-->>UI: Saved result or conflict with saved decision (6b)
        else Pending and decision permitted (6)
            opt Approve (6)
                ADM->>AUTH: Stage event-scoped grant (6)
                ADM->>VOL: Confirm existing pending assignments for the same event (6)
            end
            ADM->>VOL: Stage selected request transition (6)
            ADM->>AUD: Stage decision audit entry (6)
            ADM->>ADM: Persist and commit together (6)
            ADM-->>UI: Confirm saved decision and authoritative access (7)
        end
    end
```

The endpoint performs antiforgery validation after live administrator authorization. ADM resolves the request's immutable target ID through VOL before acquiring the account lock and revalidates its identity, event, and status under the request lock before writing. Detail reuses the live admin gate and exposes only the account identification and state needed by steps 3–4. ADM stores no copy of the request. See VOL's [request lifecycle and ownership](VOL.md#uc-vol-request-access-requesting-volunteer-access).

The #183 implementation uses AUTH's `IEventVolunteerAccessWriter` and VOL's `VolunteerAccessRequestReviewService` and `AssignmentService.ConfirmPendingAsync`. The assignment confirmation shares the account-first ordering with sign-up (#176) and locks only matching-event shifts in shift-ID order. Opposite-choice conflicts carry the stored status in the shared error envelope's `fields.status`. The recovery control repeats the detail GET for the original request ID.

### UC-ADM-remove-volunteer-access: Remove volunteer access

**Designed against:** `62a0cad` (#153). **Depends on:** `BR-volunteer-role-approval`, `BR-volunteer-role-lifecycle`, `BR-volunteer-request-resubmission`, `BR-shopper-verification`, `FR-AUTH-volunteer-lifecycle`, `FR-AUTH-shopping-eligibility`, `FR-SAVE-confirmed-success`, `FR-SAVE-unknown-outcome`, `SEC-audit-log`, `OI-6`, and `OI-22`.

```mermaid
sequenceDiagram
    actor A as Administrator
    participant ADM as Removal view and coordinator
    participant INF as EventConfigService
    participant AUTH as AUTH access and approvals
    participant VOL as VOL requests and assignments
    participant AUD as Admin audit
    A->>ADM: Select an account or approval (1)
    ADM->>AUTH: Authorize actor and read selected target (2)
    ADM-->>A: Show current access and available choices (2)
    A->>ADM: Confirm a choice and submit one attempt (3)
    ADM->>AUTH: Recheck live administrator access (4)
    Note over ADM,AUD: Shared transaction after antiforgery and input validation (4)
    ADM->>INF: Lock current event selector (4)
    ADM->>AUTH: Lock identity, access and applicable approval keys (4)
    ADM->>VOL: Guard request generation and release applicable held slots (4)
    ADM->>AUD: Stage one change audit using stable IDs (4)
    ADM->>ADM: Save outcome and commit (4)
    ADM-->>A: Confirm saved result and indicate restriction (5)
```

## API contract

| Grant endpoint | Caller | Input | Result |
|---|---|---|---|
| `GET /api/v1/admin/volunteer-email-approvals/context` | Live administrator | None | Current event identity for confirmation. Use shared auth and availability responses, including `NO_CURRENT_EVENT` when no event is configured. |
| `POST /api/v1/admin/volunteer-email-approvals/context` | Live administrator with antiforgery proof; read-only | Original event ID and email | `200` with the validated email and an opaque confirmation bound to the actor, original event, normalized-email match, account generation and approval-key revision. It stores no approval or attempt. Use shared auth, antiforgery and validation errors; `409 ACCOUNT_RESOLUTION_REQUIRED`, `409 VOLUNTEER_ACCESS_INACTIVE`, `409 NO_CURRENT_EVENT` or `409 EVENT_CONTEXT_STALE`, and `503 UNAVAILABLE`. |
| `POST /api/v1/admin/volunteer-email-approvals` | Live administrator with antiforgery proof | Attempt ID and the opaque confirmation returned by the read-only context request | `201 GRANTED` or `201 AWAITING_VERIFIED_SIGN_IN` for a committed change. `200 EXISTING` for already-saved state from a different attempt. A replay of a recorded attempt returns its historical result. Return attempt ID, event ID, and saved outcome. Use shared auth, antiforgery and validation errors. `409 ACCOUNT_RESOLUTION_REQUIRED` for multiple matches, `409 VOLUNTEER_ACCESS_INACTIVE` for a restricted account, `409 REQUEST_ID_REUSED` for changed input on a saved attempt, `409 NO_CURRENT_EVENT` or `409 EVENT_CONTEXT_STALE` for event, account-generation and approval-revision guards, `503 UNAVAILABLE` for unreadable dependencies, `503 NOT_RECORDED` for a confirmed save failure, and `503 REQUEST_OUTCOME_UNKNOWN` when commit may have succeeded. INF determines grant scope. |
| `GET /api/v1/admin/volunteer-email-approvals/attempts/{attemptId}?eventId={eventId}` | Live administrator who submitted the attempt | Original attempt ID and event ID | `200` with the recorded outcome of that attempt and the approval's latest disposition, including after rollover. This is historical evidence. `404 NOT_FOUND` for missing or out-of-scope evidence and `503 UNAVAILABLE` when it cannot be read. Neither settles an uncertain write. Return shared auth errors where applicable. |

Removal uses the shared ADM envelope. The target kind is `ACCOUNT` or `EMAIL_APPROVAL`. The choices are `REMOVE_ROLE`, `REMOVE_ROLE_AND_RESTRICT`, and `REVOKE_APPROVAL`. Use opaque IDs. The client generates one UUID `attemptId` per confirmed operation and keeps it through recovery.

| Removal endpoint | Caller and input | Success | Refusal and failure |
|---|---|---|---|
| `GET /api/v1/admin/volunteer-access-removals/targets` | Live administrator | `200` with an AUTH projection of target kind, opaque ID and selection label | Shared auth errors, `409 NO_CURRENT_EVENT`, or `503 UNAVAILABLE`. |
| `GET /api/v1/admin/volunteer-access-removals/context` | Live administrator. Query: `targetKind`, `targetId` | `200` with `eventId`, `targetKind`, `targetId`, minimal target label, current access or approval disposition, `restricted` where applicable, `allowedChoices` and opaque server-issued `confirmation` | Shared auth and field validation errors, `404 NOT_FOUND` (2b), `409 NO_CURRENT_EVENT` for current-event operations, `409 REMOVAL_CONTEXT_STALE` when a claimed or otherwise changed approval requires a different selection, or `503 UNAVAILABLE`. |
| `POST /api/v1/admin/volunteer-access-removals` | Live administrator with antiforgery proof. Body: `confirmation`, `choice`, `attemptId` | `200` with `attemptId`, original `eventId`, `targetKind`, `targetId`, `choice`, `outcome` (`REMOVED` or `ALREADY_REMOVED`) and saved `restricted` (null if no account applies). Same-input replay returns this saved projection. | Shared auth and antiforgery errors, field-level `422 VALIDATION_FAILED`, `404 NOT_FOUND`, `409 REMOVAL_CONTEXT_STALE`, `409 REQUEST_ID_REUSED` for changed input on a recorded attempt, `503 NOT_RECORDED` after proven rollback, `503 UNAVAILABLE` when a prerequisite cannot be read before mutation, or `503 REQUEST_OUTCOME_UNKNOWN` if commit may have occurred. |
| `GET /api/v1/admin/volunteer-access-removals/attempts/{attemptId}` | Live administrator who initiated the attempt | `200` with the same saved projection as POST, including after rollover | Shared auth and validation errors, `404 NOT_FOUND` for missing or out-of-scope evidence, or `503 UNAVAILABLE`. Recovery requires a saved outcome. |

Obtain target IDs from the authorized AUTH projection consumed by the ADM selection view. The projection returns opaque ID, kind, and the label needed for selection. A syntactically valid unknown or out-of-scope target is 2b. A retained account with explicit removal evidence can reach 4a. Merely missing access and expiry do not prove removal. A claimed approval requires a new target selection.

**Build decisions approved for #184.** Discovery lists current-event accounts with a grant or explicit grant revocation evidence and outstanding email approvals, including matched and accountless approvals. An outstanding approval offers revocation only and changes no account state. Account removal also revokes any outstanding approval that could restore that account through its current sign-in identity in the same event. An already-restricted account offers only removal with restriction. Administrator targets, including the actor and approvals matched to administrators, are excluded. A previously removed unrestricted account can be freshly confirmed for restriction.

Fresh changes require a selected `PLANNED` or `ACTIVE` event before the AUTH cutoff. Saved attempts are readable without a current event. A 4a result stores a receipt and creates no change audit. VOL releases future `ACTIVE` and `PENDING` holds in the selected event under the existing shift locks. A shift starting at the current instant counts as in progress. In-progress, completed, terminal, and other-event rows retain their status and credited history.

Every route is under `/api/v1/admin` and answers in the shared `ApiResponse<T>` envelope with the error categories and codes fixed by architecture §8.2.3 and [AUTH.md](AUTH.md): `401 AUTHENTICATION_REQUIRED` when signed out, `403 ADMINISTRATOR_REQUIRED` for a signed-in non-administrator (2a), `503 AUTHENTICATION_UNAVAILABLE` when the role cannot be read, `400 ANTIFORGERY_INVALID` when a write (`POST`, `PUT`, `PATCH`, `DELETE`) lacks a valid `RequestVerificationToken` header from `GET /api/v1/auth/antiforgery` (the same rule as sign-out), `422 VALIDATION_FAILED` with field messages, and `503 NOT_RECORDED` when a write is not confirmed. The `UC-ADM-manage-shifts` rows are fixed by this revision; the other rows keep their earlier content.

| Endpoint or job | Caller (who may) | Request | Success | Errors, by extension |
|---|---|---|---|---|
| `GET /api/v1/admin/dashboard` | Authenticated ReFrog administrator | Optional approved event filter (default current configured event) | `200`: all configured locations, recorded donation counts, shopping counts, shift required count, `ACTIVE` count, `PENDING` count, held count (`ACTIVE+PENDING`), available slots and unfilled indicators; zero/no-activity locations included. *As built (#136):* no event filter, and no donation or shopping counts until DON and SHP exist; each location has `hasActivity`, `hasUnfilledShifts`, summed `coverage`, and its `shifts` with `startsAt`, `endsAt`, `unfilled`, and `coverage` (`requiredCount`, `activeCount`, `pendingCount`, `heldCount`, `openCount`) | `401` unauthenticated; `403` non-admin (2a); `503` if required source unavailable, **not** a misleading partial “current” total. *As built (#136):* `503 AUTHENTICATION_UNAVAILABLE` when the role cannot be read, `409 NO_CURRENT_EVENT`, `503 UNAVAILABLE` |
| `GET /api/v1/admin/shift-options` | Administrator | None | `200`: the current event (id, dates, status), its locations with weekly operating hours, and each location's default count (null if not set) | `401`; `403 ADMINISTRATOR_REQUIRED` (2a); `409 NO_CURRENT_EVENT` when no event is planned or active; `503 UNAVAILABLE` when INF cannot answer |
| `POST /api/v1/admin/shifts` | Administrator; the actor comes from the session, never the body | `requestId` (one per form fill), `locationId`, `date`, `startTime`, `endTime` in America/Chicago local time, optional `requiredCount` (else the location's default) | `201`: `shiftId`, `locationId`, `startsAt` and `endsAt` as ISO 8601 with offset, `requiredCount`. The same `requestId` with the same input returns the same shift | 2a: `401` / `403 ADMINISTRATOR_REQUIRED`. 4a: `422 VALIDATION_FAILED` naming `locationId`, `date`, `startTime`, `endTime`, or `requiredCount`. Same `requestId`, changed input: `409 REQUEST_ID_REUSED`. No planned or active event: `409 NO_CURRENT_EVENT`. 4b: `503 NOT_RECORDED`, nothing stored |
| `GET /api/v1/admin/shifts` (second PR) | Administrator | None | `200`: the current event's shifts, each with its location name, UTC start and end, required count, held count, and `version`, for choosing one to change (6a) | `401` / `403`; `409 NO_CURRENT_EVENT`; `503 UNAVAILABLE` |
| `GET /api/v1/admin/shifts/{shiftId}/impact` (second PR) | Administrator | Query: `expectedVersion`, and `action=remove`, or `action=edit` with `locationId`, `date`, `startTime`, `endTime`, `requiredCount` (preview only; stores nothing) | `200`: `heldCount`, `affectedVolunteers` (account `email` and assignment `status` for each held assignment), `affectedVersion`, `permitted`, and `refusalCode` when it is not | `401` / `403`; `404 NOT_FOUND` unknown shift or one outside the current event; `409 SHIFT_VERSION_STALE`; `409 NO_CURRENT_EVENT`; `422 VALIDATION_FAILED`; `503 UNAVAILABLE` |
| `PATCH /api/v1/admin/shifts/{shiftId}` (second PR) | Administrator; the actor comes from the session | `expectedVersion`, `expectedAffected` (the preview's `affectedVersion`), `locationId`, `date`, `startTime`, `endTime`, `requiredCount` | `200`: the saved shift with its new `version`; one `SHIFT_CHANGED` audit entry. An edit that changes nothing stores nothing, records no audit entry, and returns the shift as it is | `401` / `403`; `400 ANTIFORGERY_INVALID`; `404 NOT_FOUND`; `409 SHIFT_VERSION_STALE`; `409 CAPACITY_BELOW_HELD`; `409 ASSIGNED_SHIFT_CHANGE_UNRESOLVED`; `409 NO_CURRENT_EVENT`; `422 VALIDATION_FAILED`; `503 NOT_RECORDED`, nothing changed |
| `DELETE /api/v1/admin/shifts/{shiftId}?expectedVersion=` (second PR) | Administrator; the actor comes from the session | `expectedVersion` in the query | `200`: the removed shift's id; one `SHIFT_REMOVED` audit entry | `401` / `403`; `400 ANTIFORGERY_INVALID`; `404 NOT_FOUND`; `409 SHIFT_VERSION_STALE`; `409 ASSIGNED_SHIFT_CHANGE_UNRESOLVED`; `409 NO_CURRENT_EVENT`; `422 VALIDATION_FAILED` (`expectedVersion`); `503 NOT_RECORDED`, nothing changed |
| `PUT /api/v1/admin/events/{eventId}/locations/{locationId}/staffing` | Administrator | `defaultRequiredCount` (positive integer). Operating days and hours are INF's and are not set here | `200`: the saved default; it applies to shifts created afterwards and existing shifts are unchanged | `401` / `403 ADMINISTRATOR_REQUIRED` (2a); `404` unknown event or location; `422 VALIDATION_FAILED` (`defaultRequiredCount`); `503 NOT_RECORDED` |
| `GET /api/v1/admin/volunteer-reviews` | Authenticated administrator | Optional event filter | `200`: accounts with pending claims, contact/display fields permitted for review, claimed shifts and counts | `401`/`403`; `503` if required source unavailable |
| `GET /api/v1/admin/volunteer-access-requests` | Administrator | No event override | `200`: pending request summaries for the server-selected event, including an empty list (2b) | Shared auth errors (2a); `409 NO_CURRENT_EVENT` if none is configured; `503 UNAVAILABLE` if a required source cannot answer |
| `GET /api/v1/admin/volunteer-access-requests/{requestId}` | Administrator | Original request ID | `200`: current-event account identification, stored request status and current AUTH access (4a). Prior-event reconciliation returns only event identity and saved status, even if there is no current event | Shared auth errors; `404 NOT_FOUND` for missing request (4a); `503 UNAVAILABLE` for unreadable required data |
| `POST /api/v1/admin/volunteer-access-requests/{requestId}/decision` | Administrator with valid antiforgery proof | Request ID and approve/decline choice | `200`: committed request status and authoritative access (7), or the stored same-choice result without another write (6b) | Shared auth, antiforgery and validation errors; `404 NOT_FOUND` for missing or out-of-scope request; `409 VOLUNTEER_REQUEST_ALREADY_DECIDED` with the saved status for the opposite choice (6b); `409 VOLUNTEER_ACCESS_INACTIVE` for approval while restricted; `409 NO_CURRENT_EVENT` if no event is configured; `503 NOT_RECORDED` after confirmed rollback (6a); `503 UNAVAILABLE` for a dependency failure before the write; `503 REQUEST_OUTCOME_UNKNOWN` when commit could have succeeded |
| `POST /api/v1/admin/volunteers/{volunteerId}/approve` | Authenticated administrator | No body; person chosen from review list | `200`: AUTH confirms the role for the event and VOL confirms that event's existing pending assignments atomically; idempotent repeat changes nothing | `401`/`403`; `404` unknown account; `5xx` transaction failure; notification failure reported separately without rollback |
| `POST /api/v1/admin/volunteers/{volunteerId}/shifts/{shiftId}/deny` | Authenticated administrator | One PENDING signup to deny | `200`: specified signup becomes DENIED, freeing one held slot; account and other sign-ups unchanged; idempotent repeat changes nothing | `401`/`403`; `404` unknown account/assignment; `409` if approval already made claim ACTIVE (policy needs client/team decision); `5xx` failure; notification status separate |
| `POST /api/v1/admin/notifications/open-shifts` | Authenticated administrator, explicit UI confirmation | Audience = `all_volunteers` or `no_shift_signups`; no arbitrary recipient list or automatic trigger | `200` or `202`: provider accepted sending; show number of resolved recipients if available, not guaranteed delivery | `401`/`403`; `422` invalid audience; `503 NOTIFICATION_NOT_SENT` (4a); if partial sends occur, return a **truthful partial result** and do not blindly resend to successful recipients |

**As built (#111), details the rows above leave open:**
- `date` is `yyyy-MM-dd` and `startTime` / `endTime` are `HH:mm`, sent as text so a malformed value is a `422` naming that field. A value of the wrong JSON type is a `422` naming its field (from the JSON path); only a body that is not JSON at all gets `422 VALIDATION_FAILED` with no field.
- Writes check the administrator first (`401`/`403`/`503`), then antiforgery (`400`), then the body.
- If INF cannot answer, `shift-options` returns `503 UNAVAILABLE`; create and staffing return `503 NOT_RECORDED`, because nothing was stored.
- A stored `requestId` is answered before any other check, so a retry still gets its shift after the location, hours, dates, or default changed. It is the same input when the location, the Chicago date and times, and the count (if the retry sends one) match; otherwise `409 REQUEST_ID_REUSED`. The store checks the request id under `UPDLOCK, HOLDLOCK` inside the create transaction, so concurrent retries store one shift.
- Saving a location default reads its row under `UPDLOCK, HOLDLOCK` inside the transaction, so concurrent first-time saves run one after the other. A transient SQL error that EF Core wraps in `InvalidOperationException` is `503 NOT_RECORDED`.
- A lost response on the page is reported as unconfirmed ("select Create shift again without changing anything"), not as "not created"; "not created" is shown only for `NOT_RECORDED` or a request never sent.
- The staffing route accepts any existing event, not only the current one; `404` means the event does not exist or the location is not one of its locations.
- `409` codes (`NO_CURRENT_EVENT`, `REQUEST_ID_REUSED`) use the `VALIDATION` category, the closest of §8.2.3's four.

**Settled for extension 6a (#134), details the rows above leave open:**
- `version` is the shift's `rowversion` as hexadecimal text, so it can travel in a query string. A missing or malformed `expectedVersion` is a `422` naming that field.
- A change that keeps the shift's location, date, and times checks only the count, so a location that has since closed or changed its hours does not block a count change. Any other edit passes the same checks as create (4a).
- The rules run twice: on the preview, to tell the administrator, and again under the shift row lock when the change is applied. Only the second decides.
- A sign-up does not change a shift's `version`, so the preview also returns `affectedVersion`, a hash of who is held and in what status. `PATCH` sends it back and is refused with `409 SHIFT_VERSION_STALE` if the held volunteers differ under the lock, so an edit is never saved against volunteers the administrator did not see (6a1).
- Editing or removing a shift that has already started has no rule of its own, because none is specified.
- A retry after a lost response is not replayed: a repeated `PATCH` gets `409 SHIFT_VERSION_STALE` and a repeated `DELETE` gets `404 NOT_FOUND`. The page reports the outcome as unconfirmed and reloads the list.
- `409` codes `SHIFT_VERSION_STALE`, `CAPACITY_BELOW_HELD`, and `ASSIGNED_SHIFT_CHANGE_UNRESOLVED` use the `VALIDATION` category. `CAPACITY_BELOW_HELD` also names `requiredCount`.
- A shift outside the current event is `404 NOT_FOUND`, because the list offers only the current event's shifts.
- If INF, ADM, or VOL cannot answer, the list and preview return `503 UNAVAILABLE`, and `PATCH` and `DELETE` return `503 NOT_RECORDED`.

**Cross-area contract to confirm:** Shift creation must expose one stable identifier and shared interpretation of required count / assigned count to `VOL`; donation and shopping provide aggregated counts by location and event with no personally identifying data needed by the dashboard. Recipient selection is owned by `VOL`/identity records, while the shared Notification adapter sends messages. API authentication derives administrator identity from the verified session/token; a request body cannot self-declare administrator privileges.

## Key decisions

**Grant by verified sign-in identity.** The ADM endpoint uses the existing live `AdminAuthorization` and admin write conventions. Reuse AUTH registration's email validation and Identity normalization. The AUTH-owned lookup uses the unique `AuthAccount.NormalizedEmail` key and persisted `EmailConfirmed` established by registration. The existing account directory serves display lookups. Invalid email returns a field error. More than one normalized account match is ambiguous (4c), even if only one candidate is verified. One unverified match is eligible only for the pending-approval path. An explicit restriction prevents direct grant and claim without changing the restriction or approval. Claim rechecks the authenticated account's currently stored verified sign-in address. An existing grant remains tied to the account ID when its verified email changes. Rejected alternatives include matching profile or affiliation email, creating an account from admin input, and granting access before proof.

**Share the grant operation across ADM and AUTH.** The ADM grant service invokes AUTH's identity and role operations. AUTH's `SessionService` invokes the claim operation after a successful credential check. Both use INF's `GetCurrentEventForUpdateAsync` and `SqlUnitOfWork`. Authorize writes against the locked current event and retain the original event ID on the approval. For a matching account, take the AUTH account lock, then the approval row or key, then VOL's assignment locks. For an absent match, protect the normalized Identity email lookup through the pending commit and take the approval key after that lookup. Revalidate match and access before staging changes. Removal and revocation must use the same ordering for the applicable keys. Rejected alternatives include retargeting an older approval after rollover or issuing the role and marking the claim in separate commits.

INF's existing selector uses an indexed lock, including the absent current-event key, and holds it through transaction end (#122). The event it supplies is the single `PLANNED` or `ACTIVE` event. A rollover writer must serialize on that selector before changing it. The grant and claim also check the AUTH lifecycle cutoff from #150 using the injected clock. The precise cutoff is still a dependency. AUTH's store must protect a missing normalized-email match against a competing registration, and protect the missing approval key against insertion, until commit. Verify those guarantees in SQL Server without prescribing the exact SQL in the business service.

**Duplicate handling uses saved state.** Under the approval key lock, return an existing current grant or outstanding approval rather than writing another. The database enforces the outstanding-approval invariant for the event/email pair. Preserve terminal history and avoid replaying a previously claimed or revoked approval. The shared staged audit records administrator approval and any new role grant without exposing raw email in logs. Neither route creates a shift assignment, changes a VOL request or TCU verification, or dispatches an invitation. VOL owns confirmation of existing pending claims and leaves other events untouched.

**Reconcile by exact attempt.** The form creates one attempt ID before submission and retains it with the original event context and email on retry. Persist the attempt ID and original outcome with a successful change in the same transaction, keyed to the initiating administrator. Check for a recorded attempt before applying the current-event write guard. Same input returns the historical result without writing; changed input is refused. A competing submission that finds saved state returns `EXISTING` without claiming it created that state. After an ambiguous POST, the form uses the read-back GET and retains the input. If the lookup cannot verify that attempt, show the outcome as unconfirmed. Retrying uses the same attempt and original event. A new event requires a new explicit confirmation. Rejected alternative: looking up event and email alone, which can mistake another administrator's commit for this attempt.

**Grant confirmation wire reconciliation (#182).** Before the final grant POST, a read-only, antiforgery-protected context POST accepts the email in the JSON body and returns an opaque server-protected confirmation. This resolves the earlier API-table omission: the final POST can now prove the exact normalized-email match, account generation and approval revision the administrator confirmed, including the absent-account and absent-approval keys. Preparing or cancelling stores no approval, attempt or audit. Rejected: putting personal email in a query string, and treating the first final POST as the observation, either of which would fail the removal design's old-attempt guard.

**Audit the administrator's action and any later grant.** Record a pending approval once with the original administrator, approval and event identifiers, and time. An immediate verified-account grant uses one audit entry for the complete action. A later claim that creates access stages one grant audit entry in the same transaction, attributed to the original approving administrator, using the claim time and stable identifiers. If access is already active, record the resolution on the approval without a second grant or assignment change. A duplicate read or refused operation records no grant action.

**Preserve ordinary sign-in on a failed claim.** AUTH reports the claim as unavailable or unconfirmed while preserving an otherwise successful sign-in. Confirmed rollback permits a later sign-in to retry an outstanding approval. When commit cannot be established, subsequent protected checks read authoritative access and another claim attempt rechecks persisted state before writing. The sign-in result must distinguish successful authentication from confirmation of volunteer access. Rejected alternative: treating valid authentication as proof of a saved grant.

Retry the claim only on a later successful credential sign-in. The claim is never initiated by registration, cookie refresh, or a profile read.

**Confirm the exact target state.** Bind the opaque confirmation to the initiating administrator, target kind and ID, original event, allowed choices, and the observed AUTH state. That state covers role/grant identity, access generation and restriction for an account, and approval revision and matched identity for an approval. Re-read applicable approvals and assignments under their locks. The assignment list is outside the confirmation so a newly held slot can enter the same cleanup. Account removal uses the selected account and revokes outstanding approvals that could restore that account for the original event. Approval revocation applies only to the selected approval. Follow the #184 build decisions for eligible targets and choices.

Require a fresh confirmation when the target, its material AUTH state, or its event changes. Under the lock, an equivalent concurrent removal may return 4a when saved evidence establishes the same choice against the same lifecycle state and shows no intervening new access. Competing different choices require a fresh preview and explicit confirmation. The preview shows an existing restriction and offers the removal-with-restriction choice. POST-2's role-only capabilities describe an unrestricted account.

**Scope the event under the selector lock.** Preview binds to the INF-selected event. The write matches that event under `GetCurrentEventForUpdateAsync` and applies role and request changes only for the confirmed event. If rollover wins or the current event disappears after confirmation, the old confirmation gets `REMOVAL_CONTEXT_STALE`. If removal wins, its committed result remains readable by attempt ID after rollover. Follow #180 for the cutoff and the #184 build decisions for off-season and assignment scope.

**Serialize lifecycle changes.** After reauthorization and antiforgery validation, acquire the indexed INF selector lock, the AUTH identity and account/access locks, AUTH approval keys, the VOL request key, and then VOL shift locks in deterministic shift-ID order. When no account exists, protect the normalized sign-in email lookup before locking the approval key. Re-read the confirmed target and applicable records under those locks. Revoke outstanding approvals applicable to the account and event through AUTH, using the same identity contract as claim. A claim that wins the race changes the target and requires a fresh confirmation when the administrator originally selected a pending approval. A revocation that wins prevents the old approval from being claimed. A request decision that wins can be followed by a confirmed account removal, and a decision that loses cannot approve an invalidated request. VOL owns the assignment transition and capacity release. Stage the change and one audit entry in the same transaction, using stable target IDs, administrator ID, choice and injected time. A no-op adds no change audit. See architecture §8.2.1–§8.2.10.

**Use the existing shared transaction.** ADM opens `SqlUnitOfWork.BeginAsync`. Participating contexts use its `Connection` and `EnlistAsync` before coordinated database work. Each owner stages and saves its changes within that transaction. ADM commits once, after all staged writes including the attempt and audit have saved. Disposal without commit rolls back. A thrown commit acknowledgement by itself does not prove rollback. Distinguish known rollback from unknown outcome at the coordinator boundary. POST-2 audits the committed change. The 4a receipt establishes replay evidence without a separate audit.

**Authorize existing sessions at the protected operation.** AUTH supplies live account restriction and applicable event access. The implemented ADM, VOL, and IDV routes check current restriction before permitting protected changes. SHP and donation operations follow their own designs and have no writer in this build. Authorization that completed before removal may allow in-progress work to finish under architecture §8.1. A subsequent check sees the committed restriction. VOL sign-up additionally holds the shared AUTH account/access lock through its assignment write. If a role-only removal commits first, sign-up rechecks and follows `UC-VOL-signup` 5c when otherwise eligible. If restriction commits first, sign-up is refused. If sign-up commits first, an applicable held row is included in cleanup.

**Keep history distinct from eligibility.** Compare each VOL request's generation with the current AUTH generation before listing it as actionable or deciding it. An older `PENDING` is historical and its decision controls stay disabled after restriction lift. After role-only removal or lift, use the current generation for a new request, subject to the same-event decline check across all generations (2c). Preserve terminal decisions and the original request ID for read-back. Present a prior `APPROVED` separately from live access when AUTH can establish that its grant ended by removal or expiry. A current-generation approval with missing access and no lifecycle evidence still returns `REQUEST_STATE_UNAVAILABLE`. A missing current-event request after rollover leaves an old POST uncertain. Use the original event and exact request evidence when #151 defines the recovery contract.

**Bind retries to the original confirmation.** Save the removal result with the original actor, attempt ID, event, target and choice, including a completed no-op outcome, so a repeated removal cannot affect a subsequent grant. Check recorded attempts before current-event guards. For the grant design, require a grant confirmation bound to the access generation or email-approval state observed before submission, including an absent-account approval key. Persist an `EXISTING` attempt receipt referencing the observed state without recording a new approval or change audit. A lost receipt or an attempt that first reaches the server after revocation must still pass its original confirmation check. An older confirmation cannot recreate the role or approval. A new explicit confirmation observes current state. The grant and removal owners must agree on the shared contract before either build.

After an ambiguous response, the client looks up the original attempt first. A saved outcome confirms that historical operation. Missing or unavailable evidence leaves it unconfirmed. Preserve the original choice and confirmation for deliberate same-attempt retry. After known rollback the client may retry the same attempt if the context still holds. A stale context leads to a fresh preview and decision. Recovery never generates a new attempt automatically.

**Request review uses VOL's pending-to-terminal transition and AUTH's event-scoped grant.** ADM joins INF, AUTH, VOL and its audit store to one `SqlUnitOfWork`. It takes the selector lock, AUTH account lock and VOL request lock in that order; VOL owns any assignment locks. Approval uses the shared grant and confirmation contracts. Decline changes only the request and audit entry. A decision emits no participant notification. Rejected alternatives: writing VOL or AUTH tables from ADM, and committing the role separately before the decision. Both would break the ownership or atomicity contract.

**The first committed decision wins.** Recheck the locked request before granting access or staging an audit entry. A same-choice retry reads the saved decision and current access without replaying the grant. An opposite choice returns the saved status as a conflict. Confirmed rollback and unknown commit outcomes remain distinct in the UI. On an unknown outcome, re-read detail and confirm only a known saved result. If the result cannot be read, preserve uncertainty. Rejected: overwriting a terminal request or replaying an approval, which could undo a later role removal.

**Scope decisions to the current event and refuse restricted approval.** Use INF's current event for the pending list and write scope, and reject a stale selection after rollover. A decline changes only the request and audit. For a restricted account, refuse approval without writes, preserving a pending row if one still exists. An invalidated request remains ineligible after a restriction is lifted. The removal design defines how VOL records and recognizes invalidation. Rejected alternatives include choosing an event from the browser or lifting a restriction through approval.

**Event identity and account serialization.** The write must grant the event recorded on the locked VOL request. That ID must match the server-selected event from INF's `GetCurrentEventForUpdateAsync`. INF enlists in the caller's `SqlUnitOfWork` and holds the indexed current-event selector, including its empty key range, through transaction end (#122). A future rollover writer must serialize on that same selector before changing it. Acquire the AUTH account lock before the VOL request lock for both choices. Decline changes no access, but the account lock serializes it with request invalidation during removal. A lock or required AUTH read failure aborts before a decision. VOL applies the transition only from `PENDING` under its request lock. If removal wins, a stale approval cannot bypass the restriction or the invalidated request. If approval wins, a later removal can revoke access and a retry never reapplies the grant.

**Recover a saved decision by its original request ID.** The administrator detail GET remains available after rollover under the same live authorization check. For a prior event, return only its identity and persisted request status with decision controls disabled. Present a terminal decision separately from current access, including after removal or expiry. The read establishes the persisted decision without attributing it to an HTTP attempt. A pending, missing or unreadable record leaves the attempted outcome uncertain. Map a known rollback or a failure proven to precede any commit attempt to `NOT_RECORDED`. If the transaction layer cannot determine whether commit took effect, use `REQUEST_OUTCOME_UNKNOWN`.

**Role grants confirm already-held claims for the same event.** Follow `VOL.md` by confirming existing pending assignments in the grant transaction. The transition preserves the held slot count. Creating new assignments here would extend the review beyond `UC-ADM-review-volunteer-request` and `BR-volunteer-role-approval`.

**1. Dashboard is computed from authoritative records, not an independent mutable counter.** Choose: combine configured locations with persisted donation, shopping and volunteer-assignment records, showing zeros for locations with no activity. Reject: storing a second independent dashboard total that may drift from submitted records. Reason: dashboard counts must agree with confirmed saves and include otherwise-empty sites (`UC-ADM-view-dashboard` steps 3–4, 3a; `FR-SAVE-confirmed-success`).

**2. Central shift definition; Volunteer Scheduling owns enrollments.** Choose: store shift configuration once and have `VOL` reference it, with assigned count read from authoritative assignments. Reject: a separate ADM roster or sign-up counter. Reason: two owners for capacity/assignments cause misleading coverage and booking conflicts (`UC-ADM-manage-shifts`, `UC-VOL-signup`, `BR-location-staffing`).

**3. Server-side, per-location schedule validation.** Choose: in the server, before the transaction, check that the location belongs to the current event and is not closed; the date is inside the event's start and end dates; the location has operating hours on that weekday and the shift's start and end fall inside them; the end is after the start on the same day; and the count is a positive integer, taken from the location's default when omitted. Every failure names its field and keeps the valid input. No rule refuses overlapping or duplicate shifts at one location, because none is specified (`OI-30`). *As built (#111):* a shift must start and end inside one of that weekday's operating-hours windows; a closed or unknown location is reported on `locationId` alone (no hours or default messages for it); a local time that occurs twice on the fall-back night is read as standard time; only `CLOSED` refuses, while `OPEN` and `FULL` accept (`OI-32`). Reject: a universal 2-volunteer minimum or client-only form checks. Reason: King Family Commons may need 3, other sites 2, and operating days differ (`BR-location-staffing`, `BR-event-schedule`, extension 4a, §8.2.5).

**4. Safe assigned-shift changes.** Choose: preview affected volunteer assignments and block changes that would invalidate those assignments until notification/cancellation policy is approved (`OI-34`). A count at or above the held number does not invalidate an assignment, so it is allowed. Removal also stays blocked while `CANCELLED` or `DENIED` assignments exist, because deleting the shift would orphan those records and VOL's `DENIED` outcome must keep refusing a repeat sign-up. Reject: silently deleting or moving occupied shifts; refusing every change to a held shift, which would stop administrators adding slots. Reason: extension 6a expressly requires showing affected volunteers but has an unconfirmed subsequent workflow (developer decision, #134).

**5. Notifications are deliberate, not cancellation-triggered.** Choose: administrator explicitly chooses one of two audiences, confirms, and invokes the shared notification service. Reject: broadcasting every cancellation or every remaining empty slot. Reason: the client explicitly warned against overwhelming volunteers (`UC-ADM-notify-volunteers`; `OI-7` resolved).

**6. “Sent” means provider-accepted, not necessarily delivered.** Choose: show confirmation only for an acknowledged dispatch, and show failure/partial failure accurately. Reject: treating a request attempt as delivery success or blindly retrying after an ambiguous provider timeout. Reason: extension 4a and robustness requirements; provider and retry semantics still need agreement.

**7. Authorization and auditing are shared.** Choose: every ADM endpoint calls `AdminAuthorization.RequireAdministratorAsync`, which reads current server-side role state and supplies the acting account ID; each shift or default change writes its admin audit entry in the same transaction as the change, so a rolled-back change leaves no audit row and a committed one always has it. Every admin write also requires an antiforgery token, as sign-out does, because the cookie alone would let another site submit the form. Reject: hiding admin buttons as the only security check, trusting the cookie's role claim alone, cookie-only writes, logging instead of auditing, or a separate ADM authentication/audit store. Reason: `SEC-role-based-access`, `FR-AUTH-enforce-permissions`, `SEC-audit-log`, §8.2.9.

**8. Location default and shift override must not invalidate claims.** Choose: store the per-event per-location default slot count, copy it into each newly created shift, allow explicit per-shift override, and reject changes below `ACTIVE + PENDING` held assignments. VOL locks the shift row when signing up/cancelling, and ADM acquires the same row lock while editing its cap. Reject: editing capacity without reading pending claims, and bulk updating existing shift caps when a default changes. Reason: this is a consistent limit on staffing reservations.

**9. Review approval is per person; denial is per claim.** Choose: in one database transaction grant the Authentication Volunteer role and call VOL `confirmPending(volunteerId)`; for denial call `denyPending(volunteerId, shiftId)` while leaving role and other claims untouched. Reject: per-claim approval, treating PENDING as ACTIVE for hours/reminders, direct ADM edits to `shift_assignment`, and denying the whole account. Reason: approvals should not create inconsistent volunteer permissions or shift records. Pending reservations count against capacity.

**10. Review notification cannot undo a committed decision.** Choose: notify after successful approval/denial, report provider acceptance/failure and avoid repeat sends on idempotent review. Reject: delivering before commit, or rolling back a business decision because messaging failed (`FR-NOTIFY-preserve-business-state`).

**11. INF owns events, locations, and operating hours; ADM owns shifts and default counts.** Choose: ADM reads the current event, its locations, and weekly operating hours through INF's `EventConfigService`, and stores only shifts and each location's default count, referring to INF's records by ID with no foreign key across the `adm` and `info` schemas. Reject: an ADM-owned event and location store (the earlier assumption in this document and VOL.md), because the event table already ships in INF (#102) and two owners would mean two copies of operating hours; also reject cross-schema foreign keys, which would couple two areas' migrations. Reason: one owner per table, and areas reach each other only through services (architecture §5.2).

**12. Shift time is entered in Chicago and stored as UTC.** Choose: the administrator enters a date and local start and end times; the server converts them from `America/Chicago` to UTC `DateTimeOffset` values, which is VOL's contract, and refuses a local time that does not exist on a daylight-saving change as a 4a error. Reject: storing local time, which VOL would have to reinterpret. Reason: §8.2.2 and VOL.md's `ShiftService` contract.

**13. Creating a shift is idempotent.** Choose: the page sends one `requestId` per form fill, stored uniquely with the shift; a retry with the same input returns the existing shift, and the same ID with different input is refused. Reject: no key, which lets a lost response plus a retry create two shifts. Reason: `ROB-duplicate-submission`, and the same pattern as registration ([AUTH.md](AUTH.md)).

## Data model

AUTH owns the email approval record behind its shared grant service. Store the original INF event ID, Identity-normalized sign-in email key, approving administrator ID, approval timestamp, and unique attempt identity for that administrator with the original committed outcome. An AUTH-owned key row retains the current nonnegative revision for each observed event/normalized-email pair, including after revocation, so an absent key cannot recur as the same state. Record claim against the stable account ID and preserve claim or revocation history under `OI-6`. An immediate grant records the approval as claimed in the grant transaction. Enforce at most one outstanding approval per event and normalized email. Attempt receipts are keyed by initiating administrator and attempt ID and reference the approval or account state they observed. The shared AUTH access record remains authoritative for permissions, and ADM reuses its audit store. Approval and request history are separate records.

```mermaid
stateDiagram-v2
    [*] --> Outstanding: approval recorded for later verified sign-in
    [*] --> Claimed: immediate verified-account grant
    Outstanding --> Claimed: verified matching sign-in and eligible original event
    Outstanding --> Revoked: administrator revokes approval
```

An event cutoff makes an outstanding approval ineligible without authorizing a new stored status or deleting history. The cutoff comes from the lifecycle contract in #150.

AUTH owns the access generation for a stable account and event. Account removal advances it atomically when there is a removal effect. AUTH exposes durable evidence of a grant ending by explicit removal or the agreed annual cutoff. AUTH owns outstanding approvals and their revocation history. For an accountless approval key, retain enough event and normalized sign-in email history to invalidate a confirmation issued before revocation, including when the earlier confirmation had no saved attempt. Bind confirmation to the approval key's observed revision so the same empty state cannot recur after revocation. ADM owns removal attempt results and stages them alongside the existing audit entry. Retention remains under `OI-6`.

The generation has one initial logical value for a new account/event pair. AUTH reads or initializes it under the account/access lock and advances it exactly once per effective account removal. Replay, an already-satisfied choice, and restriction lift leave it intact. An unreadable generation fails closed. VOL stamps the locked current generation at request creation and compares it again before making any decision. The storage type and concrete initial value do not affect equality or ordering and can be chosen at build time once AUTH and VOL agree on legacy data handling.

Key removal receipts by initiating administrator and attempt ID. Store the original event, target kind and ID, confirmed input identity, choice and exact result projection. Serialize the attempt key through commit or enforce uniqueness and re-read the winning receipt after a conflict. Keep the receipt and required lifecycle evidence available for the supported recovery contract. Duration and disposal remain an `OI-6` decision.

VOL stores the generation with the request. The unique key becomes account/event/generation, and same-event decline checks include historical generations. An older generation changes actionability while leaving the request status intact. VOL converts applicable held `ACTIVE` and `PENDING` assignments to existing `CANCELLED` under shift locks. Preserve terminal assignment rows and apply the VOL historical-hours contract to completed shifts.

Request review adds no ADM table. VOL's existing request state model supplies `PENDING → APPROVED` and `PENDING → DECLINED`. AUTH supplies event-scoped access records. ADM uses its existing audit store, recording actor, timestamp and decision with the request ID as the target. Retries and refused writes add no decision audit row.

The `UC-ADM-manage-shifts` tables below are fixed against `1bf931e`; column types and lengths are left to the build. The dashboard, notification, and review entities keep their earlier logical description.

```mermaid
erDiagram
    INF_EVENT ||--o{ SHIFT : "referenced by id"
    INF_LOCATION ||--o{ SHIFT : "referenced by id"
    INF_LOCATION ||--o{ LOCATION_STAFFING : "referenced by id"
    SHIFT ||--o{ VOLUNTEER_ASSIGNMENT : receives
    USER_ACCOUNT ||--o{ VOLUNTEER_ASSIGNMENT : books
    ADMINISTRATOR ||--o{ ADMIN_AUDIT_ENTRY : acts
    INF_EVENT {
        guid id "info.ReFrogEvents, INF-owned"
    }
    INF_LOCATION {
        guid id "info.DonationLocations, INF-owned"
    }
    SHIFT {
        guid id "adm.Shifts"
        guid event_id "no foreign key into info"
        guid location_id "no foreign key into info"
        datetimeoffset starts_at "UTC"
        datetimeoffset ends_at "UTC, after starts_at"
        int required_count "greater than 0"
        guid create_request_id "unique"
        guid created_by_account_id
        datetimeoffset created_at
        rowversion version "stale-edit check, second PR"
    }
    LOCATION_STAFFING {
        guid event_id "key part"
        guid location_id "key part"
        int default_required_count "greater than 0"
    }
    ADMIN_AUDIT_ENTRY {
        guid actor_account_id
        string action
        string target_type
        string target_id
        datetimeoffset occurred_at
    }
    VOLUNTEER_ASSIGNMENT {
        guid shift_id "VOL-owned"
        guid volunteer_id
        string status "PENDING ACTIVE CANCELLED DENIED"
    }
    USER_ACCOUNT {
        guid id "AUTH-owned"
    }
```

- **ADM new data (`adm` schema, `AdmDbContext`):** `Shifts` and `LocationStaffing` as drawn, plus `AdminAuditEntries` for administrator changes (no personal data beyond the actor's account ID). A default change never rewrites existing shifts. Event and location IDs are references to INF's records, checked through `EventConfigService` when a shift is created; no foreign key crosses the `adm` and `info` schemas (key decision 11).
- **INF data this build needs (`info` schema, `InfoDbContext`):** `DonationLocation` and `LocationSchedule` from [INF.md](INF.md)'s data model, added by INF when this use case is built. `UC-INF-view-locations` reads the same tables, so its owner is told first.
- **Reused data:** Volunteer `shift_assignment` records (`VOL`), Authentication account/role records (volunteer `NONE`/`APPROVED`) and contact data, donation records (`DON`), and shopping records (`SHP`). **No new personal records are needed solely for dashboard totals.**
- **No independent “available slots” table:** compute `max(required_count – (ACTIVE + PENDING), 0)` from one committed snapshot, while showing over-capacity as a separate problem if it occurs. VOL implements sign-up capacity checks while holding the ADM shift row lock; ADM takes that same lock for capacity edits and rejects capacities below held count. `ACTIVE` alone counts for approved staffing/hours; `PENDING` holds capacity but is separately shown as awaiting approval.
- **Notification outcome:** the shared Notifications component may need a minimal dispatch ID, audience and accepted/failed status for accurate reporting and retry; this is an **integration question**, not authorization to build a broad campaign/marketing or analytics system. Any retained recipient-level delivery data follows approved privacy and retention policy (`OI-6`).
- **Migration:** a first `AdmDbContext` migration creates the `adm` schema with `Shifts`, `LocationStaffing`, and `AdminAuditEntries`, with the check constraints drawn above and a unique index on `create_request_id`. It is its own commit, like INF's `InitialInfo`.

**VOL contract is authoritative:** ADM's `Shifts` table holds `required_count`, and VOL's separate `shift_assignment` table holds `PENDING`, `ACTIVE`, `CANCELLED`, or `DENIED` with unique `(shift_id, volunteer_id)`. ADM does **not** re-create that table. AUTH owns the event-scoped role and account restriction. `APPROVED` belongs to the VOL request's decision history and does not establish current access. Each location's default count for an event is ADM's `LocationStaffing`; the location itself and its operating hours are INF's.

## Reuse & cross-cutting

- **Authentication/authorization:** Use the architecture's shared signed-in identity/administrator-role mechanism, not an email string supplied by the browser; apply server-side permission checks to reads and writes (architecture §8.1).
- **Time:** Store comparable machine-readable timestamps, interpret/display event time in `America/Chicago`, test with a fixed clock (architecture §8.2.2).
- **Errors and input:** Reuse shared structured error response, server-side input validation, field messages and input preservation (architecture §§8.2.1, 8.2.3, 8.2.5).
- **Persistence and concurrency:** Treat each shift create/edit as one atomic business operation; no acknowledged success before commit. Guard duplicate retries and races with appropriate database constraints/transactions (architecture §8.2.8).
- **Logging/auditing/privacy:** Reuse centralized safe logging and administrator audit events; avoid exposing volunteers' contact data in dashboard or routine error messages. Retention is client/TCU governed, not guessed (architecture §§8.2.6–8.2.9; `OI-6`).
- **INF/ADM boundary:** Read the current event, its locations, and weekly operating hours only through INF's `EventConfigService`; never query `info` tables. When no event is planned or active, shift options and creation return `409 NO_CURRENT_EVENT` (key decision 11).
- **VOL/ADM boundary:** Reuse `ShiftService.findSignupCandidates(now)`, `findById(id)`, `lockForAssignment(id)` as called by VOL; `AssignmentQueryService.countsByShift` and `AssignmentService.confirmPending/denyPending` as provided by VOL. Hold the same shift lock for capacity changes.
- **Shift-claim review notice:** `UC-ADM-review-volunteer` sends its existing review notice after commit. `UC-ADM-review-volunteer-request` records the decision for the account profile and sends no notice.
- **Notifications:** Reuse one shared delivery adapter (also used for affiliation email and eventual reminders if specified), with no assumption about the selected provider or automatic push capability.

## Tests

Tests below are **specifications**, not code. They correspond to each main path and **every stated extension**; cross-cutting tests cover role enforcement and unreliable external dependencies.

| Use case, flow | Level | Asserts |
|---|---|---|
| `UC-ADM-view-dashboard` main | Integration | Admin receives all configured locations, correct persisted donation/shopping counts, volunteer required/assigned counts, and an unfilled-shift indicator. *#136:* volunteer coverage only; the donation and shopping counts are tested when DON and SHP are built |
| `UC-ADM-view-dashboard` 2a | Integration | Unauthenticated user gets `401`; signed-in non-admin gets `403`; neither receives dashboard data |
| `UC-ADM-view-dashboard` 3a | Integration | Location with no activity stays visible with zero/no-activity representation, not omitted or treated as unavailable |
| Dashboard source outage | Integration | If mandatory source is unavailable, request clearly fails rather than claiming stale/partial data is complete |
| `UC-ADM-manage-shifts` main | Integration (SQL Server) | An administrator creates a valid shift: `201`; stored start and end are the correct UTC instants for the Chicago input; the count is the location's default or the override; exactly one admin audit entry; VOL's `FindSignupCandidatesAsync` returns the shift |
| `UC-ADM-manage-shifts` 2a | Integration | Signed out gets `401 AUTHENTICATION_REQUIRED` and a signed-in non-administrator gets `403 ADMINISTRATOR_REQUIRED` on shift options, create, and staffing; an administrator whose role was removed after sign-in is refused on the next request; an unreadable role store gives `503 AUTHENTICATION_UNAVAILABLE`; nothing is stored |
| Admin write antiforgery | Integration | An administrator's create or staffing write without a valid `RequestVerificationToken` gets `400 ANTIFORGERY_INVALID` and stores nothing |
| `UC-ADM-manage-shifts` 4a | Unit + integration | Each case names its field and stores nothing: zero or negative count, unknown or closed location, date outside the event window, a weekday with no operating hours, a time outside them, end not after start, a local time that does not exist on a daylight-saving change, and no count with no location default; valid fields are returned unchanged |
| `UC-ADM-manage-shifts` 4b | Integration | A store failure returns `503 NOT_RECORDED` with no shift and no audit row (one rollback); a retry with the same `requestId` then creates exactly one shift |
| `UC-ADM-manage-shifts` duplicate submission | Integration | The same `requestId` and input twice gives one shift and the same response; the same `requestId` with changed input gives `409 REQUEST_ID_REUSED` |
| `UC-ADM-manage-shifts` no current event | Integration | With no planned or active event, shift options and create return `409 NO_CURRENT_EVENT` |
| Location default count | Integration | Setting a default applies to shifts created afterwards; an override changes only its shift; changing the default leaves existing shift counts unchanged; the change is audited |
| ADM/VOL shared shift contract | SQL Server concurrency | `LockForAssignmentAsync` joined to a transaction opened by another EF Core context holds the shift row until that transaction commits, so a concurrent ADM capacity change waits; UTC instants are returned |
| `UC-ADM-manage-shifts` 6a (second PR) | Integration | A proposed move or removal of a shift with held assignments first returns the affected volunteers; applying that move or removal is refused with `409 ASSIGNED_SHIFT_CHANGE_UNRESOLVED`; nothing changes |
| 6a shift list | Integration | An administrator gets the current event's shifts with held counts that exclude `CANCELLED` and `DENIED`; signed out gets `401`, a non-administrator `403`; no current event gets `409 NO_CURRENT_EVENT` |
| 6a1 affected volunteers | Integration | The preview names each held volunteer's email and status, leaves out `CANCELLED` and `DENIED` volunteers, stores nothing, and is refused to signed-out and non-administrator callers |
| 6a count change on a held shift | Integration | A count at or above held saves, bumps `version`, and writes one `SHIFT_CHANGED` audit entry; assignments are unchanged |
| 6a shift with no held volunteers | Integration | An edit passes the create checks (a bad field is a `422` naming it) and saves; removal deletes the shift with one `SHIFT_REMOVED` audit entry; removal with a `CANCELLED` or `DENIED` assignment on record is refused with `409 ASSIGNED_SHIFT_CHANGE_UNRESOLVED` |
| 6a stale version | Integration | A `PATCH`, `DELETE`, or preview with an old `expectedVersion` gets `409 SHIFT_VERSION_STALE`; a missing or malformed one gets `422` naming `expectedVersion`; nothing changes |
| 6a volunteers changed after the preview | Integration | A sign-up after the preview does not change the shift's `version`, but saving the edit is still refused with `409 SHIFT_VERSION_STALE`; a missing or malformed `expectedAffected` gets `422` naming it; nothing changes |
| 6a edit that changes nothing | Integration | Confirming an edit with no differences returns `200`, keeps `version`, and writes no audit entry |
| 6a write refusals | Integration | `PATCH` and `DELETE` refuse signed-out (`401`), non-administrator (`403`), missing antiforgery (`400`), and unknown shift (`404`); a store failure returns `503 NOT_RECORDED` with no change and no audit row |
| Capacity reduction to held count | Integration | One `ACTIVE` plus one `PENDING`, required 2; lowering to 1 yields `409 CAPACITY_BELOW_HELD`, no shift mutation |
| Capacity concurrent signup | Integration | Concurrent admin cap edit and volunteer sign-up cannot make held `ACTIVE + PENDING` exceed required count |
| `UC-ADM-review-volunteer` main approval | Integration | Admin approving a NONE account sets APPROVED role and all that person's PENDING assignments ACTIVE in one committed transaction; no held count changes |
| `UC-ADM-review-volunteer` deny (3a1) | Integration | Denying a single PENDING claim makes only that assignment DENIED, frees its slot, and does not approve/deny the account or other shifts |
| `UC-ADM-review-volunteer` save failure (4a) | Integration | Simulated failure rolls back both account approval and VOL assignments, with no outcome notification |
| `UC-ADM-review-volunteer` repeat (4b) | Integration | Repeat approval/denial leaves records unchanged and does not send another notice |
| `UC-ADM-review-volunteer` notice (5, 3a2) | Integration | After commit the affected person is notified; provider failure leaves approval/denial committed and is visible to admin |
| `UC-ADM-review-volunteer` unauthorized | Integration | Unauthenticated/non-admin user cannot list pending reviews, approve, or deny, even via direct API request |
| Dashboard status accuracy | Integration | One ACTIVE, one PENDING, one CANCELLED and one DENIED: held 2, approved 1, pending 1, cancelled/denied do not hold slots |
| `UC-ADM-notify-volunteers` main | Integration with fake provider | Authorized admin deliberately chooses `all_volunteers` or `no_shift_signups`; correct audience resolved and one explicit dispatch attempted; UI reports acceptance accurately |
| `UC-ADM-notify-volunteers` 4a | Integration with failing provider | Provider unavailable or rejects send => non-success status, no claim messages were sent; admin can retry appropriately |
| Notification authorization | Integration | Non-admin cannot trigger a send, including direct HTTP requests |
| No automatic broadcast | Integration | Volunteer cancels a shift without an administrator send action => no broadcast to other volunteers |
| Notification partial/ambiguous outcome | Integration with fake provider | Partial acceptance or timeout does not incorrectly report all recipients as sent; retry does not intentionally duplicate previously confirmed recipients |
| Time-zone boundary | Unit | A shift scheduled/displayed across daylight-saving transitions obeys configured `America/Chicago` semantics and validates the actual event operating window |
| Audit/privacy | Integration | Successful admin shift changes generate audit entries; logs and normal dashboard results exclude secrets and unnecessary volunteer PII |
| `UC-ADM-grant-volunteer-access` main | SQL Server integration + client | Commit approval, event-scoped role, same-event pending confirmations, and audit atomically. Other-event assignments, VOL requests and TCU verification stay unchanged. A later verified email change on the same account preserves access. |
| `UC-ADM-grant-volunteer-access` 2a | Integration | Reject signed-out, non-admin, unreadable authorization and invalid-antiforgery requests without writes. |
| `UC-ADM-grant-volunteer-access` 3a | Client | Cancel after the read-only context preparation sends no grant POST and stores no approval, attempt or audit. |
| `UC-ADM-grant-volunteer-access` 4a | Integration + client | Reject invalid email with a field error and retain the entered value. |
| `UC-ADM-grant-volunteer-access` 4b | SQL Server integration + client | Commit a pending approval and audit together. No access until verified matching sign-in. Wrong, unverified, affiliation-only or profile-only identity cannot claim it. |
| `UC-ADM-grant-volunteer-access` 4c | Integration with controlled AUTH lookup | Ambiguous identity returns account-resolution error and writes nothing. |
| `UC-ADM-grant-volunteer-access` 5a | SQL Server integration | Concurrent or repeated grants and claims produce one effective grant. A matching outstanding approval can be marked claimed for an already-active account without another grant. |
| `UC-ADM-grant-volunteer-access` 5b | SQL Server integration + client | Inject failures after staging and at commit. Check atomic rollback or honest uncertain outcome, original-event read-back, safe retry, and ordinary sign-in with a separate unconfirmed claim result. |
| Manual grant attempt recovery | SQL Server integration + client | Lose the winning POST response, race a second administrator and roll to a new event. Only the winner's saved attempt verifies its original result. A missing, unauthorized or unavailable read-back cannot confirm a save. Same-input replay adds no audit or grant. A recorded attempt rejects changed input. |
| Manual grant audit and sign-in result | SQL Server integration + client | Verify one audit for immediate grant or pending approval, then original-administrator attribution if a later claim creates access. An already-active claim changes only approval state. A known failure and an unknown commit both preserve a valid sign-in and display distinct claim outcomes. |
| Manual grant lifecycle races | SQL Server integration | Race claim or direct grant against rollover, revocation and restriction. No cross-event grant, restoration through an older approval, or duplicate grant audit. No invitation is sent. |
| `UC-ADM-review-volunteer-request` main, approve | SQL Server integration + client | List and detail identify the selected request. The committed approval, event-scoped role, applicable VOL confirmation and one audit row agree. Other-event assignments and TCU verification stay unchanged. The UI confirms after commit. |
| `UC-ADM-review-volunteer-request` main, decline | SQL Server integration + client | Commit the decline and one audit row, with AUTH state, assignments and verification unchanged. Show the saved decision. Neither decision dispatches a participant notification. |
| `UC-ADM-review-volunteer-request` 2a | Integration | Each route rejects signed-out, non-admin and unreadable admin-role cases before returning request data or writing anything. |
| `UC-ADM-review-volunteer-request` 2b | Integration + client | Return and render an empty pending list for the selected event. |
| `UC-ADM-review-volunteer-request` 4a | Integration + client | Missing request returns not found. An already-decided or prior-event request presents the saved status with decision controls disabled. An out-of-scope decision POST writes nothing. |
| `UC-ADM-review-volunteer-request` 5a | Client | Cancel the decision prompt and assert no write request was sent. |
| `UC-ADM-review-volunteer-request` 6a | SQL Server integration | Inject a confirmed failure before commit after changes are staged. Assert request, role, assignments and audit all retain prior state, and retry can succeed. |
| `UC-ADM-review-volunteer-request` 6b | SQL Server integration | Run competing same and opposite decisions in both winning orders. Assert one transition and audit, no duplicate grant, and a retry never restores access after a later removal. |
| Request review unknown commit / lost response | Integration + client | Distinguish a known rollback from an ambiguous commit. Exercise the read-only lookup after rollover and after later removal or expiry. Report the saved decision separately from current access. Pending, missing or unreadable results leave the attempted outcome uncertain. |
| Request review write guards | Integration | Invalid proof or choice writes nothing. Restricted approval changes no state. A request invalidated by removal remains ineligible after restriction lift. Rollover cannot cause a stale request to grant access for the newly configured event. |
| `UC-ADM-remove-volunteer-access` main, role only | SQL Server integration + client | Confirm the choice, commit the role removal, old eligibility invalidation, applicable assignment releases and one audit row together. An existing session loses role-derived capabilities and retains shopping eligibility from verified TCU email. |
| `UC-ADM-remove-volunteer-access` main, restriction | SQL Server integration + client | Commit removal and restriction together. Existing sessions enforce general-information-only access. Retained TCU verification has no effect on protected participation while restricted. |
| `UC-ADM-remove-volunteer-access` main, approval | SQL Server integration + client | Revoke the selected outstanding email approval, including with no matched account. Verify the permitted choice, retained history, one audit row, and no grant at later credential sign-in. |
| `UC-ADM-remove-volunteer-access` 2a and 2b | Integration | Reject signed-out, non-admin, unreadable admin-role and invalid-antiforgery cases before any change. Return not found for missing targets after authorization. |
| `UC-ADM-remove-volunteer-access` 3a | Client | Cancel the confirmation and assert no POST is sent. |
| `UC-ADM-remove-volunteer-access` 4a | SQL Server integration | Repeat a completed removal and race two equivalent removals. Assert one set of effects and one change audit. Replay an old attempt after a new grant and verify the new grant is untouched. |
| `UC-ADM-remove-volunteer-access` 4b | SQL Server integration + client | Inject failures after staging role, approval, assignment and audit changes. Assert full rollback and safe retry. Simulate a lost response, then check original-attempt read-back after rollover and preserve uncertainty when evidence is missing or unavailable. |
| Competing removals | SQL Server integration + client | Race role-only and role-plus-restriction in both orders. Assert one generation advance and one change audit. The losing attempt gets stale context and can apply its remaining choice only after a new confirmation and only if still applicable. |
| Removal vs. review | SQL Server integration | Start with an actionable `PENDING` request and use an account fixture eligible for the confirmed removal choice. If removal commits first, the row stays `PENDING` in the old generation and review writes no decision, role or audit, even after restriction lift. If approval commits first and creates a role, the old removal confirmation is stale. A removal confirmed against the new state preserves the `APPROVED` decision and revokes the role. Replaying the decision writes nothing. |
| Revocation vs. email claim | SQL Server integration | Start with an outstanding approval. If revocation wins, the approval is revoked and a later claim writes no role or grant audit. If claim wins, the approval remains claimed, its grant and audit stay committed, and the old revocation context returns stale. |
| Removal vs. direct grant | SQL Server integration | A grant that changes the observed account state makes the old removal context stale. An effective removal that wins advances the generation or approval revision, and an older grant confirmation cannot write. Lose an `EXISTING` response before revocation and verify replay cannot restore access, including with missing receipt evidence. An eligible new confirmation can create one new grant. |
| Removal vs. sign-up | SQL Server integration | Use an eligible future shift in the removal scope. When sign-up commits first, its held row becomes `CANCELLED` and held count decreases by one. When removal commits first, restriction prevents any new hold, while role-only removal allows eligible 5c sign-up to take at most one `PENDING` slot. Assert unrelated rows and counts. |
| Removal vs. rollover | SQL Server integration + client | When rollover wins, the stale POST writes no receipt, access, assignment or audit effect in either event. When removal wins, apply the change to the original event and read back its saved result after rollover. Assert the newly current event's role and requests are unchanged. |
| Restriction and in-flight authorization | Integration | Pause a protected operation after its successful live authorization, commit restriction, then allow that operation to finish under §8.1. The next protected operation using the same session is denied. Check the stronger VOL sign-up transaction separately. |
| Removal and historical request state | SQL Server integration + client | Preserve older request IDs and decisions. Older pending requests stay ineligible after lift. Allow a fresh request when eligible and keep the same-event decline guard across generations. Distinguish evidenced prior approval after removal or expiry from an unexplained approval with missing access. |

## Changes to the architecture-of-record

`UC-ADM-remove-volunteer-access` uses existing ownership and transaction boundaries in architecture §5.2 and §8.2.

No architecture change for `UC-ADM-review-volunteer-request`. Architecture §5.2 already assigns ADM the decision, VOL the request, and AUTH the access state.

`UC-ADM-grant-volunteer-access` uses those ownership boundaries and adds no architecture decision.

**Administration includes `UC-ADM-review-volunteer` in its responsibility in architecture §5.2.** The existing architecture already identifies Administration, Volunteer Scheduling, shared Authentication/Notifications and the supporting Donation/Shopping areas. **A future clarification is needed** on canonical event/location operating-window ownership and notification-provider/dispatch semantics; if this changes component responsibilities or dependencies, update `architectural-design.md` and record an appropriate `KD-*` decision **in the same PR** before implementing that change.

**`UC-ADM-manage-shifts` revision (issue #108):** architecture §5.2 now records INF as the owner of events, locations, and operating hours, with Administration and Volunteer Scheduling depending on INF for them, and replaces the note that folded location setup into Administration with `OI-31`. [VOL.md](VOL.md) and [INF.md](INF.md) were updated in the same pull request to name INF's `EventConfigService`.

## Open questions & risks

- **Shared contracts.** Confirm #150's event cutoff, account locking and enlistment, VOL's assignment-confirmation and concurrent sign-up or denial contracts, and the removal design's revocation contract. Confirm AUTH can stage the ADM audit through the same transaction. If same-event pending claims coexist with an already-active role, confirm reconciliation with VOL before implementation.
- **Retry after an existing-state response and later revocation.** The merged [removal design](#uc-adm-remove-volunteer-access-remove-volunteer-access) calls for an `EXISTING` attempt receipt and a confirmation bound to the observed AUTH access generation or approval revision. The receipt records the result without creating another approval. The revision guard must also cover an old attempt with no receipt. Confirm the shared contract with AUTH before either build, then carry it through the grant API, persistence, and test specifications above. Use read-back for uncertain outcomes. A fresh grant after revocation requires explicit confirmation against current state.

| Removal dependency | Required resolution before build |
|---|---|
| [#150](https://github.com/evelyntrann/cosc-40943-team-3-refrog/issues/150), AUTH and INF | Legacy-role policy and mechanics recorded in [AUTH.md](AUTH.md#legacy-volunteer-roles-without-an-event-id), team decision 2026-12-01: existing roles are test data; saved administrator-approved requests provide event approval evidence. Missing approval and unavailable evidence have distinct outcomes. Confirm physical migration execution, cutoff, lifecycle evidence, transactional enlistment and lock ordering. AUTH and protected-area owners confirm the shared live restriction interface and consumer inventory. |
| [#151](https://github.com/evelyntrann/cosc-40943-team-3-refrog/issues/151), AUTH and VOL | Confirm generation access and ownership, transition of any pre-existing data, prior-event read-back and cross-schema history. |
| [#154](https://github.com/evelyntrann/cosc-40943-team-3-refrog/issues/154), AUTH and ADM | #189 supplies the grant confirmation, `EXISTING` receipts, shared normalized-email and approval-key locks, and approval revisions. The #184 build decisions above define discovery and target eligibility. |
| Assignment release, VOL and INF | #185 supplies the account-before-shift lock contract. The #184 build decisions above define exactly which assignments release capacity. |
| Off-season revocation, AUTH and INF | Resolved in the #184 build decisions above. |
| Choice and audit policy, ADM and use-case owner | Resolved in the #184 build decisions above. |
| `OI-6`, client and TCU data-governance owner | Resolve retention and disposal policy for attempt receipts and lifecycle evidence. The design sets no duration. |

| Question / risk | Owner or source | Impact / interim handling |
|---|---|---|
| **Request decision build dependencies** | AUTH, VOL, ADM owners | Confirm merged #150 access locking and the event-scoped grant contract. The review build also needs #151's request store and VOL's decision and assignment-confirmation contracts. Confirm assignment lock ordering against signup before building the approval path. |
| **Removal invalidation contract** | ADM, AUTH and VOL owners | Define how removal atomically invalidates older pending requests and how review recognizes them, including after a restriction is lifted. Preserve the existing request lifecycle while this contract is finalized. |
| **Prior-event reconciliation dependency** | ADM and VOL owners | VOL must supply the read-only historical decision projection by original request ID. |
| **Historical approval after role-only removal or expiry** | AUTH, VOL and removal-design owners | A same-choice retry must never replay the grant. Reconcile the historical approval with `VOL.md`'s `APPROVED` plus `NONE` handling through #151 and the removal design before relying on that combination as normal state. |
| **Requirements baseline** | Team owner | Verify the latest approved use cases and architecture before merging this design |
| **Role/account + VOL transactional write boundary** | ADM, VOL and Authentication owners | Approval requires account role change and assignment confirmations in one DB transaction; confirm shared DB/transaction manager |
| **Approval-versus-denial race** | Team and client | A DENY arriving after account approval would target an ACTIVE signup; default is to refuse `409`, but acceptance/alternative must be documented in use case |
| **Assigned-shift edit/removal policy (extension 6a, `OI-34`)** | Wendy Macias / ReFrog organizers | Need decision on cancellations, impact confirmation and whether/how assigned volunteers are told; until decided, preview first, allow only a count at or above held, and block moving or removing the shift |
| **Email/push/provider selection and send result semantics** | Team architecture/operations owner and client | No assumed platform, delivery guarantee, repeat cadence, or partial-retry design; provider adapter must expose reliable acceptance/failure status |
| **Which volunteer contacts are eligible for broad notification** | Client and `VOL`/Identity owners | Resolve recipient eligibility/availability, communication preference and whether “everyone” includes volunteers with no contact method; do not invent opt-in rules |
| **Who creates events, locations, and operating hours (`OI-31`)** | Team, then client | INF owns them (key decision 11) but no use case writes them; until `OI-31` is answered they are loaded by a deployment script, and the use case's "operating days … editable only by administrators" cannot be met |
| **May shifts overlap at one location (`OI-30`)** | Client | No overlap rule is enforced; if the client wants one, it is a new 4a check |
| **Two EF Core contexts in one transaction** | ADM and VOL owners | *Settled in #111 by `SqlUnitOfWork`* (developer decision); `ShiftServiceTests` shows a concurrent capacity change waits until another context's transaction commits. VOL's owner should confirm the seam before building sign-up on it |
| **Concurrent staffing edits/assignment and duplicate submits** | `ADM`/`VOL` owners | Agree on shift/capacity invariant, shared IDs, transaction/locking and duplicate request strategy before independent implementations |
| **Retention and hosting ownership (`OI-6`, `OI-12`, related hosting questions)** | Client, TCU governance and team | Do not invent retention periods or hosting; implement under approved operational policy |
| **No unsupported analytics or auto-alert scope** | Area owner/reviewer | Keep MVP to the four documented ADM use cases; no automatic per-cancellation volunteer blast, marketing campaign features, real-time inventory, or abuse flagging inside ADM |

## Questions test (required before opening the PR)

In a **fresh agent session in plan mode**, provide only: the four ADM use cases, their cited business rules, architecture section 8, and **this** design. Ask:

> List every point you would still have to guess to implement `UC-ADM-view-dashboard`, `UC-ADM-manage-shifts`, and `UC-ADM-notify-volunteers`, and `UC-ADM-review-volunteer`. For each, say what you would guess and whether a wrong guess could violate a requirement. Do not write code.

For the removal revision, use `UC-ADM-remove-volunteer-access` and its cited rules as the test scope. Ask the same questions about that use case, including races with request review, email claim, and rollover.

For each finding, update this design **or** state why the guess cannot violate a requirement. Paste the resulting question/answer list into the PR description under **How it was verified**, inside a collapsed `<details><summary>Questions test</summary>…</details>` section. A teammate other than this document's author must review and approve the PR before anyone starts implementation from it.
