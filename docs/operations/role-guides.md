# Loading participation guides

Traces to `UC-INF-view-role-guides`, `docs/design/INF.md`, #171 and `OI-36`.

Apply the INF migrations through the existing deployment migration procedure first. Review
[load-role-guides.sql](load-role-guides.sql) with the event owner. Run it against the configured
SQL Server database using an approved database client supporting SQLCMD variables; supply
`EventId` as the exact GUID of the intended event. Use deployment configuration for the
connection and credentials, never command history or committed files. For a client without
SQLCMD support, bind that GUID in the script's `@EventId` declaration before executing.

The script requires an existing event and inserts only missing roles, in one transaction.
It can load a planned event before activation; only ACTIVE event guides are public. Re-running
it preserves existing content. Check all three rows for that event, then verify each role at
`/participate` when the event is active. Later copy changes require a separately reviewed
database update; this feature adds no content editor or write endpoint.

The owner approved the TCU Sustainability donation/contact source on 2026-12-01 and the
repository policy references listed in INF.md. This is the `OI-36` default, with content
completeness Partial. Obtain the missing operational instructions before claiming complete
coverage of `UC-INF-view-role-guides`; recheck annual donation guidance with the event owner.
