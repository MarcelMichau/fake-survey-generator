# Data handling

Where personal data goes, how long it stays, and how it's removed (GDPR, POPIA). Keep this page true when a module
adds personal data.

## What counts as personal data here

- **Entra object IDs (`oid`)** of users and services. Pseudonymous, but personal data: they identify a person through
  the directory.
- **Business data a module classifies** with `[PersonalData]` (Orders: an order's delivery address).

## Where it goes

| Place | What | Retention | Removal |
| --- | --- | --- | --- |
| Module tables | Business data, including `[PersonalData]` properties | As long as the business needs it | The module's own endpoints or jobs |
| Audit trail (`<module>.AuditEntries`) | `ActorId`, `OnBehalfOfId` (object IDs). Changed `[PersonalData]` properties appear only as `{"property": ..., "changed": true}`, never with values | `Audit:RetentionDays`: dev 90 days, prod 7 years (`audit-retention` job, daily) | `audit-erase` job: [Erasure request](runbooks.md#erasure-request) |
| Telemetry (Application Insights, Log Analytics) | `enduser.id` (object ID) on request and message spans and on their log lines; caller type and client app ID | Dev 30 days, prod 90 days (workspace retention) | Expires; not erased per person |
| Service Bus messages | `initiated-by` (object ID) | Until handled; dead letters until replayed or removed | Handled messages are gone |
| Outbox rows | `InitiatedBy` (object ID) | 7 days after sending (`housekeeping` job, daily) | Expires |
| Idempotency records | The caller's object ID and the stored response | 24 hours (`housekeeping`) | Expires |

## Rules for module code

- Mark personal data properties `[PersonalData]` (`FakeSurveyGenerator.SharedKernel`). The audit trail then records only that they
  changed, and logs redact them when logged with `[LogProperties]` (the service defaults erase every classified value).
- Never log personal data in a message template, and never put it in an exception message, a metric tag, a span
  name, an audit `Reason` or an integration event that doesn't need it. Metric tags come from an allow-list (rule 18).
- Object IDs identify actors in the audit trail and telemetry; use them, not names or email addresses.
