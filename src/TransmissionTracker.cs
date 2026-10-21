using System;
using System.Collections.Generic;
using vatsys;

namespace RDF.VatSys.Plugin
{
    /// <summary>
    /// A station that is currently transmitting, as reported by the built in AFV client.
    /// </summary>
    internal sealed class TransmittingStation
    {
        internal TransmittingStation(string callsign, string frequencyName, uint frequency, bool onActiveTransmitFrequency)
        {
            Callsign = callsign;
            FrequencyName = frequencyName;
            Frequency = frequency;
            OnActiveTransmitFrequency = onActiveTransmitFrequency;
        }

        internal string Callsign { get; private set; }

        internal string FrequencyName { get; private set; }

        internal uint Frequency { get; private set; }

        /// <summary>True when one of our own frequencies with TX enabled carries this station.</summary>
        internal bool OnActiveTransmitFrequency { get; private set; }
    }

    /// <summary>
    /// Immutable snapshot of every station that is currently transmitting on a frequency
    /// the controller has selected, plus a callsign lookup with the observer suffix rule
    /// used by the classic RDF plugin.
    /// </summary>
    internal sealed class TransmissionSnapshot
    {
        internal static readonly TransmissionSnapshot Empty = new TransmissionSnapshot(
            new List<TransmittingStation>(),
            new Dictionary<string, TransmittingStation>(StringComparer.OrdinalIgnoreCase),
            new Dictionary<string, List<TransmittingStation>>(StringComparer.OrdinalIgnoreCase));

        internal TransmissionSnapshot(
            List<TransmittingStation> stations,
            Dictionary<string, TransmittingStation> byCallsign,
            Dictionary<string, List<TransmittingStation>> byStrippedCallsign)
        {
            Stations = stations;
            ByCallsign = byCallsign;
            ByStrippedCallsign = byStrippedCallsign;
        }

        internal List<TransmittingStation> Stations { get; private set; }

        internal Dictionary<string, TransmittingStation> ByCallsign { get; private set; }

        /// <summary>
        /// Voice callsigns of observers ("ABC123A") also answer for the aircraft callsign
        /// ("ABC123"), for the dual pilot / observer case.
        /// </summary>
        internal Dictionary<string, List<TransmittingStation>> ByStrippedCallsign { get; private set; }

        internal int Count
        {
            get { return Stations.Count; }
        }

        internal bool IsEmpty
        {
            get { return Stations.Count == 0; }
        }

        /// <summary>Finds a transmitting station for an aircraft callsign.</summary>
        internal TransmittingStation Find(string callsign)
        {
            if (string.IsNullOrEmpty(callsign))
            {
                return null;
            }

            TransmittingStation station;
            if (ByCallsign.TryGetValue(callsign, out station))
            {
                return station;
            }

            if (callsign.Length > 1)
            {
                List<TransmittingStation> candidates;
                var stripped = callsign.Substring(0, callsign.Length - 1);
                if (ByStrippedCallsign.TryGetValue(stripped, out candidates) && candidates.Count > 0)
                {
                    return candidates[0];
                }
            }

            return null;
        }
    }

    /// <summary>
    /// Polls <see cref="Audio.VSCSFrequencies"/> and turns it into an immutable snapshot.
    /// vatSys does not raise an event when the receiving callsign list of a frequency changes,
    /// so the state is read on demand and cached for a short interval.
    /// </summary>
    internal sealed class TransmissionTracker
    {
        private readonly object _sync = new object();
        private readonly TransmissionHistory _history = new TransmissionHistory(RdfApi.HistoryCapacity);
        private volatile TransmissionSnapshot _current = TransmissionSnapshot.Empty;
        private volatile TransmissionSnapshot _previous = TransmissionSnapshot.Empty;
        private long _lastRefreshTicks;
        private long _lastNonEmptyTicks;
        private int _intervalMilliseconds = 100;
        private int _historyHoldMilliseconds = 1500;

        internal void Configure(int intervalMilliseconds)
        {
            Configure(intervalMilliseconds, _historyHoldMilliseconds);
        }

        internal void Configure(int intervalMilliseconds, int historyHoldMilliseconds)
        {
            _intervalMilliseconds = Math.Max(20, intervalMilliseconds);
            _historyHoldMilliseconds = Math.Max(0, historyHoldMilliseconds);
        }

        /// <summary>Current transmissions; refreshed at most once per configured interval.</summary>
        internal TransmissionSnapshot Current
        {
            get
            {
                RefreshIfStale();
                return _current;
            }
        }

        /// <summary>`n        /// The most recent non empty snapshot. It keeps the "!" label item visible for a moment`n        /// after a transmission ends, so the label does not flicker with every PTT press.`n        /// </summary>
        internal TransmissionSnapshot Previous
        {
            get { return _previous; }
        }

        /// <summary>
        /// The rolling list of the last few transmissions, published to other plugins through
        /// <see cref="RdfApi"/>.
        /// </summary>
        internal TransmissionHistory History
        {
            get { return _history; }
        }

        internal void RefreshIfStale()
        {
            var now = DateTime.UtcNow.Ticks;
            var elapsedMilliseconds = (now - _lastRefreshTicks) / TimeSpan.TicksPerMillisecond;
            if (elapsedMilliseconds >= 0 && elapsedMilliseconds < _intervalMilliseconds)
            {
                return;
            }

            Refresh();
        }

        internal void Refresh()
        {
            lock (_sync)
            {
                _lastRefreshTicks = DateTime.UtcNow.Ticks;
                var snapshot = Read();
                _current = snapshot;

                // Feed the rolling history with every fresh snapshot: it records the transmissions
                // that just started, which is what other plugins read through RdfApi.
                _history.Observe(snapshot);

                if (!snapshot.IsEmpty)
                {
                    _previous = snapshot;
                    _lastNonEmptyTicks = _lastRefreshTicks;
                }
                else
                {
                    var heldMilliseconds = (_lastRefreshTicks - _lastNonEmptyTicks) / TimeSpan.TicksPerMillisecond;
                    if (_lastNonEmptyTicks == 0 || heldMilliseconds > _historyHoldMilliseconds)
                    {
                        _previous = TransmissionSnapshot.Empty;
                    }
                }
            }
        }


        private TransmissionSnapshot Read()
        {
            var stations = new List<TransmittingStation>();
            var byCallsign = new Dictionary<string, TransmittingStation>(StringComparer.OrdinalIgnoreCase);
            var byStripped = new Dictionary<string, List<TransmittingStation>>(StringComparer.OrdinalIgnoreCase);

            try
            {
                var frequencies = Audio.VSCSFrequencies;
                if (frequencies == null)
                {
                    return TransmissionSnapshot.Empty;
                }

                for (var i = 0; i < frequencies.Count; i++)
                {
                    var frequency = frequencies[i];
                    if (frequency == null)
                    {
                        continue;
                    }

                    // The callsign list is only trusted while vatSys itself says this frequency is
                    // listening AND hearing somebody right now.
                    //
                    // Both flags are needed, and the reason is the same for both:
                    //
                    // * `ReceivingCallsigns` is written in exactly one place, the AFV callback
                    //   (AFV.cs:508). That callback stops arriving for a transceiver that stopped
                    //   listening, so the list keeps its last content forever - switching RX off
                    //   while someone was keyed froze that caller's callsign in the list.
                    // * Switching RX off only clears the `Receiving` flag (VSCSFrequency.cs:82-85);
                    //   the list is untouched. Switching RX back on therefore made the frozen
                    //   callsign look like a live transmission again, which drew a circle for a
                    //   station that had long stopped talking.
                    //
                    // `Receiving` is set from the same AFV callback as the list (AFV.cs:509-516:
                    // true when the reported list is non-empty, false when it is empty), so it is
                    // the authoritative "somebody is being heard right now". Requiring it means the
                    // circles follow what vatSys considers audible: closing a frequency stops them
                    // at once, and reopening it shows nothing until a caller actually keys up again.
                    if (!frequency.Receive || !frequency.Receiving)
                    {
                        continue;
                    }

                    var receiving = frequency.ReceivingCallsigns;
                    if (receiving == null || receiving.Count == 0)
                    {
                        continue;
                    }

                    var frequencyName = frequency.Name;
                    var frequencyValue = frequency.Frequency;
                    var onActiveTransmitFrequency = frequency.Transmit;

                    for (var j = 0; j < receiving.Count; j++)
                    {
                        var callsign = receiving[j];
                        if (string.IsNullOrEmpty(callsign))
                        {
                            continue;
                        }

                        callsign = callsign.Trim();
                        if (callsign.Length == 0)
                        {
                            continue;
                        }

                        var station = new TransmittingStation(callsign, frequencyName, frequencyValue, onActiveTransmitFrequency);

                        TransmittingStation existing;
                        if (byCallsign.TryGetValue(callsign, out existing))
                        {
                            if (existing.OnActiveTransmitFrequency || !onActiveTransmitFrequency)
                            {
                                continue;
                            }
                        }

                        byCallsign[callsign] = station;
                        stations.Add(station);

                        if (callsign.Length > 1 && callsign[callsign.Length - 1] >= 'A' && callsign[callsign.Length - 1] <= 'Z')
                        {
                            var stripped = callsign.Substring(0, callsign.Length - 1);
                            List<TransmittingStation> list;
                            if (!byStripped.TryGetValue(stripped, out list))
                            {
                                list = new List<TransmittingStation>();
                                byStripped[stripped] = list;
                            }
                            list.Add(station);
                        }
                    }
                }
            }
            catch
            {
                // The frequency state is not readable right now; keep the last good snapshot.
                return _current;
            }

            if (stations.Count == 0)
            {
                return TransmissionSnapshot.Empty;
            }

            return new TransmissionSnapshot(stations, byCallsign, byStripped);
        }
    }
}
