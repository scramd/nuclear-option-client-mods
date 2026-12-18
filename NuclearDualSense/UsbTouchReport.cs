namespace NuclearDualSense
{
    // Standard DualSense USB report 0x01. Match Rewired's normalized axes and
    // compact active contacts so either slot can be the only finger on the pad.
    internal struct UsbTouchReport
    {
        internal const int Length = 64;
        internal int Count, Id0, Id1;
        internal float X0, Y0, X1, Y1;

        internal static bool TryParse(byte[] bytes, out UsbTouchReport result)
        {
            result = default;
            if (bytes.Length != Length || bytes[0] != 1) return false;
            for (int i = 33; i <= 37; i += 4)
            {
                if ((bytes[i] & 0x80) != 0) continue;
                int x = bytes[i + 1] | ((bytes[i + 2] & 15) << 8);
                int y = (bytes[i + 2] >> 4) | (bytes[i + 3] << 4);
                if (x >= 1920 || y >= 1080) continue;
                float nx = System.Math.Min(1f, x / 1912f);
                float ny = System.Math.Max(0f, 1f - y / 941f);
                if (result.Count++ == 0)
                {
                    result.Id0 = bytes[i];
                    result.X0 = nx;
                    result.Y0 = ny;
                }
                else
                {
                    result.Id1 = bytes[i];
                    result.X1 = nx;
                    result.Y1 = ny;
                }
            }
            return true;
        }
    }
}
