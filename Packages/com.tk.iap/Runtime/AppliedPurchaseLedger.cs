using System;
using System.Collections.Generic;
using TK.Core.Save;

namespace TK.IAP
{
    /// <summary>
    /// Tracks which purchases were already applied to the game, so re-delivered orders
    /// (crash recovery, session restores) never double-grant. Transactions are kept in a
    /// bounded FIFO (consumables); products are kept forever (non-consumables). An application
    /// that stopped part-way records how many of the product's items it applied, so a
    /// re-delivery resumes after them instead of granting them again.
    /// Because the package tracks application, item handlers do NOT need to be idempotent.
    /// </summary>
    public sealed class AppliedPurchaseLedger
    {
        private const string TxSaveKey = "tk_iap_applied_tx";
        private const string ProductSaveKey = "tk_iap_applied_products";
        private const string ItemProgressSaveKey = "tk_iap_item_progress";
        private const int MaxTrackedTransactions = 100;
        private const int MaxTrackedItemProgress = 100;

        private readonly ISaveSystem _save;
        private readonly List<string> _transactions;   // FIFO order preserved for trimming
        private readonly HashSet<string> _transactionSet;
        private readonly HashSet<string> _products;
        private readonly List<(string key, int applied)> _itemProgress;   // oldest first, for trimming

        public AppliedPurchaseLedger(ISaveSystem save)
        {
            _save = save ?? throw new ArgumentNullException(nameof(save));
            _transactions = _save.Load(TxSaveKey, new List<string>());
            _transactionSet = new HashSet<string>(_transactions);
            _products = new HashSet<string>(_save.Load(ProductSaveKey, new List<string>()));
            _itemProgress = LoadItemProgress(_save.Load(ItemProgressSaveKey, new List<string>()));
        }

        public bool IsTransactionApplied(string transactionId)
            => !string.IsNullOrEmpty(transactionId) && _transactionSet.Contains(transactionId);

        public void MarkTransactionApplied(string transactionId)
        {
            if (string.IsNullOrEmpty(transactionId) || !_transactionSet.Add(transactionId)) return;

            _transactions.Add(transactionId);
            while (_transactions.Count > MaxTrackedTransactions)
            {
                _transactionSet.Remove(_transactions[0]);
                _transactions.RemoveAt(0);
            }

            _save.Save(TxSaveKey, _transactions);
        }

        public bool IsProductApplied(string productId)
            => !string.IsNullOrEmpty(productId) && _products.Contains(productId);

        public void MarkProductApplied(string productId)
        {
            if (string.IsNullOrEmpty(productId) || !_products.Add(productId)) return;
            _save.Save(ProductSaveKey, new List<string>(_products));
        }

        /// <summary>How many of a product's items an unfinished application under <paramref name="key"/> has applied.</summary>
        internal int GetAppliedItemCount(string key)
        {
            if (string.IsNullOrEmpty(key)) return 0;
            foreach (var (progressKey, applied) in _itemProgress)
            {
                if (progressKey == key) return applied;
            }

            return 0;
        }

        /// <summary>Records that the first <paramref name="applied"/> items under <paramref name="key"/> are applied.</summary>
        internal void SetAppliedItemCount(string key, int applied)
        {
            if (string.IsNullOrEmpty(key)) return;

            _itemProgress.RemoveAll(entry => entry.key == key);
            _itemProgress.Add((key, applied));
            while (_itemProgress.Count > MaxTrackedItemProgress)
                _itemProgress.RemoveAt(0);

            SaveItemProgress();
        }

        /// <summary>Forgets the record under <paramref name="key"/> once its application is complete.</summary>
        internal void ClearItemProgress(string key)
        {
            if (string.IsNullOrEmpty(key) || _itemProgress.RemoveAll(entry => entry.key == key) == 0) return;
            SaveItemProgress();
        }

        // Saved as "<applied>:<key>" strings, the shape the ledger's other records already take.
        private void SaveItemProgress()
        {
            var lines = new List<string>(_itemProgress.Count);
            foreach (var (key, applied) in _itemProgress)
                lines.Add($"{applied}:{key}");
            _save.Save(ItemProgressSaveKey, lines);
        }

        private static List<(string key, int applied)> LoadItemProgress(List<string> lines)
        {
            var progress = new List<(string key, int applied)>();
            if (lines == null) return progress;

            foreach (var line in lines)
            {
                var separator = line?.IndexOf(':') ?? -1;
                if (separator <= 0 || separator == line.Length - 1) continue;
                if (!int.TryParse(line.Substring(0, separator), out var applied) || applied < 0) continue;
                progress.Add((line.Substring(separator + 1), applied));
            }

            return progress;
        }
    }
}
