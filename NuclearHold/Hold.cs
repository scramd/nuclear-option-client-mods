using UnityEngine;

namespace NuclearHold
{
    internal enum OffReason
    {
        None,
        Toggle,         // the pilot's binding
        Stick,          // a large push of the stick
        AircraftLost,   // destroyed, ejected, changed aircraft, left the mission
        Blackout,       // the pilot cannot control the aircraft (G-LOC)
        CannotHold,     // the aircraft cannot reach or keep the target (too slow, no power)
        OnGround,
        AutoHover,      // the game's auto hover steers the same controls
        Disabled,       // General / Enabled went off
    }

    // The hold's state, shared by the controller (the only writer through the methods
    // here) and the displays (readers). All angles are degrees, altitudes metres above
    // sea level (the HUD's absolute altitude), times Time.unscaledTime.
    internal static class Hold
    {
        internal static bool Active { get; private set; }
        internal static Aircraft? Aircraft { get; private set; }

        // Altitude Hold targets nose heading. Vector Hold targets ground track and elevation.
        internal static Rtb? Route { get; set; }
        internal static void Navigate(float course, float altitude)
        {
            TargetHeading = Mathf.Repeat(course, 360f);
            SelectedAltitude = altitude;
        }

        internal static bool Following { get; private set; }
        internal static float Height { get; private set; }
        internal static float DisplayAltitude => Following && !AvoidingTerrain ? Height : TargetAltitude;
        internal static bool VectorMode { get; private set; }
        internal static float TargetElevation { get; private set; }
        internal static bool AvoidingTerrain { get; private set; }
        internal static float TargetHeading { get; private set; }
        internal static float SelectedAltitude { get; private set; }
        internal static float TargetAltitude => AvoidingTerrain ? terrainTarget : SelectedAltitude;
        private static float terrainTarget;

        // Current values of the held aircraft; the controller writes them every physics step.
        internal static float Heading;
        internal static float Altitude;

        internal static OffReason LastOffReason { get; private set; }
        internal static float OnTime { get; private set; } = -999f;
        internal static float OffTime { get; private set; } = -999f;

        // Last target change by a stick push or a binding (not by switching on).
        internal static float HeadingChangedTime { get; private set; } = -999f;
        internal static float AltitudeChangedTime { get; private set; } = -999f;
        internal static int HeadingChangedDirection { get; private set; }
        internal static int AltitudeChangedDirection { get; private set; }

        // Positive: the target is to the right of the nose.
        internal static float HeadingError => Mathf.DeltaAngle(Heading, TargetHeading);
        // Positive: the target is above the aircraft.
        internal static float AltitudeError => TargetAltitude - Altitude;

        internal static void Engage(Aircraft aircraft, float heading, float altitude, bool vectorMode = false, float elevation = 0f, float height = 0f)
        {
            Route = null;
            Aircraft = aircraft;
            VectorMode = vectorMode;
            Height = height;
            Following = height > 0f;
            AvoidingTerrain = false;
            TargetElevation = vectorMode ? elevation : 0f;
            TargetHeading = Mathf.Repeat(heading, 360f);
            SelectedAltitude = altitude;
            Heading = TargetHeading;
            Altitude = altitude;
            LastOffReason = OffReason.None;
            OnTime = Time.unscaledTime;
            Active = true;
        }

        internal static void Disengage(OffReason reason)
        {
            if (!Active) return;
            Active = false;
            Route = null;
            Following = false;
            AvoidingTerrain = false;
            Aircraft = null;
            LastOffReason = reason;
            OffTime = Time.unscaledTime;
        }

        internal static void SetTargetHeading(float heading, int direction)
        {
            TargetHeading = Mathf.Repeat(heading, 360f);
            HeadingChangedDirection = direction;
            HeadingChangedTime = Time.unscaledTime;
        }

        internal static void SetTargetAltitude(float altitude, int direction)
        {
            if (Following) Height = Mathf.Max(1f, altitude);
            else SelectedAltitude = altitude;
            AltitudeChangedDirection = direction;
            AltitudeChangedTime = Time.unscaledTime;
        }

        internal static void SetTargetElevation(float elevation, int direction)
        {
            TargetElevation = Mathf.Clamp(elevation, -ControlLaw.ElevationLimit, ControlLaw.ElevationLimit);
            AltitudeChangedDirection = direction;
            AltitudeChangedTime = Time.unscaledTime;
        }

        internal static void ApplyTerrain(bool avoiding, float altitude)
        {
            if (VectorMode && avoiding && !AvoidingTerrain) TargetElevation = 0f;
            AvoidingTerrain = avoiding;
            terrainTarget = altitude;
            if (!avoiding && !VectorMode) SelectedAltitude = altitude;
        }
    }
}
