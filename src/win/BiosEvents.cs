// SPDX-License-Identifier: GPL-3.0-or-later
// Ohman, Windows only: the firmware's own events (the OMEN key, the backlight key, AC changes), which arrive
// here as the WMI event root\wmi:hpqBEvnt. src\linux\BiosEvents.cs is the same class for Linux. What an event
// means is shared and lives in Engine.OnBiosEvent.
using System;
using System.Management;
using System.Threading;

namespace Ohman {
    sealed class BiosEvents : IDisposable {
        /// <summary>What the log calls the source of these events.</summary>
        public const string Name = "hpqBEvnt";
        const int RetryMs = 10000;
        readonly object sync = new object();
        ManagementEventWatcher watcher;
        Action<uint, uint> handler;
        Timer again;
        bool disposed;

        /// <summary>Start listening. Throws when the events cannot be had; the caller logs that and carries on.</summary>
        public static BiosEvents Start(Action<uint, uint> onEvent) {
            var b = new BiosEvents { handler = onEvent };
            b.again = new Timer(delegate { b.Resubscribe(); }, null, Timeout.Infinite, Timeout.Infinite);
            try { b.Subscribe(); } catch { b.again.Dispose(); throw; }
            return b;
        }

        void Subscribe() {
            var w = new ManagementEventWatcher(new ManagementScope("root\\wmi"), new WqlEventQuery("SELECT * FROM hpqBEvnt"));
            w.EventArrived += Arrived;
            w.Stopped += Ended;
            try { w.Start(); } catch { w.Stopped -= Ended; w.Dispose(); throw; }
            lock (sync) {
                if (!disposed) { watcher = w; return; }
            }
            Drop(w);
        }

        /// <summary>The subscription ended without being asked to: the WMI service was restarted or crashed. Nothing
        /// brings it back by itself, and the OMEN key and the Fn backlight key stayed dead until the next start.</summary>
        void Ended(object s, StoppedEventArgs e) {
            lock (sync) {
                if (disposed || !ReferenceEquals(s, watcher)) return;
                watcher = null;
                again.Change(RetryMs, Timeout.Infinite);
            }
            Log.Write(Name + ": the subscription ended (" + e.Status + "); subscribing again");
        }
        void Resubscribe() {
            try { Subscribe(); Log.Write(Name + ": subscribed again"); }
            catch { lock (sync) if (!disposed) again.Change(RetryMs * 3, Timeout.Infinite); }
        }
        void Drop(ManagementEventWatcher w) {
            w.Stopped -= Ended;
            w.EventArrived -= Arrived;
            w.Stop();
            w.Dispose();
        }

        void Arrived(object s, EventArrivedEventArgs e) {
            uint id = 0, data = 0;
            try { id = Convert.ToUInt32(e.NewEvent["EventID"]); data = Convert.ToUInt32(e.NewEvent["EventData"]); } catch { return; }
            handler(id, data);
        }

        public void Dispose() {
            ManagementEventWatcher w;
            lock (sync) { disposed = true; w = watcher; watcher = null; again.Dispose(); }
            if (w != null) Drop(w);
        }
    }
}
