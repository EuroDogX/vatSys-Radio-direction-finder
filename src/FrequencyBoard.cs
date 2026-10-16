using System;
using System.Collections.Generic;
using System.Text;

namespace RDF.VatSys.Plugin
{
    /// <summary>
    /// The model behind the frequencies window: one entry per frequency, in the order vatSys
    /// lists them.
    ///
    /// Only the frequencies that are switched on for receive or transmit are shown, which is what
    /// the controller is actually working: a frequency that is parked in VSCS with both switches
    /// off is not interesting.
    ///
    /// An entry appears as soon as such a frequency exists and is never removed on its own — only
    /// switching it off or removing it from VSCS removes the row. Each entry keeps the callsigns
    /// that were last heard on it, because vatSys clears <c>ReceivingCallsigns</c> the moment a
    /// transmission ends; the callsigns of the last transmission therefore stay on the row and
    /// only stop being highlighted. The highlight belongs to a callsign, not to the row: exactly
    /// the callsigns being received right now are yellow.
    ///
    /// This class holds no UI and does not touch vatSys, so the self test can drive it directly.
    /// </summary>
    internal sealed class FrequencyBoard
    {
        private readonly List<Row> _rows = new List<Row>();

        /// <summary>One row per shown frequency, in VSCS order.</summary>
        internal IList<Row> Rows
        {
            get { return _rows; }
        }

        /// <summary>How many frequencies VSCS holds in total, including the switched off ones.</summary>
        internal int TotalFrequencies { get; private set; }

        /// <summary>
        /// Brings the board in line with the VSCS frequency list: active frequencies get a row,
        /// changed callsigns update the row, and rows vanish when their frequency is switched off
        /// or removed.
        /// </summary>
        internal void Apply(VscsSnapshot snapshot)
        {
            if (snapshot == null || !snapshot.IsAvailable)
            {
                // The list could not be read; keep what is on screen rather than flashing empty.
                return;
            }

            TotalFrequencies = snapshot.Entries.Count;

            for (var i = 0; i < snapshot.Entries.Count; i++)
            {
                var entry = snapshot.Entries[i];

                if (!entry.Receive && !entry.Transmit)
                {
                    // Parked in VSCS, not in use: not shown.
                    continue;
                }

                var row = Find(entry);
                if (row == null)
                {
                    row = new Row(entry.Name, entry.Frequency);
                    _rows.Add(row);
                }

                row.Update(entry.Receiving, entry.ReceivingCallsigns);
            }

            RemoveMissing(snapshot);
        }

        internal void Clear()
        {
            _rows.Clear();
            TotalFrequencies = 0;
        }

        internal Row Find(VscsEntry entry)
        {
            return entry == null ? null : Find(entry.Name, entry.Frequency);
        }

        internal Row Find(string name, uint frequency)
        {
            for (var i = 0; i < _rows.Count; i++)
            {
                if (_rows[i].Matches(name, frequency))
                {
                    return _rows[i];
                }
            }

            return null;
        }

        /// <summary>Drops the rows whose frequency is no longer shown (off, or out of VSCS).</summary>
        private void RemoveMissing(VscsSnapshot snapshot)
        {
            for (var i = _rows.Count - 1; i >= 0; i--)
            {
                var row = _rows[i];
                var found = false;

                for (var j = 0; j < snapshot.Entries.Count; j++)
                {
                    var entry = snapshot.Entries[j];
                    if (!entry.Receive && !entry.Transmit)
                    {
                        continue;
                    }

                    if (row.Matches(entry.Name, entry.Frequency))
                    {
                        found = true;
                        break;
                    }
                }

                if (!found)
                {
                    _rows.RemoveAt(i);
                }
            }
        }

        /// <summary>One frequency row of the window.</summary>
        internal sealed class Row
        {
            private string[] _callsigns = new string[0];
            private readonly HashSet<string> _activeCallsigns = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            internal Row(string name, uint frequency)
            {
                Name = name ?? string.Empty;
                Frequency = frequency;
                Text = FrequencyFormat.Format(frequency);
            }

            /// <summary>The vatSys name of the frequency, for example "SY_GND".</summary>
            internal string Name { get; private set; }

            /// <summary>
            /// The label of the row: the vatSys name, or the frequency itself when vatSys reports
            /// no name for that entry.
            /// </summary>
            internal string Label
            {
                get
                {
                    return string.IsNullOrEmpty(Name) ? FrequencyFormat.Format(Frequency) : Name;
                }
            }

            /// <summary>The frequency in Hz, or 0 when vatSys reported none.</summary>
            internal uint Frequency { get; private set; }

            /// <summary>The line shown in the window, for example "121.700 : CCA174".</summary>
            internal string Text { get; private set; }

            /// <summary>The callsigns last heard on this frequency, in the order vatSys gave them.</summary>
            internal string[] Callsigns
            {
                get { return _callsigns; }
            }

            /// <summary>
            /// The callsigns being received right now. These, and only these, are drawn in the
            /// highlight colour; the callsigns of an earlier transmission stay on the row in the
            /// normal colour.
            /// </summary>
            internal HashSet<string> ActiveCallsigns
            {
                get { return _activeCallsigns; }
            }

            /// <summary>
            /// How many text lines the entry needs, and how many callsigns go on each of them. The
            /// window fills these in, because the answer depends on how much room is left next to
            /// the label: callsigns are placed side by side while they fit and only wrap when the
            /// line is full. Both default to the single line case.
            /// </summary>
            internal int Lines { get; set; }

            /// <summary>Callsigns per line, set by the window. Null means "all on one line".</summary>
            internal int[] PerLine { get; set; }

            /// <summary>True while at least one callsign is being received on this frequency.</summary>
            internal bool Active { get; private set; }

            /// <summary>
            /// The tooltip: the frequency itself, and nothing else. Hovering an entry is only meant
            /// to tell which frequency that line is, so the vatSys name is not repeated.
            /// </summary>
            internal string Tooltip
            {
                get { return FrequencyFormat.Format(Frequency); }
            }

            internal bool Matches(string name, uint frequency)
            {
                if (Frequency != frequency)
                {
                    return false;
                }

                return string.Equals(Name, name ?? string.Empty, StringComparison.OrdinalIgnoreCase);
            }

            /// <summary>
            /// Applies what VSCS reports now.
            ///
            /// vatSys clears <c>ReceivingCallsigns</c> the instant a transmission ends, so the
            /// callsigns have to be latched: an empty list only clears the highlight and leaves the
            /// last callsigns on the row. <paramref name="receiving"/> is vatSys' own flag; while it
            /// is set, every callsign currently reported counts as being received.
            /// </summary>
            internal void Update(bool receiving, string[] receivingCallsigns)
            {
                if (receivingCallsigns == null)
                {
                    receivingCallsigns = new string[0];
                }

                _activeCallsigns.Clear();

                if (receivingCallsigns.Length > 0)
                {
                    // Something is being heard: show it and remember it.
                    _callsigns = receivingCallsigns;
                    Text = BuildText();

                    if (receiving)
                    {
                        for (var i = 0; i < receivingCallsigns.Length; i++)
                        {
                            _activeCallsigns.Add(receivingCallsigns[i]);
                        }
                    }
                }
                else if (receiving && _callsigns.Length > 0)
                {
                    // vatSys says the frequency is being received but reports no callsigns (an HF
                    // channel without squelch, for instance): keep the highlight on what is shown.
                    for (var i = 0; i < _callsigns.Length; i++)
                    {
                        _activeCallsigns.Add(_callsigns[i]);
                    }
                }

                // Nothing heard keeps the previous callsigns on the row, without the highlight.
                Active = _activeCallsigns.Count > 0;
            }

            /// <summary>True when this callsign is being received right now.</summary>
            internal bool IsCallsignActive(string callsign)
            {
                return callsign != null && _activeCallsigns.Contains(callsign);
            }

            private string BuildText()
            {
                // The label is the frequency name alone: the callsigns are drawn on their own
                // lines under it, so they must not be part of the label line.
                return FrequencyFormat.Format(Frequency);
            }
        }
    }
}
