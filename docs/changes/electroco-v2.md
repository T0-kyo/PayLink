# Change request: ElectroCo API v2

**Status:** merged (PR #37, commit `9ee47c7`, 2026-12-18)
**Driver:** ElectroCo moved its API to v2. The changes are a breaking contract change: field names, units and authentication all differ from v1.

## What changed and why

| Area | v1 | v2 | Why |
| :--- | :--- | :--- | :--- |
| Amount units | `amount: 350.25` (pounds, decimal) | `amount_piasters: 35025` (integer) | the biller no longer accepts fractional currency units, so PayLink converts at the boundary and rounds away from zero |
| Request fields | `MeterNumber`, `Amount`, `Reference` | `meter_no`, `amount_piasters`, `reference` | biller's new schema |
| Response fields | `billAmount`, `transactionId` | `amount_piasters`, `transaction_id` | same |
| Authentication | none | `X-Signature`, HMAC-SHA256 of the request payload with a shared secret | v2 requires every call to be signed |
| Signature scope | n/a | `GET` calls sign `"GET:{path}"`, `POST` calls sign the exact JSON body | the biller signs what it receives, so the signature must cover the same bytes |
| Catalog data | biller `ApiVersion = v1` | `v2` | the catalog reports which contract the biller speaks |

## Files changed (all nine)

1. `Backend/Modules/PayLink.BillerIntegration/Infrastructure/Adapters/ElectroCoAdapter.cs` — v2 field names, piaster conversion in both directions, `X-Signature` on inquiry, payment and settlement calls, signing secret from `IOptions<BillerSettings>`.
2. `Backend/Modules/PayLink.BillerIntegration/Configuration/BillerSettings.cs` — adds `ElectroCoSigningSecret`.
3. `Backend/PayLink.Host/appsettings.json` — the development value for that secret.
4. `Backend/Modules/PayLink.BillerCatalog/Infrastructure/Persistence/Configurations/BillerConfiguration.cs` — the seeded ElectroCo biller now carries `ApiVersion = "v2"`.
5. `Backend/PayLink.Host/Migrations/20261218184616_UpdateElectroCoApiVersionToV2.cs` — updates the seeded row for existing databases (no schema change, data only).
6. `Backend/PayLink.Host/Migrations/20261218184616_UpdateElectroCoApiVersionToV2.Designer.cs` — model snapshot for that migration.
7. `Backend/PayLink.Host/Migrations/PayLinkDbContextModelSnapshot.cs` — snapshot updated to match.
8. `Backend/Tests/PayLink.UnitTests/BillerIntegration/ElectroCoAdapterTests.cs` — the adapter tests now assert the v2 payload, the piaster conversion and the signature for all three calls.
9. `Mocks/ElectroCo/Program.cs` — the mock speaks v2, verifies `X-Signature`, and keeps the hard-case triggers:
   - `77777` piasters (= 777.77 EGP): never stored, always delays 12s → every retry times out and stays `Unknown` until reconciliation.
   - `88888` piasters (= 888.88 EGP): stored `Failed`, then delays 12s → retry returns `400 Failed`.
   - `99999` piasters (= 999.99 EGP): stored `Paid`, then delays 12s → retry returns the same `transaction_id` and completes.

## NFR-4 evidence

NFR-4 asks that a biller API version change touch nothing in the core domain modules (Accounts, Payment Processing, Fees, Notifications), and the commit honours it:

* no file under `Modules/PayLink.AccountsWallet`, `Modules/PayLink.PaymentProcessing`, `Modules/PayLink.FeesCommissions` or `Modules/PayLink.Notifications` changed;
* `PayLink.Contracts` did not change either, so no other module had to be recompiled against a new interface;
* the catalog change is seed data, not code: the `Biller` aggregate and its commands are untouched;
* everything else is the integration adapter, its settings, its tests, the host configuration and the mock that stands in for the biller.

The version switch lives entirely at the integration boundary, which is the property the NFR is asking for.

## Follow-ups

* `ElectroCoSigningSecret` currently has a development value in `appsettings.json` and a `[Required]` attribute that never fires because the property has a default. In a real deployment it must come from the environment and the app should fail fast when it is missing.
* The mock reads `ElectroCo:SigningSecret` while the API reads `Billers:ElectroCoSigningSecret`. They default to the same value today, so the demo works, but a deployment that sets only one of them will see every ElectroCo call rejected. Unify the config key (recommended: both read `Billers:ElectroCoSigningSecret`) before deployment.
* A v2 success body that cannot be read (no `transaction_id`, malformed JSON) is treated as `Unknown` rather than `Failed`, so the hold stays and reconciliation decides. That guard is in the adapter and covered by `ElectroCoAdapterTests`.