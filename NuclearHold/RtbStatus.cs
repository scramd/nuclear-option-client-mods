namespace NuclearHold
{
    // One per route. Guidance can run several times between display frames.
    internal sealed class RtbStatus
    {
        private readonly string name;
        private int lastRange = -1, lastRunway = -1;
        private bool aligning, lastAligning, reported;
        internal string Label { get; private set; }
        internal string Tab => aligning ? "ALIGN" : "RTB";

        internal RtbStatus(string name)
        {
            this.name = name;
            Label = "RTB " + name;
        }

        internal void Update(Approach.Leg phase, int runway, int range)
        {
            aligning = phase == Approach.Leg.Outbound;
            if (aligning)
            {
                if (!lastAligning || runway != lastRunway)
                {
                    lastAligning = true;
                    lastRunway = runway;
                    lastRange = -1; // Restore the destination even if the rounded range did not change.
                    Label = $"RTB ALIGN {name} {runway:00}";
                }
                return;
            }
            reported = false;
            if (!lastAligning && range == lastRange && runway == lastRunway) return;
            lastAligning = false;
            lastRange = range;
            lastRunway = runway;
            Label = $"RTB {name} {runway:00} {range * .1f:0.0} km";
        }

        internal string? TakeAlignmentMessage()
        {
            if (!aligning || reported) return null;
            reported = true;
            return $"RTB {name} {lastRunway:00} - FLYING OUTBOUND TO ALIGN FOR FINAL";
        }
    }
}
