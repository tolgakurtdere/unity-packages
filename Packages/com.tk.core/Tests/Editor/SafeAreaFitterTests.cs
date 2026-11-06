using System;
using System.Reflection;
using NUnit.Framework;
using TK.Core.UI;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace TK.Core.Tests
{
    /// <summary>
    /// SafeAreaFitter (0.9.0): the rect stands on the area it reads, padded on the edges that follow
    /// it, and nothing is written while the area and the settings stay the same. EditMode runs neither
    /// OnEnable nor LateUpdate, so the tests call Refresh and the last two call those messages directly.
    /// Settings go through a SerializedObject, as the Inspector's do.
    /// </summary>
    [TestFixture]
    public class SafeAreaFitterTests
    {
        private const float Precision = 1e-5f;

        private GameObject _go;
        private RectTransform _rect;
        private SafeAreaFitter _fitter;

        [SetUp]
        public void SetUp()
        {
            _go = new GameObject("SafeArea", typeof(RectTransform));
            _rect = (RectTransform)_go.transform;
            _fitter = _go.AddComponent<SafeAreaFitter>();
        }

        [TearDown]
        public void TearDown()
        {
            if (_go) Object.DestroyImmediate(_go);
            _go = null;
        }

        private static Rect Area(float left, float bottom, float right, float top) => Rect.MinMaxRect(left, bottom, right, top);

        private void Read(Rect area) => _fitter.ReadFrom(() => area);

        // The area most tests stand on: left 0.1, bottom 0.2, right 0.9, top 0.8.
        private void ReadTheArea() => Read(Area(0.1f, 0.2f, 0.9f, 0.8f));

        private void CloseEdge(string edge)
        {
            var settings = new SerializedObject(_fitter);
            settings.FindProperty(edge).boolValue = false;
            settings.ApplyModifiedPropertiesWithoutUndo();
        }

        private void SetPadding(string side, int value)
        {
            var settings = new SerializedObject(_fitter);
            settings.FindProperty("padding." + side).intValue = value;
            settings.ApplyModifiedPropertiesWithoutUndo();
        }

        private void SetPadding()
        {
            SetPadding("m_Left", 10);
            SetPadding("m_Right", 20);
            SetPadding("m_Top", 30);
            SetPadding("m_Bottom", 40);
        }

        // Screen cannot be faked in EditMode, and the harness's own has no notch: the pixels go in here.
        private static Rect Normalized(Rect pixels, float width, float height) =>
            (Rect)typeof(SafeAreaFitter).GetMethod("Normalize", BindingFlags.Static | BindingFlags.NonPublic)
                .Invoke(null, new object[] { pixels, width, height });

        private void Send(string message) =>
            typeof(SafeAreaFitter).GetMethod(message, BindingFlags.Instance | BindingFlags.NonPublic).Invoke(_fitter, null);

        private void AssertAnchors(float left, float bottom, float right, float top)
        {
            Assert.That(_rect.anchorMin.x, Is.EqualTo(left).Within(Precision), "The left anchor.");
            Assert.That(_rect.anchorMin.y, Is.EqualTo(bottom).Within(Precision), "The bottom anchor.");
            Assert.That(_rect.anchorMax.x, Is.EqualTo(right).Within(Precision), "The right anchor.");
            Assert.That(_rect.anchorMax.y, Is.EqualTo(top).Within(Precision), "The top anchor.");
        }

        private void AssertOffsets(float left, float bottom, float right, float top)
        {
            Assert.That(_rect.offsetMin.x, Is.EqualTo(left).Within(Precision), "The left offset.");
            Assert.That(_rect.offsetMin.y, Is.EqualTo(bottom).Within(Precision), "The bottom offset.");
            Assert.That(_rect.offsetMax.x, Is.EqualTo(right).Within(Precision), "The right offset.");
            Assert.That(_rect.offsetMax.y, Is.EqualTo(top).Within(Precision), "The top offset.");
        }

        [Test]
        public void ItBringsItsOwnRectTransform()
        {
            var plain = new GameObject("Plain");
            try
            {
                plain.AddComponent<SafeAreaFitter>();

                Assert.IsInstanceOf<RectTransform>(plain.transform);
            }
            finally
            {
                Object.DestroyImmediate(plain);
            }
        }

        [Test]
        public void WithoutPadding_TheAnchorsAreTheAreasCorners_AndTheOffsetsAreZero()
        {
            _rect.offsetMin = new Vector2(3f, 4f);
            _rect.offsetMax = new Vector2(-5f, -6f);
            ReadTheArea();

            _fitter.Refresh();

            AssertAnchors(0.1f, 0.2f, 0.9f, 0.8f);
            AssertOffsets(0f, 0f, 0f, 0f);
        }

        [Test]
        public void ANewRead_AppliesOnTheNextRefresh()
        {
            var area = Area(0f, 0.044f, 1f, 0.944f);
            _fitter.ReadFrom(() => area);
            _fitter.Refresh();

            area = Area(0.05f, 0.1f, 0.95f, 0.9f);
            _fitter.Refresh();

            AssertAnchors(0.05f, 0.1f, 0.95f, 0.9f);
        }

        [Test]
        public void ASteadyRead_LeavesAHandMovedAnchorWhereItIs()
        {
            ReadTheArea();
            _fitter.Refresh();
            _rect.anchorMin = new Vector2(0.3f, 0.3f);
            _rect.offsetMin = new Vector2(7f, 8f);
            _rect.offsetMax = new Vector2(-9f, -11f);

            _fitter.Refresh();

            AssertAnchors(0.3f, 0.3f, 0.9f, 0.8f);
            AssertOffsets(7f, 8f, -9f, -11f);
        }

        [Test]
        public void AMoveWithinTheTolerance_WritesNothing()
        {
            var area = Area(0.1f, 0.2f, 0.9f, 0.8f);
            _fitter.ReadFrom(() => area);
            _fitter.Refresh();
            _rect.anchorMin = new Vector2(0.3f, 0.3f);

            area = Area(0.1004f, 0.2004f, 0.9004f, 0.8004f);
            _fitter.Refresh();

            AssertAnchors(0.3f, 0.3f, 0.9f, 0.8f);
        }

        [TestCase(0.1006f, 0.2f, 0.9f, 0.8f)]
        [TestCase(0.1f, 0.2006f, 0.9f, 0.8f)]
        [TestCase(0.1f, 0.2f, 0.9006f, 0.8f)]
        [TestCase(0.1f, 0.2f, 0.9f, 0.8006f)]
        public void AnEdgeMovedPastTheTolerance_IsApplied(float left, float bottom, float right, float top)
        {
            var area = Area(0.1f, 0.2f, 0.9f, 0.8f);
            _fitter.ReadFrom(() => area);
            _fitter.Refresh();

            area = Area(left, bottom, right, top);
            _fitter.Refresh();

            AssertAnchors(left, bottom, right, top);
        }

        [Test]
        public void AnAreaCreepingBelowTheTolerance_ArrivesOnceItIsPastIt()
        {
            var area = Area(0.1f, 0.2f, 0.9f, 0.8f);
            _fitter.ReadFrom(() => area);
            _fitter.Refresh();

            area = Area(0.1003f, 0.2f, 0.9f, 0.8f);
            _fitter.Refresh();
            area = Area(0.1006f, 0.2f, 0.9f, 0.8f);
            _fitter.Refresh();

            AssertAnchors(0.1006f, 0.2f, 0.9f, 0.8f);
        }

        [TestCase("left", 0f, 0.2f, 0.9f, 0.8f)]
        [TestCase("bottom", 0.1f, 0f, 0.9f, 0.8f)]
        [TestCase("right", 0.1f, 0.2f, 1f, 0.8f)]
        [TestCase("top", 0.1f, 0.2f, 0.9f, 1f)]
        public void AClosedEdge_StaysAtTheScreensEdge_TheOthersFollow(string edge, float left, float bottom, float right, float top)
        {
            CloseEdge(edge);
            ReadTheArea();

            _fitter.Refresh();

            AssertAnchors(left, bottom, right, top);
        }

        [TestCase("left", 0f, 0.2f, 0.9f, 0.8f)]
        [TestCase("bottom", 0.1f, 0f, 0.9f, 0.8f)]
        [TestCase("right", 0.1f, 0.2f, 1f, 0.8f)]
        [TestCase("top", 0.1f, 0.2f, 0.9f, 1f)]
        public void AnEdgeClosedWhileRunning_AppliesOnTheNextRefresh(string edge, float left, float bottom, float right, float top)
        {
            ReadTheArea();
            _fitter.Refresh();

            CloseEdge(edge);
            _fitter.Refresh();

            AssertAnchors(left, bottom, right, top);
        }

        [Test]
        public void Padding_IsKeptInTheOffsets_AndLeavesTheAnchorsOnTheArea()
        {
            SetPadding();
            ReadTheArea();

            _fitter.Refresh();

            AssertAnchors(0.1f, 0.2f, 0.9f, 0.8f);
            AssertOffsets(10f, 40f, -20f, -30f);
        }

        [TestCase("left", 0f, 40f, -20f, -30f)]
        [TestCase("bottom", 10f, 0f, -20f, -30f)]
        [TestCase("right", 10f, 40f, 0f, -30f)]
        [TestCase("top", 10f, 40f, -20f, 0f)]
        public void Padding_IsNotAppliedToAClosedEdge(string edge, float left, float bottom, float right, float top)
        {
            SetPadding();
            CloseEdge(edge);
            ReadTheArea();

            _fitter.Refresh();

            AssertOffsets(left, bottom, right, top);
        }

        [TestCase("m_Left", 10f, 0f, 0f, 0f)]
        [TestCase("m_Bottom", 0f, 10f, 0f, 0f)]
        [TestCase("m_Right", 0f, 0f, -10f, 0f)]
        [TestCase("m_Top", 0f, 0f, 0f, -10f)]
        public void PaddingChangedWhileRunning_AppliesOnTheNextRefresh(string side, float left, float bottom, float right, float top)
        {
            ReadTheArea();
            _fitter.Refresh();

            SetPadding(side, 10);
            _fitter.Refresh();

            AssertOffsets(left, bottom, right, top);
        }

        [Test]
        public void ReadFromNull_GoesBackToTheScreensRead()
        {
            ReadTheArea();
            _fitter.Refresh();

            _fitter.ReadFrom(null);
            _fitter.Refresh();

            var safeArea = Screen.safeArea;
            if (Screen.width > 0 && Screen.height > 0 && safeArea.width > 0f && safeArea.height > 0f)
            {
                AssertAnchors(
                    safeArea.xMin / Screen.width,
                    safeArea.yMin / Screen.height,
                    safeArea.xMax / Screen.width,
                    safeArea.yMax / Screen.height);
            }
            else
            {
                AssertAnchors(0f, 0f, 1f, 1f); // A screen of no size counts as the full screen.
            }
        }

        [Test]
        public void TheScreensPixels_BecomeAnAreaFromTheLeftAndTheBottom()
        {
            Read(Normalized(new Rect(100f, 200f, 600f, 1200f), 1000f, 2000f));

            _fitter.Refresh();

            AssertAnchors(0.1f, 0.1f, 0.7f, 0.7f);
        }

        [TestCase(0f, 0f)]
        [TestCase(0f, 480f)]
        [TestCase(640f, 0f)]
        public void AScreenOfNoSize_IsTheFullScreen(float width, float height)
        {
            Read(Normalized(new Rect(0f, 0f, 640f, 480f), width, height));

            _fitter.Refresh();

            AssertAnchors(0f, 0f, 1f, 1f);
        }

        [TestCase(0.1f, 0.2f, 0f, 0.6f, TestName = "AnUnusableRead_IsTheFullScreen(no width)")]
        [TestCase(0.1f, 0.2f, 0.8f, 0f, TestName = "AnUnusableRead_IsTheFullScreen(no height)")]
        [TestCase(0.1f, 0.2f, -0.8f, 0.6f, TestName = "AnUnusableRead_IsTheFullScreen(negative width)")]
        [TestCase(0.1f, 0.2f, 0.8f, -0.6f, TestName = "AnUnusableRead_IsTheFullScreen(negative height)")]
        [TestCase(0.1f, 0.2f, float.NaN, 0.6f, TestName = "AnUnusableRead_IsTheFullScreen(NaN width)")]
        [TestCase(0.1f, 0.2f, 0.8f, float.NaN, TestName = "AnUnusableRead_IsTheFullScreen(NaN height)")]
        [TestCase(float.NaN, 0.2f, 0.8f, 0.6f, TestName = "AnUnusableRead_IsTheFullScreen(NaN x)")]
        [TestCase(0.1f, float.NaN, 0.8f, 0.6f, TestName = "AnUnusableRead_IsTheFullScreen(NaN y)")]
        [TestCase(0.1f, 0.2f, float.PositiveInfinity, 0.6f, TestName = "AnUnusableRead_IsTheFullScreen(infinite width)")]
        [TestCase(0.1f, 0.2f, 0.8f, float.PositiveInfinity, TestName = "AnUnusableRead_IsTheFullScreen(infinite height)")]
        [TestCase(float.PositiveInfinity, 0.2f, 0.8f, 0.6f, TestName = "AnUnusableRead_IsTheFullScreen(infinite x)")]
        public void AnUnusableRead_IsTheFullScreen(float x, float y, float width, float height)
        {
            Read(new Rect(x, y, width, height));

            _fitter.Refresh();

            AssertAnchors(0f, 0f, 1f, 1f);
        }

        [Test]
        public void EnablingIt_RefreshesIt()
        {
            Read(Area(0f, 0f, 1f, 0.5f));
            Send("OnEnable");
            AssertAnchors(0f, 0f, 1f, 0.5f);

            ReadTheArea(); // The area changed while it was disabled.
            Send("OnEnable");

            AssertAnchors(0.1f, 0.2f, 0.9f, 0.8f);
        }

        [Test]
        public void LateUpdate_TakesUpANewRead_WithNoOtherCall()
        {
            Read(Area(0f, 0f, 1f, 0.5f));
            _fitter.Refresh();
            ReadTheArea();

            Send("LateUpdate");

            AssertAnchors(0.1f, 0.2f, 0.9f, 0.8f);
        }
    }
}
