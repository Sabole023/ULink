using System;
using System.Collections.Generic;

namespace ULink
{
    enum Power { Discharging, Charging, Full, Error }

    /// <summary>What one full DualSense input report says about power and temperature.</summary>
    class PadState
    {
        public int Level;       // 0..10, the controller only reports steps of 10 %
        public Power Power;
        public int RawTemp;     // signed byte, unit not documented by Sony
        public bool Bluetooth, Cable;
        byte[] input;           // sticks, triggers, buttons, motion

        /// <summary>Middle of the reported step, the same rule the Linux driver uses.</summary>
        public int Percent { get { return Power == Power.Full ? 100 : Math.Min(Level * 10 + 5, 100); } }

        /// <summary>Returns null when the report is not a full one (or is corrupt).</summary>
        public static PadState Parse(byte[] r)
        {
            if (r == null || r.Length < 64) return null;
            int o; bool bt;
            if (r[0] == 0x31 && r.Length >= 78)
            {
                uint want = (uint)(r[74] | r[75] << 8 | r[76] << 16 | r[77] << 24);
                if (Crc(r, 74) != want) return null;
                o = 2; bt = true;
            }
            else if (r[0] == 0x01 && r.Length == 64) { o = 1; bt = false; }
            else return null; // short Bluetooth report 0x01: carries no battery data

            byte s = r[o + 52];
            var p = new PadState { Bluetooth = bt, RawTemp = (sbyte)r[o + 31], Level = Math.Min(s & 15, 10) };
            p.Cable = !bt || (r[o + 53] & 0x30) != 0; // USB data, or power while on Bluetooth
            p.input = new byte[21]; Array.Copy(r, o, p.input, 0, 21);
            switch (s >> 4)
            {
                case 0: p.Power = Power.Discharging; break;
                case 1: p.Power = Power.Charging; break;
                case 2: p.Power = Power.Full; p.Level = 10; break;
                default: p.Power = Power.Error; break;
            }
            return p;
        }

        /// <summary>True when somebody is holding or using the controller, judged against the previous reading.</summary>
        public bool InUse(PadState before)
        {
            byte[] a = input;
            if ((a[7] & 15) != 8 || a[7] >> 4 != 0 || a[8] != 0 || (a[9] & 7) != 0 || a[4] > 10 || a[5] > 10) return true;
            for (int i = 0; i < 4; i++) if (Math.Abs(a[i] - 128) > 40 || (before != null && Math.Abs(a[i] - before.input[i]) > 10)) return true;
            for (int i = 15; i < 21; i += 2) if (Math.Abs((int)(short)(a[i] | a[i + 1] << 8)) > 200) return true; // turning in the hands
            return false;
        }

        /// <summary>CRC-32 over the 0xA1 header byte plus the first n bytes.</summary>
        public static uint Crc(byte[] d, int n)
        {
            uint c = 0xFFFFFFFF;
            for (int i = -1; i < n; i++)
            {
                c ^= i < 0 ? (byte)0xA1 : d[i];
                for (int k = 0; k < 8; k++) c = (c & 1) != 0 ? c >> 1 ^ 0xEDB88320 : c >> 1;
            }
            return ~c;
        }
    }

    class PadReading { public string Id, Name; public PadState State; public string Problem; }

    /// <summary>Opens each controller briefly, takes one fresh report, closes it again.</summary>
    class DualSenseReader
    {
        readonly Dictionary<string, string> ids = new Dictionary<string, string>();

        public static bool IsDualSense(string id)
        {
            id = id.ToLowerInvariant();
            return id.Contains("054c") && (id.Contains("pid_0ce6") || id.Contains("pid&0ce6") || id.Contains("pid_0df2") || id.Contains("pid&0df2"));
        }

        public List<PadReading> ReadAll(bool allowFullMode)
        {
            var list = new List<PadReading>();
            foreach (string path in Native.HidPaths())
            {
                if (!IsDualSense(path)) continue;
                var r = Read(path, allowFullMode);
                // Same controller on cable and Bluetooth at once: keep one row, prefer the readable one.
                int same = list.FindIndex(x => x.Id == r.Id);
                if (same < 0) list.Add(r); else if (list[same].State == null) list[same] = r;
            }
            return list;
        }

        PadReading Read(string path, bool allowFullMode)
        {
            var res = new PadReading { Id = path, Name = path.ToLowerInvariant().Contains("0df2") ? "DualSense Edge" : "DualSense" };
            IntPtr h = Native.CreateFileW(path, 0xC0000000, 3, IntPtr.Zero, 3, 0x40000000, IntPtr.Zero);
            if (h == new IntPtr(-1))
            {
                res.Problem = L.T("Another app is holding the controller", "Ứng dụng khác đang giữ tay cầm");
                string known; if (ids.TryGetValue(path, out known)) res.Id = known;
                return res;
            }
            try
            {
                int inLen = 78, featLen = 64; IntPtr pp;
                if (Native.HidD_GetPreparsedData(h, out pp))
                {
                    var caps = new ushort[32];
                    Native.HidP_GetCaps(pp, caps); Native.HidD_FreePreparsedData(pp);
                    if (caps[2] > 0) inLen = caps[2];
                    if (caps[4] > 0) featLen = caps[4];
                }
                res.Id = PadId(h, path, featLen);

                bool asked = false; DateTime end = DateTime.UtcNow.AddSeconds(2);
                while (DateTime.UtcNow < end)
                {
                    byte[] r = Native.ReadReport(h, inLen, 500);
                    if (r == null) continue;
                    res.State = PadState.Parse(r);
                    if (res.State != null) return res;
                    if (r[0] == 0x01 && !asked)
                    {
                        if (!allowFullMode) { res.Problem = L.T("Turn on battery reading over Bluetooth in Settings", "Hãy bật đọc pin qua Bluetooth trong Cài đặt"); return res; }
                        // Reading the calibration report makes the controller send full reports.
                        var f = new byte[Math.Max(featLen, 41)]; f[0] = 0x05;
                        Native.HidD_GetFeature(h, f, f.Length); asked = true;
                    }
                }
                res.Problem = L.T("Waiting for the controller", "Đang chờ tay cầm gửi dữ liệu");
                return res;
            }
            finally { Native.CloseHandle(h); }
        }

        string PadId(IntPtr h, string path, int featLen)
        {
            string id;
            if (ids.TryGetValue(path, out id)) return id;
            var f = new byte[Math.Max(featLen, 20)]; f[0] = 0x09; // pairing info: MAC in bytes 1..6
            if (!Native.HidD_GetFeature(h, f, f.Length)) return path;
            id = "ds-" + BitConverter.ToString(f, 1, 6).Replace("-", "").ToLowerInvariant();
            return ids[path] = id;
        }
    }
}
