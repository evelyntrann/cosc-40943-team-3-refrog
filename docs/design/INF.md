# Event & Location Information (`INF`) Design

**Project:** Refrog
**Team:** Team 03
**Area:** `UC-INF-*`

> **Realizes:** `UC-INF-view-event-info`, `UC-INF-view-locations`, `UC-INF-view-role-guides`, `UC-INF-view-install-guide`
> **Depends on:** `BR-event-schedule`, `BR-event-in-person`, `BR-free-shopping`, `BR-shopper-tcu-affiliation`, `BR-donation-ease`, `BR-location-staffing`
> **See:** [use-cases.md](../requirements/use-cases.md#area-event--location-information-inf), [business-rules.md](../requirements/business-rules.md#event-operations), [architectural-design.md §5.2](architectural-design.md#52-use-case-areas-and-components)
> **Designed against:** `7ca0391`

---

_**How to use this template.** Copy it to `docs/design/<area>.md`, named for the lowercase area code (`ord.md` for `UC-ORD-*`). Instructions appear in italic square brackets; leave them in place until the document is stable, because the agent reads them on every later pass. The full worked example is Project Pulse's [`not.md`](https://github.com/Washingtonwei/project-pulse/blob/main/docs/design/not.md); read it for the shape, not for the answers._

_**What this document is.** The **design-of-record** for one use case area: how the code will realize its use cases, written **before** the code and approved before anyone builds from it. It is the last document your agent reads before it writes code, so anything it leaves out, the agent invents. Your [architecture-of-record](architectural-design.md) is the map of the whole system and stops at each component's responsibility; this document goes one level down, inside one area, against real code._

_**What it is not.** A copy of your use cases. It **cites** `UC-*`, `FR-*`, and `BR-*` by identifier and never restates what the system shall do; it says only how. It is also not a transcript of the code. Once code exists, link to the files rather than describing every class, column, or getter._

_**One document per area, not per use case.** Your area gains use cases over the term. The overview, the class diagram, and the data model are **revised in place** when it does. The sequence diagrams, the API contract rows, and the test rows are **appended**, one set per use case. Never add a `## UC-…` section that repeats the whole skeleton._

_**How much to write.** Pin down what a wrong guess would break: a requirement, a business rule, a quality attribute, or the contract between two parts of your team. Leave the rest for the agent to derive while it builds: variable names, field types, exact JSON, column lengths. When you are unsure, ask which side of that line a detail falls on, not whether it is interesting._

_**Write it in this order.** Each step is one person's or one pair's work, and the order is the point:_

1. _**Sketch it yourselves first.** Before you open the agent, draw the main success scenario's sequence diagram and write the API contract rows by hand, from the use case and your architecture-of-record. Twenty minutes, on paper or in this file._
2. _**Have the agent draft it.** Give the agent this template, the use case, the business rules it cites, your architecture-of-record's section 8 (Crosscutting Concepts), and the relevant existing code, and ask for a draft of this document. Use plan mode, so it proposes before it writes._
3. _**Compare the two.** Where the agent's draft differs from your sketch, decide which is right and why. What it found that you missed goes in; what you knew that it could not have known is the context your specification is missing, so fix the specification too._
4. _**Run the questions test** (the last section) and fix what it finds._
5. _**Open a pull request.** A teammate who did not write it reviews and approves it. Nobody starts an implementation branch from this design until it is merged._

---

## Overview

_[One paragraph: what this area does, which components of your [architecture-of-record](architectural-design.md) it lives in, and what it reads from or calls in other areas. Link the container diagram rather than redrawing it. If this design changes the architecture-of-record, say so here and list the change under "Changes to the architecture-of-record" below._

_Example, from the Cafeteria Ordering System:_

_Ordering takes a patron's meal order from menu selection to a confirmed, payroll-charged order. It is the `ORD` area of the API ([containers](architectural-design.md#51-containers), [use case areas](architectural-design.md#52-use-case-areas-and-components)), reads the day's menu from `menu`, and asks the Payroll System to authorize the deduction before an order is stored (`DE-payroll-integration`).]_

Event & Location Information (`INF`) provides public, unauthenticated access to active ReFrog event schedules, operational role participation guidelines, physical site locations, and a cross-platform progressive web app (PWA) installation guide. It is the `INF` area of the API (formerly `LOC`, [containers](architectural-design.md#51-containers), [use case areas](architectural-design.md#52-use-case-areas-and-components)). It owns the event, its locations, and their operating hours, and exposes them to other areas through `EventConfigService`; Administration and Volunteer Scheduling read them there and never query `info` tables (`ADM.md` key decision 11). Because location and operational details change each season (e.g., adding an 8th pod, varying weekday operating hours), `INF` serves dynamic location listings, map pin navigation URLs (for Google/Apple Maps), and visual guide/infographic assets. It also provides an automated installation walkthrough (`UC-INF-view-install-guide`) detecting whether a user is on Android, iOS, Windows, macOS, or Linux to present tailored home screen installation buttons/steps and a PWA installation FAQ. It prioritizes concise, actionable event instructions for donors, shoppers, and volunteers over static historical narrative.

## Components & classes

_[One class diagram for the whole area, and one line per class or file saying what it does and whether it is **new** or **reused**. Show only what a reader needs to see how the parts relate: classes, their key methods, their dependencies. Fields and getters belong to the code._

_**If your repository has no code for this area yet**, which is the normal case for your proving slice, list the files you expect the agent to create, with the paths your architecture-of-record's conventions give them, and mark them all new. The agent then builds into the structure you chose rather than one it improvised._

_Example:_]

```mermaid
classDiagram
    direction LR
    class OrderController {
        <<new>>
        +placeOrder(PlaceOrderRequest) Response
    }
    class OrderService {
        <<new>>
        +placeOrder(patronId, items, deliverySlot) Order
    }
    class PayrollClient {
        <<new>>
        +authorizeDeduction(patronId, amount) Authorization
    }
    class MenuService {
        <<reused, menu>>
        +findAvailableItems(date) List~MenuItem~
    }
    OrderController --> OrderService
    OrderService --> MenuService
    OrderService --> PayrollClient
```

- _`ordering/OrderController` (new): the HTTP entry point; validates the request shape and nothing else._
- _`ordering/OrderService` (new): checks the cut-off, availability, and payroll authorization, then stores the order._
- _`ordering/PayrollClient` (new): the only class that talks to the Payroll System._
- _`menu/MenuService` (reused): called through its service, never its repository._

```mermaid
classDiagram
    direction LR
    class InfoController {
        <<new>>
        +getEventOverview() Response
        +getLocations() Response
        +getLocationDetail(locationId) Response
        +getRoleGuides(role) Response
    }
    class InfoService {
        <<new>>
        +getActiveEventInfo() EventInfoDTO
        +getActiveLocations() List~LocationSummaryDTO~
        +getLocationDetail(locationId) LocationDetailDTO
        +getRoleGuides(role) RoleGuideDTO
    }
    class MapLinkBuilder {
        <<new>>
        +Build(latitude, longitude, mapPinUrl) String
    }
    class IEventInfoStore {
        <<INF store>>
        +FindActiveEventAsync() EventInfo
        +ListActiveEventLocationsAsync() List~LocationInfo~
        +FindActiveEventLocationAsync(locationId) LocationInfo
    }
    class EventConfigService {
        <<new, INF-owned, read by ADM and VOL>>
        +GetCurrentEventAsync() ReFrogEvent
        +GetCurrentEventForUpdateAsync() ReFrogEvent
        +GetLocationsForEventAsync(eventId) List~DonationLocation~
    }
    class ClientPlatformDetector {
        <<new, client>>
        +detectOperatingSystem() String
        +detectBrowser() String
    }
    class PwaInstallManager {
        <<new, client>>
        +isStandalone() Boolean
        +isPromptAvailable() Boolean
        +triggerNativePrompt() PromptOutcome
    }

    InfoController --> InfoService
    InfoService --> MapLinkBuilder
    InfoService --> IEventInfoStore : reads the ACTIVE event and its locations
    InfoController --> RoleGuideService : UC-INF-view-role-guides
    RoleGuideService --> IRoleGuideStore
    IRoleGuideStore <|.. EfRoleGuideStore
```

- `info/InfoController` (new): public HTTP entry point serving event overview information, location summaries, location details, and role participation guidelines. Does not require authentication.
- `info/InfoService` (new): reads published event configuration, location schedules, and role guidelines, assembling responsive DTOs for the client.
- `info/MapLinkBuilder` (new): the map button's link: the universal `https://maps.google.com/?q=lat,lng` link from coordinates, else an organizer's stored https map pin, else none (UC-INF-view-locations 3a; owner decision, #163).
- `src/Backend/ReFrog.Server/Features/Info/EventConfigService` (new, INF-owned): the read service other areas use for INF's data. `GetCurrentEventAsync` returns the **current event**, the one event whose status is `PLANNED` or `ACTIVE`; `GetCurrentEventForUpdateAsync` returns it under a lock held until the caller commits (VOL's access requests and later event rollover take it); `GetLocationsForEventAsync` returns the event's locations with their weekly operating hours; `FindEventAsync` looks up any event by id (ADM's location-staffing route answers `404` for an unknown event). It has no write methods until a use case configures events (`OI-31`). Built for `UC-ADM-manage-shifts` (#111) behind `IEventConfigStore` / `EfEventConfigStore`; the coordinated locking form and shared `InfoDbContext` transaction participation were completed for `UC-VOL-request-access` (#120).
- `ClientPlatformDetector` (client): the detection functions in `src/Frontend/ReFrog.Client/wwwroot/js/pwa-install.js`, inspecting `navigator.userAgent` and platform hints, with touch-based iPadOS detection before macOS. Browser detection distinguishes Safari, Chrome, Edge, Firefox, Opera, and unknown; prompt support is determined by the captured event, never the browser name.
- `PwaInstallManager` (client): `window.refrogInstall` in the same script retains `beforeinstallprompt` before Blazor starts, detects standalone mode (including iOS `navigator.standalone`), and invokes the single-use native prompt. An open guide subscribes through a disposable Blazor interop reference; browser events publish snapshots without storing device signals.

**Installation build decisions (issue #169).** The implementation uses a public Blazor route `/get-app`, with no backend installation endpoint or persistence. The user's instruction to continue follows the proposed client-only guide and installation setup. The shared trunk (`9e0c498`) consists of the manifest, startup links, and browser adapter; the guide, navigation link, and rendered component tests are the leaf, built after the implementation workflow's trunk review.

**Installation guide as built (#169).** [InstallGuidePage](../../src/Frontend/ReFrog.Client/Features/Info/InstallGuidePage.razor) and its code-behind own the browser subscription and presentation state; [InstallGuideContent](../../src/Frontend/ReFrog.Client/Features/Info/InstallGuideContent.cs) owns manual instructions and FAQ content. Platform buttons are a labelled group with `aria-pressed`, usable with standard keyboard button interaction; they update a polite live region without navigation. The current browser's native installation action is offered only for its detected platform (or the initial unknown-platform guidance), so selecting another device never misrepresents what the action installs. Numbered steps use inline menu/share/action symbols, not screenshots. FAQ buttons expose `aria-expanded` and control hidden answer panels. macOS Safari uses Add to Dock; iOS guidance uses Safari's Share menu. Wording was checked against [Apple's iPhone guidance](https://support.apple.com/guide/iphone/bookmark-a-website-iph42ab2f3a7/ios), [Apple's Mac guidance](https://support.apple.com/en-us/104996), and [Chrome's installation guidance](https://support.google.com/chrome/answer/9658361?hl=en&co=GENIE.Platform%3DDesktop). Native browser behavior and visual/accessibility checks still require real-device evidence.

**Event-info build note (issue #99).** `UC-INF-view-event-info` is built in `src/Backend/ReFrog.Server/Features/Info/` (`InfoEndpoints`, `InfoService`, `IEventInfoStore`, and `Persistence/` with `InfoDbContext` and `EfEventInfoStore`), `src/Backend/ReFrog.Shared/Info/`, and `src/Frontend/ReFrog.Client/Features/Info/` (`EventInfoPanel` on the landing page, `EventInfoView`). INF owns the `ReFrogEvent` table and reads it through its own store, and no write path is built because no use case configures events yet (`OI-31`). When one is specified, its screen calls an INF write service; no other area writes `info` tables. `InfoDbContext` keeps its tables and migration history in the `info` schema so area migrations do not collide in the shared database. Only an event with status `ACTIVE` is shown; every other status, or none, is extension 2a. At most one event may be `ACTIVE` (filtered unique index), and an event cannot end before it starts (check constraint). **Revision for `UC-ADM-manage-shifts` (issue #108):** the current event that ADM and VOL use is the one event whose status is `PLANNED` or `ACTIVE`, so at most one event may be `PLANNED` or `ACTIVE`. *As built (#111):* widening the filtered unique index on `Status` would still admit one `PLANNED` and one `ACTIVE` row, so it is replaced by a unique index on a stored computed column `CurrentEventKey` that is the same constant for every `PLANNED` or `ACTIVE` event and the event's own id otherwise. An index on a computed column means any session that writes `info.ReFrogEvents` needs `SET QUOTED_IDENTIFIER ON`; EF Core, SqlClient, and the VS Code MSSQL extension set it, but `sqlcmd` needs `-I`, which matters for the deployment script that loads events until `OI-31` is answered. This page still shows dates only for `ACTIVE` (`OI-28`).

**Locations build note (issue #163).** `UC-INF-view-locations` is built in the same three folders: `InfoEndpoints` (two routes), `InfoService.GetLocationsAsync` / `GetLocationAsync`, `MapLinkBuilder`, two reads added to `IEventInfoStore` / `EfEventInfoStore`, `ReFrog.Shared/Info/LocationContracts.cs`, and the client's `LocationsPage` (`/locations`), `LocationDetailPage` (`/locations/{locationId}`), `LocationHoursTable`, `LocationsView`, and `LocationDetailView`, with a Locations link in the header. *As built:* `InfoService` reads INF's own `IEventInfoStore`, as the event overview does, not `EventConfigService`, whose `ConfiguredLocation` carries only what ADM and VOL need; no migration, because #108 and #111 already created `DonationLocation` and `LocationSchedule`. Decisions taken by the owner before the build (#163): only the `ACTIVE` event's locations are public, as for the event overview while `OI-28` is open; `CLOSED` locations are neither listed nor found by id, and `OPEN` and `FULL` are listed alike until `OI-32` says what `FULL` means to the public; the map link follows `MapLinkBuilder` above, and the use case's map URL has no label, so none is sent; step 4 is a detail page served by its own endpoint and shows the fields that exist (address, hours, map link, pod notes, site map), while access instructions and accepted item categories have no field (`OI-35`). The `activeOnly` parameter was not built, because no step of the use case asks for inactive locations.

### Volunteer access cutoff proposal for #150

For `FR-AUTH-volunteer-lifecycle`, propose treating `EndDate` as inclusive in `America/Chicago`. The exclusive cutoff is **12:00 a.m. local time on the calendar day after `EndDate`**. INF converts that local date and time to a UTC instant on its event configuration projection. Apply the same rule through current-event reads, the locked selector, and `FindEventAsync(eventId)` so AUTH can read the original grant event. AUTH compares its injected clock to that instant. Eligibility ends at equality.

This proposal uses the existing required `EndDate` for demo seed and existing events. It does not need a new configuration field or event-edit UI under `OI-31`. An explicitly configured per-event end time would support an earlier closing hour if required, with a separate configuration and migration decision. Ask the INF owner to confirm the inclusive-date rule before build. Validate local calendar conversion across daylight-saving changes, the exact cutoff, a missing or unavailable event, and agreement between current, locked, and by-ID reads.

## Sequence

_[One sequence diagram per use case for its main success scenario, plus one for each extension that does not just return an error. **Label each interaction with the use case step it implements**, so a reviewer can check that every step is realized and nothing extra was invented. Use `alt` blocks for extensions that branch off the main flow. Give each use case its own `###` heading; that heading is the anchor your traceability matrix cites._

_Example:]_

### _UC-ORD-place-order: placing an order_

```mermaid
sequenceDiagram
    actor P as Patron
    participant WEB as Web front end
    participant OC as OrderController
    participant OS as OrderService
    participant MS as MenuService
    participant PC as PayrollClient
    P->>WEB: Choose items and a delivery slot (steps 3 to 5)
    WEB->>OC: POST /api/orders
    OC->>OS: placeOrder(patronId from the session, items, slot)
    alt after the 10:00 cut-off (3a)
        OS-->>OC: refused, CUTOFF_PASSED
    else
        OS->>MS: findAvailableItems(today)
        alt an item sold out (4a)
            OS-->>OC: refused, ITEM_UNAVAILABLE, with the item
        end
        OS->>PC: authorizeDeduction(patronId, total) (step 7)
        alt patron not registered for deduction (7a)
            PC-->>OS: declined
            OS-->>OC: refused, PAYROLL_NOT_REGISTERED
        end
        OS->>OS: store the order (step 8)
        OS-->>OC: order number, delivery slot
    end
    OC-->>WEB: 201, or the error for the extension
    WEB-->>P: Confirmation (step 9), or what to fix
```

### UC-INF-view-event-info: View overall event dates and general information

```mermaid
sequenceDiagram
    actor U as User (Visitor / Participant)
    participant WEB as Web front end (PWA)
    participant IC as InfoController
    participant IS as InfoService
    participant DB as Database

    U->>WEB: Open app / click Event Info (step 1)
    WEB->>IC: GET /api/v1/info/event
    IC->>IS: getActiveEventInfo()
    IS->>DB: Query the ReFrogEvent whose status is ACTIVE
    alt No active event scheduled (2a)
        DB-->>IS: none (no event, or only PLANNED / CLOSED / ARCHIVED)
        IS-->>IC: status OFF_SEASON
        IC-->>WEB: 200 OK (status OFF_SEASON)
        WEB-->>U: Display general mission & notice of pending dates (step 2a1)
    else Active event found
        DB-->>IS: Event record (dates, hours, campus overview)
        IS-->>IC: EventInfoDTO
        IC-->>WEB: 200 OK with event payload (step 2)
        WEB-->>U: Display event dates, daily hours, and campus overview (step 3)
    end
```

### UC-INF-view-locations: View site locations, hours, map pins, and infographics

```mermaid
sequenceDiagram
    actor U as User (Donor / Shopper / Volunteer)
    participant WEB as Web front end (PWA)
    participant IC as InfoController
    participant IS as InfoService
    participant MLB as MapLinkBuilder
    participant DB as Database

    U->>WEB: Select Locations / Site Map (step 1)
    WEB->>IC: GET /api/v1/info/locations
    IC->>IS: getActiveLocations()
    IS->>DB: Query the ACTIVE event's DonationLocations & LocationSchedules (CLOSED left out)
    alt No locations configured (2a)
        DB-->>IS: Empty list
        IS-->>IC: Empty location list
        IC-->>WEB: 200 OK (empty)
        WEB-->>U: Show notice that location assignments are finalizing (step 2a1)
    else Locations found
        loop For each location
            IS->>MLB: Build(lat, lng, mapPinUrl)
            MLB-->>IS: "https://maps.google.com/?q=..."
        end
        IS-->>IC: List of LocationSummaryDTOs (name, schedules, mapLink, infographicUrl)
        IC-->>WEB: 200 OK (step 2)
        WEB-->>U: Render location cards with hours, map buttons, and visual site guides (step 3)
    end
    opt User selects a location (step 4)
        U->>WEB: Select View details
        WEB->>IC: GET /api/v1/info/locations/{locationId}
        IC->>IS: GetLocationAsync(locationId)
        IS->>DB: Query that location of the ACTIVE event
        alt Listed location
            IC-->>WEB: 200 OK (detail with pod notes)
            WEB-->>U: Show address, hours, map button, pod notes, site map
        else Unknown, CLOSED, or not in the ACTIVE event
            IC-->>WEB: 404 NOT_FOUND
            WEB-->>U: Say the location is not listed for the current event
        end
    end
    opt User clicks 'Open in Maps' (3a)
        U->>WEB: Tap map navigation button
        WEB->>U: Launch native Apple Maps / Google Maps via external URL (step 3a1)
    end
```

### UC-INF-view-role-guides: View participation guidelines for donors, shoppers, and volunteers

```mermaid
sequenceDiagram
    actor U as User (Donor / Shopper / Volunteer)
    participant WEB as Web front end (PWA)
    participant IC as InfoController
    participant IS as InfoService
    participant DB as Database

    U->>WEB: Open "How to Participate" page (step 1)
    WEB->>U: Display role tabs: [Donors] [Shoppers] [Volunteers] (step 2)
    U->>WEB: Select specific role tab (e.g., "Donors") (step 3)
    WEB->>IC: GET /api/v1/info/guides?role=DONOR
    IC->>IS: getRoleGuides("DONOR")
    IS->>DB: Query ACTIVE event and its DONOR EventGuideline
    DB-->>IS: Guidelines list (steps, accepted items, etiquette)
    IS-->>IC: RoleGuideDTO
    IC-->>WEB: 200 OK (step 4)
    WEB-->>U: Render concise, step-by-step participation guide for selected role (step 4)
    opt User switches role tab (4a)
        U->>WEB: Click "For Shoppers" tab
        WEB->>IC: GET /api/v1/info/guides?role=SHOPPER
        IC-->>WEB: 200 OK
        WEB-->>U: Render Shopper guidance dynamically (step 4a1)
    end
```

### UC-INF-view-install-guide: View app installation guide and device instructions

```mermaid
sequenceDiagram
    actor U as User (Visitor / Participant)
    participant WEB as Web front end (PWA)
    participant CPD as ClientPlatformDetector
    participant PIM as PwaInstallManager
    participant BRW as Browser Native Dialog

    U->>WEB: Open "Get the App" / tap install banner (step 1)
    WEB->>CPD: detectOperatingSystem()
    CPD-->>WEB: OS (Android | iOS | Windows | macOS | Linux)
    WEB->>PIM: checkInstallCapability()
    alt Already installed in standalone mode (4b)
        PIM-->>WEB: ALREADY_INSTALLED
        WEB-->>U: Display "ReFrog is installed" status and management tips (step 4b2)
    else Native prompt supported (3a)
        PIM-->>WEB: NATIVE_PROMPT_SUPPORTED (held beforeinstallprompt event)
        WEB-->>U: Preselect detected OS tab, show "Install App" button & guidance (step 4)
        opt User clicks "Install App" button (3a)
            U->>WEB: Click "Install App"
            WEB->>PIM: triggerNativePrompt()
            PIM->>BRW: prompt()
            BRW-->>U: Native installation confirmation dialog
            U->>BRW: Accept installation
            BRW-->>PIM: outcome = 'accepted'
            PIM-->>WEB: Transition button to installed state (step 3a3)
        end
    else Manual browser addition required (e.g. Safari on iOS)
        PIM-->>WEB: MANUAL_STEPS_REQUIRED
        WEB-->>U: Preselect iOS tab, show Share -> "Add to Home Screen" steps (step 4)
    end
    WEB-->>U: Display expandable Installation FAQ accordion (step 5)
    opt User selects different OS tab (4a)
        U->>WEB: Select different platform tab (e.g. Windows)
        WEB-->>U: Render selected platform install instructions (step 4a2)
    end
```

## API contract

_[One row per endpoint, scheduled job, or message this area adds or changes, appended per use case. **This section is never dropped**: before the code exists it is the only thing the person (or agent session) building the front end and the one building the back end both read. Name the caller and who may call it, the request fields, the success response, and the error each extension returns. Leave field types and exact JSON to the agent unless a wrong guess would break something, such as a format another system depends on. Use the error shape your architecture-of-record's section 8.2 fixes; do not invent one here._

_Example:]_

| Endpoint or job | Caller (who may) | Request | Success | Errors, by extension |
|---|---|---|---|---|
| _`POST /api/orders`_ | _A signed-in patron, for herself only; the patron comes from the session, never the body_ | _Menu item ids and quantities, delivery slot id_ | _`201`: order number, total, delivery slot_ | _3a: `409 CUTOFF_PASSED`. 4a: `409 ITEM_UNAVAILABLE` naming the item. 7a: `402 PAYROLL_NOT_REGISTERED`. Not signed in: `401`._ |
| _`GET /api/orders/{orderId}`_ | _The patron who placed it, or cafeteria staff_ | _None_ | _`200`: items, total, slot, status_ | _Another patron's order: `404`, so the response does not reveal that the order exists (`QS-cross-employee-order-denied`)._ |

| Endpoint or job | Caller (who may) | Request | Success | Errors, by extension |
|---|---|---|---|---|
| `GET /api/v1/info/event` | Anyone (public, unauthenticated) | None | `200 OK`, in the shared `ApiResponse<T>` envelope (architecture §8.2.3): `{ status, eventYear, scheduleWindow: { startDate, endDate, dailyHoursDescription }, campusOverview, overallInfographicUrl }`. `status` is `ACTIVE`, or `OFF_SEASON` (2a) with every other field null. Dates are calendar dates in America/Chicago | Unexpected failure: `500 UNEXPECTED_ERROR` from the shared handler. |
| `GET /api/v1/info/locations` | Anyone (public, unauthenticated) | None | `200 OK`, in the shared `ApiResponse<T>` envelope: `{ locations: [{ locationId, name, address, operatingSchedule: [{ dayOfWeek, openTime, closeTime }], mapUrl, infographicUrl }] }`, the `ACTIVE` event's locations except `CLOSED`, by name. `dayOfWeek` is a day name (`"Monday"`); times are America/Chicago local. An empty list is 2a; `mapUrl` is null when there is no map link (3a) | Unexpected failure: `500 UNEXPECTED_ERROR` from the shared handler. |
| `GET /api/v1/info/locations/{locationId}` | Anyone (public, unauthenticated) | Path: `locationId` (GUID) | `200 OK`, in the envelope: the list fields plus `podNotes` (access instructions and accepted categories have no field, `OI-35`) | Unknown, `CLOSED`, or not in the `ACTIVE` event, or not a GUID: `404 NOT_FOUND`. Unexpected failure: `500 UNEXPECTED_ERROR`. |
| `GET /api/v1/info/guides` | Anyone, including restricted accounts | Optional `role`, defaults to `DONOR`; only exact `DONOR`, `SHOPPER`, `VOLUNTEER` | `200 OK` in shared `ApiResponse<T>`: `{ hasActiveEvent, guide }`; guide is null if absent, otherwise `{ role, title, summaryText, instructionalSteps: [{ title, body }], rulesSummary, faqs: [{ question, answer }] }`. Only the ACTIVE event is read. | Invalid role: `400 VALIDATION_ERROR`, field `role`; unexpected store/content failure: shared `500 UNEXPECTED_ERROR`. |
| Client PWA Guide: `/get-app` (Blazor route; no API endpoint) | Anyone (public, unauthenticated) | Local browser signals and captured installation event through `window.refrogInstall` | Client-rendered platform guidance and FAQ; the adapter exposes `platform`, `browser`, `isInstalled`, and `isPromptAvailable` | 2a: general guidance with manual platform selection; 3a: `ACCEPTED`, `DISMISSED`, `UNAVAILABLE`, or `FAILED`; 4b: installed status. No HTTP response envelope is added. |

## Key decisions

_[Only the decisions a reader could not recover from the code: an invariant, who may do this and how it is enforced, a trade-off you chose, a reason you reused something rather than writing it. **Each one names what you chose, what you rejected, and why.** If you cannot name an alternative you considered, it probably was not a decision; leave it out._

_A decision that affects the whole system rather than this area is an architecture decision. It belongs in your architecture-of-record as a `KD-*` entry, not here._

_Example:]_

**_When the payroll deduction is authorized._** _Before the order is stored, in the same request. Rejected: storing the order first and charging later in a batch, because a declined deduction would then cancel an order the kitchen has already started (`ROB-order-persisted` promises the patron that a confirmed order stands)._

**_How the cut-off is checked._** _On the server, against the injected clock, in the cafeteria's time zone (architecture-of-record 8.2, time). Rejected: hiding the order button after 10:00 in the browser, because the browser's clock is the patron's and the check would be advisory._

**Broader Information area (`INF`) replaces isolated Location area (`LOC`).** Location data is conceptually part of public event information. Bundling event overview, role guidelines, and site locations into one cohesive `INF` component eliminates fragmenting public read-only views across separate modules. Rejected: keeping `LOC` strictly for physical coordinates and creating a separate `GEN` area for event text, which would artificially split a single public landing view into two microscopic services.

**Actionable event instructions prioritized over history.** Content is structured around operational clarity (event dates, daily hours, "How to Donate", "How to Shop", "How to Volunteer") with only brief context on ReFrog's sustainability mission. Rejected: exhaustive historical essays about founding years or past container statistics on the primary operational screen, which clutters mobile screens for students carrying heavy dorm items during move-out.

**Segmented role participation guidance in a single modular contract.** Role instructions for donors, shoppers, and volunteers are organized under a dedicated endpoint and data structure (`EventGuideline`) that the frontend renders as tabs or segmented views. Rejected: embedding donor and shopper instructions directly into location descriptions, which duplicates instructions across multiple pods and makes updates error-prone.

**Role-guide build decisions (#171, owner approved 2026-12-01).** `/participate` uses a native radio group styled as segmented choices, defaulting to Donor; selection loads only that role without navigation. `RoleGuideService` uses the INF-owned `IRoleGuideStore` / `EfRoleGuideStore`, leaving the existing event/location flows unchanged. One row per event/role contains title, summary, ordered steps JSON, rules summary, and FAQ pairs JSON; array order is display order. Plain text is rendered with Razor encoding. A unique event/role index, role check, JSON-array checks, and event FK guard loading. No ALL role, CMS, or write endpoint is added.

**Content and loading (#171).** Owner approved the [TCU Sustainability ReFrog page](https://www.tcusustainability.com/refrog-move-out) as the donation/contact source, checked 2026-12-01. A reviewed SQL script loads guide content for an explicitly supplied event id in one transaction after schema migration; it never auto-creates or selects an event or overwrites existing guides. Repository policy sources remain `BR-donation-ease`, `BR-free-shopping`, `BR-shopper-verification`, `BR-tcu-email-domain`, `BR-volunteer-assignment`, `BR-volunteer-role-approval`, `FR-AUTH-shopping-eligibility`, `FR-AUTH-volunteer-lifecycle`, `OI-4`, `OI-9`, `OI-10`, `OI-19`. Website dates and external signup links are not guide content; the event/location pages supply configured schedules. FAQs use only these sources. Missing operational instructions follow `OI-36`'s approved default; content completeness remains Partial.

**Empty and failure states (#171).** No active event: “Participation guides will be available when an event is active.” Active event with no selected guide: “This guide isn’t available yet.” Both are successful empty responses and leave all role choices available. Load failure shows a safe alert and Retry, keeping the selected role; a response from an older request cannot replace current guidance, error, or loading state. No previous event's content is substituted. Reads and retries never write. Malformed stored JSON is an unexpected failure, not missing content. Loading is announced through a status region; guide updates through a polite live region. Native radio controls provide keyboard and selected-state semantics (`USE-accessibility`).

**Dynamic per-location schedules stored in database.** Operating days and hours are configured per location (e.g. King Family Commons open Mon–Sat, while Greek Village is Mon–Tue only; confirmed in 2026-10-02 client meeting). Rejected: assuming uniform event hours across all sites, which would provide incorrect guidance to participants and volunteers.

**External map application deep links over heavy custom map embeds.** The system provides clean, universal map launch URLs (`https://maps.google.com/?q=...` or universal geo URIs) that open natively on iOS (Apple Maps) and Android (Google Maps) along with uploaded static map infographics. Rejected: embedding a heavyweight, interactive third-party web map widget (e.g. full Google Maps JavaScript SDK) as a mandatory component, because it adds significant JavaScript weight to the mobile PWA, increases load times over spotty outdoor campus Wi-Fi/cellular, and risks incurring paid API tier billing.

**Image/Infographic hosting via static asset URLs.** Organizers frequently use campus map flyers and visual infographics. The data model stores an `infographicUrl` per location (and for the event overall), linking to optimized static image assets. Rejected: rendering vector campus layouts programmatically inside the frontend.

**Public, zero-auth access.** All `INF` endpoints are accessible without login or token validation, allowing visitors and unauthenticated students/parents to immediately see where and when to drop off items (`OI-4`).

**Client-side OS and PWA installation detection with manual platform switching.** Client detection runs in the browser via standard User Agent / Navigator platform hints and `beforeinstallprompt` event listeners, accompanied by explicit platform tabs (Android, iOS, Windows, macOS, Linux). Rejected: relying solely on automatic detection without manual tabs, which fails when users browse on desktop to learn how to install on mobile or when privacy user agents mask the platform.

**PWA installation guidance and FAQ over native app store distribution.** ReFrog is distributed directly via the web as a Progressive Web App, avoiding native app store delays and developer account fees. The installation guide provides Clash Ninja-style OS-specific home screen installation walkthroughs and a comprehensive FAQ answering common user questions (app stores, offline caching, storage footprint, updates). Rejected: silent reliance on browser default install badges without dedicated user instructions, which leaves iOS Safari and mobile users unaware of how to add the web app to their home screens.

**Installation prerequisites without offline behavior (#169).** Add a base-relative manifest with stable app identity, standalone display, and 192/512 PNG icons; load the browser adapter before Blazor. A service worker is not added: current [Chrome install criteria](https://web.dev/articles/install-criteria) permit the browser prompt without one, and this use case does not define offline business operations or a cache/update policy. Rejected: adopting the Blazor template's cache-first worker, which would change application loading and update behavior across every flow ([Microsoft guidance](https://learn.microsoft.com/en-us/aspnet/core/blazor/progressive-web-app/?view=aspnetcore-10.0)). The FAQ must explain that network access is required and that installing does not enable offline submissions. Existing Blazor template artwork is retained, with its matching 512 icon taken from the installed .NET SDK template; approved ReFrog branding remains a release limitation under `UI-branding`, not a new asset invented in this build.

**Single-use prompt and failure behavior (#169).** Native prompting is invoked synchronously on the installation click, then its result is awaited. Accepted choice or `appinstalled` sets installed state; dismissal consumes that event without claiming installation. A second click while prompting is unavailable; retry requires a fresh browser event. Prompt failures return `FAILED` without exposing browser exception content or claiming success; the leaf displays safe manual guidance. A missing or failing Blazor interop bridge likewise leaves manual guidance and platform selection usable. The guide removes its subscription on disposal, and a disposed subscriber cannot break later browser events. This follows the [browser prompt lifecycle](https://web.dev/articles/customize-install); browser APIs, not identity or authorization decisions, are the adapter's only responsibility.

**Verification follow-up (#169, PR #170).** After a nonaccepted native prompt completes, the component reads the adapter's current snapshot instead of clearing prompt availability from the older result; this preserves a fresh event received during the previous dialog. Both dismissal and failure have rendered regression assertions. [Verification evidence](../operations/169-install-guide-verification.md) records all 199 client and 318 server tests passing with SQL/Mailpit enabled, 25 adapter tests, a separate code review, local Windows Edge installation/standalone observations, keyboard checks, and 320px/1440px screenshots. Real iPhone/iPad, screen-reader, approved-branding, and deployment-specific checks remain partial.

## Data model

_[The **change** this area makes to the data: new tables or entities, new columns, the migration that adds them. Draw an ER diagram when there is more than one new table. Do not redraw the domain model; your [specification](../requirements/software-requirements-specification.md) owns it, so link it and show only the change. If the area changes nothing, say "No change" and give the reason in one line; that is a design decision too.]_

```mermaid
erDiagram
    ReFrogEvent ||--o{ DonationLocation : "hosts"
    DonationLocation ||--o{ LocationSchedule : "operates on"
    ReFrogEvent ||--o{ EventGuideline : "contains"

    ReFrogEvent {
        string eventId PK
        int eventYear
        date startDate
        date endDate
        string dailyOperatingHoursDescription
        string campusOverview
        string overallInfographicUrl
        enum status "PLANNED | ACTIVE | CLOSED | ARCHIVED"
    }

    EventGuideline {
        string guidelineId PK
        string eventId FK
        string targetRole "DONOR | SHOPPER | VOLUNTEER"
        string title
        string summaryText
        string detailedStepsJson
        string rulesSummary
        string faqsJson
    }

    DonationLocation {
        string locationId PK
        string eventId FK
        string name
        string address
        float latitude
        float longitude
        string mapPinUrl
        string infographicUrl
        string podNotes
        enum status "OPEN | CLOSED | FULL"
    }

    LocationSchedule {
        string scheduleId PK
        string locationId FK
        string dayOfWeek "MONDAY | TUESDAY | WEDNESDAY | THURSDAY | FRIDAY | SATURDAY"
        time openTime
        time closeTime
    }
```

- `DonationLocation` (refined from SRS §7.1): stores site name, address, coordinates, external map link, infographic URL, and pod notes.
- `LocationSchedule` (new): supports per-location variation in operating days and hours.
- `EventGuideline` (new): one guide per event and specific role; steps and FAQs use ordered JSON arrays (#171).
- `ReFrogEvent` (reused/refined from SRS §7.1): holds overall move-out dates, daily hours description, event status, and campus-wide visual guide URL.

## Reuse & cross-cutting

_[Which existing services, components, and conventions this area uses rather than rebuilding: authentication, the error handler, email, the clock, another area's service. Cite your architecture-of-record's section 8.2 for each convention by name rather than restating it.]_

- **Public Access & Security:** Outside the authenticated trust boundary (§8.1); endpoints require no JWT or session tokens.
- **Error Handling:** Conforms to architecture §8.2.1; missing records return `404` with standard error JSON.
- **Timezone:** Displays all site hours in `America/Chicago` (§8.2.2).
- **Other areas read INF:** `ADM` and `VOL` read the current event, locations, and operating hours through `EventConfigService`; `INF` reads nothing from them.
- **Role-guide diagnostics:** `RoleGuideService` logs safe failure type, numeric HResult, application method locations and request trace id, then rethrows to the shared response handler (§8.2.7). No raw exception, message, JSON or guide content is logged. The existing shared handler's limited diagnostics remain a separate observability follow-up.

## Tests

_[One row per flow: the main success scenario and **every** extension of every use case this document realizes, appended per use case. Name the level (unit or integration) and what the test asserts. No code. This list is the definition of done that the reviewer approves; the agent writes these tests when it builds, and a reviewer can see at a glance whether an extension has no test._

_Example:]_

| Use case, flow | Level | Asserts |
|---|---|---|
| _UC-ORD-place-order main_ | _integration_ | _A registered patron's order before 10:00 is stored, charged once, and returned with an order number_ |
| _UC-ORD-place-order 3a_ | _unit_ | _At 10:00:01 by the injected clock the order is refused with `CUTOFF_PASSED` and nothing is stored or charged_ |
| _UC-ORD-place-order 4a_ | _unit_ | _A sold-out item refuses the whole order and names the item_ |
| _UC-ORD-place-order 7a_ | _integration_ | _A declined deduction stores no order_ |
| _Authorization_ | _integration_ | _A patron requesting another patron's order gets `404`_ |

| Use case, flow | Level | Asserts |
|---|---|---|
| UC-INF-view-event-info main | integration | Public request to `/api/v1/info/event` returns active event dates, hours description, and overview |
| UC-INF-view-event-info 2a (no active event) | unit + integration | With no event, or only `PLANNED`/`CLOSED`/`ARCHIVED` events, returns `200` `OFF_SEASON` without a 500 error; the page shows the off-season text |
| UC-INF-view-event-info event invariants | integration | A second `ACTIVE` event and an event ending before it starts are both rejected by the database |
| UC-INF-view-event-info failure | integration + client unit | A store failure returns `500 UNEXPECTED_ERROR` in the shared envelope; the page reports it could not load and a retry recovers |
| UC-INF-view-locations main | integration + client unit | `/api/v1/info/locations` returns the `ACTIVE` event's locations except `CLOSED`, with individual schedules and map links; the page shows each as a card with hours on a 12-hour clock and a collapsed site map |
| UC-INF-view-locations 2a (no locations) | unit | Returns empty list with 200 OK when no locations are yet published |
| Map universal link generation | unit | `MapLinkBuilder` formats valid universal query URL given latitude, longitude, and title |
| Location detail lookup | integration + client unit | `/api/v1/info/locations/{id}` returns the location's pod notes and infographic image URL; the detail page shows them |
| Location detail 404 | unit + integration + client unit | An unknown, `CLOSED`, past-event, or non-GUID location id returns the standard `404 NOT_FOUND` payload; the page says the location is not listed and offers no retry |
| UC-INF-view-locations 3a (open map) | client unit | The map button opens the location's map link in a new tab, and a location without one has no map button |
| UC-INF-view-locations closed sites | unit + integration | A `CLOSED` location is neither listed nor found by id; `OPEN` and `FULL` are listed alike (`OI-32`, #163) |
| UC-INF-view-locations failure | integration + client unit | A store failure returns `500 UNEXPECTED_ERROR` from both routes; the page reports it could not load and a retry recovers |
| UC-INF-view-role-guides main | integration + rendered client | Default DONOR and each explicit role return only ACTIVE-event content; public navigation opens `/participate`; steps, summary, rules and FAQs render as encoded text |
| UC-INF-view-role-guides tab switch (4a) | integration + rendered client | Each role displays its respective content without navigation; native radio group has a labelled legend and selected state |
| UC-INF-view-role-guides empty | integration + rendered client | No event, PLANNED/CLOSED/ARCHIVED only, and missing selected guide yield the distinct approved messages; role switching remains possible |
| UC-INF-view-role-guides validation | integration | Invalid, empty, ALL and repeated role values return shared 400 with field role before store access |
| UC-INF-view-role-guides failure | integration + rendered client | Store failure / malformed stored content return shared 500; HTTP/network/malformed response errors show Retry; retry keeps selection and recovers |
| UC-INF-view-role-guides race | client + rendered client | Late success and late failure cannot overwrite current role's content or loading state, including switch-away-and-back |
| UC-INF-view-role-guides persistence | SQL integration | Migration applies; event FK, unique event/role, allowed roles, JSON-array checks; reviewed loading script inserts three guides transactionally and preserves existing content |
| UC-INF-view-role-guides public access | integration | Anonymous and restricted-account callers may read guides even with fallback authorization; no protected participation is granted |
| UC-INF-view-role-guides responsive/accessibility | rendered + manual | Native keyboard role selection and FAQ disclosure, selected state, safe content, 320px layout; distinguish browser checks from automated coverage |
| UC-INF-view-install-guide main (Android/Chromium) | unit | Detects Android and surfaces `Install App` button when `beforeinstallprompt` is active |
| UC-INF-view-install-guide (iOS/Safari) | unit | Detects iOS Safari and renders Share -> "Add to Home Screen" visual instructions |
| UC-INF-view-install-guide (desktop OS tabs) | unit | Switching between Windows, macOS, and Linux tabs updates instructions without reload |
| UC-INF-view-install-guide (standalone mode) | unit | Displays already-installed status when running under `display-mode: standalone` |
| UC-INF-view-install-guide (FAQ accordion) | unit | Expands and collapses installation FAQ items answering PWA and app store queries |
| UC-INF-view-install-guide 2a | browser adapter + rendered client unit | Missing/masked platform signals produce `UNKNOWN`; the guide shows general guidance and enables manual selection |
| UC-INF-view-install-guide 3a accepted/cancelled | browser adapter + rendered client unit | Captured prompt is invoked once on click; acceptance shows installed status, dismissal consumes the event and keeps manual guidance without claiming installation; a fresh event permits retry |
| UC-INF-view-install-guide prompt failure/unavailable | browser adapter + rendered client unit | No event, repeated click, throwing/rejected prompt, or interop failure cannot report installation; manual guidance remains usable |
| UC-INF-view-install-guide browser lifecycle | browser adapter unit | Early prompt is retained before Blazor boots; `appinstalled` and standalone changes notify an open guide; disposed subscriptions cannot break events |
| UC-INF-view-install-guide installability assets | static asset unit + published browser check | Manifest has scoped identity, standalone launch, and real 192/512 icons; startup loads adapter before Blazor; published native install and standalone launch are checked separately from simulated events |
| Unauthenticated access | integration | All `INF` endpoints respond with 200 OK when no authentication token/cookie is present |

## Changes to the architecture-of-record

_[Designing an area against real code is when the architecture's guesses meet reality. If this design needs a component the map does not have, moves a responsibility, or adds a dependency, **change [the architecture-of-record](architectural-design.md) in the same pull request** and list each change here in one line. If nothing changed, write "None". A design that silently disagrees with the architecture leaves two maps, and the agent will follow whichever it reads last.]_

- **Component rename & scope expansion:** Rename `Location Info` (`LOC`) to `Event & Location Information` (`INF`) in the component table (§5.2) and traceability matrix.
- **Responsibility update:** `INF` responsibility expands from strictly site coordinates/hours to also serving active event dates, general participation guidelines (donor, shopper, volunteer instructions), and visual guide/infographic references.
- **Ownership (issue #108):** `INF` owns events, locations, and operating hours and depends on no other area; `ADM` and `VOL` depend on `INF` for them through `EventConfigService`. The §5.2 rename above is applied in the same pull request.

## Open questions & risks

_[What this design could not settle and who can, and what could go wrong that you are accepting. A question for the client also goes in [`OPEN-ISSUES.md`](../requirements/OPEN-ISSUES.md).]_

| Question / Risk | Who can answer | Impact if wrong |
|---|---|---|
| Will organizers provide pre-rendered infographic images for all locations, or only a single campus map? | Client (Wendy Macias) | Low impact: both are supported as optional image URLs in the data model. |
| Where will infographic image assets be hosted? | Development team / Hosting owner | Low: can be served as static files from the application container or external storage bucket. |
| Potential change of donation pod physical locations mid-event. | ReFrog organizers | Handled by keeping location configs dynamic in the database editable by administrators. |
| What access instructions and accepted item categories should each location show (`UC-INF-view-locations` step 4)? (`OI-35`) | Client (Wendy Macias) | Low until answered: the detail page shows pod notes only; a field and a migration are needed once the answer names what to store. |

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

