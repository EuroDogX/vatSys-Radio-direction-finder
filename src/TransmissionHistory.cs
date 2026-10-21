using System;
using System.Collections.Generic;
using System.Globalization;

namespace RDF.VatSys.Plugin
{
    /// <summary>
    /// One voice transmission that has been observed: who keyed up, on which frequency, and when.
    ///
    /// Instances are created only by the plugin and are immutable, so a consumer can keep them
    /// around without the history changing underneath.
    /// </summary>
    public sealed class TransmissionRecord
    {
        internal TransmissionRecord(string callsign, string frequencyName, uint frequency, DateTime startedUtc)
        {
            // Normalised here as well as in the tracker: AFV reports callsigns verbatim, so a
            // consumer must never have to strip stray whitespace before comparing or displaying
            // what this API hands out.
            Callsign = callsign == null ? string.Empty : callsign.Trim();
            FrequencyName = frequencyName == null ? string.Empty : frequencyName.Trim();
            Frequency = frequency;
            StartedUtc = startedUtc;
        }

        /// <summary>The voice callsign, without surrounding whitespace; an observer keeps its suffix.</summary>
        public string Callsign { get; private set; }

        /// <summary>The vatSys name of the frequency, for example "EGLL_N_TWR"; empty when unnamed.</summary>
        public string FrequencyName { get; private set; }

        /// <summary>The frequency in Hz, or 0 when vatSys reported none.</summary>
        public uint Frequency { get; private set; }

        /// <summary>The frequency in MHz notation, for example "121.650".</summary>
        public string FrequencyText
        {
            get { return FrequencyFormat.Format(Frequency); }
        }

        /// <summary>UTC time at which the transmission was first seen by the plugin.</summary>
        public DateTime StartedUtc { get; private set; }

        /// <summary>Readable form, for example "CCA174 on EGLL_N_TWR".</summary>
        public override string ToString()
        {
            return Callsign + " on " + (string.IsNullOrEmpty(FrequencyName) ? FrequencyText : FrequencyName);
        }
    }

    /// <summary>
    /// Keeps the last few stations heard, most recent first.
    ///
    /// A station is listed **once**. A new entry appears when a station *starts* talking on a
    /// frequency, not on every poll: the station has to be absent from the previous observation to
    /// count as a new transmission, so a long transmission is one entry. When the same station
    /// talks again its existing entry is moved to the front and refreshed with the new frequency —
    /// with ZBAA_TWR for example, CCA1 then CCA2 then CCA1 again ends up as "CCA1, CCA2", not as
    /// three entries.
    ///
    /// The history is written by the polling thread and read by whoever asks through
    /// <see cref="RdfApi"/>, hence the lock; readers always get a copy.
    /// </summary>
    internal sealed class TransmissionHistory
    {
        private readonly object sync = new object();
        private readonly HashSet<string> active = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        private readonly List<TransmissionRecord> records = new List<TransmissionRecord>();
        private readonly int capacity;

        internal TransmissionHistory(int capacity)
        {
            this.capacity = Math.Max(1, capacity);
        }

        internal int Capacity
        {
            get { return capacity; }
        }

        /// <summary>The recorded transmissions, newest first. Never null.</summary>
        internal TransmissionRecord[] Recent
        {
            get
            {
                lock (sync)
                {
                    return records.ToArray();
                }
            }
        }

        internal void Clear()
        {
            lock (sync)
            {
                records.Clear();
                active.Clear();
            }
        }

        /// <summary>Feeds one fresh snapshot in and records the transmissions that just started.</summary>
        internal void Observe(TransmissionSnapshot snapshot)
        {
            if (snapshot == null)
            {
                return;
            }

            var now = DateTime.UtcNow;

            lock (sync)
            {
                var stations = snapshot.Stations;
                var stillActive = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                var started = new List<TransmissionRecord>();

                for (var i = 0; i < stations.Count; i++)
                {
                    var station = stations[i];
                    if (station == null || string.IsNullOrEmpty(station.Callsign))
                    {
                        continue;
                    }

                    var key = Key(station.Callsign, station.Frequency);
                    stillActive.Add(key);

                    if (active.Contains(key))
                    {
                        // Already talking: the same transmission, not a new one.
                        continue;
                    }

                    started.Add(new TransmissionRecord(station.Callsign, station.FrequencyName, station.Frequency, now));
                }

                if (started.Count > 0)
                {
                    // Several stations can start within one poll. They are promoted from the end so
                    // that the first one in snapshot order ends up in front; Promote() moves a
                    // station that is already known to the front instead of adding it twice.
                    for (var i = started.Count - 1; i >= 0; i--)
                    {
                        Promote(started[i]);
                    }
                }

                active.Clear();
                foreach (var key in stillActive)
                {
                    active.Add(key);
                }
            }
        }

        /// <summary>
        /// Puts one station at the front of the list, replacing its previous entry if it had one.
        ///
        /// A station is listed once: talking again does not add a second entry, it moves the
        /// existing one to the front and refreshes it with the frequency of the new transmission,
        /// so the list reads "the stations heard most recently, and where each of them was last
        /// heard". Called with the lock held.
        /// </summary>
        private void Promote(TransmissionRecord record)
        {
            for (var i = 0; i < records.Count; i++)
            {
                if (string.Equals(records[i].Callsign, record.Callsign, StringComparison.OrdinalIgnoreCase))
                {
                    records.RemoveAt(i);
                    break;
                }
            }

            records.Insert(0, record);

            if (records.Count > capacity)
            {
                records.RemoveRange(capacity, records.Count - capacity);
            }
        }

        /// <summary>
        /// Identity of one transmission being in progress: the callsign plus the frequency, so the
        /// same aircraft switching frequency counts as a new transmission. Only used to notice when
        /// a station starts talking; the list itself is keyed by callsign alone.
        /// </summary>
        private static string Key(string callsign, uint frequency)
        {
            return callsign.Trim() + "\u0001" + frequency.ToString(CultureInfo.InvariantCulture);
        }
    }

    /// <summary>
    /// Read-only API for other vatSys plugins: the callsigns that transmitted most recently and the
    /// frequency each of them was heard on.
    ///
    /// The plugin needs no cooperation from vatSys to be discovered; a consumer loads the type by
    /// name from the plugin assembly (its name is "Radio direction finder") and calls the static
    /// members, for example:
    ///
    /// <code>
    /// var assembly = Array.Find(AppDomain.CurrentDomain.GetAssemblies(),
    ///     a =&gt; a.GetName().Name == "Radio direction finder");
    /// var api  = assembly == null ? null : assembly.GetType("RDF.VatSys.Plugin.RdfApi");
    /// var get  = api == null ? null : api.GetMethod("GetRecentTransmissions", Type.EmptyTypes);
    /// var list = get == null ? null : (Array)get.Invoke(null, null);
    /// </code>
    ///
    /// Every member is safe to call from any thread, works before the plugin has seen a
    /// transmission, and returns an empty array rather than null.
    /// </summary>
    public static class RdfApi
    {
        /// <summary>Incremented when a member changes shape or meaning.</summary>
        public const int ApiVersion = 1;

        /// <summary>How many transmissions are remembered.</summary>
        public const int HistoryCapacity = 10;

        /// <summary>
        /// The stations heard most recently, newest first, at most <see cref="HistoryCapacity"/>
        /// of them. Each callsign appears once. Never null; empty when nothing has been heard yet.
        /// </summary>
        public static TransmissionRecord[] GetRecentTransmissions()
        {
            return GetRecentTransmissions(HistoryCapacity);
        }

        /// <summary>The most recent <paramref name="count"/> stations, newest first.</summary>
        public static TransmissionRecord[] GetRecentTransmissions(int count)
        {
            if (count <= 0)
            {
                return new TransmissionRecord[0];
            }

            var history = HistoryOrNull;
            if (history == null)
            {
                return new TransmissionRecord[0];
            }

            var records = history.Recent;
            if (count >= records.Length)
            {
                return records;
            }

            var slice = new TransmissionRecord[count];
            Array.Copy(records, slice, count);
            return slice;
        }

        /// <summary>
        /// The callsigns of the recent stations, most recent first. Each callsign appears once;
        /// a station that talks again moves to the front rather than being listed twice.
        /// </summary>
        public static string[] GetRecentCallsigns()
        {
            var records = GetRecentTransmissions();
            var callsigns = new string[records.Length];
            for (var i = 0; i < records.Length; i++)
            {
                callsigns[i] = records[i].Callsign;
            }

            return callsigns;
        }

        /// <summary>Forgets every recorded station.</summary>
        public static void ClearRecentTransmissions()
        {
            var history = HistoryOrNull;
            if (history != null)
            {
                history.Clear();
            }
        }

        private static TransmissionHistory HistoryOrNull
        {
            get
            {
                var plugin = RdfPlugin.Instance;
                if (plugin == null)
                {
                    return null;
                }

                var tracker = plugin.Tracker;
                return tracker == null ? null : tracker.History;
            }
        }
    }
}
