using System;

namespace NuclearDualSense
{
    // Engine-independent touchpad math, linked into tests/LogicChecks.

    internal sealed class OrbitGesture
    {
        private readonly TouchGesture gesture = new TouchGesture();
        private int lastFrame = -1;

        internal GestureFrame Update(int frame, int count, int id0, float x0, float y0, int id1, float x1, float y1)
        {
            // A skipped frame means the finger lifted, input was blocked or we left orbit.
            if (frame != lastFrame + 1) gesture.Reset();
            lastFrame = frame;
            return gesture.Update(count, id0, x0, y0, id1, x1, y1);
        }

        internal static void Apply(GestureFrame delta, float sensitivity, bool invertPitch, float zoomSensitivity,
            ref float pan, ref float tilt, ref float distanceAdjust)
        {
            if (delta.Fingers == 2 && delta.ZoomRatio != 1f)
            {
                // Orbit distance scales with (1 + viewDistAdjust). A spread reduces
                // distance by the same factor that it increases map magnification.
                distanceAdjust = (float)((1d + distanceAdjust) / Math.Pow(delta.ZoomRatio, zoomSensitivity) - 1d);
                // CameraOrbitState.Inputs applies the native limits after this prefix.
            }
            if (delta.Fingers != 1) return;
            float degrees = 180f * sensitivity;
            pan += delta.PanX * degrees;
            // Positive Unity X rotation looks down.
            tilt += delta.PanY * degrees * (invertPitch ? 1f : -1f);
        }
    }

    internal struct GestureFrame
    {
        internal int Fingers;
        // Finger movement in touchpad widths (x right, y up; y scaled to the pad's shape).
        internal float PanX;
        internal float PanY;
        // Finger distance now divided by the last frame's: above 1 spreads, below 1 pinches.
        internal float ZoomRatio;
    }

    // Follows one or two fingers by Rewired touch ID. Any change of finger count or
    // identity starts again without movement, so a new touch never makes the map jump.
    internal sealed class TouchGesture
    {
        // Rewired's DualSense driver maps 0..1912 by 0..941 counts to 0..1 on both axes,
        // with y flipped so that up is positive.
        internal const float PadAspect = 941f / 1912f;
        // Two fingers closer than this (pad widths) give no usable pinch ratio.
        internal const float MinPinchDistance = 0.04f;

        private int count;
        private int idA = -1;
        private int idB = -1;
        private float ax, ay, bx, by;

        internal void Reset()
        {
            count = 0;
            idA = idB = -1;
        }

        // n: touching fingers (0, 1 or 2). Positions are Rewired's normalized 0..1 values.
        internal GestureFrame Update(int n, int id0, float x0, float y0, int id1, float x1, float y1)
        {
            var frame = new GestureFrame { Fingers = n, ZoomRatio = 1f };
            y0 *= PadAspect;
            y1 *= PadAspect;

            if (n == 2 && count == 2 && id0 == idB && id1 == idA)
            {
                Swap(ref id0, ref id1);
                Swap(ref x0, ref x1);
                Swap(ref y0, ref y1);
            }

            if (n == 1 && count == 1 && id0 == idA)
            {
                frame.PanX = x0 - ax;
                frame.PanY = y0 - ay;
            }
            else if (n == 2 && count == 2 && id0 == idA && id1 == idB)
            {
                frame.PanX = (x0 + x1 - ax - bx) * 0.5f;
                frame.PanY = (y0 + y1 - ay - by) * 0.5f;
                float before = Distance(ax, ay, bx, by);
                float now = Distance(x0, y0, x1, y1);
                if (before >= MinPinchDistance && now >= MinPinchDistance) frame.ZoomRatio = now / before;
            }

            count = n == 1 || n == 2 ? n : 0;
            idA = count > 0 ? id0 : -1;
            idB = count > 1 ? id1 : -1;
            ax = x0; ay = y0; bx = x1; by = y1;
            return frame;
        }

        private static float Distance(float x0, float y0, float x1, float y1)
        {
            float dx = x1 - x0, dy = y1 - y0;
            return (float)Math.Sqrt(dx * dx + dy * dy);
        }

        private static void Swap<T>(ref T a, ref T b)
        {
            T t = a;
            a = b;
            b = t;
        }
    }

    internal static class MapMath
    {
        // The game's own expanded-map zoom limits (DynamicMap.MapControls).
        internal const float MinZoom = 1f;
        internal const float MaxZoom = 40f;

        // Change of DynamicMap.positionOffset for a finger movement. The expanded map's
        // visible width is mapScaleMaximized / zoom in offset units, so sensitivity 1
        // moves one view width for a swipe across the whole pad at every zoom.
        // dragMap: the map follows the finger (offset moves the opposite way).
        internal static void PanOffset(float padX, float padY, float sensitivity, float mapScale, float zoom, bool dragMap,
            out float dx, out float dy)
        {
            float k = sensitivity * mapScale / Math.Max(zoom, 0.01f);
            if (dragMap) k = -k;
            dx = padX * k;
            dy = padY * k;
        }

        internal static float PinchZoom(float zoom, float ratio, float sensitivity, float minimum = MinZoom)
        {
            float next = zoom;
            if (ratio > 0f && !float.IsInfinity(ratio) && !float.IsNaN(ratio))
                next = (float)(zoom * Math.Pow(ratio, sensitivity));
            if (float.IsNaN(next)) next = zoom;
            return Math.Min(Math.Max(next, minimum), MaxZoom);
        }

        // Mouse pointer movement in screen pixels; Win32 y grows downwards.
        internal static void PointerPixels(float padX, float padY, float sensitivity, float screenWidth, out float px, out float py)
        {
            float k = sensitivity * screenWidth;
            px = padX * k;
            py = -padY * k;
        }
    }
}
