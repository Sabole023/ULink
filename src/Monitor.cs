using System;
using System.Collections.Generic;
using System.Threading;

namespace ULink
{
    /// <summary>One row for the UI.</summary>
    class Item
    {
        public string Id, Name, Link, Problem; public Kind Kind; public Link Group; public Power Power;
        public int? Percent, RawTemp; public double? Celsius;
        public double? Minutes;                 // to empty, or to full while Filling
        public double? Unplugged;               // to empty if the cable were pulled now
        public double Exact, Error; public bool Learned, Playing, Cable, Filling;
        public bool IsPad { get { return Kind == Kind.Pad; } }
        public bool Low { get { return Percent <= 20 && Power == Power.Discharging; } }
        public string Time { get { return Minutes == null ? null : Span(Minutes.Value); } }
        public static string Span(double min) { int m = (int)Math.Round(min); string h = L.T("h ", " giờ "), p = L.T("m", " phút"); return m < 60 ? m + p : m / 60 + h + m % 60 + p; }
    }

    class Monitor
    {
        class Pair { public Estimator Down; }
        class PadTrack { public PadBattery Battery = new PadBattery(); public PadState Last; public DateTime Active = DateTime.MinValue, Saved; }

        readonly Store store; readonly Dictionary<string, Pair> est = new Dictionary<string, Pair>(); readonly Dictionary<string, PadTrack> tracks = new Dictionary<string, PadTrack>();
        readonly DualSenseReader pads = new DualSenseReader(); readonly AutoResetEvent wake = new AutoResetEvent(false);
        volatile bool stop; volatile bool rescan = true;
        public event Action<List<Item>> Changed;

        public Monitor(Store s) { store = s; }
        public void Start() { new Thread(Loop) { IsBackground = true, Name = "poll" }.Start(); }
        public void Stop() { stop = true; wake.Set(); }
        public void Wake() { rescan = true; wake.Set(); }

        void Loop()
        {
            var others = new List<Item>(); DateTime nextScan = DateTime.MinValue;
            while (!stop)
            {
                var items = new List<Item>(); DateTime now = DateTime.UtcNow;
                try { foreach (var p in pads.ReadAll(store.Flag("fullmode", true))) items.Add(Pad(p, DateTime.UtcNow)); }
                catch (Exception e) { Program.Log(e); }
                if (rescan || now >= nextScan)
                {
                    rescan = false; nextScan = now.AddSeconds(30);
                    try { var l = new List<Item>(); foreach (var o in OtherDevices.Read()) l.Add(Other(o, DateTime.UtcNow)); others = l; }
                    catch (Exception e) { Program.Log(e); }
                }
                items.AddRange(others);
                if (stop) return;
                var c = Changed; if (c != null) c(items);
                if (wake.WaitOne(2000)) { Thread.Sleep(1000); wake.Reset(); } // let plug/unplug bursts settle
            }
        }

        public Item Pad(PadReading r, DateTime now)
        {
            var it = new Item { Id = r.Id, Name = r.Name, Kind = Kind.Pad, Problem = r.Problem, Power = Power.Error };
            if (r.State == null) return it;
            PadState s = r.State;
            it.Link = s.Bluetooth ? "Bluetooth" : "USB"; it.Power = s.Power; it.Cable = s.Cable; it.RawTemp = s.RawTemp; it.Celsius = store.Celsius(r.Id, s.RawTemp);
            if (s.Power == Power.Error) { it.Problem = L.T("The controller reports a battery or charging fault", "Tay cầm báo lỗi pin hoặc sạc"); return it; }

            PadTrack t; if (!tracks.TryGetValue(r.Id, out t)) { tracks[r.Id] = t = new PadTrack(); t.Battery.Load(store.Get("pad." + r.Id)); }
            if (s.InUse(t.Last)) t.Active = now; t.Last = s;
            it.Playing = (now - t.Active).TotalSeconds < 60;
            bool charging = s.Power == Power.Charging; PadBattery b = t.Battery;
            bool learned = b.Update(now, s.Level, charging, s.Power == Power.Full, it.Playing);
            if (learned || (now - t.Saved).TotalSeconds > 60) { store.Set("pad." + r.Id, b.Save()); t.Saved = now; }

            it.Exact = b.Percent; it.Percent = (int)Math.Round(b.Percent); it.Error = b.Error; it.Learned = b.Learned;
            if (s.Power == Power.Full) it.Unplugged = b.MinutesToEmpty(false);
            else if (charging) { it.Minutes = b.MinutesToFull(); it.Filling = it.Minutes != null; if (!it.Filling) it.Minutes = b.MinutesToEmpty(true); it.Unplugged = b.MinutesToEmpty(false); }
            else it.Minutes = b.MinutesToEmpty(false);
            return it;
        }

        public Item Other(OtherDevice o, DateTime now)
        {
            var it = new Item { Id = o.Id, Name = o.Name, Kind = o.Kind, Percent = o.Percent, Group = o.Link, Link = o.Link == ULink.Link.Bluetooth ? "Bluetooth" : o.Link == ULink.Link.Wireless ? "2.4 GHz" : "USB" };
            if (!o.Percent.HasValue) return it;
            Estimator e; Pair p;
            if (!est.TryGetValue(o.Id, out p))
            {
                est[o.Id] = p = new Pair { Down = new Estimator(false, 1, 0) };
                p.Down.MinPerPct = store.Num("down." + o.Id, 0); p.Down.Samples = (int)store.Num("downN." + o.Id, 0);
            }
            e = p.Down;
            if (e.Update(now, o.Percent.Value)) { store.Set("down." + o.Id, e.MinPerPct); store.Set("downN." + o.Id, e.Samples); }
            it.Minutes = e.Minutes(); it.Learned = e.Learned;
            return it;
        }
    }
}
