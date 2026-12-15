# Changelog

All notable changes to this package will be documented in this file.

The format is based on [Keep a Changelog](https://keepachangelog.com/en/1.0.0/),
and this project adheres to [Semantic Versioning](https://semver.org/spec/v2.0.0.html).

## [0.2.1] - 2026-12-16

A failed initialization can be retried. Driver: game-puzzles (PuzzleHub 1.0.0), where a player who
opened the game offline could not buy until the app restarted. Plan:
`docs/plans/2026-12-16-tk-iap-v0.2.1.md`.

### Fixed

- **`InitializeAsync` after `Failed` starts a new attempt** on the same service and gateway. It used
  to await the first, failed attempt again, so the store stayed unavailable for the rest of the run.
  The retry fetches products again, and reconnects only if the failed attempt never connected or the
  connection dropped since; each attempt resets the product-fetch attempts and raises `Initialized`
  or `InitFailed` once. Gateway events are subscribed once, so a purchase after a retry is answered
  once. While `Initializing` or `Initialized`, the call starts nothing new. A retry from inside an
  `InitFailed` handler is refused with an error (the store may still be finishing the failed
  attempt); retry later, e.g. when the app returns to the foreground.
- **`UnityIapGateway.ConnectAsync` can be called again**: the controller is set up and its events
  subscribed on the first call only; a later call connects again.
- The README's advice to retry with a fresh service and a fresh gateway is gone: Unity IAP's
  purchase services are shared, so a second gateway would receive every purchase too.

### Changed

- **Seam contract:** `IStoreGateway.ConnectAsync` may be called again after a failed connection.
  Custom gateways must connect again without subscribing to the store's events a second time.

## [0.2.0] - 2026-12-15

A purchase whose payment is not settled yet now answers the caller. Driver: game-puzzles' store
release (PuzzleHub), whose Shop waits for each purchase to end. Plan:
`docs/plans/2026-12-15-tk-iap-v0.2.0.md`.

### Added

- **`IapService.PurchaseDeferred`** (catalog id, or store id when unknown): raised when the store
  reports a purchase whose payment is not settled yet, Unity IAP's `DeferredOrder` (Google Play's
  pending payments, Apple's Ask to Buy). Nothing is granted, confirmed or reported then; when the
  payment clears, the order arrives through the usual pending → apply → confirm and
  `ProductPurchased` follows at any time, possibly during another purchase or in a later session, so
  correlate by id. Never raised from a purchases fetch: Unity IAP caches a deferred order fetched at
  startup without announcing it. On StoreKit 1 (below iOS 15) a declined Ask to Buy request arrives
  later as `PurchaseFailed`.
- README: `ProductPurchased` may repeat for a transaction the store delivers twice (the items are
  applied once).

### Changed (breaking)

- **Seam: `IStoreGateway` gains `event Action<string> PurchaseDeferred`** (store id). Custom
  gateways must declare it and raise it for an unsettled payment; `UnityIapGateway` raises it from
  `OnPurchaseDeferred`, which it already logged (the log now comes from `IapService`).

### Fixed

- The README said the package ships 47 EditMode tests; it ships 59.

## [0.1.3] - 2026-12-10

Fixes a double grant found by the code review of 2026-12-09. Plan:
`docs/plans/2026-12-10-tk-iap-v0.1.3.md`.

### Fixed

- **A product with several items is applied once.** The handlers ran in order, and the first item
  with no handler or with a handler that threw stopped the application: the items before it were
  already granted, the purchase stayed unconfirmed, and the store's re-delivery granted them again,
  on every launch while a handler stayed missing. Now every item type's handler is checked before
  any runs, so a missing handler grants nothing, and the ledger records how many items an
  unfinished application has applied (under the transaction id for a consumable, under the catalog
  id for a non-consumable, so its purchase resumes even when it comes back through a restore), and
  a re-delivery resumes after them. The record is cleared when the application completes and at most
  100 are kept. A record larger than the product's item list (its items changed in an update) is
  logged and every item applied, since granting again beats never granting.
- **An owned non-consumable bought again is confirmed without being applied again.** A product
  restored through history and then delivered as a pending purchase (a restore, then a purchase of
  the same product) ran its item handlers a second time.
- The README's install pin pointed at 0.1.1.

## [0.1.2] - 2026-07-24

Consumer-feedback patch from the first real game integration (game-shikaku): the integration itself
was clean end-to-end (entitlement chain, pending→apply→confirm, ownership sync), but Unity IAP v5
logged a warning on every purchase because the gateway defined no `OnPurchaseDeferred` callback.

### Fixed

- `UnityIapGateway` now subscribes `StoreController.OnPurchaseDeferred` and logs deferred orders at
  info level (product id included), which silences v5's per-purchase warning
  (`"IPurchaseService.Purchase called without a callback defined for IPurchaseService.OnPurchaseDeferred."`). A
  deferred order (Ask to Buy, slow external payment) is not a failure: the store re-delivers it via
  `OnPurchasePending` once approved, so the existing pending→apply→confirm contract already covers
  the grant — until then the only right action is to inform. A public seam event for deferred
  purchases (e.g. to show "awaiting approval" UI) remains on the roadmap and would be additive.

## [0.1.1] - 2026-07-05

### Changed

- Bumped Unity IAP (`com.unity.purchasing`) to 5.4.0 (v5 gateway API re-verified against the new SDK
  source — no drift; `StoreController.Connect()` still resolves on both success and exhausted-retry
  failure, and `ProcessPendingOrdersOnPurchasesFetched(true)` still re-raises `OnPurchasePending` for
  fetched pending orders with per-session dedupe for Google crash recovery).
- Declared `com.unity.nuget.newtonsoft-json` 3.2.2 explicitly (previously only transitive via
  `com.tk.core`), now that the `IntegrationExamples` sample uses it.
- `IntegrationExamples` `RemoteConfigAmountResolverExample` now parses with Newtonsoft
  (`JsonConvert.DeserializeObject`) instead of `JsonUtility`.

## [0.1.0] - 2026-07-04

### Added

- **Service**: `IapService` facade — store lifecycle (connect → fetch products with retry → fetch
  purchase history), the pending → apply → confirm contract, restore flows (Apple explicit-request /
  Google auto-restore), and idempotency via `AppliedPurchaseLedger`.
- **Catalog**: `IapCatalog` `ScriptableObject` — string-keyed entries (internal id, store id,
  product type, per-platform gating, item list), with editor validation for empty/duplicate ids,
  unsupported subscriptions, and entitlements bundled inside consumables.
- **Entitlements**: persistent boolean grants with a latch-style `Subscribe`/`Unsubscribe` API.
- **Gateway**: `IStoreGateway` seam + `UnityIapGateway`, the default Unity IAP v5-backed
  implementation.
- **Seams**: `IPurchaseReporter` (post-confirmation analytics/backend reporting) and
  `IIapAmountResolver` (read-time item amount overrides, e.g. remote config), both optional via
  `IapOptions`.
- **UI** (`TK.IAP.UI`): `IapPurchaseButton`, `IapButtonContentSetter`, `IapRestoreButton`,
  `HideWhenEntitled` — drop-in purchase/restore buttons and entitlement-aware visibility.
- **Samples**: `IapDemo` (runtime demo catalog + logging item handlers, editor fake-store
  purchases) and `IntegrationExamples` (`IPurchaseReporter`/`IIapAmountResolver` reference
  implementations).
- Package README and this changelog.
