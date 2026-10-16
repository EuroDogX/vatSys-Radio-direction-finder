using System;
using System.Collections.Generic;
using System.Drawing;
using System.Reflection;
using System.Windows.Forms;
using HarmonyLib;
using SharpDX;
using SharpDX.Direct2D1;
using vatsys;

namespace RDF.VatSys.Plugin
{
    /// <summary>
    /// Draws the radio direction finder indications on the vatSys radar screens.
    ///
    /// vatSys gives plugins no drawing API, so the ASD render pipeline is hooked with
    /// Harmony: every call of <c>ASDControlDX.PaintASDTracks</c> and
    /// <c>ASDControlDX.PaintTracksLabels</c> happens inside the Direct2D BeginDraw/EndDraw
    /// pair of the radar screen, right after the tracks and their labels have been painted.
    /// The device context is taken from the control and the circles are drawn in the same
    /// coordinate space the ASD itself uses (origin at the centre of the radar screen).
    ///
    /// There is nothing to configure: a station that is transmitting gets a white circle of a
    /// fixed radius on its live position, and when more than one station transmits at the same
    /// time every circle turns red. The circle always tracks the current position of the
    /// aircraft, so keying up never draws the shape where the aircraft used to be.
    /// </summary>
    internal static class RdfRenderer
    {
        private const string HarmonyId = "vatsys.rdf.plugin";

        private static readonly string[] HookedMethodNames = { "PaintASDTracks", "PaintTracksLabels" };

        /// <summary>Radius of the circle in pixels.</summary>
        private const int CircleRadius = 20;

        /// <summary>Line width of the circle in pixels.</summary>
        private const int LineThickness = 1;

        /// <summary>Colour of the circle while a single station is transmitting.</summary>
        private static readonly System.Drawing.Color SingleColour = System.Drawing.Color.White;

        /// <summary>Colour of the circles while several stations transmit at the same time.</summary>
        private static readonly System.Drawing.Color ConcurrentColour = System.Drawing.Color.Red;

        private static Harmony _harmony;
        private static bool _installed;
        private static int _hookedMethods;
        private static int _drawFailures;

        internal static bool IsInstalled
        {
            get { return _installed; }
        }

        internal static int HookedMethodCount
        {
            get { return _hookedMethods; }
        }

        /// <summary>Installs the Harmony hooks; returns true when at least one hook is live.</summary>
        internal static bool Install()
        {
            if (_installed)
            {
                return _hookedMethods > 0;
            }
            _installed = true;

            try
            {
                VatSysBridge.Initialise();
                if (!VatSysBridge.RendererAvailable)
                {
                    // Without the radar screen internals there is nothing to draw on.
                    return false;
                }

                var postfixMethod = typeof(RdfRenderer).GetMethod(
                    "Postfix",
                    BindingFlags.Static | BindingFlags.NonPublic);
                if (postfixMethod == null)
                {
                    return false;
                }

                _harmony = new Harmony(HarmonyId);
                var asdType = VatSysBridge.AsdControlType;

                foreach (var name in HookedMethodNames)
                {
                    var target = asdType.GetMethod(
                        name,
                        BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);

                    if (target == null)
                    {
                        continue;
                    }

                    try
                    {
                        _harmony.Patch(target, postfix: new HarmonyMethod(postfixMethod));
                        _hookedMethods++;
                    }
                    catch
                    {
                        // This method cannot be hooked; the other one still can.
                    }
                }

                return _hookedMethods > 0;
            }
            catch
            {
                return false;
            }
        }

        internal static void Uninstall()
        {
            try
            {
                if (_harmony != null)
                {
                    _harmony.UnpatchAll(HarmonyId);
                }
            }
            catch
            {
                // Nothing to do: the reference is dropped below either way.
            }
            finally
            {
                _harmony = null;
                _hookedMethods = 0;
                _installed = false;
            }
        }

        /// <summary>
        /// Harmony postfix. The instance is taken as <see cref="object"/> because
        /// vatsys.ASDControlDX is an internal type that cannot be referenced at compile time.
        /// </summary>
        private static void Postfix(object __instance)
        {
            try
            {
                Draw(__instance);
            }
            catch
            {
                // A failed frame must never break the vatSys paint pass.
                _drawFailures++;
            }
        }

        private static void Draw(object asdControl)
        {
            var plugin = RdfPlugin.Instance;
            if (plugin == null || asdControl == null || !plugin.Enabled)
            {
                return;
            }

            var tracker = plugin.Tracker;
            if (tracker == null)
            {
                return;
            }

            var current = tracker.Current;
            if (current.IsEmpty)
            {
                return;
            }

            var deviceContext = VatSysBridge.GetDeviceContext(asdControl) as DeviceContext1;
            if (deviceContext == null)
            {
                return;
            }

            var drawings = new List<Drawing>(current.Stations.Count);
            var matched = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var skippedNoLocation = 0;

            // A callsign can be present on several tracks (a radar track and a flight plan track,
            // for example). Every matching station is drawn once, using the track that carries a
            // real surveillance position.
            var candidates = new Dictionary<string, Candidate>(StringComparer.OrdinalIgnoreCase);

            var tracks = VatSysBridge.GetTracks();
            for (var i = 0; i < tracks.Count; i++)
            {
                var track = tracks[i];
                var callsign = VatSysBridge.GetTrackCallsign(track);

                TransmittingStation station = null;
                if (!string.IsNullOrEmpty(callsign))
                {
                    station = current.Find(callsign);
                }

                if (station == null)
                {
                    continue;
                }

                var location = VatSysBridge.GetTrackLocation(track);
                if (IsEmpty(location))
                {
                    skippedNoLocation++;
                    continue;
                }

                var key = station.Callsign;
                var surveilled = VatSysBridge.HasSurveillancePosition(track);

                Candidate existing;
                if (candidates.TryGetValue(key, out existing) && existing.Surveilled && !surveilled)
                {
                    // Keep the better positioned candidate.
                    continue;
                }

                candidates[key] = new Candidate
                {
                    Location = location,
                    Surveilled = surveilled,
                    Station = station
                };
            }

            foreach (var candidate in candidates.Values)
            {
                if (!candidate.Surveilled)
                {
                    // The only track for this station is a flight plan track, whose position is a
                    // prediction along the route. On the ground display that prediction can sit
                    // next to a completely different aircraft, so it is not drawn.
                    continue;
                }

                var drawing = ToScreenDrawing(asdControl, candidate.Location);
                if (drawing == null)
                {
                    continue;
                }

                drawings.Add(drawing);
                matched.Add(candidate.Station.Callsign);
            }

            // The concurrent colour is used when more than one station is transmitting, not when
            // a single callsign happens to be present on several tracks.
            var concurrent = matched.Count > 1;
            var colour = concurrent ? ConcurrentColour : SingleColour;
            var thickness = Math.Max(1, LineThickness);

            if (drawings.Count == 0)
            {
                return;
            }

            var control = asdControl as Control;
            Matrix3x2 centreTranslation;
            if (!VatSysBridge.TryGetScreenCentreTranslation(asdControl, out centreTranslation))
            {
                centreTranslation = control != null
                    ? Matrix3x2.Translation(control.ClientSize.Width / 2f, control.ClientSize.Height / 2f)
                    : Matrix3x2.Translation(0f, 0f);
            }

            var previousTransform = deviceContext.Transform;
            var previousAntialiasMode = deviceContext.AntialiasMode;

            try
            {
                using (var brush = new SolidColorBrush(deviceContext, new Color4(colour.R / 255f, colour.G / 255f, colour.B / 255f, 1f)))
                {
                    deviceContext.Transform = centreTranslation;
                    deviceContext.AntialiasMode = AntialiasMode.Aliased;

                    for (var i = 0; i < drawings.Count; i++)
                    {
                        var drawing = drawings[i];
                        deviceContext.DrawEllipse(
                            new Ellipse(drawing.Screen, drawing.Radius, drawing.Radius),
                            brush,
                            thickness);
                    }
                }
            }
            finally
            {
                deviceContext.Transform = previousTransform;
                deviceContext.AntialiasMode = previousAntialiasMode;
            }
        }

        /// <summary>Null / Zero positions coming from tracks that have no real position.</summary>
        private static bool IsEmpty(Coordinate coordinate)
        {
            if (coordinate == null)
            {
                return true;
            }

            return Math.Abs(coordinate.Latitude) < 0.0001 && Math.Abs(coordinate.Longitude) < 0.0001;
        }

        /// <summary>
        /// Projects the live position of a transmitting aircraft to the screen and gives it the
        /// fixed circle radius. The position is re-read on every frame, so the circle follows the
        /// aircraft and a new transmission can never be drawn at a previous position.
        /// </summary>
        private static Drawing ToScreenDrawing(object asdControl, Coordinate location)
        {
            if (location == null)
            {
                return null;
            }

            Vector2 screen;
            if (!VatSysBridge.TryConvertToScreen(asdControl, location, out screen))
            {
                return null;
            }

            return new Drawing
            {
                Screen = screen,
                Radius = CircleRadius
            };
        }

        private sealed class Drawing
        {
            internal Vector2 Screen;
            internal float Radius;
        }

        private sealed class Candidate
        {
            internal Coordinate Location;
            internal bool Surveilled;
            internal TransmittingStation Station;
        }
    }
}
