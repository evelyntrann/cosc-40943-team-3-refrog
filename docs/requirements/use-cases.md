# Use Cases

**Project:** _[Refrog]_
**Team:** _[Team 3]_
**Client:** _[Wendy Macias, Texas Christian University]_
**Version:** 0.1

---

_**How to use this template.** Instructions appear in italic square brackets. Fill in underneath them and leave them in place until the document is stable._

_**What a use case is.** One goal a user can accomplish with your system, written as the dialogue between the actor and the system, including what happens when it goes wrong. It is the unit of work in this course: one use case becomes one issue, one branch, one pull request, and one set of tests._

_**Why the use case and not the user story.** You will meet user stories in industry, and they are a good planning tool: "As a student, I want to submit my report so that I get credit." A story is deliberately under-specified, because it is a **placeholder for a conversation** that happens later, between people. That is exactly the wrong property when the thing building your code is an agent that will implement precisely what the specification says and never ask what you meant. Use stories to plan and prioritize. Build against use cases._

_The difference that matters is the parts a story does not have: preconditions, the step-by-step flow, and above all the **extensions**, which is where the failure paths live. Most defects your team ships this semester will be in a path nobody wrote down._

## Identifiers

_Use cases are identified as `UC-<AREA>-<slug>`, where the area code groups related functionality and the slug is coined from the goal: `UC-RUB-create-rubric`, `UC-WAR-manage-activities`, `UC-STU-invite-students`._

_Pick your own area codes from your project's feature areas, three or four letters each, and list them at the top of the Use Case List. Areas correspond to the `FEAT-*` entries in your [vision and scope](vision-and-scope.md), which is where use cases come from._

_**Never renumber, rename, or repoint an identifier.** Moving a use case between areas would change its identifier, so put it in the right area the first time, and if you get it wrong, leave it. An identifier is an address, not a description._

_Within one use case, `PRE-1`, `POST-1`, and the step numbers are local and may be renumbered freely, because nothing outside the use case cites them._

**Area codes for this project:**

| Area | Feature area | From |
|---|---|---|
| `AUTH` | Authentication | Enabling area for every protected participant and administrator workflow |
| `VOL` | Volunteer scheduling | `FEAT-volunteer-scheduling`, `FEAT-volunteer-notification` |
| `IDV` | Identity verification | `FEAT-identity-verification` |
| `INF` | Event & location information | `FEAT-event-info` (formerly `FEAT-location-info`) |
| `ADM` | Administration | `FEAT-adminstration` |
| `ABU` | Shopping-abuse monitoring | `FEAT-shopping-monitoring` |
| `SHP` | Shopping | `FEAT-shopping` |
| `DON` | Donation | `FEAT-donation` |

`FEAT-donation-partners` has no use cases yet. Confirmed 2026-10-02 (`OI-3`, resolved): donation partners are not app users — pickup coordination stays with administrators, outside the app, same as today.

## Revision History

| Date | Version | Description | Author |
|---|---|---|---|
| 2026-09-23 | 0.1 | Initial use cases derived from the vision and scope feature list and the first client meeting | Evelyn Tran |
| 2026-10-16 | 0.2 | `UC-SHP-log-item-taken`: category is now required, one per item taken (was optional extension 2a); added extension 3b | Alfonsotomax |
| 2026-11-04 | 0.3 | Added `UC-AUTH-register-account`, `UC-AUTH-sign-in`, and `UC-AUTH-recover-account`; exact `tcu.edu` registration verification also establishes persisted TCU email verification | Team 3 |

---

## 1. Introduction

### 1.1 Purpose

This document specifies the goals an account holder, donor, shopper, volunteer, or administrator can accomplish with the ReFrog application, in enough detail that a developer knows what to build and a tester knows what to check. It covers account registration and access, volunteer shift scheduling, TCU-affiliation verification, viewing location and event information, logging donations and shopping activity, the administrator dashboard, and reviewing potential shopping abuse.

### 1.2 Scope

This document covers the feature areas listed above: `FEAT-volunteer-scheduling`, `FEAT-volunteer-notification`, `FEAT-identity-verification`, `FEAT-event-info` (formerly `FEAT-location-info`), `FEAT-adminstration`, `FEAT-shopping-monitoring`, `FEAT-shopping`, and `FEAT-donation`.

`FEAT-donation-partners` is explicitly **not** covered here — confirmed 2026-10-02 (`OI-3`, resolved) that donation partners get no app access at all; pickups stay coordinated through administrators.

`FEAT-volunteer-notification` is deliberately **not** represented as its own use case either, and that is worth stating rather than leaving silent. A shift reminder is system-initiated on a schedule, with no actor-driven goal behind it — it belongs in the specification's non-use-case functional requirements (an event-driven EARS requirement: "When a shift begins in `<N>` hours, the system shall notify the assigned volunteer"), not here. What *is* missing and should not be: an administrator-side use case for creating the shifts that `UC-VOL-signup` assumes already exist. That gap is fixed below with `UC-ADM-manage-shifts`.

---

## 2. Use Case Template

_[The field definitions. Every use case below uses exactly these fields, in this order.]_

**UC ID and Name.** _The identifier plus a concise name stating the value this use case provides to a user. Begin with an action verb, followed by an object: "Create a rubric", not "Rubric creation" and not "Rubric management", which is a feature, not a goal._

**Created By** and **Date Created.** _Who wrote it, and when._

**Primary and Secondary Actors.** _An actor is a person or other entity outside the system that interacts with it. The primary actor initiates this use case; secondary actors participate in completing it. Actors usually correspond to the user classes you identified in the vision and scope._

**Trigger.** _The business event, system event, or user action that starts the use case. The trigger tells the system to begin testing the preconditions._

**Description.** _A brief statement of the reason for and the outcome of this use case._

**Preconditions.** _What must already be true before this use case can start. **The system must be able to test each precondition**, which is what separates a precondition from a hope. Label them `PRE-1`, `PRE-2`. Example: PRE-1. The user's identity has been authenticated._

**Postconditions.** _The state of the system at successful conclusion. Label them `POST-1`, `POST-2`. Example: POST-1. The price of the item in the database has been updated with the new value._

**Main Success Scenario.** _The actor's actions and the system's responses under normal, expected conditions, as a numbered list that alternates between the two and ends by accomplishing the goal in the name. Write "The system validates..." not "The system will validate..."; use cases are written in the present tense._

**Extensions.** _Where the real work is. Two kinds, both numbered relative to the step they branch from:_

- _**Alternative flows**, other ways the use case can still succeed. Number them `4a`, `4b` for branches from step 4, with their own sub-steps `4a1`, `4a2`. Say where the flow branches off and, if it does, where it rejoins._
- _**Exceptions**, anticipated error conditions and how the system responds. Numbered the same way._

_**A use case with no extensions is not finished.** For every step, ask: what if the input is invalid, the thing is not found, the user cancels, the user is not allowed, or the external system is down? An agent building from a flow with no failure paths will invent the error handling, and you will not find out until a demo._

**Priority.** _Relative priority of implementing this. Use the same scheme across all your use cases._

**Frequency of Use.** _Roughly how often this is performed, per an appropriate unit of time. An early indicator of load, concurrency, and transaction volume, and it is the field that tells your architecture which use cases matter._

**Business Rules.** _The `BR-*` identifiers that govern this use case. **Identifiers only, never the rule's text**, so the rule has one home in [business-rules.md](business-rules.md) and cannot go stale here._

**Associated Information.** _Everything a developer needs that is not a step: the data fields and their validation rules, quality attributes that apply, display and sort strategies, and what happens if execution fails for a systemic reason such as a network timeout. If the use case makes a durable change, say whether a failure rolls it back, completes it, or leaves it partially done._

_Data fields are specified as a table:_

| Property name | Data type | Validation rule | Security or access concerns | Glossary reference |
|---|---|---|---|---|
| _[field]_ | _[type]_ | _[required, format, range]_ | _[who may see or set it]_ | _[term]_ |

**Related Use Cases.** _Other use cases this one invokes or is invoked by, by identifier and name._

**Assumptions.** _Anything assumed about this use case or how it executes._

**Open Issues.** _What you do not know yet. Mirror it into [OPEN-ISSUES.md](OPEN-ISSUES.md) so it is visible in one place._

---

## 3. Use Case List

| Area code | Feature area | Use cases |
|---|---|---|
| `AUTH` | Authentication, enabling protected workflows | `UC-AUTH-register-account`, `UC-AUTH-sign-in`, `UC-AUTH-recover-account` |
| `VOL` | Volunteer scheduling, from `FEAT-volunteer-scheduling` | `UC-VOL-signup`, `UC-VOL-cancel-shift`, `UC-VOL-view-schedule`, `UC-VOL-request-access` |
| `IDV` | Identity verification, from `FEAT-identity-verification` | `UC-IDV-verify-affiliation` |
| `INF` | Event & location information, from `FEAT-event-info` | `UC-INF-view-event-info`, `UC-INF-view-locations`, `UC-INF-view-role-guides`, `UC-INF-view-install-guide` |
| `ADM` | Administration, from `FEAT-adminstration` | `UC-ADM-view-dashboard`, `UC-ADM-manage-shifts`, `UC-ADM-notify-volunteers`, `UC-ADM-review-volunteer` |
| `ABU` | Shopping-abuse monitoring, from `FEAT-shopping-monitoring` | `UC-ABU-review-alert` |
| `SHP` | Shopping, from `FEAT-shopping` | `UC-SHP-log-item-taken` |
| `DON` | Donation, from `FEAT-donation` | `UC-DON-log-donation` |

A note on `UC-VOL-claim-open-shift`: an earlier draft of this list had it as a separate use case from `UC-VOL-signup`. It was folded in below — claiming a shift that opened from a cancellation and signing up for a shift nobody has taken yet are the same actor/system dialogue; only the reason the shift is open differs, and the system does not need to treat them differently.

---

**Volunteer role decision (2026-10-16):** Team decision with Alexa Mercado: administrators approve volunteer requests or grant access manually by verified sign-in email. Approval creates the volunteer role; pending requests do not. A signed-in role holder may shop without TCU email verification. This is separate from shift assignment. Shift sign-up does not require the role first: a person without it signs up as pending approval (`UC-VOL-signup` 5c), and an account an administrator restricted cannot sign up (`UC-VOL-signup` 1a). Annual expiry removes only the role and does not restrict the account (`BR-volunteer-role-lifecycle`, revised 2026-11-18).

## 4. Use Cases

## Area: Volunteer Scheduling (`VOL`)

### UC-VOL-signup: Sign up for a volunteer shift

**UC ID and Name:** `UC-VOL-signup`: Sign up for a volunteer shift
**Created By:** Evelyn Tran
**Date Created:** 2026-09-23
**Primary Actor:** Volunteer
**Secondary Actors:** none
**Trigger:** The volunteer indicates they want to sign up for an open shift.
**Description:** A volunteer claims an open shift — whether it has never been filled or opened up because someone else cancelled — so the location has the staffing `BR-location-staffing` requires during the event.

**Preconditions:**

- PRE-1. The volunteer is signed in.
- PRE-2. The account holds the current volunteer role or has a pending volunteer access request for the current event (`UC-VOL-request-access`). Accounts with `NONE` (neither role nor pending request) cannot view or sign up for shifts.

**Postconditions:**

- POST-1. The volunteer is added to the shift's assigned list, as pending approval if an administrator has not yet approved them (5c).
- POST-2. If the shift's approved and pending sign-ups now reach its required volunteer count, it no longer appears as open to other volunteers.

**Main Success Scenario:**

1. The volunteer indicates they want to view open shifts.
2. The system displays shifts that still need a volunteer, showing location, date, and time. An empty list is a valid result, not a precondition failure.
3. The volunteer selects a shift.
4. The system confirms the shift still has an unfilled slot.
5. The system assigns the volunteer to the shift and updates its remaining open slots.
6. The system confirms the sign-up to the volunteer.
7. Use case ends.

**Extensions:**

- **1a. An administrator restricted the account (`FR-AUTH-volunteer-lifecycle`), at step 1 or when the volunteer selects a shift at step 3:**
    - 1a1. The system informs the volunteer that volunteer access is inactive and administrator review is required, and shows no shifts.
    - 1a2. Use case ends.
- **2a. No shifts are currently open:**
    - 2a1. The system displays that no shifts are open.
    - 2a2. Use case ends.
- **4a. The shift filled between steps 2 and 4 (another volunteer signed up first):**
    - 4a1. The system informs the volunteer the shift is no longer available.
    - 4a2. The volunteer returns to step 2.
- **4b. The volunteer is already assigned to this shift:**
    - 4b1. The system informs the volunteer they are already signed up.
    - 4b2. Use case ends.
- **4c. An administrator denied this volunteer's earlier sign-up for this same shift (`UC-ADM-review-volunteer` 3a):**
    - 4c1. The system informs the volunteer they cannot sign up for this shift. Their other shifts are not affected.
    - 4c2. The volunteer returns to step 2.
- **5a. The assignment cannot be saved (e.g., a network or server failure):**
    - 5a1. The system informs the volunteer the sign-up did not complete and that no assignment was made.
    - 5a2. The volunteer may retry from step 3.
- **5b. The volunteer retries after step 5a, or submits twice in quick succession:**
    - 5b1. The system recognizes the shift is already assigned to this volunteer from the prior attempt and does not create a second assignment or occupy a second slot.
    - 5b2. The system confirms the existing sign-up. Use case ends.
- **5c. The person does not hold the current volunteer role (`BR-volunteer-role-approval`), for example their first sign-up, or any sign-up before an administrator approves them:**
    - 5c1. The system records the assignment as pending approval. A pending assignment holds the slot exactly like an approved one.
    - 5c2. The system confirms the sign-up and tells the volunteer it is awaiting administrator approval (`UC-ADM-review-volunteer`). Use case ends.

**Priority:** High — the client named volunteer sign-up as the first feature needed, since recruitment starts before shopping or donation activity does.
**Frequency of Use:** High during the roughly one-to-one-and-a-half-month recruitment window before each event (`AS-seasonal-readiness`); low otherwise.
**Business Rules:** `BR-volunteer-assignment`, `BR-location-staffing`, `BR-volunteer-role-approval`, `BR-volunteer-role-lifecycle`

**Associated Information:**

| Property name | Data type | Validation rule | Security or access concerns | Glossary reference |
|---|---|---|---|---|
| shift location | Reference | Required; must reference an active donation location | Visible to any signed-in volunteer | Donation Location |
| shift date/time | Date/time | Required | Visible to any signed-in volunteer | — |
| volunteer identifier | Reference | Required; must reference the signed-in volunteer | Assignment list visible only to the volunteer and administrators | Volunteer |

A failed save leaves no assignment recorded (fails cleanly, no partial state). A retry of the same sign-up, whether user-initiated or a duplicate submission, must not create two assignments for the same volunteer on the same shift or double-count against the shift's capacity.

**Related Use Cases:** `UC-VOL-cancel-shift`: Cancel a signed-up shift; `UC-VOL-view-schedule`: View assigned shifts and hours; `UC-ADM-manage-shifts`: Create and configure volunteer shifts
**Assumptions:** Sign-in uses the application's own email-and-password accounts, each email verified by code at sign-up (`FR-AUTH-account-signup`, resolves `OI-17`). Distinct from `OI-10` (resolved), which settled TCU-affiliation verification specifically, not general sign-in. Everyone signs in, volunteers included; a signed-in account becomes a volunteer only when an administrator approves it (team discussion, 2026-10-16). The volunteer claims first and is approved after, so a first-time volunteer can still claim a shift without waiting (`USE-volunteer-signup-completion`).
**Open Issues:** `OI-21` (a returning volunteer whose access expired cannot sign up until renewed, while a new account can sign up as pending).

---

### UC-VOL-cancel-shift: Cancel a signed-up shift

**UC ID and Name:** `UC-VOL-cancel-shift`: Cancel a signed-up shift
**Created By:** Evelyn Tran
**Date Created:** 2026-09-23
**Primary Actor:** Volunteer
**Secondary Actors:** none
**Trigger:** The volunteer indicates they can no longer work a shift they are assigned to.
**Description:** A volunteer who cannot make a shift cancels it so the resulting gap becomes visible for another volunteer to claim, rather than requiring an administrator to notice and cover it by hand, which is how this is handled today. An administrator may separately choose to notify volunteers about the opening (`UC-ADM-notify-volunteers`), but that is a distinct, deliberate action, not a consequence of cancelling.

**Preconditions:**

- PRE-1. The volunteer is signed in.
- PRE-2. The volunteer is currently assigned to the shift being cancelled, approved or pending approval.

**Postconditions:**

- POST-1. The volunteer is removed from the shift's assigned list.
- POST-2. The shift reappears as open, or its open-slot count increases.

**Main Success Scenario:**

1. The volunteer indicates they want to view their assigned shifts.
2. The system displays the volunteer's upcoming shifts.
3. The volunteer selects a shift and indicates they want to cancel it.
4. The system asks the volunteer to confirm.
5. The volunteer confirms.
6. The system removes the volunteer from the shift and marks it as needing a volunteer.
7. The system confirms the cancellation to the volunteer.
8. Use case ends.

**Extensions:**

- **5a. The volunteer does not confirm:**
    - 5a1. The system takes no action.
    - 5a2. Use case ends.
- **6a. The removal cannot be saved (e.g., a network or server failure):**
    - 6a1. The system informs the volunteer the cancellation did not complete and that they remain assigned to the shift.
    - 6a2. The volunteer may retry from step 3.

**Priority:** High — directly targets the client's stated pain point of manually covering last-minute cancellations.
**Frequency of Use:** Occasional relative to sign-ups, but concentrated in the days immediately before each event.
**Business Rules:** `BR-volunteer-assignment`

**Associated Information:** Reuses the shift and volunteer fields defined in `UC-VOL-signup`; no new fields. A failed removal leaves the volunteer's assignment unchanged. Retrying a cancellation that already succeeded (e.g., a duplicate submission) must not error or have any further effect beyond confirming the volunteer is no longer assigned.

**Related Use Cases:** `UC-VOL-signup`: Sign up for a volunteer shift; `UC-ADM-notify-volunteers`: Notify volunteers of open shifts
**Assumptions:** none beyond `UC-VOL-signup`'s.
**Open Issues:** none — `OI-7` is resolved. This use case no longer automatically notifies anyone on cancellation; it just reopens the shift. Confirmed 2026-10-02: notifying volunteers about open shifts is a separate, administrator-triggered action (`UC-ADM-notify-volunteers`), not an automatic consequence of a cancellation. Wendy was explicit she doesn't want volunteers over-notified.

---

### UC-VOL-view-schedule: View assigned shifts and hours

**UC ID and Name:** `UC-VOL-view-schedule`: View assigned shifts and hours
**Created By:** Evelyn Tran
**Date Created:** 2026-09-23
**Primary Actor:** Volunteer
**Secondary Actors:** none
**Trigger:** The volunteer wants to see their upcoming shifts or accumulated hours.
**Description:** A volunteer views their assigned shifts and hours so they know where and when to show up and can track their contribution.

**Preconditions:**

- PRE-1. The volunteer is signed in.

**Postconditions:**

- POST-1. The volunteer's assigned shifts and hours are displayed. The list may be empty.

**Main Success Scenario:**

1. The volunteer indicates they want to view their schedule.
2. The system retrieves the shifts assigned to the volunteer.
3. The system displays the volunteer's upcoming shifts (location, date, time), marking any still awaiting administrator approval, and their hours: finished hours from approved shifts that have ended, and planned hours from approved shifts still to come.
4. Use case ends.

**Extensions:**

- **2a. The volunteer has no assigned shifts:**
    - 2a1. The system displays an empty schedule and points to open shifts (`UC-VOL-signup`).
    - 2a2. Use case ends.

**Priority:** Medium
**Frequency of Use:** Frequent during event week; occasional during recruitment.
**Business Rules:** none directly; displays data governed by `BR-volunteer-assignment`.

**Associated Information:** Reuses the shift fields defined in `UC-VOL-signup`. "Hours" are derived from approved shift assignments, and a shift awaiting approval counts toward neither number; see Open Issues.

**Related Use Cases:** `UC-VOL-signup`: Sign up for a volunteer shift; `UC-VOL-cancel-shift`: Cancel a signed-up shift
**Assumptions:** Hours are calculated from scheduled shift length rather than a separate check-in/check-out action — a team decision, deprioritized as not blocking the current design, not yet confirmed with the client.
**Open Issues:** none

---

### UC-VOL-request-access: Request volunteer access

**UC ID and Name:** `UC-VOL-request-access`: Request volunteer access
**Created By:** Alexa Mercado
**Date Created:** 2026-10-16
**Primary Actor:** Signed-in user
**Secondary Actors:** Administrator (reviews separately)
**Trigger:** The user selects **Become a volunteer**.
**Description:** Request the administrator-granted volunteer role. Source: team decision with Alexa Mercado, not a recorded client approval.

**Preconditions:**
- PRE-1. The user is signed in.

**Postconditions:**
- POST-1. A pending request is recorded for the authenticated account; no volunteer role is granted by requesting.

**Main Success Scenario:**
1. The user selects Become a volunteer.
2. The system checks the account's role and existing request.
3. The system records a pending request for that account.
4. The system displays Volunteer access pending approval.
5. Use case ends.

**Extensions:**
- **2a. The account already has the volunteer role:** Display existing volunteer access; use case ends.
- **2b. A pending request already exists:** Return its status without a duplicate; continue at step 4.
- **2c. A prior request was declined for the current annual event:** Do not create another request for the same event or grant permissions. Explain that the user may request again for the next annual event, or Wendy may manually grant access through `UC-ADM-grant-volunteer-access`.
- **2d. A prior request was declined for a previous annual event:** Allow a new request for the next annual event; continue at step 3. The new request remains pending until administrator approval.
- **2e. An administrator restricted the account:** Do not record a request or restore privileges; only an administrator can lift the restriction (`UC-ADM-lift-account-restriction`). After annual expiry or a role-only removal the account is not restricted, and this extension does not apply.
- **3a. Saving fails:** Report that the request was not confirmed, preserve the previous state, and allow retry. A retry after an actual successful write returns the existing request.

**Priority:** High for the approved-volunteer access workflow.
**Frequency of Use:** Once per prospective volunteer, with possible retries.
**Business Rules:** `BR-volunteer-role-approval`, `BR-volunteer-request-resubmission`, `BR-volunteer-role-lifecycle`
**Associated Information:** Account identity comes from sign-in, never a user-selected target account. Store request status and timestamps; only the requester and administrators may view the request. Failed writes do not grant access.
**Related Use Cases:** `UC-ADM-review-volunteer-request`, `UC-IDV-verify-affiliation`
**Assumptions:** Approval grants a role, not a shift assignment.
**Policy:** Declined requests may be resubmitted for the next annual event; Wendy may manually approve earlier. See `BR-volunteer-request-resubmission`. Shift approval belongs to the scheduling owner.

---
## Area: Authentication (`AUTH`)

### UC-AUTH-register-account: Register an account

**UC ID and Name:** `UC-AUTH-register-account`: Register an account
**Created By:** Team 3
**Date Created:** 2026-11-04
**Primary Actor:** App user
**Secondary Actors:** Email delivery channel
**Trigger:** A person wants an account for a protected ReFrog workflow.
**Description:** A person registers with an email address and password, proves control of that email with a one-time code, and only then receives a ReFrog account. Registration establishes identity only; it does not prove TCU affiliation or grant a volunteer or administrator role.

**Preconditions:**

- PRE-1. The person is not signed in.

**Postconditions:**

- POST-1. On success, exactly one account exists for the verified sign-in email and the person is signed in to that account. If the verified sign-in email has the exact domain `tcu.edu`, the account also has persisted TCU email verification; otherwise it remains unverified for TCU affiliation.
- POST-2. On failure or abandonment, no account exists and no protected role or TCU-affiliation state is granted.

**Main Success Scenario:**

1. The person chooses to register.
2. The person enters an email address and a password that satisfies `FR-AUTH-password-policy`.
3. The system validates the submitted values and confirms the email is not already registered.
4. The system creates a pending registration and sends a one-time code to the submitted email under `FR-AUTH-verification-code` and `FR-AUTH-verification-limits`.
5. The person enters the code.
6. The system verifies the code, creates the account, and marks the sign-in email as verified in one completed operation.
7. If the verified sign-in email has the exact domain `tcu.edu` under `BR-tcu-email-domain`, the system also saves TCU email verification on the new account. Registration with any other domain leaves TCU affiliation unverified.
8. The system establishes an authenticated session under `FR-AUTH-session-policy` and displays registration confirmation, including “TCU email verified” when step 7 applied. A newly bootstrapped administrator receives the administrator session; other new accounts receive the ordinary session.
9. Use case ends.

**Extensions:**

- **3a. The email is already registered:**
    - 3a1. The system does not create a pending registration or another account and directs the person to sign in or recover the existing account.
    - 3a2. Use case ends.
- **3b. The email or password is invalid:**
    - 3b1. The system identifies the invalid field, preserves the other valid input, and requests a correction.
    - 3b2. Use case resumes at step 2.
- **4a. A code request is refused by a verification limit:**
    - 4a1. The system sends nothing, reports when another request is allowed, and preserves the pending registration.
    - 4a2. Use case resumes at step 4 after the stated time.
- **4b. Email delivery is unavailable or has an unknown outcome:**
    - 4b1. The system does not report that the message was sent, preserves the pending registration, and offers a safe retry under the verification limits.
    - 4b2. Use case resumes at step 4.
- **5a. The code is malformed, incorrect, expired, superseded, or already used:**
    - 5a1. The system rejects the code without creating an account and applies the attempt rules in `FR-AUTH-verification-limits`.
    - 5a2. The person may retry or request a new code when the applicable limit permits.
    - 5a3. Use case resumes at step 4 or step 5.
- **6a. Another request completed registration first:**
    - 6a1. The system creates no duplicate account and directs the person to sign in.
    - 6a2. Use case ends.
- **6b. Account creation fails:**
    - 6b1. The system creates no partial account, does not establish a session, and reports that registration was not completed.
    - 6b2. Use case ends with a retry available.

**Priority:** High — Authentication is a prerequisite for volunteer, shopping, administration, and IDV workflows.
**Frequency of Use:** Once per account.
**Business Rules:** None. Registration policy is owned by the `FR-AUTH-*` requirements.
**Related Use Cases:** `UC-AUTH-sign-in`, `UC-AUTH-recover-account`, `UC-IDV-verify-affiliation`, `UC-VOL-signup`

---

### UC-AUTH-sign-in: Sign in to an account

**UC ID and Name:** `UC-AUTH-sign-in`: Sign in to an account
**Created By:** Team 3
**Date Created:** 2026-11-04
**Primary Actor:** Registered app user
**Secondary Actors:** None
**Trigger:** A registered person wants to use a protected ReFrog workflow.
**Description:** A person signs in with a verified account email and password. Authentication establishes trusted account identity; authorization and TCU affiliation remain separate checks.

**Preconditions:**

- PRE-1. A verified account exists.
- PRE-2. The person is not signed in to that account in the current browser session.

**Postconditions:**

- POST-1. On success, the system has established a secure authenticated session for the account.
- POST-2. On failure, no authenticated session is established and the response does not reveal whether the submitted email exists.

**Main Success Scenario:**

1. The person chooses to sign in.
2. The person enters their sign-in email and password.
3. The system validates the credentials without exposing whether the email exists.
4. The system establishes the session required by `FR-AUTH-session-policy`.
5. The system returns the person to the protected workflow they requested, or to their account view when no destination was requested.
6. Use case ends.

**Extensions:**

- **3a. The credentials are not accepted:**
    - 3a1. The system displays the same safe failure for an unknown email and a wrong password and establishes no session.
    - 3a2. Five consecutive failed password attempts for a registered account produce a five-minute lockout. Unknown-email, wrong-password, and locked-account responses remain indistinguishable.
    - 3a3. Use case resumes at step 2 when permitted or the person begins `UC-AUTH-recover-account`.
- **3b. Authentication state cannot be established:**
    - 3b1. The system reports that sign-in is temporarily unavailable, establishes no session, and offers retry.
    - 3b2. Use case resumes at step 3.
- **4a. The account is an administrator:**
    - 4a1. The system establishes an administrator session governed by the four-hour inactivity limit in `FR-AUTH-session-policy`.
    - 4a2. Use case continues at step 5.
- **5a. The requested destination is not authorized:**
    - 5a1. The system keeps the authenticated session but denies the protected operation under `FR-AUTH-enforce-permissions`.
    - 5a2. Use case ends without granting the missing permission.
- **6a. The signed-in person chooses to sign out:**
    - 6a1. The system invalidates the current session and returns the person to public information.
    - 6a2. A later protected request requires sign-in again.

**Priority:** High — protected workflows depend on trusted account identity.
**Frequency of Use:** At registration, after sign-out or expiry, and on new browsers or devices.
**Business Rules:** None. Authentication and session policies are owned by the `FR-AUTH-*` and `SEC-*` requirements.
**Related Use Cases:** `UC-AUTH-register-account`, `UC-AUTH-recover-account`, `UC-IDV-verify-affiliation`

---

### UC-AUTH-recover-account: Recover account access

**UC ID and Name:** `UC-AUTH-recover-account`: Recover account access
**Created By:** Team 3
**Date Created:** 2026-11-04
**Primary Actor:** Registered app user
**Secondary Actors:** Email delivery channel
**Trigger:** A person cannot remember their account password.
**Description:** A person requests a password-reset link without the system revealing whether the submitted email is registered. A valid, one-time reset token allows the person to choose a new password and invalidates existing sessions.

**Preconditions:** None. The request is accepted from a signed-out person whether or not the submitted email exists.

**Postconditions:**

- POST-1. On success, the account has a new password and its earlier authenticated sessions are invalid.
- POST-2. On failure, the existing password and sessions are unchanged.

**Main Success Scenario:**

1. The person chooses account recovery.
2. The person enters an email address.
3. The system displays the same acknowledgement whether or not an account exists.
4. If a matching account exists, the system sends a one-time password-reset link valid for 30 minutes.
5. The person opens the link and enters a new password satisfying `FR-AUTH-password-policy`, then enters it again to confirm it.
6. The system verifies and consumes the token, changes the password, and invalidates existing sessions in one completed operation.
7. The system confirms the reset and directs the person to `UC-AUTH-sign-in`.
8. Use case ends.

**Extensions:**

- **4a. No account matches the submitted email:**
    - 4a1. The system sends nothing and retains the same acknowledgement from step 3.
    - 4a2. Use case ends without revealing that no account exists.
- **4b. Email delivery fails or has an unknown outcome:**
    - 4b1. The public response remains the same acknowledgement and no password or session state changes.
    - 4b2. The person may make another recovery request.
- **5a. The new password is invalid or its confirmation does not match:**
    - 5a1. The system identifies the password-policy or confirmation failure without consuming the reset token.
    - 5a2. Use case resumes at step 5 while the token remains valid.
- **6a. The token is invalid, expired, or already used:**
    - 6a1. The system changes nothing and asks the person to request a new recovery link.
    - 6a2. Use case resumes at step 1.
- **6b. The password change fails:**
    - 6b1. The system keeps the old password and existing sessions unchanged and reports that recovery was not completed.
    - 6b2. Use case ends with retry available while the token remains valid.

**Priority:** High — an application-owned password system needs a supported recovery path.
**Frequency of Use:** Infrequent, when a registered person loses account access.
**Business Rules:** None. Recovery policy is owned by `FR-AUTH-password-recovery`.
**Related Use Cases:** `UC-AUTH-register-account`, `UC-AUTH-sign-in`

---
## Area: Identity Verification (`IDV`)

### UC-IDV-verify-affiliation: Verify a shopper's TCU affiliation before shopping

**UC ID and Name:** `UC-IDV-verify-affiliation`: Verify a shopper's TCU affiliation before shopping
**Created By:** Evelyn Tran
**Date Created:** 2026-09-23
**Primary Actor:** Shopper
**Secondary Actors:** Volunteer (observes the verified confirmation at the location; no manual check can grant access, `OI-19`)
**Trigger:** A shopper at a ReFrog location wants to begin shopping.
**Description:** A shopper verifies TCU affiliation by email code so they can be admitted to shop, per `BR-shopper-tcu-affiliation`. Confirmed with the client 2026-10-02 (resolves `OI-10`): the shopper enters their TCU email on a profile page, the system sends a one-time code to that email, and the shopper enters the code to verify. This is a deliberate choice over an in-app physical-ID check — Wendy wanted the ID step out of the app specifically so the app could focus on shoppers self-logging what they take (`UC-SHP-log-item-taken`). The email check happens once per shopper (not once per visit); after that, showing the verified screen to a volunteer at the location is the practical, physical confirmation, similar to today's process.

**Preconditions:**

- PRE-1. The shopper is signed in.

**Postconditions:**

- POST-1. After the current account-restriction check succeeds, the signed-in shopper is eligible through verified TCU email or an active administrator-granted volunteer role, enabling `UC-SHP-log-item-taken`. Role-based eligibility does not mark TCU email as verified; restrictions take precedence under `FR-AUTH-volunteer-lifecycle`.

**Main Success Scenario:**

1. The shopper indicates they want to shop.
2. The system checks current trusted account restrictions first, then determines eligibility from saved TCU email verification or an active administrator-granted volunteer role. Either qualifying path suffices; see `FR-AUTH-shopping-eligibility`.
3. The shopper enters their TCU email address on their profile.
4. The system sends a one-time code to that email address.
5. The shopper enters the code.
6. The system verifies the code and marks the shopper as TCU-affiliated.
7. The system displays “TCU email verified”, which the shopper can show a volunteer.
8. The shopper shows the confirmation to the volunteer at the location for a quick visual check, consistent with `BR-shopper-verification`.
9. Use case ends.

**Extensions:**

- **2a. The shopper has already verified on a previous visit:**
    - 2a1. The system skips steps 3–6 and displays the existing verified confirmation.
    - 2a2. Use case continues at step 8.
- **2b. The signed-in account has an administrator-granted volunteer role:**
    - 2b1. The account displays its current role as “Volunteer” and the system skips steps 3-6, whether or not the volunteer has a TCU email. If TCU email is also verified, its verification status is displayed separately.
    - 2b2. Use case continues at step 8; email-verification state is unchanged.
- **2c. An administrator restricted the account (`UC-ADM-remove-volunteer-access`):**
    - 2c1. The account view shows “Volunteer access inactive—administrator review required”; the system denies shopping access despite retained TCU email verification.
    - 2c2. Use case ends without restoring participation permissions.
- **2d. Required current restriction or eligibility state is unavailable:**
    - 2d1. The system reports “Unable to verify access—try again”, preserves saved verification and offers retry without granting shopping access.
    - 2d2. Use case resumes at step 2 on retry.
- **3a. The entered email is not a TCU email address:**
    - 3a1. The system rejects the entry and asks the shopper to enter a TCU email.
    - 3a2. Use case resumes at step 3.
- **5a. The entered code is incorrect or expired:**
    - 5a1. The system rejects the code and offers to resend it.
    - 5a2. Use case resumes at step 4 or step 5.
- **5b. The shopper has no approved volunteer role and cannot access a TCU email:**
    - 5b1. The system denies shopping access and explains that verified TCU email or a current approved volunteer role is required. In-person visual ID checks are not an option (`BR-shopper-verification`, resolved `OI-19`).
    - 5b2. Use case ends.

**Priority:** High — named by the client alongside volunteer sign-up as a top priority.
**Frequency of Use:** The email-code check happens once per shopper; the confirmation display happens every shopping visit, thousands per event.
**Business Rules:** `BR-shopper-tcu-affiliation`, `BR-shopper-verification`, `BR-tcu-email-domain`, `BR-volunteer-role-approval`, `BR-volunteer-role-lifecycle`

**Associated Information:**

| Property name | Data type | Validation rule | Security or access concerns | Glossary reference |
|---|---|---|---|---|
| TCU email address | String | Required; domain per `BR-tcu-email-domain` | Visible only to the shopper and administrators | TCU Email Verification |
| verification code | String | Required; per `FR-AUTH-verification-code` and `FR-AUTH-verification-limits` | Never logged; stored only as a keyed hash (architecture §8.2.7) | — |

**Related Use Cases:** `UC-SHP-log-item-taken`: Record items taken while shopping; `UC-VOL-request-access`; `UC-ADM-review-volunteer-request`; `UC-ADM-grant-volunteer-access`; `UC-ADM-remove-volunteer-access`
**Assumptions:** None. Verification persisting across visits was confirmed with the client on 2026-10-02 (`FR-AUTH-affiliation-from-signin`); it belongs to the account that completed it (`FR-AUTH-verification-ownership`).
**Open Issues:** `OI-10` and `OI-19` are resolved. Shopping requires verified TCU email or a current administrator-approved volunteer role, subject to existing volunteer lifecycle restrictions. In-person visual ID checks are not an option and cannot grant shopping access (`OI-19`, resolved by Wendy Macias, reported by Alexa Mercado on 2026-10-26).

---

## Area: Event & Location Information (`INF`)

### UC-INF-view-event-info: View overall event dates and general information

**UC ID and Name:** `UC-INF-view-event-info`: View overall event dates and general information
**Created By:** Evelyn Tran (updated by Team 03)
**Date Created:** 2026-10-16
**Primary Actor:** App user (visitor, donor, shopper, or volunteer)
**Secondary Actors:** none
**Trigger:** A user navigates to the app landing or overview page.
**Description:** A user views high-level event dates, overall operational windows (finals week schedule), and a concise summary of what ReFrog is and how it diverts move-out waste. Prioritizes active event timing over lengthy historical narrative.

**Preconditions:** none — public information, accessible without signing in.

**Postconditions:**

- POST-1. The active event schedule and high-level event overview are displayed.

**Main Success Scenario:**

1. The user indicates they want to view event overview information.
2. The system retrieves active move-out dates, overall operating hours, and general event description.
3. The system displays the event dates, campus-wide announcement notes, and a high-level overview.
4. Use case ends.

**Extensions:**

- **2a. No active event is configured:**
    - 2a1. The system displays general off-season text explaining ReFrog's purpose and notes that dates for the upcoming move-out are pending.
    - 2a2. Use case ends.

**Priority:** High
**Frequency of Use:** Very frequent; default landing view for new or unauthenticated visitors.
**Business Rules:** `BR-event-schedule`

**Associated Information:**

| Property name | Data type | Validation rule | Security or access concerns | Glossary reference |
|---|---|---|---|---|
| event dates | Date range | Required | Public | ReFrogEvent |
| daily operating hours | Time range / Text | Required | Public | — |
| overview summary | Rich text | Required | Public | — |

**Related Use Cases:** `UC-INF-view-locations`, `UC-INF-view-role-guides`, `UC-INF-view-install-guide`
**Assumptions:** Viewing general event info does not require sign-in.
**Open Issues:** none

---

### UC-INF-view-locations: View site locations, hours, map pins, and infographics

**UC ID and Name:** `UC-INF-view-locations`: View site locations, hours, map pins, and infographics
**Created By:** Evelyn Tran (updated by Team 03)
**Date Created:** 2026-09-23
**Primary Actor:** App user (donor, shopper, or volunteer)
**Secondary Actors:** none
**Trigger:** A user wants to find where ReFrog pods are located, check individual site hours, view external map pins, or consult visual guide infographics.
**Description:** A user views ReFrog's active physical sites for the current move-out event. Because location configurations change year-to-year and have varying daily hours (e.g., King Family Commons open Mon–Sat vs Greek Village Mon–Tue), this screen presents per-site details, interactive map navigation links (Apple/Google Maps pins), and optional infographic/site map assets uploaded by organizers.

**Preconditions:** none — public information, accessible without signing in.

**Postconditions:**

- POST-1. Active locations, operational hours per site, map pin links, and available site infographics are displayed.

**Main Success Scenario:**

1. The user indicates they want to view ReFrog locations and site details.
2. The system retrieves the list of active locations for the current event, including site name, address/description, operating days, daily hours, map pin coordinates/links, and any associated infographic image URLs.
3. The system displays the locations in a responsive list or card view, offering:
    - Direct links to open coordinates in the user's native map application (Google Maps / Apple Maps).
    - An expandable visual site map / infographic (if provided).
4. The user may select an individual location to see specific pod notes, access instructions, and accepted item categories.
5. Use case ends.

**Extensions:**

- **2a. No locations are active or configured:**
    - 2a1. The system displays a message stating that location assignments for the current event are being finalized.
    - 2a2. Use case ends.
- **3a. The user opens the external map pin:**
    - 3a1. The system launches the map URL using a standard universal map link (`https://maps.google.com/?q=lat,lng`).
    - 3a2. Use case continues.

**Priority:** High — essential for physical logistics during move-out week.
**Frequency of Use:** Very frequent; referenced repeatedly by participants navigating campus pods.
**Business Rules:** `BR-event-schedule`, `BR-event-in-person`

**Associated Information:**

| Property name | Data type | Validation rule | Security or access concerns | Glossary reference |
|---|---|---|---|---|
| location name | String | Required | Public | Donation Location |
| address / description | String | Required | Public | — |
| operating days & hours | String / Structured | Required (varies by site) | Public | — |
| map pin link / coordinates | Geo URL / lat-lng | Optional | Public | — |
| infographic / map image URL | URI | Optional | Public | — |

**Related Use Cases:** `UC-INF-view-event-info`, `UC-INF-view-role-guides`, `UC-INF-view-install-guide`, `UC-DON-log-donation`, `UC-SHP-log-item-taken`, `UC-VOL-signup`
**Assumptions:** Accessible without sign-in on both mobile and desktop browsers.
**Open Issues:** none

---

### UC-INF-view-role-guides: View participation guidelines for donors, shoppers, and volunteers

**UC ID and Name:** `UC-INF-view-role-guides`: View participation guidelines for donors, shoppers, and volunteers
**Created By:** Team 03
**Date Created:** 2026-10-16
**Primary Actor:** App user (donor, shopper, or volunteer)
**Secondary Actors:** none
**Trigger:** A user wants specific instructions on how to participate in a given role (donating items, shopping, or volunteering).
**Description:** A user selects and views concise, role-specific guidelines:
- **Donor Guide:** What items are accepted, drop-off expectations, anonymous/no-login drop-off flow, and pod etiquette.
- **Shopper Guide:** Free shopping policy, TCU affiliation requirements (email code verification), shopping etiquette, and item logging.
- **Volunteer Guide:** Shift check-in expectations, basic on-site duties, and communication protocols.

**Preconditions:** none — public information, accessible without signing in.

**Postconditions:**

- POST-1. The selected role-specific guidance is displayed clearly to the user.

**Main Success Scenario:**

1. The user indicates they want to view participation guidelines.
2. The system presents available role tabs: "For Donors", "For Shoppers", and "For Volunteers".
3. The user selects a role tab (or defaults to Donor).
4. The system retrieves and displays the concise guidance steps, rules, and FAQs for that specific role.
5. Use case ends.

**Extensions:**

- **4a. The user switches to a different role tab:**
    - 4a1. The system displays the guidelines for the newly selected role without reloading the page.
    - 4a2. Use case continues at step 4.

**Priority:** High — prevents participant confusion and sets clear expectations before users arrive at physical pods.
**Frequency of Use:** Frequent; read by students, parents, and volunteers leading up to and during finals week.
**Business Rules:** `BR-shopper-tcu-affiliation`, `BR-free-shopping`, `BR-donation-ease`, `BR-location-staffing`

**Associated Information:**

| Property name | Data type | Validation rule | Security or access concerns | Glossary reference |
|---|---|---|---|---|
| role identifier | Enum | One of `DONOR`, `SHOPPER`, `VOLUNTEER` | Public | Donator, Shopper, Volunteer |
| instructional steps | List of Strings | Required | Public | — |
| role business rules summary | Rich text | Required | Public | — |

**Related Use Cases:** `UC-INF-view-event-info`, `UC-INF-view-locations`, `UC-INF-view-install-guide`, `UC-DON-log-donation`, `UC-SHP-log-item-taken`, `UC-VOL-signup`
**Assumptions:** Accessible publicly without authentication.
**Open Issues:** none

---

### UC-INF-view-install-guide: View app installation guide and device instructions

**UC ID and Name:** `UC-INF-view-install-guide`: View app installation guide and device instructions
**Created By:** Team 03
**Date Created:** 2026-11-04
**Primary Actor:** App user (visitor, donor, shopper, volunteer, or administrator)
**Secondary Actors:** none
**Trigger:** A user navigates to the "Install App" / "Get the App" page, or taps an in-app installation prompt/banner.
**Description:** A user accesses a progressive web app (PWA) installation guide that automatically detects their client operating system (Android, iOS, Windows, macOS, or Linux) and browser environment. The system presents platform-specific installation instructions, displays a direct "Install App" action button if supported by the browser, allows manual switching between OS instructions, and provides a Frequently Asked Questions (FAQ) section addressing common PWA installation and usage questions.

**Preconditions:** none — public access, accessible without signing in.

**Postconditions:**

- POST-1. Tailored installation guidance matching the user's detected or chosen operating system is displayed, including direct installation trigger actions (if supported) and installation FAQ items.

**Main Success Scenario:**

1. The user indicates they want to view app installation guidance (e.g., clicks "Get the App" in the navigation bar or taps an install banner).
2. The system inspects client environment signals (client user agent and platform hints) to detect the user's operating system (Android, iOS, Windows, macOS, or Linux) and browser type.
3. The system checks whether the current browser session supports programmatic installation prompting (such as the standard `beforeinstallprompt` event).
4. The system presents the installation guide page with the detected operating system tab preselected:
    - For platforms/browsers supporting native in-app installation prompts (e.g., Chromium on Android, Windows, macOS, Linux): displays an active "Install App" button along with concise step-by-step guidance.
    - For platforms requiring browser-level manual addition (e.g., Safari on iOS / iPadOS): displays numbered visual instructions detailing how to use the browser Share menu and select "Add to Home Screen".
5. The system displays an installation FAQ section answering common questions (including PWA definition, App Store / Play Store absence, offline support, device storage impact, app updates, and troubleshooting install issues).
6. Use case ends.

**Extensions:**

- **3a. The user clicks the programmatic "Install App" button:**
    - 3a1. The system invokes the browser's native installation prompt.
    - 3a2. The user accepts or cancels the browser installation dialog.
    - 3a3. If accepted, the browser installs ReFrog to the home screen or app launcher, and the system transitions the install button to indicate installed status.
    - 3a4. Use case ends.
- **4a. The user selects a different operating system tab:**
    - 4a1. The user clicks another platform tab (Android, iOS, Windows, macOS, or Linux).
    - 4a2. The system dynamically updates the displayed installation instructions, screenshots, and action buttons for the selected platform without a full page reload.
    - 4a3. Flow continues at step 4.
- **4b. The application is already running in installed standalone mode:**
    - 4b1. The system detects that the app is currently running in standalone display mode (`display-mode: standalone`).
    - 4b2. The system displays a confirmation notice that ReFrog is already installed on this device, along with quick tips for updating and managing the app.
    - 4b3. Flow continues at step 5 (FAQ remains accessible).
- **2a. Client operating system cannot be reliably detected:**
    - 2a1. The system defaults to general/mobile guidance and prompts the user to select their device platform from the platform selector tabs.
    - 2a2. Flow continues at step 4.

**Priority:** Medium — enhances phone-first mobile experience and accessibility for move-out participants without native app store friction.
**Frequency of Use:** Frequent; referenced by new visitors and participants seeking quick home screen access.
**Business Rules:** none (public frontend UX guide; aligns with architectural decisions `KD-deployment-shape` and `KD-tcu-it-stack`)

**Associated Information:**

| Property name | Data type | Validation rule | Security or access concerns | Glossary reference |
|---|---|---|---|---|
| client platform | Enum | One of `ANDROID`, `IOS`, `WINDOWS`, `MACOS`, `LINUX`, `UNKNOWN` | Public (client-side detection) | — |
| install capability | Enum | One of `NATIVE_PROMPT_SUPPORTED`, `MANUAL_STEPS_REQUIRED`, `ALREADY_INSTALLED` | Public | — |
| faq questions & answers | List of Structured Pairs | Required | Public | — |

**Related Use Cases:** `UC-INF-view-event-info`, `UC-INF-view-locations`, `UC-INF-view-role-guides`
**Assumptions:** Accessible publicly without authentication. Installation behaves according to standard progressive web app web standards across major browsers.
**Open Issues:** none

---

## Area: Administration (`ADM`)

### UC-ADM-view-dashboard: View the event dashboard

**UC ID and Name:** `UC-ADM-view-dashboard`: View the event dashboard
**Created By:** Evelyn Tran
**Date Created:** 2026-09-23
**Primary Actor:** Administrator
**Secondary Actors:** none
**Trigger:** An administrator wants to check ReFrog's current status across locations.
**Description:** An administrator views donation, shopping, and volunteer-coverage activity in one place, so they can spot problems such as understaffed locations without manually reconciling separate Google Sheets.

**Preconditions:**

- PRE-1. The administrator is signed in with administrator privileges.

**Postconditions:**

- POST-1. Current donation, shopping, and volunteer-coverage data is displayed.

**Main Success Scenario:**

1. The administrator indicates they want to view the dashboard.
2. The system verifies the administrator's privileges.
3. The system retrieves current donation counts, shopping counts, and volunteer coverage by location.
4. The system displays the data, highlighting locations with unfilled shifts.
5. Use case ends.

**Extensions:**

- **2a. The user does not have administrator privileges:**
    - 2a1. The system denies access and displays an error.
    - 2a2. Use case ends.
- **3a. One or more locations have no recorded activity yet:**
    - 3a1. The system displays those locations as having no activity rather than omitting them.
    - 3a2. Use case continues at step 4.

**Priority:** High — named among the client's top priorities, though secondary to volunteer sign-up itself per `AS-volunteer-first`.
**Frequency of Use:** Frequent during event week; the client described wanting to review data overnight.
**Business Rules:** none identified yet governing who may access the dashboard; see Open Issues.

**Associated Information:** Aggregates data captured by `UC-DON-log-donation`, `UC-SHP-log-item-taken`, and `UC-VOL-view-schedule`. No new raw data fields.

**Related Use Cases:** `UC-DON-log-donation`, `UC-SHP-log-item-taken`, `UC-VOL-view-schedule`, `UC-ABU-review-alert`
**Assumptions:** "Administrator" refers only to the three named ReFrog organizers (Wendy, Eric, Courtney) — a team decision, not yet confirmed with the client.
**Open Issues:** none

---

### UC-ADM-manage-shifts: Create and configure volunteer shifts

**UC ID and Name:** `UC-ADM-manage-shifts`: Create and configure volunteer shifts
**Created By:** Evelyn Tran
**Date Created:** 2026-09-23
**Primary Actor:** Administrator
**Secondary Actors:** none
**Trigger:** An administrator wants to set up or adjust the shifts volunteers can sign up for an upcoming event.
**Description:** An administrator defines each shift's location, date, time, and required number of volunteers, before volunteer sign-up opens. Every other `UC-VOL-*` use case assumes shifts already exist; this is the use case that creates them. `AS-event-configuration` establishes that organizers confirm dates, hours, locations, shift lengths, and staffing needs before registration opens; confirmed 2026-10-02 that this now happens inside the app rather than SignUpGenius (resolves `OI-9`): "that would make things more integrated and help a lot."

**Preconditions:**

- PRE-1. The administrator is signed in with administrator privileges.

**Postconditions:**

- POST-1. The shift (location, date, time, required volunteer count) exists and is visible to volunteers via `UC-VOL-signup`.

**Main Success Scenario:**

1. The administrator indicates they want to create a shift.
2. The system asks for the shift's location, date, time, and required number of volunteers.
3. The administrator enters the details and confirms.
4. The system validates the details and creates the shift.
5. The system confirms the shift is now open for sign-up.
6. Use case ends.

**Extensions:**

- **2a. The user does not have administrator privileges:**
    - 2a1. The system denies access and displays an error.
    - 2a2. Use case ends.
- **4a. The entered details are invalid (e.g., a required-volunteer count of zero, a location that does not exist, or a date outside the event window):**
    - 4a1. The system rejects the entry and asks the administrator to correct it.
    - 4a2. Use case resumes at step 3.
- **4b. The shift cannot be saved (e.g., a network or server failure):**
    - 4b1. The system informs the administrator the shift was not created.
    - 4b2. The administrator may retry from step 3.
- **6a. The administrator wants to edit or remove a shift that already has volunteers assigned:**
    - 6a1. The system displays the affected volunteers before the change is confirmed.
    - 6a2. **Proposed, not confirmed by the client:** how a shift change should notify already-assigned volunteers has not been discussed and needs client input.

**Priority:** High — nothing in `UC-VOL-signup` can function without this existing first.
**Frequency of Use:** Concentrated in the planning phase, roughly one to one-and-a-half months before each event, per `AS-seasonal-readiness`; occasional adjustments during event week.
**Business Rules:** `BR-location-staffing`, `BR-event-schedule`

**Associated Information:**

| Property name | Data type | Validation rule | Security or access concerns | Glossary reference |
|---|---|---|---|---|
| location | Reference | Required; must reference an active ReFrog location | Visible to any signed-in volunteer once created | Donation Location |
| date/time | Date/time | Required; within the event's operating window | Visible to any signed-in volunteer once created | — |
| required volunteer count | Integer | Required; set per location — confirmed 2026-10-02 this varies (e.g., King Family Commons needs 3, most locations need 2), not a single fixed minimum. The administrator sets each location's count once when setting up the event; every shift created at that location starts with it, and the administrator may change it on a single shift (team discussion, 2026-10-16). It is the shift's maximum: approved and pending sign-ups together never exceed it | Editable only by administrators | — |
| operating days | Set of weekdays | Required; set per location — confirmed 2026-10-02 this also varies (some locations open Monday–Tuesday only, others Monday–Saturday) | Editable only by administrators | — |

**Related Use Cases:** `UC-VOL-signup`: Sign up for a volunteer shift; `UC-ADM-view-dashboard`; `UC-ADM-notify-volunteers`: Notify volunteers of open shifts
**Assumptions:** Shift creation happens inside this app rather than a separate tool — confirmed 2026-10-02 (resolves `OI-9`).
**Open Issues:** `OI-34`: editing/removing a shift with assigned volunteers (extension 6a) is still unspecified.

---

### UC-ADM-notify-volunteers: Notify volunteers of open shifts

**UC ID and Name:** `UC-ADM-notify-volunteers`: Notify volunteers of open shifts
**Created By:** Evelyn Tran
**Date Created:** 2026-10-02
**Primary Actor:** Administrator
**Secondary Actors:** Volunteer (receives the notification)
**Trigger:** An administrator decides shifts need more coverage and wants to prompt volunteers to sign up.
**Description:** An administrator manually sends a notification to volunteers about open shifts, rather than the system notifying automatically on every cancellation. This resolves `OI-7`: Wendy asked for a way to prompt volunteers when slots are open (to reduce the founders personally covering gaps), but was explicit she doesn't want volunteers over-notified — "I don't want to mistreat our volunteers... I wouldn't want them to be getting too many notifications." The team proposed, and she approved, putting the decision of when to send one in the administrator's hands rather than automating it.

**Preconditions:**

- PRE-1. The administrator is signed in with administrator privileges.

**Postconditions:**

- POST-1. A notification has been sent to the selected recipients.

**Main Success Scenario:**

1. The administrator indicates they want to notify volunteers about open shifts.
2. The system asks whether to notify everyone, or only volunteers who have not signed up for any shift.
3. The administrator selects the audience and confirms.
4. The system sends the notification.
5. The system confirms the notification was sent.
6. Use case ends.

**Extensions:**

- **4a. The notification cannot be sent (e.g., the delivery channel is unavailable):**
    - 4a1. The system informs the administrator the notification did not go out.
    - 4a2. The administrator may retry from step 3.

**Priority:** High — directly addresses the client's stated pain point of covering shifts themselves, without the over-notification risk she flagged.
**Frequency of Use:** At the administrator's discretion — the client described a cadence of roughly once a week or every few days in the weeks before an event, not per-cancellation.
**Business Rules:** none identified yet.

**Associated Information:** No new data fields beyond the shift and volunteer data already captured in `UC-VOL-signup` and `UC-ADM-manage-shifts`. The notification goes by email and into each recipient's in-app inbox (`FR-NOTIFY-in-app-inbox`); only the email provider is still to be chosen.

**Related Use Cases:** `UC-VOL-cancel-shift`: Cancel a signed-up shift; `UC-VOL-signup`: Sign up for a volunteer shift
**Assumptions:** none.
**Open Issues:** `OI-7` is resolved. The channel is settled (email plus in-app inbox, team decision 2026-10-16); the production email provider remains open under `OI-25`.

---

### UC-ADM-review-volunteer: Approve or deny a new volunteer

**UC ID and Name:** `UC-ADM-review-volunteer`: Approve or deny a new volunteer
**Created By:** Evelyn Tran
**Date Created:** 2026-10-16
**Primary Actor:** Administrator
**Secondary Actors:** Volunteer (receives a notification of each decision)
**Trigger:** A signed-in person who is not yet an approved volunteer has signed up for a shift (`UC-VOL-signup` 5c).
**Description:** An administrator reviews a new volunteer's pending sign-ups. **Approval is once per person:** it gives the person the Volunteer role and confirms all their pending sign-ups, and from then on their sign-ups are confirmed without review. **Denial is per sign-up:** it denies one pending sign-up, so its slot reopens and the person cannot sign up for that shift again. Their other sign-ups, in this event or later ones, are not affected. The person is notified of each decision. This comes from a team discussion on 2026-10-16.

**Preconditions:**

- PRE-1. The administrator is signed in with administrator privileges.

**Postconditions:**

- POST-1. Approved: the person holds the Volunteer role, and every sign-up they had pending is confirmed. It still occupies the same slot.
- POST-2. Denied: that one sign-up is recorded as denied, its slot reappears as open, and the person cannot sign up for that shift again. Their other sign-ups and their volunteer status are unchanged.
- POST-3. The person has been notified of the decision, or the administrator can see that the notification failed.

**Main Success Scenario:**

1. The administrator indicates they want to review new volunteers.
2. The system displays each person awaiting approval with their name, email, and pending shifts.
3. The administrator approves a person.
4. The system gives the person the Volunteer role and confirms their pending sign-ups, together, as one change.
5. The system notifies the person that they are approved.
6. The system confirms the approval to the administrator.
7. Use case ends.

**Extensions:**

- **2a. Nobody is awaiting approval:**
    - 2a1. The system displays that there is nobody to review.
    - 2a2. Use case ends.
- **3a. The administrator denies one of the person's pending sign-ups:**
    - 3a1. The system records that sign-up as denied, and its slot reopens.
    - 3a2. The system notifies the person that their sign-up for that shift was denied.
    - 3a3. The system confirms the denial to the administrator. If the person has other pending sign-ups, they are still awaiting approval; otherwise the use case ends.
- **3b. The person cancelled all their pending sign-ups before the administrator decided:**
    - 3b1. The administrator may still approve the person; the approval is recorded and there are no sign-ups to change.
- **4a. The change cannot be saved (e.g., a network or server failure):**
    - 4a1. The system informs the administrator the decision was not recorded; the person and their sign-ups are unchanged.
    - 4a2. The administrator may retry from step 3.
- **4b. The same decision is submitted twice (duplicate submission):**
    - 4b1. The system records it once, notifies the person once, and confirms it again (`FR-SAVE-duplicate-submission`).
- **5a. The notification cannot be sent (e.g., the delivery channel is unavailable):**
    - 5a1. The decision stays recorded, and the system shows the administrator that the notification did not go out (`FR-NOTIFY-preserve-business-state`).
    - 5a2. Use case resumes at step 6.

**Priority:** High — once this exists, no new volunteer's sign-up is confirmed until an administrator acts.
**Frequency of Use:** Once per new volunteer, concentrated in the recruitment window (`AS-seasonal-readiness`).
**Business Rules:** `BR-volunteer-assignment`

**Associated Information:**

| Property name | Data type | Validation rule | Security or access concerns | Glossary reference |
|---|---|---|---|---|
| volunteer status | Enum | Not yet approved, or approved; set only by this use case | Visible to the person and administrators; editable only by administrators | Volunteer |
| sign-up decision | Enum | Pending, approved, or denied, per sign-up; a denied sign-up is final for that shift | Visible to the person and administrators; editable only by administrators | — |

**Related Use Cases:** `UC-VOL-signup`: Sign up for a volunteer shift; `UC-VOL-view-schedule`: View assigned shifts and hours; `UC-ADM-notify-volunteers`: Notify volunteers of open shifts
**Assumptions:** The decision notification goes only to the person decided on, once per decision, so it does not add to the over-notification Wendy wants to avoid (`OI-7`). It goes by email and into the person's in-app inbox (`FR-NOTIFY-in-app-inbox`).
**Open Issues:** none.

---

### UC-ADM-review-volunteer-request: Approve or decline volunteer access

**UC ID and Name:** `UC-ADM-review-volunteer-request`: Approve or decline volunteer access
**Created By:** Alexa Mercado with Codex assistance
**Date Created:** 2026-10-16
**Primary Actor:** Administrator
**Secondary Actors:** Requesting user
**Trigger:** An administrator opens volunteer access requests.
**Description:** Decide a pending request; approval grants the volunteer role. Source: team decision with Alexa Mercado, not a recorded client approval.
**Preconditions:**
- PRE-1. The administrator is signed in with administrator privileges.
**Postconditions:**
- POST-1. The decision is stored; an approval grants the role and a decline does not.
- POST-2. The administrator, time, and action are recorded for auditing.
**Main Success Scenario:**
1. The administrator opens pending requests.
2. The system checks privileges and displays the requests.
3. The administrator selects a request.
4. The system displays its account and current status.
5. The administrator approves or declines.
6. The system saves the decision, any role grant, and the audit event as one complete operation.
7. The system confirms the resulting request and role status.
**Extensions:**
- **2a. User is not an administrator:** Deny access without returning requests; use case ends.
- **2b. No pending requests:** Display an empty list; use case ends.
- **4a. Request is missing or no longer pending:** Display the current result or not-found response; do not overwrite a prior decision.
- **5a. Administrator cancels:** Make no changes; use case ends.
- **6a. Persistence fails:** Report failure and leave request and role state unchanged; permit retry.
- **6b. Another administrator decided first or the request is submitted twice:** Return the saved decision, refuse a conflicting change, and do not duplicate the grant.
**Priority:** High for volunteer access approval.
**Frequency of Use:** During volunteer recruitment.
**Business Rules:** `BR-volunteer-role-approval`, `BR-shopper-verification`
**Associated Information:** Only administrators can decide requests. Pending and declined requests convey no role. Approval does not assign a shift or set email-verification state.
**Related Use Cases:** `UC-VOL-request-access`, `UC-ADM-remove-volunteer-access`, `UC-IDV-verify-affiliation`
**Assumptions:** No approval notification channel is added by this decision; users can see request status in their account.
**Open Issues:** `OI-18`.

---

### UC-ADM-grant-volunteer-access: Add a volunteer by email

**UC ID and Name:** `UC-ADM-grant-volunteer-access`: Add a volunteer by email
**Created By:** Alexa Mercado
**Date Created:** 2026-10-16
**Primary Actor:** Administrator, including Wendy
**Secondary Actors:** Volunteer
**Trigger:** An administrator chooses to add a volunteer directly.
**Description:** Grant access without a user request by matching a verified sign-in email. Source: team decision with Alexa Mercado, not a recorded client approval.
**Preconditions:**
- PRE-1. The administrator is signed in with administrator privileges.
**Postconditions:**
- POST-1. The matching account has the volunteer role, or an email approval is pending verified account sign-in.
- POST-2. The administrator action is recorded for auditing.
**Main Success Scenario:**
1. The administrator selects Add volunteer by email.
2. The system verifies administrator privileges and asks for an email.
3. The administrator enters the email and confirms.
4. The system validates it and looks for an account with the matching verified sign-in email.
5. The system grants the role to the matching account and records the approval and audit event.
6. The system confirms volunteer access was granted.
**Extensions:**
- **2a. User lacks privileges:** Deny access; use case ends.
- **3a. Administrator cancels:** Make no changes; use case ends.
- **4a. Email is invalid:** Request correction; resume step 3.
- **4b. No matching account exists:** Store a pending email approval and audit event; display that access awaits sign-in. On later sign-in, apply the unrevoked approval only when the provider verifies the matching email; store the role and claimed approval atomically. A different or unverified email cannot claim it.
- **4c. More than one account matches:** Do not grant access; report that account resolution is required.
- **5a. Role or pending approval already exists:** Return the existing state without creating a duplicate.
- **5b. Saving fails, including during later approval claim:** Report failure; do not confirm a grant or claim that did not persist; allow safe retry.
**Priority:** High for administrator-directed volunteer access.
**Frequency of Use:** During recruitment and volunteer onboarding.
**Business Rules:** `BR-volunteer-role-approval`
**Associated Information:** A typed profile email or TCU affiliation email is insufficient to claim a manual grant; match the sign-in email verified at sign-up (`FR-AUTH-account-signup`). Pending approval grants no access. No account credentials, invitation message, or shift assignment are created by this use case.
**Related Use Cases:** `UC-ADM-remove-volunteer-access`, `UC-IDV-verify-affiliation`
**Assumptions:** General sign-in remains the existing authentication flow.
**Role lifecycle:** At the configured annual event end, volunteer privileges expire; expiry removes only the role and does not restrict the account. Each new annual event requires administrator review and approval before renewal; access does not renew automatically. Email changes on the same account preserve an active role. See `BR-volunteer-role-lifecycle`.
**Open Issues:** Remaining policies in partially resolved `OI-18`; shift approval and assignments are outside this update.

---

### UC-ADM-remove-volunteer-access: Remove volunteer access

**UC ID and Name:** `UC-ADM-remove-volunteer-access`: Remove volunteer access
**Created By:** Alexa Mercado
**Date Created:** 2026-10-16
**Primary Actor:** Administrator
**Secondary Actors:** Affected user
**Trigger:** An administrator decides a role or pending email approval should be removed.
**Description:** Revoke volunteer access and, if the administrator chooses, restrict the account to general information, where retained TCU email verification does not permit participation. Source: team decision with Alexa Mercado, not a recorded client approval; the remove-or-restrict choice added by team decision, November 18, 2026 (`OI-22`).
**Preconditions:**
- PRE-1. The administrator is signed in with administrator privileges.
**Postconditions:**
- POST-1. The role or pending approval is revoked and older pending grants cannot restore it on sign-in.
- POST-2. The administrator action and the choice made are audited. After a role-only removal the account keeps its other capabilities, including shopping through retained TCU email verification; after removal with restriction it has general-information access only, even if TCU email verification is retained.
**Main Success Scenario:**
1. The administrator selects an account or pending email approval.
2. The system verifies privileges and displays the current access state.
3. The administrator chooses **Remove role** or **Remove role and restrict account**, and confirms.
4. The system removes the role or revokes the pending approval, invalidates older pending grants and requests, records the account restriction when the administrator chose it and an account exists, clears active assignments and releases occupied capacity, and records the audit event atomically.
5. The system confirms removal and whether the account is restricted. Subsequent protected checks enforce the new state, including for existing sessions.
**Extensions:**
- **2a. Caller lacks privileges:** Deny access; use case ends.
- **2b. Target does not exist:** Report not found; make no changes.
- **3a. Administrator cancels:** Make no changes; use case ends.
- **4a. Access was already removed:** Confirm the existing state without further effect.
- **4b. Persistence fails:** Preserve prior state and report failure; permit retry.
**Priority:** High for role integrity.
**Frequency of Use:** Occasional corrections or volunteer status changes.
**Business Rules:** `BR-volunteer-role-approval`, `BR-volunteer-role-lifecycle`, `BR-shopper-verification`
**Associated Information:** Removal with restriction places the account in general-information-only access, even if it retains previously verified TCU email, until an administrator lifts it (`UC-ADM-lift-account-restriction`). A role-only removal, for example correcting a mistaken grant, leaves the account unrestricted. Either way, a new administrator approval is required to restore volunteer privileges. Shift cancellation alone never removes the role. Role removal clears active assignments and their occupied capacity; historical records follow retention policy. Shift approval remains with the scheduling owner.
**Related Use Cases:** `UC-ADM-review-volunteer-request`, `UC-ADM-grant-volunteer-access`, `UC-ADM-lift-account-restriction`, `UC-IDV-verify-affiliation`
**Assumptions:** Any later role grant requires a new explicit administrator decision.
**Open Issues:** `OI-18`; `OI-22` resolved by team decision 2026-11-18.

---

### UC-ADM-lift-account-restriction: Lift an account restriction

**UC ID and Name:** `UC-ADM-lift-account-restriction`: Lift an account restriction
**Created By:** Alfonsotomax
**Date Created:** 2026-11-18
**Primary Actor:** Administrator
**Secondary Actors:** Affected user
**Trigger:** An administrator decides a restricted account should regain participation, for example after a restriction made by mistake.
**Description:** End an administrator restriction so the account returns to no volunteer role and regains its other participant capabilities. Lifting grants no volunteer role. Source: team decision, November 18, 2026 (`OI-22`, issue #123), not a recorded client approval.
**Preconditions:**
- PRE-1. The administrator is signed in with administrator privileges.
**Postconditions:**
- POST-1. The account is not restricted and holds no volunteer role; shopping eligibility again follows `FR-AUTH-shopping-eligibility`.
- POST-2. The administrator action is audited.
**Main Success Scenario:**
1. The administrator selects a restricted account.
2. The system verifies privileges and displays the current access state.
3. The administrator confirms lifting the restriction.
4. The system removes the restriction and records the audit event atomically.
5. The system confirms the restriction was lifted. Subsequent protected checks use the unrestricted state, including for existing sessions.
**Extensions:**
- **2a. Caller lacks privileges:** Deny access; use case ends.
- **2b. Target does not exist:** Report not found; make no changes.
- **3a. Administrator cancels:** Make no changes; use case ends.
- **4a. The account is not restricted:** Confirm the existing state without further effect.
- **4b. Persistence fails:** Preserve prior state and report failure; permit retry.
**Priority:** Medium; corrects a mistaken or outdated restriction.
**Frequency of Use:** Rare.
**Business Rules:** `BR-volunteer-role-lifecycle`, `BR-volunteer-role-approval`
**Associated Information:** Lifting restores no shift assignments the earlier removal cleared and grants no volunteer role; the person may then request access (`UC-VOL-request-access`) or be granted it (`UC-ADM-grant-volunteer-access`) like any unrestricted account. Retained TCU email verification applies again at once.
**Related Use Cases:** `UC-ADM-remove-volunteer-access`, `UC-ADM-grant-volunteer-access`, `UC-VOL-request-access`, `UC-IDV-verify-affiliation`
**Assumptions:** None.
**Open Issues:** None; `OI-22` resolved by team decision 2026-11-18.

---
## Area: Shopping-Abuse Monitoring (`ABU`)

### UC-ABU-review-alert: Review and act on a potential shopping-abuse alert

**UC ID and Name:** `UC-ABU-review-alert`: Review and act on a potential shopping-abuse alert
**Created By:** Evelyn Tran
**Date Created:** 2026-09-23
**Primary Actor:** Administrator
**Secondary Actors:** none
**Trigger:** The system flags shopping activity as potentially excessive, or the administrator notices a concern while reviewing the dashboard.
**Description:** An administrator reviews flagged shopping activity and records a decision, consistent with the client's wish to review before any action is taken rather than have the system enforce automatically. **This use case is a skeleton.** What counts as "excessive" or "prohibited" shopping has not been defined by the client (`OI-11`), so the trigger condition and data fields below cannot be finalized yet.

**Preconditions:**

- PRE-1. The administrator is signed in with administrator privileges.

**Postconditions:**

- POST-1. The administrator has reviewed the flagged activity and recorded a decision.

**Main Success Scenario:**

1. The administrator indicates they want to review flagged shopping activity.
2. The system displays flagged activity with the reason each was flagged. An empty list is a valid result, not a precondition failure.
3. The administrator selects an item to review.
4. The system displays the details behind the flag.
5. The administrator records a decision.
6. The system saves the decision.
7. Use case ends.

**Extensions:**

- **2a. No activity is currently flagged:**
    - 2a1. The system displays that there are no current flags.
    - 2a2. Use case ends.
- **5a. The administrator determines the flag was a false positive:**
    - 5a1. The administrator marks the flag resolved with no action, and the record is corrected.
    - 5a2. Use case continues at step 6.
    - **Note:** the vision and scope's `RI-incorrect-shopping-penalties` raises one specific example — a volunteer's own legitimate activity being misclassified as abuse. That is the team's risk analysis, not something the client raised directly in the meeting; it is recorded here as the reason administrator review happens before any penalty, not as a confirmed client concern.

**Priority:** Low-Medium — the client was explicit that this follows volunteer features, not alongside them, and the governing rule does not exist yet.
**Frequency of Use:** Unknown; depends on a definition that does not yet exist.
**Business Rules:** `BR-shopping-abuse-review`

**Associated Information:** Cannot be specified beyond what's above until `OI-11` is resolved.

**Related Use Cases:** `UC-ADM-view-dashboard`, `UC-SHP-log-item-taken`
**Assumptions:** none — this entire use case is provisional.
**Open Issues:** `OI-11` — this use case's flagging condition and data fields depend entirely on its answer.

---

## Area: Shopping (`SHP`)

### UC-SHP-log-item-taken: Record items taken while shopping

**UC ID and Name:** `UC-SHP-log-item-taken`: Record items taken while shopping
**Created By:** Evelyn Tran
**Date Created:** 2026-09-23
**Primary Actor:** Shopper
**Secondary Actors:** Volunteer (may assist)
**Trigger:** A shopper has selected items and is ready to complete their visit.
**Description:** A shopper records what they took during a visit, replacing the current separate Google Form, so ReFrog can track shopping activity by location.

**Preconditions:**

- PRE-1. The shopper is signed in and has either persisted TCU email verification or an administrator-granted volunteer role, as checked by `UC-IDV-verify-affiliation`.

**Postconditions:**

- POST-1. The shopping visit (location, date, item count, category of each item, stored item-weight estimates, and server-calculated total estimated weight) is recorded.

**Main Success Scenario:**

1. The shopper indicates they are finished selecting items.
2. The system asks the shopper to enter the number of items taken and to select a category for each item, from the same fixed category set used for donations (confirmed 2026-10-02, matching `UC-DON-log-donation`'s extension 2a).
3. The shopper enters the count, selects a category for each item, and confirms.
4. The system calculates the estimated weight under `FR-SHP-estimated-weight` and records the shopping visit.
5. The system confirms the entry to the shopper.
6. Use case ends.

**Extensions:**

- **3a. The shopper enters an invalid count (negative, fractional, or non-numeric):**
    - 3a1. The system rejects the entry and asks the shopper to correct it.
    - 3a2. Use case resumes at step 2.
- **3b. The shopper does not select a category for every item:**
    - 3b1. The system rejects the entry, indicates which items are missing a category, and keeps the values already entered.
    - 3b2. Use case resumes at step 3.
- **4a. The entry cannot be saved (for example, a connectivity issue at an outdoor location):**
    - 4a1. The system informs the shopper the entry could not be saved and offers to retry.
    - 4a2. Use case resumes at step 3, or the shopper reports the count to a volunteer as a fallback.
- **4b. The shopper retries after step 4a, or submits twice in quick succession, and the original entry actually did save:**
    - 4b1. The system recognizes the visit was already recorded and does not create a second entry.
    - 4b2. The system confirms the existing entry. Use case ends.

**Priority:** Medium — part of the "broader donation and shopping capabilities" the client said require separate prioritization from the volunteer-first release (`AS-volunteer-first`).
**Frequency of Use:** Every shopping visit; thousands per event.
**Business Rules:** `BR-shopping-activity-recorded`, `BR-free-shopping`

**Associated Information:**

| Property name | Data type | Validation rule | Security or access concerns | Glossary reference |
|---|---|---|---|---|
| location | Reference | Required; must reference an active ReFrog location | Visible to administrators | Donation Location |
| item count | Integer | Required; non-negative whole number | Visible to administrators | Item |
| category | Enum, same fixed set as `UC-DON-log-donation` | Required; one category per item taken, so the number of categories equals the item count (repeats allowed) | Visible to administrators | Item |
| estimated weight | Decimal | Derived by the server under `FR-SHP-estimated-weight`; zero when item count is zero | Visible to administrators; never supplied by the shopper | Item |

A failed save leaves no visit recorded. A retry of the same submission, whether user-initiated or a duplicate, must not record the same visit twice.

**Related Use Cases:** `UC-IDV-verify-affiliation`, `UC-ADM-view-dashboard`, `UC-ABU-review-alert`
**Assumptions:** Items are counted, not described individually: the shopper gives a count and a category for each item, with no item names or descriptions. Category became required by team decision on 2026-10-16 (previously optional extension 2a). Confirmed 2026-10-02 that the shopper self-reports this (not a volunteer on their behalf), resolving `OI-13`.
**Open Issues:** none beyond `OI-11`, already tracked under `UC-ABU-review-alert`.

---

## Area: Donation (`DON`)

### UC-DON-log-donation: Record items donated at a location

**UC ID and Name:** `UC-DON-log-donation`: Record items donated at a location
**Created By:** Evelyn Tran
**Date Created:** 2026-09-23
**Primary Actor:** Donor
**Secondary Actors:** none
**Trigger:** A donor has dropped off items at a ReFrog location and wants to record the donation.
**Description:** A donor records what they donated, replacing the current QR-code Google Form, so ReFrog can track donation activity by location. A volunteer may also complete this on a donor's behalf.

**Preconditions:** none. Confirmed 2026-10-02 (resolves `OI-4`): donation logging does not require sign-in. Wendy was explicit she's "happy for it to be anybody," including parents dropping items off for a student.

**Postconditions:**

- POST-1. The donation (location, date, item count) is recorded.

**Main Success Scenario:**

1. The donor indicates they want to log a donation.
2. The system asks the donor to select the donation location and enter the number of items donated.
3. The donor enters the information and confirms.
4. The system records the donation.
5. The system confirms the entry to the donor.
6. Use case ends.

**Extensions:**

- **3a. The donor enters an invalid item count (negative, fractional, or non-numeric):**
    - 3a1. The system rejects the entry and asks the donor to correct it.
    - 3a2. Use case resumes at step 2.
- **2a. The donor selects a category for the donation:**
    - 2a1. The system offers a small, fixed set of categories (confirmed 2026-10-02: 5–6 click-box options, e.g., mattress toppers, headboards, large furniture) rather than free text, consistent with the client's condition that categorization must not make donating harder.
    - 2a2. Use case continues at step 3.
- **4a. The entry cannot be saved (for example, a connectivity issue at an outdoor location):**
    - 4a1. The system informs the donor the entry could not be saved and offers to retry.
    - 4a2. Use case resumes at step 3.
- **4b. The donor retries after step 4a, or submits twice in quick succession, and the original entry actually did save:**
    - 4b1. The system recognizes the donation was already recorded and does not create a second entry.
    - 4b2. The system confirms the existing entry. Use case ends.

**Priority:** Medium — same deferred tier as `UC-SHP-log-item-taken`, per `AS-volunteer-first`.
**Frequency of Use:** Every donation drop-off; high volume during event week.
**Business Rules:** `BR-donation-location-recorded`, `BR-donation-count-recorded`, `BR-donation-ease`

**Associated Information:**

| Property name | Data type | Validation rule | Security or access concerns | Glossary reference |
|---|---|---|---|---|
| location | Reference | Required; must reference an active ReFrog location | Visible to administrators | Donation Location |
| item count | Integer | Required; non-negative whole number | Visible to administrators | Item |
| category | Enum, one of a fixed set (e.g., mattress toppers, headboards, large furniture — final list TBD) | Optional | Visible to administrators | Item |

A failed save leaves no donation recorded. A retry of the same submission, whether donor-initiated or a duplicate, must not record the same donation twice.

**Related Use Cases:** `UC-INF-view-locations`, `UC-INF-view-role-guides`, `UC-INF-view-install-guide`, `UC-ADM-view-dashboard`
**Assumptions:** none.
**Open Issues:** none — `OI-4` is resolved. The exact final category list is not yet finalized with the client, but the shape (5–6 fixed options) is confirmed.

---

## Working these with your agent

_[Delegate: drafting the main success scenario once you have the trigger and the goal; proposing extensions you have not thought of, which it is genuinely good at; turning a filled-in use case into a first set of test cases; checking that every `BR-*` you cite exists in [business-rules.md](business-rules.md).]_

_Keep human: whether this is one use case or three, what the priority is, and whether an extension the agent proposed is a real path in your client's business or a generic one it has seen elsewhere. "The system handles concurrent edits" is a real requirement for some projects and invented complexity for others, and only you have met the client._

_The verification that catches the most: read the main success scenario aloud to someone who has not read the document, and stop wherever they ask a question. Every question is a missing step or a missing extension._

_**Checklist for each use case:** Does the name start with a verb? Can the system test every precondition? Does every step alternate actor and system? Is there at least one extension per step that can fail? Does every business rule appear as an identifier only? Could a tester write test cases from this without asking you anything?_
