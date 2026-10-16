using System;
using System.Collections.Generic;
using System.Reflection;
using vatsys;

namespace RDF.VatSys.Plugin
{
    /// <summary>One frequency of the vatSys VSCS list, as seen at one moment.</summary>
    internal sealed class VscsEntry
    {
        internal VscsEntry(string name, uint frequency, bool receive, bool transmit, bool receiving, string[] receivingCallsigns)
        {
            Name = name ?? string.Empty;
            Frequency = frequency;
            Receive = receive;
            Transmit = transmit;
            Receiving = receiving;
            ReceivingCallsigns = receivingCallsigns ?? new string[0];
        }

        /// <summary>The vatSys name of the frequency, for example "EGLL_DEL".</summary>
        internal string Name { get; private set; }

        /// <summary>The frequency in Hz, or 0 when vatSys reported none.</summary>
        internal uint Frequency { get; private set; }

        /// <summary>The frequency is switched on for receive in VSCS.</summary>
        internal bool Receive { get; private set; }

        /// <summary>The frequency is switched on for transmit in VSCS.</summary>
        internal bool Transmit { get; private set; }

        /// <summary>
        /// vatSys' own "this frequency is being received right now" flag
        /// (<c>VSCSFrequency.Receiving</c>), which is what the VSCS panel highlights with.
        /// </summary>
        internal bool Receiving { get; private set; }

        /// <summary>
        /// The callsigns currently heard. vatSys clears this to an empty list the moment the
        /// transmission ends, so it is not a history: the window has to remember the last ones.
        /// </summary>
        internal string[] ReceivingCallsigns { get; private set; }
    }

    /// <summary>An immutable snapshot of the whole VSCS frequency list.</summary>
    internal sealed class VscsSnapshot
    {
        internal static readonly VscsSnapshot Unavailable = new VscsSnapshot(null);

        internal VscsSnapshot(IList<VscsEntry> entries)
        {
            Entries = entries;
        }

        /// <summary>Null when the VSCS list could not be read at all.</summary>
        internal IList<VscsEntry> Entries { get; private set; }

        internal bool IsAvailable
        {
            get { return Entries != null; }
        }
    }

    /// <summary>
    /// Reads the frequencies the controller has added to VSCS and the callsigns each one is
    /// receiving, from the public vatSys model: <c>Audio.VSCSFrequencies</c> and
    /// <c>VSCSFrequency.ReceivingCallsigns</c>.
    ///
    /// Every member access is guarded on its own. A vatSys build where one member is not usable
    /// degrades that column and says so in the log, instead of silently producing an empty window
    /// that looks like "VSCS has no frequency".
    /// </summary>
    internal static class VscsBridge
    {
        private static readonly object Sync = new object();
        private static bool _fieldsResolved;
        private static string _lastProblem;
        private static FieldInfo _instanceFrequenciesField;
        private static FieldInfo _staticFrequenciesField;
        private static FieldInfo _instanceField;

        /// <summary>
        /// Resolves the fallback fields. Called on every read, because the plugin is loaded early
        /// in the vatSys start up: the audio singleton may not exist yet, and that must not be
        /// remembered as a permanent failure.
        /// </summary>
        internal static void Initialise()
        {
            if (_fieldsResolved)
            {
                return;
            }

            lock (Sync)
            {
                if (_fieldsResolved)
                {
                    return;
                }

                try
                {
                    var audioType = typeof(Audio);
                    _instanceFrequenciesField = audioType.GetField(
                        "vscsFrequencies", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
                    _staticFrequenciesField = audioType.GetField(
                        "vscsFrequencies", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);
                    _instanceField = audioType.GetField(
                        "Instance", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);
                    _fieldsResolved = true;
                }
                catch
                {
                    // Without the fallback fields only the public property is tried.
                }
            }
        }

        /// <summary>
        /// The VSCS frequency list: the public property first, then the field behind it. Returns
        /// null with a reason in <paramref name="problem"/> when neither works.
        ///
        /// <c>Audio.VSCSFrequencies</c> is a thin delegating property, so it throws a
        /// NullReferenceException whenever the audio singleton is not up; the list itself lives in
        /// a field that is still readable in exactly that case.
        /// </summary>
        private static IList<VSCSFrequency> ReadFrequencies(out string problem)
        {
            problem = null;

            try
            {
                var frequencies = Audio.VSCSFrequencies;
                if (frequencies != null)
                {
                    return frequencies;
                }

                problem = "Audio.VSCSFrequencies returned null";
            }
            catch (Exception exception)
            {
                problem = "Audio.VSCSFrequencies threw " + Describe(exception);
            }

            // Fall back to the field behind the property. The audio instance itself may not exist
            // yet, in which case the static field is the only readable copy.
            try
            {
                object raw = null;

                if (_instanceFrequenciesField != null && _instanceField != null)
                {
                    var instance = _instanceField.GetValue(null);
                    if (instance != null)
                    {
                        raw = _instanceFrequenciesField.GetValue(instance);
                    }
                }

                if (raw == null && _staticFrequenciesField != null)
                {
                    raw = _staticFrequenciesField.GetValue(null);
                }

                var list = raw as IList<VSCSFrequency>;
                if (list != null)
                {
                    // Keep the reason so the log still shows why the fallback was needed.
                    return list;
                }

                problem = (problem ?? "the property failed") + "; the fallback field is " +
                          (raw == null ? "null" : raw.GetType().Name);
            }
            catch (Exception exception)
            {
                problem = (problem ?? "the property failed") + "; the fallback field threw " + Describe(exception);
            }

            return null;
        }

        /// <summary>
        /// The current VSCS frequency list. <see cref="VscsSnapshot.Unavailable"/> means the list
        /// could not be read, which must not be confused with "the controller has added no
        /// frequency"; an available but empty snapshot means VSCS really is empty.
        /// </summary>
        internal static VscsSnapshot Read()
        {
            Initialise();

            string problem;
            var frequencies = ReadFrequencies(out problem);

            if (frequencies == null)
            {
                // Never mask this with an empty list: "could not read" and "no frequency" have to
                // stay distinguishable, otherwise the window lies about the state of VSCS.
                _lastProblem = problem;
                return VscsSnapshot.Unavailable;
            }

            var entries = new List<VscsEntry>(frequencies.Count);
            var failures = new List<string>();

            for (var i = 0; i < frequencies.Count; i++)
            {
                VSCSFrequency frequency;
                try
                {
                    frequency = frequencies[i];
                }
                catch (Exception exception)
                {
                    failures.Add("[" + i + "] " + Describe(exception));
                    continue;
                }

                if (frequency == null)
                {
                    continue;
                }

                var name = string.Empty;
                var hertz = 0u;
                var receive = false;
                var transmit = false;
                var receiving = false;
                var receivingCallsigns = new string[0];

                try
                {
                    name = frequency.Name;
                }
                catch (Exception exception)
                {
                    failures.Add("[" + i + "].Name " + Describe(exception));
                }

                try
                {
                    hertz = frequency.Frequency;
                }
                catch (Exception exception)
                {
                    failures.Add("[" + i + "].Frequency " + Describe(exception));
                }

                try
                {
                    receive = frequency.Receive;
                }
                catch (Exception exception)
                {
                    failures.Add("[" + i + "].Receive " + Describe(exception));
                }

                try
                {
                    transmit = frequency.Transmit;
                }
                catch (Exception exception)
                {
                    failures.Add("[" + i + "].Transmit " + Describe(exception));
                }

                try
                {
                    receiving = frequency.Receiving;
                }
                catch (Exception exception)
                {
                    failures.Add("[" + i + "].Receiving " + Describe(exception));
                }

                try
                {
                    receivingCallsigns = Copy(frequency.ReceivingCallsigns);
                }
                catch (Exception exception)
                {
                    failures.Add("[" + i + "].ReceivingCallsigns " + Describe(exception));
                }

                entries.Add(new VscsEntry(name, hertz, receive, transmit, receiving, receivingCallsigns));
            }

            if (failures.Count > 0)
            {
                // Some rows still work, so keep them and report what failed.
                _lastProblem = failures.Count + " member(s) failed: " + string.Join("; ", failures.ToArray());
            }
            else
            {
                _lastProblem = problem;
            }

            return new VscsSnapshot(entries);
        }

        /// <summary>Explains the last failed read, or null when it succeeded.</summary>
        internal static string LastProblem
        {
            get { return _lastProblem; }
        }

        private static string[] Copy(IList<string> callsigns)
        {
            if (callsigns == null)
            {
                return new string[0];
            }

            var result = new List<string>(callsigns.Count);
            for (var i = 0; i < callsigns.Count; i++)
            {
                var callsign = callsigns[i];
                if (string.IsNullOrEmpty(callsign))
                {
                    continue;
                }

                callsign = callsign.Trim();
                if (callsign.Length > 0)
                {
                    result.Add(callsign);
                }
            }

            return result.ToArray();
        }

        /// <summary>The whole exception chain, so the log names the real culprit.</summary>
        private static string Describe(Exception exception)
        {
            var builder = new System.Text.StringBuilder();
            var current = exception;
            var depth = 0;
            while (current != null && depth < 5)
            {
                if (depth > 0)
                {
                    builder.Append(" <- ");
                }
                builder.Append(current.GetType().Name).Append(": ").Append(current.Message);
                current = current.InnerException;
                depth++;
            }
            return builder.ToString();
        }
    }
}
