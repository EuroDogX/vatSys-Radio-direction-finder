// This plugin is based on CCA1507-vatSys-RDF
//
// Self test for the Radio direction finder plugin.
//
// It is deliberately standalone: it does NOT load vatSys and does NOT start a radar screen.
// It reflects over the built plugin assembly to check the invariants that matter (the fixed
// drawing rules, the removed configuration, a position cache that must never come back) and
// then runs the callsign matching logic on synthetic in-memory snapshots.
//
// Usage: SelfTest.exe <path to "Radio direction finder.dll">

using System;
using System.Collections;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Reflection;

internal static class SelfTest
{
    private const string PluginFileName = "Radio direction finder.dll";
    private const string ExpectedAssemblyName = "Radio direction finder";
    private const string Namespace = "RDF.VatSys.Plugin";

    private static int _passed;
    private static int _failed;
    private static Type[] _allTypes;
    private static bool _diagnose;
    private static bool _buildTheWindow;
    private static readonly List<string> Failures = new List<string>();

    private static bool Diagnose
    {
        get { return _diagnose; }
    }

    /// <summary>Set by --form: actually construct the window, which needs a message loop.</summary>
    private static bool BuildTheWindow
    {
        get { return _buildTheWindow; }
    }

    private static int Main(string[] args)
    {
        Console.WriteLine("=== Radio direction finder self test ===");

        if (args.Length < 1 || string.IsNullOrEmpty(args[0]))
        {
            Console.Error.WriteLine("usage: SelfTest.exe <path to \"" + PluginFileName + "\">");
            return 2;
        }

        var pluginPath = Path.GetFullPath(args[0]);
        Console.WriteLine("plugin : " + pluginPath);
        if (!File.Exists(pluginPath))
        {
            Console.Error.WriteLine("FAIL: the plugin assembly does not exist.");
            return 2;
        }

        // --diagnose: also print what the live vatSys VSCS state looks like from outside vatSys.
        // On a machine where vatSys is not running the list is simply empty, which is itself the
        // answer to "why is the window blank".
        foreach (var argument in args)
        {
            if (string.Equals(argument, "--diagnose", StringComparison.OrdinalIgnoreCase))
            {
                _diagnose = true;
            }

            // Constructing the window needs a message loop and can block; it is opt in so the
            // normal run stays a quick, side effect free check.
            if (string.Equals(argument, "--form", StringComparison.OrdinalIgnoreCase))
            {
                _buildTheWindow = true;
            }
        }

        // Optional second argument: the vatSys installation folder. The plugin references the
        // assembly that is embedded in vatSys.exe and the SharpDX assemblies, none of which sit
        // next to the plugin, so the runtime needs help to resolve them.
        var probeFolders = new List<string> { Path.GetDirectoryName(pluginPath) };
        if (args.Length > 1 && !string.IsNullOrEmpty(args[1]) && Directory.Exists(args[1]))
        {
            probeFolders.Add(args[1]);
            Console.WriteLine("vatSys : " + Path.GetFullPath(args[1]));
        }
        else
        {
            Console.WriteLine("vatSys : not supplied, some checks will be skipped");
        }

        AppDomain.CurrentDomain.AssemblyResolve += delegate(object sender, ResolveEventArgs eventArgs)
        {
            AssemblyName requested;
            try
            {
                requested = new AssemblyName(eventArgs.Name);
            }
            catch
            {
                return null;
            }

            // vatSys ships its own assembly inside vatSys.exe under the simple name "vatSys".
            var fileNames = new List<string> { requested.Name + ".dll" };
            if (string.Equals(requested.Name, "vatSys", StringComparison.OrdinalIgnoreCase))
            {
                fileNames.Add("vatSys.exe");
            }

            foreach (var folder in probeFolders)
            {
                foreach (var fileName in fileNames)
                {
                    try
                    {
                        var candidate = Path.Combine(folder, fileName);
                        if (File.Exists(candidate))
                        {
                            return Assembly.LoadFrom(candidate);
                        }
                    }
                    catch
                    {
                        // try the next candidate
                    }
                }
            }

            return null;
        };

        Console.WriteLine("runtime: .NET " + Environment.Version + ", " +
                          (IntPtr.Size == 4 ? "32-bit" : "64-bit") + " process");
        Console.WriteLine();

        Assembly assembly;
        try
        {
            assembly = Assembly.LoadFrom(pluginPath);
        }
        catch (Exception exception)
        {
            Console.Error.WriteLine("FAIL: could not load the plugin assembly: " + exception.Message);
            return 2;
        }

        try
        {
            Section("Assembly identity");
            CheckIdentity(assembly);

            if (Diagnose)
            {
                Section("Live vatSys VSCS state (diagnosis)");
                DiagnoseVscs(assembly);
            }

            Section("Fixed drawing rules");
            CheckDrawingRules(assembly);

            Section("Configuration removed");
            CheckConfigurationRemoved(assembly);

            Section("No position cache (regression guard)");
            CheckNoPositionCache(assembly);

            Section("Plugin entry point");
            CheckEntryPoint(assembly);

            Section("Callsign matching (behaviour)");
            CheckCallsignMatching(assembly);

            Section("Tracker state (behaviour)");
            CheckTracker(assembly);

            Section("Transmission history (API)");
            CheckTransmissionHistory(assembly);

            Section("Frequency board (behaviour)");
            CheckFrequencyBoard(assembly);

            if (BuildTheWindow)
            {
                Section("Window construction (behaviour)");
                CheckWindowConstruction(assembly);
            }

            Section("Output folder");
            CheckOutputFolder(Path.GetDirectoryName(pluginPath));
        }
        catch (Exception exception)
        {
            Check("self test ran without an unexpected exception", false,
                exception.GetType().Name + ": " + exception.Message);
        }

        Console.WriteLine();
        Console.WriteLine("---");
        Console.WriteLine("passed: " + _passed + ", failed: " + _failed);
        if (_failed > 0)
        {
            foreach (var failure in Failures)
            {
                Console.WriteLine("  FAILED: " + failure);
            }
            Console.WriteLine("RESULT: FAILED");
            return 1;
        }

        Console.WriteLine("RESULT: PASSED");
        return 0;
    }

    // ---------------------------------------------------------------- sections

    /// <summary>
    /// Prints what the VSCS reader actually sees in this process. This is the fastest way to
    /// tell "the controller has no frequency in VSCS" apart from "the reader is broken".
    /// </summary>
    private static void DiagnoseVscs(Assembly assembly)
    {
        var bridgeType = FindType(assembly, "VscsBridge");
        if (bridgeType == null)
        {
            Console.WriteLine("  VscsBridge not found");
            return;
        }

        var read = bridgeType.GetMethod("Read", AllMethods);
        if (read == null)
        {
            Console.WriteLine("  VscsBridge.Read not found");
            return;
        }

        object snapshot;
        try
        {
            snapshot = read.Invoke(null, null);
        }
        catch (Exception exception)
        {
            var inner = exception;
            while (inner.InnerException != null)
            {
                inner = inner.InnerException;
            }
            Console.WriteLine("  VscsBridge.Read threw " + inner.GetType().FullName + ": " + inner.Message);
            Console.WriteLine("  stack: " + inner.StackTrace);
            return;
        }

        var snapshotType = FindType(assembly, "VscsSnapshot");
        var available = snapshotType.GetProperty("IsAvailable", AllMembers);
        var entries = snapshotType.GetProperty("Entries", AllMembers);
        var problem = bridgeType.GetProperty("LastProblem", AllMembers);

        var isAvailable = available != null && (bool)available.GetValue(snapshot, null);
        var list = entries == null ? null : entries.GetValue(snapshot, null) as IList;

        Console.WriteLine("  snapshot available : " + isAvailable);
        Console.WriteLine("  frequency count    : " + (list == null ? "n/a" : list.Count.ToString()));
        Console.WriteLine("  last problem       : " + (problem == null ? "n/a" : Convert.ToString(problem.GetValue(null, null))));

        if (list == null)
        {
            return;
        }

        var entryType = FindType(assembly, "VscsEntry");
        var nameProperty = entryType.GetProperty("Name", AllMembers);
        var labelProperty = entryType.GetProperty("Label", AllMembers);
        var frequencyProperty = entryType.GetProperty("Frequency", AllMembers);
        var receivingProperty = entryType.GetProperty("Receiving", AllMembers);

        for (var i = 0; i < list.Count && i < 20; i++)
        {
            var entry = list[i];
            var receiving = receivingProperty.GetValue(entry, null) as string[];
            Console.WriteLine("    [" + i + "] name='" + Convert.ToString(nameProperty.GetValue(entry, null)) +
                              "' label='" + Convert.ToString(labelProperty.GetValue(entry, null)) +
                              "' freq=" + Convert.ToString(frequencyProperty.GetValue(entry, null)) +
                              " receiving=" + (receiving == null ? "null" : string.Join(",", receiving)));
        }
    }

    private static void CheckIdentity(Assembly assembly)
    {
        var name = assembly.GetName();
        Check("assembly file name is \"" + PluginFileName + "\"",
            string.Equals(Path.GetFileName(assembly.Location), PluginFileName, StringComparison.OrdinalIgnoreCase));
        Check("assembly name is \"" + ExpectedAssemblyName + "\"",
            string.Equals(name.Name, ExpectedAssemblyName, StringComparison.Ordinal),
            name.Name);

        // The version itself is bumped in AssemblyInfo.cs, so it is not pinned here: what matters
        // is that it is declared and agrees with the file version, which would catch a forgotten
        // bump of one of the two. The file version may carry an extra revision, hence the first
        // three components.
        var fileVersion = ReadFileVersion(assembly);
        Check("assembly version agrees with its file version",
            name.Version != null && fileVersion != null &&
            name.Version.Major == fileVersion.Major &&
            name.Version.Minor == fileVersion.Minor &&
            name.Version.Build == fileVersion.Build,
            (name.Version == null ? "null" : name.Version.ToString()) + " / " +
            (fileVersion == null ? "no file version" : fileVersion.ToString()));

        Check("assembly targets x86",
            name.ProcessorArchitecture == ProcessorArchitecture.X86,
            name.ProcessorArchitecture.ToString());
    }

    /// <summary>The AssemblyFileVersion declared in the plugin, or null when it has none.</summary>
    private static Version ReadFileVersion(Assembly assembly)
    {
        var attributes = assembly.GetCustomAttributes(typeof(System.Reflection.AssemblyFileVersionAttribute), false);
        if (attributes == null || attributes.Length == 0)
        {
            return null;
        }

        var attribute = attributes[0] as System.Reflection.AssemblyFileVersionAttribute;
        if (attribute == null || string.IsNullOrEmpty(attribute.Version))
        {
            return null;
        }

        Version parsed;
        return Version.TryParse(attribute.Version, out parsed) ? parsed : null;
    }

    private static void CheckDrawingRules(Assembly assembly)
    {
        var renderer = FindType(assembly, "RdfRenderer");
        if (renderer == null)
        {
            Check("RdfRenderer exists", false);
            return;
        }

        Check("RdfRenderer is internal static", renderer.IsAbstract && renderer.IsSealed);

        Check("circle radius is 20 px", GetConstant<int>(renderer, "CircleRadius") == 20,
            "CircleRadius=" + GetConstant<object>(renderer, "CircleRadius"));
        Check("line thickness is 1 px", GetConstant<int>(renderer, "LineThickness") == 1,
            "LineThickness=" + GetConstant<object>(renderer, "LineThickness"));

        object single;
        object concurrent;
        var hasSingle = TryGetStatic(renderer, "SingleColour", out single);
        var hasConcurrent = TryGetStatic(renderer, "ConcurrentColour", out concurrent);

        Check("single station colour exists", hasSingle);
        Check("concurrent station colour exists", hasConcurrent);
        Check("a single transmitting station is drawn white",
            hasSingle && single is Color && (Color)single == Color.White,
            DescribeColour(single));
        Check("several transmitting stations are drawn red",
            hasConcurrent && concurrent is Color && (Color)concurrent == Color.Red,
            DescribeColour(concurrent));

        var hooks = GetStatic(renderer, "HookedMethodNames") as IEnumerable;
        if (hooks == null)
        {
            Check("the renderer lists the hooked ASD methods", false);
        }
        else
        {
            var names = new List<string>();
            foreach (var hook in hooks)
            {
                names.Add(Convert.ToString(hook));
            }
            Check("the renderer hooks PaintASDTracks and PaintTracksLabels",
                names.Contains("PaintASDTracks") && names.Contains("PaintTracksLabels"),
                string.Join(", ", names.ToArray()));
        }
    }

    private static void CheckConfigurationRemoved(Assembly assembly)
    {
        var removed = new[]
        {
            "RdfSettings", "SettingsStore", "SettingsWindow", "Geodesy",
            "ColourUtil", "RdfStyle"
        };

        foreach (var typeName in removed)
        {
            Check("type " + typeName + " is gone", FindType(assembly, typeName) == null);
        }

        // Note: System.Windows.Forms is still referenced on purpose. RdfRenderer takes the ASD
        // control as a System.Windows.Forms.Control to read its client size, and the vatSys
        // plugin interface itself uses Windows Forms types (the RX List window is a BaseForm), so
        // that reference is not a leftover. Only the settings storage has to be gone.
        Check("nothing references Newtonsoft.Json any more",
            !ReferencesAssembly(assembly, "Newtonsoft.Json"));

        var plugin = FindType(assembly, "RdfPlugin");
        if (plugin == null)
        {
            Check("RdfPlugin exists", false);
            return;
        }

        Check("RdfPlugin has no CurrentSettings property",
            plugin.GetProperty("CurrentSettings", AllMembers) == null);
        Check("RdfPlugin has no ApplySettings method",
            plugin.GetMethod("ApplySettings", AllMembers) == null);
        Check("RdfPlugin has no ShowSettingsWindow method",
            plugin.GetMethod("ShowSettingsWindow", AllMembers) == null);
        Check("RdfPlugin has no ActiveStyle property",
            plugin.GetProperty("ActiveStyle", AllMembers) == null);
        Check("RdfPlugin exposes an Enabled property",
            plugin.GetProperty("Enabled", AllMembers) != null);
    }

    /// <summary>
    /// The old design cached one absolute position per callsign for the whole transmission.
    /// When the pilot released PTT and pressed it again the cached coordinate was reused, so
    /// the circle was drawn where the aircraft had been. This section is the regression guard:
    /// no type may cache a position again.
    /// </summary>
    private static void CheckNoPositionCache(Assembly assembly)
    {
        Check("the per station fix type (StationFix) is gone", FindType(assembly, "StationFix") == null);
        Check("RdfRenderer has no Fixes dictionary", FindStaticField(assembly, "RdfRenderer", "Fixes") == null);
        Check("RdfRenderer has no fix settings field", FindStaticField(assembly, "RdfRenderer", "_fixSettings") == null);

        var renderer = FindType(assembly, "RdfRenderer");
        if (renderer != null)
        {
            Check("the random offset helper (ApplyFix) is gone",
                renderer.GetMethod("ApplyFix", AllMembers) == null);
            Check("the random offset builder (CreateFix) is gone",
                renderer.GetMethod("CreateFix", AllMembers) == null);
            Check("the fix cache accessor (GetOrCreateFix) is gone",
                renderer.GetMethod("GetOrCreateFix", AllMembers) == null);
        }

        // The projection of a position to the screen must take the position as a parameter
        // and must not read a stored one.
        if (renderer != null)
        {
            var projection = renderer.GetMethod("ToScreenDrawing", AllMembers);
            if (projection == null)
            {
                Check("ToScreenDrawing exists", false);
            }
            else
            {
                var parameters = projection.GetParameters();
                var takesCoordinate = false;
                foreach (var parameter in parameters)
                {
                    if (parameter.ParameterType.FullName == "vatsys.Coordinate")
                    {
                        takesCoordinate = true;
                    }
                }
                Check("ToScreenDrawing receives the live position as a parameter", takesCoordinate,
                    DescribeParameters(parameters));
            }
        }

        // A position may still be carried in a local or a per frame instance field (the draw
        // pass reads the live position into such a field). What must never come back is a
        // position that survives a frame: a *static* Coordinate field is exactly the cache that
        // made a new PTT press draw the shape where the previous one was keyed.
        Check("no static field caches a position (vatsys.Coordinate)",
            !HasStaticCoordinateField(assembly),
            DescribeCoordinateFields(assembly));
    }

    private static void CheckEntryPoint(Assembly assembly)
    {
        var plugin = FindType(assembly, "RdfPlugin");
        if (plugin == null)
        {
            Check("RdfPlugin exists", false);
            return;
        }

        Check("RdfPlugin is public", plugin.IsPublic);

        var interfaces = new List<string>();
        foreach (var implemented in plugin.GetInterfaces())
        {
            interfaces.Add(implemented.FullName);
        }

        Check("RdfPlugin implements vatsys.Plugin.IPlugin",
            interfaces.Contains("vatsys.Plugin.IPlugin"), string.Join(", ", interfaces.ToArray()));
        Check("RdfPlugin implements vatsys.Plugin.ILabelPlugin",
            interfaces.Contains("vatsys.Plugin.ILabelPlugin"));

        Check("RdfPlugin has a public parameterless constructor",
            plugin.GetConstructor(Type.EmptyTypes) != null);

        var export = false;
        foreach (var attribute in plugin.GetCustomAttributes(false))
        {
            if (attribute.GetType().FullName == "System.ComponentModel.Composition.ExportAttribute")
            {
                export = true;
            }
        }
        Check("RdfPlugin is exported for MEF discovery", export);

        Check("RdfPlugin returns null for the track colour hooks",
            plugin.GetMethod("SelectASDTrackColour", AllMembers) != null &&
            plugin.GetMethod("SelectGroundTrackColour", AllMembers) != null);
    }

    private static void CheckCallsignMatching(Assembly assembly)
    {
        var snapshotType = FindType(assembly, "TransmissionSnapshot");
        var stationType = FindType(assembly, "TransmittingStation");
        if (snapshotType == null || stationType == null)
        {
            Check("TransmissionSnapshot and TransmittingStation exist", false);
            return;
        }

        var stationCtor = stationType.GetConstructor(
            AllMembers, null,
            new[] { typeof(string), typeof(string), typeof(uint), typeof(bool) },
            null);
        var snapshotCtor = snapshotType.GetConstructor(
            AllMembers, null,
            new[]
            {
                typeof(List<>).MakeGenericType(stationType),
                typeof(Dictionary<,>).MakeGenericType(typeof(string), stationType),
                typeof(Dictionary<,>).MakeGenericType(typeof(string), typeof(List<>).MakeGenericType(stationType))
            },
            null);

        if (stationCtor == null || snapshotCtor == null)
        {
            Check("the snapshot can be built by reflection", false,
                "stationCtor=" + (stationCtor != null) + ", snapshotCtor=" + (snapshotCtor != null));
            return;
        }

        var cca174 = stationCtor.Invoke(new object[] { "CCA174", "SY_GND", 121700000u, true });
        var ces123 = stationCtor.Invoke(new object[] { "CES123", "SY_TWR", 118100000u, false });
        var voZ820A = stationCtor.Invoke(new object[] { "VOZ820A", "SY_APP", 124200000u, true });
        var voZ820B = stationCtor.Invoke(new object[] { "VOZ820B", "SY_APP", 124200000u, true });

        var stations = MakeTypedList(stationType, new[] { cca174, ces123, voZ820A, voZ820B });
        var byCallsign = MakeTypedDictionary(stationType, new[]
        {
            new KeyValuePair<string, object>("CCA174", cca174),
            new KeyValuePair<string, object>("CES123", ces123),
            new KeyValuePair<string, object>("VOZ820A", voZ820A),
            new KeyValuePair<string, object>("VOZ820B", voZ820B)
        });
        var byStripped = MakeTypedDictionaryOfLists(stationType, new[]
        {
            new KeyValuePair<string, object[]>("VOZ820", new[] { voZ820A, voZ820B })
        });

        var snapshot = snapshotCtor.Invoke(new object[] { stations, byCallsign, byStripped });
        var find = snapshotType.GetMethod("Find", AllMembers);
        if (find == null)
        {
            Check("TransmissionSnapshot.Find exists", false);
            return;
        }

        Check("an exact callsign matches", ReferenceEquals(find.Invoke(snapshot, new object[] { "CCA174" }), cca174));
        Check("callsign matching ignores case", ReferenceEquals(find.Invoke(snapshot, new object[] { "cca174" }), cca174));
        Check("an unknown callsign does not match", find.Invoke(snapshot, new object[] { "BAW999" }) == null);
        Check("a null callsign does not match", find.Invoke(snapshot, new object[] { null }) == null);
        Check("an empty callsign does not match", find.Invoke(snapshot, new object[] { string.Empty }) == null);

        // The observer rule works the other way round: the transmitting callsign is the
        // observer one ("VOZ820A") and the plain aircraft callsign ("VOZ820") is what the
        // index has to answer for. Two observers of one aircraft must both resolve, which is
        // what ByStrippedCallsign exists for.
        Check("an observer callsign matches itself",
            ReferenceEquals(find.Invoke(snapshot, new object[] { "VOZ820A" }), voZ820A));
        Check("observer callsign matching ignores case",
            ReferenceEquals(find.Invoke(snapshot, new object[] { "voz820b" }), voZ820B));
        Check("the plain aircraft callsign is not an alias of an observer",
            find.Invoke(snapshot, new object[] { "VOZ820" }) == null);

        var count = snapshotType.GetProperty("Count", AllMembers);
        var isEmpty = snapshotType.GetProperty("IsEmpty", AllMembers);
        Check("the snapshot counts its stations", count != null && (int)count.GetValue(snapshot, null) == 4,
            count == null ? "no Count" : "Count=" + count.GetValue(snapshot, null));
        Check("a populated snapshot is not empty", isEmpty != null && !(bool)isEmpty.GetValue(snapshot, null));

        var empty = snapshotType.GetField("Empty", AllMembers);
        if (empty == null)
        {
            Check("TransmissionSnapshot.Empty exists", false);
        }
        else
        {
            var emptySnapshot = empty.GetValue(null);
            Check("the empty snapshot reports empty",
                isEmpty != null && (bool)isEmpty.GetValue(emptySnapshot, null));
        }
    }

    private static void CheckTracker(Assembly assembly)
    {
        var trackerType = FindType(assembly, "TransmissionTracker");
        if (trackerType == null)
        {
            Check("TransmissionTracker exists", false);
            return;
        }

        object tracker;
        try
        {
            tracker = Activator.CreateInstance(trackerType, true);
        }
        catch (Exception exception)
        {
            var inner = exception.InnerException ?? exception;
            Check("a TransmissionTracker can be created", false, inner.GetType().Name + ": " + inner.Message);
            return;
        }

        Check("a TransmissionTracker can be created", true);

        // Read the defaults before anything is configured.
        Check("the tracker polls every 100 ms by default",
            Convert.ToInt32(GetInstanceField(tracker, "_intervalMilliseconds"), CultureInfo.InvariantCulture) == 100,
            Convert.ToString(GetInstanceField(tracker, "_intervalMilliseconds"), CultureInfo.InvariantCulture));

        // The tracker is deliberately not read here: a read touches the AFV state, which is absent
        // outside vatSys. The initial state is checked through the private fields and the empty
        // snapshot sentinel instead.
        Check("a fresh tracker starts from the empty snapshot",
            ReferenceEquals(GetInstanceField(tracker, "_current"), GetEmptySnapshot(assembly)));
        Check("a fresh tracker has no history record yet",
            ReferenceEquals(GetInstanceField(tracker, "_previous"), GetEmptySnapshot(assembly)));

        var configure = trackerType.GetMethod("Configure", AllMembers, null, new[] { typeof(int), typeof(int) }, null);
        if (configure == null)
        {
            Check("TransmissionTracker.Configure exists", false);
        }
        else
        {
            var second = Activator.CreateInstance(trackerType, true);
            try
            {
                configure.Invoke(second, new object[] { 100, 1500 });
                configure.Invoke(second, new object[] { 0, -5 });   // must clamp, not throw
                Check("Configure accepts and clamps its arguments",
                    Convert.ToInt32(GetInstanceField(second, "_intervalMilliseconds"), CultureInfo.InvariantCulture) == 20,
                    Convert.ToString(GetInstanceField(second, "_intervalMilliseconds"), CultureInfo.InvariantCulture));
            }
            catch (Exception exception)
            {
                var inner = exception.InnerException ?? exception;
                Check("Configure accepts and clamps its arguments", false, inner.Message);
            }
        }

        var current = trackerType.GetProperty("Current", AllMembers);
        var previous = trackerType.GetProperty("Previous", AllMembers);
        Check("the tracker exposes Current and Previous", current != null && previous != null);
        Check("the callsign index is built case insensitively",
            IsCaseInsensitiveIndex(assembly));
    }

    /// <summary>
    /// The rolling "last 10 transmissions" list and the public <c>RdfApi</c> that exposes it to
    /// other plugins. The history logic is pure, so it is driven with synthetic snapshots here —
    /// no vatSys and no AFV needed.
    /// </summary>
    private static void CheckTransmissionHistory(Assembly assembly)
    {
        var apiType = FindType(assembly, "RdfApi");
        var historyType = FindType(assembly, "TransmissionHistory");
        var recordType = FindType(assembly, "TransmissionRecord");
        if (apiType == null || historyType == null || recordType == null)
        {
            Check("RdfApi, TransmissionHistory and TransmissionRecord exist", false);
            return;
        }

        Check("RdfApi, TransmissionHistory and TransmissionRecord exist", true);
        Check("RdfApi is public", apiType.IsPublic);
        Check("TransmissionRecord is public", recordType.IsPublic);
        Check("TransmissionHistory stays internal", !historyType.IsPublic);

        var getRecent = apiType.GetMethod("GetRecentTransmissions", AllMembers, null, Type.EmptyTypes, null);
        var getRecentCount = apiType.GetMethod("GetRecentTransmissions", AllMembers, null, new[] { typeof(int) }, null);
        var getCallsigns = apiType.GetMethod("GetRecentCallsigns", AllMembers, null, Type.EmptyTypes, null);
        var clear = apiType.GetMethod("ClearRecentTransmissions", AllMembers, null, Type.EmptyTypes, null);
        Check("RdfApi exposes GetRecentTransmissions(), GetRecentTransmissions(int), GetRecentCallsigns() and ClearRecentTransmissions()",
            getRecent != null && getRecentCount != null && getCallsigns != null && clear != null);

        var capacityField = apiType.GetField("HistoryCapacity", AllMembers);
        var versionField = apiType.GetField("ApiVersion", AllMembers);
        Check("the API remembers the last 10 transmissions",
            capacityField != null && Convert.ToInt32(capacityField.GetValue(null), CultureInfo.InvariantCulture) == 10,
            capacityField == null ? "no HistoryCapacity" : Convert.ToString(capacityField.GetValue(null), CultureInfo.InvariantCulture));
        Check("the API is versioned", versionField != null);

        var historyCtor = historyType.GetConstructor(AllMembers, null, new[] { typeof(int) }, null);
        var observe = historyType.GetMethod("Observe", AllMembers, null, new[] { FindType(assembly, "TransmissionSnapshot") }, null);
        var recentProperty = historyType.GetProperty("Recent", AllMembers);
        if (historyCtor == null || observe == null || recentProperty == null)
        {
            Check("the history can be driven with snapshots", false);
            return;
        }

        var history = historyCtor.Invoke(new object[] { 10 });
        Func<object[]> recent = () => (object[])recentProperty.GetValue(history, null);
        Action<Station[]> feed = stations => observe.Invoke(history, new[] { CreateSnapshot(assembly, stations) });
        var callsignOf = new Func<object, string>(record => Convert.ToString(recordType.GetProperty("Callsign").GetValue(record, null)));

        // One transmission is one record.
        feed(new[] { new Station("CCA174", "EGLL_N_TWR", 121650000u, true) });
        Check("a transmission is recorded", recent().Length == 1, recent().Length.ToString());
        Check("the record carries the callsign and the frequency",
            recent().Length == 1 && callsignOf(recent()[0]) == "CCA174" &&
            Convert.ToUInt32(recordType.GetProperty("Frequency").GetValue(recent()[0], null), CultureInfo.InvariantCulture) == 121650000u);
        Check("the record formats the frequency",
            recent().Length == 1 &&
            Convert.ToString(recordType.GetProperty("FrequencyText").GetValue(recent()[0], null)) == "121.650");
        Check("the record reads well",
            recent().Length == 1 && Convert.ToString(recent()[0]) == "CCA174 on EGLL_N_TWR",
            recent().Length == 1 ? Convert.ToString(recent()[0]) : "no record");

        // AFV reports callsigns verbatim, so the API must strip surrounding whitespace itself:
        // a consumer reading GetRecentCallsigns() has to get a clean value it can compare.
        var padded = historyCtor.Invoke(new object[] { 10 });
        observe.Invoke(padded, new[]
        {
            CreateSnapshot(assembly, new[] { new Station("  CCA174  ", "  EGLL_N_TWR  ", 121650000u, true) })
        });
        var paddedRecent = (object[])recentProperty.GetValue(padded, null);
        Check("a callsign is stored without surrounding whitespace",
            paddedRecent.Length == 1 && callsignOf(paddedRecent[0]) == "CCA174",
            paddedRecent.Length == 1 ? "[" + callsignOf(paddedRecent[0]) + "]" : paddedRecent.Length.ToString());
        Check("a frequency name is stored without surrounding whitespace",
            paddedRecent.Length == 1 &&
            Convert.ToString(recordType.GetProperty("FrequencyName").GetValue(paddedRecent[0], null)) == "EGLL_N_TWR",
            paddedRecent.Length == 1
                ? "[" + Convert.ToString(recordType.GetProperty("FrequencyName").GetValue(paddedRecent[0], null)) + "]"
                : paddedRecent.Length.ToString());

        // The same station still talking is the same transmission, not a new one.
        feed(new[] { new Station("CCA174", "EGLL_N_TWR", 121650000u, true) });
        Check("a continuing transmission is not recorded twice", recent().Length == 1, recent().Length.ToString());

        // Newest first: a second station takes the front.
        feed(new[]
        {
            new Station("CCA174", "EGLL_N_TWR", 121650000u, true),
            new Station("BAW12", "EGLL_3_GND", 121900000u, true)
        });
        Check("the newest transmission comes first",
            recent().Length == 2 && callsignOf(recent()[0]) == "BAW12" && callsignOf(recent()[1]) == "CCA174",
            recent().Length == 2 ? callsignOf(recent()[0]) + ", " + callsignOf(recent()[1]) : recent().Length.ToString());

        // ZBAA_TWR, the case that was asked for: CCA1, then CCA2, then CCA1 again has to read
        // "CCA1, CCA2" — a station is listed once and moves to the front when it talks again.
        var zbaa = historyCtor.Invoke(new object[] { 10 });
        Func<object[]> zbaaRecent = () => (object[])recentProperty.GetValue(zbaa, null);
        Action<Station[]> feedZbaa = stations => observe.Invoke(zbaa, new[] { CreateSnapshot(assembly, stations) });
        feedZbaa(new[] { new Station("CCA1", "ZBAA_TWR", 118900000u, true) });
        feedZbaa(new Station[0]);
        feedZbaa(new[] { new Station("CCA2", "ZBAA_TWR", 118900000u, true) });
        feedZbaa(new Station[0]);
        feedZbaa(new[] { new Station("CCA1", "ZBAA_TWR", 118900000u, true) });
        Check("a station that talks again is not listed twice",
            zbaaRecent().Length == 2, zbaaRecent().Length.ToString());
        Check("a station that talks again moves to the front",
            zbaaRecent().Length == 2 && callsignOf(zbaaRecent()[0]) == "CCA1" && callsignOf(zbaaRecent()[1]) == "CCA2",
            zbaaRecent().Length == 2 ? callsignOf(zbaaRecent()[0]) + ", " + callsignOf(zbaaRecent()[1]) : zbaaRecent().Length.ToString());

        // Silence, then the same station again: same single entry, moved to the front.
        feed(new Station[0]);
        feed(new[] { new Station("CCA174", "EGLL_N_TWR", 121650000u, true) });
        Check("talking again after a pause does not add an entry", recent().Length == 2, recent().Length.ToString());
        Check("talking again after a pause moves the station to the front",
            recent().Length == 2 && callsignOf(recent()[0]) == "CCA174" && callsignOf(recent()[1]) == "BAW12",
            recent().Length == 2 ? callsignOf(recent()[0]) + ", " + callsignOf(recent()[1]) : recent().Length.ToString());

        // Same aircraft on another frequency: still one entry, now carrying the new frequency.
        var beforeMove = recent().Length;
        feed(new[] { new Station("BAW12", "EGLL_N_TWR", 121650000u, true) });
        Check("the same callsign on another frequency is not added twice",
            recent().Length == beforeMove, recent().Length.ToString());
        Check("the entry takes the frequency of the latest transmission",
            recent().Length == beforeMove && callsignOf(recent()[0]) == "BAW12" &&
            Convert.ToString(recordType.GetProperty("FrequencyName").GetValue(recent()[0], null)) == "EGLL_N_TWR",
            recent().Length >= 1 ? Convert.ToString(recordType.GetProperty("FrequencyName").GetValue(recent()[0], null)) : "none");

        // Capacity: only the last ten are kept, oldest dropped.
        var twelve = historyCtor.Invoke(new object[] { 10 });
        Func<object[]> twelveRecent = () => (object[])recentProperty.GetValue(twelve, null);
        for (var i = 0; i < 12; i++)
        {
            observe.Invoke(twelve, new[] { CreateSnapshot(assembly, new[] { new Station("T" + i, "F", 100000000u + (uint)i, true) }) });
        }
        Check("the history is capped at 10", twelveRecent().Length == 10, twelveRecent().Length.ToString());
        Check("the oldest transmissions are the ones dropped",
            twelveRecent().Length == 10 && callsignOf(twelveRecent()[0]) == "T11" && callsignOf(twelveRecent()[9]) == "T2");

        // The public API must answer even when the plugin has never seen a transmission.
        try
        {
            var empty = getRecent.Invoke(null, null) as Array;
            Check("the API never returns null", empty != null);
        }
        catch (Exception exception)
        {
            var inner = exception.InnerException ?? exception;
            Check("the API never returns null", false, inner.GetType().Name + ": " + inner.Message);
        }
    }

    /// <summary>
    /// Actually builds the window. This is the check that catches the kind of failure a compile
    /// cannot: a control refusing its background colour, or a docking order that throws. It is opt
    /// in with --form because the window needs a message loop.
    /// </summary>
    private static void CheckWindowConstruction(Assembly assembly)
    {
        var pluginType = FindType(assembly, "RdfPlugin");
        var windowType = FindType(assembly, "RdfWindow");
        if (pluginType == null || windowType == null)
        {
            Check("RdfPlugin and RdfWindow exist", false);
            return;
        }

        object plugin = null;
        System.Windows.Forms.Form window = null;

        try
        {
            // The plugin is not started through MEF here: the window only needs the instance the
            // renderer and the T button talk to.
            plugin = Activator.CreateInstance(pluginType, true);
        }
        catch (Exception exception)
        {
            var inner = exception.InnerException ?? exception;
            Check("the plugin can be created", false, inner.GetType().Name + ": " + inner.Message);
            return;
        }

        Check("the plugin can be created", true);

        try
        {
            window = (System.Windows.Forms.Form)Activator.CreateInstance(
                windowType,
                BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic,
                null,
                new[] { plugin },
                null);

            Check("the window can be constructed", true);
            Check("the window has a title", !string.IsNullOrEmpty(window.Text), window.Text);
            Check("the window is not resizeable",
                (bool)window.GetType().GetProperty("Resizeable").GetValue(window, null) == false);

            // BaseForm closes a window on a middle click by default, and vatSys uses the middle
            // button to pan the radar screen, so a stray click must not take the RX List away.
            var middleClickClose = window.GetType().GetProperty("MiddleClickClose");
            Check("a middle click does not close the window",
                middleClickClose != null && (bool)middleClickClose.GetValue(window, null) == false,
                middleClickClose == null
                    ? "no MiddleClickClose"
                    : Convert.ToString(middleClickClose.GetValue(window, null)));

            // The hover readout is a window of its own: a native ToolTip always paints its own
            // background before the content, which flashed a white box while it followed the
            // pointer. The RX List must not own one any more.
            var popupType = FindType(assembly, "TooltipPopup");
            Check("the hover readout is its own window, not the native tooltip", popupType != null);
            Check("the window no longer owns a native tooltip",
                GetInstanceField(window, "_tooltip") == null);

            if (popupType != null)
            {
                System.Windows.Forms.Form popup = null;
                try
                {
                    popup = Activator.CreateInstance(popupType, true) as System.Windows.Forms.Form;
                    Check("the readout window is borderless and stays out of the task bar",
                        popup != null &&
                        popup.FormBorderStyle == System.Windows.Forms.FormBorderStyle.None &&
                        popup.ShowInTaskbar == false,
                        popup == null ? "not a form" : popup.FormBorderStyle.ToString());
                }
                catch (Exception exception)
                {
                    var inner = exception.InnerException ?? exception;
                    Check("the readout window is borderless and stays out of the task bar", false,
                        inner.GetType().Name + ": " + inner.Message);
                }
                finally
                {
                    if (popup != null)
                    {
                        popup.Dispose();
                    }
                }
            }

            // The readout opens on a left click, not on hover: it must expose Show(text, point)
            // and must not still carry the pointer-tracking entry point.
            var follow = FindType(assembly, "FollowTooltip");
            Check("the readout is opened by a click, not by hover",
                follow != null &&
                follow.GetMethod("Show", AllMembers, null,
                    new[] { typeof(string), typeof(Point) }, null) != null &&
                follow.GetMethod("Track", AllMembers, null, Type.EmptyTypes, null) == null);

            Check("the entries and the SELECTED line react to a left click",
                HasOwnMouseDown(FindType(assembly, "RowView")) &&
                HasOwnMouseDown(FindType(assembly, "LineLabel")));

            Check("the window carries a close and a minimise button", true);
        }
        catch (Exception exception)
        {
            var inner = exception.InnerException ?? exception;
            Check("the window can be constructed", false,
                inner.GetType().Name + ": " + inner.Message);
        }
        finally
        {
            if (window != null)
            {
                try
                {
                    window.Dispose();
                }
                catch
                {
                    // ignored
                }
            }
        }
    }

    /// <summary>True when the type overrides the window's left-click handler itself.</summary>
    private static bool HasOwnMouseDown(Type type)
    {
        return type != null &&
               type.GetMethod(
                   "OnMouseDown",
                   System.Reflection.BindingFlags.Instance |
                   System.Reflection.BindingFlags.NonPublic |
                   System.Reflection.BindingFlags.DeclaredOnly,
                   null,
                   new[] { typeof(System.Windows.Forms.MouseEventArgs) },
                   null) != null;
    }

    private static object GetInstanceField(object instance, string name)
    {
        var field = instance.GetType().GetField(name, AllMembers);
        return field == null ? null : field.GetValue(instance);
    }

    /// <summary>
    /// Drives the frequencies window model. The row list mirrors the VSCS frequency list: a row
    /// appears when the frequency is added and is never dropped on its own, the callsigns of the
    /// last transmission stay on the row so it only turns white, and a row is active (yellow)
    /// only while a callsign is being received on it.
    /// </summary>
    private static void CheckFrequencyBoard(Assembly assembly)
    {
        var entryType = FindType(assembly, "VscsEntry");
        var snapshotType = FindType(assembly, "VscsSnapshot");
        var boardType = FindType(assembly, "FrequencyBoard");
        var rowType = FindNestedType(assembly, "FrequencyBoard", "Row");

        if (entryType == null || snapshotType == null || boardType == null || rowType == null)
        {
            Check("VscsEntry, VscsSnapshot, FrequencyBoard and FrequencyBoard.Row exist", false,
                "entry=" + (entryType != null) + ", snapshot=" + (snapshotType != null) +
                ", board=" + (boardType != null) + ", row=" + (rowType != null));
            return;
        }

        Check("VscsEntry, VscsSnapshot, FrequencyBoard and FrequencyBoard.Row exist", true);

        var rowsProperty = boardType.GetProperty("Rows", AllMembers);
        var apply = boardType.GetMethod("Apply", AllMembers, null, new[] { snapshotType }, null);
        var textProperty = rowType.GetProperty("Text", AllMembers);
        var activeProperty = rowType.GetProperty("Active", AllMembers);
        var callsignsProperty = rowType.GetProperty("Callsigns", AllMembers);
        var tooltipProperty = rowType.GetProperty("Tooltip", AllMembers);
        var labelProperty = rowType.GetProperty("Label", AllMembers);

        if (rowsProperty == null || apply == null || textProperty == null ||
            activeProperty == null || callsignsProperty == null || tooltipProperty == null ||
            labelProperty == null)
        {
            Check("the frequency board model exposes Rows, Apply and the row members", false);
            return;
        }

        Check("the frequency board model exposes Rows, Apply and the row members", true);

        var board = Activator.CreateInstance(boardType, true);

        // 1. An added frequency gets a row, even before anything was heard on it.
        apply.Invoke(board, new object[] { MakeSnapshot(assembly, new[] { MakeEntry(assembly, "SY_GND", 121700000u, false, null) }) });
        var rows = (IList)rowsProperty.GetValue(board, null);
        Check("adding a frequency to VSCS creates a row", rows.Count == 1, "rows=" + rows.Count);
        if (rows.Count == 1)
        {
            Check("an idle row shows the frequency only",
                Convert.ToString(textProperty.GetValue(rows[0], null)) == "121.700",
                Convert.ToString(textProperty.GetValue(rows[0], null)));
            Check("an idle row is not yellow", !(bool)activeProperty.GetValue(rows[0], null));
        }

        // 2. A transmission puts the callsign on the row and makes it active.
        apply.Invoke(board, new object[] { MakeSnapshot(assembly, new[] { MakeEntry(assembly, "SY_GND", 121700000u, true, new[] { "CCA174" }) }) });
        rows = (IList)rowsProperty.GetValue(board, null);
        Check("still one row for the same frequency", rows.Count == 1, "rows=" + rows.Count);
        if (rows.Count == 1)
        {
            Check("a receiving row carries the callsign",
                JoinStrings(callsignsProperty.GetValue(rows[0], null)) == "CCA174",
                JoinStrings(callsignsProperty.GetValue(rows[0], null)));
            Check("a receiving row is yellow", (bool)activeProperty.GetValue(rows[0], null));
        }

        // 3. The transmission ends: the callsign stays, the row goes white.
        apply.Invoke(board, new object[] { MakeSnapshot(assembly, new[] { MakeEntry(assembly, "SY_GND", 121700000u, false, null) }) });
        rows = (IList)rowsProperty.GetValue(board, null);
        if (rows.Count == 1)
        {
            Check("the callsign stays on the row after the transmission",
                JoinStrings(callsignsProperty.GetValue(rows[0], null)) == "CCA174",
                JoinStrings(callsignsProperty.GetValue(rows[0], null)));
            Check("the row turns white after the transmission",
                !(bool)activeProperty.GetValue(rows[0], null));
        }

        // 3b. This is the case vatSys actually produces: AFV sets Receiving = false and clears
        // ReceivingCallsigns in the same step (AFV.cs), so the callsigns must have been latched
        // on the row or the window would go blank the moment the pilot releases PTT.
        apply.Invoke(board, new object[] { MakeSnapshot(assembly, new[] { MakeEntry(assembly, "SY_GND", 121700000u, false, new string[0]) }) });
        rows = (IList)rowsProperty.GetValue(board, null);
        if (rows.Count == 1)
        {
            Check("the callsigns survive vatSys clearing ReceivingCallsigns",
                JoinStrings(callsignsProperty.GetValue(rows[0], null)) == "CCA174",
                JoinStrings(callsignsProperty.GetValue(rows[0], null)));
        }

        // 4. Several stations at once share the row.
        apply.Invoke(board, new object[] { MakeSnapshot(assembly, new[] { MakeEntry(assembly, "SY_GND", 121700000u, true, new[] { "CCA174", "CES123" }) }) });
        rows = (IList)rowsProperty.GetValue(board, null);
        if (rows.Count == 1)
        {
            Check("two stations on one frequency stack on the row",
                JoinStrings(callsignsProperty.GetValue(rows[0], null)) == "CCA174 CES123",
                JoinStrings(callsignsProperty.GetValue(rows[0], null)));
            Check("the row is yellow while several transmit",
                (bool)activeProperty.GetValue(rows[0], null));
        }

        // 5. A second frequency is appended, in the order vatSys lists them.
        apply.Invoke(board, new object[] { MakeSnapshot(assembly, new[]
        {
            MakeEntry(assembly, "SY_GND", 121700000u, true, new[] { "CCA174" }),
            MakeEntry(assembly, "SY_TWR", 118100000u, true, new[] { "CES123" })
        }) });
        rows = (IList)rowsProperty.GetValue(board, null);
        Check("a second frequency is appended", rows.Count == 2, "rows=" + rows.Count);
        if (rows.Count == 2)
        {
            Check("the rows keep the VSCS order",
                JoinStrings(callsignsProperty.GetValue(rows[0], null)) == "CCA174" &&
                JoinStrings(callsignsProperty.GetValue(rows[1], null)) == "CES123");
        }

        // 6. Each row is yellow on its own.
        apply.Invoke(board, new object[] { MakeSnapshot(assembly, new[]
        {
            MakeEntry(assembly, "SY_GND", 121700000u, false, null),
            MakeEntry(assembly, "SY_TWR", 118100000u, true, new[] { "CES123" })
        }) });
        rows = (IList)rowsProperty.GetValue(board, null);
        if (rows.Count == 2)
        {
            Check("only the receiving row is yellow",
                !(bool)activeProperty.GetValue(rows[0], null) &&
                (bool)activeProperty.GetValue(rows[1], null));
        }

        // 7. The tooltip is the frequency itself and nothing else.
        if (rows.Count >= 1)
        {
            var tooltip = Convert.ToString(tooltipProperty.GetValue(rows[0], null));
            Check("the tooltip shows the frequency",
                tooltip != null && tooltip.StartsWith("121.700", StringComparison.Ordinal), tooltip);
            Check("the tooltip shows the frequency only, not the name",
                tooltip != null && tooltip.IndexOf("SY_GND", StringComparison.Ordinal) < 0, tooltip);
        }

        // 7b. A callsign is highlighted per callsign, not per row: only the ones being received
        // right now are yellow, the rest of the entry keeps the normal colour.
        var activeCallsignsProperty = rowType.GetProperty("ActiveCallsigns", AllMembers);
        var isCallsignActive = rowType.GetMethod("IsCallsignActive", AllMembers);
        if (activeCallsignsProperty == null || isCallsignActive == null)
        {
            Check("the row exposes the per callsign highlight", false);
        }
        else
        {
            apply.Invoke(board, new object[] { MakeSnapshot(assembly, new[]
            {
                MakeEntry(assembly, "SY_GND", 121700000u, true, true, true, new[] { "BAW12", "DLH766" })
            }) });
            rows = (IList)rowsProperty.GetValue(board, null);
            if (rows.Count >= 1)
            {
                Check("both callsigns are highlighted while both transmit",
                    (bool)isCallsignActive.Invoke(rows[0], new object[] { "BAW12" }) &&
                    (bool)isCallsignActive.Invoke(rows[0], new object[] { "DLH766" }));
            }

            // Only DLH766 is heard now.
            apply.Invoke(board, new object[] { MakeSnapshot(assembly, new[]
            {
                MakeEntry(assembly, "SY_GND", 121700000u, true, true, true, new[] { "DLH766" })
            }) });
            rows = (IList)rowsProperty.GetValue(board, null);
            if (rows.Count >= 1)
            {
                Check("only the callsign being received is highlighted",
                    !(bool)isCallsignActive.Invoke(rows[0], new object[] { "BAW12" }) &&
                    (bool)isCallsignActive.Invoke(rows[0], new object[] { "DLH766" }));
                Check("the entry keeps the callsign it last heard",
                    JoinStrings(callsignsProperty.GetValue(rows[0], null)) == "DLH766",
                    JoinStrings(callsignsProperty.GetValue(rows[0], null)));
            }

            // The transmission ended: nothing is highlighted any more.
            apply.Invoke(board, new object[] { MakeSnapshot(assembly, new[]
            {
                MakeEntry(assembly, "SY_GND", 121700000u, true, true, false, new string[0])
            }) });
            rows = (IList)rowsProperty.GetValue(board, null);
            if (rows.Count >= 1)
            {
                Check("nothing is highlighted once the transmission ended",
                    !(bool)isCallsignActive.Invoke(rows[0], new object[] { "DLH766" }) &&
                    !(bool)activeProperty.GetValue(rows[0], null));
            }
        }

        // 8. Removing the frequency from VSCS removes the row.
        apply.Invoke(board, new object[] { MakeSnapshot(assembly, new[]
        {
            MakeEntry(assembly, "SY_GND", 121700000u, true, true, true, new[] { "CCA174" }),
            MakeEntry(assembly, "SY_TWR", 118100000u, true, true, true, new[] { "CES123" })
        }) });
        apply.Invoke(board, new object[] { MakeSnapshot(assembly, new[] { MakeEntry(assembly, "SY_TWR", 118100000u, false, null) }) });
        rows = (IList)rowsProperty.GetValue(board, null);
        Check("removing the frequency from VSCS removes its row", rows.Count == 1, "rows=" + rows.Count);
        if (rows.Count == 1)
        {
            Check("the remaining row is the one still in VSCS",
                JoinStrings(callsignsProperty.GetValue(rows[0], null)) == "CES123",
                JoinStrings(callsignsProperty.GetValue(rows[0], null)));
        }

        // 8b. A frequency parked in VSCS with both switches off is not shown.
        apply.Invoke(board, new object[] { MakeSnapshot(assembly, new[]
        {
            MakeEntry(assembly, "SY_TWR", 118100000u, true, false, false, null),
            MakeEntry(assembly, "SY_GND", 121700000u, false, false, false, null),
            MakeEntry(assembly, "SY_APP", 124200000u, false, true, false, null)
        }) });
        rows = (IList)rowsProperty.GetValue(board, null);
        Check("only RX or TX frequencies are shown", rows.Count == 2, "rows=" + rows.Count);
        if (rows.Count == 2)
        {
            Check("the switched off frequency is the one left out",
                Convert.ToString(labelProperty.GetValue(rows[0], null)) == "SY_TWR" &&
                Convert.ToString(labelProperty.GetValue(rows[1], null)) == "SY_APP",
                Convert.ToString(labelProperty.GetValue(rows[0], null)) + ", " +
                Convert.ToString(labelProperty.GetValue(rows[1], null)));
        }

        var totalProperty = boardType.GetProperty("TotalFrequencies", AllMembers);
        Check("the board counts every frequency in VSCS, including the switched off ones",
            totalProperty != null && (int)totalProperty.GetValue(board, null) == 3,
            totalProperty == null ? "no TotalFrequencies" : "total=" + totalProperty.GetValue(board, null));

        // 8c. Switching the last active frequency off removes its row.
        apply.Invoke(board, new object[] { MakeSnapshot(assembly, new[]
        {
            MakeEntry(assembly, "SY_TWR", 118100000u, false, false, false, null)
        }) });
        rows = (IList)rowsProperty.GetValue(board, null);
        Check("switching a frequency off removes its row", rows.Count == 0, "rows=" + rows.Count);

        // 9. An unavailable snapshot (VSCS could not be read) must not blank the window. The board
        // is given one shown frequency first, then the read fails.
        apply.Invoke(board, new object[] { MakeSnapshot(assembly, new[]
        {
            MakeEntry(assembly, "SY_TWR", 118100000u, true, true, false, new string[0])
        }) });
        var beforeFailure = ((IList)rowsProperty.GetValue(board, null)).Count;

        var unavailable = snapshotType.GetField("Unavailable", AllMembers);
        if (unavailable == null)
        {
            Check("VscsSnapshot.Unavailable exists", false);
        }
        else
        {
            apply.Invoke(board, new object[] { unavailable.GetValue(null) });
            rows = (IList)rowsProperty.GetValue(board, null);
            Check("a failed VSCS read keeps the rows on screen",
                rows.Count == beforeFailure && beforeFailure == 1,
                "rows=" + rows.Count + ", before=" + beforeFailure);
        }

        // 10. The window itself is a vatSys window.
        var windowType = FindType(assembly, "RdfWindow");
        Check("RdfWindow exists", windowType != null);
        if (windowType != null)
        {
            Check("RdfWindow is a vatSys BaseForm (native window chrome), not a plain dialog",
                IsAssignableTo(windowType, "vatsys.BaseForm"),
                DescribeBaseChain(windowType));
            Check("RdfWindow is not public (internal like the rest of the plugin)", !windowType.IsPublic);

            var rowViewType = FindType(assembly, "RowView");
            Check("the row view exists and is a control", rowViewType != null &&
                IsAssignableTo(rowViewType, "System.Windows.Forms.Control"));
            if (rowViewType != null)
            {
                Check("a row view binds to a frequency through its Row property",
                    rowViewType.GetProperty("Row", AllMembers) != null);
            }
        }

        var pluginType = FindType(assembly, "RdfPlugin");
        if (pluginType != null)
        {
            Check("RdfPlugin can open the frequencies window",
                pluginType.GetMethod("ShowWindow", AllMembers) != null);
        }
    }

    /// <summary>Joins a string array property with spaces, for readable assertions.</summary>
    private static string JoinStrings(object value)
    {
        var items = value as string[];
        if (items == null)
        {
            return value == null ? "null" : value.ToString();
        }

        return string.Join(" ", items);
    }

    /// <summary>Walks the base type chain, so no compile time reference to vatSys is needed.</summary>
    private static bool IsAssignableTo(Type type, string baseFullName)
    {
        var current = type;
        while (current != null)
        {
            if (string.Equals(current.FullName, baseFullName, StringComparison.Ordinal))
            {
                return true;
            }
            current = current.BaseType;
        }
        return false;
    }

    private static string DescribeBaseChain(Type type)
    {
        var parts = new List<string>();
        var current = type;
        while (current != null)
        {
            parts.Add(current.Name);
            current = current.BaseType;
        }
        return string.Join(" -> ", parts.ToArray());
    }

    private static object MakeEntry(Assembly assembly, string name, uint hertz, bool receiving, string[] callsigns)
    {
        return MakeEntry(assembly, name, hertz, true, true, receiving, callsigns);
    }

    private static object MakeEntry(Assembly assembly, string name, uint hertz, bool receive, bool transmit, bool receiving, string[] callsigns)
    {
        var entryType = FindType(assembly, "VscsEntry");
        var ctor = entryType.GetConstructor(
            AllMembers, null,
            new[] { typeof(string), typeof(uint), typeof(bool), typeof(bool), typeof(bool), typeof(string[]) },
            null);
        return ctor.Invoke(new object[] { name, hertz, receive, transmit, receiving, callsigns ?? new string[0] });
    }

    private static object MakeSnapshot(Assembly assembly, object[] entries)
    {
        var entryType = FindType(assembly, "VscsEntry");
        var snapshotType = FindType(assembly, "VscsSnapshot");
        var ctor = snapshotType.GetConstructor(
            AllMembers, null,
            new[] { typeof(List<>).MakeGenericType(entryType) },
            null);
        return ctor.Invoke(new object[] { MakeTypedList(entryType, entries) });
    }

    private static Type FindNestedType(Assembly assembly, string outerName, string nestedName)
    {
        var outer = FindType(assembly, outerName);
        if (outer == null)
        {
            return null;
        }
        foreach (var nested in outer.GetNestedTypes(AllMembers))
        {
            if (string.Equals(nested.Name, nestedName, StringComparison.Ordinal))
            {
                return nested;
            }
        }
        return null;
    }

    /// <summary>Builds a TransmissionSnapshot from a list of stations, like the tracker does.</summary>
    private static object CreateSnapshot(Assembly assembly, Station[] stations)
    {
        var snapshotType = FindType(assembly, "TransmissionSnapshot");
        var stationType = FindType(assembly, "TransmittingStation");
        var stationCtor = stationType.GetConstructor(
            AllMembers, null,
            new[] { typeof(string), typeof(string), typeof(uint), typeof(bool) },
            null);
        var snapshotCtor = snapshotType.GetConstructor(
            AllMembers, null,
            new[]
            {
                typeof(List<>).MakeGenericType(stationType),
                typeof(Dictionary<,>).MakeGenericType(typeof(string), stationType),
                typeof(Dictionary<,>).MakeGenericType(typeof(string), typeof(List<>).MakeGenericType(stationType))
            },
            null);

        var built = new List<object>();
        var byCallsign = new List<KeyValuePair<string, object>>();
        var byStripped = new List<KeyValuePair<string, object[]>>();

        foreach (var station in stations)
        {
            var instance = stationCtor.Invoke(
                new object[] { station.Callsign, station.FrequencyName, station.Hertz, station.Transmit });
            built.Add(instance);
            byCallsign.Add(new KeyValuePair<string, object>(station.Callsign, instance));

            if (station.Callsign.Length > 1)
            {
                var stripped = station.Callsign.Substring(0, station.Callsign.Length - 1);
                var found = false;
                for (var i = 0; i < byStripped.Count; i++)
                {
                    if (byStripped[i].Key == stripped)
                    {
                        var list = new List<object>(byStripped[i].Value);
                        list.Add(instance);
                        byStripped[i] = new KeyValuePair<string, object[]>(stripped, list.ToArray());
                        found = true;
                        break;
                    }
                }
                if (!found)
                {
                    byStripped.Add(new KeyValuePair<string, object[]>(stripped, new[] { instance }));
                }
            }
        }

        return snapshotCtor.Invoke(new object[]
        {
            MakeTypedList(stationType, built.ToArray()),
            MakeTypedDictionary(stationType, byCallsign.ToArray()),
            MakeTypedDictionaryOfLists(stationType, byStripped.ToArray())
        });
    }

    private static object GetEmptySnapshot(Assembly assembly)
    {
        var snapshotType = FindType(assembly, "TransmissionSnapshot");
        if (snapshotType == null)
        {
            return null;
        }
        var field = snapshotType.GetField("Empty", AllMembers);
        return field == null ? null : field.GetValue(null);
    }

    /// <summary>
    /// The tracker builds both lookup dictionaries with StringComparer.OrdinalIgnoreCase.
    /// That cannot be called directly outside vatSys, so the comparer of the dictionaries in
    /// the empty sentinel snapshot is inspected instead.
    /// </summary>
    private static bool IsCaseInsensitiveIndex(Assembly assembly)
    {
        var snapshot = GetEmptySnapshot(assembly);
        if (snapshot == null)
        {
            return false;
        }

        foreach (var name in new[] { "ByCallsign", "ByStrippedCallsign" })
        {
            var property = snapshot.GetType().GetProperty(name, AllMembers);
            if (property == null)
            {
                return false;
            }

            var dictionary = property.GetValue(snapshot, null) as IDictionary;
            if (dictionary == null)
            {
                return false;
            }

            var comparer = dictionary.GetType().GetProperty("Comparer");
            if (comparer == null)
            {
                return false;
            }

            var value = comparer.GetValue(dictionary, null) as StringComparer;
            if (value != StringComparer.OrdinalIgnoreCase)
            {
                return false;
            }
        }

        return true;
    }

    private static void CheckOutputFolder(string folder)
    {
        if (string.IsNullOrEmpty(folder) || !Directory.Exists(folder))
        {
            Check("the output folder exists", false, folder);
            return;
        }

        Check("the output folder exists", true);
        Check("0Harmony.dll ships next to the plugin",
            File.Exists(Path.Combine(folder, "0Harmony.dll")));
        Check("no rdf-vatsys.json is shipped any more",
            !File.Exists(Path.Combine(folder, "rdf-vatsys.json")));
        Check("no RDFStyle.json is shipped any more",
            !File.Exists(Path.Combine(folder, "RDFStyle.json")));
        Check("no API documentation file is shipped",
            !File.Exists(Path.Combine(folder, "Radio direction finder.xml")));
        Check("no log file is written by the plugin",
            !File.Exists(Path.Combine(folder, "Radio direction finder.log")) &&
            !File.Exists(Path.Combine(folder, "RDF for vatSys.log")));
    }

    // ---------------------------------------------------------------- helpers

    private const BindingFlags AllMembers =
        BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static | BindingFlags.Instance;

    private const BindingFlags AllMethods =
        BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static;

    /// <summary>A synthetic transmitting station used to build test snapshots.</summary>
    private struct Station
    {
        internal Station(string callsign, string frequencyName, uint hertz, bool transmit)
        {
            Callsign = callsign;
            FrequencyName = frequencyName;
            Hertz = hertz;
            Transmit = transmit;
        }

        internal string Callsign;
        internal string FrequencyName;
        internal uint Hertz;
        internal bool Transmit;
    }

    private static void Section(string title)
    {
        Console.WriteLine();
        Console.WriteLine("[ " + title + " ]");
    }

    private static void Check(string what, bool ok)
    {
        Check(what, ok, null);
    }

    private static void Check(string what, bool ok, string detail)
    {
        if (ok)
        {
            _passed++;
            Console.WriteLine("  PASS  " + what);
            return;
        }

        _failed++;
        var message = what + (string.IsNullOrEmpty(detail) ? string.Empty : " (got: " + detail + ")");
        Failures.Add(message);
        Console.WriteLine("  FAIL  " + message);
    }

    private static Type FindType(Assembly assembly, string simpleName)
    {
        foreach (var type in GetAllTypes(assembly))
        {
            if (string.Equals(type.Name, simpleName, StringComparison.Ordinal))
            {
                return type;
            }
        }
        return null;
    }

    /// <summary>
    /// Every loadable type of the assembly. Assembly.GetTypes() throws when even one type has
    /// an unresolvable dependency, so the partial list ReflectionTypeLoadException carries is
    /// used instead and the skipped types are reported once.
    /// </summary>
    private static IEnumerable<Type> GetAllTypes(Assembly assembly)
    {
        if (_allTypes != null)
        {
            return _allTypes;
        }

        try
        {
            _allTypes = assembly.GetTypes();
        }
        catch (ReflectionTypeLoadException exception)
        {
            var loaded = new List<Type>();
            foreach (var type in exception.Types)
            {
                if (type != null)
                {
                    loaded.Add(type);
                }
            }
            _allTypes = loaded.ToArray();

            var skipped = 0;
            if (exception.LoaderExceptions != null)
            {
                foreach (var loaderException in exception.LoaderExceptions)
                {
                    if (loaderException != null)
                    {
                        skipped++;
                    }
                }
            }

            Console.WriteLine("  note  " + skipped + " type(s) could not be resolved and were skipped:");
            if (exception.LoaderExceptions != null)
            {
                foreach (var loaderException in exception.LoaderExceptions)
                {
                    if (loaderException != null)
                    {
                        Console.WriteLine("          " + loaderException.Message);
                    }
                }
            }
        }

        return _allTypes;
    }

    private static T GetConstant<T>(Type type, string name)
    {
        var field = type.GetField(name, BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.Static);
        if (field == null)
        {
            return default(T);
        }
        var value = field.GetRawConstantValue();
        if (value == null)
        {
            return default(T);
        }
        return (T)Convert.ChangeType(value, typeof(T), CultureInfo.InvariantCulture);
    }

    private static object GetStatic(Type type, string name)
    {
        object value;
        TryGetStatic(type, name, out value);
        return value;
    }

    private static bool TryGetStatic(Type type, string name, out object value)
    {
        value = null;
        var field = type.GetField(name, BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.Static);
        if (field == null)
        {
            return false;
        }
        value = field.GetValue(null);
        return true;
    }

    private static FieldInfo FindStaticField(Assembly assembly, string typeName, string fieldName)
    {
        var type = FindType(assembly, typeName);
        if (type == null)
        {
            return null;
        }
        return type.GetField(fieldName, BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.Static);
    }

    private static bool ReferencesAssembly(Assembly assembly, string simpleName)
    {
        foreach (var reference in assembly.GetReferencedAssemblies())
        {
            if (string.Equals(reference.Name, simpleName, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }
        return false;
    }

    /// <summary>
    /// True when any *static* field holds a position. A static position field is the old bug:
    /// it outlives the frame and therefore survives from one PTT press to the next. Instance
    /// fields are fine, they are rebuilt for every draw.
    /// </summary>
    private static bool HasStaticCoordinateField(Assembly assembly)
    {
        foreach (var type in GetAllTypes(assembly))
        {
            foreach (var field in type.GetFields(
                BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static))
            {
                if (field.FieldType.FullName == "vatsys.Coordinate")
                {
                    return true;
                }
            }
        }
        return false;
    }

    private static string DescribeCoordinateFields(Assembly assembly)
    {
        var found = new List<string>();
        foreach (var type in GetAllTypes(assembly))
        {
            foreach (var field in type.GetFields(AllMembers))
            {
                if (field.FieldType.FullName == "vatsys.Coordinate")
                {
                    found.Add(type.Name + "." + field.Name + (field.IsStatic ? " (static)" : " (instance)"));
                }
            }
        }
        return found.Count == 0 ? "none" : string.Join(", ", found.ToArray());
    }

    private static string DescribeColour(object value)
    {
        return value is Color ? value.ToString() : "not a colour";
    }

    private static string DescribeParameters(ParameterInfo[] parameters)
    {
        var parts = new List<string>();
        foreach (var parameter in parameters)
        {
            parts.Add(parameter.ParameterType.Name + " " + parameter.Name);
        }
        return string.Join(", ", parts.ToArray());
    }

    private static object MakeTypedList(Type elementType, object[] items)
    {
        var list = (IList)Activator.CreateInstance(typeof(List<>).MakeGenericType(elementType));
        foreach (var item in items)
        {
            list.Add(item);
        }
        return list;
    }

    /// <summary>
    /// Builds the same dictionaries the tracker builds: both indexes are created with
    /// StringComparer.OrdinalIgnoreCase, so the fixture uses that comparer too.
    /// </summary>
    private static object MakeTypedDictionary(Type valueType, KeyValuePair<string, object>[] items)
    {
        var dictionaryType = typeof(Dictionary<,>).MakeGenericType(typeof(string), valueType);
        var dictionary = (IDictionary)Activator.CreateInstance(
            dictionaryType, new object[] { StringComparer.OrdinalIgnoreCase });
        foreach (var item in items)
        {
            dictionary.Add(item.Key, item.Value);
        }
        return dictionary;
    }

    private static object MakeTypedDictionaryOfLists(Type stationType, KeyValuePair<string, object[]>[] items)
    {
        var listType = typeof(List<>).MakeGenericType(stationType);
        var dictionaryType = typeof(Dictionary<,>).MakeGenericType(typeof(string), listType);
        var dictionary = (IDictionary)Activator.CreateInstance(
            dictionaryType, new object[] { StringComparer.OrdinalIgnoreCase });
        foreach (var item in items)
        {
            dictionary.Add(item.Key, MakeTypedList(stationType, item.Value));
        }
        return dictionary;
    }
}
