using System;

namespace NuclearMinimap
{
    public enum MapOrientation
    {
        HeadingUp,
        NorthUp
    }

    internal sealed class MapZoom
    {
        internal const float Default = 2f;
        internal const float DefaultSwitchSpeed = 30f;
        internal const float Starting = 1.5f;
        internal const float Minimum = .125f;
        internal const float Maximum = 64f;

        private bool? taxi;
        private float lastStart = float.NaN;
        internal float Value = Default;

        internal void SelectRange(bool automatic, float startingZoom, float radarAlt, float speed,
            float mapWidth, float unitsPerMeter, float switchSpeed = DefaultSwitchSpeed)
        {
            if (!automatic)
            {
                if (taxi.HasValue || lastStart != startingZoom) Value = startingZoom;
                lastStart = startingZoom;
                taxi = null;
                return;
            }

            // Same ground cutoff as Aircraft.CheckRadarAlt. Leave a gap for braking on rollout.
            float returnSpeed = Math.Min(15f, switchSpeed * .75f);
            bool onTaxi = radarAlt <= .2f && speed < (taxi == false ? returnSpeed : switchSpeed);
            if (taxi == onTaxi || mapWidth <= 0f || unitsPerMeter <= 0f) return;
            taxi = onTaxi;
            // Ownship is centered; show 2.5 km in each direction while taxiing.
            // Keep the 10 km ring just inside the soft edge of the HUD mask.
            Value = mapWidth * (onTaxi ? .5f / 2500f : .48f / 10000f) / unitsPerMeter;
        }

        internal static float Step(float current, bool inHeld, bool outHeld,
            float delta, float doublingsPerSecond)
        {
            current = Finite(current) ? Clamp(current, Minimum, Maximum) : Default;
            if (inHeld == outHeld) return current;
            delta = Finite(delta) ? Clamp(delta, 0f, .05f) : 0f;
            float rate = Finite(doublingsPerSecond)
                ? Clamp(doublingsPerSecond, .1f, 5f) : 1f;
            float direction = inHeld ? 1f : -1f;
            return Clamp((float)(current * Math.Pow(2d, direction * rate * delta)), Minimum, Maximum);
        }

        internal static float Angle(float yaw, MapOrientation orientation)
        {
            return orientation == MapOrientation.NorthUp ? 0f : yaw;
        }

        private static bool Finite(float value) => !float.IsNaN(value) && !float.IsInfinity(value);
        private static float Clamp(float value, float minimum, float maximum) =>
            Math.Max(minimum, Math.Min(maximum, value));
    }
}
