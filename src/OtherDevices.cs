using System;
using System.Collections.Generic;

namespace ULink
{
    enum Kind { Pad, Headphones, Watch, Phone, Mouse, Keyboard, Mic, Other }
    enum Link { Bluetooth, Wireless, Wired, Parts }

    class OtherDevice { public string Id, Name; public int? Percent; public Link Link; public Kind Kind; }

    /// <summary>
    /// Lists external USB devices and connected Bluetooth devices. The percentage is the one Windows itself
    /// keeps for a device; most plain USB devices have none and are listed without it.
    /// </summary>
    static class OtherDevices
    {
        static readonly PropKey Battery = new PropKey("104EA319-6EE2-4701-BD47-8DDBF425BBE5", 2);
        static readonly PropKey Connected = new PropKey("83DA6326-97A6-4088-9453-A1923F573B29", 15);
        static readonly PropKey Container = new PropKey("8C7ED206-3F8A-4827-B3AB-AE9E1FAEFC6C", 2);
        static readonly PropKey BusName = new PropKey("540B947E-8B40-45BC-A8A2-6A0B894CBDA2", 4);
        static readonly PropKey FriendlyName = new PropKey("A45C254E-DF1C-4EFD-8020-67D146A850E0", 14);
        static readonly PropKey Desc = new PropKey("A45C254E-DF1C-4EFD-8020-67D146A850E0", 2);
        static readonly PropKey Service = new PropKey("A45C254E-DF1C-4EFD-8020-67D146A850E0", 6);
        static readonly PropKey Class = new PropKey("A45C254E-DF1C-4EFD-8020-67D146A850E0", 9);
        static readonly Guid ThisPc = new Guid("00000000-0000-0000-FFFF-FFFFFFFFFFFF");

        class Group { public string Name, Classes = "", Ids = ""; public int Rank = 9; public int? Pct; public bool Bt, Usb, Pad, Hub; public bool? On; }

        public static List<OtherDevice> Read()
        {
            var groups = new Dictionary<Guid, Group>();
            foreach (string en in new[] { "USB", "BTHENUM", "BTHLE", "BTHLEDEVICE", "BTHHFENUM" })
                foreach (string id in Native.DeviceIds(en))
                {
                    uint node; if (!Native.Locate(id, out node)) continue;
                    byte[] c = Native.Prop(node, Container);
                    if (c == null || c.Length != 16) continue;
                    var guid = new Guid(c);
                    if (guid == ThisPc || guid == Guid.Empty) continue; // built into the computer
                    Group g; if (!groups.TryGetValue(guid, out g)) groups[guid] = g = new Group();

                    if (DualSenseReader.IsDualSense(id)) g.Pad = true;
                    string up = id.ToUpperInvariant();
                    if (en == "USB")
                    {
                        g.Usb = true;
                        if ((Native.PropText(node, Service) ?? "").ToUpperInvariant().StartsWith("USBHUB")) g.Hub = true;
                    }
                    else g.Bt = true;
                    g.Ids += " " + up;
                    g.Classes += " " + Native.PropText(node, Class);

                    byte[] b = Native.Prop(node, Battery);
                    if (b != null && b.Length == 1 && b[0] <= 100) g.Pct = b[0];
                    byte[] on = Native.Prop(node, Connected);
                    if (on != null) g.On = g.On == true || on[0] != 0;

                    // The device node itself carries the best name; its service nodes add suffixes.
                    bool root = up.StartsWith("BTHENUM\\DEV_") || up.StartsWith("BTHLE\\DEV_") || (en == "USB" && !up.Contains("&MI_"));
                    string name = en == "USB" ? Native.PropText(node, BusName) : null;
                    if (string.IsNullOrEmpty(name)) name = Native.PropText(node, FriendlyName);
                    if (string.IsNullOrEmpty(name)) name = Native.PropText(node, Desc);
                    int rank = root ? 0 : 1;
                    if (!string.IsNullOrEmpty(name) && rank < g.Rank) { g.Name = name; g.Rank = rank; }
                }

            var list = new List<OtherDevice>();
            foreach (var kv in groups)
            {
                Group g = kv.Value;
                if (g.Pad || g.Name == null || (g.Hub && g.Pct == null)) continue;
                if (!g.Usb && g.On != true) continue; // paired but not connected right now
                list.Add(new OtherDevice { Id = kv.Key.ToString("N"), Name = g.Name, Percent = g.Pct, Link = g.Usb ? HowLinked(g.Name, g.Classes, g.Ids) : Link.Bluetooth, Kind = Guess(g.Name, g.Classes) });
            }
            list.Sort((a, b) => a.Percent.HasValue != b.Percent.HasValue ? (a.Percent.HasValue ? -1 : 1) : string.Compare(a.Name, b.Name, StringComparison.CurrentCultureIgnoreCase));
            return list;
        }

        /// <summary>Sorts a USB device: a 2.4 GHz receiver, a part of the PC (radio adapters, lighting controllers), or simply wired.</summary>
        public static Link HowLinked(string name, string classes, string ids)
        {
            string n = name.ToLowerInvariant(), c = (classes + " ").ToLowerInvariant();
            if (c.Contains(" bluetooth ") || c.Contains(" net ") || ids.Contains("VID_048D")) return Link.Parts; // 048D: ITE board controllers
            if (Has(n, "wireless", "2.4g", "dongle", "receiver", "lightspeed", "unifying") && !n.Contains("wired")) return Link.Wireless;
            if (Has(n, "bluetooth", "wi-fi", "wifi", "wlan", "adapter", "card reader")) return Link.Parts;
            return Link.Wired;
        }

        public static Kind Guess(string name, string classes)
        {
            string n = name.ToLowerInvariant(), c = classes.ToLowerInvariant();
            if (Has(n, "watch", "band", "garmin", "amazfit", "fitbit")) return Kind.Watch;
            if (Has(n, "microphone", " mic")) return Kind.Mic;
            if (Has(n, "headset", "headphone", "earbud", "buds", "airpods", "tai nghe", "wh-1000", "wf-1000")) return Kind.Headphones;
            if (Has(n, "phone", "galaxy", "pixel", "redmi")) return Kind.Phone;
            if (Has(n, "mouse", "pulsar x", "deathadder", "viper", "superlight", "mx master")) return Kind.Mouse;
            if (n.Contains("keyboard")) return Kind.Keyboard;
            if (c.Contains("wpd")) return Kind.Phone;
            if (c.Contains("media") || c.Contains("audio")) return Kind.Headphones;
            return Kind.Other;
        }
        static bool Has(string s, params string[] w) { foreach (string x in w) if (s.Contains(x)) return true; return false; }
    }
}
