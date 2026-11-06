using System.Collections.Generic;
using System.Text.RegularExpressions;
using NUnit.Framework;
using TK.Core.Utilities;
using UnityEngine;
using UnityEngine.TestTools;

namespace TK.Core.Tests
{
    /// <summary>
    /// ViewPool (0.10.0): views come back in the order they were made, and a new one is made only when
    /// they run out. EditMode's Object.Destroy logs an error and leaves the object, so the Clear tests
    /// see each call through that log, and TearDown removes the objects with the parent. The views are
    /// SpriteRenderers, not Transforms: a Transform is IEnumerable, so NUnit would compare two childless
    /// ones as empty collections, and a collection assert on them would check only the count.
    /// </summary>
    [TestFixture]
    public class ViewPoolTests
    {
        private static readonly Regex DestroyInEditMode = new("Destroy may not be called from edit mode");

        private SpriteRenderer _prefab;
        private Transform _parent;
        private ViewPool<SpriteRenderer> _pool;

        [SetUp]
        public void SetUp()
        {
            _prefab = new GameObject("Prefab").AddComponent<SpriteRenderer>();
            _parent = new GameObject("Parent").transform;
            _pool = new ViewPool<SpriteRenderer>(_prefab, _parent);
        }

        [TearDown]
        public void TearDown()
        {
            Object.DestroyImmediate(_parent.gameObject);
            Object.DestroyImmediate(_prefab.gameObject);
        }

        [Test]
        public void Take_MakesAViewUnderItsParent()
        {
            var view = _pool.Take();

            Assert.AreNotSame(_prefab, view);
            Assert.AreSame(_parent, view.transform.parent);
            CollectionAssert.AreEqual(new[] { view }, _pool.All);
        }

        [Test]
        public void AReturnedView_IsTakenBeforeANewOne_InTheSameOrder()
        {
            var first = _pool.Take();
            var second = _pool.Take();

            _pool.ReturnAll();

            Assert.AreSame(first, _pool.Take());
            Assert.AreSame(second, _pool.Take());
            CollectionAssert.AreEqual(new[] { first, second }, _pool.All);
        }

        [Test]
        public void Take_PastTheReturnedViews_MakesANewOne()
        {
            var first = _pool.Take();
            var second = _pool.Take();
            _pool.ReturnAll();
            _pool.Take();
            _pool.Take();

            var third = _pool.Take();

            Assert.AreNotSame(first, third);
            Assert.AreNotSame(second, third);
            CollectionAssert.AreEqual(new[] { first, second, third }, _pool.All);
        }

        [Test]
        public void TheCreatedHook_RunsOnceForEachView()
        {
            var created = new List<SpriteRenderer>();
            var pool = new ViewPool<SpriteRenderer>(_prefab, _parent, created.Add);
            var first = pool.Take();
            var second = pool.Take();
            pool.ReturnAll();
            pool.Take();
            pool.Take();

            CollectionAssert.AreEqual(new[] { first, second }, created);
        }

        [Test]
        public void TheCreatedHook_RunsBeforeTheViewShows()
        {
            _prefab.gameObject.SetActive(false);
            var activeInTheHook = true;
            var pool = new ViewPool<SpriteRenderer>(_prefab, _parent, view => activeInTheHook = view.gameObject.activeSelf);

            pool.Take();

            Assert.IsFalse(activeInTheHook);
        }

        [Test]
        public void ReturnAll_HidesEveryView()
        {
            var first = _pool.Take();
            var second = _pool.Take();

            _pool.ReturnAll();

            Assert.IsFalse(first.gameObject.activeSelf);
            Assert.IsFalse(second.gameObject.activeSelf);
        }

        [Test]
        public void ReturnAll_LeavesAViewWhereItIs()
        {
            var elsewhere = new GameObject("Elsewhere").transform;
            elsewhere.SetParent(_parent);
            var view = _pool.Take();
            view.transform.SetParent(elsewhere);

            _pool.ReturnAll();

            Assert.AreSame(elsewhere, view.transform.parent);
        }

        [Test]
        public void ATakenView_Shows_FromAnInactivePrefab_AndAfterAReturn()
        {
            _prefab.gameObject.SetActive(false);

            var made = _pool.Take();

            Assert.IsTrue(made.gameObject.activeSelf, "A view made from an inactive prefab.");

            _pool.ReturnAll();

            Assert.IsTrue(_pool.Take().gameObject.activeSelf, "A view taken after a return.");
        }

        [Test]
        public void Clear_DestroysEveryView_TakenOrNot()
        {
            _pool.Take();
            _pool.Take();
            _pool.ReturnAll();
            _pool.Take(); // One view taken, one returned.
            LogAssert.Expect(LogType.Error, DestroyInEditMode);
            LogAssert.Expect(LogType.Error, DestroyInEditMode);

            _pool.Clear();

            CollectionAssert.IsEmpty(_pool.All);
        }

        [Test]
        public void Clear_LetsTheNextTakeMakeANewView()
        {
            var created = new List<SpriteRenderer>();
            var pool = new ViewPool<SpriteRenderer>(_prefab, _parent, created.Add);
            var old = pool.Take();
            LogAssert.Expect(LogType.Error, DestroyInEditMode);
            pool.Clear();

            var view = pool.Take();

            Assert.AreNotSame(old, view);
            CollectionAssert.AreEqual(new[] { old, view }, created);
            CollectionAssert.AreEqual(new[] { view }, pool.All);
        }

        [Test]
        public void Clear_SkipsAViewAlreadyDestroyed()
        {
            var gone = _pool.Take();
            _pool.Take();
            Object.DestroyImmediate(gone.gameObject);
            LogAssert.Expect(LogType.Error, DestroyInEditMode);

            _pool.Clear();

            CollectionAssert.IsEmpty(_pool.All);
        }
    }
}
