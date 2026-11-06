using System;
using System.Collections.Generic;
using UnityEngine;
using Object = UnityEngine.Object;

namespace TK.Core.Utilities
{
    /// <summary>
    /// Keeps the views a screen rebuilds as a set, such as a board's cells or a list's rows:
    /// <see cref="Take"/> hands out the views it holds in the order they were made and makes one only
    /// when they run out, and <see cref="ReturnAll"/> hides them all and starts again from the first.
    /// For instances that come and go one at a time, use <see cref="ObjectPool{T}"/>. A view is not
    /// reset: whoever takes it clears what its last use left.
    /// </summary>
    public sealed class ViewPool<T> where T : Component
    {
        private readonly T _prefab;
        private readonly Transform _parent;
        private readonly Action<T> _created;
        private readonly List<T> _all = new();
        private int _taken;

        /// <param name="prefab">What a new view is made from.</param>
        /// <param name="parent">Where a new view goes.</param>
        /// <param name="created">
        /// Runs once in a view's life, when it is made: what must happen once, a subscription above all,
        /// goes here. If the prefab is inactive, it runs before the view's Awake.
        /// </param>
        public ViewPool(T prefab, Transform parent, Action<T> created = null)
        {
            _prefab = prefab;
            _parent = parent;
            _created = created;
        }

        /// <summary>Every view made so far, taken or not.</summary>
        public IReadOnlyList<T> All => _all;

        /// <summary>Shows and hands out the next view, making one if they have run out.</summary>
        public T Take()
        {
            if (_taken == _all.Count)
            {
                var made = Object.Instantiate(_prefab, _parent);
                _all.Add(made);
                _created?.Invoke(made);
            }

            var view = _all[_taken];
            _taken++;
            view.gameObject.SetActive(true);
            return view;
        }

        /// <summary>Hides every view and starts again from the first.</summary>
        public void ReturnAll()
        {
            foreach (var view in _all)
            {
                view.gameObject.SetActive(false);
            }

            _taken = 0;
        }

        /// <summary>
        /// Destroys every view, taken or not, and leaves the pool empty: for teardown, so a view whose
        /// parent went first is skipped. Destroying a single view yourself breaks the pool:
        /// <see cref="ReturnAll"/> and <see cref="Take"/> fail on it.
        /// </summary>
        public void Clear()
        {
            foreach (var view in _all)
            {
                if (view) Object.Destroy(view.gameObject);
            }

            _all.Clear();
            _taken = 0;
        }
    }
}
