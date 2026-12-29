// SPDX-License-Identifier: GPL-3.0-or-later
// Ohman, Windows only: whether the laptop is running on its battery. src\linux\Power.cs is the same class for Linux.
using System;
using System.Runtime.InteropServices;

namespace Ohman {
    static class Power {
        [StructLayout(LayoutKind.Sequential)]
        struct Status {
            public byte Line, Flags, Percent, Saver;
            public uint Remaining, Full;
        }
        [DllImport("kernel32.dll")] static extern bool GetSystemPowerStatus(out Status value);

        // #214: SYSTEM_POWER_STATUS uses 255 for unknown. Framework PowerStatus clamps
        // BatteryLifePercent to 1, turning an unknown charge into permission to use 100 W.
        internal static bool Decode(byte line, byte flags, byte level, out bool battery, out int percent) {
            battery = line == 0;
            percent = line <= 1 && (flags & 128) == 0 && level <= 100 ? level : -1;
            return line <= 1;
        }
        internal static bool TryRead(out bool battery, out int percent) {
            Status s;
            if (!GetSystemPowerStatus(out s)) { battery = false; percent = -1; return false; }
            return Decode(s.Line, s.Flags, s.Percent, out battery, out percent);
        }
        internal static bool AllowsFixedPackage(int minimum) {
            bool battery; int percent;
            return TryRead(out battery, out percent) && !battery && percent >= minimum;
        }
        /// <summary>True on battery. Throws when Windows cannot say, and the caller keeps what it had.</summary>
        public static bool OnBattery() {
            bool battery; int percent;
            if (!TryRead(out battery, out percent)) throw new InvalidOperationException("power source unknown");
            return battery;
        }
    }
}
