// SPDX-License-Identifier: GPL-3.0-or-later
// Ohman, Windows only: read-only battery health from the HP BIOS WMI legacy mailbox
// (root\wmi:hpqBIntM, hpqBIOSInt128, Command=1, CommandType=0x07) and optional
// Adaptive Battery Extender settings from root\HP\InstrumentedBIOS (HP_BIOSEnumeration).
using System;
using System.Management;
using System.Text;

namespace Ohman {

    public sealed class BatteryHealth {
        public bool Valid;                              // true when BIOS 0x07 returned a usable 128-byte block
        public bool IsDemo;
        public bool HasPowerStatus;
        public bool OnBattery;
        public int ChargePercent = -1;

        public int DesignCapacityMah;
        public int FullChargeCapacityMah;
        public int RemainingCapacityMah;
        public double DesignCapacityWh;
        public double FullChargeCapacityWh;
        public double HealthPercent = double.NaN;
        public int MaxError;
        public int CycleCount = -1;
        public double TemperatureC = double.NaN;
        public int VoltageMv;
        public int DesignVoltageMv;
        public int CurrentMa;
        public int StatusWord;
        public int[] CellVoltagesMv = new int[4];
        public string SerialNumber = "";
        public string Manufacturer = "";
        public string CtLabel = "";
        public int BatteryCountSupported;

        public string AdaptiveExtender = "";
        public string AdaptiveExtenderStatus = "";
        public DateTime ReadAt;
    }

    static class BatteryReader {
        public const uint OP_BATTERY_INFO = 0x07;
        const uint RC_INVALID_DATA_SIZE = 5;

        static int U16(byte[] b, int offset) {
            return b[offset] | (b[offset + 1] << 8);
        }

        static string Ascii(byte[] b, int offset, int count) {
            if (b == null || b.Length < offset + count) return "";
            int len = 0;
            while (len < count && b[offset + len] != 0) len++;
            if (len == 0) return "";
            string s = Encoding.ASCII.GetString(b, offset, len).Trim();
            // Reject non-printable garbage bytes from unpopulated firmware slots.
            for (int i = 0; i < s.Length; i++) if (s[i] < 0x20 || s[i] > 0x7E) return "";
            return s;
        }

        internal static double DecodeTempC(int raw) {
            if (raw <= 0 || raw == 0xFFFF) return double.NaN;
            double c = raw > 2000 ? raw / 10.0 - 273.15 : raw;
            return c >= -20.0 && c <= 120.0 ? c : double.NaN;
        }

        static int CellMv(byte[] b, int offset) {
            int v = U16(b, offset);
            return v == 0xFFFF ? 0 : v;
        }

        /// <summary>Decode the 128-byte little-endian payload returned by Command=1, CommandType=0x07.</summary>
        public static BatteryHealth Parse(byte[] b) {
            var h = new BatteryHealth { ReadAt = DateTime.Now };
            if (b == null || b.Length < 78) return h;
            bool any = false;
            for (int i = 0; i < 28; i++) if (b[i] != 0) { any = true; break; }
            if (!any) return h;

            h.DesignCapacityMah = U16(b, 0);
            h.FullChargeCapacityMah = U16(b, 2);
            h.RemainingCapacityMah = U16(b, 4);
            h.MaxError = U16(b, 6);
            int rawCycles = U16(b, 8);
            h.CycleCount = rawCycles == 0xFFFF ? -1 : rawCycles;
            h.TemperatureC = DecodeTempC(U16(b, 10));
            h.VoltageMv = U16(b, 12);
            h.CurrentMa = (short)U16(b, 14);
            h.DesignVoltageMv = U16(b, 16);
            h.StatusWord = U16(b, 18);
            h.CellVoltagesMv = new int[] { CellMv(b, 20), CellMv(b, 22), CellMv(b, 24), CellMv(b, 26) };
            h.SerialNumber = Ascii(b, 28, 16);
            h.Manufacturer = Ascii(b, 44, 18);
            h.CtLabel = Ascii(b, 62, 16);
            if (b.Length > 106) h.BatteryCountSupported = b[106];

            if (h.DesignVoltageMv > 0) {
                double designV = h.DesignVoltageMv / 1000.0;
                // Keep all capacity math in double so mAh * mV never overflows uint16/int.
                h.DesignCapacityWh = (h.DesignCapacityMah * designV) / 1000.0;
                h.FullChargeCapacityWh = (h.FullChargeCapacityMah * designV) / 1000.0;
            }
            if (h.DesignCapacityMah > 0 && h.FullChargeCapacityMah > 0)
                h.HealthPercent = (h.FullChargeCapacityMah * 100.0) / h.DesignCapacityMah;

            h.Valid = h.DesignCapacityMah > 0 || h.VoltageMv > 0 || h.DesignVoltageMv > 0;
            return h;
        }

        public static BatteryHealth Read(bool demo) {
            if (demo) return Demo();

            BatteryHealth h = new BatteryHealth { ReadAt = DateTime.Now };
            try {
                uint rc;
                byte[] data = Bios.TryCall(Bios.CMD_BIOS_READ, OP_BATTERY_INFO, new byte[] { 0 }, 128, out rc);
                if (rc == RC_INVALID_DATA_SIZE)
                    data = Bios.TryCall(Bios.CMD_BIOS_READ, OP_BATTERY_INFO, new byte[] { 0, 0, 0, 0 }, 128, out rc);
                if (rc == 0 && data.Length >= 78) h = Parse(data);
                else if (rc != 0) Log.Write("battery: BIOS 0x07 returned rc=" + rc);
            } catch (Exception ex) {
                Log.Write("battery: BIOS 0x07 failed: " + ex.Message);
            }

            bool onBatt; int pct;
            if (Power.TryRead(out onBatt, out pct)) {
                h.HasPowerStatus = true;
                h.OnBattery = onBatt;
                h.ChargePercent = pct;
            }

            ReadAdaptiveExtender(h);
            return h;
        }

        static void ReadAdaptiveExtender(BatteryHealth h) {
            try {
                using (var s = new ManagementObjectSearcher("root\\HP\\InstrumentedBIOS",
                    "SELECT Name, CurrentValue FROM HP_BIOSEnumeration WHERE Name='Adaptive Battery Extender' OR Name='Adaptive Battery Extender Status'")) {
                    foreach (ManagementObject mo in s.Get()) {
                        using (mo) {
                            string name = mo["Name"] as string;
                            string val = mo["CurrentValue"] as string;
                            if (string.IsNullOrEmpty(name) || string.IsNullOrEmpty(val)) continue;
                            val = val.Trim();
                            if (name.Equals("Adaptive Battery Extender", StringComparison.OrdinalIgnoreCase))
                                h.AdaptiveExtender = val;
                            else if (name.Equals("Adaptive Battery Extender Status", StringComparison.OrdinalIgnoreCase))
                                h.AdaptiveExtenderStatus = val;
                        }
                    }
                }
            } catch {
                // Not all boards expose root\HP\InstrumentedBIOS or these settings; omit silently.
            }
        }

        static BatteryHealth Demo() {
            var h = new BatteryHealth {
                Valid = true,
                IsDemo = true,
                HasPowerStatus = true,
                OnBattery = false,
                ChargePercent = 82,
                DesignCapacityMah = 5380,
                FullChargeCapacityMah = 5110,
                RemainingCapacityMah = 4190,
                DesignVoltageMv = 15440,
                VoltageMv = 16180,
                CurrentMa = 0,
                CycleCount = 38,
                TemperatureC = 28.6,
                CellVoltagesMv = new int[] { 4046, 4044, 4045, 4045 },
                SerialNumber = "01234 2025/08/14",
                Manufacturer = "HP",
                CtLabel = "6PQ1234567890",
                BatteryCountSupported = 1,
                AdaptiveExtender = "Enabled",
                AdaptiveExtenderStatus = "Activated",
                ReadAt = DateTime.Now
            };
            double v = h.DesignVoltageMv / 1000.0;
            h.DesignCapacityWh = (h.DesignCapacityMah * v) / 1000.0;
            h.FullChargeCapacityWh = (h.FullChargeCapacityMah * v) / 1000.0;
            h.HealthPercent = (h.FullChargeCapacityMah * 100.0) / h.DesignCapacityMah;
            return h;
        }
    }
}
