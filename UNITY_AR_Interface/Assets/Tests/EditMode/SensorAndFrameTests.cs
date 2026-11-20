using NUnit.Framework;
using Unity.Collections;
using UnityEngine;
using Waypoint.Localization;

namespace Waypoint.Tests
{
    public class SensorAndFrameTests
    {
        // Northern-hemisphere field: horizontal part points north, vertical part points down (Bh = 20, Bv = 45 µT).
        // Device axes: x = right edge, y = top edge, z = out of the screen. Gravity "down" is towards the ground.

        [Test]
        public void UprightPhoneFacingNorthReadsZero()
        {
            // Portrait, screen facing the user who faces north: back camera (-z) points north, so +z is south.
            var down = new Vector3(0, -1, 0);
            var mag = new Vector3(0, -45, -20);
            Assert.AreEqual(0f, Wrap180(MotionSensorProvider.ComputeTiltCompensatedHeading(down, mag)), 0.5f);
        }

        [Test]
        public void UprightPhoneFacingEastReadsNinety()
        {
            // Camera (-z) points east, so +x (right edge) points south and the north component lies along -x.
            var down = new Vector3(0, -1, 0);
            var mag = new Vector3(-20, -45, 0);
            Assert.AreEqual(90f, MotionSensorProvider.ComputeTiltCompensatedHeading(down, mag), 0.5f);
        }

        [Test]
        public void TiltedPhoneStillReadsTheSameHeading()
        {
            // Facing north, then tipped back 30° (camera pointing slightly down at the floor ahead).
            var tilt = Quaternion.AngleAxis(30f, Vector3.right);
            var down = tilt * new Vector3(0, -1, 0);
            var mag = tilt * new Vector3(0, -45, -20);
            Assert.AreEqual(0f, Wrap180(MotionSensorProvider.ComputeTiltCompensatedHeading(down, mag)), 0.5f);
        }

        [Test]
        public void FlatPhoneUsesTopEdgeAndMatchesOriginalFormula()
        {
            // Flat, face up, top edge pointing east: north is along -x. The original sensor test's
            // formula atan2(-x, y) gives 90 for this reading too.
            var down = new Vector3(0, 0, -1);
            var mag = new Vector3(-20, 0, -45);
            Assert.AreEqual(90f, MotionSensorProvider.ComputeTiltCompensatedHeading(down, mag), 0.5f);
            Assert.AreEqual(90f, Mathf.Atan2(-mag.x, mag.y) * Mathf.Rad2Deg, 0.5f);
        }

        [Test]
        public void DegenerateInputsReturnMinusOne()
        {
            Assert.AreEqual(-1f, MotionSensorProvider.ComputeTiltCompensatedHeading(Vector3.zero, Vector3.one));
            Assert.AreEqual(-1f, MotionSensorProvider.ComputeTiltCompensatedHeading(Vector3.down, Vector3.down * 40));
        }

        [Test]
        public void RotateToTextureTurnsCameraImageUpright()
        {
            // 2x1 image, top-left origin: red, green. One clockwise quarter turn -> 1 wide, 2 tall,
            // red on top. Texture rows run bottom first, so index 0 is green and index 1 is red.
            using var rgba = new NativeArray<byte>(new byte[] { 255, 0, 0, 255, 0, 255, 0, 255 }, Allocator.Temp);
            var px = ArCameraFrameSource.RotateToTexture(rgba, 2, 1, 1, out int w, out int h);
            Assert.AreEqual((1, 2), (w, h));
            Assert.AreEqual(new Color32(0, 255, 0, 255), px[0]);
            Assert.AreEqual(new Color32(255, 0, 0, 255), px[1]);

            var flat = ArCameraFrameSource.RotateToTexture(rgba, 2, 1, 0, out w, out h);
            Assert.AreEqual((2, 1), (w, h));
            Assert.AreEqual(new Color32(255, 0, 0, 255), flat[0]);
        }

        static float Wrap180(float deg) => deg > 180f ? deg - 360f : deg;
    }
}
