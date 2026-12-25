# CollectBills daily delivery review

## Scope and rollout

The existing public HTTP routes, the `CollectBillsJob.RunAsync()` signature, and the six legacy concrete Hangfire job method signatures are retained. The usual flow remains: export the previous billing day, ZIP, upload to NWW/ESB, assign year/month, and confirm after 30 minutes.

- In the production configuration, set `CollectBills:RegisterDailyJob` to `true` to register `_CollectBillsJob` at 17:00 in the server's local time zone. The checked-in default is deliberately `false` because the former `configuration.AddCronjobs()` call was commented out. This flag controls registration, not deletion or stopping of a previously persisted recurring job. Verify the existing Hangfire dashboard before activation.
- `CollectBills:FolderPath` defaults to `AppData\CollectBills`. Set an absolute durable folder with appropriate IIS access; workers must share that folder if multiple hosts process these jobs. ZIP files are deliberately retained for reconciliation; no automatic deletion is introduced.
- `CollectBills:CityCode` defaults to the previous empty value. Set it only after confirming the value required by NWW.
- Confirm the vendor accepts the existing ZIP/TXT UTF-8 BOM, semicolon layout, and newly collision-resistant filename, and compare the export against a previously accepted sample before enabling scheduled delivery.

## Failure handling

A new dispatch uses a deterministic grouping ID for the billing date. Atomic, transaction-owned application locks and existing `Atlas.dbo.CollectBillsDetail` rows claim each stage before side effects. HTTP errors, explicit business rejection, malformed/null responses, and a successful upload without a FileID fail the job instead of silently appearing successful. A blank export is logged as no delivery. The generated filename, remote file ID when known, failure type, and available response code are recorded. No production endpoint was contacted during review.

Automatic retries are intentionally disabled for the new pipeline because a network failure can occur *after* a remote mutation was applied. A prior stage claim blocks repeated work (including manual requeue); it is not proof of remote success. If a stage stops after a remote call or the next-stage enqueue fails, inspect the Atlas group and the company portal before continuing/re-sending manually. Do not delete the audit rows to force a retry. There is no automatic checkpoint-recovery or remote exactly-once protocol without a documented NWW idempotency/status contract. Previously generated random grouping IDs are not retrospectively associated with a billing date; drain old jobs before rollout to prevent overlap.

## SQL review boundaries

The incorrect tag join did not reference the `Tags` table, which could omit the real tag or fan out to all tags. The join now uses `t.Id = bt.TagId`. Counter-state eligibility now uses `EXISTS` rather than a join to avoid duplicate rows when more than one active status mapping matches. Equal tag/log timestamps use ID tie-breakers. The first/last-name expression no longer discards the available name if one name component is NULL. Existing bill selection rules, tariff/amount mapping, regional boundary and hard-coded business codes have otherwise been retained; they need comparison against NWW's documented positional specification, notably the `140000` threshold, expired tags, city code, and low-value/invalid-status exclusions. A successful confirmation records returned counts when present; no claim is made that subsequent NWW processing has completed, and no new status polling is introduced without the vendor's actual status semantics.

## Validation

From the native Windows checkout:

```powershell
.\scripts\test-collect-bills.ps1
.\scripts\test-collect-bills.ps1 -WithDocker
```

The second command starts a disposable SQL Server 2022 container with a random password and an ephemeral loopback port, creates only fixture databases, runs the actual claim/log/export SQL test, then removes that container. It does not read the production appsettings connection strings or invoke ESB. The integration test is explicitly skipped when the test connection environment variable is absent. Docker accessibility and the production Atlas column lengths/permissions must still be verified before rollout.
