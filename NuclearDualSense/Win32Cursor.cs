using System;
using System.Runtime.InteropServices;
using UnityEngine;

namespace NuclearDualSense
{
    // Moves the Windows mouse pointer for MousePointer mode, kept inside the game
    // window's client area. Sub-pixel movement is carried over between frames.
    internal static class Win32Cursor
    {
        [StructLayout(LayoutKind.Sequential)]
        private struct Point
        {
            public int X;
            public int Y;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct Rect
        {
            public int Left;
            public int Top;
            public int Right;
            public int Bottom;
        }

        [DllImport("user32.dll")]
        private static extern bool GetCursorPos(out Point point);

        [DllImport("user32.dll")]
        private static extern bool SetCursorPos(int x, int y);

        [DllImport("user32.dll")]
        private static extern IntPtr GetForegroundWindow();

        [DllImport("user32.dll")]
        private static extern bool GetClientRect(IntPtr window, out Rect rect);

        [DllImport("user32.dll")]
        private static extern bool ClientToScreen(IntPtr window, ref Point point);

        private static float remainderX;
        private static float remainderY;
        private static bool loggedUnsupported;

        internal static bool Supported
            => Application.platform == RuntimePlatform.WindowsPlayer || Application.platform == RuntimePlatform.WindowsEditor;

        internal static void ResetRemainder()
        {
            remainderX = 0f;
            remainderY = 0f;
        }

        internal static void MoveBy(float dx, float dy)
        {
            if (!Supported)
            {
                if (!loggedUnsupported)
                {
                    loggedUnsupported = true;
                    Plugin.Log?.LogWarning("MousePointer mode moves the Windows mouse pointer and does nothing on this platform.");
                }
                return;
            }
            remainderX += dx;
            remainderY += dy;
            int stepX = (int)Math.Truncate(remainderX);
            int stepY = (int)Math.Truncate(remainderY);
            if (stepX == 0 && stepY == 0) return;
            remainderX -= stepX;
            remainderY -= stepY;
            if (!GetCursorPos(out var cursor)) return;
            int x = cursor.X + stepX;
            int y = cursor.Y + stepY;

            var window = GetForegroundWindow();
            if (window != IntPtr.Zero && GetClientRect(window, out var client))
            {
                var origin = new Point { X = 0, Y = 0 };
                if (ClientToScreen(window, ref origin) && client.Right > client.Left && client.Bottom > client.Top)
                {
                    x = Math.Min(Math.Max(x, origin.X), origin.X + client.Right - 1);
                    y = Math.Min(Math.Max(y, origin.Y), origin.Y + client.Bottom - 1);
                }
            }
            SetCursorPos(x, y);
        }
    }
}
