using System;
using System.Collections.Generic;
using System.Threading;

namespace ULink
{
    /// <summary>One row for the UI.</summary>
    class Item
    {
        public string Id, Name, Link, Problem; public Kind Kind; public Power Power;
        public int? Percent, RawTemp, Level; public double? Celsius, Minutes; public bool Learned;
        public bool IsPad { get { return Kind == Kind.Pad; } }
        public bool Low { get { return Percent <= 25 && Power == Power.Discharging; } }
        public string Time
        {
            get
            {
                if (Minutes == null) return null;
                int m = (int)Math.Round(Minutes.Value / 5) * 5; // finer than 5 min would be false precision
                return m < 60 ? m + "p" : (m / 60) + "g" + (m % 60).ToString("00");
            }
        }
    }

    class Monitor
    {
        class Pair { public Estimator Down, Up; public Power Mode = Power.Error; }

        readonly Store store; readonly Dictionary<string, Pair> est = new Dictionary<string, Pair>();
        readonly DualSenseReader pads = new DualSenseReader(); readonly AutoResetEvent wake = new AutoResetEvent(false);
        volatile bool stop;
        public event Action<List<Item>> Changed;

        public Monitor(Store s) { store = s; }
        public void Start() { new Thread(Loop) { IsBackground = true, Name = "poll" }.Start(); }
        public void Stop() { stop = true; wake.Set(); }
        public void Wake() { wake.Set(); }

        void Loop()
        {
            while (!stop)
            {
                var items = new List<Item>();
                try { foreach (var p in pads.ReadAll(store.Flag("fullmode", true))) items.Add(Pad(p, DateTime.UtcNow)); }
                catch (Exception e) { Program.Log(e); }
                try { foreach (var o in OtherDevices.Read()) items.Add(Other(o, DateTime.UtcNow)); }
                catch (Exception e) { Program.Log(e); }
                if (stop) return;
                var c = Changed; if (c != null) c(items);
                if (wake.WaitOne(15000)) { Thread.Sleep(1200); wake.Reset(); } // let plug/unplug bursts settle
            }
        }

        Pair For(string id, int step, double down, double up)
        {
            Pair p; if (est.TryGetValue(id, out p)) return p;
            p = new Pair { Down = new Estimator(false, step, down), Up = new Estimator(true, step, up) };
            p.Down.MinPerPct = store.Num("down." + id, 0); p.Down.Samples = (int)store.Num("downN." + id, 0);
            p.Up.MinPerPct = store.Num("up." + id, 0); p.Up.Samples = (int)store.Num("upN." + id, 0);
            return est[id] = p;
        }
        void Feed(Item it, Pair p, int raw, DateTime now)
        {
            if (p.Mode != it.Power) { p.Down.Reset(); p.Up.Reset(); p.Mode = it.Power; }
            if (it.Power != Power.Discharging && it.Power != Power.Charging) return;
            bool up = it.Power == Power.Charging; Estimator e = up ? p.Up : p.Down; string k = up ? "up" : "down";
            if (e.Update(now, raw)) { store.Set(k + "." + it.Id, e.MinPerPct); store.Set(k + "N." + it.Id, e.Samples); }
            it.Minutes = e.Minutes(); it.Learned = e.Learned;
        }

        public Item Pad(PadReading r, DateTime now)
        {
            var it = new Item { Id = r.Id, Name = r.Name, Kind = Kind.Pad, Problem = r.Problem, Power = Power.Error };
            if (r.State == null) return it;
            PadState s = r.State;
            it.Link = s.Bluetooth ? "Bluetooth" : "USB"; it.Power = s.Power; it.RawTemp = s.RawTemp; it.Celsius = store.Celsius(r.Id, s.RawTemp);
            if (s.Power == Power.Error) { it.Problem = "Tay cầm báo lỗi pin / sạc"; return it; }
            it.Percent = s.Percent; it.Level = s.Level;
            // Starting guesses until real steps were timed: 8 h per charge, 3 h to charge.
            Feed(it, For(r.Id, 10, 4.8, 1.8), s.Level * 10, now);
            return it;
        }
        public Item Other(OtherDevice o, DateTime now)
        {
            var it = new Item { Id = o.Id, Name = o.Name, Kind = o.Kind, Percent = o.Percent, Link = o.Bluetooth ? "Bluetooth" : "USB" };
            if (o.Percent.HasValue) Feed(it, For(o.Id, 1, 0, 0), o.Percent.Value, now);
            return it;
        }
    }
}
