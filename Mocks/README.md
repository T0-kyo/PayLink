# PayLink Mock Billers

Minimal in-memory ASP.NET Core minimal APIs simulating the external billers.
State is lost on restart. All mocks listen on port 8080 inside Docker; host ports are mapped in `docker-compose.yml`.

| Mock | Folder | Protocol | Local port | Docker base URL |
|---|---|---|---|---|
| ElectroCo | `Mocks/ElectroCo` | REST / JSON | 5001 | `http://mock-electroco:8080` |
| AquaCo | `Mocks/AquaCo` | SOAP-style XML over HTTP | 5002 | `http://mock-aquaco:8080` |
| TopUpNet | `Mocks/TopUpNet` | Async REST / JSON + callback | 5003 | `http://mock-topupnet:8080` |
| NetCo | `Mocks/NetCo` | CSV batch | 5004 | `http://mock-netco:8080` |

Local `dotnet run` URLs come from `appsettings.json` `Billers` section; Docker overrides them with `Billers__*` env vars in `docker-compose.yml`.

## ElectroCo (REST / JSON)

- `GET /api/inquiry/{meterNumber}` — random 100–900 ms delay; returns `{ meterNumber, customerName, billAmount: 350.00, dueDate }`.
- `POST /api/pay` — body: `{ meterNumber, amount, reference }`.
  - **`999.99`** — stores **Paid** then delays 12 s. Adapter times out at 10 s → `Unknown`; retry (`PayAsync` with same reference) returns the stored `transactionId` instantly → `Completed` (**Hard Case #2**).
  - **`888.88`** — stores **Failed** then delays 12 s. Retry returns HTTP 400 instantly → `Failed` → `Refunded`.
  - **`777.77`** — never stored; always delays 12 s → every retry returns `Unknown` → after 3 retries `NextRetryAt = null`, payment waits for reconciliation.
  - **any other amount** — stores **Paid**, delay 50–200 ms.
  - Idempotent by `reference` (race-safe `TryAdd`): duplicate returns the stored result (same `transactionId`, or 400 Failed).
- `GET /api/settlement/{date}` — CSV `Reference,MeterNumber,Amount,Status` from stored payments (`Paid`/`Failed`) plus any injected lines.
- `POST /api/settlement/inject` — body: `{ reference, meterNumber, amount, status }`; adds a line to the settlement file (**Hard Case #7** — e.g. `status: "Paid"` for a reference PayLink has as `Failed`).

## AquaCo (SOAP-style XML over HTTP)

- `POST /api/inquiry` — XML `<InquiryRequest><MeterNumber>…</MeterNumber></InquiryRequest>`; 2–4 s random delay; returns XML `<InquiryResponse>` with `<BillAmount>150.00</BillAmount>`.
- `POST /api/pay` — XML `<PaymentRequest><MeterNumber>…</MeterNumber><Amount>…</Amount><Reference>…</Reference></PaymentRequest>`; 2–4 s delay on first call.
  - `amount > 150` → XML `<Status>Failed</Status><ErrorCode>AQUA_99</ErrorCode>` (**Hard Case #3**).
  - otherwise → XML `<Status>Success</Status><ExternalReference>AQUA-{guid}</ExternalReference>`.
  - Idempotent by `<Reference>`: duplicate returns the stored XML instantly (same `ExternalReference` or same failure).
- No settlement endpoint (brief: only ElectroCo sends settlement files).

## TopUpNet (Async REST / JSON)

- `POST /api/pay` — body: `{ phoneNumber, amount, paymentReference, callbackUrl }` → `202 Accepted` with `{ message, externalReference: "TU-xxxxxxxx" }`.
  - After 5 s, POSTs a callback to `callbackUrl` **twice** with the **same `EventId`** (**Hard Case #6**): `{ eventId, paymentReference, externalReference, status: "Success", amount }`.
  - `EventId` and `ExternalReference` are generated once per `paymentReference` and reused on duplicate requests; a duplicate request re-fires the callback with the same `EventId` (covers the "callback lost → retry" path).
- Host callback endpoint: `POST /api/billers/callback` (`BillerIntegration/Endpoints/CallbackEndpoints.cs`), deduplicated by `EventId` through the Host `IdempotencyBehavior`.

## NetCo (CSV batch)

- `POST /api/batch/upload` — CSV text; header skipped; first column is `Reference`; stores each reference as `Success`; duplicate references ignored.
- `GET /api/batch/result/{date}` — CSV `Reference,Status,Message` from stored references.
- No inquiry, no timeout/unknown trigger. Adapter treats 200 as `Completed`; timeout → `Failed`.

## Hard Case coverage

| Hard Case | Mock | Trigger |
|---|---|---|
| #2 ElectroCo 12 s timeout → Unknown → retry | ElectroCo | amount `999.99` |
| #3 AquaCo refuses with error code | AquaCo | amount `> 150` |
| #6 TopUpNet duplicate callback | TopUpNet | every pay request sends callback twice with same `EventId` |
| #7 Settlement lists a payment PayLink has as Failed | ElectroCo | `POST /api/settlement/inject` |
| Retry resolved to Failed | ElectroCo | amount `888.88` |
| Retries exhausted, stays Unknown | ElectroCo | amount `777.77` |
| Biller-side idempotency | ElectroCo / AquaCo / TopUpNet | duplicate `reference` / `PaymentReference` |