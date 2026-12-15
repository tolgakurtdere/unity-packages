using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.Purchasing;
using UnityEngine.TestTools;

namespace TK.IAP.Tests
{
    [TestFixture]
    public sealed class IapServiceTests
    {
        // ── Helpers ──

        private static IapCatalog MakeCatalog(params IapCatalog.Entry[] entries)
        {
            var catalog = ScriptableObject.CreateInstance<IapCatalog>();
            catalog.SetEntries(new List<IapCatalog.Entry>(entries));
            return catalog;
        }

        private static IapCatalog.Entry Entry(string id, string storeId, ProductType productType, params IapCatalog.Item[] items)
            => new() { id = id, storeId = storeId, productType = productType, items = new List<IapCatalog.Item>(items) };

        private static IapCatalog.Item Item(string type, int amount = 1, string value = null)
            => new() { type = type, amount = amount, value = value };

        private static IapService NewService(IapCatalog catalog, FakeStoreGateway gateway, FakeSaveSystem save,
            bool isApple, IPurchaseReporter reporter = null, IIapAmountResolver resolver = null,
            int fetchAttempts = 3, TimeSpan? retryDelay = null)
        {
            return new IapService(catalog, save, new IapOptions
            {
                Gateway = gateway,
                Reporter = reporter,
                AmountResolver = resolver,
                ProductFetchAttempts = fetchAttempts,
                ProductFetchRetryDelay = retryDelay ?? TimeSpan.FromSeconds(2),
                IsApplePlatformOverride = isApple
            });
        }

        private sealed class RecordingReporter : IPurchaseReporter
        {
            public readonly List<IapPurchaseInfo> Confirmed = new();
            public readonly List<(string productId, string reason)> Failed = new();
            public Exception ThrowOnConfirmed;

            public void OnPurchaseConfirmed(IapPurchaseInfo info)
            {
                Confirmed.Add(info);
                if (ThrowOnConfirmed != null) throw ThrowOnConfirmed;
            }

            public void OnPurchaseFailed(string productId, string reason) => Failed.Add((productId, reason));
        }

        private sealed class FixedAmountResolver : IIapAmountResolver
        {
            public int Amount;
            public int Resolve(string productId, string itemType, int defaultAmount) => Amount;
        }

        // ── Initialization ──

        [Test]
        public void Initialize_HappyPath_FetchesProductsThenPurchases_StateInitialized()
        {
            var gateway = new FakeStoreGateway();
            var catalog = MakeCatalog(Entry("pack1", "store.pack1", ProductType.Consumable, Item("coins", 300)));
            var svc = NewService(catalog, gateway, new FakeSaveSystem(), isApple: false);

            var initializedRaised = 0;
            var fetchPurchasesCallsAtInitialized = -1;
            svc.Initialized += () =>
            {
                initializedRaised++;
                fetchPurchasesCallsAtInitialized = gateway.FetchPurchasesCalls;
            };

            svc.InitializeAsync().Wait();

            Assert.AreEqual(IapInitState.Initialized, svc.State);
            Assert.AreEqual(1, initializedRaised);
            Assert.AreEqual(1, gateway.FetchProductsCalls);
            Assert.AreEqual(0, fetchPurchasesCallsAtInitialized, "Initialized must fire before the purchases fetch");
            Assert.AreEqual(1, gateway.FetchPurchasesCalls);
        }

        [Test]
        public void Initialize_ConnectFails_StateFailed_InitFailedRaised()
        {
            var gateway = new FakeStoreGateway { FailConnect = true };
            var catalog = MakeCatalog(Entry("pack1", "store.pack1", ProductType.Consumable, Item("coins", 300)));
            var svc = NewService(catalog, gateway, new FakeSaveSystem(), isApple: false);
            var initFailedRaised = 0;
            svc.InitFailed += () => initFailedRaised++;

            LogAssert.Expect(LogType.Error, new Regex("Store connection failed"));
            svc.InitializeAsync().Wait();

            Assert.AreEqual(IapInitState.Failed, svc.State);
            Assert.AreEqual(1, initFailedRaised);
            Assert.AreEqual(0, gateway.FetchProductsCalls);
        }

        [Test]
        public async Task Initialize_ProductFetchFailsTwiceThenSucceeds_Recovers()
        {
            var gateway = new FakeStoreGateway { FailProductFetchTimes = 2 };
            var catalog = MakeCatalog(Entry("pack1", "store.pack1", ProductType.Consumable, Item("coins", 300)));
            var svc = NewService(catalog, gateway, new FakeSaveSystem(), isApple: false,
                fetchAttempts: 3, retryDelay: TimeSpan.Zero);

            await svc.InitializeAsync();
            for (int i = 0; i < 100 && svc.State == IapInitState.Initializing; i++) await Task.Yield();

            Assert.AreEqual(IapInitState.Initialized, svc.State);
            Assert.AreEqual(3, gateway.FetchProductsCalls);
            Assert.AreEqual(1, gateway.FetchPurchasesCalls);
        }

        [Test]
        public async Task Initialize_ProductFetchExhaustsRetries_StateFailed()
        {
            var gateway = new FakeStoreGateway { FailProductFetchTimes = 2 };
            var catalog = MakeCatalog(Entry("pack1", "store.pack1", ProductType.Consumable, Item("coins", 300)));
            var svc = NewService(catalog, gateway, new FakeSaveSystem(), isApple: false,
                fetchAttempts: 2, retryDelay: TimeSpan.Zero);
            var initFailedRaised = 0;
            svc.InitFailed += () => initFailedRaised++;

            await svc.InitializeAsync();
            for (int i = 0; i < 100 && svc.State == IapInitState.Initializing; i++) await Task.Yield();

            Assert.AreEqual(IapInitState.Failed, svc.State);
            Assert.AreEqual(1, initFailedRaised);
            Assert.AreEqual(2, gateway.FetchProductsCalls);
        }

        // ── Pending → apply → confirm ──

        [Test]
        public void Purchase_AppliesItemsViaHandler_ThenConfirms()
        {
            var gateway = new FakeStoreGateway();
            gateway.Products.Add(new StoreProduct("store.pack1", 4.99m, "USD", "$4.99", "Pack 1"));
            var catalog = MakeCatalog(Entry("pack1", "store.pack1", ProductType.Consumable, Item("coins", 300)));
            var reporter = new RecordingReporter();
            var svc = NewService(catalog, gateway, new FakeSaveSystem(), isApple: false, reporter: reporter);

            var handlerCalls = new List<(int amount, IapItemContext context)>();
            svc.RegisterItemHandler("coins", (amount, context) => handlerCalls.Add((amount, context)));
            svc.InitializeAsync().Wait();

            string purchasedId = null;
            svc.ProductPurchased += id => purchasedId = id;

            svc.Purchase("pack1");

            Assert.AreEqual(1, handlerCalls.Count);
            Assert.AreEqual(300, handlerCalls[0].amount);
            Assert.AreEqual("pack1", handlerCalls[0].context.ProductId);
            Assert.AreEqual("coins", handlerCalls[0].context.ItemType);
            Assert.IsFalse(handlerCalls[0].context.IsRestore);
            Assert.AreEqual(1, gateway.ConfirmCalls.Count);
            Assert.AreEqual("pack1", purchasedId);

            Assert.AreEqual(1, reporter.Confirmed.Count);
            var info = reporter.Confirmed[0];
            Assert.AreEqual("pack1", info.ProductId);
            Assert.AreEqual("store.pack1", info.StoreId);
            Assert.AreEqual("tx_1", info.TransactionId);
            Assert.AreEqual(4.99m, info.LocalizedPrice);
            Assert.AreEqual("USD", info.IsoCurrencyCode);
            Assert.IsFalse(info.IsRestore);
        }

        // ── Retrying a failed initialization ──

        [Test]
        public void AFailedConnection_RetriedOnline_ReachesInitialized()
        {
            var gateway = new FakeStoreGateway { FailConnect = true };
            var catalog = MakeCatalog(Entry("pack1", "store.pack1", ProductType.Consumable, Item("coins", 300)));
            var svc = NewService(catalog, gateway, new FakeSaveSystem(), isApple: false);
            var initialized = 0;
            var initFailed = 0;
            svc.Initialized += () => initialized++;
            svc.InitFailed += () => initFailed++;

            LogAssert.Expect(LogType.Error, new Regex("Store connection failed"));
            svc.InitializeAsync().Wait();
            Assert.AreEqual(IapInitState.Failed, svc.State);

            gateway.FailConnect = false;
            svc.InitializeAsync().Wait();

            Assert.AreEqual(IapInitState.Initialized, svc.State);
            Assert.AreEqual(1, initialized);
            Assert.AreEqual(1, initFailed);
            Assert.AreEqual(2, gateway.ConnectCalls);
            Assert.AreEqual(1, gateway.FetchProductsCalls);
            Assert.AreEqual(1, gateway.FetchPurchasesCalls);
        }

        [Test]
        public void ARetryFromInsideInitFailed_IsRefused_AndALaterRetryWorks()
        {
            var gateway = new FakeStoreGateway { FailConnect = true };
            var catalog = MakeCatalog(Entry("pack1", "store.pack1", ProductType.Consumable, Item("coins", 300)));
            var svc = NewService(catalog, gateway, new FakeSaveSystem(), isApple: false);
            var initFailed = 0;
            svc.InitFailed += () =>
            {
                initFailed++;
                svc.InitializeAsync().Wait();
            };

            LogAssert.Expect(LogType.Error, new Regex("Store connection failed"));
            LogAssert.Expect(LogType.Error, new Regex("from inside InitFailed"));
            svc.InitializeAsync().Wait();

            Assert.AreEqual(IapInitState.Failed, svc.State);
            Assert.AreEqual(1, initFailed);
            Assert.AreEqual(1, gateway.ConnectCalls);

            gateway.FailConnect = false;
            svc.InitializeAsync().Wait();
            Assert.AreEqual(IapInitState.Initialized, svc.State);
        }

        [Test]
        public void AFetchThatThrowsOnRetry_EndsTheAttemptFailed()
        {
            var gateway = new FakeStoreGateway { ThrowOnFetchProducts = true };
            var catalog = MakeCatalog(Entry("pack1", "store.pack1", ProductType.Consumable, Item("coins", 300)));
            var svc = NewService(catalog, gateway, new FakeSaveSystem(), isApple: false);
            var initFailed = 0;
            svc.InitFailed += () => initFailed++;

            LogAssert.Expect(LogType.Exception, new Regex("fetch products exploded"));
            svc.InitializeAsync().Wait();
            LogAssert.Expect(LogType.Exception, new Regex("fetch products exploded"));
            svc.InitializeAsync().Wait();

            Assert.AreEqual(IapInitState.Failed, svc.State);
            Assert.AreEqual(2, initFailed);

            gateway.ThrowOnFetchProducts = false;
            svc.InitializeAsync().Wait();
            Assert.AreEqual(IapInitState.Initialized, svc.State);
        }

        [Test]
        public void InitializeAsync_WhileInitializing_StartsNoNewAttempt()
        {
            var gateway = new FakeStoreGateway { FailProductFetchTimes = 1 };
            var catalog = MakeCatalog(Entry("pack1", "store.pack1", ProductType.Consumable, Item("coins", 300)));
            var svc = NewService(catalog, gateway, new FakeSaveSystem(), isApple: false, fetchAttempts: 2,
                retryDelay: TimeSpan.FromSeconds(30));

            LogAssert.Expect(LogType.Warning, new Regex("Products fetch failed"));
            svc.InitializeAsync().Wait();
            Assert.AreEqual(IapInitState.Initializing, svc.State, "the second fetch waits out its delay");

            svc.InitializeAsync().Wait();

            Assert.AreEqual(1, gateway.ConnectCalls);
            Assert.AreEqual(1, gateway.FetchProductsCalls);
        }

        [Test]
        public void AFailedProductFetch_IsRetriedWithoutReconnecting()
        {
            var gateway = new FakeStoreGateway { FailProductFetchTimes = 1 };
            var catalog = MakeCatalog(Entry("pack1", "store.pack1", ProductType.Consumable, Item("coins", 300)));
            var svc = NewService(catalog, gateway, new FakeSaveSystem(), isApple: false, fetchAttempts: 1);

            LogAssert.Expect(LogType.Warning, new Regex("Products fetch failed"));
            svc.InitializeAsync().Wait();
            Assert.AreEqual(IapInitState.Failed, svc.State);

            svc.InitializeAsync().Wait();

            Assert.AreEqual(IapInitState.Initialized, svc.State);
            Assert.AreEqual(1, gateway.ConnectCalls);
            Assert.AreEqual(2, gateway.FetchProductsCalls);
            Assert.AreEqual(1, gateway.FetchPurchasesCalls);
        }

        [Test]
        public void ARetry_GetsAFullSetOfProductFetchAttempts()
        {
            var gateway = new FakeStoreGateway { FailProductFetchTimes = 3 };
            var catalog = MakeCatalog(Entry("pack1", "store.pack1", ProductType.Consumable, Item("coins", 300)));
            var svc = NewService(catalog, gateway, new FakeSaveSystem(), isApple: false, fetchAttempts: 2, retryDelay: TimeSpan.Zero);

            LogAssert.Expect(LogType.Warning, new Regex("Products fetch failed"));
            LogAssert.Expect(LogType.Warning, new Regex("Products fetch failed"));
            svc.InitializeAsync().Wait();
            Assert.AreEqual(IapInitState.Failed, svc.State);

            LogAssert.Expect(LogType.Warning, new Regex("Products fetch failed"));
            svc.InitializeAsync().Wait();

            Assert.AreEqual(IapInitState.Initialized, svc.State);
            Assert.AreEqual(4, gateway.FetchProductsCalls);
        }

        [Test]
        public void AConnectionDropAfterAFailedFetch_ReconnectsOnRetry()
        {
            var gateway = new FakeStoreGateway { FailProductFetchTimes = 1 };
            var catalog = MakeCatalog(Entry("pack1", "store.pack1", ProductType.Consumable, Item("coins", 300)));
            var svc = NewService(catalog, gateway, new FakeSaveSystem(), isApple: false, fetchAttempts: 1);

            LogAssert.Expect(LogType.Warning, new Regex("Products fetch failed"));
            svc.InitializeAsync().Wait();
            gateway.DeliverConnectionFailed();

            svc.InitializeAsync().Wait();

            Assert.AreEqual(IapInitState.Initialized, svc.State);
            Assert.AreEqual(2, gateway.ConnectCalls);
        }

        [Test]
        public void APurchaseAfterARetry_IsGrantedAndConfirmedOnce()
        {
            var gateway = new FakeStoreGateway { FailConnect = true };
            var catalog = MakeCatalog(Entry("pack1", "store.pack1", ProductType.Consumable, Item("coins", 300)));
            var svc = NewService(catalog, gateway, new FakeSaveSystem(), isApple: false);
            var granted = new List<int>();
            svc.RegisterItemHandler("coins", (amount, _) => granted.Add(amount));

            LogAssert.Expect(LogType.Error, new Regex("Store connection failed"));
            svc.InitializeAsync().Wait();
            gateway.FailConnect = false;
            svc.InitializeAsync().Wait();

            var purchased = new List<string>();
            svc.ProductPurchased += id => purchased.Add(id);
            svc.Purchase("pack1");

            CollectionAssert.AreEqual(new[] { 300 }, granted);
            Assert.AreEqual(1, gateway.ConfirmCalls.Count);
            CollectionAssert.AreEqual(new[] { "pack1" }, purchased);
        }

        [Test]
        public void InitializeAsync_WhenInitialized_StartsNoNewAttempt()
        {
            var gateway = new FakeStoreGateway();
            var catalog = MakeCatalog(Entry("pack1", "store.pack1", ProductType.Consumable, Item("coins", 300)));
            var svc = NewService(catalog, gateway, new FakeSaveSystem(), isApple: false);
            var initialized = 0;
            svc.Initialized += () => initialized++;

            svc.InitializeAsync().Wait();
            svc.InitializeAsync().Wait();

            Assert.AreEqual(1, initialized);
            Assert.AreEqual(1, gateway.ConnectCalls);
            Assert.AreEqual(1, gateway.FetchProductsCalls);
        }

        [Test]
        public void ADeferredPurchase_RaisesPurchaseDeferred_AndGrantsNothing()
        {
            var gateway = new FakeStoreGateway { AutoDeliverPendingOnPurchase = false };
            var catalog = MakeCatalog(Entry("pack1", "store.pack1", ProductType.Consumable, Item("coins", 300)));
            var reporter = new RecordingReporter();
            var svc = NewService(catalog, gateway, new FakeSaveSystem(), isApple: false, reporter: reporter);
            var handlerCalls = 0;
            svc.RegisterItemHandler("coins", (_, _) => handlerCalls++);
            svc.InitializeAsync().Wait();

            var deferred = new List<string>();
            var purchased = new List<string>();
            var failed = new List<string>();
            svc.PurchaseDeferred += id => deferred.Add(id);
            svc.ProductPurchased += id => purchased.Add(id);
            svc.PurchaseFailed += (id, _) => failed.Add(id);

            svc.Purchase("pack1");
            gateway.DeliverDeferred("store.pack1");

            CollectionAssert.AreEqual(new[] { "pack1" }, deferred);
            Assert.AreEqual(0, handlerCalls);
            Assert.AreEqual(0, gateway.ConfirmCalls.Count);
            CollectionAssert.IsEmpty(purchased);
            CollectionAssert.IsEmpty(failed);
            CollectionAssert.IsEmpty(reporter.Confirmed);
            CollectionAssert.IsEmpty(reporter.Failed);
        }

        [Test]
        public void ADeferredPurchaseOfAnUnknownProduct_RaisesTheStoreId()
        {
            var gateway = new FakeStoreGateway();
            var catalog = MakeCatalog(Entry("pack1", "store.pack1", ProductType.Consumable, Item("coins", 300)));
            var svc = NewService(catalog, gateway, new FakeSaveSystem(), isApple: false);
            svc.InitializeAsync().Wait();

            var deferred = new List<string>();
            svc.PurchaseDeferred += id => deferred.Add(id);

            gateway.DeliverDeferred("store.other");

            CollectionAssert.AreEqual(new[] { "store.other" }, deferred);
        }

        [Test]
        public void ADeferredPurchase_ThatClearsLater_IsAppliedAndConfirmedOnce()
        {
            var gateway = new FakeStoreGateway { AutoDeliverPendingOnPurchase = false };
            var catalog = MakeCatalog(Entry("pack1", "store.pack1", ProductType.Consumable, Item("coins", 300)));
            var svc = NewService(catalog, gateway, new FakeSaveSystem(), isApple: false);
            var granted = new List<int>();
            svc.RegisterItemHandler("coins", (amount, _) => granted.Add(amount));
            svc.InitializeAsync().Wait();

            var purchased = new List<string>();
            svc.ProductPurchased += id => purchased.Add(id);

            svc.Purchase("pack1");
            gateway.DeliverDeferred("store.pack1");
            gateway.DeliverPending("store.pack1");

            CollectionAssert.AreEqual(new[] { 300 }, granted);
            Assert.AreEqual(1, gateway.ConfirmCalls.Count);
            CollectionAssert.AreEqual(new[] { "pack1" }, purchased);
        }

        [Test]
        public void Purchase_HandlerMissing_DoesNotConfirm_StaysPending()
        {
            var gateway = new FakeStoreGateway();
            var catalog = MakeCatalog(Entry("pack1", "store.pack1", ProductType.Consumable, Item("coins", 300)));
            var svc = NewService(catalog, gateway, new FakeSaveSystem(), isApple: false);
            svc.InitializeAsync().Wait();

            var purchasedRaised = false;
            svc.ProductPurchased += _ => purchasedRaised = true;

            LogAssert.Expect(LogType.Error, new Regex("No handler for item type 'coins'"));
            svc.Purchase("pack1");

            Assert.AreEqual(0, gateway.ConfirmCalls.Count, "purchase must never be confirmed when applying failed");
            Assert.IsFalse(purchasedRaised);
        }

        [Test]
        public void Purchase_HandlerThrows_DoesNotConfirm()
        {
            var gateway = new FakeStoreGateway();
            var catalog = MakeCatalog(Entry("pack1", "store.pack1", ProductType.Consumable, Item("coins", 300)));
            var svc = NewService(catalog, gateway, new FakeSaveSystem(), isApple: false);
            svc.RegisterItemHandler("coins", (_, _) => throw new InvalidOperationException("handler boom"));
            svc.InitializeAsync().Wait();

            var purchasedRaised = false;
            svc.ProductPurchased += _ => purchasedRaised = true;

            LogAssert.Expect(LogType.Exception, new Regex("handler boom"));
            svc.Purchase("pack1");

            Assert.AreEqual(0, gateway.ConfirmCalls.Count, "purchase must never be confirmed when the handler threw");
            Assert.IsFalse(purchasedRaised);
        }

        // ── A product with more than one item (0.1.3): each item is applied once ──

        private static IapCatalog CoinsAndGems(ProductType type = ProductType.Consumable)
            => MakeCatalog(Entry("bundle", "store.bundle", type, Item("coins", 1000), Item("gems", 50)));

        [Test]
        public void Purchase_ALaterItemHasNoHandler_NoItemIsApplied()
        {
            var gateway = new FakeStoreGateway();
            var svc = NewService(CoinsAndGems(), gateway, new FakeSaveSystem(), isApple: false);
            var coins = 0;
            svc.RegisterItemHandler("coins", (_, _) => coins++);
            svc.InitializeAsync().Wait();

            LogAssert.Expect(LogType.Error, new Regex("No handler for item type 'gems'"));
            gateway.DeliverPending("store.bundle", "tx_a");

            Assert.AreEqual(0, coins, "an item before the unhandled one must not be granted");
            Assert.AreEqual(0, gateway.ConfirmCalls.Count);
        }

        [Test]
        public void Redelivery_AfterALaterItemThrew_ResumesAfterTheAppliedItems()
        {
            var gateway = new FakeStoreGateway();
            var svc = NewService(CoinsAndGems(), gateway, new FakeSaveSystem(), isApple: false);
            var coins = 0;
            var gemsAttempts = 0;
            svc.RegisterItemHandler("coins", (_, _) => coins++);
            svc.RegisterItemHandler("gems", (_, _) =>
            {
                if (++gemsAttempts == 1) throw new InvalidOperationException("gems boom");
            });
            svc.InitializeAsync().Wait();

            LogAssert.Expect(LogType.Exception, new Regex("gems boom"));
            gateway.DeliverPending("store.bundle", "tx_a");
            Assert.AreEqual(0, gateway.ConfirmCalls.Count, "sanity: the failed application stays unconfirmed");

            gateway.DeliverPending("store.bundle", "tx_a");

            Assert.AreEqual(1, coins, "the re-delivery must not grant the coins again");
            Assert.AreEqual(2, gemsAttempts);
            Assert.AreEqual(1, gateway.ConfirmCalls.Count);
        }

        [Test]
        public void ANewSession_AfterALaterItemThrew_ResumesAfterTheAppliedItems()
        {
            var save = new FakeSaveSystem();
            var gateway1 = new FakeStoreGateway();
            var svc1 = NewService(CoinsAndGems(), gateway1, save, isApple: false);
            var coins = 0;
            svc1.RegisterItemHandler("coins", (_, _) => coins++);
            svc1.RegisterItemHandler("gems", (_, _) => throw new InvalidOperationException("gems boom"));
            svc1.InitializeAsync().Wait();
            LogAssert.Expect(LogType.Exception, new Regex("gems boom"));
            gateway1.DeliverPending("store.bundle", "tx_a");

            var gateway2 = new FakeStoreGateway();
            gateway2.PendingHistory.Add(new PendingPurchase("store.bundle", "tx_a"));
            var svc2 = NewService(CoinsAndGems(), gateway2, save, isApple: false);
            var gems = 0;
            svc2.RegisterItemHandler("coins", (_, _) => coins++);
            svc2.RegisterItemHandler("gems", (_, _) => gems++);
            svc2.InitializeAsync().Wait();

            Assert.AreEqual(1, coins, "the next session must not grant the coins again");
            Assert.AreEqual(1, gems);
            Assert.AreEqual(1, gateway2.ConfirmCalls.Count);
        }

        [Test]
        public void History_AfterALaterItemThrew_ResumesAfterTheAppliedItems()
        {
            var save = new FakeSaveSystem();
            var catalog = MakeCatalog(Entry("vip", "store.vip", ProductType.NonConsumable, Item("frame", 1), Item("badge", 1)));
            var gateway1 = new FakeStoreGateway();
            gateway1.PurchaseHistory.Add(new ConfirmedPurchase("store.vip", "tx_hist"));
            var svc1 = NewService(catalog, gateway1, save, isApple: false);
            var frames = 0;
            svc1.RegisterItemHandler("frame", (_, _) => frames++);
            svc1.RegisterItemHandler("badge", (_, _) => throw new InvalidOperationException("badge boom"));
            LogAssert.Expect(LogType.Exception, new Regex("badge boom"));
            svc1.InitializeAsync().Wait();
            Assert.IsFalse(svc1.OwnsNonConsumable("vip"), "sanity: the failed application is not owned");

            var gateway2 = new FakeStoreGateway();
            gateway2.PurchaseHistory.Add(new ConfirmedPurchase("store.vip", "tx_hist"));
            var svc2 = NewService(catalog, gateway2, save, isApple: false);
            var badges = 0;
            svc2.RegisterItemHandler("frame", (_, _) => frames++);
            svc2.RegisterItemHandler("badge", (_, _) => badges++);
            svc2.InitializeAsync().Wait();

            Assert.AreEqual(1, frames, "the restore must not grant the frame again");
            Assert.AreEqual(1, badges);
            Assert.IsTrue(svc2.OwnsNonConsumable("vip"));
            CollectionAssert.IsEmpty(save.Load(ItemProgressKey, new List<string>()), "the completed restore leaves no record");
        }

        [Test]
        public void AThreeItemProduct_ResumesFromTheLatestRecord()
        {
            var gateway = new FakeStoreGateway();
            var catalog = MakeCatalog(Entry("trio", "store.trio", ProductType.Consumable, Item("coins", 1), Item("gems", 1), Item("keys", 1)));
            var svc = NewService(catalog, gateway, new FakeSaveSystem(), isApple: false);
            var calls = new List<string>();
            var gemsAttempts = 0;
            var keysAttempts = 0;
            svc.RegisterItemHandler("coins", (_, _) => calls.Add("coins"));
            svc.RegisterItemHandler("gems", (_, _) =>
            {
                if (++gemsAttempts == 1) throw new InvalidOperationException("gems boom");
                calls.Add("gems");
            });
            svc.RegisterItemHandler("keys", (_, _) =>
            {
                if (++keysAttempts == 1) throw new InvalidOperationException("keys boom");
                calls.Add("keys");
            });
            svc.InitializeAsync().Wait();
            LogAssert.Expect(LogType.Exception, new Regex("gems boom"));
            LogAssert.Expect(LogType.Exception, new Regex("keys boom"));

            gateway.DeliverPending("store.trio", "tx_a");   // coins, then gems throws
            gateway.DeliverPending("store.trio", "tx_a");   // gems, then keys throws
            gateway.DeliverPending("store.trio", "tx_a");   // keys

            CollectionAssert.AreEqual(new[] { "coins", "gems", "keys" }, calls);
            Assert.AreEqual(1, gateway.ConfirmCalls.Count);
        }

        [Test]
        public void ANonConsumable_ThatChangesPath_ResumesAfterTheAppliedItems()
        {
            var save = new FakeSaveSystem();
            var catalog = MakeCatalog(Entry("vip", "store.vip", ProductType.NonConsumable, Item("frame", 1), Item("badge", 1)));
            var gateway1 = new FakeStoreGateway();
            var svc1 = NewService(catalog, gateway1, save, isApple: false);
            var frames = 0;
            svc1.RegisterItemHandler("frame", (_, _) => frames++);
            svc1.RegisterItemHandler("badge", (_, _) => throw new InvalidOperationException("badge boom"));
            svc1.InitializeAsync().Wait();
            LogAssert.Expect(LogType.Exception, new Regex("badge boom"));
            gateway1.DeliverPending("store.vip", "tx_a");   // Bought: frame granted, badge threw.

            // Completed elsewhere, the order comes back as history, not as a pending purchase, and with an id of
            // its own (as StoreKit 1 gives a restored transaction).
            var gateway2 = new FakeStoreGateway();
            gateway2.PurchaseHistory.Add(new ConfirmedPurchase("store.vip", "tx_restored"));
            var svc2 = NewService(catalog, gateway2, save, isApple: false);
            var badges = 0;
            svc2.RegisterItemHandler("frame", (_, _) => frames++);
            svc2.RegisterItemHandler("badge", (_, _) => badges++);
            svc2.InitializeAsync().Wait();

            Assert.AreEqual(1, frames, "the restore must not grant the frame the purchase already granted");
            Assert.AreEqual(1, badges);
            Assert.IsTrue(svc2.OwnsNonConsumable("vip"));
        }

        [Test]
        public void AnOwnedNonConsumable_DeliveredAsPending_IsConfirmedWithoutApplyingAgain()
        {
            var save = new FakeSaveSystem();
            var catalog = MakeCatalog(Entry("vip", "store.vip", ProductType.NonConsumable, Item("frame", 1)));
            var gateway1 = new FakeStoreGateway();
            gateway1.PurchaseHistory.Add(new ConfirmedPurchase("store.vip", "tx_old"));
            var svc1 = NewService(catalog, gateway1, save, isApple: false);
            var frames = 0;
            svc1.RegisterItemHandler("frame", (_, _) => frames++);
            svc1.InitializeAsync().Wait();
            Assert.AreEqual(1, frames, "sanity: restored once");

            var gateway2 = new FakeStoreGateway();
            gateway2.PendingHistory.Add(new PendingPurchase("store.vip", "tx_new"));
            var svc2 = NewService(catalog, gateway2, save, isApple: false);
            svc2.RegisterItemHandler("frame", (_, _) => frames++);
            svc2.InitializeAsync().Wait();

            Assert.AreEqual(1, frames, "an owned non-consumable must not be applied again");
            Assert.AreEqual(1, gateway2.ConfirmCalls.Count, "but its order is still confirmed");
        }

        [Test]
        public void ARecordLargerThanTheProduct_AppliesEveryItemOnce()
        {
            // The product's items changed between sessions: the record no longer fits, so nothing is skipped.
            var save = new FakeSaveSystem();
            save.Save(ItemProgressKey, new List<string> { "5:tx:tx_a" });
            var gateway = new FakeStoreGateway();
            var svc = NewService(CoinsAndGems(), gateway, save, isApple: false);
            var coins = 0;
            var gems = 0;
            svc.RegisterItemHandler("coins", (_, _) => coins++);
            svc.RegisterItemHandler("gems", (_, _) => gems++);
            svc.InitializeAsync().Wait();

            LogAssert.Expect(LogType.Error, new Regex("record says 5 items were applied"));
            gateway.DeliverPending("store.bundle", "tx_a");

            Assert.AreEqual(1, coins);
            Assert.AreEqual(1, gems);
            Assert.AreEqual(1, gateway.ConfirmCalls.Count);
        }

        [Test]
        public void ARecordOfEveryItem_IsConfirmedWithoutApplyingAgain()
        {
            // A crash after the last item was recorded, before the transaction was: every item is already granted.
            var save = new FakeSaveSystem();
            save.Save(ItemProgressKey, new List<string> { "2:tx:tx_a" });
            var gateway = new FakeStoreGateway();
            var svc = NewService(CoinsAndGems(), gateway, save, isApple: false);
            var granted = 0;
            svc.RegisterItemHandler("coins", (_, _) => granted++);
            svc.RegisterItemHandler("gems", (_, _) => granted++);
            svc.InitializeAsync().Wait();

            gateway.DeliverPending("store.bundle", "tx_a");

            Assert.AreEqual(0, granted);
            Assert.AreEqual(1, gateway.ConfirmCalls.Count);
        }

        [Test]
        public void MalformedRecords_AreSkipped()
        {
            var save = new FakeSaveSystem();
            save.Save(ItemProgressKey, new List<string> { null, "", ":", "x:tx:tx_c", "-1:tx:tx_d", "1:", "no separator", "1:tx:tx_b" });
            var gateway = new FakeStoreGateway();
            IapService svc = null;
            Assert.DoesNotThrow(() => svc = NewService(CoinsAndGems(), gateway, save, isApple: false));
            var coins = 0;
            var gems = 0;
            svc.RegisterItemHandler("coins", (_, _) => coins++);
            svc.RegisterItemHandler("gems", (_, _) => gems++);
            svc.InitializeAsync().Wait();

            gateway.DeliverPending("store.bundle", "tx_b");
            Assert.AreEqual(0, coins, "the valid record still resumes");
            Assert.AreEqual(1, gems);

            gateway.DeliverPending("store.bundle", "tx_c");
            gateway.DeliverPending("store.bundle", "tx_d");
            Assert.AreEqual(2, coins, "a malformed record is no record: every item is applied");
            Assert.AreEqual(3, gems);
            Assert.AreEqual(3, gateway.ConfirmCalls.Count);
        }

        [Test]
        public void AnotherTransaction_OfTheSameProduct_AppliesEveryItem()
        {
            var gateway = new FakeStoreGateway();
            var svc = NewService(CoinsAndGems(), gateway, new FakeSaveSystem(), isApple: false);
            var coins = 0;
            var gemsAttempts = 0;
            svc.RegisterItemHandler("coins", (_, _) => coins++);
            svc.RegisterItemHandler("gems", (_, _) =>
            {
                if (++gemsAttempts == 1) throw new InvalidOperationException("gems boom");
            });
            svc.InitializeAsync().Wait();
            LogAssert.Expect(LogType.Exception, new Regex("gems boom"));
            gateway.DeliverPending("store.bundle", "tx_a");

            gateway.DeliverPending("store.bundle", "tx_b");

            Assert.AreEqual(2, coins, "tx_b is a purchase of its own and gets its coins");
            Assert.AreEqual(1, gateway.ConfirmCalls.Count);
            Assert.AreEqual("tx_b", gateway.ConfirmCalls[0].TransactionId);
        }

        [Test]
        public void TwoPurchasesWithNoTransactionId_EachApplyEveryItem()
        {
            var gateway = new FakeStoreGateway();
            var svc = NewService(CoinsAndGems(), gateway, new FakeSaveSystem(), isApple: false);
            var coins = 0;
            var gemsAttempts = 0;
            svc.RegisterItemHandler("coins", (_, _) => coins++);
            svc.RegisterItemHandler("gems", (_, _) =>
            {
                if (++gemsAttempts == 1) throw new InvalidOperationException("gems boom");
            });
            svc.InitializeAsync().Wait();
            LogAssert.Expect(LogType.Exception, new Regex("gems boom"));
            gateway.DeliverPending("store.bundle", "");

            gateway.DeliverPending("store.bundle", "");

            Assert.AreEqual(2, coins, "with no id to tell them apart, the second purchase gets its coins");
        }

        [Test]
        public void AProductWithANullItem_IsLoggedAndLeftUnconfirmed()
        {
            var gateway = new FakeStoreGateway();
            var catalog = MakeCatalog(Entry("broken", "store.broken", ProductType.Consumable, Item("coins", 1), null));
            var svc = NewService(catalog, gateway, new FakeSaveSystem(), isApple: false);
            svc.RegisterItemHandler("coins", (_, _) => { });
            svc.InitializeAsync().Wait();

            LogAssert.Expect(LogType.Exception, new Regex("NullReferenceException"));
            Assert.DoesNotThrow(() => gateway.DeliverPending("store.broken", "tx_a"));

            Assert.AreEqual(0, gateway.ConfirmCalls.Count);
        }

        // The ledger's save key for unfinished applications, read here to check what is kept.
        private const string ItemProgressKey = "tk_iap_item_progress";

        [Test]
        public void ACompletedApplication_LeavesNoRecord()
        {
            var save = new FakeSaveSystem();
            var gateway = new FakeStoreGateway();
            var svc = NewService(CoinsAndGems(), gateway, save, isApple: false);
            var gemsAttempts = 0;
            svc.RegisterItemHandler("coins", (_, _) => { });
            svc.RegisterItemHandler("gems", (_, _) =>
            {
                if (++gemsAttempts == 1) throw new InvalidOperationException("gems boom");
            });
            svc.InitializeAsync().Wait();
            LogAssert.Expect(LogType.Exception, new Regex("gems boom"));
            gateway.DeliverPending("store.bundle", "tx_a");
            Assert.AreEqual(1, save.Load(ItemProgressKey, new List<string>()).Count, "sanity: the unfinished application is recorded");

            gateway.DeliverPending("store.bundle", "tx_a");

            CollectionAssert.IsEmpty(save.Load(ItemProgressKey, new List<string>()));
        }

        [Test]
        public void TheRecords_KeepTheLatest100()
        {
            var save = new FakeSaveSystem();
            var gateway = new FakeStoreGateway();
            var svc = NewService(CoinsAndGems(), gateway, save, isApple: false);
            var coins = 0;
            var throwGems = true;
            svc.RegisterItemHandler("coins", (_, _) => coins++);
            svc.RegisterItemHandler("gems", (_, _) =>
            {
                if (throwGems) throw new InvalidOperationException("gems boom");
            });
            svc.InitializeAsync().Wait();
            LogAssert.ignoreFailingMessages = true;
            try
            {
                for (var i = 0; i <= 100; i++) gateway.DeliverPending("store.bundle", $"tx_{i}");
            }
            finally
            {
                LogAssert.ignoreFailingMessages = false;
            }

            Assert.AreEqual(100, save.Load(ItemProgressKey, new List<string>()).Count);

            throwGems = false;
            gateway.DeliverPending("store.bundle", "tx_0");
            Assert.AreEqual(101 + 1, coins, "the oldest record was dropped, so tx_0 starts over");

            gateway.DeliverPending("store.bundle", "tx_100");
            Assert.AreEqual(101 + 1, coins, "the newest record was kept, so tx_100 resumes");
        }

        [Test]
        public void PendingRedelivery_AfterApplyButBeforeConfirmCrash_ConfirmsWithoutReapplying()
        {
            var gateway = new FakeStoreGateway();
            var catalog = MakeCatalog(Entry("pack1", "store.pack1", ProductType.Consumable, Item("coins", 300)));
            var reporter = new RecordingReporter();
            var svc = NewService(catalog, gateway, new FakeSaveSystem(), isApple: false, reporter: reporter);
            var handlerCalls = 0;
            svc.RegisterItemHandler("coins", (_, _) => handlerCalls++);
            svc.InitializeAsync().Wait();

            gateway.DeliverPending("store.pack1", "tx_fixed");

            Assert.AreEqual(1, handlerCalls);
            Assert.AreEqual(1, gateway.ConfirmCalls.Count);

            // Store re-delivers the same transaction (crash after apply, before the confirm reached the store).
            gateway.DeliverPending("store.pack1", "tx_fixed");

            Assert.AreEqual(1, handlerCalls, "re-delivered transaction must not re-apply items");
            Assert.AreEqual(2, gateway.ConfirmCalls.Count, "re-delivered transaction must still be confirmed");

            // Documented at-least-once contract: the reporter (and thus any analytics/receipt
            // backend) sees OnPurchaseConfirmed once per store redelivery, same TransactionId both times.
            Assert.AreEqual(2, reporter.Confirmed.Count, "reporter must be notified on every confirm, including redeliveries");
            Assert.AreEqual("tx_fixed", reporter.Confirmed[0].TransactionId);
            Assert.AreEqual("tx_fixed", reporter.Confirmed[1].TransactionId);
        }

        [Test]
        public void PendingFromPreviousSession_DeliveredViaFetch_AppliedOnceAndConfirmed()
        {
            var save = new FakeSaveSystem();
            var gateway = new FakeStoreGateway();
            gateway.PendingHistory.Add(new PendingPurchase("store.pack1", "tx_prev_1"));
            var catalog = MakeCatalog(Entry("pack1", "store.pack1", ProductType.Consumable, Item("coins", 300)));
            var svc = NewService(catalog, gateway, save, isApple: false);
            var handlerCalls = new List<int>();
            svc.RegisterItemHandler("coins", (amount, _) => handlerCalls.Add(amount));
            string purchasedId = null;
            svc.ProductPurchased += id => purchasedId = id;

            svc.InitializeAsync().Wait();

            Assert.AreEqual(1, handlerCalls.Count,
                "a pending order fetched via FetchPurchases (Google crash-redelivery) must reach the item handler exactly once");
            Assert.AreEqual(300, handlerCalls[0]);
            Assert.AreEqual(1, gateway.ConfirmCalls.Count);
            Assert.AreEqual("tx_prev_1", gateway.ConfirmCalls[0].TransactionId);
            Assert.AreEqual("pack1", purchasedId);
        }

        [Test]
        public void LedgerMarkedPendingFromPreviousSession_ConfirmOnlyNoReapply()
        {
            var save = new FakeSaveSystem();
            var catalog = MakeCatalog(Entry("pack1", "store.pack1", ProductType.Consumable, Item("coins", 300)));

            // Session 1: fully applies + would-confirm tx_prev_2, but the confirm never reaches the
            // store (simulates a crash between apply and confirm reaching Google's servers).
            var gateway1 = new FakeStoreGateway { AutoDeliverPendingOnPurchase = false };
            var svc1 = NewService(catalog, gateway1, save, isApple: false);
            var handlerCalls1 = 0;
            svc1.RegisterItemHandler("coins", (_, _) => handlerCalls1++);
            svc1.InitializeAsync().Wait();
            svc1.Purchase("pack1");
            gateway1.DeliverPending("store.pack1", "tx_prev_2");
            Assert.AreEqual(1, handlerCalls1, "sanity: session 1 must have applied the purchase");

            // Session 2: fresh service + fresh gateway over the SAME save; the store re-delivers the
            // same transaction (Google crash recovery) via a fetched pending order.
            var gateway2 = new FakeStoreGateway();
            gateway2.PendingHistory.Add(new PendingPurchase("store.pack1", "tx_prev_2"));
            var svc2 = NewService(catalog, gateway2, save, isApple: false);
            var handlerCalls2 = 0;
            svc2.RegisterItemHandler("coins", (_, _) => handlerCalls2++);

            svc2.InitializeAsync().Wait();

            Assert.AreEqual(0, handlerCalls2, "already-applied transaction must not re-invoke the item handler");
            Assert.AreEqual(1, gateway2.ConfirmCalls.Count, "the ledger-known transaction must still be confirmed to the store");
            Assert.AreEqual("tx_prev_2", gateway2.ConfirmCalls[0].TransactionId);
        }

        [Test]
        public void History_ConsumableInHistory_IsSkipped()
        {
            var gateway = new FakeStoreGateway();
            gateway.PurchaseHistory.Add(new ConfirmedPurchase("store.pack1", "tx_hist_c"));
            var catalog = MakeCatalog(Entry("pack1", "store.pack1", ProductType.Consumable, Item("coins", 300)));
            var svc = NewService(catalog, gateway, new FakeSaveSystem(), isApple: false);
            var handlerCalls = 0;
            svc.RegisterItemHandler("coins", (_, _) => handlerCalls++);

            svc.InitializeAsync().Wait();

            Assert.AreEqual(0, handlerCalls, "confirmed consumables in history must never be auto-applied");
            Assert.IsFalse(svc.Entitlements.Has("pack1"));
            Assert.AreEqual(0, gateway.ConfirmCalls.Count, "history processing must not call Confirm for consumables");
        }

        // ── Non-consumables + entitlements ──

        [Test]
        public void NonConsumablePurchase_GrantsEntitlementByCatalogId()
        {
            var gateway = new FakeStoreGateway();
            var catalog = MakeCatalog(Entry("remove_ads", "store.remove_ads", ProductType.NonConsumable));
            var svc = NewService(catalog, gateway, new FakeSaveSystem(), isApple: false);
            svc.InitializeAsync().Wait();

            svc.Purchase("remove_ads");

            Assert.IsTrue(svc.Entitlements.Has("remove_ads"));
            Assert.IsTrue(svc.OwnsNonConsumable("remove_ads"));
            Assert.AreEqual(1, gateway.ConfirmCalls.Count);
        }

        [Test]
        public void EntitlementItem_InConsumableBundle_GrantsKey()
        {
            var gateway = new FakeStoreGateway();
            var catalog = MakeCatalog(Entry("pack10", "store.pack10", ProductType.Consumable,
                Item("coins", 300), Item(IapService.EntitlementItemType, 1, "remove_ads")));
            var svc = NewService(catalog, gateway, new FakeSaveSystem(), isApple: false);
            var coinsGranted = 0;
            svc.RegisterItemHandler("coins", (amount, _) => coinsGranted += amount);
            svc.InitializeAsync().Wait();

            svc.Purchase("pack10");

            Assert.AreEqual(300, coinsGranted);
            Assert.IsTrue(svc.Entitlements.Has("remove_ads"));
            Assert.AreEqual(1, gateway.ConfirmCalls.Count);
        }

        // ── History / restore ──

        [Test]
        public void History_OnGoogle_AutoAppliesUnownedNonConsumables_Once()
        {
            var save = new FakeSaveSystem();
            var catalog = MakeCatalog(Entry("remove_ads", "store.remove_ads", ProductType.NonConsumable, Item("premium", 1)));

            var gateway1 = new FakeStoreGateway();
            gateway1.PurchaseHistory.Add(new ConfirmedPurchase("store.remove_ads", "tx_hist_1"));
            var svc1 = NewService(catalog, gateway1, save, isApple: false);
            var contexts1 = new List<IapItemContext>();
            svc1.RegisterItemHandler("premium", (_, context) => contexts1.Add(context));

            svc1.InitializeAsync().Wait();

            Assert.AreEqual(1, contexts1.Count);
            Assert.IsTrue(contexts1[0].IsRestore);
            Assert.IsTrue(svc1.Entitlements.Has("remove_ads"));
            Assert.IsTrue(svc1.OwnsNonConsumable("remove_ads"));

            // A new session over the same save must not re-apply the already-granted product.
            var gateway2 = new FakeStoreGateway();
            gateway2.PurchaseHistory.Add(new ConfirmedPurchase("store.remove_ads", "tx_hist_1"));
            var svc2 = NewService(catalog, gateway2, save, isApple: false);
            var handlerCalls2 = 0;
            svc2.RegisterItemHandler("premium", (_, _) => handlerCalls2++);

            svc2.InitializeAsync().Wait();

            Assert.AreEqual(0, handlerCalls2, "ledger must prevent double-applying a granted non-consumable");
            Assert.IsTrue(svc2.Entitlements.Has("remove_ads"));
            Assert.IsTrue(svc2.OwnsNonConsumable("remove_ads"));
        }

        [Test]
        public void History_OnApple_NotAppliedWithoutRestoreRequest()
        {
            var gateway = new FakeStoreGateway();
            gateway.PurchaseHistory.Add(new ConfirmedPurchase("store.remove_ads", "tx_hist_1"));
            var catalog = MakeCatalog(Entry("remove_ads", "store.remove_ads", ProductType.NonConsumable));
            var svc = NewService(catalog, gateway, new FakeSaveSystem(), isApple: true);
            bool? restoreResult = null;
            svc.RestoreCompleted += ok => restoreResult = ok;

            svc.InitializeAsync().Wait();

            Assert.IsFalse(svc.Entitlements.Has("remove_ads"), "Apple must not apply history without an explicit restore");
            Assert.IsNull(restoreResult);

            svc.RestorePurchases();

            Assert.IsTrue(svc.Entitlements.Has("remove_ads"));
            Assert.AreEqual(true, restoreResult);
            Assert.AreEqual(2, gateway.FetchPurchasesCalls);
        }

        [Test]
        public void Restore_OnGoogle_IsNoOp_CompletedTrue()
        {
            var gateway = new FakeStoreGateway();
            var catalog = MakeCatalog(Entry("pack1", "store.pack1", ProductType.Consumable, Item("coins", 300)));
            var svc = NewService(catalog, gateway, new FakeSaveSystem(), isApple: false);
            svc.InitializeAsync().Wait();
            bool? restoreResult = null;
            svc.RestoreCompleted += ok => restoreResult = ok;

            svc.RestorePurchases();

            Assert.AreEqual(true, restoreResult);
            Assert.AreEqual(1, gateway.FetchPurchasesCalls, "Google restore must not trigger another purchases fetch");
        }

        // ── Failure + query paths ──

        [Test]
        public void Purchase_UnknownProduct_FailsWithUnknownProduct()
        {
            var gateway = new FakeStoreGateway();
            var catalog = MakeCatalog(Entry("pack1", "store.pack1", ProductType.Consumable, Item("coins", 300)));
            var svc = NewService(catalog, gateway, new FakeSaveSystem(), isApple: false);
            svc.InitializeAsync().Wait();
            var failures = new List<(string productId, string reason)>();
            svc.PurchaseFailed += (id, reason) => failures.Add((id, reason));

            LogAssert.Expect(LogType.Error, new Regex("No entry for id 'nope'"));
            svc.Purchase("nope");

            Assert.AreEqual(1, failures.Count);
            Assert.AreEqual("nope", failures[0].productId);
            Assert.AreEqual("unknown_product", failures[0].reason);
            Assert.AreEqual(0, gateway.PurchaseCalls.Count);
        }

        [Test]
        public void AmountResolver_OverridesCatalogAmount_ForApplyAndQuery()
        {
            var gateway = new FakeStoreGateway();
            var catalog = MakeCatalog(Entry("pack1", "store.pack1", ProductType.Consumable, Item("coins", 300)));
            var resolver = new FixedAmountResolver { Amount = 999 };
            var svc = NewService(catalog, gateway, new FakeSaveSystem(), isApple: false, resolver: resolver);
            var receivedAmount = -1;
            svc.RegisterItemHandler("coins", (amount, _) => receivedAmount = amount);
            svc.InitializeAsync().Wait();

            svc.Purchase("pack1");

            Assert.AreEqual(999, receivedAmount, "apply path must use the resolver amount");
            Assert.AreEqual(999, svc.GetItemAmount("pack1", "coins"), "query path must use the resolver amount");
        }

        [Test]
        public void Reporter_Throwing_DoesNotBreakPurchase()
        {
            var gateway = new FakeStoreGateway();
            var catalog = MakeCatalog(Entry("pack1", "store.pack1", ProductType.Consumable, Item("coins", 300)));
            var reporter = new RecordingReporter { ThrowOnConfirmed = new InvalidOperationException("reporter boom") };
            var svc = NewService(catalog, gateway, new FakeSaveSystem(), isApple: false, reporter: reporter);
            var handlerCalls = 0;
            svc.RegisterItemHandler("coins", (_, _) => handlerCalls++);
            svc.InitializeAsync().Wait();
            string purchasedId = null;
            svc.ProductPurchased += id => purchasedId = id;

            LogAssert.Expect(LogType.Exception, new Regex("reporter boom"));
            svc.Purchase("pack1");

            Assert.AreEqual(1, handlerCalls);
            Assert.AreEqual(1, gateway.ConfirmCalls.Count);
            Assert.AreEqual("pack1", purchasedId);
            Assert.AreEqual(1, reporter.Confirmed.Count);
        }

        // ── Rider: purchases-fetch failure + init robustness ──

        [Test]
        public void Restore_FetchFails_CompletesFalse_AndResetsLatch()
        {
            var gateway = new FakeStoreGateway();
            var catalog = MakeCatalog(Entry("remove_ads", "store.remove_ads", ProductType.NonConsumable));
            var svc = NewService(catalog, gateway, new FakeSaveSystem(), isApple: true);
            svc.InitializeAsync().Wait();

            var restoreCalls = 0;
            bool? lastResult = null;
            svc.RestoreCompleted += ok => { restoreCalls++; lastResult = ok; };

            gateway.FailNextFetchPurchases = true;
            LogAssert.Expect(LogType.Warning, new Regex("Purchases fetch failed"));
            svc.RestorePurchases();

            Assert.AreEqual(1, restoreCalls);
            Assert.AreEqual(false, lastResult);

            // Unrelated later fetch delivering successfully must not re-trigger RestoreCompleted (latch reset).
            gateway.FetchPurchases();

            Assert.AreEqual(1, restoreCalls, "latch must be reset so a stale RestoreCompleted(true) never fires");
        }

        [Test]
        public void Initialize_ConnectThrows_StateFailed()
        {
            var gateway = new FakeStoreGateway { ThrowOnConnect = true };
            var catalog = MakeCatalog(Entry("pack1", "store.pack1", ProductType.Consumable, Item("coins", 300)));
            var svc = NewService(catalog, gateway, new FakeSaveSystem(), isApple: false);
            var initFailedRaised = 0;
            svc.InitFailed += () => initFailedRaised++;

            LogAssert.Expect(LogType.Exception, new Regex("connect exploded"));
            svc.InitializeAsync().Wait();

            Assert.AreEqual(IapInitState.Failed, svc.State);
            Assert.AreEqual(1, initFailedRaised);
        }

        [Test]
        public void LateProductsFetched_AfterFailed_DoesNotInitialize()
        {
            var gateway = new FakeStoreGateway { FailProductFetchTimes = 1 };
            var catalog = MakeCatalog(Entry("pack1", "store.pack1", ProductType.Consumable, Item("coins", 300)));
            var svc = NewService(catalog, gateway, new FakeSaveSystem(), isApple: false, fetchAttempts: 1);
            var initializedRaised = 0;
            svc.Initialized += () => initializedRaised++;

            svc.InitializeAsync().Wait();

            Assert.AreEqual(IapInitState.Failed, svc.State);

            gateway.DeliverProductsFetched();

            Assert.AreEqual(IapInitState.Failed, svc.State, "a late products-fetched race must not resurrect a failed init");
            Assert.AreEqual(0, initializedRaised);
        }

        [Test]
        public void ConnectionFailed_AfterInitialized_DoesNotFlipState()
        {
            var gateway = new FakeStoreGateway();
            var catalog = MakeCatalog(Entry("pack1", "store.pack1", ProductType.Consumable, Item("coins", 300)));
            var svc = NewService(catalog, gateway, new FakeSaveSystem(), isApple: false);
            svc.RegisterItemHandler("coins", (_, _) => { });
            var initFailedRaised = 0;
            svc.InitFailed += () => initFailedRaised++;

            svc.InitializeAsync().Wait();
            Assert.AreEqual(IapInitState.Initialized, svc.State);

            gateway.DeliverConnectionFailed();

            Assert.AreEqual(IapInitState.Initialized, svc.State, "a mid-session connection failure must not flip an initialized service to Failed");
            Assert.AreEqual(0, initFailedRaised);

            svc.Purchase("pack1");

            Assert.AreEqual(1, gateway.PurchaseCalls.Count, "the service must still be usable after the ignored connection failure");
        }
    }
}
