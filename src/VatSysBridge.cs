using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using System.Windows.Forms;
using vatsys;
using vatsys.Plugin;

namespace RDF.VatSys.Plugin
{
    /// <summary>
    /// Access to the vatSys internals that the public plugin API does not expose: the ASD
    /// (radar screen) Direct2D render context, the track list and the plugin menu list.
    /// Every member is resolved by name and version guarded, so a vatSys update only
    /// degrades the plugin instead of crashing it.
    /// </summary>
    internal static class VatSysBridge
    {
        internal const string SupportedVatSysVersion = "0.4.9305.35667";

        private const string AsdControlTypeName = "vatsys.ASDControlDX";
        private const string DeviceContextFieldName = "dc";
        private const string ConvertLlToScreenMethodName = "ConvertLLToScreen";
        private const string MenuItemsFieldName = "PluginMenuItems";
        private const string MenuItemsChangedFieldName = "PluginMenuItemsChanged";

        private static readonly object Sync = new object();
        private static bool _initialised;

        private static Assembly _vatSysAssembly;
        private static Type _asdControlType;
        private static FieldInfo _deviceContextField;
        private static FieldInfo _renderParamsField;
        private static PropertyInfo _renderParamsClientSizeProperty;
        private static MethodInfo _convertLlToScreen;
        private static FieldInfo _menuItemsField;
        private static FieldInfo _menuItemsChangedField;
        private static FieldInfo _aircraftTracksField;
        private static PropertyInfo _aircraftTracksValuesProperty;
        private static MethodInfo _getFdr;
        private static MethodInfo _getRadarTrack;
        private static MethodInfo _trackGetLocation;
        private static PropertyInfo _trackTypeProperty;
        private static object[] _convertArguments;

        internal static bool RendererAvailable
        {
            get { return _asdControlType != null && _deviceContextField != null && _convertLlToScreen != null; }
        }

        internal static Type AsdControlType
        {
            get { return _asdControlType; }
        }

        internal static Version VatSysVersion
        {
            get
            {
                try
                {
                    return VatSysAssembly.GetName().Version;
                }
                catch
                {
                    return new Version(0, 0, 0, 0);
                }
            }
        }

        internal static bool IsSupportedVersion
        {
            get { return VatSysVersion.ToString() == SupportedVatSysVersion; }
        }

        internal static Assembly VatSysAssembly
        {
            get
            {
                if (_vatSysAssembly == null)
                {
                    _vatSysAssembly = typeof(Audio).Assembly;
                }
                return _vatSysAssembly;
            }
        }

        /// <summary>Resolves every internal member. Safe to call repeatedly.</summary>
        internal static void Initialise()
        {
            lock (Sync)
            {
                if (_initialised)
                {
                    return;
                }
                _initialised = true;

                var assembly = VatSysAssembly;

                // Every member is optional: whatever cannot be resolved simply disables the part of
                // the plug-in that needs it, and vatSys itself is never affected.
                _asdControlType = assembly.GetType(AsdControlTypeName, false);
                if (_asdControlType != null)
                {
                    _deviceContextField = _asdControlType.GetField(DeviceContextFieldName, BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
                    _renderParamsField = _asdControlType.GetField("renderParams", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
                    if (_renderParamsField != null)
                    {
                        _renderParamsClientSizeProperty = _renderParamsField.FieldType.GetProperty("ClientSize");
                    }
                    _convertLlToScreen = _asdControlType.GetMethod(
                        ConvertLlToScreenMethodName,
                        BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic,
                        null,
                        new[] { typeof(Coordinate) },
                        null);

                    if (_convertLlToScreen != null)
                    {
                        _convertArguments = new object[1];
                    }
                }

                var mmiType = assembly.GetType("vatsys.MMI", false);
                if (mmiType != null)
                {
                    _menuItemsField = mmiType.GetField(MenuItemsFieldName, BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public);
                    _menuItemsChangedField = mmiType.GetField(MenuItemsChangedFieldName, BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public);
                    _aircraftTracksField = mmiType.GetField("AircraftTracks", BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public);
                    if (_aircraftTracksField != null)
                    {
                        var dictionaryType = _aircraftTracksField.FieldType;
                        _aircraftTracksValuesProperty = dictionaryType.GetProperty("Values");
                    }
                }

                var trackType = typeof(Track);
                _trackGetLocation = trackType.GetMethod("GetLocation", Type.EmptyTypes);
                _getFdr = trackType.GetMethod("GetFDR", new[] { typeof(bool) });
                _getRadarTrack = trackType.GetMethod("GetRadarTrack", Type.EmptyTypes);
                _trackTypeProperty = trackType.GetProperty("Type");
            }
        }

        internal static object GetDeviceContext(object asdControl)
        {
            if (asdControl == null || _deviceContextField == null)
            {
                return null;
            }
            return _deviceContextField.GetValue(asdControl);
        }

        /// <summary>
        /// The translation the ASD applies to the device context while painting: the centre of
        /// the radar screen. Taken from the live render parameters so the RDF shapes always
        /// line up with the tracks, whatever the actual render size is.
        /// </summary>
        internal static bool TryGetScreenCentreTranslation(object asdControl, out SharpDX.Matrix3x2 translation)
        {
            translation = SharpDX.Matrix3x2.Translation(0f, 0f);

            if (asdControl == null)
            {
                return false;
            }

            try
            {
                if (_renderParamsField != null && _renderParamsClientSizeProperty != null)
                {
                    var renderParams = _renderParamsField.GetValue(asdControl);
                    if (renderParams != null)
                    {
                        var size = _renderParamsClientSizeProperty.GetValue(renderParams, null);
                        if (size is SharpDX.Size2)
                        {
                            var clientSize = (SharpDX.Size2)size;
                            translation = SharpDX.Matrix3x2.Translation(clientSize.Width / 2f, clientSize.Height / 2f);
                            return true;
                        }
                    }
                }

                var control = asdControl as System.Windows.Forms.Control;
                if (control != null)
                {
                    translation = SharpDX.Matrix3x2.Translation(control.ClientSize.Width / 2f, control.ClientSize.Height / 2f);
                    return true;
                }
            }
            catch
            {
                // The screen size could not be read; give up on it for good.
                _renderParamsField = null;
            }

            return false;
        }

        /// <summary>Projects a position to screen coordinates relative to the centre of the ASD.</summary>
        internal static bool TryConvertToScreen(object asdControl, Coordinate position, out SharpDX.Vector2 result)
        {
            result = SharpDX.Vector2.Zero;
            if (asdControl == null || position == null || _convertLlToScreen == null)
            {
                return false;
            }

            try
            {
                var arguments = _convertArguments ?? (_convertArguments = new object[1]);
                arguments[0] = position;
                var value = _convertLlToScreen.Invoke(asdControl, arguments);
                if (value is SharpDX.Vector2)
                {
                    result = (SharpDX.Vector2)value;
                    return true;
                }
            }
            catch
            {
                // The projection is unusable in this vatSys build; stop trying.
                _convertLlToScreen = null;
            }
            return false;
        }

        internal static Coordinate GetTrackLocation(Track track)
        {
            if (track == null || _trackGetLocation == null)
            {
                return null;
            }
            try
            {
                return _trackGetLocation.Invoke(track, null) as Coordinate;
            }
            catch
            {
                return null;
            }
        }


        /// <summary>
        /// True when the track carries a real surveillance position (radar or ADS-C). vatSys
        /// also keeps pure flight plan tracks whose position is only predicted along the route;
        /// drawing a direction finder circle there would be meaningless, exactly like the
        /// classic RDF plugin, which only ever looks at radar targets.
        /// </summary>
        internal static bool HasSurveillancePosition(Track track)
        {
            if (track == null)
            {
                return false;
            }

            try
            {
                if (_trackTypeProperty != null)
                {
                    var value = _trackTypeProperty.GetValue(track, null);
                    if (value != null)
                    {
                        // TrackTypes.TRACK_TYPE_FP is the flight plan only track.
                        return !string.Equals(value.ToString(), "TRACK_TYPE_FP", StringComparison.Ordinal);
                    }
                }

                if (_getRadarTrack != null)
                {
                    return _getRadarTrack.Invoke(track, null) != null;
                }
            }
            catch
            {
                // ignored
            }

            return false;
        }

        /// <summary>
        /// The callsign of the aircraft selected on the radar screen, or null when nothing is
        /// selected. <c>MMI.SelectedTrack</c> and <c>Track</c> are both public, so this needs no
        /// reflection: vatSys exposes the selection as ordinary API.
        ///
        /// Nothing counts as selected while the VATSIM connection is down: vatSys keeps its track
        /// list after a disconnect, so the stale selection would otherwise stay on screen.
        /// </summary>
        internal static string GetSelectedTrackCallsign()
        {
            try
            {
                if (!Network.IsConnected)
                {
                    return null;
                }

                return GetTrackCallsign(MMI.SelectedTrack);
            }
            catch
            {
                // Network.Instance is null before the network is set up; treat it as disconnected.
                return null;
            }
        }

        /// <summary>
        /// The real name of the pilot flying the aircraft selected on the radar screen, or null
        /// when nothing is selected, the aircraft has no online pilot, or the network is down.
        ///
        /// This is the same "pilot name" the vatSys Supervisor Help window shows after the
        /// callsign: it reads <c>pilot.Callsign + " - " + pilot.RealName</c>
        /// (<c>RequestHelpWindow.cs:181</c>). <c>Track.GetPilot()</c> and
        /// <c>NetworkPilot.RealName</c> are both public, so no reflection is needed; GetPilot()
        /// does touch <c>Network.Instance</c>, which is null before the network is set up.
        /// </summary>
        internal static string GetSelectedTrackPilotName()
        {
            try
            {
                if (!Network.IsConnected)
                {
                    return null;
                }

                var track = MMI.SelectedTrack;
                if (track == null)
                {
                    return null;
                }

                var pilot = track.GetPilot();
                if (pilot == null || string.IsNullOrEmpty(pilot.RealName))
                {
                    return null;
                }

                return pilot.RealName.Trim();
            }
            catch
            {
                // No pilot, or the network is not up; the readout simply stays empty.
                return null;
            }
        }

        internal static string GetTrackCallsign(Track track)
        {
            if (track == null)
            {
                return null;
            }

            try
            {
                if (_getFdr != null)
                {
                    var fdr = _getFdr.Invoke(track, new object[] { false }) as FDP2.FDR;
                    if (fdr != null && !string.IsNullOrEmpty(fdr.Callsign))
                    {
                        return fdr.Callsign.Trim();
                    }
                }

                if (_getRadarTrack != null)
                {
                    var radarTrack = _getRadarTrack.Invoke(track, null) as RDP.RadarTrack;
                    if (radarTrack != null && radarTrack.ActualAircraft != null && !string.IsNullOrEmpty(radarTrack.ActualAircraft.Callsign))
                    {
                        return radarTrack.ActualAircraft.Callsign.Trim();
                    }
                }
            }
            catch
            {
                // ignored: an unresolvable track simply is not drawn
            }

            return null;
        }

        /// <summary>Snapshot of every track vatSys currently knows about.</summary>
        internal static List<Track> GetTracks()
        {
            var result = new List<Track>();
            try
            {
                var items = GetTrackCollection();
                if (items == null)
                {
                    return result;
                }

                foreach (var item in items)
                {
                    var track = item as Track;
                    if (track != null)
                    {
                        result.Add(track);
                    }
                }
            }
            catch
            {
                // No tracks readable: nothing is drawn this frame.
            }
            return result;
        }

        private static IEnumerable GetTrackCollection()
        {
            if (_aircraftTracksField == null || _aircraftTracksValuesProperty == null)
            {
                return null;
            }

            var dictionary = _aircraftTracksField.GetValue(null);
            if (dictionary == null)
            {
                return null;
            }

            return _aircraftTracksValuesProperty.GetValue(dictionary, null) as IEnumerable;
        }

        /// <summary>Adds an item to the vatSys plugin menu (Windows/Tools/Maps/...).</summary>
        internal static bool TryAddMenuItem(ToolStripItem item, CustomToolStripMenuItemCategory category)
        {
            if (item == null || _menuItemsField == null)
            {
                return false;
            }

            try
            {
                var list = _menuItemsField.GetValue(null) as IList;
                if (list == null)
                {
                    return false;
                }

                var menuItem = new CustomToolStripMenuItem(CustomToolStripMenuItemWindowType.Main, category, item);
                list.Add(menuItem);
                RaiseMenuItemsChanged(menuItem);
                return true;
            }
            catch
            {
                return false;
            }
        }

        private static void RaiseMenuItemsChanged(object menuItem)
        {
            try
            {
                if (_menuItemsChangedField == null)
                {
                    // The menu is built when the window is created; nothing else to do.
                    return;
                }

                var handler = _menuItemsChangedField.GetValue(null) as Delegate;
                if (handler == null)
                {
                    return;
                }

                var eventArgsType = _menuItemsChangedField.FieldType.GetGenericArguments()[0];
                var eventArgs = Activator.CreateInstance(eventArgsType, menuItem, false);
                handler.DynamicInvoke(new object[] { null, eventArgs });
            }
            catch
            {
                // The menu is rebuilt when the window is created, so this is not fatal.
            }
        }
    }
}
